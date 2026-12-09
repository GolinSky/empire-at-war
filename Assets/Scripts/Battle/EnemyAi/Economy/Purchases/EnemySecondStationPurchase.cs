using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// The second station and its upgrades. The station is bought from level 2, once its price is paid and no mandatory
    /// satellite or mine waits; a missing placement point is retried every <see cref="STATION_PLACEMENT_RETRY_SECONDS"/>.
    /// Both leave the money of a kept fleet plan pick (<see cref="EnemyFleetPlanPicker.LeavesSavedMoney"/>).
    /// </summary>
    internal sealed class EnemySecondStationPurchase
    {
        private const float STATION_PLACEMENT_RETRY_SECONDS = 10f;

        private readonly EnemyPurchaseRules _rules;
        private readonly EnemyFleetPlanPicker _plan;
        private readonly EnemyFactionModel _factionModel;
        private readonly SecondStationLevelModel _secondStation;
        private readonly IProductionAccess _productionAccess;
        private readonly IEnemyStructurePlacementService _enemyStructurePlacementService;
        private readonly IEconomyModelObserver _economyModel;
        private readonly IEnemyAiStateProvider _stateProvider;
        private readonly EnemyStationPressureTracker _stationPressure;
        private readonly IUnitRequestFactory _requestFactory;
        private readonly IEnemyPurchaseProcessor _purchaseProcessor;
        private readonly PlayerSlot _owner;

        private float _nextPlacementCheck;

        internal EnemySecondStationPurchase(
            EnemyPurchaseRules rules,
            EnemyFleetPlanPicker plan,
            EnemyFactionModel factionModel,
            SecondStationLevelModel secondStation,
            IProductionAccess productionAccess,
            IEnemyStructurePlacementService enemyStructurePlacementService,
            IEconomyModelObserver economyModel,
            IEnemyAiStateProvider stateProvider,
            EnemyStationPressureTracker stationPressure,
            IUnitRequestFactory requestFactory,
            IEnemyPurchaseProcessor purchaseProcessor,
            PlayerSlot owner)
        {
            _rules = rules;
            _plan = plan;
            _factionModel = factionModel;
            _secondStation = secondStation;
            _productionAccess = productionAccess;
            _enemyStructurePlacementService = enemyStructurePlacementService;
            _economyModel = economyModel;
            _stateProvider = stateProvider;
            _stationPressure = stationPressure;
            _requestFactory = requestFactory;
            _purchaseProcessor = purchaseProcessor;
            _owner = owner;
        }

        /// <summary>Never while the station is critical (P7): that money buys defenders.</summary>
        internal bool TryBuyStation(bool critical)
        {
            float now = BattleClock.CurrentElapsed;
            if (critical || now < _nextPlacementCheck || !_factionModel.HasSecondStationLevel ||
                _factionModel.AdditionalStationsBuilt != 0 || _productionAccess.ProductionHost != _owner.Id ||
                !_productionAccess.HasHostBase || _purchaseProcessor.PriorityConstructionPending)
            {
                return false;
            }

            FactionData data = _factionModel.SecondStationData;
            if (_economyModel.Money < data.Price ||
                !_rules.CanReserve<SecondStationUnitRequest>(SecondStationUnitRequest.REQUEST_ID, data) ||
                !_plan.LeavesSavedMoney("secondStation", SecondStationUnitRequest.REQUEST_ID, data.Price))
            {
                return false;
            }

            _nextPlacementCheck = now + STATION_PLACEMENT_RETRY_SECONDS;
            if (!_enemyStructurePlacementService.TryGetSecondStationPosition(out _))
            {
                return false;
            }

            UnitRequest request = _requestFactory.ConstructSecondStationRequest(data);
            _purchaseProcessor.Purchase(request);
            EnemyAiTelemetry.RecordPurchase(_owner.Id, _owner.Faction, _stateProvider.CurrentState,
                EnemyProductionCategory.SecondStation, false, request.Id, data.Price, _economyModel.Money,
                critical, 0f, _stationPressure.EstimatedTimeToLossSeconds);
            return true;
        }

        internal bool TryBuyLevel(FactionData data, bool critical)
        {
            UnitRequest request = _requestFactory.ConstructSecondStationLevelRequest(data, _secondStation.CurrentLevel);
            if (!_purchaseProcessor.CanQueue(request.Id, data.MaxCount) ||
                !_plan.LeavesSavedMoney("secondStationLevel", request.Id, data.Price))
            {
                return false;
            }

            _purchaseProcessor.Purchase(request);
            EnemyAiTelemetry.RecordPurchase(_owner.Id, _owner.Faction, _stateProvider.CurrentState,
                EnemyProductionCategory.SecondStationLevel, false, request.Id, data.Price, _economyModel.Money,
                critical, 0f, _stationPressure.EstimatedTimeToLossSeconds);
            return true;
        }
    }
}
