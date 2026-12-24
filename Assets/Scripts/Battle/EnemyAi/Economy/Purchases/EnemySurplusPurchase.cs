using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// While money stays at <see cref="SURPLUS_SHIP_FACTOR"/> times the price of the ship just bought, the best ship that
    /// fits and is affordable with what is left is bought in the same cycle (W46). The 7 production pipelines and one
    /// waiting build per type (W18) end the loop; so does a purchase that spends nothing. From level 2: level-1
    /// corvettes stay one at a time.
    /// </summary>
    internal sealed class EnemySurplusPurchase
    {
        private const float SURPLUS_SHIP_FACTOR = 2f;

        private readonly EnemyPurchaseRules _rules;
        private readonly EnemyShipPicker _ships;
        private readonly EnemyWingPicker _wings;
        private readonly EnemyFleetPlanPicker _plan;
        private readonly EnemyFactionModel _factionModel;
        private readonly IEconomyModelObserver _economyModel;
        private readonly EnemyStationPressureTracker _stationPressure;
        private readonly IUnitRequestFactory _requestFactory;
        private readonly IEnemyPurchaseProcessor _purchaseProcessor;
        private readonly EnemyPurchaseRecorder _recorder;
        private readonly PlayerSlot _owner;

        internal EnemySurplusPurchase(
            EnemyPurchaseRules rules,
            EnemyShipPicker ships,
            EnemyWingPicker wings,
            EnemyFleetPlanPicker plan,
            EnemyFactionModel factionModel,
            IEconomyModelObserver economyModel,
            EnemyStationPressureTracker stationPressure,
            IUnitRequestFactory requestFactory,
            IEnemyPurchaseProcessor purchaseProcessor,
            EnemyPurchaseRecorder recorder,
            PlayerSlot owner)
        {
            _rules = rules;
            _ships = ships;
            _wings = wings;
            _plan = plan;
            _factionModel = factionModel;
            _economyModel = economyModel;
            _stationPressure = stationPressure;
            _requestFactory = requestFactory;
            _purchaseProcessor = purchaseProcessor;
            _recorder = recorder;
            _owner = owner;
        }

        /// <param name="byPlan">The first purchase filled a fleet plan job: the extra units fill the next short jobs.</param>
        /// <param name="capacityBlocked">This tick's cap flag, already written by the main choice.</param>
        internal void TryBuy(float moneyBefore, FactionData bought, bool byPlan, bool capacityBlocked)
        {
            if (!_factionModel.HasSurplusShipLevel || _stationPressure.IsStationCritical)
            {
                return;
            }

            float money = moneyBefore;
            float price = bought.Price;
            while (money >= SURPLUS_SHIP_FACTOR * price && TrySelectSurplusUnit(byPlan, capacityBlocked, out UnitRequest request))
            {
                EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "surplusShip",
                    FormattableString.Invariant(
                        $"unit={request.Id};cost={request.FactionData.Price};money={_economyModel.Money:F1};plan={byPlan}"));
                _recorder.RecordExtraPurchase(request, "surplus");
                float beforePurchase = _economyModel.Money;
                _purchaseProcessor.Purchase(request);
                if (_economyModel.Money >= beforePurchase)
                {
                    return;
                }

                money = _economyModel.Money;
                price = request.FactionData.Price;
            }
        }

        /// <summary>
        /// A payable unit that fits now: the fleet plan's next pick (re-evaluated, which moves the kept pick), or the
        /// balance ship choice.
        /// </summary>
        private bool TrySelectSurplusUnit(bool byPlan, bool capacityBlocked, out UnitRequest request)
        {
            request = null;
            if (!byPlan)
            {
                // The job limit reads the plan's counts: re-evaluated so the ships just bought count.
                _plan.Evaluate();
                // Plan Step 4: a balance ship beside the plan leaves the money of a kept plan pick.
                if (!_ships.CanOrderAnyShip() || !_ships.TrySelectShip(_rules.CountReservedShips(), capacityBlocked,
                        out KeyValuePair<ShipType, FactionData> extra, requireAffordable: true, respectJobTargets: true) ||
                    !_plan.LeavesSavedMoney("surplus", UnitKeys.Get(extra.Key), extra.Value.Price))
                {
                    return false;
                }

                request = _requestFactory.ConstructUnitRequest(extra.Value, extra.Key);
                return true;
            }
            int shipCount = _rules.CountReservedShips();
            _plan.Evaluate();
            if (!_plan.TrySelectPlanUnit(shipCount, _wings.HasSquadronRoom(shipCount), true,
                    out UnitTypeId id, out FactionData data) || !_rules.FitsRemainingCapacity(data))
            {
                return false;
            }

            request = id.IsShip
                ? _requestFactory.ConstructUnitRequest(data, id.ShipType)
                : _requestFactory.ConstructUnitRequest(data, id.SquadronType);
            return true;
        }
    }
}
