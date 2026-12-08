using System;
using EmpireAtWar.Battle.Economy;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>AI purchase limits, population and reserve money: the human rules the AI production follows.</summary>
    public static class EnemyPurchaseMath
    {
        /// <summary>
        /// Like a human, the AI may buy past the fleet cap into a held reserve, up to this many fleets beyond it
        /// (user 2026-11-26); reserve units deploy only into live capacity. User 2026-12-08: three fleets (purchase limit
        /// 4 × the live cap, 480 at 120).
        /// </summary>
        public const int RESERVE_FLEETS = 3;

        /// <summary>
        /// The human purchase limit (<c>ProductionModel.IsUnitLimitReached</c>): a ship or squadron type has none
        /// except a unique one (hero, dreadnought), which exists once while queued, held or alive; a structure is limited to its
        /// <see cref="FactionData.MaxCount"/> queued or built; research and upgrades to <see cref="FactionData.MaxCount"/>
        /// in production, as the human queue limit.
        /// </summary>
        /// <param name="isCombatUnit">Ship or squadron.</param>
        public static int GetPurchaseLimit(FactionData data, bool isCombatUnit) =>
            !isCombatUnit ? data.MaxCount : data.IsUnique ? 1 : int.MaxValue;

        /// <summary>Total population the AI may pay for: the fleet cap plus <see cref="RESERVE_FLEETS"/> fleets.</summary>
        public static int GetPurchaseCapacityLimit(int maxUnitCapacity) => maxUnitCapacity * (1 + RESERVE_FLEETS);

        /// <summary>Only ships and squadrons use population, as for a human (<c>PurchaseLimits.UsesCapacity</c>).</summary>
        public static int GetCapacity(FactionData data, bool isCombatUnit) => isCombatUnit ? data.UnitCapacity : 0;

        /// <summary>P6 rule: the whole price of a choice that fits; at the cap a replacement's price while fighting, else none.</summary>
        public static float SelectShipReserve(float choicePrice, bool choiceFits, bool fleetFighting,
            float replacementPrice) =>
            choiceFits ? choicePrice : fleetFighting ? Math.Min(choicePrice, replacementPrice) : 0f;

        /// <summary>A ship of <paramref name="unitCapacity"/> fits once the largest own ship type is lost.</summary>
        public static bool FitsAfterOneLoss(int unitCapacity, int freeCapacity, int largestOwnCapacity) =>
            unitCapacity <= freeCapacity + largestOwnCapacity;
    }
}
