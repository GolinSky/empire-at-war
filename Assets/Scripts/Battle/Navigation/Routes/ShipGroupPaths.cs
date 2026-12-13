using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// T7 (plan Ship_Speed_Planning_SIPP): the center path of each recent group order, searched once by the first ship
    /// of the group that plans and shared by its mates. Null = the group has no bent path (straight or none found):
    /// its ships plan their own routes. Order group ids only grow, so the oldest groups are dropped first.
    /// </summary>
    internal sealed class ShipGroupPaths
    {
        // Groups kept: far more than the orders whose ships still re-plan at once (several per second in big battles).
        private const int CAPACITY = 256;

        private readonly Dictionary<int, Vector3[]> _paths = new Dictionary<int, Vector3[]>();
        private readonly Queue<int> _order = new Queue<int>();

        public bool TryGet(int group, out Vector3[] path) => _paths.TryGetValue(group, out path);

        public void Store(int group, Vector3[] path)
        {
            if (_paths.ContainsKey(group))
            {
                _paths[group] = path;
                return;
            }
            if (_order.Count == CAPACITY)
            {
                _paths.Remove(_order.Dequeue());
            }
            _paths.Add(group, path);
            _order.Enqueue(group);
        }
    }
}
