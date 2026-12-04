using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using UnityEngine;
using static EmpireAtWar.Battle.Navigation.FormationConversion;
using EmpireAtWar.Battle.Navigation;

namespace EmpireAtWar.Battle.Orders
{
    /// <summary>
    /// Attack-move slots: row layout behind the point, reused per player for a repeated order nearby.
    /// </summary>
    internal sealed class AttackMoveLayout
    {
        // A repeated attack-move this close to the last one keeps each ship's slot offset: rebuilt rows
        // gave ships near their slot a new one behind them, and they turned around for a short hop.
        private const float ATTACK_MOVE_SLOT_REUSE_DISTANCE = 300f;

        private readonly Dictionary<PlayerId, Memory> _lastAttackMoves = new Dictionary<PlayerId, Memory>();

        public List<Vector3> Slots(IReadOnlyList<IEntity> entities, IReadOnlyList<IAttackMoveFacade> commands,
            Vector3 point)
        {
            List<Vector3> slots = TryReuse(entities, commands, point) ?? Rows(commands, point);
            if (entities.Count > 0) Remember(entities, point, slots);
            HoldUnitsPastTheirSlot(commands, point, slots);
            return slots;
        }

        private List<Vector3> TryReuse(IReadOnlyList<IEntity> entities,
            IReadOnlyList<IAttackMoveFacade> commands, Vector3 point)
        {
            if (entities.Count == 0 || !_lastAttackMoves.TryGetValue(entities[0].Owner, out Memory last) ||
                PlanarGeometry.Distance(last.Point, point) > ATTACK_MOVE_SLOT_REUSE_DISTANCE)
                return null;
            foreach (IEntity entity in entities)
                if (!last.Slots.ContainsKey(entity.Id)) return null;
            List<Vector3> slots = new List<Vector3>(entities.Count);
            for (int i = 0; i < entities.Count; i++)
            {
                Vector3 offset = last.Slots[entities[i].Id];
                slots.Add(new Vector3(point.x + offset.x, commands[i].WorldPosition.y, point.z + offset.z));
            }
            return slots;
        }

        private void Remember(IReadOnlyList<IEntity> entities, Vector3 point, IReadOnlyList<Vector3> slots)
        {
            var layout = new Memory(point);
            for (int i = 0; i < entities.Count; i++)
                layout.Slots[entities[i].Id] = new Vector3(slots[i].x - point.x, 0f, slots[i].z - point.z);
            _lastAttackMoves[entities[0].Owner] = layout;
        }

        private static List<Vector3> Rows(IReadOnlyList<IAttackMoveFacade> commands, Vector3 point)
        {
            List<FormationPoint> positions = new List<FormationPoint>(commands.Count);
            List<float> radii = new List<float>(commands.Count);
            List<int> tiers = new List<int>(commands.Count);
            List<bool> backRow = new List<bool>(commands.Count);
            foreach (IAttackMoveFacade command in commands)
            {
                positions.Add(ToPoint(command.WorldPosition));
                radii.Add(command.NavigationRadius);
                tiers.Add(command.HullTier);
                backRow.Add(command.IsBackRow);
            }
            List<FormationPoint> destinations = new List<FormationPoint>(commands.Count);
            FormationLayout.CalculateRowDestinations(positions, radii, tiers, backRow, ToPoint(point),
                destinations, new List<FormationRow>(commands.Count));
            List<Vector3> slots = new List<Vector3>(destinations.Count);
            for (int i = 0; i < destinations.Count; i++)
                slots.Add(new Vector3(destinations[i].X, commands[i].WorldPosition.y, destinations[i].Z));
            return slots;
        }

        // A row slot lies behind the point along the group heading. On a short order a unit can already stand
        // between its slot and the point (a back-row Victory I turned 180 degrees to fly back to its row): it then
        // holds where it stands.
        private static void HoldUnitsPastTheirSlot(IReadOnlyList<IAttackMoveFacade> commands, Vector3 point,
            List<Vector3> slots)
        {
            Vector3 center = Vector3.zero;
            for (int i = 0; i < commands.Count; i++) center += commands[i].WorldPosition;
            Vector3 heading = PlanarGeometry.Flatten(point - center / commands.Count);
            for (int i = 0; i < commands.Count; i++)
            {
                Vector3 position = commands[i].WorldPosition;
                if (Vector3.Dot(heading, slots[i] - position) < 0f && Vector3.Dot(heading, point - position) > 0f)
                    slots[i] = position;
            }
        }

        private sealed class Memory
        {
            public Vector3 Point { get; }
            public Dictionary<long, Vector3> Slots { get; } = new Dictionary<long, Vector3>();

            public Memory(Vector3 point) => Point = point;
        }
    }
}
