using System;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Core;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Scores every <see cref="EnemyStrategicRule"/> and picks the highest. Strength checks use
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

        private static readonly EnemyStrategicRule[] _rules =
        {
            new EnemyStrategicRule(EnemyStrategicState.RebuildFleet, 1f,
                "No combat ships are available.",
                (s, p) => ResponseCurve.When(s.OwnShipCount == 0)),
            new EnemyStrategicRule(EnemyStrategicState.DefendBase, 0.9f,
                "Known attackers threaten the station; intercept the visible threat.",
                (s, p) => ResponseCurve.When(s.HasOwnBase) *
                          (s.HasStationPressure ? 1f :
                              ResponseCurve.AtLeast(s.BaseThreatRatio, p.DefenseThreatRatio))),
            // G3 (D2): a rich AI at the cap always attacks, one place then the next; the enemy fleet first, then a zone to
            // take, then hostile income, then the base. Losses are accepted: the reserve and money turn into ships.
            // L1: a joined allied assault already is the offensive task; must-spend never pulls the fleet off it.
            // End game with the assault gate open: the base goes first. The losing side keeps landing a few ships at
            // home, so a hunt or must-spend hunt always had a target and the base was never attacked (faction sweep
            // 2026-12-05: loser station at full hull in 6 of 8 1v1 battles while the leader hunted with 100k+ banked).
            new EnemyStrategicRule(EnemyStrategicState.AssaultBase, 0.885f,
                "End game: the assault is ready and the fleet outmatches the enemy, so it destroys the base.",
                (s, p) => ResponseCurve.When(s.IsEndGame && s.CanAssaultBase && s.HasEnemyBaseTarget &&
                    !s.JoinsAllyAssault) * ResponseCurve.AtLeast(s.FleetAdvantage, p.RequiredAttackRatio)),
            new EnemyStrategicRule(EnemyStrategicState.HuntFleet, 0.88f,
                "Must spend: the reserve is full, so the whole fleet attacks the enemy fleet.",
                (s, p) => ResponseCurve.When(s.MustSpend && !s.JoinsAllyAssault && s.EnemyShipCount > 0 &&
                    s.FleetAdvantage >= MUST_SPEND_HUNT_ADVANTAGE)),
            new EnemyStrategicRule(EnemyStrategicState.CaptureZone, 0.87f,
                "Must spend: the reserve is full, so the whole fleet takes a zone.",
                (s, p) => ResponseCurve.When(s.MustSpend && !s.JoinsAllyAssault && s.HasCaptureTarget)),
            new EnemyStrategicRule(EnemyStrategicState.RaidStructures, 0.86f,
                "Must spend: the reserve is full, so the whole fleet raids hostile income.",
                (s, p) => ResponseCurve.When(s.MustSpend && !s.JoinsAllyAssault && s.HasRaidTarget)),
            new EnemyStrategicRule(EnemyStrategicState.AssaultBase, 0.85f,
                "Must spend: the reserve is full, so the whole fleet assaults the enemy base.",
                (s, p) => ResponseCurve.When(s.MustSpend && !s.JoinsAllyAssault && s.HasEnemyBaseTarget &&
                    s.FleetAdvantage >= MUST_SPEND_HUNT_ADVANTAGE)),
            new EnemyStrategicRule(EnemyStrategicState.HuntFleet, 0.845f,
                "Must spend: nothing else is left to attack, so the whole fleet attacks the enemy fleet.",
                (s, p) => ResponseCurve.When(s.MustSpend && !s.JoinsAllyAssault && s.EnemyShipCount > 0)),
            // Stations die in every mode: a station keeps building ships, so no victory condition switches assault off.
            // End game and an allied assault skip the center (user rule 2026-11-25).
            new EnemyStrategicRule(EnemyStrategicState.AssaultBase, 0.76f,
                "Capital strike group has zone control, fleet strength and reinforcement waves.",
                (s, p) => ResponseCurve.When((s.HasSecuredCenter || s.IsEndGame || s.JoinsAllyAssault) &&
                    s.HasEnemyBaseTarget) *
                    ResponseCurve.AtLeast(s.FleetAdvantage, p.RequiredAttackRatio)),
            // A clearly stronger fleet ends the game instead of trading ships over capture sites.
            new EnemyStrategicRule(EnemyStrategicState.AssaultBase, 0.75f,
                "The fleet clearly outmatches the enemy, so it presses the advantage against the base.",
                (s, p) => ResponseCurve.When(s.HasEnemyBaseTarget) *
                          ResponseCurve.When(!s.IsCenterGuardGoal ||
                              s.FleetAdvantage >= p.RequiredAttackRatio * PRESS_ADVANTAGE_SCALE) *
                          ResponseCurve.AtLeast(s.FleetAdvantage, p.RequiredAttackRatio * PRESS_ADVANTAGE_SCALE)),
            new EnemyStrategicRule(EnemyStrategicState.HuntFleet, 0.75f,
                "The fleet clearly outmatches the enemy fleet, so it presses the advantage and hunts it.",
                (s, p) => ResponseCurve.When(s.VictoryCondition != BattleVictoryCondition.DestroyOpponentBase &&
                                             s.EnemyShipCount > 0) *
                          ResponseCurve.When(!s.IsCenterGuardGoal ||
                              s.FleetAdvantage >= p.RequiredAttackRatio * PRESS_ADVANTAGE_SCALE) *
                          ResponseCurve.AtLeast(s.FleetAdvantage, p.RequiredAttackRatio * PRESS_ADVANTAGE_SCALE)),
            new EnemyStrategicRule(EnemyStrategicState.CaptureZone, 0.7f,
                "Enemy ships are contesting an owned capture site.",
                (s, p) => ResponseCurve.When(s.HasThreatenedSite)),
            new EnemyStrategicRule(EnemyStrategicState.RaidStructures, 0.66f,
                "Destroy exposed hostile income before expanding to another objective.",
                (s, p) => ResponseCurve.When(s.HasRaidTarget && s.HasEconomyRaidTarget && !s.HasThreatenedSite &&
                    (!s.IsCenterGuardGoal || s.RaidWhenBehind))),
            // User 2026-12-06: a zone the fleet cannot capture still loses its exposed structures. Above plain
            // expansion; below an exposed mine (0.66) and a contested own site (0.7).
            new EnemyStrategicRule(EnemyStrategicState.RaidStructures, 0.62f,
                "Sabotage: nothing can be captured, so the fleet destroys exposed structures in a hostile zone.",
                (s, p) => ResponseCurve.When(s.HasSabotageTarget && s.HasRaidTarget && !s.HasThreatenedSite)),
            new EnemyStrategicRule(EnemyStrategicState.CaptureZone, 0.6f,
                "Expanding map control to the next closest relay or site.",
                (s, p) => ResponseCurve.When(s.HasCaptureTarget)),
            // Outmatched overall but not where the fleet is: fight what is in front of it instead of freezing.
            new EnemyStrategicRule(EnemyStrategicState.EngageLocal, 0.55f,
                "Hostiles near the fleet do not outmatch it, so the fleet engages them.",
                (s, p) => ResponseCurve.When(s.HasLocalThreat) *
                          ResponseCurve.AtLeast(s.LocalAdvantage, p.RetreatAdvantage)),
            new EnemyStrategicRule(EnemyStrategicState.AssaultBase, 0.5f,
                "The fleet outmatches the defenders of the hostile base.",
                (s, p) => ResponseCurve.When(!s.IsCenterGuardGoal && s.HasEnemyBaseTarget) *
                          ResponseCurve.AtLeast(s.FleetAdvantage, p.RequiredAttackRatio)),
            new EnemyStrategicRule(EnemyStrategicState.HuntFleet, 0.5f,
                "The objective is the enemy fleet and our team clearly outmatches it.",
                (s, p) => ResponseCurve.When(!s.IsCenterGuardGoal && s.VictoryCondition != BattleVictoryCondition.DestroyOpponentBase &&
                                             s.EnemyShipCount > 0) *
                          ResponseCurve.AtLeast(s.FleetAdvantage, p.RequiredAttackRatio)),
            new EnemyStrategicRule(EnemyStrategicState.HuntFleet, 0.3f,
                "Nothing is left to capture, so the fleet hunts the enemy.",
                (s, p) => ResponseCurve.When(!s.IsCenterGuardGoal && s.EnemyShipCount > 0) *
                          ResponseCurve.AtLeast(s.FleetAdvantage, p.HuntAdvantage)),
            // Both objectives need the base destroyed: destroy-all also waits for every station and building.
            new EnemyStrategicRule(EnemyStrategicState.AssaultBase, 0.2f,
                "No other target remains before the base objective.",
                (s, p) => ResponseCurve.When(!s.IsCenterGuardGoal && s.HasEnemyBaseTarget && s.EnemyShipCount == 0)),
            // Too weak to hunt and nothing to capture: hit structures the enemy left undefended.
            new EnemyStrategicRule(EnemyStrategicState.RaidStructures, 0.1f,
                "The enemy fleet is too strong, so the fleet raids an undefended structure.",
                (s, p) => ResponseCurve.When(s.HasRaidTarget && (!s.IsCenterGuardGoal || s.RaidWhenBehind ||
                    s.HasSecuredCenter && s.HasEconomyRaidTarget && s.OwnShipCount >= 6))),
            new EnemyStrategicRule(EnemyStrategicState.GuardSite, 0.08f,
                "Guard the center or nearby allied mining site.",
                (s, p) => ResponseCurve.When(s.HasGuardSite)),
            new EnemyStrategicRule(EnemyStrategicState.Hold, 0.05f,
                "No valid strategic target is currently available.",
                (s, p) => 1f)
        };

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
            EnemyStrategicRuleFilter filter = new EnemyStrategicRuleFilter(snapshot, profile, captureDetachment,
                allowOffense, assaultRetryWait: !snapshot.MustSpend && AssaultRetrySeconds(now) > 0f,
                wasCapturing: WasIn(EnemyStrategicState.CaptureZone));

            EnemyStrategicRule best = _rules[^1];
            float bestScore = 0f;
            float runnerUp = 0f;
            float lastStateScore = 0f;
            EnemyStrategicRule bestHunt = null;
            float bestHuntScore = 0f;
            foreach (EnemyStrategicRule rule in _rules)
            {
                if (!filter.Allows(rule.State))
                {
                    continue;
                }

                float score = rule.Score(snapshot, profile) * PhaseScale(rule.State, snapshot);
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
                    ? snapshot.OwnShipCount : CalculateCommittedShipCount(state, snapshot, profile),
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
        /// P1c F-c: the group is in a local fight that started at <see cref="EnemyStrategicSnapshot.FightStartLocal"/>,
        /// its live rating fell to that divided by <see cref="LOSING_FIGHT_DROP"/> or less, and it is below
        /// <see cref="EVEN_FIGHT"/>. A steady even fight is not losing.
        /// </summary>
/// <summary>
        /// P5 (user 2026-12-06): the late game, short of the end game, fights for the enemy fleet and base over new
        /// zones: plain expansion weighs <see cref="LATE_CAPTURE_SCALE"/>, hunts and assaults
        /// <see cref="LATE_OFFENSE_SCALE"/>. Must-spend and the end game keep their own order.
        /// </summary>
        public static float PhaseScale(EnemyStrategicState state, EnemyStrategicSnapshot snapshot)
        {
            // Review 2026-12-06: IsLateGame was never true in the 45-min runs (0 of ~1,800 decisions); it means station
            // pressure, not a phase. The real phase: IsLatePhase.
            if (!snapshot.IsLatePhase || snapshot.IsEndGame || snapshot.MustSpend)
            {
                return 1f;
            }

            return state switch
            {
                EnemyStrategicState.CaptureZone when !snapshot.HasThreatenedSite => LATE_CAPTURE_SCALE,
                EnemyStrategicState.HuntFleet or EnemyStrategicState.AssaultBase => LATE_OFFENSE_SCALE,
                _ => 1f
            };
        }

        /// <summary>Seconds until a failed assault may be tried again (<see cref="ASSAULT_RETRY_SECONDS"/>); 0 when free.</summary>
        public float AssaultRetrySeconds(float now) =>
            float.IsNaN(now) || float.IsNaN(_assaultFailedAt) ? 0f :
                Math.Max(0f, ASSAULT_RETRY_SECONDS - (now - _assaultFailedAt));

        /// <summary>A capture group's live local rating is below <see cref="CAPTURE_PULL_BACK_ADVANTAGE"/> in a fight.</summary>
        public static bool IsCaptureFightLost(EnemyStrategicSnapshot snapshot) =>
            snapshot.OwnShipCount > 0 && snapshot.HasLocalThreat && IsCaptureFightLost(snapshot.LocalRaw);

        public static bool IsCaptureFightLost(float raw) => !float.IsNaN(raw) && raw < CAPTURE_PULL_BACK_ADVANTAGE;

        public static bool IsLosingFight(EnemyStrategicSnapshot snapshot) =>
            snapshot.OwnShipCount > 0 && snapshot.HasLocalThreat &&
            IsLosingFight(snapshot.LocalRaw, snapshot.FightStartLocal);

        /// <summary>
        /// The live local rating <paramref name="raw"/> fell to half the fight's start rating
        /// <paramref name="startRaw"/> and below an even fight. No fight under way (<c>NaN</c> start) is never lost.
        /// </summary>
        public static bool IsLosingFight(float raw, float startRaw) =>
            !float.IsNaN(startRaw) && raw < EVEN_FIGHT && raw * LOSING_FIGHT_DROP <= startRaw;

        private static int CalculateCommittedShipCount(
            EnemyStrategicState state,
            EnemyStrategicSnapshot snapshot,
            EnemyAiDifficultyProfile profile)
        {
            int ownShipCount = snapshot.OwnShipCount;
            // G3: the whole fleet goes.
            if (snapshot.MustSpend && state is EnemyStrategicState.HuntFleet or EnemyStrategicState.AssaultBase or
                    EnemyStrategicState.RaidStructures or EnemyStrategicState.CaptureZone)
            {
                return ownShipCount;
            }

            if (state == EnemyStrategicState.DefendBase)
            {
                if (snapshot.IsStationCritical)
                {
                    return ownShipCount;
                }
                // A raid is answered with a detachment sized to it; the rest keeps its fight.
                float share = Math.Min(1f, Math.Max(MIN_DEFENSE_SHARE, snapshot.BaseThreatRatio * DEFENSE_MARGIN));
                return Math.Max(1, Math.Min(ownShipCount, (int)Math.Ceiling(ownShipCount * (decimal)share)));
            }

            if (state == EnemyStrategicState.RebuildFleet)
            {
                return 0;
            }

            if (state is EnemyStrategicState.GuardSite or EnemyStrategicState.Consolidate)
            {
                return ownShipCount;
            }
            // S4: the end game sends the whole fleet against the base.
            if (state == EnemyStrategicState.AssaultBase && snapshot.IsEndGame)
            {
                return ownShipCount;
            }

            if (state == EnemyStrategicState.RaidStructures && snapshot.HasSecuredCenter)
            {
                return 2;
            }

            if (state == EnemyStrategicState.AssaultBase && snapshot.HasSecuredCenter)
            {
                return Math.Min(ownShipCount, Math.Max(EnemyFactionModel.MINIMUM_ASSAULT_CAPITALS, ownShipCount - 1));
            }

            int maxCommitment = ownShipCount;
            if (ownShipCount >= 3 && state is EnemyStrategicState.AssaultBase or EnemyStrategicState.HuntFleet)
            {
                maxCommitment--;
            }

            return Math.Max(1, Math.Min(maxCommitment,
                (int)Math.Ceiling(ownShipCount * (decimal)profile.CommittedFleetRatio)));
        }
    }
}
