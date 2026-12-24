using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// <see cref="EnemyProductionStrategy"/>'s purchase telemetry: the purchase row of the main choice and of units bought
    /// outside it, the unit being saved for and since when, the N5 cap-spend row, fitting-ship and production-wait rows.
    /// </summary>
    internal sealed class EnemyPurchaseRecorder
    {
        private readonly IEnemyPurchaseProcessor _purchaseProcessor;
        private readonly IEconomyModelObserver _economyModel;
        private readonly IEnemyAiStateProvider _stateProvider;
        private readonly EnemyStationPressureTracker _stationPressure;
        private readonly PlayerSlot _owner;
        /// <summary>Per held path, the item and kept pick of its last <c>savedMoneyHeld</c> row.</summary>
        private readonly Dictionary<string, (string Item, UnitTypeId Kept)> _savedMoneyHeldRows =
            new Dictionary<string, (string Item, UnitTypeId Kept)>();

        /// <summary>Per <see cref="FleetJob"/>, the state of its last <c>jobWithoutRegularShip</c> row; default: it has one.</summary>
        private readonly (bool Missing, bool StandIn, bool DockSells)[] _regularShipRows =
            new (bool Missing, bool StandIn, bool DockSells)[EnemyFleetPlanModel.JobCount];

        private string _savingUnit = "";
        private float _savingSince = -1f;
        private string _lastCapSpend;
        private bool _shipBuyHeld;
        private UnitTypeId _lastCheapSkipped;
        private UnitTypeId _lastCheapBetter;
        private bool _hasCheapSkipRow;
        private UnitTypeId _lastBusySkipped;
        private UnitTypeId _lastBusyBetter;
        private bool _hasBusySkipRow;
        private UnitTypeId _lastHeroWaiting;
        private string _lastHeroWaitingReason;
        private bool _hasHeroWaitingRow;
        private string _lastCancelHeldReason;
        private UnitTypeId _lastCancelHeldUnit;
        private bool _hasCancelHeldRow;

        internal EnemyPurchaseRecorder(
            IEnemyPurchaseProcessor purchaseProcessor,
            IEconomyModelObserver economyModel,
            IEnemyAiStateProvider stateProvider,
            EnemyStationPressureTracker stationPressure,
            PlayerSlot owner)
        {
            _purchaseProcessor = purchaseProcessor;
            _economyModel = economyModel;
            _stateProvider = stateProvider;
            _stationPressure = stationPressure;
            _owner = owner;
        }

        internal void TrackSaving(string unit)
        {
            if (_savingUnit == unit)
            {
                return;
            }

            _savingUnit = unit;
            _savingSince = BattleClock.CurrentElapsed;
        }

        /// <summary>A ship or a level was bought: nothing is saved for any more.</summary>
        internal void ClearSaving()
        {
            _savingUnit = "";
            _savingSince = -1f;
        }

        internal float GetSavingForSeconds() =>
            _savingSince >= 0f ? Mathf.Max(0f, BattleClock.CurrentElapsed - _savingSince) : 0f;

        /// <summary>A purchase row for a unit bought outside the main choice (surplus ship, scout, patrol wing, interceptor).</summary>
        internal void RecordExtraPurchase(UnitRequest request, string path = "") =>
            EnemyAiTelemetry.RecordPurchase(_owner.Id, _owner.Faction, _stateProvider.CurrentState,
                EnemyProductionCategory.Ship, false, request.Id, request.FactionData.Price, _economyModel.Money,
                _stationPressure.IsStationCritical, 0f, _stationPressure.EstimatedTimeToLossSeconds,
                _savingUnit, GetSavingForSeconds(), path, criticalFields: _stationPressure.CriticalFields);

        // N5: at the unit cap money buys no ship, so the platform interval no longer holds it back
        // (2026-11-26: an ally at 120/120 banked 67k → 256k in 530 s while placing three platforms).
        /// <summary>N5: at the unit cap, why money is not going into platforms; one row per change.</summary>
        internal void RecordCapSpend(bool hasDefenseSelection, bool canBuildDefense)
        {
            string key = FormattableString.Invariant(
                $"platformSelected={hasDefenseSelection};canBuild={canBuildDefense};inProgress={_purchaseProcessor.HasPlatformInProgress}");
            if (key == _lastCapSpend)
            {
                return;
            }

            _lastCapSpend = key;
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "capSpend",
                FormattableString.Invariant($"{key};money={_economyModel.Money:F0}"));
        }

        /// <summary>The purchase row of the main choice; <paramref name="planOff"/> says why the fleet plan was not used.</summary>
        internal void RecordPurchase(EnemyProductionCategory category, bool counter, UnitRequest request, float etaSeconds,
            string path, string planOff) =>
            EnemyAiTelemetry.RecordPurchase(_owner.Id, _owner.Faction, _stateProvider.CurrentState, category,
                counter, request.Id, request.FactionData.Price, _economyModel.Money,
                _stationPressure.IsStationCritical,
                etaSeconds,
                _stationPressure.EstimatedTimeToLossSeconds,
                _savingUnit, GetSavingForSeconds(), path, planOff, _stationPressure.CriticalFields);

        /// <summary>A cheaper ship that fits the free capacity is bought instead of the saved-for choice.</summary>
        internal void RecordFittingShip(ShipType unit, int cost, UnitTypeId savedFor, int savingCost) =>
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "fittingShip",
                FormattableString.Invariant(
                    $"unit={UnitKeys.Get(unit)};cost={cost};savingFor={savedFor};savingCost={savingCost};money={_economyModel.Money:F1}"));

        /// <summary>
        /// D4: one <c>shipBuyHeld</c> row when the fallback pick starts holding the money because every ship job is at
        /// its limit; the next row comes only after a tick that was not held.
        /// </summary>
        internal void RecordShipBuyHeld(bool held)
        {
            if (held && !_shipBuyHeld)
            {
                EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "shipBuyHeld",
                    FormattableString.Invariant($"reason=allJobsFull;money={_economyModel.Money:F0}"));
            }

            _shipBuyHeld = held;
        }

        /// <summary>
        /// Plan Step 3: a Cheap ship of <paramref name="job"/> is skipped because <paramref name="better"/> (Quality or
        /// Standard) is within the grade reach. One <c>cheapGradeSkipped</c> row per change of the skipped and the
        /// waited-for unit, not one per tick; <paramref name="path"/> names the choice (plan, fallback).
        /// </summary>
        internal void RecordCheapGradeSkipped(string path, FleetJob job, UnitTypeId cheap, UnitTypeId better, float price,
            float incomePerSecond)
        {
            if (_hasCheapSkipRow && _lastCheapSkipped.Equals(cheap) && _lastCheapBetter.Equals(better))
            {
                return;
            }

            _hasCheapSkipRow = true;
            _lastCheapSkipped = cheap;
            _lastCheapBetter = better;
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "cheapGradeSkipped",
                FormattableString.Invariant(
                    $"job={job};cheap={cheap};better={better};price={price:F0};money={_economyModel.Money:F0};income={incomePerSecond:F1};path={path}"));
        }

        /// <summary>
        /// Run H: <paramref name="job"/> was passed over (its Cheap or last-resort <paramref name="cheap"/> not bought)
        /// because <paramref name="better"/> (Quality or Standard, in reach) is busy right now: <paramref name="cause"/>
        /// from <see cref="EnemyPurchaseRules.GetShipBuyBlock"/>. One <c>busyBetterSkipped</c> row per change of the
        /// skipped and the busy unit, not one per tick; <paramref name="path"/> names the choice (plan, fallback).
        /// </summary>
        internal void RecordBusyBetterSkipped(string path, FleetJob job, UnitTypeId cheap, UnitTypeId better,
            string cause)
        {
            if (_hasBusySkipRow && _lastBusySkipped.Equals(cheap) && _lastBusyBetter.Equals(better))
            {
                return;
            }

            _hasBusySkipRow = true;
            _lastBusySkipped = cheap;
            _lastBusyBetter = better;
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "busyBetterSkipped",
                FormattableString.Invariant(
                    $"job={job};cheap={cheap};better={better};cause={cause};money={_economyModel.Money:F0};path={path}"));
        }

        /// <summary>
        /// Hero first (user 2026-12-09): the missing hero <paramref name="unit"/> of <paramref name="job"/> is wanted but
        /// not picked: <paramref name="reason"/> is <see cref="EnemyFleetPlanModel.HERO_WAITING_PRICE"/> (beyond the spend
        /// limit and the grade reach) or <see cref="EnemyFleetPlanModel.HERO_WAITING_ORDER"/> (cannot be queued now). One
        /// <c>heroWaiting</c> row per change of unit or reason, not one per tick.
        /// </summary>
        internal void RecordHeroWaiting(FleetJob job, UnitTypeId unit, string reason, float price)
        {
            if (_hasHeroWaitingRow && _lastHeroWaiting.Equals(unit) && _lastHeroWaitingReason == reason)
            {
                return;
            }

            _hasHeroWaitingRow = true;
            _lastHeroWaiting = unit;
            _lastHeroWaitingReason = reason;
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "heroWaiting",
                FormattableString.Invariant(
                    $"unit={unit};job={job};reason={reason};price={price:F0};money={_economyModel.Money:F0}"));
        }

        /// <summary>
        /// A ship job has no unlocked regular ship (level, or a dock ship without the dock): last resort is open, and with
        /// <c>standIn=False</c> the job leaves the wave. One <c>jobWithoutRegularShip</c> row per job when that starts or its
        /// stand-in or <c>dockSells</c> (only the dock sells a regular one) changes, and one with <c>regular=True</c> when
        /// it ends.
        /// </summary>
        internal void RecordRegularShips(EnemyFleetPlanModel plan, int level)
        {
            for (int i = 0; i < EnemyFleetPlanModel.JobCount; i++)
            {
                FleetJob job = (FleetJob)i;
                if (job.IsWing())
                {
                    continue;
                }

                bool regular = plan.HasUnlockedUnit(job, false);
                bool standIn = !regular && plan.HasUnlockedUnit(job, true);
                bool dockSells = plan.IsFilledOnlyByDock(job);
                (bool Missing, bool StandIn, bool DockSells) state = (!regular, standIn, dockSells);
                if (_regularShipRows[i] == state)
                {
                    continue;
                }

                _regularShipRows[i] = state;
                EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "jobWithoutRegularShip",
                    FormattableString.Invariant(
                        $"job={job};regular={regular};standIn={standIn};level={level};dockSells={dockSells}"));
            }
        }

        /// <summary>
        /// Run H: a queued Cheap or last-resort ship order was cancelled and <paramref name="better"/> of its job bought
        /// in its place. One <c>orderCancelled</c> row per cancel; <paramref name="betterQueued"/> false when the purchase
        /// was refused after the cancel.
        /// </summary>
        internal void RecordOrderCancelled(UnitTypeId unit, FleetJob job, FleetJobGrade grade, float progress,
            float refund, UnitTypeId better, bool betterQueued, float moneyBefore) =>
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "orderCancelled",
                FormattableString.Invariant(
                    $"unit={unit};job={job};grade={grade};progress={progress:F2};refund={refund:F0};better={better};betterQueued={betterQueued};moneyBefore={moneyBefore:F0};moneyAfter={_economyModel.Money:F0}"));

        /// <summary>
        /// Run H: a cancel was wanted (an outdated order with a better ship of its job ready to queue) but a guard held
        /// it: <paramref name="reason"/> is progress, hold, rebuy, critical or minFleet. One <c>cancelHeld</c> row per
        /// change of reason or unit, not one per tick.
        /// </summary>
        internal void RecordCancelHeld(string reason, UnitTypeId unit, UnitTypeId better)
        {
            if (_hasCancelHeldRow && _lastCancelHeldReason == reason && _lastCancelHeldUnit.Equals(unit))
            {
                return;
            }

            _hasCancelHeldRow = true;
            _lastCancelHeldReason = reason;
            _lastCancelHeldUnit = unit;
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "cancelHeld",
                FormattableString.Invariant(
                    $"reason={reason};unit={unit};better={better};money={_economyModel.Money:F0}"));
        }

        /// <summary>
        /// Plan Step 4: a purchase on <paramref name="path"/> is held because the money left would not pay the kept fleet
        /// plan pick (<see cref="EnemyFleetPlanPicker.LeavesSavedMoney"/>). One <c>savedMoneyHeld</c> row per change of
        /// the path's item or kept pick, not one per tick.
        /// </summary>
        internal void RecordSavedMoneyHeld(string path, string item, float price, float savedPrice, UnitTypeId kept)
        {
            if (_savedMoneyHeldRows.TryGetValue(path, out (string Item, UnitTypeId Kept) last) && last.Item == item &&
                last.Kept.Equals(kept))
            {
                return;
            }

            _savedMoneyHeldRows[path] = (item, kept);
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "savedMoneyHeld",
                FormattableString.Invariant(
                    $"path={path};unit={item};price={price:F0};money={_economyModel.Money:F0};saved={savedPrice:F0};kept={kept}"));
        }

        /// <summary>The station is about to fall and no combat unit can be bought.</summary>
        internal void RecordCriticalWait() =>
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "production-wait",
                FormattableString.Invariant($"critical=True;etaSeconds=Infinity;timeToLoss={_stationPressure.EstimatedTimeToLossSeconds:F1};") +
                "reason=no affordable combat unit can arrive before station loss;" + _stationPressure.CriticalFields);

        /// <summary>The chosen ship cannot be built yet: money (saving) or capacity.</summary>
        internal void RecordShipWait(UnitTypeId combatChoice, int capacity, int capacityLimit, int live, int maxLive,
            FactionData shipChoice, float etaSeconds, float savingForSeconds, bool choiceFits, string bestFit,
            string waitReason) =>
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "production-wait",
                FormattableString.Invariant($"unit={combatChoice};capacity={capacity}/{capacityLimit};live={live}/{maxLive};required={shipChoice.UnitCapacity};cost={shipChoice.Price};money={_economyModel.Money:F1};critical={_stationPressure.IsStationCritical};criticalCause={_stationPressure.CriticalCause};etaSeconds={etaSeconds:F1};timeToLoss={_stationPressure.EstimatedTimeToLossSeconds:F1};saving={_savingUnit};savingFor={savingForSeconds:F1};fits={choiceFits};bestFit={bestFit};reason={waitReason};{_stationPressure.CriticalFields}"));
    }
}
