using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using UnityEngine;

namespace EmpireAtWar.Battle.Orders
{
    /// <summary>
    /// Focus fire cap for an attack order: which receivers take a slot on the target and which overflow.
    /// </summary>
    internal sealed class FocusFireSplit
    {
        private readonly IFocusFireSlots _focusFire;
        private readonly List<(IEntity Receiver, float DistanceSquared)> _slotCandidates =
            new List<(IEntity, float)>();
        private readonly HashSet<long> _overflowIds = new HashSet<long>();

        public FocusFireSplit(IFocusFireSlots focusFire)
        {
            _focusFire = focusFire;
        }

        // Focus fire cap: ships and squadrons fill separate pools of the attacking team's free slots. Receivers that
        // already hold the target keep their slot, the nearest others take what is left, the rest is overflow.
        // Receivers that cannot move (stations) and dead receivers always stay attackers.
        public List<IEntity> Split(IReadOnlyList<IEntity> receivers, IEntity target, List<IEntity> overflow)
        {
            List<IEntity> attackers = new List<IEntity>(receivers.Count);
            if (receivers.Count == 0) return attackers;
            int freeShips = _focusFire.FreeSlots(receivers[0].Owner, target, isSquadron: false);
            int freeSquadrons = _focusFire.FreeSlots(receivers[0].Owner, target, isSquadron: true);
            if (freeShips == int.MaxValue && freeSquadrons == int.MaxValue)
            {
                attackers.AddRange(receivers);
                return attackers;
            }

            Vector3 point = target.GetFacade<IEntityTransformFacade>().Transform.position;
            _slotCandidates.Clear();
            foreach (IEntity receiver in receivers)
            {
                if (!IsAlive(receiver) || !receiver.TryGetFacade(out IAttackFacade attack) ||
                    _focusFire.Holds(receiver, target)) continue;
                Vector3 offset = attack.WorldPosition - point;
                offset.y = 0f;
                _slotCandidates.Add((receiver, offset.sqrMagnitude));
            }

            _slotCandidates.Sort((first, second) => first.DistanceSquared.CompareTo(second.DistanceSquared));
            _overflowIds.Clear();
            foreach ((IEntity receiver, float _) in _slotCandidates)
            {
                if (receiver.IsSquadron())
                {
                    if (freeSquadrons > 0) freeSquadrons--;
                    else _overflowIds.Add(receiver.Id);
                }
                else if (freeShips > 0) freeShips--;
                else _overflowIds.Add(receiver.Id);
            }

            foreach (IEntity receiver in receivers)
                (_overflowIds.Contains(receiver.Id) ? overflow : attackers).Add(receiver);
            return attackers;
        }

        // Explicit offsets are aligned to the receivers that move; overflow drops out of the alignment.
        public IReadOnlyList<Vector3> AttackerOffsets(IReadOnlyList<IEntity> receivers,
            IReadOnlyList<IEntity> attackers, IReadOnlyList<Vector3> offsets)
        {
            if (attackers.Count == receivers.Count) return offsets;
            List<Vector3> kept = new List<Vector3>(attackers.Count);
            int movingIndex = 0;
            int attackerIndex = 0;
            foreach (IEntity receiver in receivers)
            {
                bool isAttacker = attackerIndex < attackers.Count && ReferenceEquals(attackers[attackerIndex], receiver);
                if (isAttacker) attackerIndex++;
                if (!IsAlive(receiver) || !receiver.TryGetFacade(out IAttackFacade _)) continue;
                if (isAttacker) kept.Add(offsets[movingIndex]);
                movingIndex++;
            }

            return kept;
        }

        private static bool IsAlive(IEntity entity) =>
            !entity.Status.IsDestroyed && entity.Status.HasUnits;
    }
}
