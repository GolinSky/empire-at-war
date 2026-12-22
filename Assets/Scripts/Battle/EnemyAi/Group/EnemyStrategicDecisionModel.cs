using EmpireAtWar.Core;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// One group's decision: its <see cref="EnemyGroupStateMachine"/> scores the rules of every allowed
    /// <see cref="EnemyGroupState"/> and picks the state. Strength checks use
    /// <see cref="EnemyStrategicSnapshot.FleetAdvantage"/>, which comes from the damage matrix, not ship counts.
    /// </summary>
    public sealed class EnemyStrategicDecisionModel : Model
    {
        public const float MIN_STATE_SECONDS = 8f;
        /// <summary>Fleet advantage, as a multiple of the attack ratio, at which attacking outranks capturing.</summary>
        public const float PRESS_ADVANTAGE_SCALE = 2f;
        /// <summary>Smallest fleet share sent to defend a base that is not yet critical.</summary>
        public const float MIN_DEFENSE_SHARE = 0.34f;
        /// <summary>Defenders sent per unit of attacker strength, so the detachment outmatches the raid.</summary>
        public const float DEFENSE_MARGIN = 1.5f;
        /// <summary>
        /// A new capture or raid under a local fight needs this multiple of the retreat line locally, so the group does
        /// not disengage on arrival (2026-11-29 F6: capture groups retreated 4–12 s after they were sent).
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

        private readonly EnemyGroupStateMachine _machine = new EnemyGroupStateMachine();

        public float StateHeldSeconds => _machine.StateHeldSeconds;
        public bool SwitchHeld => _machine.SwitchHeld;
        public EnemyStateBypass Bypass => _machine.Bypass;
        public EnemyStrategicState BlockedState => _machine.BlockedState;
        public float BestScore => _machine.BestScore;
        public float RunnerUpScore => _machine.RunnerUpScore;
        /// <summary>The last decision refused a new raid because of the hostiles near the group.</summary>
        public bool RaidRefused => _machine.RaidRefused;

        public EnemyStrategicDecision Evaluate(EnemyStrategicSnapshot snapshot, bool captureDetachment = false,
            bool allowOffense = true, float now = float.NaN, bool commit = true) =>
            _machine.Evaluate(snapshot, captureDetachment, allowOffense, now, commit);

        /// <summary>
        /// P5 (user 2026-12-06): the late game, short of the end game, fights for the enemy fleet and base over new
        /// zones: plain expansion weighs <see cref="LATE_CAPTURE_SCALE"/>, hunts and assaults
        /// <see cref="LATE_OFFENSE_SCALE"/>. Must-spend and the end game keep their own order.
        /// </summary>
        public static float PhaseScale(EnemyStrategicState state, EnemyStrategicSnapshot snapshot) =>
            EnemyGroupStateMachine.State(state).PhaseScale(snapshot);

        /// <summary>Seconds until a failed assault may be tried again (<see cref="ASSAULT_RETRY_SECONDS"/>); 0 when free.</summary>
        public float AssaultRetrySeconds(float now) => _machine.AssaultRetrySeconds(now);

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
    }
}
