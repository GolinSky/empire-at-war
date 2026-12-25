using System;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Entities.Structures;
using System.Collections.Generic;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// <see cref="EnemyProductionStrategy"/>'s structure choices: miners, defence platforms and their tier intervals,
    /// ally-siege platforms and the second station.
    /// </summary>
    internal sealed class EnemyStructurePicker
    {
        /// <summary>G5.4: money of this many platform prices makes the AI rich enough to fortify an ally's station.</summary>
        private const float ALLY_SIEGE_RICH_FACTOR = 4f;

        private readonly EnemyPurchaseRules _rules;
        private readonly IEnemyPurchaseProcessor _purchaseProcessor;
        private readonly IEconomyModelObserver _economyModel;
        private readonly IEnemyStructurePlacementService _enemyStructurePlacementService;
        private readonly IProductionAccess _productionAccess;
        private readonly EnemyFactionModel _factionModel;
        private readonly PlayerSlot _owner;
        private readonly EnemyUnitLimitModel _unitLimitModel;
        private readonly SecondStationLevelModel _secondStation;
        private readonly Dictionary<DefendPlatformType, int> _platformCounts = new Dictionary<DefendPlatformType, int>();

        // Each platform tier has its own purchase interval, also the rebuy delay after a loss (W50).
        private float _nextSmallPlatformTime;
        private float _nextBigPlatformTime;

        internal EnemyStructurePicker(
            EnemyPurchaseRules rules,
            IEnemyPurchaseProcessor purchaseProcessor,
            IEconomyModelObserver economyModel,
            IEnemyStructurePlacementService enemyStructurePlacementService,
            IProductionAccess productionAccess,
            EnemyFactionModel factionModel,
            PlayerSlot owner,
            EnemyUnitLimitModel unitLimitModel,
            SecondStationLevelModel secondStation)
        {
            _rules = rules;
            _purchaseProcessor = purchaseProcessor;
            _economyModel = economyModel;
            _enemyStructurePlacementService = enemyStructurePlacementService;
            _productionAccess = productionAccess;
            _factionModel = factionModel;
            _owner = owner;
            _unitLimitModel = unitLimitModel;
            _secondStation = secondStation;
        }

        private bool PriorityConstructionPending => _purchaseProcessor.PriorityConstructionPending;

        internal int GetMiningFacilityTarget()
        {
            int target = 0;
            foreach (FactionData mining in _factionModel.MiningFactions.Values)
            {
                if (_rules.IsLevelReached(mining))
                {
                    target += mining.MaxCount;
                }
            }

            return target;
        }

        internal bool TrySelectMiningFacility(
            out KeyValuePair<MiningFacilityType, FactionData> selected)
        {
            selected = default;
            bool found = false;
            foreach (KeyValuePair<MiningFacilityType, FactionData> option
                     in _factionModel.MiningFactions)
            {
                if (option.Value.AvailableLevel > _factionModel.CurrentLevel ||
                    !_rules.CanReserve<MiningFacilityUnitRequest>(
                        StructureKeys.Get(option.Key),
                        option.Value))
                {
                    continue;
                }

                if (!found || option.Value.Price < selected.Value.Price)
                {
                    selected = option;
                    found = true;
                }
            }

            return found;
        }

        /// <summary>
        /// Prefers an affordable type with fewer existing copies, then the strongest platform within budget.
        /// With <paramref name="cheapestOnly"/> the cheapest buildable type is the only choice. A type whose tier
        /// interval runs (<see cref="EnemyPlatformTier"/>) is skipped. A repair platform joins only enough armed
        /// platforms and an uncovered armed platform to stand beside (<see cref="EnemyRepairPlatformRule"/>).
        /// </summary>
        /// <param name="capacityBlocked">The owner's last evaluation hit the unit cap: tier intervals do not hold.</param>
        internal bool TrySelectDefense(
            bool cheapestOnly,
            bool capacityBlocked,
            out KeyValuePair<DefendPlatformType, FactionData> selected)
        {
            selected = default;
            bool found = false;
            foreach (KeyValuePair<DefendPlatformType, FactionData> option
                     in _factionModel.DefendPlatforms)
            {
                if (option.Value.IsRepairPlatform &&
                    (cheapestOnly || !CanAddRepairPlatform(option.Key)))
                {
                    continue;
                }

                if (!_rules.IsLevelReached(option.Value) || !IsPlatformTierReady(option.Value, capacityBlocked) ||
                    !_rules.CanReserve<DefendPlatformUnitRequest>(
                        StructureKeys.Get(option.Key),
                        option.Value))
                {
                    continue;
                }

                if (cheapestOnly)
                {
                    if (!found || option.Value.Price < selected.Value.Price)
                    {
                        selected = option;
                        found = true;
                    }
                    continue;
                }

                bool isAffordable = _rules.IsAffordable(option.Value);
                bool isSelectedAffordable = found && _rules.IsAffordable(selected.Value);
                int copies = _unitLimitModel.GetReservedCount<DefendPlatformUnitRequest>(StructureKeys.Get(option.Key));
                int selectedCopies = found
                    ? _unitLimitModel.GetReservedCount<DefendPlatformUnitRequest>(StructureKeys.Get(selected.Key)) : int.MaxValue;
                bool isBetter = !found || (isAffordable
                    ? !isSelectedAffordable || copies < selectedCopies ||
                      copies == selectedCopies && option.Value.Price > selected.Value.Price
                    : !isSelectedAffordable && option.Value.Price < selected.Value.Price);
                if (isBetter)
                {
                    selected = option;
                    found = true;
                }
            }

            return found;
        }

        /// <summary>Starts the tier's interval: after a purchase, and after a loss as the rebuy delay (W50).</summary>
        internal void DelayPlatformTier(FactionData data)
        {
            float until = BattleClock.CurrentElapsed + EnemyPlatformTier.GetPurchaseInterval(data);
            if (EnemyPlatformTier.IsBig(data))
            {
                _nextBigPlatformTime = Math.Max(_nextBigPlatformTime, until);
            }
            else
            {
                _nextSmallPlatformTime = Math.Max(_nextSmallPlatformTime, until);
            }
        }

        /// <summary>A platform type whose reserved count dropped since the last evaluation lost one: its tier waits.</summary>
        internal void TrackPlatformLosses()
        {
            foreach (KeyValuePair<DefendPlatformType, FactionData> option in _factionModel.DefendPlatforms)
            {
                int count = _unitLimitModel.GetReservedCount<DefendPlatformUnitRequest>(StructureKeys.Get(option.Key));
                if (_platformCounts.TryGetValue(option.Key, out int previous) && count < previous)
                {
                    DelayPlatformTier(option.Value);
                }

                _platformCounts[option.Key] = count;
            }
        }

        /// <summary>
        /// G5.4 (D3, no money transfer): the platform a rich AI builds behind a besieged allied station, a repair
        /// platform first, then the best armed platform it can pay for, each only where a position is free.
        /// </summary>
        /// <param name="ownSiege">The own (team) station is besieged: any affordable platform, not only a rich AI's.</param>
        internal bool TrySelectAllySiegePlatform(bool ownSiege, out KeyValuePair<DefendPlatformType, FactionData> choice)
        {
            choice = default;
            KeyValuePair<DefendPlatformType, FactionData> repair = default;
            KeyValuePair<DefendPlatformType, FactionData> armed = default;
            bool hasRepair = false;
            bool hasArmed = false;
            foreach (KeyValuePair<DefendPlatformType, FactionData> option in _factionModel.DefendPlatforms)
            {
                if (!_rules.IsLevelReached(option.Value) || !_rules.IsAffordable(option.Value) ||
                    !(ownSiege || _factionModel.MustSpend ||
                      _economyModel.Money >= ALLY_SIEGE_RICH_FACTOR * option.Value.Price) ||
                    !_rules.CanReserve<DefendPlatformUnitRequest>(StructureKeys.Get(option.Key), option.Value))
                {
                    continue;
                }

                if (option.Value.IsRepairPlatform)
                {
                    repair = option;
                    hasRepair = true;
                }
                else if (!hasArmed || option.Value.Price > armed.Value.Price)
                {
                    armed = option;
                    hasArmed = true;
                }
            }
            if (hasRepair && _enemyStructurePlacementService.TryGetAllySiegePlatformPosition(true, out _))
            {
                choice = repair;
            }
            else if (hasArmed && _enemyStructurePlacementService.TryGetAllySiegePlatformPosition(false, out _))
            {
                choice = armed;
            }
            else
            {
                return false;
            }

            return true;
        }

        /// <summary>
        /// Price of the second station while it is wanted (level 2+, none built, own base standing, nothing mandatory
        /// pending) but not yet affordable; 0 otherwise.
        /// </summary>
        internal float GetSecondStationReserve(bool critical)
        {
            if (critical || !_factionModel.HasSecondStationLevel || _factionModel.AdditionalStationsBuilt != 0 ||
                _productionAccess.ProductionHost != _owner.Id || !_productionAccess.HasHostBase ||
                PriorityConstructionPending)
            {
                return 0f;
            }

            FactionData data = _factionModel.SecondStationData;
            return _rules.IsAffordable(data) ||
                   !_rules.CanReserve<SecondStationUnitRequest>(SecondStationUnitRequest.REQUEST_ID, data) ? 0f : data.Price;
        }

        /// <summary>
        /// The second station stands below the main station's level and no upgrade of it builds. While the main station
        /// stands, a critical station or a pending satellite or mine comes first.
        /// </summary>
        internal bool IsSecondStationLevelDue(bool critical, out FactionData data)
        {
            data = null;
            if (!_secondStation.IsBuilt || _secondStation.CurrentLevel >= _factionModel.CurrentLevel ||
                _productionAccess.ProductionHost != _owner.Id || _purchaseProcessor.IsUpgradingSecondStation)
            {
                return false;
            }

            if ((critical || PriorityConstructionPending) && !IsSecondStationTheBase())
            {
                return false;
            }

            data = _factionModel.GetSecondStationLevelFactionData(_secondStation.CurrentLevel);
            return data != null;
        }

        /// <summary>The main station fell and the second station is the host's production base.</summary>
        internal bool IsSecondStationTheBase() =>
            _secondStation.IsBuilt && _productionAccess.TryGetProductionBase(out IEntity productionBase) &&
            productionBase.Owner == _owner.Id && productionBase.TryGetFacade(out ISecondStationFacade _);

        private bool CanAddRepairPlatform(DefendPlatformType repairType)
        {
            int armed = 0;
            foreach (KeyValuePair<DefendPlatformType, FactionData> option in _factionModel.DefendPlatforms)
            {
                if (!option.Value.IsRepairPlatform)
                {
                    armed += _unitLimitModel.GetReservedCount<DefendPlatformUnitRequest>(StructureKeys.Get(option.Key));
                }
            }

            int repairers = _unitLimitModel.GetReservedCount<DefendPlatformUnitRequest>(StructureKeys.Get(repairType));
            return EnemyRepairPlatformRule.CanAdd(armed, repairers) &&
                   _enemyStructurePlacementService.TryGetRepairPlatformPosition(out _);
        }

        private bool IsPlatformTierReady(FactionData data, bool capacityBlocked) => capacityBlocked ||
            BattleClock.CurrentElapsed >= (EnemyPlatformTier.IsBig(data) ? _nextBigPlatformTime : _nextSmallPlatformTime);
    }
}
