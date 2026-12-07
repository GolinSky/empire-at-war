using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Core;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Scores the rules of every allowed <see cref="EnemyGroupState"/> and picks the highest. Strength checks use
    /// <see cref="EnemyStrategicSnapshot.FleetAdvantage"/>, which comes from the damage matrix, not ship counts.
    /// </summary>
    public sealed class EnemyStrategicDecisionModel : Model
    {
        /// <summary>Bonus for the current state so near-equal options do not flip every decision.</summary>
        private const float HYSTERESIS = 0.05f;
        public const float MIN_STATE_SECONDS = 8f;
        private const float URGENT_LOCAL_DISADVANTAGE_SCALE = 0.8f;
        /// <summary>Fleet advantage, as a multiple of the attack ratio, at which attacking outranks capturing.</summary>
        public const float PRESS_ADVANTAGE_SCALE = 2f;
        /// <summary>Smallest fleet share sent to defend a base that is not yet critical.</summary>
        public const float MIN_DEFENSE_SHARE = 0.34f;
        /// <summary>Defenders sent per unit of attacker strength, so the detachment outmatches the raid.</summary>
        public const float DEFENSE_MARGIN = 1.5f;
        /// <summary>
        /// A new capture under a local fight needs this multiple of the retreat line locally, so the group does not
        /// disengage on arrival (2026-11-29 F6: capture groups retreated 4–12 s after they were sent).
        /// </summary>
        public const float CAPTURE_LOCAL_MARGIN = 2f;
        /// <summary>
        /// L7 (2026-11-30 battle): a must-spend fleet hunts the enemy fleet first only from an even fight on; below it the
        /// zone, income and base come first (a hunt at 0.70 fed the fleet to a 30-ship armada).
        /// </summary>
        public const float MUST_SPEND_HUNT_ADVANTAGE = 1f;
        /// <summary>
        /// L3: a retreat stays latched at most this long; 2026-11-30 a latch ran 312 s and covered a whole allied siege.
        /// </summary>
        public const float MAX_RETREAT_LATCH_SECONDS = 45f;
        /// <summary>
        /// P1c F-c (user 2026-12-05): a fight whose local rating fell to its start rating divided by this, and below an
        /// even fight, is lost: the group pulls back above the retreat line (battle 145834: 4.96 → 0.89 → 0.59, 20 of 22
        /// ships lost while it fought on to 0.5).
        /// </summary>
        public const float LOSING_FIGHT_DROP = 2f;
        /// <summary>P5: late-game weight of plain zone expansion.</summary>
        public const float LATE_CAPTURE_SCALE = 0.9f;
        /// <summary>P5: late-game weight of hunts and assaults.</summary>
        public const float LATE_OFFENSE_SCALE = 1.05f;
        /// <summary>P5: own station level from which the battle is in its late phase.</summary>
        public const int LATE_PHASE_LEVEL = 4;
        /// <summary>P5: battle seconds after which the battle is in its late phase whatever the level.</summary>
        public const float LATE_PHASE_SECONDS = 1200f;

        /// <summary>P5: own station at <see cref="LATE_PHASE_LEVEL"/> or the battle past <see cref="LATE_PHASE_SECONDS"/>.</summary>
        public static bool IsLatePhase(int stationLevel, float battleSeconds) =>
            stationLevel >= LATE_PHASE_LEVEL || battleSeconds >= LATE_PHASE_SECONDS;
        /// <summary>An even local fight; below it a fight that started better is going wrong.</summary>
        public const float EVEN_FIGHT = 1f;
        /// <summary>
        /// Battle 20261206_181755: an assault that pulled back from a lost or outmatched fight is not tried again for
        /// this long. The Empire AI re-assaulted 8 s after each losing-fight retreat, 8 times, losing ships each round.
        /// Must-spend fleets never pull back and are not held.
        /// </summary>
        public const float ASSAULT_RETRY_SECONDS = 60f;
        /// <summary>A defense of the team's stations is kept at least this long while a threat to them remains.</summary>
        public const float DEFENSE_COMMIT_SECONDS = 25f;
        /// <summary>
        /// A capture group whose live local rating falls below this pulls back and rejoins the fleet, even when its
        /// fight started below even (battle 20261206_193905: a 10-ship zone group fought on from 0.82 and lost ~15 ships).
        /// </summary>
        public const float CAPTURE_PULL_BACK_ADVANTAGE = 0.8f;

        private EnemyStrategicState _lastState;

        private bool _hasLastState;
        private bool _hadBase;
        private float _stateStartedAt;
        private bool _holdEpisode;
        private float _assaultFailedAt = float.NaN;
        public float StateHeldSeconds { get; private set; }
        public bool SwitchHeld { get; private set; }
        public EnemyStateBypass Bypass { get; private set; } = EnemyStateBypass.None;
        public EnemyStrategicState BlockedState { get; private set; }
        public float BestScore { get; private set; }
        public float RunnerUpScore { get; private set; }

        public EnemyStrategicDecision Evaluate(EnemyStrategicSnapshot snapshot, bool captureDetachment = false,
            bool allowOffense = true, float now = float.NaN, bool commit = true)
        {
            ValidateCounts(snapshot);
            EnemyAiDifficultyProfile profile = EnemyAiDifficultyProfile.Get(snapshot.Difficulty);
            SwitchHeld = false;
            StateHeldSeconds = _hasLastState && !float.IsNaN(now) ? Math.Max(0f, now - _stateStartedAt) : 0f;
            Bypass = StartingBypass(snapshot);
            EnemyGroupStateInput input = new EnemyGroupStateInput(snapshot, profile, captureDetachment,
                allowOffense, assaultRetryWait: !snapshot.MustSpend && AssaultRetrySeconds(now) > 0f,
                wasCapturing: WasIn(EnemyStrategicState.CaptureZone));

            IReadOnlyList<EnemyStrategicRule> rules = EnemyGroupStateMachine.Rules;
            EnemyStrategicRule best = rules[rules.Count - 1];
            float bestScore = 0f;
            float runnerUp = 0f;
            float lastStateScore = 0f;
            EnemyStrategicRule bestHunt = null;
            float bestHuntScore = 0f;
            for (int i = 0; i < rules.Count; i++)
            {
                EnemyStrategicRule rule = rules[i];
                EnemyGroupState owner = EnemyGroupStateMachine.State(rule.State);
                if (IsOutsideDetachmentTask(captureDetachment, rule.State) || !owner.Allows(input))
                {
                    continue;
                }

                float score = rule.Score(snapshot, profile) * owner.PhaseScale(snapshot);
                if (ContinuesLastState(rule.State))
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
            EnemyStrategicState state = best.State;
            string reason = best.Reason;
            if (state == EnemyStrategicState.AssaultBase && snapshot.JoinsAllyAssault)
            {
                reason = "Joining an allied assault.";
            }
            if (state == EnemyStrategicState.GuardSite && snapshot.HasSecuredCenter && !snapshot.MustSpend)
            {
                state = EnemyStrategicState.Consolidate;
                reason = "Hold the center while developing owned zones.";
            }

            bool standAndFight = IsOutmatchedLocally(snapshot, profile);
            bool disengage = standAndFight && CanPullBack(snapshot) && snapshot.LocalRaw <= profile.RetreatAdvantage;
            bool losingFight = !disengage && CanPullBack(snapshot) && IsLosingLocalFight(snapshot, captureDetachment);
            bool assaultFailed = (disengage || losingFight) && WasIn(EnemyStrategicState.AssaultBase) &&
                !float.IsNaN(now);
            if (disengage)
            {
                state = EnemyStrategicState.RetreatValue;
                reason = "Hostiles near the fleet outmatch it away from held ground; pull back to the gathering point.";
                Bypass = EnemyStateBypass.Disengage;
            }
            else if (losingFight)
            {
                state = EnemyStrategicState.RetreatValue;
                reason = "The local fight turned against the fleet since it began; pull back to the gathering point.";
                Bypass = EnemyStateBypass.LosingFight;
            }
            else if (standAndFight)
            {
                state = EnemyStrategicState.EngageLocal;
                reason = "Hostiles near the fleet outmatch it; focus fire and fight in place.";
                if (snapshot.LocalAdvantage <= profile.RetreatAdvantage * URGENT_LOCAL_DISADVANTAGE_SCALE)
                {
                    Bypass = EnemyStateBypass.StandAndFight;
                }
            }
            if (Bypass == EnemyStateBypass.None && state == EnemyStrategicState.DefendBase && snapshot.HasStationPressure &&
                !WasIn(EnemyStrategicState.DefendBase))
            {
                Bypass = EnemyStateBypass.Defend;
            }

            bool retreatLatched = IsRetreatLatched(state, snapshot);
            if (retreatLatched)
            {
                state = EnemyStrategicState.RetreatValue;
                reason = "The retreat continues until the gathering point is reached.";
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

            bool wholeGroupFights = (standAndFight || losingFight || retreatLatched) &&
                state is EnemyStrategicState.EngageLocal or EnemyStrategicState.RetreatValue;
            return new EnemyStrategicDecision(
                state: state,
                committedShipCount: wholeGroupFights
                    ? snapshot.OwnShipCount : EnemyGroupStateMachine.State(state).CommittedShips(input),
                reason: reason);
        }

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

        private bool ContinuesLastState(EnemyStrategicState state) =>
            WasIn(state) || WasIn(EnemyStrategicState.Consolidate) && state == EnemyStrategicState.GuardSite;

        private static bool PrefersHuntOverAssault(EnemyStrategicSnapshot snapshot) =>
            snapshot.VictoryCondition == BattleVictoryCondition.DestroyEnemyFleet && !snapshot.IsEndGame &&
            !snapshot.JoinsAllyAssault;

        private static bool IsOutmatchedLocally(EnemyStrategicSnapshot snapshot, EnemyAiDifficultyProfile profile) =>
            snapshot.OwnShipCount > 0 && snapshot.HasLocalThreat && snapshot.LocalAdvantage <= profile.RetreatAdvantage;

        private static bool CanPullBack(EnemyStrategicSnapshot snapshot) =>
            snapshot.CanDisengage && snapshot.StrikePhase == EnemyStrikePhase.Idle && !snapshot.MustSpend;

        private static bool IsLosingLocalFight(EnemyStrategicSnapshot snapshot, bool captureDetachment) =>
            IsLosingFight(snapshot) || captureDetachment && IsCaptureFightLost(snapshot);

        private bool IsRetreatLatched(EnemyStrategicState state, EnemyStrategicSnapshot snapshot) =>
            Bypass == EnemyStateBypass.None && WasIn(EnemyStrategicState.RetreatValue) && state != EnemyStrategicState.RetreatValue &&
            !snapshot.HasReachedRetreatPoint && snapshot.OwnShipCount > 0 && !snapshot.MustSpend &&
            !snapshot.JoinsAllyAssault && StateHeldSeconds < MAX_RETREAT_LATCH_SECONDS;

        private bool IsSwitchHeld(EnemyStrategicState state, EnemyStrategicSnapshot snapshot, float lastStateScore,
            float now) =>
            _hasLastState && state != _lastState && Bypass == EnemyStateBypass.None && !float.IsNaN(now) &&
            StateHeldSeconds < MinStateSeconds(snapshot) && IsLastStateStillValid(state, snapshot, lastStateScore);

        private float MinStateSeconds(EnemyStrategicSnapshot snapshot) =>
            _lastState == EnemyStrategicState.DefendBase && snapshot.BaseThreatRatio > 0f
                ? DEFENSE_COMMIT_SECONDS : MIN_STATE_SECONDS;

        private bool IsLastStateStillValid(EnemyStrategicState state, EnemyStrategicSnapshot snapshot,
            float lastStateScore)
        {
            if (IsFightOrGuard(_lastState) && IsFightOrGuard(state))
            {
                return true;
            }
            return _lastState switch
            {
                EnemyStrategicState.EngageLocal or EnemyStrategicState.RetreatValue => snapshot.HasLocalThreat,
                EnemyStrategicState.Hold or EnemyStrategicState.RebuildFleet => false,
                _ => lastStateScore > 0f
            };
        }

        private static bool IsFightOrGuard(EnemyStrategicState state) =>
            state is EnemyStrategicState.EngageLocal or EnemyStrategicState.GuardSite;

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

        /// <summary>
        /// P5 (user 2026-12-06): the late game, short of the end game, fights for the enemy fleet and base over new
        /// zones: plain expansion weighs <see cref="LATE_CAPTURE_SCALE"/>, hunts and assaults
        /// <see cref="LATE_OFFENSE_SCALE"/>. Must-spend and the end game keep their own order.
        /// </summary>
        public static float PhaseScale(EnemyStrategicState state, EnemyStrategicSnapshot snapshot) =>
            EnemyGroupStateMachine.State(state).PhaseScale(snapshot);

        /// <summary>Seconds until a failed assault may be tried again (<see cref="ASSAULT_RETRY_SECONDS"/>); 0 when free.</summary>
        public float AssaultRetrySeconds(float now) =>
            float.IsNaN(now) || float.IsNaN(_assaultFailedAt) ? 0f :
                Math.Max(0f, ASSAULT_RETRY_SECONDS - (now - _assaultFailedAt));

        /// <summary>A capture group's live local rating is below <see cref="CAPTURE_PULL_BACK_ADVANTAGE"/> in a fight.</summary>
        public static bool IsCaptureFightLost(EnemyStrategicSnapshot snapshot) =>
            snapshot.OwnShipCount > 0 && snapshot.HasLocalThreat && IsCaptureFightLost(snapshot.LocalRaw);

        public static bool IsCaptureFightLost(float raw) => !float.IsNaN(raw) && raw < CAPTURE_PULL_BACK_ADVANTAGE;

        /// <summary>
        /// P1c F-c: the group is in a local fight that started at <see cref="EnemyStrategicSnapshot.FightStartLocal"/>,
        /// its live rating fell to that divided by <see cref="LOSING_FIGHT_DROP"/> or less, and it is below
        /// <see cref="EVEN_FIGHT"/>. A steady even fight is not losing.
        /// </summary>
        public static bool IsLosingFight(EnemyStrategicSnapshot snapshot) =>
            snapshot.OwnShipCount > 0 && snapshot.HasLocalThreat &&
            IsLosingFight(snapshot.LocalRaw, snapshot.FightStartLocal);

        /// <summary>
        /// The live local rating <paramref name="raw"/> fell to half the fight's start rating
        /// <paramref name="startRaw"/> and below an even fight. No fight under way (<c>NaN</c> start) is never lost.
        /// </summary>
        public static bool IsLosingFight(float raw, float startRaw) =>
            !float.IsNaN(startRaw) && raw < EVEN_FIGHT && raw * LOSING_FIGHT_DROP <= startRaw;

        /// <summary>A capture detachment only captures, fights locally, guards, rebuilds or holds.</summary>
        private static bool IsOutsideDetachmentTask(bool captureDetachment, EnemyStrategicState state) =>
            captureDetachment && state is not (EnemyStrategicState.CaptureZone or EnemyStrategicState.EngageLocal or
                EnemyStrategicState.GuardSite or EnemyStrategicState.RebuildFleet or EnemyStrategicState.Hold);
    }
}
