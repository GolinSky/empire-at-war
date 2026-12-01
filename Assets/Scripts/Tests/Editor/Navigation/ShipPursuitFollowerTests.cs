using System.Collections.Generic;
using EmpireAtWar.Components.Ship.Movement;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Movement
{
    [Category("Navigation")]
    public sealed class ShipPursuitFollowerTests
    {
        private const float DELTA_TIME = 0.02f;
        private const float MAX_SPEED = 20f;
        private const float ACCELERATION = MAX_SPEED / ShipRouteSpeedProfile.SPEED_RAMP_TIME;
        private const float ROTATION_SPEED = 10f;
        private const float TURN_ACCELERATION = 20f;

        [Test]
        public void StraightRoute_FromRest_ReachesTheEndAndStopsWithinSpeedLimits()
        {
            ShipPursuitFollower follower = AtRest(Vector3.zero, Vector3.forward);
            follower.Follow(Route(ShipRoutePiece.Line(Vector3.zero, Vector3.forward * 300f)));

            List<Pose> poses = Run(follower, 60f);

            Assert.That(follower.IsComplete, Is.True);
            Assert.That(Vector3.Distance(follower.Position, Vector3.forward * 300f),
                Is.LessThanOrEqualTo(ShipPursuitFollower.SNAP_DISTANCE));
            foreach (Pose pose in poses)
            {
                Assert.That(pose.Speed, Is.LessThanOrEqualTo(MAX_SPEED + 0.001f));
                Assert.That(Mathf.Abs(pose.YawRate), Is.LessThanOrEqualTo(ROTATION_SPEED + 0.001f));
            }
        }

        [Test]
        public void SameInputs_GiveTheSamePoses()
        {
            ShipRoute route = Route(ShipRoutePiece.Line(Vector3.zero, new Vector3(150f, 0f, 250f)));
            ShipPursuitFollower first = AtRest(Vector3.zero, Vector3.forward);
            ShipPursuitFollower second = AtRest(Vector3.zero, Vector3.forward);
            first.Follow(route);
            second.Follow(route);

            List<Pose> a = Run(first, 30f);
            List<Pose> b = Run(second, 30f);

            Assert.That(b.Count, Is.EqualTo(a.Count));
            for (int i = 0; i < a.Count; i++)
            {
                Assert.That(b[i].Position, Is.EqualTo(a[i].Position));
                Assert.That(b[i].Rotation, Is.EqualTo(a[i].Rotation));
            }
        }

        [Test]
        public void AtRest_RouteBehind_TurnsInPlaceBeforeMoving()
        {
            ShipPursuitFollower follower = AtRest(Vector3.zero, Vector3.forward);
            follower.Follow(Route(ShipRoutePiece.Line(Vector3.zero, Vector3.back * 200f)));

            Assert.That(follower.IsPivoting, Is.True);
            while (follower.IsPivoting)
            {
                Step(follower);
                Assert.That(follower.Position.magnitude, Is.LessThan(0.5f), "A pivot turns in place.");
            }
            Assert.That(Vector3.Angle(follower.Rotation * Vector3.forward, Vector3.back), Is.LessThan(3f));
        }

        // The old player braked to a stop and pivoted whenever a new route did not leave along the bow.
        [Test]
        public void UnderWay_NewRouteBehind_TurnsForwardWithoutStopping()
        {
            ShipPursuitFollower follower = new ShipPursuitFollower();
            follower.SetPose(Vector3.zero, Quaternion.LookRotation(Vector3.forward), MAX_SPEED, 0f);
            Vector3 goal = new Vector3(150f, 0f, -200f);
            follower.Follow(Route(ShipRoutePiece.Line(Vector3.zero, goal)));

            Assert.That(follower.IsPivoting, Is.False);
            float minimumSpeed = float.PositiveInfinity;
            float yawSign = 0f;
            int reversals = 0;
            while (!follower.IsComplete && Vector3.Angle(follower.Rotation * Vector3.forward, goal) > 30f)
            {
                Step(follower);
                minimumSpeed = Mathf.Min(minimumSpeed, follower.Speed);
                float sign = Mathf.Sign(follower.YawRate);
                if (follower.YawRate != 0f && yawSign != 0f && sign != yawSign) reversals++;
                if (follower.YawRate != 0f) yawSign = sign;
            }

            Assert.That(minimumSpeed, Is.GreaterThan(0f), "A ship under way turns through a U-turn.");
            Assert.That(reversals, Is.Zero, "The turn keeps one side.");
            Run(follower, 120f);
            Assert.That(follower.IsComplete, Is.True);
        }

        [Test]
        public void FeasibleArc_IsTrackedClosely()
        {
            float radius = 2f * MAX_SPEED / (ROTATION_SPEED * Mathf.Deg2Rad);
            ShipRoutePiece first = ShipRoutePiece.Line(Vector3.zero, Vector3.forward * 100f);
            ShipRoutePiece arc = ShipRoutePiece.Arc(first.End, Vector3.forward, radius * Mathf.PI * 0.5f, 1f / radius);
            ShipRoutePiece last = ShipRoutePiece.Line(arc.End, arc.End + arc.EndTangent * 100f);
            ShipRoute route = Route(first, arc, last);
            ShipPursuitFollower follower = AtRest(Vector3.zero, Vector3.forward);
            follower.Follow(route);

            List<Pose> poses = Run(follower, 120f);

            Assert.That(follower.IsComplete, Is.True);
            float worst = 0f;
            foreach (Pose pose in poses) worst = Mathf.Max(worst, DistanceToRoute(route, pose.Position));
            Assert.That(worst, Is.LessThan(radius * 0.1f), "Cross-track error stays a small share of the arc.");
        }

        [Test]
        public void Brake_SlowsToAStopAndFinishes()
        {
            ShipPursuitFollower follower = new ShipPursuitFollower();
            follower.SetPose(Vector3.zero, Quaternion.LookRotation(Vector3.forward), MAX_SPEED, 0f);
            follower.Follow(Route(ShipRoutePiece.Line(Vector3.zero, Vector3.forward * 1000f)));
            follower.Brake();

            float previous = follower.Speed;
            while (!follower.IsComplete)
            {
                Step(follower);
                Assert.That(follower.Speed, Is.LessThanOrEqualTo(previous));
                previous = follower.Speed;
            }
            Assert.That(follower.Speed, Is.Zero);
        }

        private static ShipPursuitFollower AtRest(Vector3 position, Vector3 forward)
        {
            ShipPursuitFollower follower = new ShipPursuitFollower();
            follower.SetPose(position, Quaternion.LookRotation(forward), 0f, 0f);
            return follower;
        }

        private static ShipRoute Route(params ShipRoutePiece[] pieces) => new ShipRoute(pieces);

        private static void Step(ShipPursuitFollower follower) =>
            follower.Step(DELTA_TIME, MAX_SPEED, ACCELERATION, ROTATION_SPEED, TURN_ACCELERATION);

        private static List<Pose> Run(ShipPursuitFollower follower, float seconds)
        {
            var poses = new List<Pose>();
            for (float time = 0f; time < seconds && !follower.IsComplete; time += DELTA_TIME)
            {
                Step(follower);
                poses.Add(new Pose(follower.Position, follower.Rotation, follower.Speed, follower.YawRate));
            }
            return poses;
        }

        private static float DistanceToRoute(ShipRoute route, Vector3 position)
        {
            float best = float.PositiveInfinity;
            int piece = 0;
            for (float distance = 0f; distance <= route.Length; distance += 1f)
            {
                Vector3 point = route.EvaluateDistance(distance, ref piece, out _, out _);
                best = Mathf.Min(best, new Vector2(point.x - position.x, point.z - position.z).magnitude);
            }
            return best;
        }

        private readonly struct Pose
        {
            public readonly Vector3 Position;
            public readonly Quaternion Rotation;
            public readonly float Speed;
            public readonly float YawRate;

            public Pose(Vector3 position, Quaternion rotation, float speed, float yawRate)
            {
                Position = position;
                Rotation = rotation;
                Speed = speed;
                YawRate = yawRate;
            }
        }
    }
}
