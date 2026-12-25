using System;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Entities.Structures;
using System.Collections.Generic;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// <see cref="EnemyProductionStrategy"/>'s purchase rules: unlock level, price, queue and purchase limits, free
    /// capacity and the reserved counts of each unit kind.
    /// </summary>
    internal sealed class EnemyPurchaseRules
    {
        /// <summary><see cref="GetShipBuyBlock"/> causes, as the telemetry rows name them.</summary>
        internal const string BLOCK_ROOM = "room";
        internal const string BLOCK_WAITING_BUILD = "waitingBuild";
        internal const string BLOCK_QUEUE = "queue";
        internal const string BLOCK_REBUY = "rebuyHeld";
        internal const string BLOCK_NONE = "none";
        /// <summary>Run H: battle seconds a cancelled ship type stays unbuyable (<see cref="IsRebuyHeld"/>).</summary>
        internal const float CANCELLED_UNIT_REBUY_SECONDS = 120f;

        /// <summary>Ship request id → battle time this AI last cancelled a queued order of it.</summary>
        private readonly Dictionary<string, float> _cancelledAt = new Dictionary<string, float>();
        private readonly IEnemyPurchaseProcessor _purchaseProcessor;
        private readonly IEconomyModelObserver _economyModel;
        private readonly IProductionAccess _productionAccess;
        private readonly EnemyFactionModel _factionModel;
        private readonly PlayerSlot _owner;
        private readonly EnemyUnitLimitModel _unitLimitModel;
        private readonly BattleRules _battleRules;
        private readonly UnitCombatProfileCatalog _profileCatalog;
        private readonly EnemyUnitUnlocks _unlocks;

        internal EnemyPurchaseRules(
            IEnemyPurchaseProcessor purchaseProcessor,
            IEconomyModelObserver economyModel,
            IProductionAccess productionAccess,
            EnemyFactionModel factionModel,
            PlayerSlot owner,
            EnemyUnitLimitModel unitLimitModel,
            BattleRules battleRules,
            UnitCombatProfileCatalog profileCatalog,
            EnemyUnitUnlocks unlocks)
        {
            _purchaseProcessor = purchaseProcessor;
            _economyModel = economyModel;
            _productionAccess = productionAccess;
            _factionModel = factionModel;
            _owner = owner;
            _unitLimitModel = unitLimitModel;
            _battleRules = battleRules;
            _profileCatalog = profileCatalog;
            _unlocks = unlocks;
        }

        /// <summary>Population the AI may pay for: the fleet cap plus the held reserve.</summary>
        internal int PurchaseCapacityLimit =>
            EnemyPurchaseMath.GetPurchaseCapacityLimit(_battleRules.MaxUnitCapacity);

        internal bool CanReserve<TRequest>(string requestId, FactionData data, bool ignoreUsedCapacity = false)
        {
            bool isCombatUnit = typeof(TRequest) == typeof(ShipUnitRequest) || typeof(TRequest) == typeof(SquadronUnitRequest);
            // The per-type queue and purchase limits are the human ones (W69, D6).
            return _purchaseProcessor.CanQueue(requestId, PurchaseLimits.GetQueueLimit(data, isCombatUnit)) &&
                (typeof(TRequest) != typeof(ShipUnitRequest) ||
                 !_purchaseProcessor.HasWaitingBuild(requestId) && !IsRebuyHeld(requestId)) &&
                _unitLimitModel.GetReservedCount<TRequest>(requestId) <
                    EnemyPurchaseMath.GetPurchaseLimit(data, isCombatUnit) &&
                EnemyPurchaseMath.GetCapacity(data, isCombatUnit) <= PurchaseCapacityLimit -
                    (ignoreUsedCapacity ? 0 : _unitLimitModel.CurrentUnitCapacity);
        }

        /// <summary>
        /// Run H: a ship order this AI cancelled (<see cref="EnemyOrderUpgradePurchase"/>) is not bought again by any
        /// path for <see cref="CANCELLED_UNIT_REBUY_SECONDS"/>, so buy → cancel → buy cannot loop.
        /// </summary>
        internal void NoteCancelled(string shipRequestId) => _cancelledAt[shipRequestId] = BattleClock.CurrentElapsed;

        internal bool IsRebuyHeld(string shipRequestId) =>
            _cancelledAt.TryGetValue(shipRequestId, out float cancelledAt) &&
            BattleClock.CurrentElapsed - cancelledAt < CANCELLED_UNIT_REBUY_SECONDS;

        /// <summary>The ship or wing may be ordered now (<see cref="EnemyUnitUnlocks.IsUnlocked"/>: level and dock).</summary>
        internal bool IsAvailable(UnitTypeId unit, FactionData data) => _unlocks.IsUnlocked(unit, data);

        /// <summary>Only the missing Merchant Space Dock locks the ship (<see cref="EnemyUnitUnlocks.IsLockedByDock"/>).</summary>
        internal bool IsLockedByDock(UnitTypeId unit, FactionData data) => _unlocks.IsLockedByDock(unit, data);

        /// <summary>A structure or research tier is unlocked: the station level alone decides.</summary>
        internal bool IsLevelReached(FactionData data) => _unlocks.IsLevelReached(data);

        internal bool IsAffordable(FactionData data)
        {
            return data.Price <= _economyModel.Money;
        }

        internal bool FitsRemainingCapacity(FactionData data) =>
            data.UnitCapacity <= PurchaseCapacityLimit - _unitLimitModel.CurrentUnitCapacity;

        /// <summary>
        /// Telemetry (<c>fleetPlan</c> row <c>betterBlocked</c>): the first reason the ship cannot be bought now.
        /// <c>room</c>: it does not fit the free purchase capacity; <c>waitingBuild</c>: a paid build of its type already
        /// waits behind the one in production; <c>queue</c>: its queue limit is reached or every production pipeline is
        /// busy; <c>none</c>: none of these.
        /// </summary>
        internal string GetShipBuyBlock(UnitTypeId ship)
        {
            FactionData data = GetData(ship);
            string requestId = UnitKeys.Get(ship.ShipType);
            return !FitsRemainingCapacity(data) ? BLOCK_ROOM
                : _purchaseProcessor.HasWaitingBuild(requestId) ? BLOCK_WAITING_BUILD
                : !_purchaseProcessor.CanQueue(requestId, PurchaseLimits.GetQueueLimit(data, true)) ? BLOCK_QUEUE
                : IsRebuyHeld(requestId) ? BLOCK_REBUY
                : BLOCK_NONE;
        }

        /// <summary>A level 1 AI orders corvettes and what its own Merchant Space Dock sells; every level needs a landing.</summary>
        internal bool IsShipClassAllowed(UnitTypeId shipId) =>
            (_factionModel.CurrentLevel != 1 || _profileCatalog.Get(shipId).ShipClass == ShipClass.Corvette ||
             _unlocks.IsSoldAtOwnDock(shipId)) &&
            CanLandShip(shipId);

        internal bool TryGetData(UnitTypeId unit, out FactionData data) => unit.IsShip
            ? _factionModel.ShipFactionData.TryGetValue(unit.ShipType, out data)
            : _factionModel.SquadronFactionData.TryGetValue(unit.SquadronType, out data);

        internal FactionData GetData(UnitTypeId unit) => unit.IsShip
            ? _factionModel.ShipFactionData[unit.ShipType]
            : _factionModel.SquadronFactionData[unit.SquadronType];

        internal int GetReservedCount(UnitTypeId unit) => unit.IsShip
            ? _unitLimitModel.GetReservedCount<ShipUnitRequest>(UnitKeys.Get(unit.ShipType))
            : _unitLimitModel.GetReservedCount<SquadronUnitRequest>(UnitKeys.Get(unit.SquadronType));

        internal int CountReservedShips()
        {
            int count = 0;
            foreach (KeyValuePair<ShipType, FactionData> option
                     in _factionModel.ShipFactionData)
            {
                count += _unitLimitModel.GetReservedCount<ShipUnitRequest>(
                    UnitKeys.Get(option.Key));
            }

            return count;
        }

        internal int CountReservedMiningFacilities()
        {
            int count = 0;
            foreach (KeyValuePair<MiningFacilityType, FactionData> option
                     in _factionModel.MiningFactions)
            {
                count += _unitLimitModel.GetReservedCount<MiningFacilityUnitRequest>(
                    StructureKeys.Get(option.Key));
            }

            return count;
        }

        internal int CountReservedDefensePlatforms()
        {
            int count = 0;
            foreach (KeyValuePair<DefendPlatformType, FactionData> option
                     in _factionModel.DefendPlatforms)
            {
                count += _unitLimitModel.GetReservedCount<DefendPlatformUnitRequest>(
                    StructureKeys.Get(option.Key));
            }

            return count;
        }

        internal int CountReservedSquadrons()
        {
            int squadronCount = 0;
            foreach (KeyValuePair<SquadronType, FactionData> option
                     in _factionModel.SquadronFactionData)
            {
                squadronCount += _unitLimitModel.GetReservedCount<SquadronUnitRequest>(
                    UnitKeys.Get(option.Key));
            }

            return squadronCount;
        }

        /// <summary>Population of the largest own ship type, alive or bought.</summary>
        internal int GetLargestOwnCapacity()
        {
            int largest = 0;
            foreach (KeyValuePair<ShipType, FactionData> option in _factionModel.ShipFactionData)
            {
                if (_unitLimitModel.GetReservedCount<ShipUnitRequest>(UnitKeys.Get(option.Key)) > 0)
                {
                    largest = Math.Max(largest, option.Value.UnitCapacity);
                }
            }

            return largest;
        }

        /// <summary>
        /// W56: with no living own station an assault capital lands only beside the group body, which may be gone when
        /// its long build ends. So without an own station no assault capital is bought (2026-11-29 F5: 65 failed
        /// MC80Justice landings and 3 refunds after the Rebel station fell); ships bought before still land beside the
        /// body or are refunded.
        /// </summary>
        private bool CanLandShip(UnitTypeId shipId) =>
            _productionAccess.ProductionHost == _owner.Id && _productionAccess.HasHostBase ||
            !_factionModel.IsAssaultCapital(shipId.ShipType, _profileCatalog.Get(shipId).ShipClass);
    }
}
