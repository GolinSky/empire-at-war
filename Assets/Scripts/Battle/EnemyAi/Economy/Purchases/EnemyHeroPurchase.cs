using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Hero wings (G8) and hero ships (D7), bought outside the wing cap and the fleet plan once the minimum fleet stands;
    /// the wing first. Not while the station is critical or a priority build waits. A hero waits while the fleet plan
    /// saves for a ship (<see cref="EnemyFleetPlanPicker.LeavesSavedMoney"/>; battle 20261206_193905: Vader took the
    /// Victory II savings). The kept pick is the last tick's: heroes run before this tick's plan pick.
    /// </summary>
    internal sealed class EnemyHeroPurchase : IEnemyPurchaseStep
    {
        private readonly EnemyWingPicker _wings;
        private readonly EnemyShipPicker _ships;
        private readonly EnemyFleetPlanPicker _plan;
        private readonly EnemyProductionDecisionModel _decisionModel;
        private readonly IEconomyModelObserver _economyModel;
        private readonly EnemyStationPressureTracker _stationPressure;
        private readonly IUnitRequestFactory _requestFactory;
        private readonly IEnemyPurchaseProcessor _purchaseProcessor;
        private readonly EnemyPurchaseRecorder _recorder;
        private readonly PlayerSlot _owner;

        internal EnemyHeroPurchase(
            EnemyWingPicker wings,
            EnemyShipPicker ships,
            EnemyFleetPlanPicker plan,
            EnemyProductionDecisionModel decisionModel,
            IEconomyModelObserver economyModel,
            EnemyStationPressureTracker stationPressure,
            IUnitRequestFactory requestFactory,
            IEnemyPurchaseProcessor purchaseProcessor,
            EnemyPurchaseRecorder recorder,
            PlayerSlot owner)
        {
            _wings = wings;
            _ships = ships;
            _plan = plan;
            _decisionModel = decisionModel;
            _economyModel = economyModel;
            _stationPressure = stationPressure;
            _requestFactory = requestFactory;
            _purchaseProcessor = purchaseProcessor;
            _recorder = recorder;
            _owner = owner;
        }

        public bool TryBuy(int shipCount, bool capacityBlocked) => TryBuyHeroWing(shipCount) || TryBuyHeroShip(shipCount);

        /// <summary>
        /// G8 (2026-11-30): every available hero wing is bought once the money pays for it and rebought after its loss,
        /// outside the wing cap and the strikecraft-specialist skip of counter picks (heroes were never bought). Not
        /// before the minimum fleet and not while the station is critical or a priority build waits.
        /// </summary>
        private bool TryBuyHeroWing(int shipCount)
        {
            if (_stationPressure.IsStationCritical || _purchaseProcessor.PriorityConstructionPending ||
                _decisionModel.NeedsMinimumFleet(shipCount))
            {
                return false;
            }

            if (!_wings.TrySelectHeroWing(out KeyValuePair<SquadronType, FactionData> option) ||
                !_plan.LeavesSavedMoney("hero", option.Key.ToString(), option.Value.Price))
            {
                return false;
            }

            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "heroPurchase",
                FormattableString.Invariant($"unit={option.Key};price={option.Value.Price};money={_economyModel.Money:F1}"));
            UnitRequest request = _requestFactory.ConstructUnitRequest(option.Value, option.Key);
            _recorder.RecordExtraPurchase(request);
            _purchaseProcessor.Purchase(request);
            return true;
        }

        /// <summary>
        /// D7 (user 2026-12-01): every available hero ship is bought once the money pays for it and rebought after its
        /// loss, outside the fleet plan, under the hero wing guards; it must fit the free capacity and be able to land.
        /// </summary>
        private bool TryBuyHeroShip(int shipCount)
        {
            if (_stationPressure.IsStationCritical || _purchaseProcessor.PriorityConstructionPending ||
                _decisionModel.NeedsMinimumFleet(shipCount))
            {
                return false;
            }

            if (!_ships.TrySelectHeroShip(out KeyValuePair<ShipType, FactionData> option) ||
                !_plan.LeavesSavedMoney("hero", option.Key.ToString(), option.Value.Price))
            {
                return false;
            }

            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "heroShipPurchase",
                FormattableString.Invariant($"unit={option.Key};price={option.Value.Price};money={_economyModel.Money:F1}"));
            UnitRequest request = _requestFactory.ConstructUnitRequest(option.Value, option.Key);
            _recorder.RecordExtraPurchase(request);
            _purchaseProcessor.Purchase(request);
            return true;
        }
    }
}
