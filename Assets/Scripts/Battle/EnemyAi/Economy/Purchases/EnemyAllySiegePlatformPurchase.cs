using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// G5.4 (D3, no money transfer): a rich AI builds platforms behind a besieged allied station, a repair platform
    /// first, then the best armed platform it can pay for. One platform at a time below the unit cap; not under own
    /// station pressure.
    /// </summary>
    internal sealed class EnemyAllySiegePlatformPurchase : IEnemyPurchaseStep
    {
        private readonly EnemyStructurePicker _structures;
        private readonly EnemyFleetPlanPicker _plan;
        private readonly IEconomyModelObserver _economyModel;
        private readonly EnemyStationPressureTracker _stationPressure;
        private readonly IUnitRequestFactory _requestFactory;
        private readonly IEnemyPurchaseProcessor _purchaseProcessor;
        private readonly EnemyPurchaseRecorder _recorder;
        private readonly PlayerSlot _owner;

        internal EnemyAllySiegePlatformPurchase(
            EnemyStructurePicker structures,
            EnemyFleetPlanPicker plan,
            IEconomyModelObserver economyModel,
            EnemyStationPressureTracker stationPressure,
            IUnitRequestFactory requestFactory,
            IEnemyPurchaseProcessor purchaseProcessor,
            EnemyPurchaseRecorder recorder,
            PlayerSlot owner)
        {
            _structures = structures;
            _plan = plan;
            _economyModel = economyModel;
            _stationPressure = stationPressure;
            _requestFactory = requestFactory;
            _purchaseProcessor = purchaseProcessor;
            _recorder = recorder;
            _owner = owner;
        }

        /// <param name="capacityBlocked">Last tick's cap flag: at the unit cap a platform in progress blocks no other.</param>
        public bool TryBuy(int shipCount, bool capacityBlocked)
        {
            // The own besieged station takes siege platforms too, from any money that pays one (user battle
            // 2026-12-06 12:57: the Rebel station fell with no platform; 7k of 600k went to defense).
            if (_purchaseProcessor.PriorityConstructionPending ||
                _purchaseProcessor.HasPlatformInProgress && !capacityBlocked)
            {
                return false;
            }

            // Plan Step 4: platforms for an allied station leave the money of a kept plan pick; the own besieged station
            // keeps its any-money rule above.
            if (!_structures.TrySelectAllySiegePlatform(_stationPressure.HasPressure,
                    out KeyValuePair<DefendPlatformType, FactionData> choice) ||
                !_stationPressure.HasPressure &&
                !_plan.LeavesSavedMoney("allySiegePlatform", StructureKeys.Get(choice.Key), choice.Value.Price))
            {
                return false;
            }

            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "allySiegePlatform",
                FormattableString.Invariant($"unit={StructureKeys.Get(choice.Key)};price={choice.Value.Price};money={_economyModel.Money:F1}"));
            UnitRequest request = _requestFactory.ConstructUnitRequest(choice.Value, choice.Key);
            _recorder.RecordExtraPurchase(request);
            _purchaseProcessor.PurchaseAllySiegePlatform(request);
            return true;
        }
    }
}
