using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Navigation;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace EmpireAtWar.Tests.Movement
{
    [Category("Navigation")]
    public sealed class ShipAvoidanceJobTests
    {
        private const float SPEED = 10f;
        private const float ROTATION_SPEED = 30f;
        private const float TURN_ACCELERATION = 30f;
        private const float RADIUS = 10f;
        private static readonly float2 North = new float2(0f, 1f);

        [Test]
        public void HeadOn_SmallerShipBends_LargerKeepsItsCourse()
        {
            ShipAvoidanceInput small = Flying(1, float2.zero, North);
            ShipAvoidanceInput large = Flying(2, new float2(0f, 80f), -North, radius: RADIUS * 1.2f);

            ShipAvoidanceResult[] results = Solve(small, large);

            Assert.That(results[0].Side, Is.Not.Zero);
            Assert.That(math.dot(results[0].Heading, North), Is.GreaterThanOrEqualTo(-1e-4f),
                "a bend never points behind the route's beam");
            Assert.That(results[1].Side, Is.Zero);
        }

        [Test]
        public void EqualShipsHeadOn_OnlyTheLaterRegistrationYields()
        {
            ShipAvoidanceResult[] results = Solve(Flying(1, float2.zero, North),
                Flying(2, new float2(0f, 80f), -North));

            Assert.That(results[0].Side, Is.Zero);
            Assert.That(results[1].Side, Is.Not.Zero);
        }

        [Test]
        public void Overtaking_FastSmallShipBendsAroundSlowLargeShip()
        {
            ShipAvoidanceInput fast = Flying(1, float2.zero, North, speed: SPEED * 2f);
            ShipAvoidanceInput slow = Flying(2, new float2(0f, 40f), North, speed: SPEED * 0.5f, radius: RADIUS * 1.2f);

            Assert.That(Solve(fast, slow)[0].Side, Is.Not.Zero);
        }

        [Test]
        public void Crossing_TheYieldingShipBends()
        {
            ShipAvoidanceInput yielding = Flying(1, float2.zero, North);
            ShipAvoidanceInput crossing = Flying(2, new float2(-40f, 40f), new float2(1f, 0f), radius: RADIUS * 1.2f);

            ShipAvoidanceResult[] results = Solve(yielding, crossing);

            Assert.That(results[0].Side, Is.Not.Zero);
            Assert.That(results[1].Side, Is.Zero);
        }

        [Test]
        public void StandingShipInTheWay_FlyingShipBends_StandingShipDoesNot()
        {
            ShipAvoidanceInput flying = Flying(1, float2.zero, North, radius: RADIUS * 2f);
            ShipAvoidanceInput standing = Standing(2, new float2(0f, 60f));

            ShipAvoidanceResult[] results = Solve(flying, standing);

            Assert.That(results[0].Side, Is.Not.Zero, "a flying ship yields to a standing one whatever its size");
            Assert.That(results[1].Side, Is.Zero);
        }

        [Test]
        public void ShipAheadRightOfTheRoute_BendsLeft()
        {
            ShipAvoidanceResult result = Solve(Flying(1, float2.zero, North), Standing(2, new float2(8f, 25f)))[0];

            Assert.That(result.InContact, Is.False);
            Assert.That(result.Side, Is.EqualTo(-1));
        }

        [Test]
        public void AlreadyOverlapping_EdgesAwayFromTheShipInTheWay()
        {
            ShipAvoidanceResult result = Solve(Flying(1, float2.zero, North), Standing(2, new float2(6f, 8f)))[0];

            Assert.That(result.InContact, Is.True);
            Assert.That(result.Side, Is.EqualTo(-1), "the standing ship lies right of the route: leave to the left");
            Assert.That(math.dot(result.Heading, North), Is.GreaterThan(0.01f), "a small bend, not a broadside turn");
        }

        [Test]
        public void EvenContactOnBothSides_KeepsTheSideFlownLast()
        {
            ShipAvoidanceInput flying = Flying(1, float2.zero, North);
            flying.LastSide = -1;

            Assert.That(Solve(flying, Standing(2, new float2(0f, 45f)))[0].Side, Is.EqualTo(-1));
        }

        [Test]
        public void EvenContactOnBothSides_WithoutHistory_BendsRight()
        {
            Assert.That(Solve(Flying(1, float2.zero, North), Standing(2, new float2(0f, 45f)))[0].Side,
                Is.EqualTo(1));
        }

        [Test]
        public void ShipAtTheDestination_IsNotAvoided()
        {
            ShipAvoidanceInput flying = Flying(1, float2.zero, North);
            flying.Destination = new float2(0f, 45f);
            flying.TravelLeft = 45f;

            ShipAvoidanceResult result = Solve(flying, Standing(2, new float2(0f, 45f)))[0];

            Assert.That(result.Side, Is.Zero);
            Assert.That(result.Blocked, Is.False);
        }

        [Test]
        public void ShipOnAnotherHeightLayer_IsIgnored()
        {
            ShipAvoidanceInput standing = Standing(2, new float2(0f, 45f));
            standing.Bottom += 100f;
            standing.Top += 100f;

            Assert.That(Solve(Flying(1, float2.zero, North), standing)[0].Side, Is.Zero);
        }

        [Test]
        public void ShipInHyperspaceArrival_IsIgnored()
        {
            ShipAvoidanceInput arriving = Standing(2, new float2(0f, 45f));
            arriving.Valid = false;

            Assert.That(Solve(Flying(1, float2.zero, North), arriving)[0].Side, Is.Zero);
        }

        [Test]
        public void PausedOrder_DoesNotYield()
        {
            ShipAvoidanceInput paused = Flying(1, float2.zero, North);
            paused.RouteSpeed = 0f;

            Assert.That(Solve(paused, Standing(2, new float2(0f, 45f)))[0].Side, Is.Zero);
        }

        [Test]
        public void FreeRoute_KeepsTheRouteSteering()
        {
            ShipAvoidanceResult result = Solve(Flying(1, float2.zero, North), Standing(2, new float2(300f, 0f)))[0];

            Assert.That(result.Side, Is.Zero);
            Assert.That(result.Blocked, Is.False);
        }

        [Test]
        public void ObstacleOnOneSide_BendsToTheOtherSide()
        {
            var obstacle = new ShipAvoidanceObstacle
            {
                Position = new float2(25f, 10f), Radius = 8f, Bottom = float.NegativeInfinity,
                Top = float.PositiveInfinity
            };

            ShipAvoidanceResult result = Solve(new[] { obstacle }, Flying(1, float2.zero, North),
                Standing(2, new float2(0f, 45f)))[0];

            Assert.That(result.Side, Is.EqualTo(-1), "the right bend runs into the obstacle");
        }

        [Test]
        public void ObstaclesOnBothSides_BlockEveryBend()
        {
            var right = new ShipAvoidanceObstacle
            {
                Position = new float2(20f, 20f), Radius = 12f, Bottom = float.NegativeInfinity,
                Top = float.PositiveInfinity
            };
            ShipAvoidanceObstacle left = right;
            left.Position = new float2(-20f, 20f);

            ShipAvoidanceResult result = Solve(new[] { right, left }, Flying(1, float2.zero, North),
                Standing(2, new float2(0f, 45f)))[0];

            Assert.That(result.Side, Is.Zero);
            Assert.That(result.Blocked, Is.True);
        }

        [Test]
        public void ShipSlowedByItsBend_StillSeesItsRouteBlocked()
        {
            // A bent hull slows for its turn: read at that speed its route looked free and the bend flip-flopped.
            ShipAvoidanceInput slowed = Flying(1, float2.zero, North);
            slowed.Speed = SPEED * 0.1f;

            Assert.That(Solve(slowed, Standing(2, new float2(0f, 45f)))[0].Side, Is.Not.Zero);
        }

        [Test]
        public void SmallestBendThatClears_IsTaken()
        {
            ShipAvoidanceResult result = Solve(Flying(1, float2.zero, North), Standing(2, new float2(0f, 45f)))[0];

            Assert.That(result.Side, Is.Not.Zero);
            Assert.That(math.dot(result.Heading, North), Is.GreaterThan(0.01f), "less than a 90° bend");
        }

        [Test]
        public void SlowTurningCapitalsHeadOn_TheLaterRegistrationBendsLessThanBroadside()
        {
            // ISD II / Chimaera pair of battle 2026-12-11 16:15: same hull, 10°/s, 5°/s², radius 91, speed 20.
            ShipAvoidanceInput first = Capital(1, float2.zero, North);
            ShipAvoidanceInput second = Capital(2, new float2(0f, 600f), -North);

            ShipAvoidanceResult[] results = Solve(first, second);

            Assert.That(results[0].Side, Is.Zero);
            Assert.That(results[1].Side, Is.Not.Zero);
            Assert.That(math.dot(results[1].Heading, -North), Is.GreaterThan(0.01f));
        }

        [Test]
        public void RouteSteeringRollout_MatchesThePursuitFollower()
        {
            // A hull flying east joins a route heading north: both turn onto it by the same yaw and speed rules.
            const float duration = 3f;
            const float deltaTime = 0.05f;
            float acceleration = SPEED / ShipRouteSpeedProfile.SPEED_RAMP_TIME;
            var follower = new ShipPursuitFollower();
            follower.SetPose(Vector3.zero, Quaternion.LookRotation(Vector3.right), SPEED, 0f);
            follower.Follow(new ShipRoute(new[] { ShipRoutePiece.Line(Vector3.zero, Vector3.forward * 500f) }));
            follower.Step(deltaTime, SPEED, acceleration, ROTATION_SPEED, TURN_ACCELERATION);
            Vector3 forward = follower.Rotation * Vector3.forward;
            ShipAvoidanceInput own = Flying(1, new float2(follower.Position.x, follower.Position.z),
                math.normalize(new float2(forward.x, forward.z)));
            own.Speed = follower.Speed;
            own.YawRate = follower.YawRate;
            own.AimPoint = new float2(follower.Carrot.x, follower.Carrot.z);
            own.Acceleration = acceleration;
            own.TravelLeft = follower.RemainingDistance;
            ShipAvoidanceRollout rollout = ShipAvoidanceRollout.FollowRoute(own);

            for (float time = 0f; time < duration; time += deltaTime)
            {
                follower.Step(deltaTime, SPEED, acceleration, ROTATION_SPEED, TURN_ACCELERATION);
                rollout.Step(own, deltaTime);
            }

            var followed = new float2(follower.Position.x, follower.Position.z);
            Assert.That(math.distance(rollout.Position, followed), Is.LessThan(SPEED * duration * 0.05f));
        }

        private static ShipAvoidanceInput Flying(int id, float2 position, float2 forward, float speed = SPEED,
            float radius = RADIUS) => new ShipAvoidanceInput
        {
            RegistrationId = id, Revision = 1, Position = position, Forward = forward,
            AimPoint = position + forward * math.max(8f, speed * 1.5f), Destination = position + forward * 1000f,
            Speed = speed, RouteSpeed = speed, Acceleration = speed / ShipRouteSpeedProfile.SPEED_RAMP_TIME,
            RotationSpeed = ROTATION_SPEED, TurnAcceleration = TURN_ACCELERATION,
            TravelLeft = 1000f, Radius = radius, Bottom = -5f, Top = 5f,
            Valid = true, Flying = true, CanBend = true
        };

        private static ShipAvoidanceInput Capital(int id, float2 position, float2 forward)
        {
            ShipAvoidanceInput capital = Flying(id, position, forward, speed: 20f, radius: 91f);
            capital.RotationSpeed = 10f;
            capital.TurnAcceleration = 5f;
            capital.Bottom = -23f;
            capital.Top = 24f;
            return capital;
        }

        private static ShipAvoidanceInput Standing(int id, float2 position, float radius = RADIUS) =>
            new ShipAvoidanceInput
            {
                RegistrationId = id, Revision = 1, Position = position, Forward = North, AimPoint = position,
                Destination = position, RotationSpeed = ROTATION_SPEED, TurnAcceleration = TURN_ACCELERATION,
                Radius = radius, Bottom = -5f, Top = 5f, Valid = true
            };

        private static ShipAvoidanceResult[] Solve(params ShipAvoidanceInput[] ships) =>
            Solve(new ShipAvoidanceObstacle[0], ships);

        private static ShipAvoidanceResult[] Solve(ShipAvoidanceObstacle[] obstacles,
            params ShipAvoidanceInput[] ships)
        {
            using var batch = new ShipAvoidanceBatch();
            batch.EnsureCapacity(ships.Length);
            var inputs = batch.Inputs;
            float maxRadius = 0f;
            float maxSpeed = 0f;
            for (int i = 0; i < ships.Length; i++)
            {
                inputs[i] = ships[i];
                maxRadius = math.max(maxRadius, ships[i].Radius);
                maxSpeed = math.max(maxSpeed, math.max(ships[i].Speed, ships[i].RouteSpeed));
            }
            batch.Obstacles.Clear();
            foreach (ShipAvoidanceObstacle obstacle in obstacles) batch.Obstacles.Add(obstacle);
            batch.Schedule(ships.Length, maxRadius, maxSpeed, ShipAvoidanceCoordinator.SNAPSHOT_INTERVAL);
            while (!batch.TryComplete())
            {
            }
            var results = new ShipAvoidanceResult[ships.Length];
            for (int i = 0; i < ships.Length; i++) results[i] = batch.Results[i];
            return results;
        }
    }
}
