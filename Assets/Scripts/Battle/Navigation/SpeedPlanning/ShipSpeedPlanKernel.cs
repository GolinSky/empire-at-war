using System.Collections.Generic;
using Unity.Collections;
using Unity.Mathematics;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// O4 (plan Ship_Speed_Planning_SIPP): <see cref="ShipSpeedPlanner.Plan"/> with
    /// <see cref="ShipReservationTable.BuildBlocked"/> over native arrays, for <see cref="ShipSpeedPlanJob"/>. A line-by-line
    /// port: same constants, same operation order, same tie-breaks (OPEN is a heap ordered as the managed SortedSet, node
    /// ids are insertion indices), so the plans equal the managed ones (<c>ShipSpeedPlanJobTests</c>). Blocked intervals are
    /// collected raw and sort-merged, which yields the managed table's merged lists.
    /// </summary>
    internal struct ShipSpeedPlanKernel
    {
        private const int LEVELS = ShipSpeedPlanner.SPEED_LEVELS;
        private const int TICKS_PER_STEP = ShipSpeedPlanner.TICKS_PER_STEP;
        private const int SAMPLE_TICKS = ShipReservationTable.SAMPLE_TICKS;
        private const int FOREVER = ShipReservationTable.FOREVER;
        private const int OPEN_END = int.MaxValue / 4;

        // Shared, read-only.
        public NativeArray<ShipRoutePiece> RoutePieces;
        public NativeArray<float> RouteStarts;
        public NativeArray<ShipPlanRoute> Routes;
        public NativeArray<ShipSpeedProfilePiece> ProfilePieces;
        public NativeArray<ShipPlanReservation> Reservations;
        public NativeArray<ShipPlanPrimitive> Primitives;
        // Per level: (first primitive, count).
        public NativeArray<int2> PrimitiveLevels;
        public NativeArray<int> Enter;
        public NativeArray<int> Leave;

        // Scratch, one set per worker.
        public NativeList<ShipPlanBox> Segments;
        public NativeList<int3> Raw;
        public NativeList<int2> Intervals;
        public NativeList<int2> Lists;
        public NativeList<Node> Nodes;
        public NativeList<int> Open;
        public NativeHashMap<long, int> Closed;
        public NativeList<int2> Current;
        public NativeList<int2> Next;
        public NativeList<int> PathIds;
        public NativeList<int> PathDepartures;

        // Outputs of the last Plan.
        public NativeList<float2> Pieces;
        public NativeList<int2> Blockers;
        public int Failure;
        public int Expansions;
        public bool SawTraffic;

        private int _goalBoundary;
        private int _segmentCount;
        private bool _reachesEnd;
        private float _endTime;

        /// <summary>Same as <see cref="ShipSpeedPlanner.Plan"/>: with the tracking margin first, then without.</summary>
        public bool Plan(in ShipPlanRequest request, out float startSpeed)
        {
            Failure = ShipPlanResult.FAILURE_NONE;
            bool found = PlanWithMargin(request, request.Margin, out startSpeed);
            if (found || request.Margin <= 0f) return found;
            return PlanWithMargin(request, 0f, out startSpeed);
        }

        private bool PlanWithMargin(in ShipPlanRequest request, float margin, out float profileStartSpeed)
        {
            profileStartSpeed = 0f;
            float acceleration = math.max(request.Acceleration, float.Epsilon);
            float unitSpeed = request.RouteSpeed / LEVELS;
            float segmentLength = math.max(unitSpeed * unitSpeed / (2f * acceleration),
                ShipSpeedPlanner.MIN_SEGMENT_LENGTH);
            float stepSeconds = segmentLength / unitSpeed;
            float tickSeconds = stepSeconds / TICKS_PER_STEP;
            ShipPlanRoute route = Routes[request.Route];
            float remaining = math.max(0f, route.Length - request.StartDistance);
            float windowDistance = request.RouteSpeed * request.WindowSeconds;
            bool reachesEnd = remaining <= windowDistance;
            _goalBoundary = math.clamp(CeilToInt(math.min(remaining, windowDistance) / segmentLength), 1,
                ShipSpeedPlanner.MAX_SEGMENTS);
            int horizonTicks = CeilToInt(request.WindowSeconds / tickSeconds);
            _segmentCount = _goalBoundary + 2 * LEVELS + 1;
            BuildBlocked(request, route, segmentLength, request.HalfLength + margin, request.HalfWidth + margin,
                tickSeconds, horizonTicks);
            SawTraffic = HasTraffic();
            // As ShipSpeedPlanner: a standing hull before the goal fails the plan at once.
            if (IsWalledOff())
            {
                Expansions = 0;
                Failure = ShipPlanResult.FAILURE_EXHAUSTED;
                return false;
            }

            float startSpeed = math.min(request.StartSpeed, request.RouteSpeed);
            int upper = math.clamp(CeilToInt(startSpeed / unitSpeed - ShipSpeedPlanner.SPEED_LEVEL_SLACK), 0, LEVELS);
            int goal = Search(0, upper, 0, reachesEnd);
            if (goal >= 0)
            {
                BuildProfile(goal, request, unitSpeed, tickSeconds, 0f, 0f, out profileStartSpeed);
                return true;
            }
            // Never brakes to a stop (avoidance never stops a ship).
            int lower = upper - 1;
            if (lower < 1) return false;
            float lowerSpeed = lower * unitSpeed;
            float brakeSeconds = math.max(0f, startSpeed - lowerSpeed) / acceleration;
            float brakeDistance = math.max(0f, startSpeed * startSpeed - lowerSpeed * lowerSpeed) / (2f * acceleration);
            int startBoundary = CeilToInt(brakeDistance / segmentLength - ShipSpeedPlanner.SPEED_LEVEL_SLACK);
            float cruiseSeconds = math.max(0f, startBoundary * segmentLength - brakeDistance) / lowerSpeed;
            int startTick = CeilToInt((brakeSeconds + cruiseSeconds) / tickSeconds);
            if (startBoundary >= _segmentCount || !IsFreeUntil(startBoundary, startTick)) return false;
            goal = Search(startBoundary, lower, startTick, reachesEnd);
            if (goal < 0) return false;
            BuildProfile(goal, request, unitSpeed, tickSeconds, brakeSeconds, cruiseSeconds, out profileStartSpeed);
            return true;
        }

        // ShipReservationTable.BuildBlocked: raw intervals per list, then sorted and merged; the drop of blocks covering
        // tick 0 on the start segment and the start wait list (ShipSpeedPlanner.DropBlocksAt) is applied while merging.
        private void BuildBlocked(in ShipPlanRequest request, in ShipPlanRoute route, float segmentLength,
            float ownHalfLength, float ownHalfWidth, float tickSeconds, int horizonTicks)
        {
            Blockers.Clear();
            Segments.Clear();
            Raw.Clear();
            int piece = 0;
            var min = new float2(float.MaxValue, float.MaxValue);
            var max = new float2(float.MinValue, float.MinValue);
            for (int j = 0; j < _segmentCount; j++)
            {
                float middle = math.min(request.StartDistance + (j + 0.5f) * segmentLength, route.Length);
                float2 point = ShipPlanGeometry.Evaluate(RoutePieces, RouteStarts, route, middle, ref piece,
                    out float2 tangent);
                var box = new ShipPlanBox(point, ShipPlanGeometry.Direction(tangent),
                    ownHalfLength + 0.5f * segmentLength, ownHalfWidth);
                Segments.Add(box);
                min = math.min(min, box.Center);
                max = math.max(max, box.Center);
            }
            float reach = ownHalfLength + segmentLength + ownHalfWidth;
            min -= new float2(reach, reach);
            max += new float2(reach, reach);
            piece = 0;
            for (int b = 0; b < _segmentCount; b++)
            {
                float2 point = ShipPlanGeometry.Evaluate(RoutePieces, RouteStarts, route,
                    math.min(request.StartDistance + b * segmentLength, route.Length), ref piece, out float2 tangent);
                Segments.Add(new ShipPlanBox(point, ShipPlanGeometry.Direction(tangent), ownHalfLength, ownHalfWidth));
            }

            for (int r = 0; r < Reservations.Length; r++)
            {
                ShipPlanReservation reservation = Reservations[r];
                if (reservation.Owner == request.Owner) continue;
                if (request.Order != 0 && reservation.Order == request.Order) continue;
                if (!(request.SpanBottom < reservation.SpanTop && reservation.SpanBottom < request.SpanTop)) continue;
                if (ShipPlanBox.Overlaps(request.HullNow, reservation.Box)) continue;
                if (!reservation.IsMoving)
                {
                    if (!IsNear(reservation.Box, min, max)) continue;
                    bool blocks = false;
                    for (int j = 0; j < Segments.Length; j++)
                    {
                        if (!ShipPlanBox.Overlaps(Segments[j], reservation.Box)) continue;
                        Raw.Add(new int3(j, 0, FOREVER));
                        blocks = true;
                    }
                    if (blocks) Blockers.Add(new int2(reservation.Owner, 1));
                    continue;
                }
                if (AddMoving(reservation, min, max, tickSeconds, horizonTicks, out bool forGood))
                    Blockers.Add(new int2(reservation.Owner, forGood ? 1 : 0));
            }
            Merge();
        }

        private bool AddMoving(in ShipPlanReservation reservation, float2 min, float2 max, float tickSeconds,
            int horizonTicks, out bool forGood)
        {
            bool blocks = false;
            forGood = false;
            ShipPlanRoute route = Routes[reservation.Route];
            for (int tick = 0; tick <= horizonTicks; tick += SAMPLE_TICKS)
            {
                float time = tick * tickSeconds + reservation.Age;
                ShipPlanGeometry.EvaluateProfile(ProfilePieces, reservation, route.Length, time, out _, out float speed);
                float sweep = 0.5f * SAMPLE_TICKS * tickSeconds * speed;
                ShipPlanBox hull = HullAt(reservation, route, time, reservation.HalfLength + sweep, reservation.HalfWidth);
                if (!IsNear(hull, min, max)) continue;
                int from = math.max(0, tick - SAMPLE_TICKS / 2);
                bool staysForGood = tick + SAMPLE_TICKS > horizonTicks && speed <= ShipReservationTable.STOPPED_SPEED;
                int to = staysForGood ? FOREVER : tick + SAMPLE_TICKS / 2;
                for (int j = 0; j < Segments.Length; j++)
                {
                    if (!ShipPlanBox.Overlaps(Segments[j], hull)) continue;
                    Raw.Add(new int3(j, from, to));
                    blocks = true;
                    forGood |= staysForGood;
                }
            }
            return blocks;
        }

        private ShipPlanBox HullAt(in ShipPlanReservation reservation, in ShipPlanRoute route, float time,
            float halfLength, float halfWidth)
        {
            ShipPlanGeometry.EvaluateProfile(ProfilePieces, reservation, route.Length, time, out float distance, out _);
            int piece = 0;
            float2 point = ShipPlanGeometry.Evaluate(RoutePieces, RouteStarts, route, distance, ref piece,
                out float2 tangent);
            return new ShipPlanBox(point, ShipPlanGeometry.Direction(tangent), halfLength, halfWidth);
        }

        // Sorted by list, then start: touching or overlapping intervals of one list merge.
        private void Merge()
        {
            Raw.Sort(new RawOrder());
            Intervals.Clear();
            Lists.Clear();
            int lists = 2 * _segmentCount;
            for (int l = 0; l < lists; l++) Lists.Add(int2.zero);
            int i = 0;
            while (i < Raw.Length)
            {
                int list = Raw[i].x;
                int first = Intervals.Length;
                int2 current = Raw[i].yz;
                for (i++; i < Raw.Length && Raw[i].x == list; i++)
                {
                    int3 next = Raw[i];
                    if (next.y <= current.y + 1)
                    {
                        current.y = math.max(current.y, next.z);
                        continue;
                    }
                    Emit(list, current);
                    current = next.yz;
                }
                Emit(list, current);
                Lists[list] = new int2(first, Intervals.Length - first);
            }
        }

        private void Emit(int list, int2 interval)
        {
            // Blocks covering now on the start segment and the start wait list cannot be planned around.
            bool isStart = list == 0 || list == _segmentCount;
            if (isStart && interval.x <= 0 && 0 <= interval.y) return;
            Intervals.Add(interval);
        }

        private bool HasTraffic()
        {
            for (int j = 0; j < _segmentCount; j++)
            {
                if (Lists[j].y > 0) return true;
            }
            return false;
        }

        private bool IsWalledOff()
        {
            for (int j = 0; j < _goalBoundary; j++)
            {
                int2 list = Lists[j];
                for (int b = 0; b < list.y; b++)
                {
                    int2 blocked = Intervals[list.x + b];
                    if (blocked.x <= 0 && blocked.y >= FOREVER) return true;
                }
            }
            return false;
        }

        private bool IsFreeUntil(int boundary, int tick)
        {
            for (int j = 0; j < boundary; j++)
            {
                int2 list = Lists[j];
                for (int b = 0; b < list.y; b++)
                {
                    if (Intervals[list.x + b].x <= tick) return false;
                }
            }
            return true;
        }

        private int Search(int startBoundary, int startLevel, int startTick, bool reachesEnd)
        {
            Nodes.Clear();
            Open.Clear();
            Closed.Clear();
            _reachesEnd = reachesEnd;
            // It leaves now: never waits where it is.
            Nodes.Add(new Node(startBoundary, startLevel, startTick, startTick, -1, -1));
            Push(0);
            Expansions = 0;
            while (Open.Length > 0 && Expansions < ShipSpeedPlanner.MAX_EXPANSIONS)
            {
                int id = Pop();
                Node node = Nodes[id];
                long key = Key(node.Boundary, node.Level);
                int trimmed = Closed.TryGetValue(key, out int closed) ? math.max(node.Lower, closed + 1) : node.Lower;
                if (trimmed > node.Upper) continue;
                if (trimmed != node.Lower)
                {
                    Nodes[id] = node.WithLower(trimmed);
                    Push(id);
                    continue;
                }
                Closed[key] = node.Upper;
                Expansions++;
                if (node.Boundary >= _goalBoundary && (!reachesEnd || node.Level == 0)) return id;
                Expand(id, node);
            }
            Failure = Expansions >= ShipSpeedPlanner.MAX_EXPANSIONS
                ? ShipPlanResult.FAILURE_BUDGET
                : ShipPlanResult.FAILURE_EXHAUSTED;
            return -1;
        }

        private void Expand(int parentId, in Node parent)
        {
            int2 level = PrimitiveLevels[parent.Level];
            for (int p = 0; p < level.y; p++)
            {
                ShipPlanPrimitive primitive = Primitives[level.x + p];
                if (parent.Boundary + primitive.Segments >= _segmentCount) continue;
                // Speed 0 only on arrival at the route's end.
                if (primitive.ToLevel == 0 && !(_reachesEnd && parent.Boundary + primitive.Segments >= _goalBoundary))
                    continue;
                ProjectInto(parentId, parent, p, primitive);
            }
        }

        private void ProjectInto(int parentId, in Node parent, int primitiveIndex, in ShipPlanPrimitive primitive)
        {
            Current.Clear();
            Current.Add(new int2(parent.Lower, parent.Upper));
            for (int i = 0; i < primitive.Segments; i++)
            {
                int2 list = Lists[parent.Boundary + i];
                int enter = Enter[primitive.First + i];
                int leave = Leave[primitive.First + i];
                Next.Clear();
                for (int s = 0; s < Current.Length; s++)
                {
                    int2 start = Current[s];
                    int gapStart = 0;
                    for (int b = 0; b <= list.y; b++)
                    {
                        int gapEnd = b < list.y ? Intervals[list.x + b].x - 1 : OPEN_END;
                        int lower = math.max(start.x, gapStart - enter);
                        int upper = math.min(start.y, gapEnd - leave);
                        if (lower <= upper) Next.Add(new int2(lower, upper));
                        if (b < list.y) gapStart = Intervals[list.x + b].y + 1;
                    }
                }
                NativeList<int2> swap = Current;
                Current = Next;
                Next = swap;
                if (Current.Length == 0) return;
            }

            int end = parent.Boundary + primitive.Segments;
            for (int s = 0; s < Current.Length; s++)
            {
                int2 start = Current[s];
                int lower = start.x + primitive.Duration;
                int upper = start.y + primitive.Duration;
                if (primitive.ToLevel == 0)
                {
                    int waitUntil = FreeUntil(WaitList(end), lower);
                    if (waitUntil < lower) continue;
                    upper = math.max(upper, waitUntil);
                }
                Nodes.Add(new Node(end, primitive.ToLevel, lower, upper, parentId, primitiveIndex));
                Push(Nodes.Length - 1);
            }
        }

        private int WaitList(int boundary) => _segmentCount + math.min(boundary, _segmentCount - 1);

        private int FreeUntil(int listIndex, int tick)
        {
            int2 list = Lists[listIndex];
            for (int b = 0; b < list.y; b++)
            {
                int2 blocked = Intervals[list.x + b];
                if (tick < blocked.x) return blocked.x - 1;
                if (tick <= blocked.y) return -1;
            }
            return OPEN_END;
        }

        private void BuildProfile(int goal, in ShipPlanRequest request, float unitSpeed, float tickSeconds,
            float brakeSeconds, float cruiseSeconds, out float startSpeed)
        {
            PathIds.Clear();
            PathDepartures.Clear();
            int id = goal;
            int arrival = Nodes[goal].Lower;
            PathIds.Add(goal);
            PathDepartures.Add(arrival);
            while (Nodes[id].Parent >= 0)
            {
                Node node = Nodes[id];
                Node parent = Nodes[node.Parent];
                int departure = arrival - Primitive(parent.Level, node.Primitive).Duration;
                PathIds.Add(node.Parent);
                PathDepartures.Add(departure);
                arrival = parent.Level == 0 ? parent.Lower : departure;
                id = node.Parent;
            }
            Reverse(PathIds);
            Reverse(PathDepartures);

            Pieces.Clear();
            _endTime = 0f;
            Node start = Nodes[PathIds[0]];
            if (brakeSeconds + cruiseSeconds <= 0f)
            {
                startSpeed = start.Level * unitSpeed;
            }
            else
            {
                startSpeed = math.min(request.StartSpeed, request.RouteSpeed);
                if (brakeSeconds > 0f) Add(brakeSeconds, -(startSpeed - start.Level * unitSpeed) / brakeSeconds);
                if (cruiseSeconds > 0f) Add(cruiseSeconds, 0f);
                float startTime = start.Lower * tickSeconds;
                if (start.Level == 0) WaitUntil(startTime);
                else if (startTime > _endTime) Add(startTime - _endTime, 0f);
            }
            for (int i = 1; i < PathIds.Length; i++)
            {
                Node node = Nodes[PathIds[i]];
                Node parent = Nodes[node.Parent];
                ShipPlanPrimitive primitive = Primitive(parent.Level, node.Primitive);
                if (parent.Level == 0) WaitUntil(PathDepartures[i - 1] * tickSeconds);
                float seconds = primitive.Duration * tickSeconds;
                Add(seconds, (primitive.ToLevel - parent.Level) * unitSpeed / seconds);
            }
        }

        // ShipSpeedProfile.Add / WaitUntil, keeping only (duration, acceleration) and the end time.
        private void Add(float duration, float acceleration)
        {
            Pieces.Add(new float2(duration, acceleration));
            _endTime = _endTime + duration;
        }

        private void WaitUntil(float time)
        {
            if (time > _endTime) Add(time - _endTime, 0f);
        }

        private ShipPlanPrimitive Primitive(int level, int index) => Primitives[PrimitiveLevels[level].x + index];

        // ShipSpeedPlanner.CompareNodes: f = lower + h, then the further boundary, the later upper, the older node.
        private int Compare(int a, int b)
        {
            if (a == b) return 0;
            Node x = Nodes[a];
            Node y = Nodes[b];
            int fx = x.Lower + Heuristic(x.Boundary);
            int fy = y.Lower + Heuristic(y.Boundary);
            if (fx != fy) return fx.CompareTo(fy);
            if (x.Boundary != y.Boundary) return y.Boundary.CompareTo(x.Boundary);
            if (x.Upper != y.Upper) return y.Upper.CompareTo(x.Upper);
            return a.CompareTo(b);
        }

        private int Heuristic(int boundary) => math.max(0, _goalBoundary - boundary) * TICKS_PER_STEP / LEVELS;

        private void Push(int id)
        {
            Open.Add(id);
            int child = Open.Length - 1;
            while (child > 0)
            {
                int parent = (child - 1) / 2;
                if (Compare(Open[child], Open[parent]) >= 0) break;
                Swap(Open, child, parent);
                child = parent;
            }
        }

        private int Pop()
        {
            int top = Open[0];
            int last = Open.Length - 1;
            Open[0] = Open[last];
            Open.RemoveAt(last);
            int parent = 0;
            while (true)
            {
                int left = 2 * parent + 1;
                if (left >= Open.Length) break;
                int right = left + 1;
                int smallest = right < Open.Length && Compare(Open[right], Open[left]) < 0 ? right : left;
                if (Compare(Open[smallest], Open[parent]) >= 0) break;
                Swap(Open, smallest, parent);
                parent = smallest;
            }
            return top;
        }

        private static bool IsNear(in ShipPlanBox box, float2 min, float2 max)
        {
            float radius = box.BoundingRadius;
            return box.Center.x + radius >= min.x && box.Center.x - radius <= max.x &&
                box.Center.y + radius >= min.y && box.Center.y - radius <= max.y;
        }

        private static void Reverse(NativeList<int> list)
        {
            for (int i = 0, j = list.Length - 1; i < j; i++, j--) Swap(list, i, j);
        }

        private static void Swap(NativeList<int> list, int a, int b)
        {
            int value = list[a];
            list[a] = list[b];
            list[b] = value;
        }

        // Mathf.CeilToInt.
        private static int CeilToInt(float value) => (int)math.ceil(value);

        private static long Key(int boundary, int level) => ((long)boundary << 8) | (uint)level;


        internal readonly struct Node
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

        private struct RawOrder : IComparer<int3>
        {
            public int Compare(int3 a, int3 b)
            {
                if (a.x != b.x) return a.x.CompareTo(b.x);
                if (a.y != b.y) return a.y.CompareTo(b.y);
                return a.z.CompareTo(b.z);
            }
        }
    }
}
