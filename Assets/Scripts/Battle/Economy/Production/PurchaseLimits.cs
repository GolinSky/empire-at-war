using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Economy
{
    /// <summary>Purchase limits the human production queue and the AI build queue share.</summary>
    /// <summary>Purchase limits the human production queue and the AI build queue share.</summary>
    public static class PurchaseLimits
    {
        public const int MAX_ACTIVE_PIPELINES = 7;
        private const int STANDARD_UNIT_QUEUE_LIMIT = 10;

        /// <summary>A request fits when it already has a pipeline or a pipeline is free.</summary>
        public static bool HasPipelineFor(bool hasPipeline, int activePipelines) =>
            hasPipeline || activePipelines < MAX_ACTIVE_PIPELINES;

        internal static int GetQueueLimit(UnitRequest unitRequest) =>
            GetQueueLimit(unitRequest.FactionData, unitRequest is ShipUnitRequest or SquadronUnitRequest);

        /// <summary>Per-type queue limit; <paramref name="isCombatUnit"/> = ship or squadron. Shared with the AI (W69).</summary>
        internal static int GetQueueLimit(FactionData data, bool isCombatUnit)
        {
            if (data.MaxCount <= 1 || !isCombatUnit)
                return data.MaxCount;

            return data.IsUnique ? 1 : STANDARD_UNIT_QUEUE_LIMIT;
        }

        /// <summary>Ships and squadrons count against population; structures never do.</summary>
        public static bool UsesCapacity(UnitRequest request) =>
            request is ShipUnitRequest || request is SquadronUnitRequest;

        public static bool IsUniqueRequest(UnitRequest unitRequest, out UnitTypeId unitType)
        {
            switch (unitRequest)
            {
                case ShipUnitRequest ship:
                    unitType = UnitTypeId.Ship(ship.Key);
                    break;
                case SquadronUnitRequest squadron:
                    unitType = UnitTypeId.Squadron(squadron.Key);
                    break;
                default:
                    unitType = default;
                    return false;
            }

            return unitRequest.FactionData.IsUnique;
        }
    }
}
