using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Orders;
using UnityEngine;
using GameEntity = EmpireAtWar.Battle.Entities.IEntity;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// <see cref="EnemyTaskForceExecutor"/>'s station defense: the ships nearest the station intercept the visible
    /// attacker up to the focus fire limit and the rest hold a threat-facing line; uncommitted defenders are released.
    /// </summary>
    internal sealed class EnemyDefenseOrders
    {
        private const float INTERCEPT_DISTANCE = 1500f;
        /// <summary>
        /// Local advantage from which defenders leave their points and attack the station's attackers wherever they
        /// stand (online battle 20261206_205101: defenders at 4–9× held while ranged ships took the station from 544k
        /// to 165k hull). Also the ratio an allied last-resort answer needs to flank instead of holding.
        /// </summary>
        public const float PRESS_ADVANTAGE = 1.5f;
        /// <summary>Station damage this recent counts as the station losing durability.</summary>
        private const float RECENT_DAMAGE_SECONDS = 5f;
        private const float NO_FIRING_SECONDS = 8f;
        private const float DEFENSE_POINT_CHANGE_SQUARED = 200f * 200f;

        private static readonly IComparer<IShipEntity> BY_ENTITY_ID =
            Comparer<IShipEntity>.Create((first, second) => first.EntityId.CompareTo(second.EntityId));

        private readonly EnemyTaskForceMemory _memory;
        private readonly EnemyBodyCohesion _cohesion;
        private readonly EnemyStrikeOrders _strike;
        private readonly IUnitOrderService _unitOrderService;
        private readonly HashSet<IShipEntity> _interceptors = new HashSet<IShipEntity>();
        private readonly List<IShipEntity> _interceptOrder = new List<IShipEntity>();
        private readonly List<IShipEntity> _defenseShips = new List<IShipEntity>();
        private readonly List<IShipEntity> _escorts = new List<IShipEntity>();
        private float _defenseThreatRange;
        private Comparison<IShipEntity> _byDefenseDistance;
        private Vector3 _defenseCenter;

        internal EnemyDefenseOrders(EnemyTaskForceMemory memory, EnemyBodyCohesion cohesion, EnemyStrikeOrders strike,
            IUnitOrderService unitOrderService)
        {
            _memory = memory;
            _cohesion = cohesion;
            _strike = strike;
            _unitOrderService = unitOrderService;
        }

        internal void ExecuteDefense(EnemyStrategicDecision decision, EnemyStrategicContext context)
        {
            _memory.ActionReason = context.StationPressureReason;
            if (context.OwnBase == null)
            {
                _strike.IssueAttackOrHunt(context, decision.CommittedShipCount, context.DefenseTarget, allowHunt: false,
                    assemble: false);
                return;
            }
            // Only an allied station or platform under threat: the defense forms around it, facing its attacker.
            GameEntity station = context.DefendedAsset ?? context.OwnBase;
            if (_memory.DefenseStation != station)
            {
                _memory.DefenseStation = station;
                _defenseThreatRange = 0f;
                _memory.DefensePoints.Clear();
                _memory.DefenseTargets.Clear();
                _memory.DefenseAdvance = 0f;
                _memory.NoFiringSince = -1f;
            }
            Vector3 center = station.GetFacade<IEntityTransformFacade>().Transform.position;
            float stationRadius = station.TryGetFacade(out INavigationFootprintFacade stationBody)
                ? stationBody.NavigationRadius : 0f;
            GameEntity target = context.DefenseTarget;
            if (target != null && target.TryGetFacade(out IUnitCombatObserverFacade threatCombat))
            {
                _defenseThreatRange = threatCombat.WeaponRange;
            }

            float leash = stationRadius + Mathf.Max(INTERCEPT_DISTANCE, _defenseThreatRange + 300f);
            EnemyStationPressureTracker pressure = context.StationPressure;
            bool alliedAsset = context.DefendedAsset != null;
            Vector3 known = alliedAsset && target != null
                ? target.GetFacade<IEntityTransformFacade>().Transform.position
                : new Vector3(pressure.ThreatX, pressure.ThreatY, pressure.ThreatZ);
            Vector3 bearing = known - center;
            bearing.y = 0f;
            float gap = bearing.magnitude;
            bool hasBearing = (alliedAsset ? target != null : pressure.HasThreatPosition) && gap > 0f;
            if (hasBearing)
            {
                bearing /= gap;
            }
            // The ships nearest the station answer first; the rest keep their current fight.
            List<IShipEntity> ships = _defenseShips;
            ships.Clear();
            ships.AddRange(context.Ships);
            _defenseCenter = center;
            _byDefenseDistance ??= CompareDefenseDistance;
            ships.Sort(_byDefenseDistance);
            int count = Math.Min(decision.CommittedShipCount, ships.Count);
            bool firing = false;
            for (int i = 0; i < count; i++)
            {
                GameEntity entity = context.Receivers[ships[i]];
                if (!entity.TryGetFacade(out IUnitCombatObserverFacade combat) || combat.Target == null)
                {
                    continue;
                }

                Vector3 targetPosition = combat.Target.GetFacade<IEntityTransformFacade>().Transform.position;
                firing |= EnemyZoneGeometry.PlanarDistance(ships[i].WorldPosition, targetPosition) <= combat.WeaponRange;
            }
            if (firing || BattleClock.CurrentElapsed - pressure.LastDamageTime > 5f || !hasBearing)
            {
                _memory.NoFiringSince = -1f;
            }
            else if (_memory.NoFiringSince < 0f)
            {
                _memory.NoFiringSince = BattleClock.CurrentElapsed;
            }
            else if (BattleClock.CurrentElapsed - _memory.NoFiringSince >= NO_FIRING_SECONDS)
            {
                _memory.DefenseAdvance = leash;
                _memory.NoFiringSince = BattleClock.CurrentElapsed;
            }
            // The station loses durability (an allied asset counts as threatened) and the defenders clearly win
            // locally: they go after the attacker, however far it stands.
            bool losingDurability = alliedAsset ||
                BattleClock.CurrentElapsed - pressure.LastDamageTime <= RECENT_DAMAGE_SECONDS;
            bool press = target != null && losingDurability && context.Snapshot.LocalAdvantage >= PRESS_ADVANTAGE;
            bool intercept = target != null && (press || EnemyZoneGeometry.PlanarDistance(center,
                target.GetFacade<IEntityTransformFacade>().Transform.position) <= leash);
            // Against a squadron only escorts intercept, as in the strike (battle 2026-12-05: a Captor carrier cruiser
            // chased Mace Windu's Eta-2 for 52 s, retrying its approach 22 times); the rest hold defense points.
            if (intercept)
            {
                _memory.AttackForce.Assemble(context, target, count, Interceptable(context, target));
            }
            else
            {
                _memory.AttackForce.Clear();
            }
            // Interceptors past the focus fire limit take a defense point instead.
            if (intercept)
            {
                SelectInterceptors(context, target, ships, count);
            }
            else
            {
                _interceptors.Clear();
            }
            // Defense slots follow entity id, not station distance: the distance order changes as ships move, and each
            // change swapped ships between the four points (battle 2026-12-01 19:07: 1,068 re-orders under 1 s apart
            // flipped destinations by > 200; Dispatchers circled the station turning back and forth).
            ships.Sort(0, count, BY_ENTITY_ID);
            List<Vector3> interceptOffsets = intercept
                ? _strike.BattleOffsets(_memory.StateSlots, ships, count, target) : null;
            context.DefensePointReason = hasBearing
                ? _memory.DefenseAdvance > 0f ? "Advance toward known threat: station damaged without defenders in range." :
                    "Threat-facing defense line from visible or last known intel."
                : "No known threat bearing; defend four points around the station.";
            var defenseReceivers = new List<GameEntity>();
            var defensePoints = new List<Vector3>();
            List<IShipEntity> unplaced = null;
            bool changedDefense = false;
            for (int i = 0; i < count; i++)
            {
                IShipEntity ship = ships[i];
                if (intercept && _interceptors.Contains(ship))
                {
                    // X6: an interceptor whose attack ended on the same target is sent again.
                    if (!_memory.DefenseTargets.TryGetValue(ship, out GameEntity previous) || previous != target ||
                        ship.CurrentOrder != UnitOrderType.Attack)
                    {
                        _unitOrderService.IssueAttack(new[] { context.Receivers[ship] }, target,
                            new[] { interceptOffsets[i] });
                    }

                    _memory.DefenseTargets[ship] = target;
                    _memory.DefensePoints.Remove(ship);
                    context.OrderDestination = target.GetFacade<IEntityTransformFacade>().Transform.position;
                    continue;
                }
                float range = context.Receivers[ship].GetFacade<IUnitCombatObserverFacade>().WeaponRange;
                float distance = Mathf.Min(leash, stationRadius + ship.NavigationRadius +
                    (hasBearing ? Mathf.Min(range, 0.6f * gap) : 200f));
                if (hasBearing && _memory.DefenseAdvance > 0f)
                {
                    distance = Mathf.Min(leash, Mathf.Max(distance, gap - range + ship.NavigationRadius));
                }

                float slotAngle = count <= 5 ? (i - (count - 1) * 0.5f) * 15f :
                    Mathf.Lerp(-30f, 30f, i / (float)(count - 1));
                Vector3 direction = hasBearing ? Quaternion.Euler(0f, slotAngle, 0f) * bearing :
                    new Vector3(Mathf.Cos(i % 4 * Mathf.PI * 0.5f), 0f, Mathf.Sin(i % 4 * Mathf.PI * 0.5f));
                Vector3 point = center + direction * distance;
                bool clear = false;
                for (int attempt = 0; attempt < 8; attempt++)
                {
                    float angle = (attempt % 2 == 0 ? 1f : -1f) * ((attempt + 1) / 2) * 15f;
                    point = center + Quaternion.Euler(0f, angle, 0f) * direction * distance;
                    if (!context.IsDefensePointClear(point, ship.NavigationRadius))
                    {
                        continue;
                    }

                    clear = true;
                    break;
                }
                if (!clear)
                {
                    // X2: no clear point on the arc: hold at the gather point instead of stopping where it is.
                    if (_memory.DefenseTargets.Remove(ship) | _memory.DefensePoints.Remove(ship) ||
                        ship.CurrentOrder == UnitOrderType.None)
                    {
                        (unplaced ??= new List<IShipEntity>()).Add(ship);
                    }

                    context.DefensePointReason = "No clear defense point on the threat-facing arc; hold at the gather point.";
                    continue;
                }
                if (!_memory.DefensePoints.TryGetValue(ship, out Vector3 previousPoint) ||
                    (previousPoint - point).sqrMagnitude > DEFENSE_POINT_CHANGE_SQUARED)
                {
                    changedDefense = true;
                    _memory.DefensePoints[ship] = point;
                }
                _memory.DefenseTargets.Remove(ship);
                defenseReceivers.Add(context.Receivers[ship]);
                defensePoints.Add(_memory.DefensePoints[ship]);
                context.OrderDestination = _memory.DefensePoints[ship];
            }
            if (changedDefense)
            {
                using (ShipOrderTelemetry.Detail("path=defensePoint"))
                {
                    _unitOrderService.IssueAttackMove(defenseReceivers, defensePoints);
                }
            }

            if (unplaced != null)
            {
                _cohesion.StopRemaining(context, unplaced, 0);
            }

            ReleaseUncommittedDefenders(context, ships, count);
            _memory.ActionReason += "; " + context.DefensePointReason;
        }

        /// <summary>
        /// The defenders that attack <paramref name="target"/>: armed members of the intercept force, up to
        /// <see cref="EnemyStrikeOrders.StrikeLimit"/>. Carriers and slot holders first, then last cycle's interceptors
        /// of this target, then the nearest to the station. Picking nearest-first let a non-holder take the attack while
        /// the holder still held the slot: the order service sent the newcomer onto an overflow attack-move, the holder
        /// fell back to a defense point, and the two swapped every decision (0.5–3 s in the 19:24 log).
        /// </summary>
        private void SelectInterceptors(EnemyStrategicContext context, GameEntity target, IReadOnlyList<IShipEntity> ships,
            int count)
        {
            _interceptors.Clear();
            _interceptOrder.Clear();
            for (int i = 0; i < count; i++)
            {
                if (_memory.AttackForce.Ships.Contains(ships[i]) && _memory.AttackForce.TargetDps(context, ships[i]) > 0f)
                {
                    _interceptOrder.Add(ships[i]);
                }
            }

            int limit = Math.Min(_interceptOrder.Count, _strike.StrikeLimit(context, target, ships, count));
            // Passes keep the station-distance order inside each rank.
            for (int pass = 0; pass < 4 && _interceptors.Count < limit; pass++)
            {
                foreach (IShipEntity ship in _interceptOrder)
                {
                    if (_interceptors.Count >= limit)
                    {
                        break;
                    }

                    if (_interceptors.Contains(ship) || InterceptPass(context, target, ship) != pass)
                    {
                        continue;
                    }

                    _interceptors.Add(ship);
                }
            }
        }

        // The ships that may intercept the target: all of them, or only the escorts against a squadron.
        private IReadOnlyList<IShipEntity> Interceptable(EnemyStrategicContext context, GameEntity target)
        {
            if (!target.Status.ShipClass.IsStrikecraft())
            {
                return context.Ships;
            }

            _escorts.Clear();
            foreach (IShipEntity ship in context.Ships)
            {
                if (context.Receivers[ship].GetFacade<IAbilityCasterFacade>().PicksStrikecraft)
                {
                    _escorts.Add(ship);
                }
            }

            return _escorts;
        }

        // 0 carrier, 1 slot holder, 2 last cycle's interceptor of this target, 3 any other.
        private int InterceptPass(EnemyStrategicContext context, GameEntity target, IShipEntity ship)
        {
            int rank = _strike.StrikeRank(context, target, ship);
            if (rank < 2)
            {
                return rank;
            }

            return _memory.DefenseTargets.TryGetValue(ship, out GameEntity previous) && previous == target ? 2 : 3;
        }

        // Ships outside the defense detachment keep a fight they are in (attack, attack-move, hunt). Former defenders,
        // idle ships and ships on stale non-combat orders hold at the gather point (X2), so nothing walks off on an
        // order no state manages any more and nothing stands idle; without a gather point they stop.
        private void ReleaseUncommittedDefenders(EnemyStrategicContext context, IReadOnlyList<IShipEntity> ships,
            int count)
        {
            List<IShipEntity> released = null;
            for (int i = count; i < ships.Count; i++)
            {
                IShipEntity ship = ships[i];
                bool wasDefender = _memory.DefensePoints.Remove(ship) | _memory.DefenseTargets.Remove(ship);
                UnitOrderType order = ship.CurrentOrder;
                bool inFight = order == UnitOrderType.Attack || order == UnitOrderType.AttackMove ||
                               order == UnitOrderType.Hunt;
                if (wasDefender || !inFight)
                {
                    (released ??= new List<IShipEntity>()).Add(ship);
                }
            }
            if (released != null)
            {
                _cohesion.StopRemaining(context, released, 0);
            }
        }

        // Ships already defending answer first, then the nearest: by distance alone, ships passing each other at the
        // edge of the committed count swapped between a defense point and the gather point (battle 2026-12-01 20:00:
        // 240 swaps more than 500 apart within 5 s).
        private int CompareDefenseDistance(IShipEntity first, IShipEntity second)
        {
            int byDefending = IsDefending(second).CompareTo(IsDefending(first));
            return byDefending != 0 ? byDefending : EnemyZoneGeometry.PlanarDistance(first.WorldPosition, _defenseCenter)
                .CompareTo(EnemyZoneGeometry.PlanarDistance(second.WorldPosition, _defenseCenter));
        }

        private bool IsDefending(IShipEntity ship) =>
            _memory.DefensePoints.ContainsKey(ship) || _memory.DefenseTargets.ContainsKey(ship);

    }
}
