using System.Collections.Generic;
using System.Reflection;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using EmpireAtWar.Tests.Editor;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Movement
{
    /// <summary>T7 (plan Ship_Speed_Planning_SIPP): ships of one order fly the group's center path, each shifted by its
    /// slot offset.</summary>
    [Category("Navigation")]
    public sealed class ShipGroupLaneTests
    {
        private static readonly Vector3[] BENT_PATH =
        {
            new Vector3(0f, 0f, 0f), new Vector3(100f, 0f, 100f), new Vector3(200f, 0f, 100f), new Vector3(300f, 0f, 0f)
        };

        private readonly List<ShipNavigationService> _services = new List<ShipNavigationService>();
        private readonly BattleClock _clock = new BattleClock(new SkirmishStateModel());

        [TearDown]
        public void TearDown()
        {
            foreach (ShipNavigationService service in _services)
            {
                service.Dispose();
            }
            _services.Clear();
        }

        [Test]
        public void Lane_IsTheCenterPathShiftedByTheSlotOffset()
        {
            var formation = new ShipGroupFormation(BENT_PATH[0], BENT_PATH[3], 30f);
            var offset = new Vector3(0f, 0f, -30f);
            var waypoints = new List<Vector3>();

            bool built = ShipGroupLane.TryBuild(BENT_PATH, formation, BENT_PATH[0] + offset, BENT_PATH[3] + offset,
                waypoints);

            Assert.That(built, Is.True);
            Assert.That(waypoints, Is.EqualTo(new[]
            {
                BENT_PATH[0] + offset, BENT_PATH[1] + offset, BENT_PATH[2] + offset, BENT_PATH[3] + offset
            }));
        }

        [Test]
        public void Lane_ShipPastACorner_JoinsAtTheNextOne()
        {
            var formation = new ShipGroupFormation(BENT_PATH[0], BENT_PATH[3], 30f);
            var waypoints = new List<Vector3>();
            var origin = new Vector3(150f, 0f, 100f);

            bool built = ShipGroupLane.TryBuild(BENT_PATH, formation, origin, BENT_PATH[3], waypoints);

            Assert.That(built, Is.True);
            Assert.That(waypoints, Is.EqualTo(new[] { origin, BENT_PATH[2], BENT_PATH[3] }));
        }

        [Test]
        public void Lane_NotForADestinationOutsideTheFormation_NorAStraightPath_NorAllCornersBehind()
        {
            var formation = new ShipGroupFormation(BENT_PATH[0], BENT_PATH[3], 30f);
            var waypoints = new List<Vector3>();

            Assert.That(ShipGroupLane.TryBuild(BENT_PATH, formation, BENT_PATH[0], BENT_PATH[3] + Vector3.right * 80f,
                waypoints), Is.False, "closeIn and attack legs end off the slots: no lane");
            Assert.That(ShipGroupLane.TryBuild(new[] { BENT_PATH[0], BENT_PATH[3] }, formation, BENT_PATH[0],
                BENT_PATH[3], waypoints), Is.False);
            Assert.That(ShipGroupLane.TryBuild(BENT_PATH, formation, new Vector3(250f, 0f, 50f), BENT_PATH[3],
                waypoints), Is.False);
            Assert.That(ShipGroupLane.TryBuild(BENT_PATH, default, BENT_PATH[0], BENT_PATH[3], waypoints), Is.False);
            Assert.That(waypoints, Is.Empty);
        }

        // Two ships of one order side by side, an asteroid on the line to their slots: both pass it on the same side,
        // one lane outside the other, never crossing (each ship's own route hugged the asteroid at the same clearance).
        [Test]
        public void GroupOrderRoundAnObstacle_LanesPassOnOneSideAndNeverMeet()
        {
            var obstacle = new ObstacleContact(Vector3.zero, 100f, false);
            ShipNavigationService service = CreateService(obstacle);
            var formation = new ShipGroupFormation(new Vector3(-500f, 0f, 0f), new Vector3(500f, 0f, 0f), 20f);
            var left = new LaneAgent(new Vector3(-500f, 0f, 20f), formation);
            var right = new LaneAgent(new Vector3(-500f, 0f, -20f), formation);

            ShipNavigationPlan leftPlan = Plan(service, left, new Vector3(500f, 0f, 20f), obstacle);
            ShipNavigationPlan rightPlan = Plan(service, right, new Vector3(500f, 0f, -20f), obstacle);

            Assert.That(leftPlan.IsStationary || rightPlan.IsStationary, Is.False);
            Assert.That(leftPlan.Route.IsGroupLane && rightPlan.Route.IsGroupLane, Is.True,
                "lanes are marked: only ships on lanes of one group skip each other in speed planning");
            float leftSide = SideAtObstacle(leftPlan.Route);
            float rightSide = SideAtObstacle(rightPlan.Route);
            Assert.That(Mathf.Sign(leftSide), Is.EqualTo(Mathf.Sign(rightSide)), "one side for the whole group");
            float gap = MinimumGap(leftPlan.Route, rightPlan.Route);
            Assert.That(gap, Is.GreaterThan(left.NavigationRadius + right.NavigationRadius),
                $"lanes {gap:F1} apart");
        }

        // Lanes of one path never cross, so a mate on its lane is no obstacle, even a slower one close ahead: speed
        // planning and the route leave each other's lanes alone.
        [Test]
        public void MateOnItsLane_IsNoObstacleForAShipOnItsOwnLane()
        {
            const float LEAD = 30f;
            const float SLOW = 5f;
            var obstacle = new ObstacleContact(Vector3.zero, 100f, false);
            var formation = new ShipGroupFormation(new Vector3(-500f, 0f, 0f), new Vector3(500f, 0f, 0f), 20f);
            var destination = new Vector3(500f, 0f, 20f);
            var behind = new LaneAgent(new Vector3(-500f, 0f, 20f), formation);
            ShipRoute lane = Plan(CreateService(obstacle), behind, destination, obstacle).Route;
            Assert.That(lane.IsGroupLane, Is.True, "The case must be a group lane.");
            int piece = 0;
            Vector3 position = lane.EvaluateDistance(LEAD, ref piece, out Vector3 heading, out _);
            var ahead = new LaneAgent(position, formation)
            {
                FlyingRoute = new ShipRoute(lane.Pieces) { IsGroupLane = true },
                FlyingDistance = LEAD,
                FlyingSpeed = SLOW
            };
            ShipNavigationService service = CreateService(obstacle);
            service.Register(ahead, position);

            ShipNavigationPlan plan = Plan(service, behind, destination, obstacle);

            Assert.That(plan.Route.IsGroupLane, Is.True, "It keeps its lane.");
            var hull = new ShipHullBox(new Vector2(position.x, position.z), new Vector2(heading.x, heading.z),
                ahead.HullHalfLength, ahead.HullHalfWidth);
            Assert.That(ShipRouteSweep.Hits(plan.Route,
                ShipRouteBlocker.Mate(hull, ahead.FlyingRoute, LEAD, SLOW, false), behind.HullHalfLength,
                behind.HullHalfWidth, behind.NavigationSpeed), Is.True, "Off its lane the mate is in the way.");
        }

        // Plan Ship_Height_Separation (HS1): a hull flying off its base height still gets its lane at base height.
        [Test]
        public void GroupLane_StaysAtBaseHeightWhenTheHullFliesOffset()
        {
            var obstacle = new ObstacleContact(Vector3.zero, 100f, false);
            ShipNavigationService service = CreateService(obstacle);
            var formation = new ShipGroupFormation(new Vector3(-500f, 0f, 0f), new Vector3(500f, 0f, 0f), 20f);
            var agent = new LaneAgent(new Vector3(-500f, 40f, 20f), formation);

            ShipNavigationPlan plan = Plan(service, agent, new Vector3(500f, 0f, 20f), obstacle);

            Assert.That(plan.Route.IsGroupLane, Is.True, "The case must be a group lane.");
            Assert.That(plan.Destination.y, Is.EqualTo(agent.NavigationHeight));
            for (int i = 0; i <= 100; i++)
            {
                Vector3 point = plan.Route.EvaluateNormalizedDistance(i / 100f, out _);
                Assert.That(point.y, Is.EqualTo(agent.NavigationHeight).Within(0.0001f),
                    $"Lane sample {i} left base height.");
            }
        }

        private ShipNavigationService CreateService(ObstacleContact obstacle)
        {
            var service = new ShipNavigationService(new FixedContacts(obstacle), new TestHazards(),
                new OfflineSession(TestPlayers.Human), _clock);
            _services.Add(service);
            return service;
        }

        private static ShipNavigationPlan Plan(ShipNavigationService service, LaneAgent agent, Vector3 destination,
            ObstacleContact obstacle)
        {
            service.Register(agent, agent.NavigationPosition);
            return service.Plan(agent, Vector3.right, destination, new[] { obstacle }, 0.5f, agent.NavigationRadius,
                MapRange(1000f));
        }

        // The route's z where it crosses x = 0 (beside the asteroid).
        private static float SideAtObstacle(ShipRoute route)
        {
            Vector3[] samples = route.Samples;
            for (int i = 1; i < samples.Length; i++)
            {
                if (samples[i - 1].x <= 0f && samples[i].x >= 0f)
                {
                    float t = Mathf.InverseLerp(samples[i - 1].x, samples[i].x, 0f);
                    return Mathf.Lerp(samples[i - 1].z, samples[i].z, t);
                }
            }
            Assert.Fail("The route never passes the asteroid.");
            return 0f;
        }

        private static float MinimumGap(ShipRoute first, ShipRoute second)
        {
            float gap = float.PositiveInfinity;
            const int SAMPLES = 400;
            for (int i = 0; i <= SAMPLES; i++)
            {
                Vector3 point = first.EvaluateNormalizedDistance(i / (float)SAMPLES, out _);
                gap = Mathf.Min(gap, PlanarGeometry.DistanceToPolyline(point, second.Samples));
            }
            return gap;
        }

        private static Vector2Range MapRange(float half)
        {
            var range = new Vector2Range();
            SetRangeValue(range, "<Min>k__BackingField", new Vector2(-half, -half));
            SetRangeValue(range, "<Max>k__BackingField", new Vector2(half, half));
            return range;
        }

        // Same as ShipNavigationServiceTests: Vector2Range has no public setter for its bounds.
        private static void SetRangeValue(Vector2Range range, string fieldName, Vector2 value)
        {
            FieldInfo field = range.GetType().BaseType?.GetField(fieldName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null);
            field.SetValue(range, value);
        }

        private sealed class FixedContacts : IMapObstacleContactProvider
        {
            private readonly ObstacleContact _contact;

            public FixedContacts(ObstacleContact contact) => _contact = contact;

            public float FloorHeight => float.NegativeInfinity;

            public void CopyContacts(List<ObstacleContact> destination)
            {
                destination.Clear();
                destination.Add(_contact);
            }
        }

        private sealed class LaneAgent : IShipAvoidanceAgent
        {
            public Vector3 NavigationPosition { get; }
            public float NavigationHeight => 0f;
            public ShipHullSpan NavigationHullSpan => ShipHullSpan.Unbounded;
            public ShipHullSpan NavigationBaseHullSpan => ShipHullSpan.Unbounded;
            public float NavigationRadius => 4f;
            public float NavigationSpeed => 10f;
            public float NavigationCurrentSpeed => 0f;
            public float NavigationRotationSpeed => 30f;
            public bool IgnoresMapObstacles => false;
            public float HullHalfLength => 4f;
            public float HullHalfWidth => 2f;
            public ShipHullSpan SweptHullSpan => ShipHullSpan.Unbounded;
            public int OrderGroup => 7;
            public long EntityId => 0L;
            public ShipGroupFormation OrderFormation { get; }
            public float ClimbRate => 31.75f;
            public float HeightOffsetTarget => 0f;

            // Set: the ship flies this route; unset: others ignore it.
            public ShipRoute FlyingRoute { get; set; }
            public float FlyingDistance { get; set; }
            public float FlyingSpeed { get; set; }

            public LaneAgent(Vector3 position, ShipGroupFormation formation)
            {
                NavigationPosition = position;
                OrderFormation = formation;
            }

            public bool TryGetAvoidanceState(out ShipAvoidanceState state)
            {
                state = FlyingRoute == null
                    ? default
                    : new ShipAvoidanceState(0, true, Vector3.right, FlyingSpeed, FlyingSpeed, 1f, FlyingRoute,
                        FlyingDistance);
                return FlyingRoute != null;
            }

            public void SetSpeedPlan(int revision, ShipSpeedProfile profile) { }

            public void SetHeightOffsetTarget(float target) { }

            public void Reroute(int revision) { }
        }
    }
}
