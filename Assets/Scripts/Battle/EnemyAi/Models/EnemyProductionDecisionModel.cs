using System;
using EmpireAtWar.Core;

namespace EmpireAtWar.Battle.EnemyAi
{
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
            {
                throw new ArgumentOutOfRangeException(nameof(snapshot.MiningFacilityCount));
            }

            bool needsMining = snapshot.MiningFacilityCount < snapshot.MiningFacilityTarget && snapshot.HasMiningOption;
            if (snapshot.CanResearchPriorityIncome && !snapshot.IsStationCritical)
            {
                return EnemyProductionCategory.Research;
            }

            if (needsMining && (snapshot.CanBuildMining || !snapshot.IsStationCritical))
            {
                return snapshot.CanBuildMining ? EnemyProductionCategory.Mining : EnemyProductionCategory.None;
            }

            if (snapshot.IsStationCritical)
            {
                return snapshot.CanBuildShip ? EnemyProductionCategory.Ship : EnemyProductionCategory.None;
            }

            if (IsLevelDue(snapshot))
            {
                return snapshot.CanLevelUp ? EnemyProductionCategory.Level : EnemyProductionCategory.None;
            }

            if (NeedsMinimumFleet(snapshot.ShipCount) && snapshot.CanOrderShips && snapshot.HasShipOption)
            {
                return snapshot.CanBuildShip ? EnemyProductionCategory.Ship : EnemyProductionCategory.None;
            }

            if (snapshot.CanResearchIncome)
            {
                return EnemyProductionCategory.Research;
            }

            if (snapshot.DefensePlatformCount < snapshot.DefensePlatformTarget && snapshot.CanBuildDefense)
            {
                return EnemyProductionCategory.Defense;
            }

            if (snapshot.CanResearchCombat)
            {
                return EnemyProductionCategory.Research;
            }

            if (snapshot.HasShipOption)
            {
                return snapshot.CanBuildShip ? EnemyProductionCategory.Ship : EnemyProductionCategory.None;
            }

            if (snapshot.CanBuildDefense)
            {
                return EnemyProductionCategory.Defense;
            }

            if (snapshot.CanLevelUp)
            {
                return EnemyProductionCategory.Level;
            }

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
