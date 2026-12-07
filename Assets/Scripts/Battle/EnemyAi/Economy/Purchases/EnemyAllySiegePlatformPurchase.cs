using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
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
        private readonly IEconomyModelObserver _economyModel;
        private readonly EnemyStationPressureTracker _stationPressure;
        private readonly IUnitRequestFactory _requestFactory;
        private readonly IEnemyPurchaseProcessor _purchaseProcessor;
        private readonly EnemyPurchaseRecorder _recorder;
        private readonly PlayerSlot _owner;

        internal EnemyAllySiegePlatformPurchase(
            EnemyStructurePicker structures,
            IEconomyModelObserver economyModel,
            EnemyStationPressureTracker stationPressure,
            IUnitRequestFactory requestFactory,
            IEnemyPurchaseProcessor purchaseProcessor,
            EnemyPurchaseRecorder recorder,
            PlayerSlot owner)
        {
            _structures = structures;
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

            if (!_structures.TrySelectAllySiegePlatform(_stationPressure.HasPressure,
                    out KeyValuePair<DefendPlatformType, FactionData> choice))
            {
                return false;
            }

            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "allySiegePlatform",
                FormattableString.Invariant($"unit={choice.Key};price={choice.Value.Price};money={_economyModel.Money:F1}"));
            UnitRequest request = _requestFactory.ConstructUnitRequest(choice.Value, choice.Key);
            _recorder.RecordExtraPurchase(request);
            _purchaseProcessor.PurchaseAllySiegePlatform(request);
            return true;
        }
    }
}
