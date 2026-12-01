using System;
using EmpireAtWar.Mvc;

namespace EmpireAtWar.Entities.EnemyFaction.Models
{
    public enum EnemyProductionCategory
    {
        None = 0,
        Ship = 1,
        Mining = 2,
        Defense = 3,
        Level = 4,
        Research = 5,
        SecondStation = 6,
        SecondStationLevel = 7
    }

    public readonly struct EnemyProductionSnapshot
    {
        public EnemyStrategicState StrategicState { get; }
        public int MiningFacilityCount { get; }
        public int ShipCount { get; }
        public int ShipsOrdered { get; }
        public int DefensePlatformCount { get; }
        public int CurrentFactionLevel { get; }
        public int MiningFacilityTarget { get; }
        public int DefensePlatformTarget { get; }
        public bool HasMiningOption { get; }
        public bool HasShipOption { get; }
        public bool CanBuildShip { get; }
        public bool CanBuildMining { get; }
        public bool CanBuildDefense { get; }
        public bool HasLevelUpOption { get; }
        public bool CanLevelUp { get; }

        /// <summary>An unlocked, not yet queued research tier that raises income is affordable.</summary>
        public bool CanResearchIncome { get; }

        /// <summary>An unlocked, not yet queued combat research tier is affordable.</summary>
        public bool CanResearchCombat { get; }

        /// <summary>At least one ship type (not squadron) is unlocked and within its limits.</summary>
        public bool CanOrderShips { get; }
        public bool IsStationCritical { get; }

        public bool CanResearchPriorityIncome { get; }

        public EnemyProductionSnapshot(
            EnemyStrategicState strategicState,
            int miningFacilityCount,
            int shipCount,
            int shipsOrdered,
            int defensePlatformCount,
            int currentFactionLevel,
            int miningFacilityTarget,
            int defensePlatformTarget,
            bool hasMiningOption,
            bool hasShipOption,
            bool canBuildShip,
            bool canBuildMining,
            bool canBuildDefense,
            bool hasLevelUpOption,
            bool canLevelUp,
            bool canResearchIncome = false,
            bool canResearchCombat = false,
            bool canOrderShips = true,
            bool isStationCritical = false,
            bool canResearchPriorityIncome = false)
        {
            StrategicState = strategicState;
            MiningFacilityCount = miningFacilityCount;
            ShipCount = shipCount;
            ShipsOrdered = shipsOrdered;
            DefensePlatformCount = defensePlatformCount;
            CurrentFactionLevel = currentFactionLevel;
            MiningFacilityTarget = miningFacilityTarget;
            DefensePlatformTarget = defensePlatformTarget;
            HasMiningOption = hasMiningOption;
            HasShipOption = hasShipOption;
            CanBuildShip = canBuildShip;
            CanBuildMining = canBuildMining;
            CanBuildDefense = canBuildDefense;
            HasLevelUpOption = hasLevelUpOption;
            CanLevelUp = canLevelUp;
            CanResearchIncome = canResearchIncome;
            CanResearchCombat = canResearchCombat;
            CanOrderShips = canOrderShips;
            IsStationCritical = isStationCritical;
            CanResearchPriorityIncome = canResearchPriorityIncome;
        }
    }

    public sealed class EnemyProductionDecisionModel : Model
    {
        private const int MINIMUM_FLEET_SIZE = 3;
        private const int SHIP_ORDERS_PER_LEVEL = 1;
        /// <summary>Priority penalty (lower builds first) for a ship that does not fit the free unit capacity.</summary>
        private const float NO_FIT_SAVING_PRIORITY_SCALE = 2f;

        /// <summary>Squadrons do not count toward the fleet, so a fleet below the minimum must buy ships.</summary>
        public bool NeedsMinimumFleet(int shipCount) => shipCount < MINIMUM_FLEET_SIZE;

        /// <summary>
        /// Balance priority of the fallback ship choice (critical, fitting and capital paths); normal buying follows the
        /// fleet plan. The flagship shortcut is gone: it matched most capitals of some factions (2026-12-01), and the
        /// fleet plan's SuperHeavy job buys dreadnoughts.
        /// </summary>
        /// <param name="fitsCapacity">
        /// False: the ship does not fit the free unit capacity. It may still be saved for (dreadnoughts, battlecruisers
        /// are built for the future), at <see cref="NO_FIT_SAVING_PRIORITY_SCALE"/> × its balance priority, so a
        /// fitting ship ranks before it (W34, W46).
        /// </param>
        public float CalculateShipPriority(
            EnemyStrategicState state,
            int shipCount,
            int reservedCount,
            int buildTime,
            int unitCapacity,
            float combatValuePerCredit = 1f,
            bool fitsCapacity = true)
        {
            bool needsQuickShips = shipCount < MINIMUM_FLEET_SIZE ||
                state == EnemyStrategicState.CaptureZone ||
                state == EnemyStrategicState.RebuildFleet;
            int weight = needsQuickShips
                ? Math.Max(1, buildTime)
                : Math.Max(1, unitCapacity);

            // Balance the active and queued fleet; lower priority values build first. Value per credit scales the
            // balance, so strong ships are built more often and a quick but weak unit never wins on build time alone.
            float priority = (reservedCount + 1f) * weight / combatValuePerCredit;
            return fitsCapacity ? priority : priority * NO_FIT_SAVING_PRIORITY_SCALE;
        }

        public EnemyProductionCategory Evaluate(EnemyProductionSnapshot snapshot)
        {
            if (snapshot.MiningFacilityCount < 0)
                throw new ArgumentOutOfRangeException(nameof(snapshot.MiningFacilityCount));

            bool needsMining = snapshot.MiningFacilityCount < snapshot.MiningFacilityTarget && snapshot.HasMiningOption;
            if (snapshot.CanResearchPriorityIncome && !snapshot.IsStationCritical)
                return EnemyProductionCategory.Research;

            if (needsMining && (snapshot.CanBuildMining || !snapshot.IsStationCritical))
                return snapshot.CanBuildMining ? EnemyProductionCategory.Mining : EnemyProductionCategory.None;

            if (snapshot.IsStationCritical)
                return snapshot.CanBuildShip ? EnemyProductionCategory.Ship : EnemyProductionCategory.None;

            if (IsLevelDue(snapshot))
                return snapshot.CanLevelUp ? EnemyProductionCategory.Level : EnemyProductionCategory.None;

            if (NeedsMinimumFleet(snapshot.ShipCount) && snapshot.CanOrderShips && snapshot.HasShipOption)
                return snapshot.CanBuildShip ? EnemyProductionCategory.Ship : EnemyProductionCategory.None;

            if (snapshot.CanResearchIncome)
                return EnemyProductionCategory.Research;

            if (snapshot.DefensePlatformCount < snapshot.DefensePlatformTarget && snapshot.CanBuildDefense)
                return EnemyProductionCategory.Defense;

            if (snapshot.CanResearchCombat)
                return EnemyProductionCategory.Research;

            if (snapshot.HasShipOption)
                return snapshot.CanBuildShip ? EnemyProductionCategory.Ship : EnemyProductionCategory.None;

            if (snapshot.CanBuildDefense)
                return EnemyProductionCategory.Defense;

            if (snapshot.CanLevelUp)
                return EnemyProductionCategory.Level;

            return EnemyProductionCategory.None;
        }

        /// <summary>
        /// Level 1 always upgrades first. From level 2 a level is due once enough ships were ordered, but never while
        /// the fleet is below <see cref="MINIMUM_FLEET_SIZE"/>: orders never drop when ships die, so a wiped fleet would
        /// otherwise wait for the upgrade instead of rebuilding (P2).
        /// </summary>
        public bool IsLevelDue(EnemyProductionSnapshot snapshot) =>
            snapshot.HasLevelUpOption &&
            (snapshot.CurrentFactionLevel == 1 ||
             snapshot.StrategicState != EnemyStrategicState.DefendBase &&
             (!snapshot.CanOrderShips ||
              !NeedsMinimumFleet(snapshot.ShipCount) &&
              snapshot.ShipsOrdered >= snapshot.CurrentFactionLevel * SHIP_ORDERS_PER_LEVEL));
    }
}
