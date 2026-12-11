using System.Collections.Generic;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Navigation;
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

        // Battle 2026-12-01 19:07: a Praetor (speed 25, 5°/s) weaved and circled for 95 s on an attack approach that
        // started 123° off its bow at 2 units/s: a crawl-speed floor kept it too fast to make its turn.
        [Test]
        public void SlowTurningShip_RouteFarOffTheBowAtCrawlSpeed_ArrivesWithoutCircling()
        {
            const float SPEED = 25f;
            const float ROTATION = 5f;
            const float TURN_ACCELERATION = 2.5f;
            var follower = new ShipPursuitFollower();
            follower.SetPose(Vector3.zero, Quaternion.LookRotation(Vector3.forward), 2.1f, 0f);
            Vector3 goal = Quaternion.Euler(0f, 123f, 0f) * Vector3.forward * 900f;
            follower.Follow(Route(ShipRoutePiece.Line(Vector3.zero, goal)));

            float turned = 0f;
            int reversals = 0;
            float side = 0f;
            Quaternion previous = follower.Rotation;
            for (float time = 0f; time < 400f && !follower.IsComplete; time += DELTA_TIME)
            {
                follower.Step(DELTA_TIME, SPEED, SPEED / ShipRouteSpeedProfile.SPEED_RAMP_TIME, ROTATION,
                    TURN_ACCELERATION);
                turned += Quaternion.Angle(previous, follower.Rotation);
                previous = follower.Rotation;
                if (Mathf.Abs(follower.YawRate) < 0.5f) continue;
                float sign = Mathf.Sign(follower.YawRate);
                if (side != 0f && sign != side) reversals++;
                side = sign;
            }

            Assert.That(follower.IsComplete, Is.True, "It reaches the end of the route.");
            Assert.That(turned, Is.LessThan(123f + 30f), "One turn onto the route, no circling.");
            Assert.That(reversals, Is.LessThanOrEqualTo(1), "No weaving.");
        }

        [Test]
        public void SlowTurningShip_StartingBesideAStraightRoute_JoinsItWithoutWeaving()
        {
            const float SPEED = 25f;
            const float ROTATION = 5f;
            const float TURN_ACCELERATION = 2.5f;
            var follower = new ShipPursuitFollower();
            follower.SetPose(Vector3.right * 60f, Quaternion.LookRotation(Vector3.forward), SPEED, 0f);
            follower.Follow(Route(ShipRoutePiece.Line(Vector3.zero, Vector3.forward * 3000f)));

            int reversals = 0;
            float side = 0f;
            for (float time = 0f; time < 200f && !follower.IsComplete; time += DELTA_TIME)
            {
                follower.Step(DELTA_TIME, SPEED, SPEED / ShipRouteSpeedProfile.SPEED_RAMP_TIME, ROTATION,
                    TURN_ACCELERATION);
                if (Mathf.Abs(follower.YawRate) < 0.5f) continue;
                float sign = Mathf.Sign(follower.YawRate);
                if (side != 0f && sign != side) reversals++;
                side = sign;
            }

            Assert.That(reversals, Is.LessThanOrEqualTo(2), "Turn in, ease out: no repeated weave.");
            Assert.That(Mathf.Abs(follower.Position.x), Is.LessThan(10f), "It settles on the route.");
        }

        // Battle 2026-12-01 20:00: an Acclamator at 46/s re-ordered to a point 47 behind it flickered between "past the
        // end" and turning, then looped ~100 around it.
        [Test]
        public void UnderWay_GoalJustBehindInsideTheTurningCircle_BrakesAndTurnsInPlace()
        {
            const float SPEED = 46f;
            const float ROTATION = 30f;
            var follower = new ShipPursuitFollower();
            follower.SetPose(Vector3.zero, Quaternion.LookRotation(Vector3.forward), SPEED, 0f);
            Vector3 goal = Quaternion.Euler(0f, 131f, 0f) * Vector3.forward * 47f;
            follower.Follow(Route(ShipRoutePiece.Line(Vector3.zero, goal)));

            float travelled = 0f;
            Vector3 previous = follower.Position;
            for (float time = 0f; time < 60f && !follower.IsComplete; time += DELTA_TIME)
            {
                follower.Step(DELTA_TIME, SPEED, SPEED / ShipRouteSpeedProfile.SPEED_RAMP_TIME, ROTATION, 60f);
                travelled += Vector3.Distance(previous, follower.Position);
                previous = follower.Position;
            }

            Assert.That(follower.IsComplete, Is.True);
            Assert.That(Vector3.Distance(follower.Position, goal), Is.LessThanOrEqualTo(ShipPursuitFollower.SNAP_DISTANCE),
                "It reaches the goal instead of stopping facing away.");
            Assert.That(travelled, Is.LessThan(130f), "Brake, turn, go: no loop around the goal.");
        }

        // Battle 2026-12-05 13:24: ships a few units past their goal flickered between stopping and turning back as their
        // braking speed shrank the "near the end" radius, crept on, then turned 180° and came back (716 such turns).
        [Test]
        public void UnderWay_JustPastTheEnd_StopsAheadWithoutTurningBack()
        {
            const float SPEED = 10f;
            const float ROTATION = 30f;
            var follower = new ShipPursuitFollower();
            follower.SetPose(Vector3.forward * 5f, Quaternion.LookRotation(Vector3.forward), SPEED, 0f);
            follower.Follow(Route(ShipRoutePiece.Line(Vector3.back * 10f, Vector3.zero)));

            float turned = 0f;
            Quaternion previous = follower.Rotation;
            for (float time = 0f; time < 60f && !follower.IsComplete; time += DELTA_TIME)
            {
                follower.Step(DELTA_TIME, SPEED, SPEED / ShipRouteSpeedProfile.SPEED_RAMP_TIME, ROTATION, 60f);
                turned += Quaternion.Angle(previous, follower.Rotation);
                previous = follower.Rotation;
            }

            Assert.That(follower.IsComplete, Is.True);
            Assert.That(turned, Is.LessThan(1f), "It stops past the end instead of turning back.");
            Assert.That(follower.Position.z, Is.GreaterThan(5f), "It brakes ahead, on its heading.");
        }

        [Test]
        public void Bend_SteersOffTheRouteTowardTheBendHeading()
        {
            ShipPursuitFollower follower = Cruising();
            follower.SetBend(Vector3.right);

            Run(follower, 2f);

            Assert.That(follower.HasBend, Is.True);
            Assert.That(follower.Position.x, Is.GreaterThan(0f));
            Assert.That((follower.Rotation * Vector3.forward).x, Is.GreaterThan(0f), "the hull turned right");
        }

        [Test]
        public void Bend_AtRest_IsIgnored()
        {
            ShipPursuitFollower follower = AtRest(Vector3.zero, Vector3.forward);
            follower.Follow(Route(ShipRoutePiece.Line(Vector3.zero, Vector3.forward * 500f)));

            follower.SetBend(Vector3.right);

            Assert.That(follower.HasBend, Is.False, "a bend at rest turned the hull in place");
        }

        [Test]
        public void NewRoute_DropsTheBend()
        {
            ShipPursuitFollower follower = Cruising();
            follower.SetBend(Vector3.right);

            follower.Follow(Route(ShipRoutePiece.Line(follower.Position, follower.Position + Vector3.forward * 500f)));

            Assert.That(follower.HasBend, Is.False);
        }

        [Test]
        public void Brake_DropsTheBend()
        {
            ShipPursuitFollower follower = Cruising();
            follower.SetBend(Vector3.right);

            follower.Brake();

            Assert.That(follower.HasBend, Is.False);
        }

        [Test]
        public void LastStretch_DropsTheBend()
        {
            ShipPursuitFollower follower = Cruising(routeLength: 40f);
            follower.SetBend(Vector3.right);

            Step(follower);

            Assert.That(follower.IsOnLastStretch, Is.True);
            Assert.That(follower.HasBend, Is.False);
        }

        // Plan Ship_Avoidance_NOrca, rule 9: an avoidance speed cap of 0 arrives as the step's max speed.
        [Test]
        public void SpeedCapOfZero_WaitsMidRoute_ThenGoesWhenTheCapLifts()
        {
            ShipPursuitFollower follower = Cruising();

            for (float time = 0f; time < 2f * ShipRouteSpeedProfile.SPEED_RAMP_TIME; time += DELTA_TIME)
            {
                follower.Step(DELTA_TIME, 0f, ACCELERATION, ROTATION_SPEED, TURN_ACCELERATION);
            }
            Vector3 waitingAt = follower.Position;
            follower.Step(DELTA_TIME, 0f, ACCELERATION, ROTATION_SPEED, TURN_ACCELERATION);

            Assert.That(follower.Speed, Is.EqualTo(0f));
            Assert.That(follower.IsComplete, Is.False, "A capped ship pauses its route, it does not finish it.");
            Assert.That(follower.Position, Is.EqualTo(waitingAt));

            Run(follower, 60f);

            Assert.That(follower.IsComplete, Is.True);
            Assert.That(Vector3.Distance(follower.Position, Vector3.forward * 500f),
                Is.LessThanOrEqualTo(ShipPursuitFollower.SNAP_DISTANCE));
        }

        private static ShipPursuitFollower Cruising(float routeLength = 500f)
        {
            var follower = new ShipPursuitFollower();
            follower.SetPose(Vector3.zero, Quaternion.LookRotation(Vector3.forward), MAX_SPEED, 0f);
            follower.Follow(Route(ShipRoutePiece.Line(Vector3.zero, Vector3.forward * routeLength)));
            return follower;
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
