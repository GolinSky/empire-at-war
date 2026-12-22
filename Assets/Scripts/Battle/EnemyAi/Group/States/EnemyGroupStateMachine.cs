using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Flow;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Picks one group's state each decision. Order: forced entries (retreat, then a local fight) → the
    /// <see cref="EnemyStateBypass.Defend"/> bypass → the current state may refuse to exit (retreat latch) → the
    /// minimum hold of the current state → otherwise the highest-scoring rule, with a hysteresis bonus for the current
    /// state. The states decide each of these for themselves; the machine only switches.
    /// The rule order decides ties: the first rule with the highest score wins, so an earlier rule wins an equal score
    /// (AssaultBase 0.75 before HuntFleet 0.75, AssaultBase 0.5 before HuntFleet 0.5, the must-spend end-game assault
    /// 0.88 before the must-spend hunt 0.88; the sheltering assault 0.88 and that hunt never score together:
    /// <see cref="EnemyStrategicSnapshot.EnemyFleetAtBase"/> picks one).
    /// </summary>
    internal sealed class EnemyGroupStateMachine
    {
        /// <summary>Bonus for the current state so near-equal options do not flip every decision.</summary>
        private const float HYSTERESIS = 0.05f;

        // Indexed by the EnemyStrategicState int.
        private static readonly EnemyGroupState[] _states =
        {
            new EnemyRebuildFleetState(),
            new EnemyCaptureZoneState(),
            new EnemyHuntFleetState(),
            new EnemyAssaultBaseState(),
            new EnemyDefendBaseState(),
            new EnemyHoldState(),
            new EnemyRetreatState(),
            new EnemyEngageLocalState(),
            new EnemyRaidStructuresState(),
            new EnemyGuardSiteState(),
            new EnemyConsolidateState()
        };

        private static readonly EnemyStrategicRule[] _rules =
        {
            EnemyRebuildFleetState.NoShips,
            EnemyDefendBaseState.UnderAttack,
            EnemyAssaultBaseState.EndGame,
            EnemyAssaultBaseState.MustSpendFleetAtBase,
            EnemyAssaultBaseState.MustSpendEndGame,
            EnemyHuntFleetState.MustSpend,
            EnemyCaptureZoneState.MustSpend,
            EnemyRaidStructuresState.MustSpend,
            EnemyAssaultBaseState.MustSpend,
            EnemyHuntFleetState.MustSpendLastResort,
            EnemyAssaultBaseState.StrikeGroupReady,
            EnemyAssaultBaseState.PressAdvantage,
            EnemyHuntFleetState.PressAdvantage,
            EnemyCaptureZoneState.ContestedSite,
            EnemyRaidStructuresState.ExposedIncome,
            EnemyRaidStructuresState.Sabotage,
            EnemyCaptureZoneState.Expand,
            EnemyEngageLocalState.LocalThreat,
            EnemyAssaultBaseState.OutmatchesDefenders,
            EnemyHuntFleetState.FleetObjective,
            EnemyHuntFleetState.NothingToCapture,
            EnemyAssaultBaseState.LastTarget,
            EnemyRaidStructuresState.Undefended,
            EnemyGuardSiteState.GuardSite,
            EnemyHoldState.NoTarget
        };

        // Forced entries in the order they are checked: pull back, then fight in place.
        private static readonly EnemyGroupState[] _forcedEntries =
        {
            _states[(int)EnemyStrategicState.RetreatValue],
            _states[(int)EnemyStrategicState.EngageLocal]
        };

        private EnemyStrategicState _lastState;
        private bool _hasLastState;
        private bool _hadBase;
        private float _stateStartedAt;
        private bool _holdEpisode;
        private float _assaultFailedAt = float.NaN;

        /// <summary>Every scored rule in decision order; the last one (Hold) wins when nothing scores.</summary>
        internal static IReadOnlyList<EnemyStrategicRule> Rules => _rules;

        /// <summary>Every state, indexed by its <see cref="EnemyStrategicState"/> int.</summary>
        internal static IReadOnlyList<EnemyGroupState> States => _states;

        public float StateHeldSeconds { get; private set; }
        public bool SwitchHeld { get; private set; }
        public EnemyStateBypass Bypass { get; private set; } = EnemyStateBypass.None;
        public EnemyStrategicState BlockedState { get; private set; }
        public float BestScore { get; private set; }
        public float RunnerUpScore { get; private set; }
        public bool RaidRefused { get; private set; }

        internal static EnemyGroupState State(EnemyStrategicState id) => _states[(int)id];

        /// <inheritdoc cref="EnemyStrategicDecisionModel.Evaluate"/>
        public EnemyStrategicDecision Evaluate(EnemyStrategicSnapshot snapshot, bool captureDetachment,
            bool allowOffense, float now, bool commit)
        {
            ValidateCounts(snapshot);
            EnemyAiDifficultyProfile profile = EnemyAiDifficultyProfile.Get(snapshot.Difficulty);
            SwitchHeld = false;
            StateHeldSeconds = _hasLastState && !float.IsNaN(now) ? Math.Max(0f, now - _stateStartedAt) : 0f;
            Bypass = StartingBypass(snapshot);
            EnemyGroupStateInput input = new EnemyGroupStateInput(snapshot, profile, captureDetachment,
                allowOffense, assaultRetryWait: !snapshot.MustSpend && AssaultRetrySeconds(now) > 0f,
                wasCapturing: WasIn(EnemyStrategicState.CaptureZone),
                wasRaiding: WasIn(EnemyStrategicState.RaidStructures));
            RaidRefused = EnemyRaidStructuresState.IsRefusedForLocalThreat(input);

            EnemyStrategicRule best = _rules[_rules.Length - 1];
            float bestScore = 0f;
            float runnerUp = 0f;
            float lastStateScore = 0f;
            EnemyStrategicRule bestHunt = null;
            float bestHuntScore = 0f;
            EnemyGroupStateList scored = captureDetachment
                ? EnemyGroupStateList.CaptureDetachment : EnemyGroupStateList.MainForce;
            foreach (EnemyStrategicRule rule in _rules)
            {
                EnemyGroupState owner = State(rule.State);
                if (!scored.Allows(rule.State) || !owner.Allows(input))
                {
                    continue;
                }

                float score = rule.Score(snapshot, profile) * owner.PhaseScale(snapshot);
                if (_hasLastState && State(_lastState).ContinuesWith(rule.State))
                {
                    lastStateScore = Math.Max(lastStateScore, score);
                }
                if (score > 0f && WasIn(rule.State))
                {
                    score += HYSTERESIS;
                }
                if (rule.State == EnemyStrategicState.HuntFleet && score > bestHuntScore)
                {
                    bestHunt = rule;
                    bestHuntScore = score;
                }
                if (score > bestScore)
                {
                    runnerUp = bestScore;
                    best = rule;
                    bestScore = score;
                }
                else
                {
                    runnerUp = Math.Max(runnerUp, score);
                }
            }

            if (best.State == EnemyStrategicState.AssaultBase && bestHunt != null && PrefersHuntOverAssault(snapshot))
            {
                runnerUp = Math.Max(runnerUp, bestScore);
                best = bestHunt;
                bestScore = bestHuntScore;
            }
            string reason = best.Reason;
            EnemyStrategicState state = State(best.State).Winner(input, ref reason);

            bool forced = false;
            foreach (EnemyGroupState entry in _forcedEntries)
            {
                if (entry.MustEnter(input, out EnemyStateBypass entryBypass, out string entryReason))
                {
                    forced = true;
                    state = entry.Id;
                    reason = entryReason;
                    if (entryBypass != EnemyStateBypass.None)
                    {
                        Bypass = entryBypass;
                    }
                    break;
                }
            }
            bool assaultFailed = forced && state == EnemyStrategicState.RetreatValue &&
                WasIn(EnemyStrategicState.AssaultBase) && !float.IsNaN(now);
            if (Bypass == EnemyStateBypass.None && !WasIn(state))
            {
                Bypass = State(state).EntryBypass(snapshot);
            }

            bool latched = Bypass == EnemyStateBypass.None && _hasLastState && state != _lastState &&
                !State(_lastState).CanExit(snapshot, StateHeldSeconds);
            if (latched)
            {
                state = _lastState;
                reason = State(_lastState).StayReason;
            }
            BestScore = bestScore;
            RunnerUpScore = runnerUp;

            bool held = IsSwitchHeld(state, snapshot, lastStateScore, now);
            if (held)
            {
                BlockedState = state;
                SwitchHeld = !_holdEpisode;
                state = _lastState;
                reason = "Minimum strategic state commitment.";
            }
            if (commit)
            {
                CommitState(state, held, snapshot.HasOwnBase, assaultFailed, now);
            }

            bool wholeGroupFights = (forced || latched) &&
                state is EnemyStrategicState.EngageLocal or EnemyStrategicState.RetreatValue;
            return new EnemyStrategicDecision(
                state: state,
                committedShipCount: wholeGroupFights ? snapshot.OwnShipCount : State(state).CommittedShips(input),
                reason: reason);
        }

        /// <inheritdoc cref="EnemyStrategicDecisionModel.AssaultRetrySeconds"/>
        public float AssaultRetrySeconds(float now) =>
            float.IsNaN(now) || float.IsNaN(_assaultFailedAt) ? 0f :
                Math.Max(0f, EnemyStrategicDecisionModel.ASSAULT_RETRY_SECONDS - (now - _assaultFailedAt));

        private static void ValidateCounts(EnemyStrategicSnapshot snapshot)
        {
            if (snapshot.OwnShipCount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(snapshot.OwnShipCount));
            }
            if (snapshot.EnemyShipCount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(snapshot.EnemyShipCount));
            }
            if (snapshot.OwnedCapturableZoneCount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(snapshot.OwnedCapturableZoneCount));
            }
        }

        private EnemyStateBypass StartingBypass(EnemyStrategicSnapshot snapshot)
        {
            if (snapshot.OwnShipCount == 0)
            {
                return EnemyStateBypass.NoShips;
            }
            return _hasLastState && _hadBase && !snapshot.HasOwnBase ? EnemyStateBypass.StationLost : EnemyStateBypass.None;
        }

        private bool WasIn(EnemyStrategicState state) => _hasLastState && _lastState == state;

        private static bool PrefersHuntOverAssault(EnemyStrategicSnapshot snapshot) =>
            snapshot.VictoryCondition == BattleVictoryCondition.DestroyEnemyFleet && !snapshot.IsEndGame &&
            !snapshot.JoinsAllyAssault &&
            // H1: a must-spend hunt of a fleet sheltering at its base is fought there; the assault is that fight.
            !(snapshot.MustSpend && snapshot.EnemyFleetAtBase);

        private bool IsSwitchHeld(EnemyStrategicState state, EnemyStrategicSnapshot snapshot, float lastStateScore,
            float now)
        {
            if (!_hasLastState || state == _lastState || Bypass != EnemyStateBypass.None || float.IsNaN(now))
            {
                return false;
            }
            EnemyGroupState last = State(_lastState);
            return StateHeldSeconds < last.MinSeconds(snapshot) && last.IsStillValid(state, snapshot, lastStateScore);
        }

        private void CommitState(EnemyStrategicState state, bool held, bool hasBase, bool assaultFailed, float now)
        {
            if (assaultFailed)
            {
                _assaultFailedAt = now;
            }
            _holdEpisode = held;
            if (!WasIn(state))
            {
                _stateStartedAt = float.IsNaN(now) ? 0f : now;
            }
            _hadBase = hasBase;
            _lastState = state;
            _hasLastState = true;
        }
    }
}
