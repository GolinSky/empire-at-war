using System;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using System.Collections.Generic;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// <see cref="EnemyProductionStrategy"/>'s wing choices outside the fleet plan: the wing cap, capture wings,
    /// patrol, hero and interceptor wings.
    /// </summary>
    internal sealed class EnemyWingPicker
    {
        /// <summary>Wings per ship while the fleet plan has no open job (its wing target replaces this).</summary>
        private const int SHIPS_PER_SQUADRON = 2;
        private const int MINIMUM_CAPTURE_WINGS = 3;

        private readonly EnemyPurchaseRules _rules;
        private readonly IEnemyAiStateProvider _stateProvider;
        private readonly EnemyFactionModel _factionModel;
        private readonly PlayerSlot _owner;
        private readonly EnemyUnitLimitModel _unitLimitModel;
        private readonly ForceCompositionBuilder _forceBuilder;
        private readonly UnitCombatProfileCatalog _profileCatalog;
        private readonly EnemyStationPressureTracker _stationPressure;
        private readonly EnemyFleetPlanModel _fleetPlan;
        /// <summary>The ship picker's live counts (<see cref="EnemyShipPicker.LiveUnitCounts"/>), shared, not copied.</summary>
        private readonly Dictionary<UnitTypeId, int> _liveUnitCounts;

        internal EnemyWingPicker(
            EnemyPurchaseRules rules,
            IEnemyAiStateProvider stateProvider,
            EnemyFactionModel factionModel,
            PlayerSlot owner,
            EnemyUnitLimitModel unitLimitModel,
            ForceCompositionBuilder forceBuilder,
            UnitCombatProfileCatalog profileCatalog,
            EnemyStationPressureTracker stationPressure,
            EnemyFleetPlanModel fleetPlan,
            Dictionary<UnitTypeId, int> liveUnitCounts)
        {
            _rules = rules;
            _stateProvider = stateProvider;
            _factionModel = factionModel;
            _owner = owner;
            _unitLimitModel = unitLimitModel;
            _forceBuilder = forceBuilder;
            _profileCatalog = profileCatalog;
            _stationPressure = stationPressure;
            _fleetPlan = fleetPlan;
            _liveUnitCounts = liveUnitCounts;
        }

        /// <summary>
        /// True while wings number fewer than the fleet plan's wave wants (bomber and fighter jobs; one per
        /// <see cref="SHIPS_PER_SQUADRON"/> ships without an open plan job), never fewer than the capture wings. Before the first ship is
        /// bought the wings are the whole fleet and stop at the opening cap (<see cref="EnemyWingPricing"/>: 6 cheap,
        /// 4 otherwise), so the opening money reaches mines and satellites.
        /// </summary>
        /// <remarks>Station and carrier hangar wings count toward the cap so hangars are no way around it.</remarks>
        internal bool HasSquadronRoom(int shipCount)
        {
            int wings = CountCaptureWings();
            if (_stationPressure.IsStationCritical)
            {
                return wings < MINIMUM_CAPTURE_WINGS;
            }

            if (shipCount == 0)
            {
                return wings < GetOpeningWingCap();
            }

            int fleetWings = _fleetPlan.HasOpenJobs ? _fleetPlan.WingTarget : shipCount / SHIPS_PER_SQUADRON;
            return wings < Math.Max(GetCaptureWingTarget(), fleetWings);
        }

        /// <summary>
        /// Wings that can capture: reserved wings and hangar wings, hero wings left out. P5 (user 2026-12-09): a hero
        /// wing never captures (it scouts or strikes), so it counts toward neither the capture wings nor the wing cap.
        /// </summary>
        internal int CountCaptureWings() =>
            _rules.CountReservedSquadrons() - CountReservedHeroWings() + CountHangarSquadrons();

        private int CountReservedHeroWings()
        {
            int count = 0;
            foreach (KeyValuePair<SquadronType, FactionData> option in _factionModel.SquadronFactionData)
            {
                if (_profileCatalog.Get(UnitTypeId.Squadron(option.Key)).ShipClass == ShipClass.HeroStrikecraft)
                {
                    count += _unitLimitModel.GetReservedCount<SquadronUnitRequest>(UnitKeys.Get(option.Key));
                }
            }

            return count;
        }

        // Big maps have more expansion zones than early ships: one capture wing per eligible zone plus one.
        internal int GetCaptureWingTarget() =>
            Math.Max(MINIMUM_CAPTURE_WINGS, _stateProvider.EligibleExpansionZoneCount + 1);

        /// <summary>Live wings, usable carrier reserves and initial wings of ships still awaiting deployment.</summary>
        internal int CountHangarSquadrons()
        {
            int count = _forceBuilder.CountHangarSquadrons(_owner.Id, _liveUnitCounts);
            foreach (KeyValuePair<ShipType, FactionData> option in _factionModel.ShipFactionData)
            {
                UnitTypeId unitType = UnitTypeId.Ship(option.Key);
                _liveUnitCounts.TryGetValue(unitType, out int liveCount);
                int reserved = _unitLimitModel.GetReservedCount<ShipUnitRequest>(UnitKeys.Get(option.Key));
                int pending = reserved - liveCount;
                if (pending > 0)
                {
                    count += pending * _profileCatalog.Get(unitType).Hangar.Count;
                }
            }

            return count;
        }

        /// <summary>
        /// Picks a wing while <see cref="HasSquadronRoom"/> outside the fleet plan: the cheapest
        /// <see cref="ShipClass.Fighter"/> wing (the cheapest interceptor when the faction has no fighter yet), a bomber
        /// only when there is neither. Bombers for the fleet come from the plan's BomberStrike job.
        /// Interceptors come from <c>EnemyProductionStrategy.TryBuyParallelInterceptor</c>. Hero wings are never picked here.
        /// </summary>
        internal bool TrySelectSquadron(
            int shipCount,
            out KeyValuePair<SquadronType, FactionData> selected,
            bool captureWing = false)
        {
            selected = default;
            if (!HasSquadronRoom(shipCount))
            {
                return false;
            }

            bool hasFighter = TrySelectCheapestWing(ShipClass.Fighter, out KeyValuePair<SquadronType, FactionData> fighter) ||
                              TrySelectCheapestWing(ShipClass.Interceptor, out fighter);
            if (captureWing && hasFighter)
            {
                selected = fighter;
                return true;
            }

            bool found = false;
            bool selectedIsBomber = false;
            int selectedCount = 0;
            foreach (KeyValuePair<SquadronType, FactionData> option
                     in _factionModel.SquadronFactionData)
            {
                if (!_rules.IsAvailable(UnitTypeId.Squadron(option.Key), option.Value) ||
                    !_rules.CanReserve<SquadronUnitRequest>(
                        UnitKeys.Get(option.Key),
                        option.Value))
                {
                    continue;
                }

                ShipClass wingClass = _profileCatalog.Get(UnitTypeId.Squadron(option.Key)).ShipClass;
                bool isCheapFighter = hasFighter && option.Key == fighter.Key;
                if (wingClass == ShipClass.HeroStrikecraft ||
                    wingClass != ShipClass.Bomber && hasFighter && !isCheapFighter)
                {
                    continue;
                }

                bool isBomber = wingClass == ShipClass.Bomber;
                int count = _unitLimitModel.GetReservedCount<SquadronUnitRequest>(UnitKeys.Get(option.Key));
                if (found && (isBomber && !selectedIsBomber ||
                              isBomber == selectedIsBomber && (count > selectedCount ||
                                  count == selectedCount && option.Value.Price >= selected.Value.Price)))
                {
                    continue;
                }

                selected = option;
                selectedIsBomber = isBomber;
                selectedCount = count;
                found = true;
            }

            return found;
        }

        /// <summary>The cheapest available wing of <paramref name="wingClass"/> that can be queued now.</summary>
        internal bool TrySelectCheapestWing(ShipClass wingClass, out KeyValuePair<SquadronType, FactionData> selected)
        {
            selected = default;
            bool found = false;
            foreach (KeyValuePair<SquadronType, FactionData> option in _factionModel.SquadronFactionData)
            {
                if (_profileCatalog.Get(UnitTypeId.Squadron(option.Key)).ShipClass != wingClass ||
                    !_rules.IsAvailable(UnitTypeId.Squadron(option.Key), option.Value) ||
                    !_rules.CanReserve<SquadronUnitRequest>(UnitKeys.Get(option.Key), option.Value) ||
                    found && option.Value.Price >= selected.Value.Price)
                {
                    continue;
                }

                selected = option;
                found = true;
            }
            return found;
        }

        /// <summary>The cheapest available fighter or interceptor wing that can be queued now, outside the wing cap.</summary>
        internal bool TrySelectPatrolWing(out KeyValuePair<SquadronType, FactionData> cheapest)
        {
            cheapest = default;
            bool found = false;
            foreach (KeyValuePair<SquadronType, FactionData> option in _factionModel.SquadronFactionData)
            {
                ShipClass wingClass = _profileCatalog.Get(UnitTypeId.Squadron(option.Key)).ShipClass;
                if (wingClass != ShipClass.Fighter && wingClass != ShipClass.Interceptor ||
                    !_rules.IsAvailable(UnitTypeId.Squadron(option.Key), option.Value) ||
                    !_rules.CanReserve<SquadronUnitRequest>(UnitKeys.Get(option.Key), option.Value) ||
                    found && option.Value.Price >= cheapest.Value.Price)
                {
                    continue;
                }

                cheapest = option;
                found = true;
            }
            return found;
        }

        /// <summary>G8: the first available hero wing the money pays for, outside the wing cap.</summary>
        internal bool TrySelectHeroWing(out KeyValuePair<SquadronType, FactionData> selected)
        {
            foreach (KeyValuePair<SquadronType, FactionData> option in _factionModel.SquadronFactionData)
            {
                if (_profileCatalog.Get(UnitTypeId.Squadron(option.Key)).ShipClass != ShipClass.HeroStrikecraft ||
                    !_rules.IsAvailable(UnitTypeId.Squadron(option.Key), option.Value) || !_rules.IsAffordable(option.Value) ||
                    !_rules.CanReserve<SquadronUnitRequest>(UnitKeys.Get(option.Key), option.Value))
                {
                    continue;
                }

                selected = option;
                return true;
            }
            selected = default;
            return false;
        }

        private int GetOpeningWingCap() =>
            EnemyWingPricing.HasCheapFighterWing(_factionModel.SquadronFactionData, _profileCatalog)
                ? EnemyWingPricing.CHEAP_OPENING_WING_CAP : EnemyWingPricing.OPENING_WING_CAP;
    }
}
