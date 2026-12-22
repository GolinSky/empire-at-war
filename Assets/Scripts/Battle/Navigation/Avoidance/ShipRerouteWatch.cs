using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// T6 (plan Ship_Speed_Planning_SIPP): a flying ship rebuilds its route once when a hull parks on it or on its
    /// destination, or another ship's slot lands on it (a group mate's only when the mate parks there first and they are
    /// not both on group lanes), after the route was built. The rebuild goes round it (<see cref="ShipHullDetours"/>) or
    /// keeps the direct route for speed planning; either way that route is not rebuilt again. Replaces the P4 side
    /// lanes (0 taken, 1,816 holds in battle 2026-12-11 20:33). Routes are checked again only when a standing hull or a
    /// slot changed since a ship's last check.
    /// </summary>
    internal sealed class ShipRerouteWatch
    {
        private readonly List<Hull> _hulls = new List<Hull>();
        private readonly List<Hull> _lastHulls = new List<Hull>();
        private readonly Dictionary<int, Watch> _watches = new Dictionary<int, Watch>();
        private readonly List<ShipHullBox> _candidates = new List<ShipHullBox>();
        private readonly List<int> _candidateHulls = new List<int>();
        private readonly List<int> _hits = new List<int>();
        private readonly List<int> _endHits = new List<int>();
        private int _version;

        /// <summary>Starts a planning tick: the standing hulls and slots are added next.</summary>
        public void Begin()
        {
            _lastHulls.Clear();
            _lastHulls.AddRange(_hulls);
            _hulls.Clear();
        }

        /// <summary>A hull standing where it is (no route).</summary>
        public void AddParked(int owner, int group, in ShipHullBox box) =>
            _hulls.Add(new Hull(owner, group, box, null));

        /// <summary>Where a ship with a route parks: its hull at the route's end.</summary>
        public void AddSlot(int owner, int group, ShipRoute route, float halfLength, float halfWidth)
        {
            ShipRoutePiece last = route.Pieces[route.Pieces.Count - 1];
            Vector3 end = last.End;
            Vector3 tangent = last.EndTangent;
            var forward = new Vector2(tangent.x, tangent.z);
            forward = forward.sqrMagnitude > float.Epsilon ? forward.normalized : Vector2.up;
            _hulls.Add(new Hull(owner, group, new ShipHullBox(new Vector2(end.x, end.z), forward, halfLength, halfWidth),
                route));
        }

        /// <summary>Ends adding: a changed set of hulls makes every route due for a check.</summary>
        public void Commit()
        {
            if (_hulls.Count != _lastHulls.Count)
            {
                _version++;
                return;
            }
            for (int i = 0; i < _hulls.Count; i++)
            {
                if (_hulls[i].Owner == _lastHulls[i].Owner && _hulls[i].Route == _lastHulls[i].Route) continue;
                _version++;
                return;
            }
        }

        public void Forget(int owner) => _watches.Remove(owner);

        /// <summary>
        /// Whether ship <paramref name="owner"/> (group <paramref name="group"/>, 0 = none) flying route
        /// <paramref name="revision"/> should rebuild it now: a hull or slot not on it when it was built is on its rest.
        /// True at most once per revision.
        /// </summary>
        public bool ShouldReroute(int owner, int group, int revision, ShipRoute route, float routeDistance,
            float halfLength, float halfWidth)
        {
            if (!_watches.TryGetValue(owner, out Watch watch))
            {
                watch = new Watch();
                _watches.Add(owner, watch);
            }
            bool isNewRoute = watch.Revision != revision;
            if (!isNewRoute && (watch.Version == _version || watch.Requested)) return false;
            watch.Version = _version;
            _candidates.Clear();
            _candidateHulls.Clear();
            int piece = 0;
            Vector3 position = route.EvaluateDistance(routeDistance, ref piece, out _, out _);
            for (int i = 0; i < _hulls.Count; i++)
            {
                Hull hull = _hulls[i];
                if (hull.Owner == owner) continue;
                if (group != 0 && hull.Group == group && !IsMateInTheWay(hull, route, position)) continue;
                _candidates.Add(hull.Box);
                _candidateHulls.Add(i);
            }
            ShipRouteSweep.CollectHits(route, routeDistance, _candidates, halfLength, halfWidth, _hits, _endHits);
            if (isNewRoute)
            {
                watch.Revision = revision;
                watch.Requested = false;
                watch.Known.Clear();
            }
            bool appeared = false;
            foreach (int hit in _hits) appeared |= AddIfNew(watch.Known, _hulls[_candidateHulls[hit]], halfWidth);
            // A hull that parked where the route ends: the rebuild picks the destination again (the planner's slot
            // search steps off a standing hull). A slot there was known when the destination was picked.
            foreach (int hit in _endHits)
            {
                Hull hull = _hulls[_candidateHulls[hit]];
                if (hull.Route == null) appeared |= AddIfNew(watch.Known, hull, halfWidth);
            }
            if (isNewRoute || !appeared) return false;
            watch.Requested = true;
            return true;
        }

        // A group mate's slot counts when the mate parks there before this ship can be past it (its whole route is shorter
        // than the straight way from here to the slot; mates fly one pace). Otherwise every slot of the order landing
        // farther down the route rebuilt it; the mate's hull still counts once it stands there. Not at all when both fly
        // lanes of one group path (T7), nor a standing mate about to leave (added with its group while its plan waits).
        private static bool IsMateInTheWay(in Hull mate, ShipRoute route, Vector3 position)
        {
            if (mate.Route == null || route.IsGroupLane && mate.Route.IsGroupLane) return false;
            Vector2 toSlot = mate.Box.Center - new Vector2(position.x, position.z);
            return toSlot.sqrMagnitude > mate.Route.Length * mate.Route.Length;
        }

        // The same owner within the own half-width of a known spot is the same hull: a ship parking on the slot it flew
        // to is no new obstacle. A distance, not floored cells: a slot end at z 499.99997 and the parked hull at 500
        // fell in different cells.
        private static bool AddIfNew(List<(int Owner, Vector2 Center)> known, in Hull hull, float halfWidth)
        {
            float cell = Mathf.Max(halfWidth, 1f);
            foreach ((int owner, Vector2 center) in known)
            {
                if (owner == hull.Owner && (center - hull.Box.Center).sqrMagnitude <= cell * cell) return false;
            }
            known.Add((hull.Owner, hull.Box.Center));
            return true;
        }

        private readonly struct Hull
        {
            public readonly int Owner;
            public readonly int Group;
            public readonly ShipHullBox Box;
            // The route whose end this slot is; null for a parked hull.
            public readonly ShipRoute Route;

            public Hull(int owner, int group, ShipHullBox box, ShipRoute route)
            {
                Owner = owner;
                Group = group;
                Box = box;
                Route = route;
            }
        }

        private sealed class Watch
        {
            public readonly List<(int Owner, Vector2 Center)> Known = new List<(int Owner, Vector2 Center)>();
            public int Revision = -1;
            public int Version = -1;
            public bool Requested;
        }
    }
}
