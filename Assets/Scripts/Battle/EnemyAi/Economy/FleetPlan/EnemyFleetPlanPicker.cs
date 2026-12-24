using System;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using System.Collections.Generic;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// <see cref="EnemyProductionStrategy"/>'s fleet plan pick: counter-weighted job deficits, the kept pick being saved
    /// for and production's view of each unit type (<see cref="IFleetUnitStatus"/>).
    /// </summary>
    internal sealed class EnemyFleetPlanPicker
    {
        /// <summary>Plan-off reason of a tick that uses the fleet plan (purchase row <c>planOff</c>).</summary>
        internal const string PLAN_ON = "none";
        /// <summary>Plan-off reason of a fleet emergency with no kept pick within reach.</summary>
        internal const string PLAN_OFF_EMERGENCY = "emergency";
        /// <summary>
        /// A small or losing fleet without station pressure may save this long for a fleet plan unit, so its income
        /// reaches cruisers and capitals instead of the cheapest ship it can pay for now.
        /// </summary>
        private const float PLAN_SHORT_SAVE_SECONDS = 30f;
        /// <summary>
        /// Money of at least this share of one wave bill, with nothing of the current wave queueable, buys from the
        /// next wave. Half a wave: the 2026-12-01 20:00 AIs held 26–60k against a bill of about 70k.
        /// </summary>
        private const float PLAN_AHEAD_BILL_SHARE = 0.5f;

        private readonly EnemyPurchaseRules _rules;
        private readonly EnemyShipPicker _ships;
        private readonly IEconomyModelObserver _economyModel;
        private readonly IEnemyAiStateProvider _stateProvider;
        private readonly EnemyFactionModel _factionModel;
        private readonly PlayerSlot _owner;
        private readonly EnemyProductionDecisionModel _decisionModel;
        private readonly EnemyUnitLimitModel _unitLimitModel;
        private readonly BattleRules _battleRules;
        private readonly ForceCompositionBuilder _forceBuilder;
        private readonly UnitCombatProfileCatalog _profileCatalog;
        private readonly EnemyCounterProductionModel _counterModel;
        private readonly HostileIntelModel _intel;
        private readonly EnemyStationPressureTracker _stationPressure;
        private readonly EnemyFleetPlanModel _fleetPlan;
        private readonly IIncomeRate _incomeRate;
        private readonly EnemyPurchaseRecorder _recorder;
        private readonly FleetPlanSaving _planSaving = new FleetPlanSaving();
        private readonly FleetUnitStatus _unitStatus;
        private readonly float[] _jobWeights = new float[EnemyFleetPlanModel.JobCount];
        private readonly List<double> _candidateScores = new List<double>();
        private readonly System.Text.StringBuilder _fleetPlanText = new System.Text.StringBuilder();

        internal EnemyFleetPlanPicker(
            EnemyPurchaseRules rules,
            EnemyShipPicker ships,
            IEconomyModelObserver economyModel,
            IEnemyAiStateProvider stateProvider,
            EnemyFactionModel factionModel,
            PlayerSlot owner,
            EnemyProductionDecisionModel decisionModel,
            EnemyUnitLimitModel unitLimitModel,
            BattleRules battleRules,
            ForceCompositionBuilder forceBuilder,
            UnitCombatProfileCatalog profileCatalog,
            EnemyCounterProductionModel counterModel,
            HostileIntelModel intel,
            EnemyStationPressureTracker stationPressure,
            EnemyFleetPlanModel fleetPlan,
            IIncomeRate incomeRate,
            EnemyPurchaseRecorder recorder)
        {
            _rules = rules;
            _ships = ships;
            _economyModel = economyModel;
            _stateProvider = stateProvider;
            _factionModel = factionModel;
            _owner = owner;
            _decisionModel = decisionModel;
            _unitLimitModel = unitLimitModel;
            _battleRules = battleRules;
            _forceBuilder = forceBuilder;
            _profileCatalog = profileCatalog;
            _counterModel = counterModel;
            _intel = intel;
            _stationPressure = stationPressure;
            _fleetPlan = fleetPlan;
            _incomeRate = incomeRate;
            _recorder = recorder;
            _unitStatus = new FleetUnitStatus(this);
        }

        /// <summary>
        /// Re-evaluates the fleet plan's tier, wave and job fill with the current money and income. First releases a kept
        /// pick that is locked again (a dock ship after the dock is lost), so its money is free for every buy of this tick,
        /// also while the plan is off.
        /// </summary>
        internal void Evaluate()
        {
            if (_planSaving.TryGet(BattleClock.CurrentElapsed, out FleetPlanPick kept) &&
                !_unitStatus.IsUnlocked(kept.Unit))
            {
                _planSaving.Clear();
            }

            _fleetPlan.Evaluate(_economyModel.Money, _incomeRate.IncomePerSecond, _unitStatus);
            _factionModel.IsDockNeeded = _factionModel.HasFleetPlanLevel && _fleetPlan.HasJobOnlyTheDockFills();
            if (_factionModel.HasFleetPlanLevel)
            {
                _recorder.RecordRegularShips(_fleetPlan, _factionModel.CurrentLevel);
            }
        }

        /// <summary>Production's view of each unit type, as the fleet plan reads it.</summary>
        internal IFleetUnitStatus UnitStatus => _unitStatus;

        /// <summary>Price of the plan unit being saved for; 0 when nothing is saved for.</summary>
        internal float SavedPickPrice => _planSaving.TryGet(BattleClock.CurrentElapsed, out FleetPlanPick kept)
            ? _rules.GetData(kept.Unit).Price : 0f;

        /// <summary>
        /// Plan Step 4 (D4, user 2026-12-09): the money saved for the kept pick is a floor. A purchase beside the plan
        /// (any unit, platform, research or station other than the kept pick itself) is allowed only when the money left
        /// after it still pays the kept pick, except while the station is critical or the fleet is below its minimum.
        /// A held purchase writes a <c>savedMoneyHeld</c> row (one per change of its path's item or kept pick).
        /// Battle 20261208_162443: an Empire AI saving for an Executor spent 37,500 on other ships meanwhile.
        /// </summary>
        /// <param name="path">The spender, as the telemetry row names it (fallback, platform, scout, ...).</param>
        /// <param name="item">What the spender would buy: unit, platform, research or request id.</param>
        internal bool LeavesSavedMoney(string path, string item, float price)
        {
            if (!_planSaving.TryGet(BattleClock.CurrentElapsed, out FleetPlanPick kept) ||
                item == kept.Unit.ToString() || _stationPressure.IsStationCritical ||
                _decisionModel.NeedsMinimumFleet(_rules.CountReservedShips()))
            {
                return true;
            }

            float savedPrice = _rules.GetData(kept.Unit).Price;
            if (_economyModel.Money - price >= savedPrice)
            {
                return true;
            }

            _recorder.RecordSavedMoneyHeld(path, item, price, savedPrice, kept.Unit);
            return false;
        }

        /// <summary>
        /// Why this tick does not use the fleet plan; <see cref="PLAN_ON"/> when it does. The plan buys from its level
        /// while a job of its template can be ordered. A critical station, missing capture wings and a fleet that dies
        /// fast (<c>emergency</c>, unless a kept pick is within reach: <see cref="HasReachableKeptPick"/>) keep their own
        /// paths (what arrives in time); below the plan level (<c>level1</c>) the
        /// opening rules hold (capture wings, at most two level-1 corvettes); <c>noJobs</c>: no template job has an
        /// offered unit.
        /// </summary>
        internal string GetPlanOffReason(bool critical, bool needsCaptureWings) =>
            !_factionModel.HasFleetPlanLevel ? "level1"
            : critical ? "critical"
            : needsCaptureWings ? "captureWings"
            : !_fleetPlan.HasOpenJobs ? "noJobs"
            : _stateProvider.TryGetFleetEmergency(out _, out _) && !HasReachableKeptPick() ? PLAN_OFF_EMERGENCY
            : PLAN_ON;

        /// <summary>
        /// Plan Step 4b (D7): a kept pick that can still be ordered for an open job and that the money reaches within
        /// <see cref="PLAN_SHORT_SAVE_SECONDS"/> of income. A fleet emergency keeps the plan on for it, so it is bought
        /// when paid instead of the fallback spending its money.
        /// </summary>
        private bool HasReachableKeptPick() =>
            _planSaving.TryGet(BattleClock.CurrentElapsed, out FleetPlanPick kept) &&
            _fleetPlan.IsOpenFor(kept.Job, kept.Unit) && CanOrderForPlan(kept.Unit) &&
            _rules.GetData(kept.Unit).Price <= _economyModel.Money + _incomeRate.IncomePerSecond * PLAN_SHORT_SAVE_SECONDS;

        /// <summary>
        /// Plan Step 4b: a fleet emergency that turns the plan off (no kept pick within reach) releases the kept pick, so
        /// its money buys what arrives in time, as before the saved-money floor.
        /// </summary>
        internal void ReleaseKeptPick() => _planSaving.Clear();

        /// <summary>
        /// Run G: the saving for the kept pick ends when that unit's purchase is processed, not when the money first pays
        /// it; until then <see cref="LeavesSavedMoney"/> holds every spender beside the plan.
        /// </summary>
        internal void NoteBought(UnitTypeId unit)
        {
            if (_planSaving.TryGet(BattleClock.CurrentElapsed, out FleetPlanPick kept) && kept.Unit.Equals(unit))
            {
                _planSaving.Clear();
            }
        }

        /// <summary>
        /// The fleet plan's next unit. Under station pressure only the money counts; a fleet that must buy now
        /// (<paramref name="buyNow"/>) may save <see cref="PLAN_SHORT_SAVE_SECONDS"/> of income; a strong one up to the
        /// wave budget. A ship job's Quality and Standard entries may also cost up to the grade reach
        /// (<see cref="EnemyFleetPlanModel.GetGradeReach"/>; the money alone while the station is critical), so a Cheap
        /// ship is picked only when no better one is within it. Wings join from the minimum fleet on, while wings have
        /// room. A pick the money does not pay yet is kept as the pick (<see cref="FleetPlanSaving"/>) until it is
        /// bought, cannot be ordered, its job is full, or its price leaves the spend limit and the grade reach.
        /// </summary>
        internal bool TrySelectPlanUnit(int shipCount, bool hasSquadronRoom, bool buyNow,
            out UnitTypeId selectedId, out FactionData selectedData)
        {
            selectedId = default;
            selectedData = null;
            UpdateJobWeights();
            // The plan's own wing gaps open wing buys for the plan only: free hangar fighters over their target must not
            // close the bomber job (2026-12-01 20:00: FighterCover 10/4 held BomberStrike at 5/10). The other wing paths
            // keep the total wing limit (2026-12-01 22:00: 75 wings in 5 minutes when they shared this rule).
            bool planWingGap = _fleetPlan.GetDeficit(FleetJob.BomberStrike) +
                _fleetPlan.GetDeficit(FleetJob.FighterCover) > 0;
            bool allowWings = (hasSquadronRoom || planWingGap) && !_decisionModel.NeedsMinimumFleet(shipCount);
            // Battle 20261206_193905: the Empire AI saved 20k for a Xyston, then an Allegiance, while it defended its
            // station at 7 ships against 17; the station only counted as pressed once damaged. A fleet that defends,
            // whose team station is pressed or that fights unequal saves only briefly.
            bool urgent = _stateProvider.DefendsBase ||
                _stateProvider.HasTeamStationPressure || _stateProvider.IsFightingUnequal;
            float money = _economyModel.Money;
            float income = _incomeRate.IncomePerSecond;
            float spendLimit = _stationPressure.HasPressure ? money
                : buyNow || urgent ? money + income * PLAN_SHORT_SAVE_SECONDS
                : _fleetPlan.Budget;
            // Plan Step 3 (user 2026-12-09): the grade follows money + income in every mode; only a critical station
            // buys what the bank pays.
            float gradeReach = _stationPressure.IsStationCritical ? money
                : _fleetPlan.GetGradeReach(money, income, _factionModel.CurrentLevel);
            float keepLimit = Math.Max(spendLimit, gradeReach);
            int free = _rules.PurchaseCapacityLimit - _unitLimitModel.CurrentUnitCapacity;
            // A kept pick waits for room as well as money: dropping it when the free capacity was short bought a fitting
            // small ship that filled the cap again (battle 2026-12-05 23:03: Xyston/Allegiance picked 176 times, never
            // bought; 141 checks with fits=False).
            // Battle 20261207_125225: an Allegiance kept for Anchor at 9/1 filled (the wave fell to 1 as line ships
            // died) blocked every buy at the cap while 200k banked. A kept pick needs its job still open.
            // Step 3: a kept pick stays while its price is within the spend limit or the grade reach, also under station
            // pressure and when urgent (falling income releases it). Once paid it is bought, not re-picked: a fresh pick
            // with the grown reach could chase a dearer unit. Under station pressure it never waits for room alone.
            // Run G (user 2026-12-09): becoming payable does not end the saving; it ends when the pick is bought
            // (NoteBought). Battle 20261209_223547: cleared here on the payable tick, the second-station level and hero
            // steps spent the money before the ship (11 levels, 3 heroes).
            if (_planSaving.TryGet(BattleClock.CurrentElapsed, out FleetPlanPick kept) &&
                _fleetPlan.IsOpenFor(kept.Job, kept.Unit) && CanOrderForPlan(kept.Unit) &&
                _rules.GetData(kept.Unit).Price <= keepLimit &&
                !(_stationPressure.HasPressure && _rules.IsAffordable(_rules.GetData(kept.Unit)) &&
                  !_rules.FitsRemainingCapacity(_rules.GetData(kept.Unit))) &&
                FleetPlanSaving.CanFitAtCap(_rules.GetData(kept.Unit).UnitCapacity, _rules.PurchaseCapacityLimit))
            {
                selectedId = kept.Unit;
                selectedData = _rules.GetData(kept.Unit);
                RecordFleetPlan(true, kept, spendLimit, gradeReach, false, true);
                return true;
            }
            _planSaving.Clear();
            // D3: away from station pressure a Cheap entry does not beat a better one that only lacks room or, Run H,
            // is busy right now (waiting build, queue limit, no free pipeline): the job is passed over.
            bool betterGradeWaits = !_stationPressure.HasPressure;
            bool found = _fleetPlan.TrySelect(_unitStatus, spendLimit, gradeReach, free, _rules.GetLargestOwnCapacity(),
                _jobWeights, true, allowWings, betterGradeWaits, out FleetPlanPick pick);
            if (_fleetPlan.TryGetBusyPassedJob(out FleetJob busyJob, out UnitTypeId busyCheap,
                    out UnitTypeId busyBetter) && busyBetter.IsShip)
            {
                _recorder.RecordBusyBetterSkipped("plan", busyJob, busyCheap, busyBetter,
                    _rules.GetShipBuyBlock(busyBetter));
            }

            if (_fleetPlan.TryGetHeroWaiting(out FleetJob heroJob, out UnitTypeId hero, out string heroReason))
            {
                _recorder.RecordHeroWaiting(heroJob, hero, heroReason, _rules.GetData(hero).Price);
            }

            bool ahead = !found && !_stationPressure.HasPressure && money >=
                             PLAN_AHEAD_BILL_SHARE * _fleetPlan.GetBill(_fleetPlan.Tier, _unitStatus) &&
                         _fleetPlan.TrySelectNextWave(_unitStatus, money, gradeReach, free,
                             _rules.GetLargestOwnCapacity(), _jobWeights, true, allowWings, betterGradeWaits,
                             out pick);
            found |= ahead;
            RecordFleetPlan(found, pick, spendLimit, gradeReach, ahead, false);
            if (!found)
            {
                return false;
            }

            selectedId = pick.Unit;
            selectedData = _rules.GetData(pick.Unit);
            float pickSpendLimit = ahead ? money : spendLimit;
            if (selectedData.Price > pickSpendLimit &&
                _fleetPlan.TryGetSkippedCheap(pick, _unitStatus, pickSpendLimit, free, out UnitTypeId cheap))
            {
                _recorder.RecordCheapGradeSkipped("plan", pick.Job, cheap, pick.Unit, selectedData.Price, income);
            }

            bool affordable = _rules.IsAffordable(selectedData);
            if ((!_stationPressure.HasPressure || !affordable) && FleetPlanSaving.IsWaitedFor(affordable,
                    pick.FitsCapacity, selectedData.UnitCapacity, _rules.PurchaseCapacityLimit))
            {
                _planSaving.Track(pick, BattleClock.CurrentElapsed);
            }

            return true;
        }

        /// <summary>
        /// Counter picks weight the job deficits instead of picking the unit: a job's weight is 1 + the best counter
        /// score among its units ÷ the best score of all units; 1 for every job while no hostile is known. Screen is
        /// the exception: its raise goes to the fighter wings (<see cref="EnemyFleetJobWeights.PreferFightersOverScreen"/>).
        /// </summary>
        private void UpdateJobWeights()
        {
            Array.Fill(_jobWeights, 1f);
            RaiseCounterJobWeights();
            EnemyFleetJobWeights.PreferFightersOverScreen(_jobWeights);
        }

        /// <remarks>Reuses the ship picker's counter scratch (forces, live counts, candidates).</remarks>
        private void RaiseCounterJobWeights()
        {
            ForceComposition hostileForce = _ships.HostileForce;
            ForceComposition ownForce = _ships.OwnForce;
            List<ProductionCandidate> candidates = _ships.Candidates;
            List<UnitTypeId> candidateIds = _ships.CandidateIds;
            if (!_stateProvider.TryCopyOutmatchingArmada(hostileForce))
            {
                _forceBuilder.BuildKnown(hostileForce, _intel, BattleClock.CurrentElapsed, sighting => true);
            }

            if (hostileForce.IsEmpty)
            {
                return;
            }

            PlayerId self = _owner.Id;
            _forceBuilder.Build(ownForce, entity => entity.Owner == self, _ships.LiveUnitCounts);
            candidates.Clear();
            candidateIds.Clear();
            _ships.CandidateData.Clear();
            foreach (KeyValuePair<ShipType, FactionData> option in _factionModel.ShipFactionData)
            {
                UnitTypeId ship = UnitTypeId.Ship(option.Key);
                _ships.AddCounterOption<ShipUnitRequest>(ship, UnitKeys.Get(option.Key), option.Value,
                    _rules.IsAvailable(ship, option.Value), true, false);
            }

            foreach (KeyValuePair<SquadronType, FactionData> option in _factionModel.SquadronFactionData)
            {
                UnitTypeId wing = UnitTypeId.Squadron(option.Key);
                _ships.AddCounterOption<SquadronUnitRequest>(wing, UnitKeys.Get(option.Key),
                    option.Value, _rules.IsAvailable(wing, option.Value) && !option.Value.IsHero, true, false);
            }

            _counterModel.ScoreAll(ownForce, hostileForce, candidates, _candidateScores, _economyModel.Money,
                _battleRules.MaxUnitCapacity);
            double best = 0.0;
            foreach (double score in _candidateScores)
            {
                best = Math.Max(best, score);
            }

            if (best <= 0.0)
            {
                return;
            }

            for (int i = 0; i < _candidateScores.Count; i++)
            {
                if (_candidateScores[i] > 0.0)
                {
                    _fleetPlan.RaiseJobWeight(candidateIds[i], 1f + (float)(_candidateScores[i] / best), _jobWeights);
                }
            }
        }

        /// <summary>One <c>fleetPlan</c> row per plan evaluation: tier, wave, the pick or the wait, and every job's fill.</summary>
        private void RecordFleetPlan(bool found, FleetPlanPick pick, float spendLimit, float gradeReach, bool ahead,
            bool kept)
        {
            _fleetPlanText.Clear();
            _fleetPlanText.Append(FormattableString.Invariant(
                $"tier={_fleetPlan.Tier};wave={_fleetPlan.Wave};budget={_fleetPlan.Budget:F0};spend={spendLimit:F0};gradeReach={gradeReach:F0};"));
            if (found)
            {
                _fleetPlanText.Append(
                    $"job={pick.Job};unit={pick.Unit};grade={pick.Grade};fits={pick.FitsCapacity};ahead={ahead};kept={kept};");
            }

            _fleetPlanText.Append("deficits=");
            for (int i = 0; i < EnemyFleetPlanModel.JobCount; i++)
            {
                FleetJob job = (FleetJob)i;
                _fleetPlanText.Append(FormattableString.Invariant(
                    $"{job}:{_fleetPlan.GetFilled(job)}/{_fleetPlan.GetTarget(job)}x{_jobWeights[i]:F2},"));
            }
            _fleetPlanText.Append(found ? ";reason=pick" : ";reason=wait");
            // Battle 20261209_223547: 21 Cheap buys beside a better entry in reach; the rows did not say why it was
            // passed over (waiting build, busy pipelines, room). "none" with a better unit: a kept pick that grades no
            // longer allow.
            _fleetPlanText.Append(";betterBlocked=");
            if (found && pick.Grade is (FleetJobGrade.Cheap or FleetJobGrade.LastResort) &&
                _fleetPlan.TryGetPassedBetterEntry(pick.Job, _unitStatus, spendLimit, gradeReach,
                    out UnitTypeId better) && better.IsShip)
            {
                _fleetPlanText.Append(better).Append(':').Append(_rules.GetShipBuyBlock(better));
            }
            else
            {
                _fleetPlanText.Append("none");
            }

            // Hero first (user 2026-12-09): the pick is a hero ship; its purchase row reads path=plan.
            _fleetPlanText.Append(";hero=").Append(found && _unitStatus.IsHero(pick.Unit));
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "fleetPlan", _fleetPlanText.ToString());
        }

        /// <summary>
        /// A fleet plan unit may be bought at all: unlocked, below its purchase limit and able to land; a hero only as a
        /// ship once the minimum fleet stands (hero wings stay with <see cref="EnemyHeroPurchase"/>).
        /// Plan picks skip the station-level tier floor (a level 5 station still buys a Carrack) and the level-1
        /// corvette rules.
        /// </summary>
        private bool IsOfferedForPlan(UnitTypeId unit) =>
            _rules.TryGetData(unit, out FactionData data) && _rules.IsAvailable(unit, data) &&
            (!data.IsHero || unit.IsShip && !_decisionModel.NeedsMinimumFleet(_rules.CountReservedShips())) &&
            (!unit.IsShip || _rules.IsShipClassAllowed(unit)) &&
            _rules.GetReservedCount(unit) < EnemyPurchaseMath.GetPurchaseLimit(data, true) &&
            EnemyPurchaseMath.GetCapacity(data, true) <= _rules.PurchaseCapacityLimit;

        /// <summary><see cref="IsOfferedForPlan"/> and may be queued now: queue limit, no build of the type waiting.</summary>
        private bool CanOrderForPlan(UnitTypeId unit) =>
            IsOfferedForPlan(unit) && (unit.IsShip
                ? _rules.CanReserve<ShipUnitRequest>(UnitKeys.Get(unit.ShipType), _rules.GetData(unit), true)
                : _rules.CanReserve<SquadronUnitRequest>(UnitKeys.Get(unit.SquadronType), _rules.GetData(unit), true));

        /// <summary>D4: wings the hangars of owned ships field; bomber wings fill BomberStrike, the rest FighterCover.</summary>
        private int CountHangarWings(FleetJob job)
        {
            int count = 0;
            foreach (KeyValuePair<ShipType, FactionData> option in _factionModel.ShipFactionData)
            {
                int owned = _unitLimitModel.GetReservedCount<ShipUnitRequest>(UnitKeys.Get(option.Key));
                if (owned == 0)
                {
                    continue;
                }

                foreach (UnitCombatProfile wing in _profileCatalog.Get(UnitTypeId.Ship(option.Key)).Hangar)
                {
                    if (wing.ShipClass == ShipClass.Bomber == (job == FleetJob.BomberStrike))
                    {
                        count += owned;
                    }
                }
            }
            return count;
        }

        /// <summary>Production's view of each unit type for the fleet plan.</summary>
        private sealed class FleetUnitStatus : IFleetUnitStatus
        {
            private readonly EnemyFleetPlanPicker _picker;

            public FleetUnitStatus(EnemyFleetPlanPicker picker) => _picker = picker;

            public bool IsUnlocked(UnitTypeId unit) =>
                _picker._rules.TryGetData(unit, out FactionData data) && _picker._rules.IsAvailable(unit, data);

            public bool IsLockedByDock(UnitTypeId unit) =>
                _picker._rules.TryGetData(unit, out FactionData data) && _picker._rules.IsLockedByDock(unit, data);

            public bool IsOffered(UnitTypeId unit) => _picker.IsOfferedForPlan(unit);
            public bool CanOrder(UnitTypeId unit) => _picker.CanOrderForPlan(unit);
            public float GetPrice(UnitTypeId unit) => _picker._rules.GetData(unit).Price;
            public float GetCombatValue(UnitTypeId unit) => _picker._profileCatalog.Get(unit).GetCombatValue();
            public int GetCapacity(UnitTypeId unit) => _picker._rules.GetData(unit).UnitCapacity;
            public int GetOwned(UnitTypeId unit) => _picker._rules.GetReservedCount(unit);
            public int GetHangarWings(FleetJob job) => _picker.CountHangarWings(job);

            public bool IsHero(UnitTypeId unit) =>
                _picker._rules.TryGetData(unit, out FactionData data) && data.IsHero;
        }
    }
}
