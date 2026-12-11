using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// O2 broad phase (plan Ship_Speed_Planning_SIPP): a spatial hash of each ship's reach this planning tick (a disk: how
    /// far it can fly in its window plus its hull, or just its hull when it stands). A ship whose disk meets no other on
    /// its layer (hull spans overlap) has nothing to time around and skips the speed planner.
    /// </summary>
    internal sealed class ShipPlanningGrid
    {
        // Cell side in world units: about one corvette window; larger reaches cover several cells.
        private const float CELL = 500f;

        private readonly Dictionary<long, List<int>> _cells = new Dictionary<long, List<int>>();
        private readonly List<List<int>> _pool = new List<List<int>>();
        private readonly List<Disk> _disks = new List<Disk>();
        private readonly List<int> _seen = new List<int>();
        private int _stamp;

        public void Clear()
        {
            foreach (List<int> cell in _cells.Values)
            {
                cell.Clear();
                _pool.Add(cell);
            }
            _cells.Clear();
            _disks.Clear();
        }

        /// <summary>Adds a ship's reach; returns its index for <see cref="HasNeighbour"/>.</summary>
        public int Add(Vector2 center, float reach, ShipHullSpan span)
        {
            int index = _disks.Count;
            _disks.Add(new Disk(center, reach, span));
            if (_seen.Count < _disks.Count) _seen.Add(0);
            Cells(center, reach, out int x0, out int y0, out int x1, out int y1);
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                long key = Key(x, y);
                if (!_cells.TryGetValue(key, out List<int> cell))
                {
                    cell = Take();
                    _cells.Add(key, cell);
                }
                cell.Add(index);
            }
            return index;
        }

        /// <summary>Whether another ship's reach on an overlapping layer meets this one's.</summary>
        public bool HasNeighbour(int index)
        {
            Disk own = _disks[index];
            _stamp++;
            Cells(own.Center, own.Reach, out int x0, out int y0, out int x1, out int y1);
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                if (!_cells.TryGetValue(Key(x, y), out List<int> cell)) continue;
                foreach (int other in cell)
                {
                    if (other == index || _seen[other] == _stamp) continue;
                    _seen[other] = _stamp;
                    Disk disk = _disks[other];
                    if (!own.Span.Overlaps(disk.Span)) continue;
                    float touch = own.Reach + disk.Reach;
                    if ((disk.Center - own.Center).sqrMagnitude <= touch * touch) return true;
                }
            }
            return false;
        }

        private List<int> Take()
        {
            if (_pool.Count == 0) return new List<int>();
            List<int> cell = _pool[_pool.Count - 1];
            _pool.RemoveAt(_pool.Count - 1);
            return cell;
        }

        private static void Cells(Vector2 center, float reach, out int x0, out int y0, out int x1, out int y1)
        {
            x0 = Mathf.FloorToInt((center.x - reach) / CELL);
            y0 = Mathf.FloorToInt((center.y - reach) / CELL);
            x1 = Mathf.FloorToInt((center.x + reach) / CELL);
            y1 = Mathf.FloorToInt((center.y + reach) / CELL);
        }

        private static long Key(int x, int y) => ((long)x << 32) ^ (uint)y;

        private readonly struct Disk
        {
            public readonly Vector2 Center;
            public readonly float Reach;
            public readonly ShipHullSpan Span;

            public Disk(Vector2 center, float reach, ShipHullSpan span)
            {
                Center = center;
                Reach = reach;
                Span = span;
            }
        }
    }
}
