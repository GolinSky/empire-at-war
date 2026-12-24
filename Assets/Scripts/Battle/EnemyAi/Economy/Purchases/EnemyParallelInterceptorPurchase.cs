using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// While capture wings are missing, one interceptor wing builds beside them on its own pipeline when the money left
    /// after the mandatory bill pays for it. Nothing is added while a satellite or mine on a captured site waits.
    /// </summary>
    internal sealed class EnemyParallelInterceptorPurchase
    {
        private readonly EnemyWingPicker _wings;
        private readonly EnemyFleetPlanPicker _plan;
        private readonly IEconomyModelObserver _economyModel;
        private readonly EnemyStationPressureTracker _stationPressure;
        private readonly IUnitRequestFactory _requestFactory;
        private readonly IEnemyPurchaseProcessor _purchaseProcessor;
        private readonly EnemyPurchaseRecorder _recorder;
        private readonly PlayerSlot _owner;

        internal EnemyParallelInterceptorPurchase(
            EnemyWingPicker wings,
            EnemyFleetPlanPicker plan,
            IEconomyModelObserver economyModel,
            EnemyStationPressureTracker stationPressure,
            IUnitRequestFactory requestFactory,
            IEnemyPurchaseProcessor purchaseProcessor,
            EnemyPurchaseRecorder recorder,
            PlayerSlot owner)
        {
            _wings = wings;
            _plan = plan;
            _economyModel = economyModel;
            _stationPressure = stationPressure;
            _requestFactory = requestFactory;
            _purchaseProcessor = purchaseProcessor;
            _recorder = recorder;
            _owner = owner;
        }

        /// <param name="mandatoryCosts">Missing miners, a due station level and the second station's reserve.</param>
        internal void TryBuy(int shipCount, float mandatoryCosts)
        {
            if (_purchaseProcessor.PriorityConstructionPending || _stationPressure.IsStationCritical ||
                !_wings.HasSquadronRoom(shipCount) ||
                !_wings.TrySelectCheapestWing(ShipClass.Interceptor, out KeyValuePair<SquadronType, FactionData> interceptor) ||
                _purchaseProcessor.GetQueueRemainingTime(UnitKeys.Get(interceptor.Key)) > 0f ||
                _economyModel.Money - mandatoryCosts < interceptor.Value.Price ||
                !_plan.LeavesSavedMoney("interceptor", UnitKeys.Get(interceptor.Key), interceptor.Value.Price))
            {
                return;
            }

            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "parallelInterceptor",
                FormattableString.Invariant(
                    $"unit={UnitKeys.Get(interceptor.Key)};cost={interceptor.Value.Price};money={_economyModel.Money:F1};mandatory={mandatoryCosts:F1}"));
            UnitRequest request = _requestFactory.ConstructUnitRequest(interceptor.Value, interceptor.Key);
            _recorder.RecordExtraPurchase(request);
            _purchaseProcessor.Purchase(request);
        }
    }
}
