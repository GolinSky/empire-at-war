using System.Collections.Generic;
using System.Buffers;
using System;

namespace EmpireAtWar.Battle.Navigation
{
    public readonly struct FormationPoint
    {
        public float X { get; }
        public float Z { get; }

        public FormationPoint(float x, float z)
        {
            X = x;
            Z = z;
        }
    }

    public static class FormationLayout
    {
        private const int HEXAGONAL_RING_SIDE_COUNT = 6;
        // A unit shares its size band (and the band's slot size) while 1.5 times its radius reaches the band's largest.
        private const float SIZE_BAND_RATIO = 1.5f;
        // Gap between neighbouring compact slots.
        private const double SLOT_EPSILON = 0.1d;
        // Equally close spots (squared distance) go to the first found: around a disc that is the one along the heading.
        private const double SLOT_TIE_TOLERANCE = 1e-6d;
        // A row wider than this many ships continues in a second line behind it.
        private const int MAX_SHIPS_PER_LINE = 6;
        // Attack-move slots keep a hull gap: slots spaced hull to hull left holding ships touching (battle
        // 2026-11-27: median neighbour gap 1.04 x combined radii). 1.5 leaves about one radius between hulls.
        public const float ROW_SLOT_CLEARANCE = 1.5f;
        // The largest hull is oversized when it is this many times the next largest (battle 2026-11-27: Viscount
        // radius 895, next 125). It flies in the deepest height layer, so it takes the point itself on the front
        // line and the other ships are laid out as if it were not there; spacing them around its footprint put
        // every line ~1,400 behind the point.
        public const float OVERSIZED_RADIUS_FACTOR = 3f;

        private static FormationPoint CalculateCenter(IReadOnlyList<FormationPoint> positions, int skipped)
        {
            if (skipped < 0) return CalculateCenter(positions);
            float x = 0f;
            float z = 0f;
            for (int i = 0; i < positions.Count; i++)
            {
                if (i == skipped) continue;
                x += positions[i].X;
                z += positions[i].Z;
            }

            int count = positions.Count - 1;
            return new FormationPoint(x / count, z / count);
        }

        public static FormationPoint CalculateCenter(IReadOnlyList<FormationPoint> positions)
        {
            if (positions == null || positions.Count == 0)
            {
                return default;
            }

            float x = 0f;
            float z = 0f;
            for (int i = 0; i < positions.Count; i++)
            {
                x += positions[i].X;
                z += positions[i].Z;
            }

            return new FormationPoint(x / positions.Count, z / positions.Count);
        }

        public static FormationPoint CalculateDestination(
            FormationPoint position,
            FormationPoint center,
            FormationPoint targetCenter)
        {
            return new FormationPoint(
                targetCenter.X + position.X - center.X,
                targetCenter.Z + position.Z - center.Z);
        }

        public static bool HasClearance(
            FormationPoint first,
            float firstRadius,
            FormationPoint second,
            float secondRadius)
        {
            if (firstRadius <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(firstRadius));
            }

            if (secondRadius <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(secondRadius));
            }

            float x = first.X - second.X;
            float z = first.Z - second.Z;
            float requiredDistance = firstRadius + secondRadius;
            return x * x + z * z >= requiredDistance * requiredDistance;
        }

        public static void CalculateDestinations(
            IReadOnlyList<FormationPoint> positions,
            FormationPoint targetCenter,
            IList<FormationPoint> destinations)
        {
            if (positions == null)
            {
                throw new ArgumentNullException(nameof(positions));
            }

            if (destinations == null)
            {
                throw new ArgumentNullException(nameof(destinations));
            }

            destinations.Clear();
            FormationPoint center = CalculateCenter(positions);
            for (int i = 0; i < positions.Count; i++)
            {
                destinations.Add(CalculateDestination(
                    positions[i],
                    center,
                    targetCenter));
            }
        }

        /// <summary>
        /// Packs the group around <paramref name="targetCenter"/>, largest hulls first, each unit at the free spot
        /// closest to the point with room for its own hull: one huge hull no longer spaces the whole group by its size.
        /// A hull of the largest size band takes the point unless <paramref name="occupiedRadius"/> keeps a disc around
        /// it free.
        /// </summary>
        public static void CalculateCompactDestinations(
            IReadOnlyList<FormationPoint> positions,
            IReadOnlyList<float> radii,
            FormationPoint targetCenter,
            IList<FormationPoint> destinations,
            float occupiedRadius = 0f) =>
            CalculateCompactDestinations(positions, radii, targetCenter, destinations, occupiedRadius,
                new List<FormationPoint>());

        internal static void CalculateCompactDestinations(
            IReadOnlyList<FormationPoint> positions,
            IReadOnlyList<float> radii,
            FormationPoint targetCenter,
            IList<FormationPoint> destinations,
            float occupiedRadius,
            List<FormationPoint> slots)
        {
            if (positions == null)
            {
                throw new ArgumentNullException(nameof(positions));
            }

            if (radii == null)
            {
                throw new ArgumentNullException(nameof(radii));
            }

            if (destinations == null)
            {
                throw new ArgumentNullException(nameof(destinations));
            }

            if (positions.Count != radii.Count)
            {
                throw new ArgumentException(
                    "Formation positions and radii must have the same count.");
            }

            destinations.Clear();
            if (positions.Count == 0)
            {
                return;
            }

            for (int i = 0; i < radii.Count; i++)
            {
                if (radii[i] <= 0f)
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(radii),
                        "Formation radii must be greater than zero.");
                }

                destinations.Add(targetCenter);
            }

            int count = positions.Count;
            FormationPoint center = CalculateCenter(positions);
            double heading = Math.Atan2(targetCenter.Z - center.Z, targetCenter.X - center.X);
            int[] order = ArrayPool<int>.Shared.Rent(count);
            float[] slotRadii = ArrayPool<float>.Shared.Rent(count);
            int[] chosen = ArrayPool<int>.Shared.Rent(count);
            Disc[] discs = ArrayPool<Disc>.Shared.Rent(count + 1);
            try
            {
                SortBySizeDescending(radii, order, count);
                // Size bands: every slot of a band is sized by the band's largest hull, so its slots are interchangeable.
                float bandRadius = 0f;
                for (int k = 0; k < count; k++)
                {
                    float radius = radii[order[k]];
                    if (k == 0 || radius * SIZE_BAND_RATIO < bandRadius)
                    {
                        bandRadius = radius;
                    }

                    slotRadii[k] = bandRadius;
                }

                PackSlots(slots, slotRadii, count, targetCenter, occupiedRadius, heading, discs);
                // A new band always has a smaller radius than the one before, so equal slot radii mark one band.
                for (int start = 0; start < count;)
                {
                    int end = start + 1;
                    while (end < count && slotRadii[end] == slotRadii[start])
                    {
                        end++;
                    }

                    AssignBand(positions, slots, order, start, end - start, destinations, chosen);
                    start = end;
                }
            }
            finally
            {
                ArrayPool<int>.Shared.Return(order);
                ArrayPool<float>.Shared.Return(slotRadii);
                ArrayPool<int>.Shared.Return(chosen);
                ArrayPool<Disc>.Shared.Return(discs);
            }
        }

        // Slot cost: with squared lengths the cheapest assignment never sends ship A to a slot that lies, seen from
        // ship B's slot, opposite to where A lies seen from B (swapping the two would be cheaper).
        private static float SquaredLength(FormationPoint from, FormationPoint to)
        {
            float x = to.X - from.X;
            float z = to.Z - from.Z;
            return x * x + z * z;
        }

        /// <summary>
        /// Attack-move rows relative to the group: the largest hull tier present forms the front row (with the next
        /// tier when only one ship has it), every smaller tier the middle row, back-row ships (artillery,
        /// anti-strikecraft) the back row. The front line stands on <paramref name="targetCenter"/>; the others line
        /// up behind it along the group heading, larger hulls first, each line spaced by its own hulls. With only one
        /// row present the ships take the compact clump. Each ship keeps its side within its line.
        /// </summary>
        public static void CalculateRowDestinations(
            IReadOnlyList<FormationPoint> positions,
            IReadOnlyList<float> radii,
            IReadOnlyList<int> hullTiers,
            IReadOnlyList<bool> isBackRow,
            FormationPoint targetCenter,
            IList<FormationPoint> destinations,
            IList<FormationRow> rows)
        {
            if (radii.Count != positions.Count || hullTiers.Count != positions.Count ||
                isBackRow.Count != positions.Count)
                throw new ArgumentException("Formation positions, radii, tiers and rows must have the same count.");

            rows.Clear();
            float oversizedRadius = NextLargest(radii) * OVERSIZED_RADIUS_FACTOR;
            // Line tiers, largest first. A lone ship of the largest tier joins the next tier in the front row
            // instead of standing alone ahead of the group.
            int frontTier = int.MinValue;
            int secondTier = int.MinValue;
            int frontCount = 0;
            for (int i = 0; i < positions.Count; i++)
            {
                if (isBackRow[i] || radii[i] > oversizedRadius) continue;
                int tier = hullTiers[i];
                if (tier > frontTier)
                {
                    secondTier = frontTier;
                    frontTier = tier;
                    frontCount = 1;
                }
                else if (tier == frontTier) frontCount++;
                else if (tier > secondTier) secondTier = tier;
            }
            int frontMinimum = frontCount == 1 && secondTier != int.MinValue ? secondTier : frontTier;
            bool[] present = new bool[3];
            int oversized = -1;
            for (int i = 0; i < positions.Count; i++)
            {
                if (radii[i] > oversizedRadius)
                {
                    oversized = i;
                    rows.Add(FormationRow.Front);
                    continue;
                }

                FormationRow row = isBackRow[i] ? FormationRow.Back
                    : hullTiers[i] >= frontMinimum ? FormationRow.Front : FormationRow.Middle;
                rows.Add(row);
                present[(int)row] = true;
            }

            int rowCount = (present[0] ? 1 : 0) + (present[1] ? 1 : 0) + (present[2] ? 1 : 0);
            if (rowCount <= 1)
            {
                CalculateSpacedClump(positions, radii, oversized, targetCenter, destinations);
                return;
            }

            destinations.Clear();
            // The oversized hull keeps the point (its default) and is left out of the heading and the lines.
            for (int i = 0; i < positions.Count; i++) destinations.Add(targetCenter);
            FormationPoint center = CalculateCenter(positions, oversized);
            double heading = Math.Atan2(targetCenter.Z - center.Z, targetCenter.X - center.X);
            float forwardX = (float)Math.Cos(heading);
            float forwardZ = (float)Math.Sin(heading);
            // Right of the heading.
            float rightX = forwardZ;
            float rightZ = -forwardX;

            List<List<int>> lines = new List<List<int>>();
            List<int> members = new List<int>();
            for (int row = 0; row < present.Length; row++)
            {
                if (!present[row]) continue;
                members.Clear();
                for (int i = 0; i < positions.Count; i++)
                    if ((int)rows[i] == row && radii[i] <= oversizedRadius) members.Add(i);
                if (members.Count == 0) continue;

                // Larger hulls take the row's first lines; within a tier, the ships farthest along the heading.
                members.Sort((a, b) =>
                {
                    int byTier = hullTiers[b].CompareTo(hullTiers[a]);
                    return byTier != 0 ? byTier : Project(positions[b], center, forwardX, forwardZ)
                        .CompareTo(Project(positions[a], center, forwardX, forwardZ));
                });
                for (int start = 0; start < members.Count; start += MAX_SHIPS_PER_LINE)
                {
                    List<int> line = members.GetRange(start, Math.Min(MAX_SHIPS_PER_LINE, members.Count - start));
                    line.Sort((a, b) => Project(positions[a], center, rightX, rightZ)
                        .CompareTo(Project(positions[b], center, rightX, rightZ)));
                    lines.Add(line);
                }
            }

            // Neighbours in a line keep a hull gap sized by their own two hulls, not the line's largest.
            float[] laterals = new float[positions.Count];
            foreach (List<int> ships in lines)
            {
                float offset = 0f;
                for (int slot = 0; slot < ships.Count; slot++)
                {
                    if (slot > 0) offset += SlotGap(radii[ships[slot - 1]], radii[ships[slot]]);
                    laterals[ships[slot]] = offset;
                }
                float middle = offset * 0.5f;
                foreach (int ship in ships) laterals[ship] -= middle;
            }

            // The front line stands on the point. Each line behind stands just far enough back that every hull in it
            // clears, with a gap, every hull ahead of it (circle clearance, so ships off to the side need no room),
            // and never ahead of the line in front.
            float[] lineDepths = new float[lines.Count];
            for (int line = 1; line < lines.Count; line++)
            {
                float depth = lineDepths[line - 1];
                foreach (int ship in lines[line])
                for (int earlier = 0; earlier < line; earlier++)
                foreach (int other in lines[earlier])
                {
                    float clearance = SlotGap(radii[ship], radii[other]);
                    float sideways = Math.Abs(laterals[ship] - laterals[other]);
                    if (sideways >= clearance) continue;
                    float back = (float)Math.Sqrt(clearance * clearance - sideways * sideways);
                    depth = Math.Min(depth, lineDepths[earlier] - back);
                }
                lineDepths[line] = depth;
            }

            for (int line = 0; line < lines.Count; line++)
            foreach (int ship in lines[line])
                destinations[ship] = new FormationPoint(
                    targetCenter.X + forwardX * lineDepths[line] + rightX * laterals[ship],
                    targetCenter.Z + forwardZ * lineDepths[line] + rightZ * laterals[ship]);
        }

        /// <summary>
        /// Center distance two attack-move slots keep: both hulls plus a gap sized by the smaller one, so a huge hull
        /// keeps its footprint without pushing neighbours back by a margin of its own size.
        /// </summary>
        public static float SlotGap(float radiusA, float radiusB) =>
            radiusA + radiusB + Math.Min(radiusA, radiusB) * 2f * (ROW_SLOT_CLEARANCE - 1f);

        // One row: the compact clump with a hull gap; an oversized hull takes the point and is left out of it.
        private static void CalculateSpacedClump(IReadOnlyList<FormationPoint> positions, IReadOnlyList<float> radii,
            int oversized, FormationPoint targetCenter, IList<FormationPoint> destinations)
        {
            List<FormationPoint> others = new List<FormationPoint>();
            List<float> spaced = new List<float>();
            for (int i = 0; i < positions.Count; i++)
            {
                if (i == oversized) continue;
                others.Add(positions[i]);
                spaced.Add(radii[i] * ROW_SLOT_CLEARANCE);
            }

            List<FormationPoint> clump = new List<FormationPoint>();
            CalculateCompactDestinations(others, spaced, targetCenter, clump);
            destinations.Clear();
            int next = 0;
            for (int i = 0; i < positions.Count; i++)
                destinations.Add(i == oversized ? targetCenter : clump[next++]);
        }

        // The second largest value; infinity with fewer than two, so a lone ship is never oversized.
        private static float NextLargest(IReadOnlyList<float> values)
        {
            float largest = float.NegativeInfinity;
            float next = float.NegativeInfinity;
            for (int i = 0; i < values.Count; i++)
            {
                if (values[i] > largest)
                {
                    next = largest;
                    largest = values[i];
                }
                else if (values[i] > next) next = values[i];
            }

            return values.Count < 2 ? float.PositiveInfinity : next;
        }

        private static float Project(FormationPoint point, FormationPoint origin, float axisX, float axisZ) =>
            (point.X - origin.X) * axisX + (point.Z - origin.Z) * axisZ;

        public static FormationPoint CalculateGridDestination(
            int index,
            int count,
            FormationPoint targetCenter,
            float spacing)
        {
            if (index < 0 || index >= count || count <= 0)
            {
                return targetCenter;
            }

            int columns = (int)Math.Ceiling(Math.Sqrt(count));
            int rows = (count + columns - 1) / columns;
            int row = index / columns;
            int rowStart = row * columns;
            int itemsInRow = Math.Min(columns, count - rowStart);
            int column = index - rowStart;

            float xOffset = (column - (itemsInRow - 1) * 0.5f) * spacing;
            float zOffset = (row - (rows - 1) * 0.5f) * spacing;
            return new FormationPoint(
                targetCenter.X + xOffset,
                targetCenter.Z + zOffset);
        }

        // Largest radius first; equal radii keep their index order.
        private static void SortBySizeDescending(IReadOnlyList<float> radii, int[] order, int count)
        {
            for (int unit = 0; unit < count; unit++)
            {
                int k = unit;
                while (k > 0 && radii[order[k - 1]] < radii[unit])
                {
                    order[k] = order[k - 1];
                    k--;
                }

                order[k] = unit;
            }
        }

        // Greedy disc packing, one slot per entry of slotRadii in that order: each slot takes the free spot closest to
        // the point among the spots touching one placed disc (six around it, heading first) or two at once.
        private static void PackSlots(
            List<FormationPoint> slots,
            float[] slotRadii,
            int count,
            FormationPoint targetCenter,
            float occupiedRadius,
            double heading,
            Disc[] discs)
        {
            slots.Clear();
            int placed = 0;
            if (occupiedRadius > 0f)
            {
                discs[placed++] = new Disc(targetCenter.X, targetCenter.Z, occupiedRadius);
            }

            for (int k = 0; k < count; k++)
            {
                double radius = slotRadii[k];
                double bestX = targetCenter.X;
                double bestZ = targetCenter.Z;
                if (placed > 0)
                {
                    double bestScore = double.PositiveInfinity;
                    for (int a = 0; a < placed; a++)
                    {
                        double reach = discs[a].Radius + radius + SLOT_EPSILON;
                        for (int side = 0; side < HEXAGONAL_RING_SIDE_COUNT; side++)
                        {
                            double angle = heading + side * Math.PI * 2d / HEXAGONAL_RING_SIDE_COUNT;
                            ConsiderSlot(discs[a].X + Math.Cos(angle) * reach, discs[a].Z + Math.Sin(angle) * reach,
                                radius, discs, placed, targetCenter, ref bestScore, ref bestX, ref bestZ);
                        }
                    }

                    for (int a = 0; a < placed; a++)
                    {
                        double reachA = discs[a].Radius + radius + SLOT_EPSILON;
                        for (int b = a + 1; b < placed; b++)
                        {
                            double reachB = discs[b].Radius + radius + SLOT_EPSILON;
                            double dx = discs[b].X - discs[a].X;
                            double dz = discs[b].Z - discs[a].Z;
                            double distance = Math.Sqrt(dx * dx + dz * dz);
                            // Too far apart to touch both, or one circle inside the other.
                            if (distance < 1e-6d || distance > reachA + reachB ||
                                distance < Math.Abs(reachA - reachB))
                            {
                                continue;
                            }

                            double along = (reachA * reachA - reachB * reachB + distance * distance) / (2d * distance);
                            double squaredHeight = reachA * reachA - along * along;
                            if (squaredHeight < 0d)
                            {
                                continue;
                            }

                            double height = Math.Sqrt(squaredHeight);
                            double unitX = dx / distance;
                            double unitZ = dz / distance;
                            double baseX = discs[a].X + unitX * along;
                            double baseZ = discs[a].Z + unitZ * along;
                            ConsiderSlot(baseX - unitZ * height, baseZ + unitX * height,
                                radius, discs, placed, targetCenter, ref bestScore, ref bestX, ref bestZ);
                            ConsiderSlot(baseX + unitZ * height, baseZ - unitX * height,
                                radius, discs, placed, targetCenter, ref bestScore, ref bestX, ref bestZ);
                        }
                    }
                }

                discs[placed++] = new Disc(bestX, bestZ, radius);
                slots.Add(new FormationPoint((float)bestX, (float)bestZ));
            }
        }

        // Distance first: most spots are farther than the best so far, and the overlap test walks every placed disc.
        private static void ConsiderSlot(
            double x,
            double z,
            double radius,
            Disc[] discs,
            int placed,
            FormationPoint targetCenter,
            ref double bestScore,
            ref double bestX,
            ref double bestZ)
        {
            double toPointX = x - targetCenter.X;
            double toPointZ = z - targetCenter.Z;
            double score = toPointX * toPointX + toPointZ * toPointZ;
            if (score >= bestScore - SLOT_TIE_TOLERANCE)
            {
                return;
            }

            for (int i = 0; i < placed; i++)
            {
                double dx = x - discs[i].X;
                double dz = z - discs[i].Z;
                double clearance = discs[i].Radius + radius;
                if (dx * dx + dz * dz < clearance * clearance)
                {
                    return;
                }
            }

            bestScore = score;
            bestX = x;
            bestZ = z;
        }

        // Inside one size band, by minimum total squared distance (Hungarian; CAPT, Turpin et al. 2014): ships keep
        // their order, so none gets a slot ahead of the mate flying ahead of it. Plain distance cannot tell who goes in
        // front when a group flies one way (every assignment adds up to the same length within a unit): the rear ship
        // got the front slot and flew through its mate (battle 2026-12-15 10:41).
        private static void AssignBand(
            IReadOnlyList<FormationPoint> positions,
            List<FormationPoint> slots,
            int[] order,
            int start,
            int count,
            IList<FormationPoint> destinations,
            int[] chosen)
        {
            if (count == 1)
            {
                destinations[order[start]] = slots[start];
                return;
            }

            MinimumCostAssignment.Solve(count, count,
                (row, column) => SquaredLength(positions[order[start + row]], slots[start + column]), chosen);
            for (int row = 0; row < count; row++)
            {
                destinations[order[start + row]] = slots[start + chosen[row]];
            }
        }

        private readonly struct Disc
        {
            public double X { get; }
            public double Z { get; }
            public double Radius { get; }

            public Disc(double x, double z, double radius)
            {
                X = x;
                Z = z;
                Radius = radius;
            }
        }
    }
}
