using System;
using System.Collections.Generic;
using System.Reflection;
using EmpireAtWar.Components.Radar;
using EmpireAtWar.Components.Ship.Movement;
using EmpireAtWar.Entities.Map.Hazards;
using EmpireAtWar.Models.SkirmishCamera;
using EmpireAtWar.Services.ShipNavigation;
using NUnit.Framework;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Navigation")]
    public sealed class ShipTangentRouteBuilderTests
    {
        private const float CLEARANCE = 0.25f;
        private const float TOLERANCE = 0.002f;

        [TestCase(1f, 0)]
        [TestCase(-1f, 0)]
        [TestCase(1f, 1)]
        [TestCase(-1f, 1)]
        [TestCase(1f, 2)]
        [TestCase(-1f, 2)]
        public void ObsoleteDiskBeforeLargerBlocker_RepairsWithoutRepeatedInsertion(float mirror, int seededDisks)
        {
            // The smaller disk blocks the direct line, but becomes obsolete after the
            // larger disk is inserted. Reintroducing it on the incoming tangent caused code 3.
            var input = new[]
            {
                new float3(0.72f, 1.49f * mirror, 2.81f),
                new float3(-1.45f, 1.66f * mirror, 1.74f)
            };
            using var disks = new NativeArray<float3>(input, Allocator.TempJob);
            using var buckets = new NativeParallelMultiHashMap<int, int>(128, Allocator.TempJob);
            var layout = new NavMeshBuckets(new float2(-100f), new float2(100f));
            for (int i = 0; i < input.Length; i++)
                layout.Insert(buckets, i, input[i].xy - input[i].z, input[i].xy + input[i].z);
            using var circles = new NativeList<ShipRouteCircle>(4, Allocator.TempJob);
            using var pieces = new NativeList<ShipRoutePiece>(4, Allocator.TempJob);
            using var failure = new NativeReference<int>(Allocator.TempJob);
            using var repairMetrics = new NativeReference<int2>(Allocator.TempJob);
            var start = new float2(-10f, 0f);
            circles.Add(new ShipRouteCircle(start, 0f, 1));
            if (seededDisks > 0)
                circles.Add(new ShipRouteCircle(input[1].xy, input[1].z, -(int)mirror, 1));
            if (seededDisks > 1)
                circles.Add(new ShipRouteCircle(input[0].xy, input[0].z, -(int)mirror, 0));
            circles.Add(new ShipRouteCircle(new float2(10f, 0f), 0f, 1));
            new ShipTangentRouteJob
            {
                Disks = disks, DiskBuckets = buckets, Layout = layout,
                Circles = circles, Pieces = pieces, Failure = failure, Start = start,
                RepairMetrics = repairMetrics
            }.Schedule().Complete();

            Assert.That(failure.Value, Is.EqualTo(ShipTangentRouteJob.FAILURE_NONE),
                $"Repairs {repairMetrics.Value.x}/{repairMetrics.Value.y}, circles {circles.Length}");
            Assert.That(repairMetrics.Value.x, Is.InRange(0, 4),
                "Two overlapping disks must resolve without repeatedly exhausting the generic repair budget.");
            var route = new ShipRoute(pieces.AsArray());
            foreach (ShipRoutePiece piece in route.Pieces)
            {
                Assert.That(ShipRouteGeometry.InsideBounds(piece, layout), Is.True);
                foreach (float3 disk in input)
                    Assert.That(ShipRouteGeometry.DistanceSquared(piece, disk.xy),
                        Is.GreaterThanOrEqualTo((disk.z - TOLERANCE) * (disk.z - TOLERANCE)));
            }
            var obstacles = new[]
            {
                new ObstacleContact(new Vector3(input[0].x, 0f, input[0].y), input[0].z - CLEARANCE, false),
                new ObstacleContact(new Vector3(input[1].x, 0f, input[1].y), input[1].z - CLEARANCE, false)
            };
            AssertGeometry(route, obstacles, 100f, Vector3.left * 10f, Vector3.right * 10f);
        }

        [TestCase(1f, 0f)]
        [TestCase(1f, 90f)]
        [TestCase(-1f, 0f)]
        [TestCase(-1f, 90f)]
        public void OverlappingUnequalDisks_FunnelBuilderKeepsClearContinuousRoute(float mirror, float heading)
        {
            var obstacles = new[]
            {
                new ObstacleContact(new Vector3(0.72f, 0f, 1.49f * mirror), 2.81f - CLEARANCE, false),
                new ObstacleContact(new Vector3(-1.45f, 0f, 1.66f * mirror), 1.74f - CLEARANCE, false)
            };
            BuildAndAssert(obstacles, 100f, Vector3.left * 10f, Vector3.right * 10f,
                Quaternion.Euler(0f, heading, 0f) * Vector3.forward);
        }

        [TestCase(1f)]
        [TestCase(-1f)]
        public void RemovedArcPrefix_DoesNotReinsertTheSameBlocker(float mirror)
        {
            // Reduced code-2 reproducer: splitting the small disk arc then removing its
            // obsolete prefix used to retain a stale suffix and repeat the repair.
            var input = new[]
            {
                new float3(-3.94f, 0.51f * mirror, 0.92f),
                new float3(-1.07f, -0.24f * mirror, 2.92f)
            };
            using var disks = new NativeArray<float3>(input, Allocator.TempJob);
            using var buckets = new NativeParallelMultiHashMap<int, int>(128, Allocator.TempJob);
            var layout = new NavMeshBuckets(new float2(-100f), new float2(100f));
            for (int i = 0; i < input.Length; i++)
                layout.Insert(buckets, i, input[i].xy - input[i].z, input[i].xy + input[i].z);
            using var circles = new NativeList<ShipRouteCircle>(4, Allocator.TempJob);
            using var pieces = new NativeList<ShipRoutePiece>(4, Allocator.TempJob);
            using var failure = new NativeReference<int>(Allocator.TempJob);
            using var repairMetrics = new NativeReference<int2>(Allocator.TempJob);
            var start = new float2(-10f, 0f);
            circles.Add(new ShipRouteCircle(start, 0f, 1));
            circles.Add(new ShipRouteCircle(new float2(10f, 0f), 0f, 1));
            new ShipTangentRouteJob
            {
                Disks = disks, DiskBuckets = buckets, Layout = layout,
                Circles = circles, Pieces = pieces, Failure = failure, Start = start,
                RepairMetrics = repairMetrics
            }.Schedule().Complete();

            Assert.That(failure.Value, Is.EqualTo(ShipTangentRouteJob.FAILURE_NONE));
            Assert.That(repairMetrics.Value.x, Is.InRange(1, repairMetrics.Value.y));
            var obstacles = new[]
            {
                new ObstacleContact(new Vector3(input[0].x, 0f, input[0].y), input[0].z - CLEARANCE, false),
                new ObstacleContact(new Vector3(input[1].x, 0f, input[1].y), input[1].z - CLEARANCE, false)
            };
            AssertGeometry(new ShipRoute(pieces.AsArray()), obstacles,
                100f, Vector3.left * 10f, Vector3.right * 10f);
        }

        [Test]
        public void TaggedLongDiskArc_PreservesSweepGreaterThanHalfTurn()
        {
            using var disks = new NativeArray<float3>(new[] { new float3(0f, 0f, 5f) }, Allocator.TempJob);
            using var buckets = new NativeParallelMultiHashMap<int, int>(128, Allocator.TempJob);
            var layout = new NavMeshBuckets(new float2(-100f), new float2(100f));
            layout.Insert(buckets, 0, new float2(-5f), new float2(5f));
            using var circles = new NativeList<ShipRouteCircle>(3, Allocator.TempJob);
            using var pieces = new NativeList<ShipRoutePiece>(3, Allocator.TempJob);
            using var failure = new NativeReference<int>(Allocator.TempJob);
            using var repairMetrics = new NativeReference<int2>(Allocator.TempJob);
            var start = new float2(0f, -5f);
            circles.Add(new ShipRouteCircle(start, 0f, 1));
            circles.Add(new ShipRouteCircle(float2.zero, 5f, 1, 0) { SweepHint = 1.5f * math.PI });
            circles.Add(new ShipRouteCircle(new float2(5f, 0f), 0f, 1));
            new ShipTangentRouteJob
            {
                Disks = disks, DiskBuckets = buckets, Layout = layout,
                Circles = circles, Pieces = pieces, Failure = failure, Start = start,
                RepairMetrics = repairMetrics
            }.Schedule().Complete();

            Assert.That(failure.Value, Is.EqualTo(ShipTangentRouteJob.FAILURE_NONE));
            Assert.That(pieces.Length, Is.EqualTo(1));
            Assert.That(math.abs(pieces[0].Length * pieces[0].Curvature),
                Is.EqualTo(1.5f * math.PI).Within(0.001f));
            AssertGeometry(new ShipRoute(pieces.AsArray()),
                new[] { new ObstacleContact(Vector3.zero, 5f - CLEARANCE, false) },
                100f, Vector3.back * 5f, Vector3.right * 5f);
        }

        [TestCase(1f)]
        [TestCase(-1f)]
        public void OverlappingBlockersOnOppositeSides_RepairWithoutAlternatingInsertions(float mirror)
        {
            // The nearest disk chooses a wrap side which intersects the other disk.
            // Choosing each new side from its line alone alternates these disks until code 3.
            var input = new[]
            {
                new float3(-2f, -1.65f * mirror, 1.66f),
                new float3(-1.5f, 2.25f * mirror, 2.49f)
            };
            using var disks = new NativeArray<float3>(input, Allocator.TempJob);
            using var buckets = new NativeParallelMultiHashMap<int, int>(128, Allocator.TempJob);
            var layout = new NavMeshBuckets(new float2(-100f), new float2(100f));
            for (int i = 0; i < input.Length; i++)
                layout.Insert(buckets, i, input[i].xy - input[i].z, input[i].xy + input[i].z);
            using var circles = new NativeList<ShipRouteCircle>(4, Allocator.TempJob);
            using var pieces = new NativeList<ShipRoutePiece>(4, Allocator.TempJob);
            using var failure = new NativeReference<int>(Allocator.TempJob);
            using var repairMetrics = new NativeReference<int2>(Allocator.TempJob);
            var start = new float2(-10f, 0f);
            circles.Add(new ShipRouteCircle(start, 0f, 1));
            circles.Add(new ShipRouteCircle(new float2(10f, 0f), 0f, 1));

            var job = new ShipTangentRouteJob
            {
                Disks = disks, DiskBuckets = buckets, Layout = layout,
                Circles = circles, Pieces = pieces, Failure = failure, Start = start, RepairMetrics = repairMetrics
            };
            job.Schedule().Complete();

            Assert.That(failure.Value, Is.EqualTo(ShipTangentRouteJob.FAILURE_NONE));
            Assert.That(repairMetrics.Value.x, Is.InRange(1, repairMetrics.Value.y));
            Assert.That(repairMetrics.Value.y, Is.EqualTo(32), "The scheduled job must publish its repair budget.");
            Assert.That(circles.Length, Is.LessThanOrEqualTo(6), "Repairs must make progress rather than repeat disks.");
            var obstacles = new[]
            {
                new ObstacleContact(new Vector3(input[0].x, 0f, input[0].y), input[0].z - CLEARANCE, false),
                new ObstacleContact(new Vector3(input[1].x, 0f, input[1].y), input[1].z - CLEARANCE, false)
            };
            AssertGeometry(new ShipRoute(pieces.AsArray().ToArray()), obstacles,
                100f, Vector3.left * 10f, Vector3.right * 10f);
        }

        [TestCase(1)]
        [TestCase(-1)]
        public void AdjacentCopiesOfDiskCircle_MergeOnlyMatchingTurnDirections(int secondSign)
        {
            using var disks = new NativeArray<float3>(new[] { new float3(0f, 0f, 2f) }, Allocator.TempJob);
            using var buckets = new NativeParallelMultiHashMap<int, int>(128, Allocator.TempJob);
            var layout = new NavMeshBuckets(new float2(-100f), new float2(100f));
            layout.Insert(buckets, 0, new float2(-2f), new float2(2f));
            using var circles = new NativeList<ShipRouteCircle>(4, Allocator.TempJob);
            using var pieces = new NativeList<ShipRoutePiece>(4, Allocator.TempJob);
            using var failure = new NativeReference<int>(Allocator.TempJob);
            using var repairMetrics = new NativeReference<int2>(Allocator.TempJob);
            var start = new float2(-10f, 0f);
            var goal = new float2(10f, 0f);
            circles.Add(new ShipRouteCircle(start, 0f, 1));
            circles.Add(new ShipRouteCircle(float2.zero, 2f, 1, 0));
            // Arc repairs insert a copy of the original circle after the blocking disk;
            // removing an obsolete corner can leave those copies directly adjacent.
            circles.Add(new ShipRouteCircle(float2.zero, 2f, secondSign, 0));
            circles.Add(new ShipRouteCircle(goal, 0f, 1));

            new ShipTangentRouteJob
            {
                Disks = disks, DiskBuckets = buckets, Layout = layout,
                Circles = circles, Pieces = pieces, Failure = failure, Start = start, RepairMetrics = repairMetrics
            }.Execute();

            if (secondSign < 0)
            {
                Assert.That(failure.Value, Is.EqualTo(ShipTangentRouteJob.FAILURE_NO_TANGENT));
                Assert.That(pieces.Length, Is.Zero);
                return;
            }

            Assert.That(failure.Value, Is.EqualTo(ShipTangentRouteJob.FAILURE_NONE));
            Assert.That(circles[1].Next, Is.EqualTo(3));
            Assert.That(circles[3].Previous, Is.EqualTo(1));
            var route = new ShipRoute(pieces.AsArray().ToArray());
            AssertGeometry(route, new[] { new ObstacleContact(Vector3.zero, 2f - CLEARANCE, false) },
                100f, Vector3.left * 10f, Vector3.right * 10f);
            Assert.That(route.Pieces.Count, Is.EqualTo(3));
            Assert.That(route.Pieces[1].Curvature, Is.EqualTo(0.5f));
        }

        [TestCase(12f, 100f)]
        [TestCase(140f, 300f)]
        public void CentralDisk_ProducesClearContinuousArcs(float radius, float mapHalfSize)
        {
            var obstacles = new[] { new ObstacleContact(Vector3.zero, radius, false) };
            BuildAndAssert(obstacles, mapHalfSize, new Vector3(-mapHalfSize * 0.8f, 0f, 0f),
                new Vector3(mapHalfSize * 0.8f, 0f, 0f), Vector3.right);
        }

        [Test]
        public void OverlappingDiskWall_KeepsClearanceAndTangency()
        {
            var obstacles = new[]
            {
                new ObstacleContact(new Vector3(-15f, 0f, 0f), 12f, false),
                new ObstacleContact(Vector3.zero, 12f, false),
                new ObstacleContact(new Vector3(15f, 0f, 0f), 12f, false)
            };
            BuildAndAssert(obstacles, 100f, Vector3.left * 80f, Vector3.right * 80f, Vector3.right);
        }

        [Test]
        public void SmallDiskProtrudingIntoCornerArc_RemainsClear()
        {
            var obstacles = new[]
            {
                new ObstacleContact(Vector3.zero, 12f, false),
                new ObstacleContact(Vector3.forward * 11.8f, 0.5f, false),
                new ObstacleContact(Vector3.back * 11.8f, 0.5f, false)
            };
            BuildAndAssert(obstacles, 100f, Vector3.left * 80f, Vector3.right * 80f, Vector3.right);
        }

        [Test]
        public void RouteBesideMapEdge_StartTurnAndAllPiecesStayInsideBounds()
        {
            var obstacles = new[] { new ObstacleContact(new Vector3(0f, 0f, 85f), 12f, false) };
            BuildAndAssert(obstacles, 100f, new Vector3(-80f, 0f, 95f),
                new Vector3(80f, 0f, 95f), Vector3.forward);
        }

        [Test]
        public void DirectTurnaround_StaysInsideMapAndReachesDestination()
        {
            using var cache = new ShipNavigationCache();
            Vector3 start = new Vector3(0f, 0f, 95f);
            Vector3 end = new Vector3(0f, 0f, 60f);
            IShipPathGraph graph = cache.GetGraph(Array.Empty<ObstacleContact>(), Bounds(100f),
                start, CLEARANCE, Array.Empty<IHazardSource>());
            var points = new List<Vector3>();
            Assert.That(graph.TryFindPath(end, 0f, points), Is.True);
            ShipRoute route = ShipTangentRouteBuilder.Build(graph, points, Vector3.forward, 15f, false);
            AssertGeometry(route, Array.Empty<ObstacleContact>(), 100f, start, end);
        }

        [TestCase(-10f)]
        [TestCase(0f)]
        [TestCase(10f)]
        public void PivotStart_GoalAstern_LeavesStraightTowardTheGoalWithoutAStartArc(float offsetX)
        {
            using var cache = new ShipNavigationCache();
            Vector3 start = new Vector3(0f, 0f, 40f);
            Vector3 end = new Vector3(offsetX, 0f, -40f);
            IShipPathGraph graph = cache.GetGraph(Array.Empty<ObstacleContact>(), Bounds(100f),
                start, CLEARANCE, Array.Empty<IHazardSource>());
            var points = new List<Vector3>();
            Assert.That(graph.TryFindPath(end, 0f, points), Is.True);

            ShipRoute route = ShipTangentRouteBuilder.Build(graph, points, Vector3.forward, 15f, false,
                pivotStart: true);

            AssertGeometry(route, Array.Empty<ObstacleContact>(), 100f, start, end);
            foreach (ShipRoutePiece piece in route.Pieces)
                Assert.That(piece.Curvature, Is.EqualTo(0f), "A pivot start flies no arc to a point in open space.");
            Assert.That(Vector3.Angle(route.InitialTangent, end - start), Is.LessThan(0.5f));
            Assert.That(route.Length, Is.EqualTo(Vector3.Distance(start, end)).Within(0.01f));
        }

        [Test]
        public void IsPivotStart_OnlyAFirstLegBehindTheBeam()
        {
            Assert.That(ShipRoutePlanner.IsPivotStart(Vector3.forward, new Vector3(1f, 0f, -10f)), Is.True);
            Assert.That(ShipRoutePlanner.IsPivotStart(Vector3.forward, new Vector3(10f, 0f, 1f)), Is.False,
                "A goal ahead of the beam keeps the start arc.");
        }

        [Test]
        public void StaircaseHazardBoundary_RouteContainsCurvesWithoutCornerStops()
        {
            SpaceHazardData data = ScriptableObject.CreateInstance<SpaceHazardData>();
            try
            {
                HazardShape hazard = TestHazards.CreateEllipse(data, Vector3.zero,
                    Vector3.forward, 30f, 20f);
                BuildAndAssert(Array.Empty<ObstacleContact>(), 100f, Vector3.left * 80f,
                    Vector3.right * 80f, Vector3.right, new IHazardSource[] { hazard });
            }
            finally
            {
                Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void FirstCornerAheadLeftWrappedClockwise_StartTurnTakesShortSide()
        {
            // The path passes west of the disk and then turns right around it. The start
            // circle must turn left towards that corner rather than loop around to the right.
            var obstacles = new[] { new ObstacleContact(new Vector3(-30f, 0f, 0f), 12f, false) };
            ShipRoute route = BuildAndAssert(obstacles, 100f, new Vector3(0f, 0f, -80f),
                new Vector3(-70f, 0f, 80f), Vector3.forward);
            foreach (ShipRoutePiece piece in route.Pieces)
                Assert.That(Mathf.Abs(piece.Length * piece.Curvature), Is.LessThan(Mathf.PI),
                    "No arc on this route needs to sweep more than half a turn.");
        }

        [TestCase(1f)]
        [TestCase(-1f)]
        public void ShorterStartTurnLeavesMap_PivotsInsteadOfTurningTheLongWayRound(float mirror)
        {
            // The destination is behind and slightly towards the near map edge. The shorter
            // turn swings past that edge; the other side sweeps over half a turn (the long way
            // round), so the hull pivots toward the goal and flies straight.
            Vector3 start = new Vector3(85f * mirror, 0f, 0f);
            Vector3 end = new Vector3(88f * mirror, 0f, -40f);
            ShipRoute route = BuildOpen(start, end);

            AssertNoArcOverHalfTurn(route);
            Assert.That(route.Pieces[0].Curvature, Is.EqualTo(0f), "The hull pivots: no start arc.");
            Assert.That(Vector3.Angle(route.InitialTangent, end - start), Is.LessThan(0.5f));
        }

        [TestCase(1f)]
        [TestCase(-1f)]
        public void GoalAbeamInsideTheTurningCircle_NoStartArcOverHalfTurn(float mirror)
        {
            // A goal 80 degrees off the bow, closer than the turning radius: the near side shrinks its circle to
            // pass through it, the far side would sweep almost a full turn. No start arc turns the long way round.
            ShipRoute route = BuildOpen(Vector3.zero, new Vector3(8f * mirror, 0f, 1.4f));

            AssertNoArcOverHalfTurn(route);
        }

        private static ShipRoute BuildOpen(Vector3 start, Vector3 end)
        {
            using var cache = new ShipNavigationCache();
            IShipPathGraph graph = cache.GetGraph(Array.Empty<ObstacleContact>(), Bounds(100f),
                start, CLEARANCE, Array.Empty<IHazardSource>());
            var points = new List<Vector3>();
            Assert.That(graph.TryFindPath(end, 0f, points), Is.True);
            ShipRoute route = ShipTangentRouteBuilder.Build(graph, points, Vector3.forward, 15f, false);
            AssertGeometry(route, Array.Empty<ObstacleContact>(), 100f, start, end);
            return route;
        }

        private static void AssertNoArcOverHalfTurn(ShipRoute route)
        {
            foreach (ShipRoutePiece piece in route.Pieces)
                Assert.That(Mathf.Abs(piece.Length * piece.Curvature), Is.LessThanOrEqualTo(Mathf.PI + 0.001f),
                    "A start arc over half a turn flies the long way round.");
        }

        private static ShipRoute BuildAndAssert(ObstacleContact[] obstacles, float mapHalfSize,
            Vector3 start, Vector3 end, Vector3 forward, IHazardSource[] hazards = null)
        {
            using var cache = new ShipNavigationCache();
            IShipPathGraph graph = cache.GetGraph(obstacles, Bounds(mapHalfSize), start,
                CLEARANCE, hazards ?? Array.Empty<IHazardSource>());
            var points = new List<Vector3>();
            Assert.That(graph.TryFindPath(end, 0f, points), Is.True);
            ShipRoute route = ShipTangentRouteBuilder.Build(graph, points, forward, 15f, false);
            AssertGeometry(route, obstacles, mapHalfSize, start, end);
            bool curved = false;
            foreach (ShipRoutePiece piece in route.Pieces) curved |= piece.Curvature != 0f;
            Assert.That(curved, Is.True);

            var profile = new ShipRouteSpeedProfile(route, 10f, 90f, 0f);
            int phase = 0;
            for (int i = 1; i < 200; i++)
            {
                profile.EvaluateTime(profile.Duration * i / 200f, ref phase,
                    out float distance, out float speed);
                int pieceIndex = 0;
                route.EvaluateDistance(distance, ref pieceIndex, out _, out _);
                Assert.That(speed, Is.GreaterThan(0f), "Only the route endpoints may stop.");
                Assert.That(speed, Is.LessThanOrEqualTo(profile.GetSpeedLimit(pieceIndex) + TOLERANCE));
            }
            return route;
        }

        private static void AssertGeometry(ShipRoute route, IReadOnlyList<ObstacleContact> obstacles,
            float mapHalfSize, Vector3 start, Vector3 end)
        {
            Assert.That(Vector3.Distance(route.Pieces[0].Start, start), Is.LessThan(TOLERANCE));
            Assert.That(Vector3.Distance(route.Pieces[route.Pieces.Count - 1].End, end), Is.LessThan(TOLERANCE));
            for (int index = 0; index < route.Pieces.Count; index++)
            {
                ShipRoutePiece piece = route.Pieces[index];
                Assert.That(piece.Length, Is.GreaterThan(0f));
                if (index > 0)
                {
                    ShipRoutePiece previous = route.Pieces[index - 1];
                    Assert.That(Vector3.Distance(previous.End, piece.Start), Is.LessThan(TOLERANCE));
                    Assert.That(Vector3.Angle(previous.EndTangent, piece.InitialTangent), Is.LessThan(0.1f));
                }
                int samples = Mathf.Max(1, Mathf.CeilToInt(piece.Length / 0.25f));
                for (int sample = 0; sample <= samples; sample++)
                {
                    Vector3 position = piece.Evaluate(piece.Length * sample / samples, out _);
                    Assert.That(Mathf.Abs(position.x), Is.LessThanOrEqualTo(mapHalfSize + TOLERANCE));
                    Assert.That(Mathf.Abs(position.z), Is.LessThanOrEqualTo(mapHalfSize + TOLERANCE));
                    foreach (ObstacleContact obstacle in obstacles)
                    {
                        Vector2 offset = new Vector2(position.x - obstacle.Position.x,
                            position.z - obstacle.Position.z);
                        Assert.That(offset.magnitude,
                            Is.GreaterThanOrEqualTo(obstacle.Radius + CLEARANCE - TOLERANCE),
                            $"Piece {index} intersects disk at {obstacle.Position}.");
                    }
                }
            }
        }

        private static Vector2Range Bounds(float halfSize)
        {
            var bounds = new Vector2Range();
            Type type = typeof(Vector2Range).BaseType;
            type.GetField("<Min>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(bounds, new Vector2(-halfSize, -halfSize));
            type.GetField("<Max>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(bounds, new Vector2(halfSize, halfSize));
            return bounds;
        }
    }
}
