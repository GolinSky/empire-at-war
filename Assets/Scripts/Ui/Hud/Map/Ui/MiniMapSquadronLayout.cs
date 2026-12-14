using System.Collections.Generic;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Ui.Hud.Map
{
    public sealed class MiniMapSquadronLayout
    {
        internal const float MARKER_SIZE = 10f;

        private readonly Dictionary<(TeamId Team, int X, int Y), int> _cells =
            new Dictionary<(TeamId Team, int X, int Y), int>();
        private readonly List<Vector2> _anchors = new List<Vector2>();
        private readonly List<int> _counts = new List<int>();

        public void Clear()
        {
            _cells.Clear();
            _anchors.Clear();
            _counts.Clear();
        }

        public int Add(TeamId team, Vector2 position)
        {
            int x = Mathf.FloorToInt(position.x / MARKER_SIZE);
            int y = Mathf.FloorToInt(position.y / MARKER_SIZE);

            // Fixed anchors prevent a chain of near neighbors from growing across the map.
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (!_cells.TryGetValue((team, x + dx, y + dy), out int cluster)) continue;
                    Vector2 delta = position - _anchors[cluster];
                    if (Mathf.Abs(delta.x) >= MARKER_SIZE || Mathf.Abs(delta.y) >= MARKER_SIZE) continue;
                    _counts[cluster]++;
                    return cluster;
                }
            }

            // Two anchors in the same cell would overlap, so a cell needs only one index per team.
            int index = _anchors.Count;
            _cells.Add((team, x, y), index);
            _anchors.Add(position);
            _counts.Add(1);
            return index;
        }

        public int GetCount(int cluster) => _counts[cluster];
    }
}