using System.Collections.Generic;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// From level 2 the patrol is a fighter or interceptor wing. When no wing can be spared, the cheapest one is bought
    /// outside the wing cap; one order per <see cref="PATROL_WING_RETRY_SECONDS"/> while it builds.
    /// </summary>
    internal sealed class EnemyPatrolWingPurchase : IEnemyPurchaseStep
    {
        private const float PATROL_WING_RETRY_SECONDS = 60f;

        private readonly EnemyPurchaseRules _rules;
        private readonly EnemyWingPicker _wings;
        private readonly EnemyFleetPlanPicker _plan;
        private readonly IEnemySquadronCommander _squadrons;
        private readonly EnemyStationPressureTracker _stationPressure;
        private readonly IUnitRequestFactory _requestFactory;
        private readonly IEnemyPurchaseProcessor _purchaseProcessor;
        private readonly EnemyPurchaseRecorder _recorder;
        private readonly PlayerSlot _owner;

        private float _retryAt = float.NegativeInfinity;

        internal EnemyPatrolWingPurchase(
            EnemyPurchaseRules rules,
            EnemyWingPicker wings,
            EnemyFleetPlanPicker plan,
            IEnemySquadronCommander squadrons,
            EnemyStationPressureTracker stationPressure,
            IUnitRequestFactory requestFactory,
            IEnemyPurchaseProcessor purchaseProcessor,
            EnemyPurchaseRecorder recorder,
            PlayerSlot owner)
        {
            _rules = rules;
            _wings = wings;
            _plan = plan;
            _squadrons = squadrons;
            _stationPressure = stationPressure;
            _requestFactory = requestFactory;
            _purchaseProcessor = purchaseProcessor;
            _recorder = recorder;
            _owner = owner;
        }

        public bool TryBuy(int shipCount, bool capacityBlocked)
        {
            if (_stationPressure.HasPressure || !_squadrons.NeedsPatrolWing ||
                BattleClock.CurrentElapsed < _retryAt)
            {
                return false;
            }

            if (!_wings.TrySelectPatrolWing(out KeyValuePair<SquadronType, FactionData> cheapest) ||
                !_rules.IsAffordable(cheapest.Value) ||
                !_plan.LeavesSavedMoney("patrolWing", UnitKeys.Get(cheapest.Key), cheapest.Value.Price))
            {
                return false;
            }

            _retryAt = BattleClock.CurrentElapsed + PATROL_WING_RETRY_SECONDS;
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "patrolWingPurchase",
                $"unit={UnitKeys.Get(cheapest.Key)};price={cheapest.Value.Price}");
            UnitRequest request = _requestFactory.ConstructUnitRequest(cheapest.Value, cheapest.Key);
            _recorder.RecordExtraPurchase(request);
            _purchaseProcessor.Purchase(request);
            return true;
        }
    }
}
