using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.EnemyAi
{
    public readonly struct EnemyStrategicSnapshot
    {
        public BattleVictoryCondition VictoryCondition { get; }
        public EnemyAiDifficulty Difficulty { get; }
        public int OwnShipCount { get; }
        public int EnemyShipCount { get; }
        public bool HasCaptureTarget { get; }
        public bool HasEnemyBaseTarget { get; }
        public bool HasOwnBase { get; }
        public int OwnedCapturableZoneCount { get; }
        public bool HasThreatenedSite { get; }
        public bool HasStationPressure { get; }
        public bool HasSafeRetreat { get; }

        /// <summary>A known hostile ship or squadron is within engagement range of the fleet.</summary>
        public bool HasLocalThreat { get; }

        /// <summary>A visible hostile structure (not a base) has defenders this group can beat.</summary>
        public bool HasRaidTarget { get; }
        public bool HasEconomyRaidTarget { get; }
        /// <summary>Every own ship is within <see cref="FleetCohesion.RADIUS"/> of the fleet's anchor ship.</summary>
        public bool IsRegrouped { get; }

        /// <summary>Own fleet strength over the focused enemy team's fleet; 1 is an even fight.</summary>
        public float FleetAdvantage { get; }

        /// <summary>Strength of hostiles near the own base over the own fleet; 0 when none are near.</summary>
        public float BaseThreatRatio { get; }

        /// <summary>Own fleet strength over hostiles near the fleet; the clamp maximum when none are near.</summary>
        public float LocalAdvantage { get; }
        public float LocalRaw { get; }
        public float FleetRaw { get; }
        public bool RecoveryMode { get; }
        public bool HasGuardSite { get; }
        public bool IsCenterGuardGoal { get; }
        public bool CanAssaultBase { get; }
        public bool CanHuntFleet { get; }
        public bool HasSecuredCenter { get; }

        /// <summary>
        /// The group is away from the station and every held zone, a gathering point exists and nothing blocks the
        /// way back: an outmatched local fight is left instead of fought to the last ship.
        /// </summary>
        public bool CanDisengage { get; }

        /// <summary>
        /// The team holds fewer zones than an enemy and this force has no zone it can take: it sabotages known
        /// hostile income instead of waiting at its gathering point.
        /// </summary>
        public bool RaidWhenBehind { get; }
        /// <summary>Nothing to capture, and the raid target stands in a hostile-held zone (outer or center): sabotage.</summary>
        public bool HasSabotageTarget { get; }

        /// <summary>The station is losing hull fast enough that the whole fleet must defend it.</summary>
        public bool IsStationCritical { get; }

        /// <summary>
        /// Outside the opening, by situation (W48): a team station is under pressure or a hostile armada threatens a
        /// team asset. Capture and raid then need fleet advantage at the retreat line.
        /// </summary>
        public bool IsLateGame { get; }

        /// <summary>
        /// False while the group retreats and has not reached its gathering point: the retreat stays latched (W49).
        /// </summary>
        public bool HasReachedRetreatPoint { get; }

        /// <summary>
        /// End game by situation, never the clock: station at the top level and the unit cap full or an assault surplus
        /// banked. The center no longer holds the fleet back and the whole fleet assaults.
        /// </summary>
        public bool IsEndGame { get; }

        /// <summary>Allied human ships fight at the focused hostile station: the fleet joins their assault.</summary>
        public bool JoinsAllyAssault { get; }

        /// <summary>
        /// Plan-vs-actual loss exchange against the focused hostile team (W67), already multiplied into
        /// <see cref="LocalAdvantage"/>, <see cref="FleetAdvantage"/> and their raw values; 1 without fights.
        /// </summary>
        public float TradeCorrection { get; }

        /// <summary>
        /// Phase of the group's hit-and-run cycle. While it runs the strike ships pull back and return on their own,
        /// so an outmatched local fight does not make the whole group disengage.
        /// </summary>
        public EnemyStrikePhase StrikePhase { get; }

        /// <summary>
        /// G9: live strength mark of this force over the known focus-team ships; 1 is even, the clamp maximum when none
        /// are known. Advises only (low weight): it feeds the full-cap landing (G4), never vetoes a decision.
        /// </summary>
        public float StrengthRatio { get; }

        /// <summary>
        /// G3: the paid reserve is full and the money pays a fleet replacement: the force always attacks, losses accepted.
        /// </summary>
        public bool MustSpend { get; }

        /// <summary>
        /// P1c F-c: the live local rating when the group's current local fight began; NaN outside a fight.
        /// </summary>
        public float FightStartLocal { get; }

        /// <summary>
        /// P5: the battle's late phase (own station at <c>LATE_PHASE_LEVEL</c> or past <c>LATE_PHASE_SECONDS</c>), for the
        /// phase weights. Not <see cref="IsLateGame"/>, which means station pressure or an outmatching armada.
        /// </summary>
        public bool IsLatePhase { get; }

        /// <summary>
        /// H1: the hunt would be fought inside the base target's gun reach: the hunt target (or, with none visible, the
        /// remembered enemy fleet) stands inside the focus enemy's base guns. False with neither.
        /// </summary>
        public bool EnemyFleetAtBase { get; }

        /// <summary>
        /// J1: the station's defense holds and a home guard keeps the detachment: this main force is released from the
        /// station defense and follows the normal rules (base assault and must-spend stay blocked by the pressure).
        /// </summary>
        public bool StrikesBack { get; }

        /// <summary>J1: this group is the home guard: while the defense holds it is the station's whole detachment.</summary>
        public bool IsHomeGuard { get; }

        public EnemyStrategicSnapshot(
            BattleVictoryCondition victoryCondition,
            EnemyAiDifficulty difficulty,
            int ownShipCount,
            int enemyShipCount,
            int ownedCapturableZoneCount,
            float fleetAdvantage,
            float baseThreatRatio,
            bool hasCaptureTarget,
            bool hasEnemyBaseTarget,
            bool hasOwnBase,
            bool hasThreatenedSite = false,
            float localAdvantage = CombatMatchup.MAX_ADVANTAGE,
            bool hasLocalThreat = false,
            bool hasRaidTarget = false,
            bool isRegrouped = true,
            bool hasStationPressure = false,
            bool hasSafeRetreat = true,
            bool hasEconomyRaidTarget = false,
            float localRaw = float.NaN, float fleetRaw = float.NaN, bool recoveryMode = false,
            bool isStationCritical = false, bool hasGuardSite = false, bool isCenterGuardGoal = false,
            bool canAssaultBase = false, bool canHuntFleet = false, bool hasSecuredCenter = false,
            bool canDisengage = false, bool raidWhenBehind = false, bool isLateGame = false,
            bool hasReachedRetreatPoint = true, float tradeCorrection = 1f, bool isEndGame = false,
            bool joinsAllyAssault = false, EnemyStrikePhase strikePhase = EnemyStrikePhase.Idle,
            float strengthRatio = CombatMatchup.MAX_ADVANTAGE, bool mustSpend = false,
            float fightStartLocal = float.NaN, bool isLatePhase = false, bool hasSabotageTarget = false,
            bool enemyFleetAtBase = false, bool strikesBack = false, bool isHomeGuard = false)
        {
            StrikesBack = strikesBack;
            IsHomeGuard = isHomeGuard;
            EnemyFleetAtBase = enemyFleetAtBase;
            HasSabotageTarget = hasSabotageTarget;
            FightStartLocal = fightStartLocal;
            IsLatePhase = isLatePhase;
            StrengthRatio = strengthRatio;
            MustSpend = mustSpend;
            StrikePhase = strikePhase;
            IsEndGame = isEndGame;
            JoinsAllyAssault = joinsAllyAssault;
            IsLateGame = isLateGame;
            HasReachedRetreatPoint = hasReachedRetreatPoint;
            TradeCorrection = tradeCorrection;
            CanDisengage = canDisengage;
            RaidWhenBehind = raidWhenBehind;
            IsStationCritical = isStationCritical;
            VictoryCondition = victoryCondition;
            Difficulty = difficulty;
            OwnShipCount = ownShipCount;
            EnemyShipCount = enemyShipCount;
            HasCaptureTarget = hasCaptureTarget;
            HasEnemyBaseTarget = hasEnemyBaseTarget;
            HasOwnBase = hasOwnBase;
            OwnedCapturableZoneCount = ownedCapturableZoneCount;
            FleetAdvantage = fleetAdvantage;
            BaseThreatRatio = baseThreatRatio;
            LocalAdvantage = localAdvantage;
            LocalRaw = float.IsNaN(localRaw) ? localAdvantage : localRaw;
            FleetRaw = float.IsNaN(fleetRaw) ? fleetAdvantage : fleetRaw;
            RecoveryMode = recoveryMode;
            HasGuardSite = hasGuardSite;
            IsCenterGuardGoal = isCenterGuardGoal;
            CanAssaultBase = canAssaultBase;
            CanHuntFleet = canHuntFleet;
            HasSecuredCenter = hasSecuredCenter;
            HasThreatenedSite = hasThreatenedSite;
            HasLocalThreat = hasLocalThreat;
            HasRaidTarget = hasRaidTarget;
            HasEconomyRaidTarget = hasEconomyRaidTarget;
            IsRegrouped = isRegrouped;
            HasStationPressure = hasStationPressure;
            HasSafeRetreat = hasSafeRetreat;
        }

        private EnemyStrategicSnapshot(EnemyStrategicSnapshot source, EnemyStrikePhase strikePhase)
        {
            this = source;
            StrikePhase = strikePhase;
        }

        /// <summary>The same snapshot with the hit-and-run phase the group is in this decision.</summary>
        public EnemyStrategicSnapshot WithStrikePhase(EnemyStrikePhase strikePhase) =>
            new EnemyStrategicSnapshot(this, strikePhase);
    }
}
