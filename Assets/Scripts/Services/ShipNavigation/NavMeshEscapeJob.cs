using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace EmpireAtWar.Services.ShipNavigation
{
    [BurstCompile]
    internal struct NavMeshEscapeJob : IJob
    {
        public float2 Origin;
        // Unit bow direction, or zero when the heading does not matter (spawn checks).
        public float2 Heading;
        // An exit costs its distance plus TurnRadius × the turn onto it: a slightly farther exit ahead beats one
        // behind the bow, which made a ship nosed into an obstacle's clearance pivot 180° (battle 2026-12-01).
        public float TurnRadius;
        public float Clearance;
        [ReadOnly] public NativeArray<float3> Obstacles;
        [ReadOnly] public NativeArray<float2> Positions;
        [ReadOnly] public NativeArray<int> Triangles;
        [ReadOnly] public NativeArray<int> Regions;
        public NativeReference<NavMeshLocator.Result> Location;
        private double _best;
        private int _bestRegionSize;
        private NavMeshLocator.Result _result;

        public void Execute()
        {
            _best = double.PositiveInfinity;
            _bestRegionSize = 0;
            _result = new NavMeshLocator.Result { Triangle = -1, Point = Origin };
            int maxRegion = 0;
            for (int id = 0; id < Regions.Length; id++) maxRegion = math.max(maxRegion, Regions[id]);
            // A local, not a field: the job safety system rejects unassigned container fields at schedule time.
            var regionSizes = new NativeArray<int>(maxRegion + 1, Allocator.Temp);
            for (int id = 0; id < Regions.Length; id++) regionSizes[Regions[id]]++;
            var tangents = new NativeList<double2>(Allocator.Temp);
            for (int i = 0; i < Obstacles.Length; i++)
            {
                float3 disk = Obstacles[i];
                double radius = disk.z + Clearance;
                double2 offset = (double2)Origin - disk.xy;
                if (math.lengthsq(offset) < radius * radius && math.any(offset != 0d))
                    tangents.Add(new double2(-offset.y, offset.x));
            }

            for (int id = 0; id < Regions.Length; id++)
            {
                if (Regions[id] == 0) continue;
                int first = 3 * id;
                float2 a = Positions[Triangles[first]];
                float2 b = Positions[Triangles[first + 1]];
                float2 c = Positions[Triangles[first + 2]];
                var triangle = new NavMeshTriangle(a, b, c);
                double2 closest = triangle.ClosestPoint(Origin);
                if (math.distance((double2)Origin, closest) > _best + Clearance) continue;
                Consider(id, triangle.RoundInside(closest), regionSizes);
                Consider(id, a, regionSizes);
                Consider(id, b, regionSizes);
                Consider(id, c, regionSizes);

                // An embedded disk permits the outward half-plane from the origin.
                // With overlapping disks the only legal directions can lie on its boundary.
                for (int i = 0; i < tangents.Length; i++)
                {
                    double2 direction = tangents[i];
                    if (!triangle.ClipLine(Origin, direction, out double enter, out double exit)) continue;
                    ConsiderIntersection(id, triangle, direction, enter, exit, regionSizes);
                    ConsiderIntersection(id, triangle, direction, exit, enter, regionSizes);
                }
            }
            tangents.Dispose();
            regionSizes.Dispose();
            Location.Value = _result;
        }

        private void ConsiderIntersection(int id, NavMeshTriangle triangle, double2 direction, double edge, double otherEdge,
            NativeArray<int> regionSizes)
        {
            float2 candidate = (float2)((double2)Origin + direction * edge);
            if (!triangle.Contains(candidate))
            {
                // Keep the tangent direction when rounding into the triangle. Nudging
                // toward its centroid could move toward another overlapping disk.
                for (double t = 0.000001d; t < 1d && !triangle.Contains(candidate); t *= 8d)
                    candidate = (float2)((double2)Origin + direction * math.lerp(edge, otherEdge, t));
                if (!triangle.Contains(candidate))
                {
                    candidate = (float2)((double2)Origin + direction * ((edge + otherEdge) * 0.5d));
                    if (!triangle.Contains(candidate)) return;
                }
            }
            Consider(id, candidate, regionSizes);
        }

        // A disk centred on the origin (a station's own keep-out) makes every direction legal and many exits
        // nearly equidistant. Within one clearance of the nearest exit, the larger region wins, so a sliver
        // pocket the inflated disk cuts off at a map corner never becomes the origin's region.
        private void Consider(int id, float2 candidate, NativeArray<int> regionSizes)
        {
            double distance = GetCost(candidate);
            int regionSize = regionSizes[Regions[id]];
            bool better = math.abs(distance - _best) <= Clearance
                ? regionSize > _bestRegionSize || (regionSize == _bestRegionSize && distance < _best)
                : distance < _best;
            if (!better || !CanConnect(Origin, candidate, Obstacles, Clearance, true)) return;
            _best = distance;
            _bestRegionSize = regionSize;
            _result = new NavMeshLocator.Result { Triangle = id, Point = candidate };
        }

        // Never below the straight distance, so the triangle skip above stays exact.
        private double GetCost(float2 candidate)
        {
            double2 offset = (double2)candidate - Origin;
            double distance = math.length(offset);
            if (distance <= 0d || math.all(Heading == float2.zero)) return distance;
            double cos = math.clamp(math.dot(offset / distance, (double2)Heading), -1d, 1d);
            return distance + TurnRadius * math.acos(cos);
        }

        public static bool CanConnect(float2 from, float2 to, NativeArray<float3> obstacles, float clearance, bool allowEscape)
        {
            if (from.Equals(to)) return true;
            double2 direction = (double2)to - from;
            double lengthSquared = math.lengthsq(direction);
            for (int i = 0; i < obstacles.Length; i++)
            {
                float3 disk = obstacles[i];
                double radius = disk.z + clearance;
                double2 offset = (double2)from - disk.xy;
                double dot = math.dot(offset, direction);
                if (allowEscape && math.lengthsq(offset) < radius * radius && dot >= 0d) continue;
                double t = math.saturate(-dot / lengthSquared);
                if (math.lengthsq(offset + t * direction) < radius * radius) return false;
            }
            return true;
        }
    }
}
