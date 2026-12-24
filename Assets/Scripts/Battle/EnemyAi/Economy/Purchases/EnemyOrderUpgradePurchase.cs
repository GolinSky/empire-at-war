using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Flow;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Run H (user 2026-12-09: "let enemy ai cancel cheap or already deprecated order - but handle it right"): a queued
    /// ship order whose grade in its job is Cheap or last resort (<see cref="EnemyFleetPlanModel.IsOutdatedOrder"/>) is
    /// cancelled and a Quality or Standard ship of that job bought in its place on the same tick, when that ship can be
    /// queued once the order is gone and the money plus the refund pays it. Guards against a cancel loop: build progress
    /// below <see cref="CANCEL_MAX_PROGRESS"/>, one cancel per <see cref="CANCEL_HOLD_SECONDS"/>, the cancelled type not
    /// bought again by any path for <see cref="EnemyPurchaseRules.CANCELLED_UNIT_REBUY_SECONDS"/>, never while the station
    /// is critical or the fleet is below its minimum. Cancels through the same queue cancel as the refund for a saved
    /// fleet plan ship (<see cref="IEnemyPurchaseProcessor.CancelQueuedShip"/>).
    /// </summary>
    internal sealed class EnemyOrderUpgradePurchase : IEnemyPurchaseStep
    {
        /// <summary>An order at or past this share of its build time is finished, never cancelled.</summary>
        internal const float CANCEL_MAX_PROGRESS = 0.5f;
        /// <summary>Battle seconds between two cancels of this AI.</summary>
        internal const float CANCEL_HOLD_SECONDS = 30f;

        private const string HELD_PROGRESS = "progress";
        private const string HELD_HOLD = "hold";
        private const string HELD_REBUY = "rebuy";
        private const string HELD_CRITICAL = "critical";
        private const string HELD_MIN_FLEET = "minFleet";
        private const string PATH = "orderUpgrade";

        private readonly EnemyPurchaseRules _rules;
        private readonly EnemyFleetPlanPicker _plan;
        private readonly EnemyFleetPlanModel _fleetPlan;
        private readonly EnemyProductionDecisionModel _decisionModel;
        private readonly EnemyStationPressureTracker _stationPressure;
        private readonly EnemyUnitLimitModel _unitLimitModel;
        private readonly IEconomyModelObserver _economyModel;
        private readonly IUnitRequestFactory _requestFactory;
        private readonly IEnemyPurchaseProcessor _purchaseProcessor;
        private readonly EnemyPurchaseRecorder _recorder;
        // Cached: the better-entry search runs per queued order each production tick.
        private readonly Predicate<UnitTypeId> _canQueueInPlace;

        private float _lastCancelAt = float.NegativeInfinity;
        // The order the better-entry search replaces, and whether a rebuy-held better ship counts.
        private ShipUnitRequest _order;
        private bool _respectRebuy;

        internal EnemyOrderUpgradePurchase(
            EnemyPurchaseRules rules,
            EnemyFleetPlanPicker plan,
            EnemyFleetPlanModel fleetPlan,
            EnemyProductionDecisionModel decisionModel,
            EnemyStationPressureTracker stationPressure,
            EnemyUnitLimitModel unitLimitModel,
            IEconomyModelObserver economyModel,
            IUnitRequestFactory requestFactory,
            IEnemyPurchaseProcessor purchaseProcessor,
            EnemyPurchaseRecorder recorder)
        {
            _rules = rules;
            _plan = plan;
            _fleetPlan = fleetPlan;
            _decisionModel = decisionModel;
            _stationPressure = stationPressure;
            _unitLimitModel = unitLimitModel;
            _economyModel = economyModel;
            _requestFactory = requestFactory;
            _purchaseProcessor = purchaseProcessor;
            _recorder = recorder;
            _canQueueInPlace = CanQueueInPlace;
        }

        public bool TryBuy(int shipCount, bool capacityBlocked)
        {
            if (!TryFindCancel(out ShipUnitRequest order, out FleetJob job, out FleetJobGrade grade,
                    out float progress, out UnitTypeId better, out string held, out UnitTypeId wanted,
                    out UnitTypeId wantedBetter))
            {
                return false;
            }

            float now = BattleClock.CurrentElapsed;
            held = _stationPressure.IsStationCritical ? HELD_CRITICAL
                : _decisionModel.NeedsMinimumFleet(shipCount) ? HELD_MIN_FLEET
                : now - _lastCancelAt < CANCEL_HOLD_SECONDS ? HELD_HOLD
                : held;
            if (held != null)
            {
                _recorder.RecordCancelHeld(held, wanted, wantedBetter);
                return false;
            }

            FactionData betterData = _rules.GetData(better);
            float refund = order.FactionData.Price;
            // The saved-money floor: the cancel and the buy together leave the kept plan pick's money, unless the
            // better ship is the kept pick itself (then its purchase ends the saving).
            if (!_plan.LeavesSavedMoney(PATH, better.ToString(), betterData.Price - refund))
            {
                return false;
            }

            float moneyBefore = _economyModel.Money;
            _purchaseProcessor.CancelQueuedShip(order);
            _rules.NoteCancelled(UnitKeys.Get(order.Key));
            _lastCancelAt = now;
            UnitRequest request = _requestFactory.ConstructUnitRequest(betterData, better.ShipType);
            _recorder.RecordExtraPurchase(request, PATH);
            _purchaseProcessor.Purchase(request);
            _plan.NoteBought(better);
            _recorder.RecordOrderCancelled(UnitTypeId.Ship(order.Key), job, grade, progress, refund, better,
                IsQueued(request), moneyBefore);
            return true;
        }

        /// <summary>
        /// The order to cancel: among queued (unfinished) ship orders that are outdated and have a better ship of their
        /// job that can take their place and is paid with the refund, the lowest build progress, then the cheapest, below
        /// <see cref="CANCEL_MAX_PROGRESS"/> and with a better ship not held from rebuying. False when no order is
        /// wanted at all; with a wanted order that a progress or rebuy guard holds, true with <paramref name="held"/> set.
        /// </summary>
        private bool TryFindCancel(out ShipUnitRequest order, out FleetJob job, out FleetJobGrade grade,
            out float progress, out UnitTypeId better, out string held, out UnitTypeId wanted,
            out UnitTypeId wantedBetter)
        {
            order = null;
            job = default;
            grade = default;
            progress = 0f;
            better = default;
            held = null;
            wanted = default;
            wantedBetter = default;
            bool anyWanted = false;
            bool belowProgress = false;
            float money = _economyModel.Money;
            IReadOnlyList<EnemyPendingBuild> builds = _purchaseProcessor.PendingBuilds;
            for (int i = 0; i < builds.Count; i++)
            {
                EnemyPendingBuild build = builds[i];
                if (build.TimeLeft <= 0f || build.Request is not ShipUnitRequest ship ||
                    !_fleetPlan.IsOutdatedOrder(UnitTypeId.Ship(ship.Key), out FleetJob orderJob,
                        out FleetJobGrade orderGrade))
                {
                    continue;
                }

                _order = ship;
                _respectRebuy = false;
                float priceLimit = money + ship.FactionData.Price;
                if (!_fleetPlan.TryGetUpgradeEntry(orderJob, _plan.UnitStatus, _canQueueInPlace, priceLimit,
                        out UnitTypeId anyBetter))
                {
                    continue;
                }

                float orderProgress = GetProgress(build);
                if (!anyWanted || orderProgress < CANCEL_MAX_PROGRESS && !belowProgress)
                {
                    wanted = UnitTypeId.Ship(ship.Key);
                    wantedBetter = anyBetter;
                }

                anyWanted = true;
                if (orderProgress >= CANCEL_MAX_PROGRESS)
                {
                    continue;
                }

                belowProgress = true;
                _respectRebuy = true;
                if (!_fleetPlan.TryGetUpgradeEntry(orderJob, _plan.UnitStatus, _canQueueInPlace, priceLimit,
                        out UnitTypeId allowedBetter) ||
                    order != null && (orderProgress > progress ||
                                      orderProgress == progress && ship.FactionData.Price >= order.FactionData.Price))
                {
                    continue;
                }

                order = ship;
                job = orderJob;
                grade = orderGrade;
                progress = orderProgress;
                better = allowedBetter;
            }

            _order = null;
            if (!anyWanted)
            {
                return false;
            }

            if (order != null)
            {
                wanted = UnitTypeId.Ship(order.Key);
                wantedBetter = better;
            }

            held = !belowProgress ? HELD_PROGRESS : order == null ? HELD_REBUY : null;
            return true;
        }

        /// <summary>
        /// The better ship can be queued once <see cref="_order"/> is gone: its build line is free (no waiting build), a
        /// pipeline and its queue limit allow it without the order, and it fits the purchase capacity the order frees.
        /// </summary>
        private bool CanQueueInPlace(UnitTypeId unit)
        {
            if (!unit.IsShip)
            {
                return false;
            }

            FactionData data = _rules.GetData(unit);
            string requestId = UnitKeys.Get(unit.ShipType);
            return !_purchaseProcessor.HasWaitingBuild(requestId) &&
                   (!_respectRebuy || !_rules.IsRebuyHeld(requestId)) &&
                   _purchaseProcessor.CanQueueInPlaceOf(_order, requestId, PurchaseLimits.GetQueueLimit(data, true)) &&
                   _unitLimitModel.CurrentUnitCapacity - _order.FactionData.UnitCapacity + data.UnitCapacity <=
                   _rules.PurchaseCapacityLimit;
        }

        private static float GetProgress(EnemyPendingBuild build)
        {
            float buildTime = build.Request.FactionData.BuildTime;
            return buildTime <= 0f ? 1f : Math.Clamp(1f - build.TimeLeft / buildTime, 0f, 1f);
        }

        private bool IsQueued(UnitRequest request)
        {
            IReadOnlyList<EnemyPendingBuild> builds = _purchaseProcessor.PendingBuilds;
            for (int i = 0; i < builds.Count; i++)
            {
                if (ReferenceEquals(builds[i].Request, request))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
