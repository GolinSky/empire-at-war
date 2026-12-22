using EmpireAtWar.Battle.Entities.SpaceStations;
using static EmpireAtWar.Battle.Navigation.FormationConversion;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Navigation;
using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using UnityEngine;

namespace EmpireAtWar.Battle.Orders
{
    public sealed class UnitOrderService : IUnitOrderService
    {
        private const float ATTACK_ARC_HALF_DEGREES = 60f;
        // Same share of the engagement range as ShipEngagement.STANDOFF_RANGE_FACTOR (where an attacking ship flies to).
        private const float ATTACK_STANDOFF_FACTOR = 0.65f;
        // World units: attack slots at hull contact lie exactly their radii apart, up to rounding.
        private const float SLOT_SPACING_TOLERANCE = 0.1f;

        private readonly IEntityLocator _entityLocator;
        private readonly IReinforcementZonesSystem _zones;
        private readonly UnitOrderSettings _settings;
        private readonly FocusFireSplit _focusFireSplit;
        private readonly OrderPaceClusters _paceClusters;
        private readonly UnitOrderGroups _orderGroups;
        private readonly AttackMoveLayout _attackMoveLayout = new AttackMoveLayout();
        private readonly List<FormationPoint> _compactSlots = new List<FormationPoint>();

        public event Action<UnitOrder> OrderIssued;
        /// <summary>Every attack order (players and AI) with its receivers; the online host relays the target.</summary>
        public event Action<IReadOnlyList<IEntity>, IEntity, int> AttackIssued;

        public UnitOrderService(IEntityLocator entityLocator,
            IReinforcementZonesSystem zones, UnitOrderSettings settings,
            IMapObstacleContactProvider obstacles, PaceClusterMergeService mergeService, IFocusFireSlots focusFire,
            UnitOrderGroups orderGroups)
        {
            _orderGroups = orderGroups;
            _entityLocator = entityLocator;
            _zones = zones;
            _settings = settings;
            _focusFireSplit = new FocusFireSplit(focusFire);
            _paceClusters = new OrderPaceClusters(settings, obstacles, mergeService);
        }

        // Accepted host orders update client presentation without invoking any unit commands.
        public void PublishReplicaFeedback(UnitOrder order) => OrderIssued?.Invoke(order);

        public void IssueMove(IReadOnlyList<IEntity> receivers, Vector3 point, MovePace pace = MovePace.Formation)
        {
            using UnitOrderGroups.Scope group = _orderGroups.Open();
            List<IEntity> entities = new List<IEntity>();
            List<IMoveFacade> commands = Collect<IMoveFacade>(ById(receivers), entities);
            List<Vector3> slots = Compact(commands, point,
                command => command.WorldPosition, command => command.NavigationRadius);
            PaceCluster[] clusters = pace == MovePace.Formation
                ? _paceClusters.ForMove(entities, commands)
                : null;
            NoteFormation(commands, command => command.WorldPosition, slots, point);
            for (int i = 0; i < commands.Count; i++) commands[i].MoveTo(slots[i], clusters?[i]);
            Publish(UnitOrderAction.Move, receivers, commands.Count, point, isLoose: pace == MovePace.Loose);
        }

        public void IssueMove(IReadOnlyList<IEntity> receivers,
            IReadOnlyList<Vector3> destinations)
        {
            if (receivers.Count != destinations.Count)
                throw new ArgumentException("One destination is required per receiver.");
            using UnitOrderGroups.Scope group = _orderGroups.Open();
            List<IEntity> entities = new List<IEntity>();
            List<IMoveFacade> commands = new List<IMoveFacade>();
            List<Vector3> targets = new List<Vector3>();
            for (int i = 0; i < receivers.Count; i++)
            {
                if (!OrderEntityStatus.IsAlive(receivers[i]) ||
                    !receivers[i].TryGetFacade(out IMoveFacade command)) continue;
                entities.Add(receivers[i]);
                commands.Add(command);
                targets.Add(destinations[i]);
            }
            PaceCluster[] clusters = _paceClusters.ForMove(entities, commands);
            for (int i = 0; i < commands.Count; i++) commands[i].MoveTo(targets[i], clusters?[i]);
            Publish(UnitOrderAction.Move, receivers, commands.Count,
                destinations.Count > 0 ? destinations[0] : default);
        }

        public void IssueAttack(IReadOnlyList<IEntity> receivers, IEntity target, MovePace pace = MovePace.Formation)
        {
            using UnitOrderGroups.Scope group = _orderGroups.Open();
            IssueCappedAttack(receivers, target, UnitOrderModel.NO_HARD_POINT, pace);
        }

        public void IssueAttack(IReadOnlyList<IEntity> receivers, IEntity target,
            IReadOnlyList<Vector3> offsets)
        {
            if (target == null || !OrderEntityStatus.IsAlive(target)) return;
            using UnitOrderGroups.Scope group = _orderGroups.Open();
            List<IEntity> overflow = new List<IEntity>();
            List<IEntity> attackers = _focusFireSplit.Split(receivers, target, overflow);
            IssueAttack(attackers, target, _focusFireSplit.AttackerOffsets(receivers, attackers, offsets),
                UnitOrderModel.NO_HARD_POINT, MovePace.Formation);
            IssueOverflow(overflow, target);
        }

        public void IssueHardPointAttack(IReadOnlyList<IEntity> receivers, IEntity target, int hardPointId,
            MovePace pace = MovePace.Formation)
        {
            using UnitOrderGroups.Scope group = _orderGroups.Open();
            IssueCappedAttack(receivers, target, hardPointId, pace);
        }

        private void IssueCappedAttack(IReadOnlyList<IEntity> receivers, IEntity target, int hardPointId,
            MovePace pace)
        {
            if (target == null || !OrderEntityStatus.IsAlive(target)) return;
            receivers = ById(receivers);
            List<IEntity> overflow = new List<IEntity>();
            List<IEntity> attackers = _focusFireSplit.Split(receivers, target, overflow);
            IssueAttack(attackers, target, AttackOffsets(attackers, target), hardPointId, pace);
            IssueOverflow(overflow, target);
        }

        // Overflow fights on around the target and claims no slot: each unit attack-moves to engagement range of it on
        // its own bearing (attack-move holds its point and never closes in), or stays where it already is that close.
        private void IssueOverflow(IReadOnlyList<IEntity> overflow, IEntity target)
        {
            if (overflow.Count == 0) return;
            // The attackers' formation is not theirs: their points are not laid out clear of the attackers' lanes.
            _orderGroups.SetFormation(default);
            Vector3 point = target.GetFacade<IEntityTransformFacade>().Transform.position;
            List<Vector3> destinations = new List<Vector3>(overflow.Count);
            foreach (IEntity unit in overflow)
                destinations.Add(OverflowPoint(unit.GetFacade<IAttackMoveFacade>(), point, target.Status.ShipClass));
            IssueAttackMove(overflow, destinations);
        }

        private static Vector3 OverflowPoint(IAttackMoveFacade unit, Vector3 point, ShipClass targetClass)
        {
            Vector3 offset = unit.WorldPosition - point;
            offset.y = 0f;
            float range = unit.GetEngagementRange(targetClass);
            float distance = offset.magnitude;
            if (distance <= range) return unit.WorldPosition;
            Vector3 approach = point + offset * (range / distance);
            approach.y = unit.WorldPosition.y;
            return approach;
        }

        // Only ships get a slot, and a slot only picks the side: the attack state approaches along its direction
        // to firing range. Neighbouring slots are spaced so the hulls clear each other even at hull contact with the
        // target, and the whole arc stays within ATTACK_ARC_HALF_DEGREES of the group's own side.
        private List<Vector3> AttackOffsets(IReadOnlyList<IEntity> receivers, IEntity target)
        {
            List<Vector3> offsets = new List<Vector3>();
            List<int> shipIndices = new List<int>();
            List<Vector3> shipPositions = new List<Vector3>();
            List<float> shipRadii = new List<float>();
            Vector3 center = Vector3.zero;
            float maximumRadius = 0f;
            foreach (IEntity receiver in receivers)
            {
                if (!OrderEntityStatus.IsAlive(receiver) || !receiver.TryGetFacade(out IAttackFacade command)) continue;
                if (receiver.TryGetFacade(out IHardPointAttackFacade _))
                {
                    shipIndices.Add(offsets.Count);
                    shipPositions.Add(command.WorldPosition);
                    shipRadii.Add(command.NavigationRadius);
                    center += command.WorldPosition;
                    maximumRadius = Mathf.Max(maximumRadius, command.NavigationRadius);
                }

                offsets.Add(Vector3.zero);
            }

            if (shipIndices.Count == 0) return offsets;
            center /= shipIndices.Count;
            Vector3 point = target.GetFacade<IEntityTransformFacade>().Transform.position;
            float heading = Mathf.Atan2(center.z - point.z, center.x - point.x);
            float[] sides = new float[shipIndices.Count];
            int[] order = new int[shipIndices.Count];
            for (int i = 0; i < sides.Length; i++)
            {
                order[i] = i;
                sides[i] = Mathf.DeltaAngle(heading * Mathf.Rad2Deg,
                    Mathf.Atan2(shipPositions[i].z - point.z, shipPositions[i].x - point.x) * Mathf.Rad2Deg);
            }

            // Slots follow the ships' current order around the target, so assignments do not cross.
            Array.Sort(order, (first, second) => sides[first].CompareTo(sides[second]));
            float targetRadius = target.TryGetFacade(out INavigationFootprintFacade footprint)
                ? footprint.NavigationRadius
                : 0f;
            float contact = targetRadius + maximumRadius;
            float[] angles = new float[order.Length];
            for (int slot = 1; slot < order.Length; slot++)
            {
                float clearance = shipRadii[order[slot - 1]] + shipRadii[order[slot]];
                float step = contact > 0f ? 2f * Mathf.Asin(Mathf.Min(1f, clearance / (2f * contact))) : 0f;
                angles[slot] = angles[slot - 1] + step;
            }

            float arc = angles[order.Length - 1];
            float halfArc = ATTACK_ARC_HALF_DEGREES * Mathf.Deg2Rad;
            float scale = arc > 2f * halfArc ? 2f * halfArc / arc : 1f;
            for (int slot = 0; slot < order.Length; slot++)
            {
                float angle = heading + (angles[slot] - arc * 0.5f) * scale;
                offsets[shipIndices[order[slot]]] = new Vector3(Mathf.Cos(angle) * maximumRadius, 0f,
                    Mathf.Sin(angle) * maximumRadius);
            }

            return offsets;
        }

        // Receivers without hardpoint targeting (squadrons) attack the whole ship. Receivers here are past the cap split.
        private void IssueAttack(IReadOnlyList<IEntity> receivers, IEntity target,
            IReadOnlyList<Vector3> offsets, int hardPointId, MovePace pace)
        {
            if (target == null || !OrderEntityStatus.IsAlive(target)) return;
            bool targetsHardPoint = hardPointId != UnitOrderModel.NO_HARD_POINT;
            Vector3 targetPosition = target.GetFacade<IEntityTransformFacade>().Transform.position;
            PaceCluster[] clusters = pace == MovePace.Formation
                ? _paceClusters.ForAttack(receivers, targetPosition)
                : null;
            NoteAttackFormation(receivers, target, targetPosition, offsets);
            int movingIndex = 0;
            int issued = 0;
            foreach (IEntity receiver in receivers)
            {
                if (!OrderEntityStatus.IsAlive(receiver)) continue;
                if (targetsHardPoint && receiver.TryGetFacade(out IHardPointAttackFacade hardPointAttack))
                {
                    // Stations cannot move: no slot and no pace.
                    bool moves = receiver.TryGetFacade(out IAttackFacade _);
                    PaceCluster cluster = moves ? clusters?[movingIndex] : null;
                    Vector3 offset = moves ? offsets[movingIndex++] : Vector3.zero;
                    hardPointAttack.AttackHardPoint(target, hardPointId, offset, cluster);
                    issued++;
                }
                else if (receiver.TryGetFacade(out IAttackFacade attack))
                {
                    PaceCluster cluster = clusters?[movingIndex];
                    attack.Attack(target, offsets[movingIndex++], cluster);
                    issued++;
                }
                else if (receiver.TryGetFacade(out IFocusFireFacade focus))
                {
                    focus.FocusFire(target);
                    issued++;
                }
            }
            Publish(UnitOrderAction.Attack, receivers, issued, targetPosition, target,
                targetHardPointId: hardPointId);
            if (issued > 0) AttackIssued?.Invoke(receivers, target, hardPointId);
        }

        public void IssueAttackMove(IReadOnlyList<IEntity> receivers, Vector3 point,
            MovePace pace = MovePace.Formation)
        {
            using UnitOrderGroups.Scope group = _orderGroups.Open();
            List<IEntity> entities = new List<IEntity>();
            List<IAttackMoveFacade> commands = Collect<IAttackMoveFacade>(ById(receivers), entities);
            List<Vector3> slots = _attackMoveLayout.Slots(entities, commands, point);
            AttackMoveEngagement engagement = new AttackMoveEngagement(transit: pace == MovePace.Transit);
            PaceCluster[] clusters = pace != MovePace.Loose
                ? _paceClusters.ForAttackMove(entities, commands, point)
                : null;
            NoteFormation(commands, command => command.WorldPosition, slots, point);
            for (int i = 0; i < commands.Count; i++)
                commands[i].AttackMoveTo(slots[i], engagement, clusters?[i]);
            Publish(UnitOrderAction.AttackMove, receivers, commands.Count, point);
        }

        public void IssueAttackMove(IReadOnlyList<IEntity> receivers,
            IReadOnlyList<Vector3> destinations)
        {
            if (receivers.Count != destinations.Count)
                throw new ArgumentException("One destination is required per receiver.");
            using UnitOrderGroups.Scope group = _orderGroups.Open();
            AttackMoveEngagement engagement = new AttackMoveEngagement();
            List<IEntity> entities = new List<IEntity>();
            List<IAttackMoveFacade> commands = new List<IAttackMoveFacade>();
            List<Vector3> targets = new List<Vector3>();
            for (int i = 0; i < receivers.Count; i++)
            {
                if (!OrderEntityStatus.IsAlive(receivers[i]) ||
                    !receivers[i].TryGetFacade(out IAttackMoveFacade command)) continue;
                entities.Add(receivers[i]);
                commands.Add(command);
                targets.Add(destinations[i]);
            }
            Vector3 center = Vector3.zero;
            foreach (Vector3 destination in targets) center += destination;
            if (targets.Count > 0) center /= targets.Count;
            PaceCluster[] clusters = _paceClusters.ForAttackMove(entities, commands, center);
            for (int i = 0; i < commands.Count; i++) commands[i].AttackMoveTo(targets[i], engagement, clusters?[i]);
            Publish(UnitOrderAction.AttackMove, receivers, commands.Count,
                destinations.Count > 0 ? destinations[0] : default);
        }

        public void IssueStop(IReadOnlyList<IEntity> receivers)
        {
            using UnitOrderGroups.Scope group = _orderGroups.Open();
            List<IStopFacade> commands = Collect<IStopFacade>(receivers);
            foreach (IStopFacade command in commands) command.Stop();
            Publish(UnitOrderAction.Stop, receivers, commands.Count, default);
        }

        public void IssueGuard(IReadOnlyList<IEntity> receivers, IEntity friendly)
        {
            if (friendly == null || !OrderEntityStatus.IsAlive(friendly)) return;
            using UnitOrderGroups.Scope group = _orderGroups.Open();
            receivers = ById(receivers);
            List<IGuardFacade> commands = new List<IGuardFacade>();
            foreach (IEntity receiver in receivers)
                if (OrderEntityStatus.IsAlive(receiver) && receiver.Id != friendly.Id &&
                    receiver.TryGetFacade(out IGuardFacade command)) commands.Add(command);
            Vector3 point = friendly.GetFacade<IEntityTransformFacade>().Transform.position;
            List<Vector3> slots = Compact(commands, point,
                command => command.WorldPosition, command => command.NavigationRadius,
                friendly.TryGetFacade(out INavigationFootprintFacade footprint) ? footprint.NavigationRadius : 0f);
            List<Vector3> offsets = new List<Vector3>(slots.Count);
            foreach (Vector3 slot in slots)
                offsets.Add(new Vector3(slot.x - point.x, 0f, slot.z - point.z));
            IssueGuard(receivers, friendly, offsets);
        }

        public void IssueGuard(IReadOnlyList<IEntity> receivers, IEntity friendly,
            IReadOnlyList<Vector3> offsets)
        {
            if (friendly == null || !OrderEntityStatus.IsAlive(friendly)) return;
            using UnitOrderGroups.Scope group = _orderGroups.Open();
            if (friendly.TryGetFacade(out INavigationFootprintFacade footprint))
            {
                int slot = 0;
                foreach (IEntity receiver in receivers)
                {
                    if (!OrderEntityStatus.IsAlive(receiver) || receiver.Id == friendly.Id ||
                        !receiver.TryGetFacade(out IGuardFacade guard)) continue;
                    Vector3 offset = offsets[slot++];
                    float clearance = footprint.NavigationRadius + guard.NavigationRadius;
                    if (offset.x * offset.x + offset.z * offset.z >= clearance * clearance) continue;
                    IssueGuard(receivers, friendly);
                    return;
                }
            }
            int index = 0;
            foreach (IEntity receiver in receivers)
                if (OrderEntityStatus.IsAlive(receiver) && receiver.Id != friendly.Id &&
                    receiver.TryGetFacade(out IGuardFacade command))
                    command.Guard(friendly, offsets[index++]);
            Publish(UnitOrderAction.Guard, receivers, index,
                friendly.GetFacade<IEntityTransformFacade>().Transform.position, friendly);
        }

        public void IssueWaypointMove(IReadOnlyList<IEntity> receivers,
            IReadOnlyList<Vector3> waypoints)
        {
            if (waypoints.Count == 0) return;
            using UnitOrderGroups.Scope group = _orderGroups.Open();
            List<IWaypointMoveFacade> commands = Collect<IWaypointMoveFacade>(ById(receivers));
            List<Vector3> slots = Compact(commands, waypoints[0],
                command => command.WorldPosition, command => command.NavigationRadius);
            for (int i = 0; i < commands.Count; i++)
            {
                Vector3 offset = slots[i] - waypoints[0];
                List<Vector3> route = new List<Vector3>(waypoints.Count);
                foreach (Vector3 waypoint in waypoints) route.Add(waypoint + offset);
                commands[i].MoveAlong(route);
            }
            Publish(UnitOrderAction.WaypointMove, receivers, commands.Count,
                waypoints[0], waypoints: new List<Vector3>(waypoints));
        }

        public void IssueHunt(IReadOnlyList<IEntity> receivers)
        {
            using UnitOrderGroups.Scope group = _orderGroups.Open();
            List<IHuntFacade> commands = Collect<IHuntFacade>(receivers);
            foreach (IHuntFacade command in commands) command.Hunt();
            Publish(UnitOrderAction.Hunt, receivers, commands.Count, default);
        }

        public void IssueRetreat(IReadOnlyList<IEntity> receivers)
        {
            using UnitOrderGroups.Scope group = _orderGroups.Open();
            List<IRetreatFacade> commands = Collect<IRetreatFacade>(ById(receivers));
            if (commands.Count == 0) return;
            if (!TryGetRetreatPoint(receivers[0].Owner, out Vector3 point))
                throw new InvalidOperationException(
                    "No retreat destination exists for the receivers.");
            List<Vector3> slots = Compact(commands, point,
                command => command.WorldPosition, command => command.NavigationRadius);
            NoteFormation(commands, command => command.WorldPosition, slots, point);
            for (int i = 0; i < commands.Count; i++) commands[i].Retreat(slots[i]);
            Publish(UnitOrderAction.Retreat, receivers, commands.Count, point);
        }

        public void IssueRetreat(IReadOnlyList<IEntity> receivers, Vector3 point)
        {
            using UnitOrderGroups.Scope group = _orderGroups.Open();
            List<IRetreatFacade> commands = Collect<IRetreatFacade>(ById(receivers));
            if (commands.Count == 0) return;
            List<Vector3> slots = Compact(commands, point,
                command => command.WorldPosition, command => command.NavigationRadius);
            NoteFormation(commands, command => command.WorldPosition, slots, point);
            for (int i = 0; i < commands.Count; i++) commands[i].Retreat(slots[i]);
            Publish(UnitOrderAction.Retreat, receivers, commands.Count, point);
        }

        private bool TryGetRetreatPoint(PlayerId side,
            out Vector3 point)
        {
            foreach (IEntity entity in _entityLocator.Entities)
            {
                if (entity.Owner != side ||
                    !entity.IsPlayerBase() || !OrderEntityStatus.IsAlive(entity)) continue;
                Vector3 station = entity.GetFacade<IEntityTransformFacade>().Transform.position;
                if (!_zones.TryGetDefaultZoneCenter(side, out Vector3 zone))
                    throw new InvalidOperationException(
                        "The operational station has no default reinforcement zone.");
                Vector3 direction = zone - station;
                direction.y = 0f;
                point = station + direction.normalized * _settings.StationClearance;
                return true;
            }
            return _zones.TryGetDefaultZoneCenter(side, out point);
        }

        private static List<TCommand> Collect<TCommand>(IReadOnlyList<IEntity> receivers)
            where TCommand : IEntityFacade
        {
            List<TCommand> commands = new List<TCommand>();
            foreach (IEntity entity in receivers)
                if (OrderEntityStatus.IsAlive(entity) && entity.TryGetFacade(out TCommand command))
                    commands.Add(command);
            return commands;
        }

        private static List<TCommand> Collect<TCommand>(IReadOnlyList<IEntity> receivers, List<IEntity> entities)
            where TCommand : IEntityFacade
        {
            List<TCommand> commands = new List<TCommand>();
            foreach (IEntity entity in receivers)
            {
                if (!OrderEntityStatus.IsAlive(entity) || !entity.TryGetFacade(out TCommand command)) continue;
                entities.Add(entity);
                commands.Add(command);
            }
            return commands;
        }

        // Slots are laid out in entity-id order: the same group gets the same slots whatever order the selection,
        // the AI or the network listed it in (formation centers, greedy ties and pace clusters depend on order).
        private static List<IEntity> ById(IReadOnlyList<IEntity> receivers)
        {
            List<IEntity> sorted = new List<IEntity>(receivers);
            sorted.Sort((first, second) => first.Id.CompareTo(second.Id));
            return sorted;
        }


        private List<Vector3> Compact<TCommand>(IReadOnlyList<TCommand> commands,
            Vector3 point, Func<TCommand, Vector3> position, Func<TCommand, float> radius,
            float occupiedRadius = 0f)
        {
            List<FormationPoint> positions = new List<FormationPoint>(commands.Count);
            List<float> radii = new List<float>(commands.Count);
            foreach (TCommand command in commands)
            {
                Vector3 origin = position(command);
                positions.Add(ToPoint(origin));
                radii.Add(radius(command));
            }
            List<FormationPoint> destinations = new List<FormationPoint>();
            FormationLayout.CalculateCompactDestinations(positions, radii,
                ToPoint(point), destinations, occupiedRadius, _compactSlots);
            List<Vector3> slots = new List<Vector3>(destinations.Count);
            for (int i = 0; i < destinations.Count; i++)
                slots.Add(new Vector3(destinations[i].X, position(commands[i]).y,
                    destinations[i].Z));
            return slots;
        }

        // T7 (plan Ship_Speed_Planning_SIPP): the ships of this order fly one center path, each shifted by its slot's
        // offset from the order point, so their lanes never cross.
        private void NoteFormation<TCommand>(IReadOnlyList<TCommand> commands, Func<TCommand, Vector3> position,
            IReadOnlyList<Vector3> slots, Vector3 point)
        {
            List<Vector3> origins = new List<Vector3>(commands.Count);
            foreach (TCommand command in commands)
            {
                origins.Add(position(command));
            }
            _orderGroups.SetFormation(ShipGroupFormation.Create(origins, slots, point));
        }

        // T7 for an attack: the lanes end on the ships' standoff points round their center. Round the target the farthest
        // slot would be a whole gun range away, too wide for the group path. No lanes when the points lie closer than the
        // hulls need (a big wave squeezed into the attack arc) or behind the target: ships on lanes of one path do not
        // avoid each other.
        private void NoteAttackFormation(IReadOnlyList<IEntity> receivers, IEntity target, Vector3 targetPosition,
            IReadOnlyList<Vector3> offsets)
        {
            float targetRadius = target.TryGetFacade(out IStationHullFacade hull)
                ? hull.GetHullRadius(targetPosition)
                : target.TryGetFacade(out INavigationFootprintFacade footprint) ? footprint.NavigationRadius : 0f;
            List<IAttackMoveFacade> ships = new List<IAttackMoveFacade>();
            List<Vector3> standoffs = new List<Vector3>();
            Vector3 center = Vector3.zero;
            int movingIndex = 0;
            foreach (IEntity receiver in receivers)
            {
                if (!OrderEntityStatus.IsAlive(receiver) || !receiver.TryGetFacade(out IAttackFacade _)) continue;
                Vector3 offset = offsets[movingIndex++];
                if (!receiver.TryGetFacade(out IHardPointAttackFacade _) ||
                    !receiver.TryGetFacade(out IAttackMoveFacade ship)) continue;
                float distance = Mathf.Max(ship.GetEngagementRange(target.Status.ShipClass) * ATTACK_STANDOFF_FACTOR,
                    ship.NavigationRadius + targetRadius);
                Vector3 standoff = targetPosition +
                    PlanarGeometry.NormalizeDirection(offset, ship.WorldPosition - targetPosition) * distance;
                ships.Add(ship);
                standoffs.Add(standoff);
                center += standoff;
            }

            if (ships.Count < 2) return;
            center /= ships.Count;
            Vector3 side = PlanarGeometry.Flatten(center - targetPosition);
            for (int i = 0; i < ships.Count; i++)
            {
                if (Vector3.Dot(standoffs[i] - targetPosition, side) <= 0f) return;
                for (int j = 0; j < i; j++)
                {
                    if (PlanarGeometry.Distance(standoffs[i], standoffs[j]) <
                        ships[i].NavigationRadius + ships[j].NavigationRadius - SLOT_SPACING_TOLERANCE) return;
                }
            }

            NoteFormation(ships, ship => ship.WorldPosition, standoffs, center);
        }

        private void Publish(UnitOrderAction action, IReadOnlyList<IEntity> receivers,
            int count, Vector3 point, IEntity target = null,
            IReadOnlyList<Vector3> waypoints = null, int targetHardPointId = UnitOrderModel.NO_HARD_POINT,
            bool isLoose = false)
        {
            if (count > 0)
                OrderIssued?.Invoke(new UnitOrder(action, receivers[0].Owner,
                    point, target, waypoints, targetHardPointId, isLoose));
        }
    }
}
