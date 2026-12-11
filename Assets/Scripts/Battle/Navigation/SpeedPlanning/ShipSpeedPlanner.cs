using System;
using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// Safe Interval Path Planning with Interval Projection (SIPP-IP; Ali &amp; Yakovlev, AAAI 2023; reference
    /// github.com/PathPlanning/SIPP-IP src/SIPP-IP.cpp, MIT) along one fixed route: plans when the ship is where, with
    /// limited acceleration, around the blocked tick intervals of each route segment (plan Ship_Speed_Planning_SIPP).
    /// <para>Port, one dimension: a cell is a route segment one hull half-width long; orientation is the route's, so the
    /// reference's turn primitives drop out. Speed levels are chosen so a step at level k covers k segments; changing
    /// one level takes two steps (the reference's acceleration primitives). A state is (boundary, level, safe interval);
    /// a primitive is projected through the free intervals of every segment it passes (reference
    /// <c>applyPrimitive</c>); CLOSED trims interval starts (reference <c>checkCLOSED</c>); OPEN is ordered by
    /// <c>t_lower + h</c>.</para>
    /// </summary>
    public sealed class ShipSpeedPlanner
    {
        // Ticks per step: primitive timings are rounded to ticks, always widening occupancy (conservative).
        internal const int TICKS_PER_STEP = 8;
        // Speed levels above 0: resolution of planned speeds against search size (the follower blends between them).
        internal const int SPEED_LEVELS = 3;
        private const int MAX_LEVELS = SPEED_LEVELS;
        // Search bound per plan (reference MAX_NUM_NODES); a plan that needs more falls back to holding.
        internal const int MAX_EXPANSIONS = 20000;
        internal const int MAX_SEGMENTS = 512;
        // Floor for very fast-accelerating hulls (one world unit).
        internal const float MIN_SEGMENT_LENGTH = 1f;
        // A speed this close above a level (share of one level) counts as that level, not the next.
        internal const float SPEED_LEVEL_SLACK = 0.05f;
        // Failure notes (diagnostics): the node budget ran out, or no safe timing exists.
        internal const string FAILURE_BUDGET = "budget";
        internal const string FAILURE_EXHAUSTED = "exhausted";

        private readonly ShipReservationTable _table;
        private readonly List<List<Vector2Int>> _blocked = new List<List<Vector2Int>>();
        private readonly List<Node> _nodes = new List<Node>();
        private readonly SortedSet<int> _open;
        private readonly Dictionary<long, int> _closedUpper = new Dictionary<long, int>();
        private readonly List<Primitive>[] _primitives = CreatePrimitives();
        private int _goalBoundary;
        private int _segmentCount;
        private bool _reachesEnd;
        private int _levels;

        public ShipSpeedPlanner(ShipReservationTable table)
        {
            _table = table;
            _open = new SortedSet<int>(Comparer<int>.Create(CompareNodes));
        }

        /// <summary>Expanded states of the last plan (telemetry).</summary>
        public int LastExpansions { get; private set; }
        /// <summary>The last plan had another hull somewhere on its route in its window (debug cheat, telemetry).</summary>
        public bool LastSawTraffic { get; private set; }
        private bool HasTraffic()
        {
            for (int j = 0; j < _segmentCount; j++)
            {
                if (_blocked[j].Count > 0) return true;
            }
            return false;
        }

        /// <summary>
        /// Plans the ship from <paramref name="request"/> around the reservations in the table. Null: no safe plan in the
        /// window (the caller holds the ship).
        /// </summary>
        public ShipSpeedProfile Plan(in ShipSpeedRequest request)
        {
            // With a tracking margin first: a plan that stops the hull exactly at another's edge failed on the next
            // replan once the follower drifted a few units over it (then hold, lane, pivot, and every ship behind
            // cascaded). Without it only when nothing else works.
            ShipSpeedProfile profile = PlanWithMargin(request, request.Margin);
            if (profile != null || request.Margin <= 0f) return profile;
            return PlanWithMargin(request, 0f);
        }

        private ShipSpeedProfile PlanWithMargin(in ShipSpeedRequest request, float margin)
        {
            float acceleration = Mathf.Max(request.Acceleration, Mathf.Epsilon);
            _levels = SPEED_LEVELS;
            float unitSpeed = request.RouteSpeed / _levels;
            // Segment length so the grid's acceleration (unit² / 2·segment) is the hull's own: a plan that accelerates
            // slower than the ship made every replan restart it from rest, and ships crawled to a halt.
            float segmentLength = Mathf.Max(unitSpeed * unitSpeed / (2f * acceleration), MIN_SEGMENT_LENGTH);
            float stepSeconds = segmentLength / unitSpeed;
            float tickSeconds = stepSeconds / TICKS_PER_STEP;
            float remaining = Mathf.Max(0f, request.Route.Length - request.StartDistance);
            float windowDistance = request.RouteSpeed * request.WindowSeconds;
            bool reachesEnd = remaining <= windowDistance;
            _goalBoundary = Mathf.Clamp(Mathf.CeilToInt(Mathf.Min(remaining, windowDistance) / segmentLength), 1,
                MAX_SEGMENTS);
            int horizonTicks = Mathf.CeilToInt(request.WindowSeconds / tickSeconds);
            // Segments past the goal: the longest primitive may overshoot it, and a ship stopping at a boundary waits on
            // the segment ahead of it.
            _segmentCount = _goalBoundary + 2 * _levels + 1;
            _table.BuildBlocked(request.Owner, request.Order, request.HullNow, request.Route, request.StartDistance, segmentLength,
                _segmentCount, request.HalfLength + margin, request.HalfWidth + margin, request.Span, tickSeconds,
                horizonTicks, _blocked);
            // Blocks covering now on the start segment cannot be planned around (the hull is already there).
            DropBlocksAt(0, 0);
            DropBlocksAt(WaitList(0), 0);
            LastSawTraffic = HasTraffic();
            // A hull standing on a segment before the goal from now on: a ship that may not stop never gets past it, and
            // the search only spent its node budget finding that out (~38 ms a time, battle 2026-12-11 22:15).
            if (IsWalledOff())
            {
                LastExpansions = 0;
                LastFailure = FAILURE_EXHAUSTED;
                return null;
            }

            // First from the level at or above the real speed: planning from the level below made the follower brake to
            // it every replan, and ships never got up to speed.
            float startSpeed = Mathf.Min(request.StartSpeed, request.RouteSpeed);
            int upper = Mathf.Clamp(Mathf.CeilToInt(startSpeed / unitSpeed - SPEED_LEVEL_SLACK), 0, _levels);
            int goal = Search(0, upper, 0, reachesEnd);
            if (goal >= 0) return BuildProfile(goal, request, unitSpeed, tickSeconds, 0f, 0f);
            // No plan from there: from the level below, after braking to it. A ship braking for traffic was planned at the
            // level above and could not slow in time on paper. Never down to a stop (user rule 2026-12-11: avoidance
            // never stops a ship).
            int lower = upper - 1;
            if (lower < 1) return null;
            float lowerSpeed = lower * unitSpeed;
            float brakeSeconds = Mathf.Max(0f, startSpeed - lowerSpeed) / acceleration;
            float brakeDistance = Mathf.Max(0f, startSpeed * startSpeed - lowerSpeed * lowerSpeed) / (2f * acceleration);
            int startBoundary = Mathf.CeilToInt(brakeDistance / segmentLength - SPEED_LEVEL_SLACK);
            // The rest of the way to that boundary at the lower level.
            float cruiseSeconds = Mathf.Max(0f, startBoundary * segmentLength - brakeDistance) / lowerSpeed;
            int startTick = Mathf.CeilToInt((brakeSeconds + cruiseSeconds) / tickSeconds);
            if (startBoundary >= _segmentCount || !IsFreeUntil(startBoundary, startTick)) return null;
            goal = Search(startBoundary, lower, startTick, reachesEnd);
            return goal >= 0 ? BuildProfile(goal, request, unitSpeed, tickSeconds, brakeSeconds, cruiseSeconds) : null;
        }

        // The segments the brake crosses stay free until it is done.
        private bool IsFreeUntil(int boundary, int tick)
        {
            for (int j = 0; j < boundary; j++)
            {
                foreach (Vector2Int blocked in _blocked[j])
                {
                    if (blocked.x <= tick) return false;
                }
            }
            return true;
        }

        // A segment before the goal blocked from the start for good (a standing hull).
        private bool IsWalledOff()
        {
            for (int j = 0; j < _goalBoundary; j++)
            {
                foreach (Vector2Int blocked in _blocked[j])
                {
                    if (blocked.x <= 0 && blocked.y >= ShipReservationTable.FOREVER) return true;
                }
            }
            return false;
        }

        private int Search(int startBoundary, int startLevel, int startTick, bool reachesEnd)
        {
            _nodes.Clear();
            _open.Clear();
            _closedUpper.Clear();
            _reachesEnd = reachesEnd;
            // It leaves now: never waits where it is (avoidance never stops a ship).
            _nodes.Add(new Node(startBoundary, startLevel, startTick, startTick, -1, -1));
            _open.Add(0);
            LastExpansions = 0;
            while (_open.Count > 0 && LastExpansions < MAX_EXPANSIONS)
            {
                int id = _open.Min;
                _open.Remove(id);
                Node node = _nodes[id];
                long key = Key(node.Boundary, node.Level);
                int trimmed = _closedUpper.TryGetValue(key, out int closed) ? Math.Max(node.Lower, closed + 1) : node.Lower;
                if (trimmed > node.Upper) continue;
                if (trimmed != node.Lower)
                {
                    // Trimmed by CLOSED: back into OPEN with the later start (reference search loop).
                    _nodes[id] = node.WithLower(trimmed);
                    _open.Add(id);
                    continue;
                }
                _closedUpper[key] = node.Upper;
                LastExpansions++;
                if (node.Boundary >= _goalBoundary && (!reachesEnd || node.Level == 0)) return id;
                Expand(id, node);
            }
            LastFailure = LastExpansions >= MAX_EXPANSIONS ? FAILURE_BUDGET : FAILURE_EXHAUSTED;
            return -1;
        }

        /// <summary>Why the last plan failed: "budget" (node budget hit) or "exhausted" (no safe timing). Diagnostics.</summary>
        public string LastFailure { get; private set; }

        private void Expand(int parentId, Node parent)
        {
            List<Primitive> primitives = _primitives[parent.Level];
            for (int p = 0; p < primitives.Count; p++)
            {
                Primitive primitive = primitives[p];
                if (parent.Boundary + primitive.Segments >= _segmentCount) continue;
                // Speed 0 only on arrival at the route's end: the plan slows a ship down, never stops it on the way.
                if (primitive.ToLevel == 0 && !(_reachesEnd && parent.Boundary + primitive.Segments >= _goalBoundary))
                    continue;
                ProjectInto(parentId, parent, p, primitive);
            }
        }

        // Reference applyPrimitive: start-time intervals that keep every passed segment free while it is occupied.
        private void ProjectInto(int parentId, Node parent, int primitiveIndex, Primitive primitive)
        {
            _intervals.Clear();
            _intervals.Add(new Vector2Int(parent.Lower, parent.Upper));
            for (int i = 0; i < primitive.Segments; i++)
            {
                List<Vector2Int> blocked = _blocked[parent.Boundary + i];
                int enter = primitive.Enter[i];
                int leave = primitive.Leave[i];
                _next.Clear();
                foreach (Vector2Int start in _intervals)
                {
                    int gapStart = 0;
                    for (int b = 0; b <= blocked.Count; b++)
                    {
                        int gapEnd = b < blocked.Count ? blocked[b].x - 1 : int.MaxValue / 4;
                        // Occupied [start + enter, start + leave] must lie inside [gapStart, gapEnd].
                        int lower = Math.Max(start.x, gapStart - enter);
                        int upper = Math.Min(start.y, gapEnd - leave);
                        if (lower <= upper) _next.Add(new Vector2Int(lower, upper));
                        if (b < blocked.Count) gapStart = blocked[b].y + 1;
                    }
                }
                (_intervals, _next) = (_next, _intervals);
                if (_intervals.Count == 0) return;
            }

            int end = parent.Boundary + primitive.Segments;
            foreach (Vector2Int start in _intervals)
            {
                int lower = start.x + primitive.Duration;
                int upper = start.y + primitive.Duration;
                // Ending at rest: the ship may wait on, to the end of the free gap ahead (reference: mp.v == 0).
                if (primitive.ToLevel == 0)
                {
                    int waitUntil = FreeUntil(WaitList(end), lower);
                    if (waitUntil < lower) continue;
                    upper = Math.Max(upper, waitUntil);
                }
                _nodes.Add(new Node(end, primitive.ToLevel, lower, upper, parentId, primitiveIndex));
                _open.Add(_nodes.Count - 1);
            }
        }

        private List<Vector2Int> _intervals = new List<Vector2Int>();
        private List<Vector2Int> _next = new List<Vector2Int>();

        // Last free tick of the gap containing <tick> on <segment>; -1 when <tick> is blocked.
        // The blocked list of the exact hull at a boundary (waiting there).
        private int WaitList(int boundary) => _segmentCount + Math.Min(boundary, _segmentCount - 1);

        private int FreeUntil(int list, int tick)
        {
            List<Vector2Int> blocked = _blocked[list];
            for (int b = 0; b < blocked.Count; b++)
            {
                if (tick < blocked[b].x) return blocked[b].x - 1;
                if (tick <= blocked[b].y) return -1;
            }
            return int.MaxValue / 4;
        }

        private void DropBlocksAt(int segment, int tick)
        {
            if (segment >= _blocked.Count) return;
            _blocked[segment].RemoveAll(interval => interval.x <= tick && tick <= interval.y);
        }

        // Cruise (k → k, one step, k segments), accelerate (k → k + 1) and brake (k + 1 → k), two steps over 2k + 1
        // segments. Boundary times come from constant acceleration of half a level per step.
        /// <summary>O4 band bounds: the segment length a plan uses for this route speed and acceleration.</summary>
        internal static float SegmentLength(float routeSpeed, float acceleration)
        {
            float unitSpeed = routeSpeed / SPEED_LEVELS;
            return Mathf.Max(unitSpeed * unitSpeed / (2f * Mathf.Max(acceleration, Mathf.Epsilon)), MIN_SEGMENT_LENGTH);
        }

        /// <summary>O4 band bounds: the tick a plan uses for this route speed and acceleration.</summary>
        internal static float TickSeconds(float routeSpeed, float acceleration) =>
            SegmentLength(routeSpeed, acceleration) / (routeSpeed / SPEED_LEVELS) / TICKS_PER_STEP;

        // They depend on the level count only: built once, shared with the Burst planner (O4).
        internal static List<Primitive>[] CreatePrimitives()
        {
            var primitives = new List<Primitive>[MAX_LEVELS + 1];
            for (int k = 0; k <= SPEED_LEVELS; k++)
            {
                primitives[k] = new List<Primitive>();
                if (k > 0) primitives[k].Add(Primitive.Build(k, k, k, i => (float)i / k));
                if (k < SPEED_LEVELS)
                    primitives[k].Add(Primitive.Build(k, k + 1, 2 * k + 1, i => 2f * (-k + Mathf.Sqrt(k * k + i))));
                if (k > 0)
                {
                    int from = k;
                    primitives[k].Add(Primitive.Build(from, from - 1, 2 * from - 1,
                        i => 2f * (from - Mathf.Sqrt(Mathf.Max(0f, from * from - i)))));
                }
            }
            return primitives;
        }

        private ShipSpeedProfile BuildProfile(int goal, in ShipSpeedRequest request, float unitSpeed, float tickSeconds,
            float brakeSeconds, float cruiseSeconds)
        {
            // Walk back from the goal at its earliest arrival. A parent in motion left exactly when the child's primitive
            // started; a parent at rest arrived at its earliest time and waited.
            _pathIds.Clear();
            _pathDepartures.Clear();
            int id = goal;
            int arrival = _nodes[goal].Lower;
            _pathIds.Add(goal);
            _pathDepartures.Add(arrival);
            while (_nodes[id].Parent >= 0)
            {
                Node node = _nodes[id];
                Node parent = _nodes[node.Parent];
                int departure = arrival - _primitives[parent.Level][node.Primitive].Duration;
                _pathIds.Add(node.Parent);
                _pathDepartures.Add(departure);
                arrival = parent.Level == 0 ? parent.Lower : departure;
                id = node.Parent;
            }
            _pathIds.Reverse();
            _pathDepartures.Reverse();

            Node start = _nodes[_pathIds[0]];
            ShipSpeedProfile profile;
            if (brakeSeconds + cruiseSeconds <= 0f)
            {
                profile = new ShipSpeedProfile(request.Route, request.StartDistance, start.Level * unitSpeed);
            }
            else
            {
                // Braked from the real speed to the start level, then on at it to the start boundary.
                float startSpeed = Mathf.Min(request.StartSpeed, request.RouteSpeed);
                profile = new ShipSpeedProfile(request.Route, request.StartDistance, startSpeed);
                if (brakeSeconds > 0f) profile.Add(brakeSeconds, -(startSpeed - start.Level * unitSpeed) / brakeSeconds);
                if (cruiseSeconds > 0f) profile.Add(cruiseSeconds, 0f);
                float startTime = start.Lower * tickSeconds;
                if (start.Level == 0) profile.WaitUntil(startTime);
                else if (startTime > profile.EndTime) profile.Add(startTime - profile.EndTime, 0f);
            }
            for (int i = 1; i < _pathIds.Count; i++)
            {
                Node node = _nodes[_pathIds[i]];
                Node parent = _nodes[node.Parent];
                Primitive primitive = _primitives[parent.Level][node.Primitive];
                if (parent.Level == 0) profile.WaitUntil(_pathDepartures[i - 1] * tickSeconds);
                float seconds = primitive.Duration * tickSeconds;
                profile.Add(seconds, (primitive.ToLevel - parent.Level) * unitSpeed / seconds);
            }
            return profile;
        }

        private readonly List<int> _pathIds = new List<int>();
        private readonly List<int> _pathDepartures = new List<int>();

        private int CompareNodes(int a, int b)
        {
            if (a == b) return 0;
            Node x = _nodes[a];
            Node y = _nodes[b];
            int fx = x.Lower + Heuristic(x.Boundary);
            int fy = y.Lower + Heuristic(y.Boundary);
            if (fx != fy) return fx.CompareTo(fy);
            if (x.Boundary != y.Boundary) return y.Boundary.CompareTo(x.Boundary);
            if (x.Upper != y.Upper) return y.Upper.CompareTo(x.Upper);
            return a.CompareTo(b);
        }

        // Ticks to the goal at full speed (admissible: ignores acceleration).
        private int Heuristic(int boundary) =>
            Math.Max(0, _goalBoundary - boundary) * TICKS_PER_STEP / _levels;

        private static long Key(int boundary, int level) => ((long)boundary << 8) | (uint)level;

        private readonly struct Node
        {
            public readonly int Boundary;
            public readonly int Level;
            public readonly int Lower;
            public readonly int Upper;
            public readonly int Parent;
            public readonly int Primitive;

            public Node(int boundary, int level, int lower, int upper, int parent, int primitive)
            {
                Boundary = boundary;
                Level = level;
                Lower = lower;
                Upper = upper;
                Parent = parent;
                Primitive = primitive;
            }

            public Node WithLower(int lower) => new Node(Boundary, Level, lower, Upper, Parent, Primitive);
        }

        internal readonly struct Primitive
        {
            public readonly int ToLevel;
            public readonly int Segments;
            public readonly int Duration;
            public readonly int[] Enter;
            public readonly int[] Leave;

            private Primitive(int toLevel, int segments, int duration, int[] enter, int[] leave)
            {
                ToLevel = toLevel;
                Segments = segments;
                Duration = duration;
                Enter = enter;
                Leave = leave;
            }

            // stepsAtBoundary(i): steps from the start until the hull center reaches boundary i (0..segments).
            public static Primitive Build(int fromLevel, int toLevel, int segments, Func<int, float> stepsAtBoundary)
            {
                var enter = new int[segments];
                var leave = new int[segments];
                for (int i = 0; i < segments; i++)
                {
                    enter[i] = Mathf.FloorToInt(stepsAtBoundary(i) * TICKS_PER_STEP);
                    leave[i] = Mathf.CeilToInt(stepsAtBoundary(i + 1) * TICKS_PER_STEP);
                }
                int duration = fromLevel == toLevel ? TICKS_PER_STEP : 2 * TICKS_PER_STEP;
                return new Primitive(toLevel, segments, duration, enter, leave);
            }
        }
    }
}
