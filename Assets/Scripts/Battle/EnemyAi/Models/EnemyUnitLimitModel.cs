using System.Collections.Generic;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Core;

namespace EmpireAtWar.Battle.EnemyAi
{
    public sealed class EnemyUnitLimitModel : Model
    {
        private readonly Dictionary<UnitLimitKey, int> _reservedCounts =
            new Dictionary<UnitLimitKey, int>();
        private readonly HashSet<UnitRequest> _deployed = new HashSet<UnitRequest>();

        /// <summary>Population of every paid combat unit: in production, held in reserve or on the map.</summary>
        public int CurrentUnitCapacity { get; private set; }
        /// <summary>Population of combat units on the map; only this is held to the fleet cap.</summary>
        public int DeployedUnitCapacity { get; private set; }
        public int ShipOrdersCount { get; private set; }
        public int ReleaseVersion { get; private set; }

        public void RecordShipOrder()
        {
            ShipOrdersCount++;
        }

        public void CancelShipOrder()
        {
            ShipOrdersCount--;
        }

        /// <summary>
        /// Reserves a purchase under the human limits (D6, W69): see <see cref="EnemyPurchaseMath.GetPurchaseLimit"/> and
        /// <see cref="EnemyPurchaseMath.GetCapacity"/>. The AI takes the population slot at purchase, not at deployment.
        /// </summary>
        public bool TryReserve(UnitRequest request, int maxUnitCapacity)
        {
            bool isCombatUnit = IsCombatUnit(request);
            return TryReserve(UnitLimitKey.From(request), EnemyPurchaseMath.GetPurchaseLimit(request.FactionData, isCombatUnit),
                EnemyPurchaseMath.GetCapacity(request.FactionData, isCombatUnit), maxUnitCapacity);
        }

        /// <summary>Takes a reservation for a unit restored from a save, which already passed the limits once.</summary>
        public void Adopt(UnitRequest request) =>
            Adopt(UnitLimitKey.From(request), EnemyPurchaseMath.GetCapacity(request.FactionData, IsCombatUnit(request)));

        public void Release(UnitRequest request)
        {
            int capacity = EnemyPurchaseMath.GetCapacity(request.FactionData, IsCombatUnit(request));
            if (_deployed.Remove(request))
            {
                DeployedUnitCapacity = System.Math.Max(0, DeployedUnitCapacity - capacity);
            }

            Release(UnitLimitKey.From(request), capacity);
        }

        /// <summary>The unit landed on the map: its population now counts against the live fleet cap.</summary>
        public void MarkDeployed(UnitRequest request)
        {
            if (!_deployed.Add(request))
            {
                return;
            }

            DeployedUnitCapacity += EnemyPurchaseMath.GetCapacity(request.FactionData, IsCombatUnit(request));
        }

        private static bool IsCombatUnit(UnitRequest request) => PurchaseLimits.UsesCapacity(request);

        public bool TryReserve(
            UnitLimitKey unitId,
            int maxCount,
            int unitCapacity,
            int maxUnitCapacity)
        {
            if (!CanReserve(unitId, maxCount, unitCapacity, maxUnitCapacity))
            {
                return false;
            }

            int reservedCount = GetReservedCount(unitId);
            _reservedCounts[unitId] = reservedCount + 1;
            CurrentUnitCapacity += unitCapacity;
            return true;
        }

        public bool CanReserve(
            UnitLimitKey unitId,
            int maxCount,
            int unitCapacity,
            int maxUnitCapacity)
        {
            return GetReservedCount(unitId) < maxCount &&
                CurrentUnitCapacity + unitCapacity <= maxUnitCapacity;
        }

        public bool CanReserve<TRequest>(
            string requestId,
            int maxCount,
            int unitCapacity,
            int maxUnitCapacity)
        {
            return CanReserve(
                UnitLimitKey.For<TRequest>(requestId),
                maxCount,
                unitCapacity,
                maxUnitCapacity);
        }

        /// <summary>Takes a reservation for a unit restored from a save, which already passed the limits once.</summary>
        public void Adopt(UnitLimitKey unitId, int unitCapacity)
        {
            _reservedCounts[unitId] = GetReservedCount(unitId) + 1;
            CurrentUnitCapacity += unitCapacity;
        }

        public void Release(UnitLimitKey unitId, int unitCapacity)
        {
            int reservedCount = GetReservedCount(unitId);
            if (reservedCount == 0)
            {
                return;
            }

            if (reservedCount == 1)
            {
                _reservedCounts.Remove(unitId);
            }
            else
            {
                _reservedCounts[unitId] = reservedCount - 1;
            }

            CurrentUnitCapacity = System.Math.Max(
                0,
                CurrentUnitCapacity - unitCapacity);
            ReleaseVersion++;
        }

        public int GetReservedCount(UnitLimitKey unitId)
        {
            return _reservedCounts.TryGetValue(unitId, out int count) ? count : 0;
        }

        public int GetReservedCount<TRequest>(string requestId)
        {
            return GetReservedCount(UnitLimitKey.For<TRequest>(requestId));
        }

        public void Reset()
        {
            _reservedCounts.Clear();
            _deployed.Clear();
            CurrentUnitCapacity = 0;
            DeployedUnitCapacity = 0;
            ShipOrdersCount = 0;
            ReleaseVersion = 0;
        }
    }
}
