using System;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// P6 (user 2026-12-09): the faction's cloaked scout ship (fleet jobs data), exactly one alive or queued, outside
    /// the fleet plan. Bought once the minimum fleet stands and the ship is unlocked, never while the station is
    /// critical, and only when it leaves the plan's saved money. After the scout is gone a rebuy waits
    /// <see cref="REBUY_HOLD_SECONDS"/>. A faction without the data buys nothing here.
    /// </summary>
    internal sealed class EnemyStealthScoutPurchase : IEnemyPurchaseStep
    {
        /// <summary>Rule 8: a lost scout is not replaced at once.</summary>
        internal const float REBUY_HOLD_SECONDS = 120f;

        private readonly EnemyPurchaseRules _rules;
        private readonly EnemyFleetPlanPicker _plan;
        private readonly EnemyFactionModel _factionModel;
        private readonly EnemyProductionDecisionModel _decisionModel;
        private readonly EnemyStationPressureTracker _stationPressure;
        private readonly IUnitRequestFactory _requestFactory;
        private readonly IEnemyPurchaseProcessor _purchaseProcessor;
        private readonly EnemyPurchaseRecorder _recorder;
        private readonly PlayerSlot _owner;

        private bool _hadScout;
        private float _rebuyAt = float.NegativeInfinity;

        internal EnemyStealthScoutPurchase(
            EnemyPurchaseRules rules,
            EnemyFleetPlanPicker plan,
            EnemyFactionModel factionModel,
            EnemyProductionDecisionModel decisionModel,
            EnemyStationPressureTracker stationPressure,
            IUnitRequestFactory requestFactory,
            IEnemyPurchaseProcessor purchaseProcessor,
            EnemyPurchaseRecorder recorder,
            PlayerSlot owner)
        {
            _rules = rules;
            _plan = plan;
            _factionModel = factionModel;
            _decisionModel = decisionModel;
            _stationPressure = stationPressure;
            _requestFactory = requestFactory;
            _purchaseProcessor = purchaseProcessor;
            _recorder = recorder;
            _owner = owner;
        }

        public bool TryBuy(int shipCount, bool capacityBlocked)
        {
            if (!_factionModel.TryGetStealthScout(out ShipType scout) ||
                !_rules.TryGetData(UnitTypeId.Ship(scout), out FactionData data))
            {
                return false;
            }

            float now = BattleClock.CurrentElapsed;
            if (_rules.GetReservedCount(UnitTypeId.Ship(scout)) > 0)
            {
                _hadScout = true;
                return false;
            }

            if (_hadScout)
            {
                _hadScout = false;
                _rebuyAt = now + REBUY_HOLD_SECONDS;
            }

            string requestId = UnitKeys.Get(scout);
            if (now < _rebuyAt || _stationPressure.IsStationCritical || _decisionModel.NeedsMinimumFleet(shipCount) ||
                !_rules.IsAvailable(UnitTypeId.Ship(scout), data) || !_rules.CanReserve<ShipUnitRequest>(requestId, data) ||
                !_rules.IsAffordable(data) || !_plan.LeavesSavedMoney("stealthScout", requestId, data.Price))
            {
                return false;
            }

            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "stealthScout",
                FormattableString.Invariant($"event=bought;unit={UnitKeys.Get(scout)};price={data.Price}"));
            UnitRequest request = _requestFactory.ConstructUnitRequest(data, scout);
            _recorder.RecordExtraPurchase(request);
            _purchaseProcessor.Purchase(request);
            _hadScout = true;
            return true;
        }
    }
}
