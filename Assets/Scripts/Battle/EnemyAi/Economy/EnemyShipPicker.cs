using System;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using System.Collections.Generic;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// <see cref="EnemyProductionStrategy"/>'s ship choices: balance, critical-station defender, counter pick, hero ship,
    /// ship tier rules and the ship reserve. Owns the counter scratch (forces, live counts, candidates) that
    /// <see cref="EnemyFleetPlanPicker"/> reuses for its job weights.
    /// </summary>
    internal sealed class EnemyShipPicker
    {
        /// <summary>A fleet below this many ships counts as small for defense platform choices.</summary>
        internal const int SAVING_MIN_SHIPS = 10;
        /// <summary>A late defender is bought only while the station's defense rates at least this (attackers below 3×).</summary>
        internal const float LATE_DEFENDER_MIN_ADVANTAGE = 1f / 3f;

        private const int MAX_LEVEL1_CORVETTES = 2;
        /// <summary>Ships more than this many levels below the station level are no longer bought.</summary>
        private const int SHIP_TIER_SPAN = 1;

        private readonly EnemyPurchaseRules _rules;
        private readonly IEnemyPurchaseProcessor _purchaseProcessor;
        private readonly IEconomyModelObserver _economyModel;
        private readonly IEnemyAiStateProvider _stateProvider;
        private readonly IEnemyStructurePlacementService _enemyStructurePlacementService;
        private readonly IProductionAccess _productionAccess;
        private readonly EnemyFactionModel _factionModel;
        private readonly PlayerSlot _owner;
        private readonly EnemyProductionDecisionModel _decisionModel;
        private readonly EnemyUnitLimitModel _unitLimitModel;
        private readonly ReinforcementData _reinforcementData;
        private readonly ForceCompositionBuilder _forceBuilder;
        private readonly UnitCombatProfileCatalog _profileCatalog;
        private readonly EnemyCounterProductionModel _counterModel;
        private readonly HostileIntelModel _intel;
        private readonly EnemyStationPressureTracker _stationPressure;
        private readonly EnemyFleetPlanModel _fleetPlan;
        private readonly IIncomeRate _incomeRate;
        private readonly EnemyPurchaseRecorder _recorder;

        private readonly ForceComposition _ownForce = new ForceComposition();
        private readonly ForceComposition _hostileForce = new ForceComposition();
        private readonly Dictionary<UnitTypeId, int> _liveUnitCounts = new Dictionary<UnitTypeId, int>();
        private readonly List<ProductionCandidate> _candidates = new List<ProductionCandidate>();
        private readonly List<(KeyValuePair<ShipType, FactionData> Option, float Arrival, float PerCredit, float PerSlot)>
            _criticalShips = new List<(KeyValuePair<ShipType, FactionData>, float, float, float)>();
        private readonly List<UnitTypeId> _candidateIds = new List<UnitTypeId>();
        private readonly List<FactionData> _candidateData = new List<FactionData>();
        /// <summary>The unit of the last <c>fallbackJobFull</c> row: one row per change of unit.</summary>
        private UnitTypeId _lastJobFullUnit;
        private bool _hasJobFullRow;

        internal EnemyShipPicker(
            EnemyPurchaseRules rules,
            IEnemyPurchaseProcessor purchaseProcessor,
            IEconomyModelObserver economyModel,
            IEnemyAiStateProvider stateProvider,
            IEnemyStructurePlacementService enemyStructurePlacementService,
            IProductionAccess productionAccess,
            EnemyFactionModel factionModel,
            PlayerSlot owner,
            EnemyProductionDecisionModel decisionModel,
            EnemyUnitLimitModel unitLimitModel,
            ReinforcementData reinforcementData,
            ForceCompositionBuilder forceBuilder,
            UnitCombatProfileCatalog profileCatalog,
            EnemyCounterProductionModel counterModel,
            HostileIntelModel intel,
            EnemyStationPressureTracker stationPressure,
            EnemyFleetPlanModel fleetPlan,
            IIncomeRate incomeRate,
            EnemyPurchaseRecorder recorder)
        {
            _fleetPlan = fleetPlan;
            _incomeRate = incomeRate;
            _recorder = recorder;
            _rules = rules;
            _purchaseProcessor = purchaseProcessor;
            _economyModel = economyModel;
            _stateProvider = stateProvider;
            _enemyStructurePlacementService = enemyStructurePlacementService;
            _productionAccess = productionAccess;
            _factionModel = factionModel;
            _owner = owner;
            _decisionModel = decisionModel;
            _unitLimitModel = unitLimitModel;
            _reinforcementData = reinforcementData;
            _forceBuilder = forceBuilder;
            _profileCatalog = profileCatalog;
            _counterModel = counterModel;
            _intel = intel;
            _stationPressure = stationPressure;
        }

        internal ForceComposition OwnForce => _ownForce;
        internal ForceComposition HostileForce => _hostileForce;
        internal Dictionary<UnitTypeId, int> LiveUnitCounts => _liveUnitCounts;
        internal List<ProductionCandidate> Candidates => _candidates;
        internal List<UnitTypeId> CandidateIds => _candidateIds;
        internal List<FactionData> CandidateData => _candidateData;
        /// <summary>
        /// The last <see cref="TrySelectShip"/> call with job targets found ships, but every one over its job limit, so
        /// it selected none.
        /// </summary>
        internal bool AllShipJobsFull { get; private set; }

        /// <summary>
        /// Money optional satellites leave alone for the fleet (P6, user 2026-11-23). A choice that fits the free
        /// capacity keeps its whole price. A choice that does not fit (the unit cap) keeps money only while the fleet
        /// fights, and then only <see cref="GetReplacementPrice"/>: in a quiet phase the money arms pads instead.
        /// </summary>
        internal float GetShipReserve(bool hasShipOption, FactionData shipChoice, float lastShipLossAt)
        {
            if (!hasShipOption)
            {
                return 0f;
            }

            bool fits = _rules.FitsRemainingCapacity(shipChoice);
            bool fighting = !fits && IsFleetFighting(lastShipLossAt);
            return EnemyPurchaseMath.SelectShipReserve(shipChoice.Price, fits, fighting,
                fighting ? GetReplacementPrice(shipChoice) : 0f);
        }

        /// <summary>
        /// Rates every buildable ship and squadron against all hostile units; units already bought but not yet
        /// in play count toward the own force so the same counter is not bought twice.
        /// </summary>
        internal bool TrySelectCounterUnit(
            bool shipsOnly,
            bool hasSquadronRoom,
            bool requireAffordable,
            bool respectJobTargets,
            out UnitTypeId selectedId,
            out FactionData selectedData)
        {
            selectedId = default;
            selectedData = null;
            PlayerId self = _owner.Id;
            // Counters answer what the team has seen of the enemy, not the whole hidden map; an armada that threatens a
            // team asset and outmatches the fleet is answered alone, so new ships are bought to beat it.
            if (!_stateProvider.TryCopyOutmatchingArmada(_hostileForce))
            {
                _forceBuilder.BuildKnown(_hostileForce, _intel, BattleClock.CurrentElapsed, sighting => true);
            }
            // A fleet that dies fast with no station pressure buys like a critical station: what arrives in time.
            bool fleetEmergency = _stateProvider.TryGetFleetEmergency(out float fleetTimeToLoss, out _);
            bool emergency = _stationPressure.IsStationCritical || fleetEmergency;
            float timeToLoss = fleetEmergency
                ? Math.Min(_stationPressure.EstimatedTimeToLossSeconds, fleetTimeToLoss)
                : _stationPressure.EstimatedTimeToLossSeconds;
            if (_hostileForce.IsEmpty && !emergency)
            {
                return false;
            }

            _forceBuilder.Build(_ownForce, entity => entity.Owner == self, _liveUnitCounts);
            _candidates.Clear();
            _candidateIds.Clear();
            _candidateData.Clear();
            foreach (KeyValuePair<ShipType, FactionData> option in _factionModel.ShipFactionData)
            {
                UnitTypeId unitId = UnitTypeId.Ship(option.Key);
                // D7: hero ships have their own rule (TryBuyHeroShip), never a counter pick.
                AddCounterOption<ShipUnitRequest>(unitId, option.Key.ToString(), option.Value,
                    !option.Value.IsHero && _rules.IsAvailable(option.Value) && _rules.IsShipClassAllowed(unitId) &&
                    IsShipTierAllowed(option.Value, unitId), hasSquadronRoom, requireAffordable);
            }

            // Bombers fight beside ships: with no own ship to go with they only wait at a hold and die there.
            // A critical station is the exception: its defence wings fly to the station, not to a hold.
            bool hasOwnShips = HasLiveShips() || _stationPressure.IsStationCritical;
            foreach (KeyValuePair<SquadronType, FactionData> option in _factionModel.SquadronFactionData)
            {
                UnitTypeId squadronId = UnitTypeId.Squadron(option.Key);
                bool bomber = _profileCatalog.Get(squadronId).ShipClass == ShipClass.Bomber;
                AddCounterOption<SquadronUnitRequest>(squadronId, option.Key.ToString(),
                    option.Value, !shipsOnly && hasSquadronRoom && (hasOwnShips || !bomber), hasSquadronRoom,
                    requireAffordable);
            }

            // G4.3 (2026-11-30): slots are priced against the live fleet cap, not the free remainder: at 1 free slot a
            // 25-population flagship cost 25× a 1-slot unit and was never picked (Executor, Viscount, MC80, Xyston).
            if (!_counterModel.TrySelect(_ownForce, _hostileForce, _candidates, out int index,
                    _economyModel.Money,
                    _reinforcementData.MaxUnitCapacity,
                    emergency, timeToLoss))
            {
                return false;
            }

            selectedId = _candidateIds[index];
            selectedData = _candidateData[index];
            // D4: outside the fleet plan a ship whose job is over its limit gives way to the best other candidate; with
            // none left there is no counter pick (the balance pick decides next). So does a Cheap ship while a better
            // entry of its job is within the grade reach (plan Step 3). A critical station buys what arrives in time.
            if (respectJobTargets && !_stationPressure.IsStationCritical &&
                (IsJobFull(selectedId) || IsCheapGradeSkipped(selectedId)))
            {
                if (!RemoveJobFullCandidates() || !_counterModel.TrySelect(_ownForce, _hostileForce, _candidates,
                        out int openIndex, _economyModel.Money, _reinforcementData.MaxUnitCapacity, emergency, timeToLoss))
                {
                    selectedId = default;
                    selectedData = null;
                    return false;
                }

                selectedId = _candidateIds[openIndex];
                selectedData = _candidateData[openIndex];
            }
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "counter-selection",
                $"unit={selectedId};candidates={_candidates.Count};score={_counterModel.SelectedScore:F6};" +
                $"strikecraftCovered={_counterModel.StrikecraftCovered};" +
                $"capacity={_unitLimitModel.CurrentUnitCapacity}/{_rules.PurchaseCapacityLimit};" +
                $"live={_unitLimitModel.DeployedUnitCapacity}/{_reinforcementData.MaxUnitCapacity};" +
                $"required={selectedData.UnitCapacity};cost={selectedData.Price};money={_economyModel.Money}");
            return true;
        }

        /// <summary>
        /// Counts pending units of this type into the own force; adds it as a candidate when
        /// <paramref name="isSelectable"/>. A carrier's hangar is valued only while squadrons have room, because
        /// hangar squadrons share the squadron cap.
        /// </summary>
        internal void AddCounterOption<TRequest>(
            UnitTypeId unitTypeId,
            string requestId,
            FactionData data,
            bool isSelectable,
            bool hasSquadronRoom,
            bool requireAffordable)
        {
            _liveUnitCounts.TryGetValue(unitTypeId, out int liveCount);
            int reservedCount = _unitLimitModel.GetReservedCount<TRequest>(requestId);
            int pendingCount = reservedCount - liveCount;
            for (int i = 0; i < pendingCount; i++)
            {
                _ownForce.AddNew(_profileCatalog.Get(unitTypeId), true);
            }

            // Select the next reinforcement before checking free population. Otherwise every small
            // loss gets replaced by a cheap ship and a selected capital can never fit.
            if (!isSelectable || !_rules.IsAvailable(data) || !_rules.CanReserve<TRequest>(requestId, data, true))
            {
                return;
            }

            if (requireAffordable && !_rules.IsAffordable(data))
            {
                return;
            }

            if (_stationPressure.IsStationCritical && (!_rules.IsAffordable(data) ||
                // A defender for a falling station must land now: it needs live fleet room, not reserve room.
                _unitLimitModel.DeployedUnitCapacity + data.UnitCapacity > _reinforcementData.MaxUnitCapacity))
            {
                return;
            }

            _candidates.Add(new ProductionCandidate(_profileCatalog.Get(unitTypeId), data.Price,
                Math.Max(reservedCount, liveCount), hasSquadronRoom, data.UnitCapacity,
                GetArrivalSeconds(unitTypeId, data)));
            _candidateIds.Add(unitTypeId);
            _candidateData.Add(data);
        }

        /// <param name="capacityBlocked">The owner's last evaluation hit the unit cap (W34 b); read, never written.</param>
        /// <param name="respectJobTargets">
        /// A pick outside the fleet plan (D4): a ship whose job is full (<see cref="EnemyFleetPlanModel.IsFallbackJobFull"/>)
        /// gives way to the best other ship; with none left nothing is selected (<see cref="AllShipJobsFull"/>). So does a
        /// Cheap ship while a better entry of its job is within the grade reach (<see cref="WaitsForBetterGrade"/>).
        /// Ignored while the station is critical.
        /// </param>
        internal bool TrySelectShip(
            int shipCount,
            bool capacityBlocked,
            out KeyValuePair<ShipType, FactionData> selected,
            bool requireAffordable = false,
            bool capitalOnly = false,
            bool allowLateDefender = false,
            bool respectJobTargets = false)
        {
            if (respectJobTargets)
            {
                AllShipJobsFull = false;
            }

            bool found = SelectShip(shipCount, capacityBlocked, out selected, requireAffordable, capitalOnly,
                allowLateDefender, false);
            if (!found || !respectJobTargets || _stationPressure.IsStationCritical)
            {
                return found;
            }

            UnitTypeId first = UnitTypeId.Ship(selected.Key);
            bool jobFull = IsJobFull(first);
            if (!jobFull && !IsCheapGradeSkipped(first))
            {
                return true;
            }

            if (SelectShip(shipCount, capacityBlocked, out selected, requireAffordable, capitalOnly, allowLateDefender,
                    true))
            {
                return true;
            }

            // D4 (user 2026-12-08): every candidate's job is at its limit → no ship; the money waits for the next
            // wave's targets, platforms and research (battle 20261208_141800: 103 full-job buys under the old exemption).
            // A Cheap ship waiting for a better grade (plan Step 3) holds the money too, but is not a full job.
            AllShipJobsFull = jobFull;
            return false;
        }

        private bool SelectShip(
            int shipCount,
            bool capacityBlocked,
            out KeyValuePair<ShipType, FactionData> selected,
            bool requireAffordable,
            bool capitalOnly,
            bool allowLateDefender,
            bool skipFullJobs)
        {
            selected = default;
            bool found = false;
            float bestPriority = float.MaxValue;
            _criticalShips.Clear();
            KeyValuePair<ShipType, FactionData> bestPerSlot = default;
            float bestSlotValue = 0f;
            int dearest = 0;
            KeyValuePair<ShipType, FactionData> lateDefender = default;
            float lateArrival = float.PositiveInfinity;
            foreach (KeyValuePair<ShipType, FactionData> option
                     in _factionModel.ShipFactionData)
            {
                // Affordability is checked after selection so the AI saves for higher-tier ships.
                UnitTypeId unitType = UnitTypeId.Ship(option.Key);
                // D7: hero ships have their own rule (TryBuyHeroShip), never a balance pick.
                if (option.Value.IsHero || !_rules.IsAvailable(option.Value) || !_rules.IsShipClassAllowed(unitType) ||
                    !IsShipTierAllowed(option.Value, unitType) ||
                    !_rules.CanReserve<ShipUnitRequest>(
                        option.Key.ToString(),
                        option.Value, true))
                {
                    continue;
                }

                if (requireAffordable && (!_rules.IsAffordable(option.Value) || !_rules.FitsRemainingCapacity(option.Value)))
                {
                    continue;
                }

                if (capitalOnly && !_factionModel.IsAssaultCapital(option.Key, _profileCatalog.Get(unitType).ShipClass))
                {
                    continue;
                }

                if (skipFullJobs && (IsOverJobLimit(unitType) || WaitsForBetterGrade(unitType, out _, out _)))
                {
                    continue;
                }

                int reservedCount = _unitLimitModel.GetReservedCount<ShipUnitRequest>(
                    option.Key.ToString());
                float combatValuePerCredit = _profileCatalog.Get(unitType).GetCombatValue() /
                    Math.Max(1, option.Value.Price);
                bool fits = _rules.FitsRemainingCapacity(option.Value);
                // Saving for a ship that does not fit the free capacity stays allowed (dreadnoughts, battlecruisers
                // are built for the future), at a lower priority than ships that fit (W34, user 2026-11-22; W46).
                float priority = _decisionModel.CalculateShipPriority(
                    _stateProvider.NeedsQuickShips,
                    shipCount,
                    reservedCount,
                    option.Value.BuildTime,
                    option.Value.UnitCapacity,
                    combatValuePerCredit,
                    fits);
                if (_stationPressure.IsStationCritical)
                {
                    if (combatValuePerCredit <= 0f)
                    {
                        continue;
                    }

                    float arrival = GetArrivalSeconds(unitType, option.Value);
                    if (float.IsPositiveInfinity(arrival))
                    {
                        continue;
                    }

                    if (!(arrival <= _stationPressure.EstimatedTimeToLossSeconds))
                    {
                        if (arrival < lateArrival)
                        {
                            lateDefender = option;
                            lateArrival = arrival;
                        }
                        continue;
                    }
                    _criticalShips.Add((option, arrival, combatValuePerCredit,
                        _profileCatalog.Get(unitType).GetCombatValue() / Math.Max(1, option.Value.UnitCapacity)));
                    continue;
                }
                float perSlot = _profileCatalog.Get(unitType).GetCombatValue() / Math.Max(1, option.Value.UnitCapacity);
                dearest = Math.Max(dearest, option.Value.Price);
                if (fits && perSlot > bestSlotValue)
                {
                    bestPerSlot = option;
                    bestSlotValue = perSlot;
                }
                if (!found || priority < bestPriority ||
                    priority == bestPriority && option.Value.Price < selected.Value.Price)
                {
                    selected = option;
                    bestPriority = priority;
                    found = true;
                }
            }

            if (_stationPressure.IsStationCritical)
            {
                if (TrySelectCriticalShip(out selected))
                {
                    return true;
                }
                // 2026-11-29 F4: nothing arrives before the estimated loss → the quickest paid defender still goes when
                // asked; a late ship beats a lost station with the money banked (23k unspent while a Rebel station fell).
                if (!allowLateDefender || !requireAffordable || float.IsPositiveInfinity(lateArrival))
                {
                    return false;
                }
                // Battle 20261207_125225: 12 late defenders (38–56 s away, station lost in 0.5–34 s) each died alone
                // against 25–40 attackers. Against a 3× stronger siege the money waits for a massed wave.
                if (_stationPressure.DefenseAdvantage < LATE_DEFENDER_MIN_ADVANTAGE)
                {
                    EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "lateDefenderSkipped",
                        FormattableString.Invariant(
                            $"unit={lateDefender.Key};etaSeconds={lateArrival:F1};timeToLoss={_stationPressure.EstimatedTimeToLossSeconds:F1};defense={_stationPressure.DefenseAdvantage:F2};{_stationPressure.CriticalFields}"));
                    return false;
                }
                selected = lateDefender;
                EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "criticalLateDefender",
                    FormattableString.Invariant(
                        $"unit={lateDefender.Key};etaSeconds={lateArrival:F1};timeToLoss={_stationPressure.EstimatedTimeToLossSeconds:F1};{_stationPressure.CriticalFields}"));
                return true;
            }
            // At the unit cap with money for the dearest candidate, a freed slot goes to the best value per slot (W34 b).
            if (found && capacityBlocked && bestSlotValue > 0f && _economyModel.Money >= dearest)
            {
                selected = bestPerSlot;
            }

            return found;
        }

        /// <summary>
        /// Arrival time of the quickest affordable ship that fits the free capacity (W36 critical rule). With none
        /// affordable, the quickest unlocked one that fits (I4): no money must not make the station look safer.
        /// </summary>
        internal float GetQuickestDefenderArrival()
        {
            float quickest = float.PositiveInfinity;
            float quickestUnpaid = float.PositiveInfinity;
            foreach (KeyValuePair<ShipType, FactionData> option in _factionModel.ShipFactionData)
            {
                UnitTypeId unitType = UnitTypeId.Ship(option.Key);
                // A unique type (hero, dreadnought) already queued or alive cannot be bought as a defender.
                if (!_rules.IsAvailable(option.Value) || !_rules.FitsRemainingCapacity(option.Value) ||
                    !_rules.IsShipClassAllowed(unitType) || _profileCatalog.Get(unitType).GetCombatValue() <= 0f ||
                    !_rules.CanReserve<ShipUnitRequest>(option.Key.ToString(), option.Value, true))
                {
                    continue;
                }

                float arrival = GetArrivalSeconds(unitType, option.Value);
                quickestUnpaid = Math.Min(quickestUnpaid, arrival);
                if (_rules.IsAffordable(option.Value))
                {
                    quickest = Math.Min(quickest, arrival);
                }
            }
            return float.IsPositiveInfinity(quickest) ? quickestUnpaid : quickest;
        }

        /// <summary>A ship type that may be ordered now and fits the free capacity, whatever its price (P5).</summary>
        internal bool HasFittingShipType()
        {
            foreach (KeyValuePair<ShipType, FactionData> option in _factionModel.ShipFactionData)
            {
                UnitTypeId unitType = UnitTypeId.Ship(option.Key);
                if (_rules.IsAvailable(option.Value) && _rules.IsShipClassAllowed(unitType) &&
                    _rules.FitsRemainingCapacity(option.Value) &&
                    _rules.CanReserve<ShipUnitRequest>(option.Key.ToString(), option.Value, true))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Queue wait + build time, plus travel to the station threat when one is known, else to the fight of a fleet
        /// emergency (the safe point of its hit-and-run cycle, or its ships).
        /// </summary>
        internal float GetArrivalSeconds(UnitTypeId unitTypeId, FactionData data)
        {
            float travel = 0f;
            Vector3 fleetPoint = default;
            bool toFleet = !_stationPressure.HasThreatPosition &&
                _stateProvider.TryGetFleetEmergency(out _, out fleetPoint);
            if ((_stationPressure.HasThreatPosition || toFleet) &&
                _productionAccess.TryGetProductionBase(out var productionBase))
            {
                Vector3 threat = toFleet ? fleetPoint :
                    new Vector3(_stationPressure.ThreatX, _stationPressure.ThreatY, _stationPressure.ThreatZ);
                Vector3 offset = threat - productionBase.GetFacade<IEntityTransformFacade>().Transform.position;
                offset.y = 0f;
                travel = unitTypeId.IsShip
                    ? _profileCatalog.GetShipTravelTime(unitTypeId.ShipType, offset.magnitude)
                    : _profileCatalog.GetSquadronTravelTime(unitTypeId.SquadronType, offset.magnitude);
            }
            return _purchaseProcessor.GetQueueRemainingTime(unitTypeId.ToString()) + data.BuildTime + travel;
        }

        /// <summary>True when any ship type is unlocked at the current level and within its limits.</summary>
        internal bool CanOrderAnyShip()
        {
            foreach (KeyValuePair<ShipType, FactionData> option in _factionModel.ShipFactionData)
            {
                UnitTypeId unitType = UnitTypeId.Ship(option.Key);
                if (_rules.IsAvailable(option.Value) && _rules.IsShipClassAllowed(unitType) &&
                    IsShipTierAllowed(option.Value, unitType) &&
                    _rules.CanReserve<ShipUnitRequest>(option.Key.ToString(), option.Value, true))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// D7 (user 2026-12-01): the first available hero ship the money pays for, that fits the free capacity and
        /// is able to land.
        /// </summary>
        internal bool TrySelectHeroShip(out KeyValuePair<ShipType, FactionData> selected)
        {
            foreach (KeyValuePair<ShipType, FactionData> option in _factionModel.ShipFactionData)
            {
                if (!option.Value.IsHero || !_rules.IsAvailable(option.Value) || !_rules.IsAffordable(option.Value) ||
                    !_rules.FitsRemainingCapacity(option.Value) || !_rules.IsShipClassAllowed(UnitTypeId.Ship(option.Key)) ||
                    !_rules.CanReserve<ShipUnitRequest>(option.Key.ToString(), option.Value))
                {
                    continue;
                }

                selected = option;
                return true;
            }
            selected = default;
            return false;
        }

        /// <summary>
        /// Own or team station under pressure, the main force in a combat or retreat state, or an own ship lost within
        /// <see cref="EnemyProductionStrategy.RECENT_SHIP_LOSS_SECONDS"/>.
        /// </summary>
        private bool IsFleetFighting(float lastShipLossAt) =>
            _stationPressure.HasPressure || _stateProvider.HasTeamStationPressure ||
            _stateProvider.IsFighting ||
            BattleClock.CurrentElapsed - lastShipLossAt < EnemyProductionStrategy.RECENT_SHIP_LOSS_SECONDS;

        /// <summary>
        /// Price of the ship that one loss would make room for (P6 option D): the choice itself when losing the
        /// largest own ship type frees enough capacity, otherwise the dearest orderable ship that would fit then.
        /// </summary>
        private float GetReplacementPrice(FactionData shipChoice)
        {
            int largestOwn = _rules.GetLargestOwnCapacity();
            int free = _rules.PurchaseCapacityLimit - _unitLimitModel.CurrentUnitCapacity;
            if (EnemyPurchaseMath.FitsAfterOneLoss(shipChoice.UnitCapacity, free, largestOwn))
            {
                return shipChoice.Price;
            }

            int dearest = 0;
            foreach (KeyValuePair<ShipType, FactionData> option in _factionModel.ShipFactionData)
            {
                UnitTypeId unitType = UnitTypeId.Ship(option.Key);
                if (EnemyPurchaseMath.FitsAfterOneLoss(option.Value.UnitCapacity, free, largestOwn) &&
                    _rules.IsAvailable(option.Value) &&
                    _rules.IsShipClassAllowed(unitType) && IsShipTierAllowed(option.Value, unitType) &&
                    _rules.CanReserve<ShipUnitRequest>(option.Key.ToString(), option.Value, true))
                {
                    dearest = Math.Max(dearest, option.Value.Price);
                }
            }
            return dearest;
        }

        /// <summary>
        /// Among ships that arrive before the station falls: those inside the tier span when any arrives in time.
        /// With money for the dearest of them, the best combat value per capacity slot wins (the cap, not money,
        /// limits the fleet); otherwise arrival time per combat value per credit, as before (W35).
        /// </summary>
        private bool TrySelectCriticalShip(out KeyValuePair<ShipType, FactionData> selected)
        {
            selected = default;
            if (_criticalShips.Count == 0)
            {
                return false;
            }

            int floor = GetShipTierFloor();
            bool anyInSpan = false;
            foreach (var candidate in _criticalShips)
            {
                anyInSpan |= candidate.Option.Value.AvailableLevel >= floor;
            }

            int dearest = 0;
            foreach (var candidate in _criticalShips)
            {
                if (!anyInSpan || candidate.Option.Value.AvailableLevel >= floor)
                {
                    dearest = Math.Max(dearest, candidate.Option.Value.Price);
                }
            }

            bool bySlot = _economyModel.Money >= dearest;
            float best = float.MaxValue;
            bool found = false;
            foreach (var candidate in _criticalShips)
            {
                if (anyInSpan && candidate.Option.Value.AvailableLevel < floor)
                {
                    continue;
                }

                float priority = bySlot ? -candidate.PerSlot : Math.Max(1f, candidate.Arrival) / candidate.PerCredit;
                if (found && (priority > best || priority == best &&
                        candidate.Option.Value.Price >= selected.Value.Price))
                {
                    continue;
                }

                selected = candidate.Option;
                best = priority;
                found = true;
            }
            _criticalShips.Clear();
            return found;
        }

        private bool IsLevel1Corvette(FactionData data, UnitTypeId id) =>
            data.AvailableLevel <= 1 && _profileCatalog.Get(id).ShipClass == ShipClass.Corvette;

        private int CountReservedLevel1Corvettes()
        {
            int count = 0;
            foreach (KeyValuePair<ShipType, FactionData> option in _factionModel.ShipFactionData)
            {
                if (IsLevel1Corvette(option.Value, UnitTypeId.Ship(option.Key)))
                {
                    count += _unitLimitModel.GetReservedCount<ShipUnitRequest>(option.Key.ToString());
                }
            }
            return count;
        }

        /// <summary>
        /// Level-1 corvettes answer enemy wings in the opening: none in the first
        /// <see cref="EnemyProductionStrategy.OPENING_NO_CORVETTE_SECONDS"/>, at most <see cref="MAX_LEVEL1_CORVETTES"/>,
        /// and never once level 2 is reached, station emergency included. Other ships are bought only from the station's
        /// level and <see cref="SHIP_TIER_SPAN"/> below it, so a high-level station stops filling its queue with early
        /// frigates; a station about to fall takes any ship that arrives in time. An earlier ship stays on the list while
        /// it fights better per credit than every ship of the span (a faction whose best hulls unlock early).
        /// </summary>
        private bool IsShipTierAllowed(FactionData data, UnitTypeId id)
        {
            if (IsLevel1Corvette(data, id))
            {
                return _factionModel.CurrentLevel == 1 &&
                    BattleClock.CurrentElapsed >= EnemyProductionStrategy.OPENING_NO_CORVETTE_SECONDS &&
                    CountReservedLevel1Corvettes() < MAX_LEVEL1_CORVETTES;
            }

            if (_stationPressure.IsStationCritical)
            {
                return true;
            }

            int floor = GetShipTierFloor();
            return data.AvailableLevel >= floor || GetValuePerCredit(id, data) > GetBestSpanValuePerCredit(floor);
        }

        private float GetValuePerCredit(UnitTypeId id, FactionData data) =>
            _profileCatalog.Get(id).GetCombatValue() / Math.Max(1, data.Price);

        private float GetBestSpanValuePerCredit(int floor)
        {
            float best = 0f;
            foreach (KeyValuePair<ShipType, FactionData> option in _factionModel.ShipFactionData)
            {
                if (option.Value.AvailableLevel >= floor && _rules.IsAvailable(option.Value))
                {
                    best = Math.Max(best, GetValuePerCredit(UnitTypeId.Ship(option.Key), option.Value));
                }
            }

            return best;
        }

        /// <summary>The highest level floor within <see cref="SHIP_TIER_SPAN"/> that still leaves a ship type to buy.</summary>
        private int GetShipTierFloor()
        {
            int level = _factionModel.CurrentLevel;
            for (int floor = level - SHIP_TIER_SPAN; floor > 1; floor--)
            {
                foreach (KeyValuePair<ShipType, FactionData> option in _factionModel.ShipFactionData)
                {
                    if (option.Value.AvailableLevel >= floor && option.Value.AvailableLevel <= level)
                    {
                        return floor;
                    }
                }
            }

            return 1;
        }

        /// <remarks>
        /// A ship type with a build already waiting behind the one in production is not bought again (one in
        /// production, none waiting): the money goes to another type or to the unit being saved for.
        /// </remarks>
        /// <summary>The last force build counted at least one living own ship.</summary>
        private bool HasLiveShips()
        {
            foreach (KeyValuePair<UnitTypeId, int> pair in _liveUnitCounts)
            {
                if (pair.Key.IsShip && pair.Value > 0)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>A ship whose fleet job is over its fallback limit (D4); wings and unlisted units never are.</summary>
        private bool IsOverJobLimit(UnitTypeId unit) =>
            unit.IsShip && _fleetPlan.IsFallbackJobFull(unit, out _, out _, out _);

        /// <summary>
        /// <see cref="IsOverJobLimit"/> for the choice the old rule would buy; writes one <c>fallbackJobFull</c> row per
        /// change of rejected unit.
        /// </summary>
        private bool IsJobFull(UnitTypeId unit)
        {
            if (!unit.IsShip || !_fleetPlan.IsFallbackJobFull(unit, out FleetJob job, out int filled, out int target))
            {
                return false;
            }

            if (!_hasJobFullRow || !_lastJobFullUnit.Equals(unit))
            {
                _hasJobFullRow = true;
                _lastJobFullUnit = unit;
                EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "fallbackJobFull",
                    FormattableString.Invariant($"unit={unit};job={job};owned={filled};target={target}"));
            }

            return true;
        }

        /// <summary>Drops every counter candidate whose job is over its limit; true while any candidate is left.</summary>
        private bool RemoveJobFullCandidates()
        {
            for (int i = _candidateIds.Count - 1; i >= 0; i--)
            {
                if (!IsOverJobLimit(_candidateIds[i]) && !WaitsForBetterGrade(_candidateIds[i], out _, out _))
                {
                    continue;
                }

                _candidates.RemoveAt(i);
                _candidateIds.RemoveAt(i);
                _candidateData.RemoveAt(i);
            }

            return _candidates.Count > 0;
        }

        /// <summary>
        /// Plan Step 3 outside the plan: a ship whose best own grade is Cheap while a better entry of its job is within
        /// the grade reach (<see cref="EnemyFleetPlanModel.IsCheapGradeWaiting"/>). Callers skip it only while the
        /// station is not critical; a fleet emergency is no exemption.
        /// </summary>
        private bool WaitsForBetterGrade(UnitTypeId unit, out FleetJob job, out UnitTypeId better)
        {
            job = default;
            better = default;
            return unit.IsShip && _fleetPlan.IsCheapGradeWaiting(unit,
                _fleetPlan.GetGradeReach(_economyModel.Money, _incomeRate.IncomePerSecond, _factionModel.CurrentLevel),
                _rules.PurchaseCapacityLimit - _unitLimitModel.CurrentUnitCapacity, !_stationPressure.HasPressure,
                out job, out better);
        }

        /// <summary><see cref="WaitsForBetterGrade"/> for the choice the old rule would buy; writes its <c>cheapGradeSkipped</c> row.</summary>
        private bool IsCheapGradeSkipped(UnitTypeId unit)
        {
            if (!WaitsForBetterGrade(unit, out FleetJob job, out UnitTypeId better))
            {
                return false;
            }

            _recorder.RecordCheapGradeSkipped("fallback", job, unit, better, _rules.GetData(better).Price,
                _incomeRate.IncomePerSecond);
            string block = _rules.GetShipBuyBlock(better);
            if (block is EnemyPurchaseRules.BLOCK_WAITING_BUILD or EnemyPurchaseRules.BLOCK_QUEUE)
            {
                _recorder.RecordBusyBetterSkipped("fallback", job, unit, better, block);
            }

            return true;
        }
    }
}
