using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Navigation;
using DG.Tweening;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Movement
{
    [Category("Navigation")]
    public sealed class ShipRotationKinematicsTests
    {
        [TestCase(0.25f)]
        [TestCase(0.4f)]
        public void RouteSpeed_ReductionBrakesWithoutSnappingSpeed(float coefficient)
        {
            GameObject root = new GameObject("Moving ship");
            GameObject body = new GameObject("Body");
            body.transform.SetParent(root.transform);
            ShipMovementTweenPlayer motion = new ShipMovementTweenPlayer(root.transform,
                body.transform, root.AddComponent<LineRenderer>(), Ease.Linear);
            try
            {
                ShipRoute route = new ShipRoute(new[]
                {
                    ShipRoutePiece.Line(Vector3.zero, Vector3.forward * 1000f)
                });
                motion.PlayPath(new ShipNavigationPlan(route, Vector3.forward * 1000f,
                    null, 0f, 100f), 10f, 90f, 90f, 0f, null);
                for (int i = 0; i < 30; i++) motion.Tick(0.1f);
                Vector3 before = root.transform.position;
                float beforeSpeed = motion.CurrentSpeed;

                motion.SetRouteSpeed(10f * coefficient);
                Assert.That(motion.CurrentSpeed, Is.EqualTo(beforeSpeed));
                motion.Tick(0.1f);

                Assert.That(Vector3.Distance(before, root.transform.position),
                    Is.GreaterThan(coefficient));
                Assert.That(motion.CurrentSpeed, Is.LessThan(beforeSpeed));
                for (int i = 0; i < 100; i++) motion.Tick(0.1f);
                Assert.That(motion.CurrentSpeed, Is.LessThanOrEqualTo(10f * coefficient + 0.001f));
            }
            finally
            {
                motion.Release();
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void RouteSpeed_ZeroPausesAndPositiveSpeedResumesTheOrder()
        {
            GameObject root = new GameObject("Disabled ship");
            GameObject body = new GameObject("Body");
            body.transform.SetParent(root.transform);
            ShipMovementTweenPlayer motion = new ShipMovementTweenPlayer(root.transform,
                body.transform, root.AddComponent<LineRenderer>(), Ease.Linear);
            bool completed = false;
            try
            {
                ShipRoute route = new ShipRoute(new[]
                {
                    ShipRoutePiece.Line(Vector3.zero, Vector3.forward * 1000f)
                });
                motion.PlayPath(new ShipNavigationPlan(route, Vector3.forward * 1000f,
                    null, 0f, 100f), 10f, 90f, 90f, 0f, () => completed = true);
                for (int i = 0; i < 30; i++) motion.Tick(0.1f);
                float beforeSpeed = motion.CurrentSpeed;
                motion.SetRouteSpeed(0f);
                Assert.That(motion.CurrentSpeed, Is.EqualTo(beforeSpeed));
                for (int i = 0; i < 30; i++) motion.Tick(0.1f);
                Vector3 stopped = root.transform.position;
                motion.Tick(1f);
                Assert.That(root.transform.position, Is.EqualTo(stopped));
                Assert.That(motion.CurrentSpeed, Is.Zero.Within(0.0001f));
                Assert.That(completed, Is.False);
                motion.SetRouteSpeed(10f);
                motion.Tick(0.1f);
                Assert.That(root.transform.position.z, Is.GreaterThan(stopped.z));
                Assert.That(motion.CurrentSpeed, Is.GreaterThan(0f));
                motion.SetRouteSpeed(0f);
                motion.BrakeForReplan();
                for (int i = 0; i < 30; i++) motion.Tick(0.1f);
                Assert.That(motion.IsBraking, Is.False);
                Assert.That(motion.HasMomentum, Is.False);
                Assert.That(completed, Is.False);
            }
            finally
            {
                motion.Release();
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void BrakeForReplan_ContinuesAlongRouteUntilMomentumIsGone()
        {
            GameObject root = new GameObject("Moving ship");
            GameObject body = new GameObject("Body");
            body.transform.SetParent(root.transform);
            ShipMovementTweenPlayer motion = new ShipMovementTweenPlayer(root.transform,
                body.transform, root.AddComponent<LineRenderer>(), Ease.Linear);
            bool completed = false;
            try
            {
                ShipRoute route = new ShipRoute(new[]
                {
                    ShipRoutePiece.Line(Vector3.zero, Vector3.forward * 1000f)
                });
                motion.PlayPath(new ShipNavigationPlan(route, Vector3.forward * 1000f,
                    null, 0f, 100f), 10f, 90f, 90f, 0f, () => completed = true);
                for (int i = 0; i < 30; i++) motion.Tick(0.1f);
                float before = root.transform.position.z;

                motion.BrakeForReplan();
                motion.Tick(0.1f);

                Assert.That(root.transform.position.z - before, Is.InRange(0.8f, 1f));
                Assert.That(motion.IsBraking, Is.True);
                for (int i = 0; i < 20; i++) motion.Tick(0.1f);
                Assert.That(motion.IsBraking, Is.False);
                Assert.That(motion.HasMomentum, Is.False);
                Assert.That(completed, Is.False, "Braking is not arrival at the old destination.");
                Vector3 stopped = root.transform.position;
                motion.Tick(0.1f);
                Assert.That(root.transform.position, Is.EqualTo(stopped));
            }
            finally
            {
                motion.Release();
                Object.DestroyImmediate(root);
            }
        }

        // Pursuit (W8-k): the hull follows the arc closely rather than locked on its tangent; it still never stops at
        // a corner and ends on the route's end point.
        [Test]
        public void ArcRoute_CompletesWithoutCornerStops()
        {
            GameObject root = new GameObject("Curving ship");
            GameObject body = new GameObject("Body");
            body.transform.SetParent(root.transform);
            ShipMovementTweenPlayer motion = new ShipMovementTweenPlayer(root.transform,
                body.transform, root.AddComponent<LineRenderer>(), Ease.Linear);
            ShipRoutePiece arc = ShipRoutePiece.Arc(Vector3.forward * 10f,
                Vector3.forward, Mathf.PI * 5f, 0.1f);
            ShipRoute route = new ShipRoute(new[]
            {
                ShipRoutePiece.Line(Vector3.zero, arc.Start),
                arc,
                ShipRoutePiece.Line(arc.End, arc.End + arc.EndTangent * 10f)
            });
            bool completed = false;
            try
            {
                // Pursuit obeys yaw acceleration (the removed arc tracking ignored it): a hull that reaches its
                // turn rate within a second follows this arc.
                motion.PlayPath(new ShipNavigationPlan(route, route.Pieces[2].End,
                    null, 0f, 10f), 10f, 90f, 90f, 10f, () => completed = true);
                float minimumMovingSpeed = float.PositiveInfinity;
                for (int i = 0; i < 1000 && !completed; i++)
                {
                    motion.Tick(0.02f);
                    if (root.transform.position.z > 9f && root.transform.position.x < 11f)
                        minimumMovingSpeed = Mathf.Min(minimumMovingSpeed, motion.CurrentSpeed);
                }
                Assert.That(completed, Is.True);
                Assert.That(minimumMovingSpeed, Is.GreaterThan(0f), "No stop at the arc's corners.");
                Assert.That(Vector3.Distance(root.transform.position, route.Pieces[2].End),
                    Is.LessThan(0.001f));
            }
            finally
            {
                motion.Release();
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void ReplanOntoTightArc_BrakesFromCurrentSpeedWithoutSnappingHeading()
        {
            GameObject root = new GameObject("Replanning ship");
            GameObject body = new GameObject("Body");
            body.transform.SetParent(root.transform);
            ShipMovementTweenPlayer motion = new ShipMovementTweenPlayer(root.transform,
                body.transform, root.AddComponent<LineRenderer>(), Ease.Linear);
            try
            {
                ShipRoute straight = new ShipRoute(new[]
                {
                    ShipRoutePiece.Line(Vector3.zero, Vector3.forward * 1000f)
                });
                motion.PlayPath(new ShipNavigationPlan(straight, Vector3.forward * 1000f,
                    null, 0f, 100f), 10f, 30f, 30f, 0f, null);
                for (int i = 0; i < 100; i++) motion.Tick(0.02f);
                float beforeSpeed = motion.CurrentSpeed;
                Quaternion beforeRotation = root.transform.rotation;
                ShipRoutePiece arc = ShipRoutePiece.Arc(root.transform.position,
                    root.transform.forward, 20f, 0.2f);
                ShipRoute curved = new ShipRoute(new[]
                {
                    arc, ShipRoutePiece.Line(arc.End, arc.End + arc.EndTangent * 30f)
                });
                bool completed = false;
                motion.PlayPath(new ShipNavigationPlan(curved, curved.Pieces[1].End,
                    null, 0f, 10f), 10f, 30f, 30f, 0f, () => completed = true);

                Assert.That(motion.CurrentSpeed, Is.EqualTo(beforeSpeed));
                motion.Tick(0.02f);

                Assert.That(motion.CurrentSpeed, Is.LessThan(beforeSpeed));
                Assert.That(motion.CurrentSpeed, Is.GreaterThan(30f * Mathf.Deg2Rad / 0.2f));
                Assert.That(Quaternion.Angle(beforeRotation, root.transform.rotation),
                    Is.LessThanOrEqualTo(30f * 0.02f + 0.01f));
                bool reachedLine = false;
                for (int i = 0; i < 3000 && !completed; i++)
                {
                    beforeRotation = root.transform.rotation;
                    motion.Tick(0.02f);
                    Assert.That(Quaternion.Angle(beforeRotation, root.transform.rotation),
                        Is.LessThanOrEqualTo(30f * 0.02f + 0.01f), $"Frame {i}");
                    reachedLine |= Vector3.Dot(root.transform.position - arc.End, arc.EndTangent) > 1f;
                }
                Assert.That(reachedLine, Is.True);
                Assert.That(completed, Is.True, "Heading recovery must resume and complete the route.");
                // Pursuit aims at the end point on the last stretch, so the hull ends along the route, not on its
                // exact final tangent (W8-k).
                Assert.That(Vector3.Angle(root.transform.forward, arc.EndTangent), Is.LessThan(5f));
            }
            finally
            {
                motion.Release();
                Object.DestroyImmediate(root);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ZeroTurnDuration_AlignsActualHullBeforeMoving(bool brakeDuringTurn)
        {
            var root = new GameObject("Misaligned ship");
            var body = new GameObject("Body");
            body.transform.SetParent(root.transform);
            var motion = new ShipMovementTweenPlayer(root.transform, body.transform,
                root.AddComponent<LineRenderer>(), Ease.Linear);
            try
            {
                var route = new ShipRoute(new[] { ShipRoutePiece.Line(Vector3.zero, Vector3.right * 20f) });
                bool completed = false;
                motion.PlayPath(new ShipNavigationPlan(route, Vector3.right * 20f,
                    null, 0f, 10f), 10f, 30f, 30f, 0f, () => completed = true);
                motion.Tick(0.02f);
                Assert.That(root.transform.position, Is.EqualTo(Vector3.zero));
                Assert.That(Vector3.Angle(root.transform.forward, Vector3.right), Is.GreaterThan(80f));
                if (brakeDuringTurn) motion.BrakeForReplan();
                for (int i = 0; i < 1000 && !completed; i++)
                {
                    Quaternion before = root.transform.rotation;
                    motion.Tick(0.02f);
                    Assert.That(Quaternion.Angle(before, root.transform.rotation), Is.LessThanOrEqualTo(0.61f));
                    if (brakeDuringTurn)
                    {
                        Assert.That(root.transform.position, Is.EqualTo(Vector3.zero));
                        Assert.That(motion.IsBraking, Is.False);
                        Assert.That(motion.HasMomentum, Is.False);
                        break;
                    }
                }
                Assert.That(completed, Is.EqualTo(!brakeDuringTurn));
            }
            finally
            {
                motion.Release();
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void CalculateMinimumTurnRadius_UsesSpeedAndAngularRate()
        {
            float radius = ShipRotationKinematics.CalculateMinimumTurnRadius(
                10f,
                90f);

            Assert.That(radius, Is.EqualTo(10f / (Mathf.PI * 0.5f)).Within(0.001f));
        }

        [Test]
        public void StepYaw_AcceleratesWithoutExceedingMaxRate()
        {
            float angularVelocity = 0f;
            Quaternion result = ShipRotationKinematics.StepYaw(
                Quaternion.identity,
                Vector3.back,
                ref angularVelocity,
                15f,
                5f,
                1f);

            Assert.That(Mathf.Abs(angularVelocity), Is.EqualTo(5f).Within(0.01f));
            Assert.That(Quaternion.Angle(Quaternion.identity, result),
                Is.EqualTo(5f).Within(0.01f));
        }

        [Test]
        public void StepYaw_ReachesTargetWithoutOvershoot()
        {
            Quaternion rotation = Quaternion.identity;
            float angularVelocity = 0f;
            float previousError = 90f;
            for (int i = 0; i < 500; i++)
            {
                rotation = ShipRotationKinematics.StepYaw(
                    rotation,
                    Vector3.right,
                    ref angularVelocity,
                    30f,
                    30f,
                    0.02f);
                float error = Vector3.Angle(rotation * Vector3.forward,
                    Vector3.right);
                Assert.That(error, Is.LessThanOrEqualTo(previousError + 0.01f));
                Assert.That(Mathf.Abs(angularVelocity), Is.LessThanOrEqualTo(30f));
                previousError = error;
            }

            Assert.That(previousError, Is.LessThan(0.1f));
        }

        [Test]
        public void StepYaw_TargetCrossingAsternMidTurnDoesNotReverseTheTurn()
        {
            // Turning right toward a point 170 degrees right; the target then crosses astern to 170 degrees left.
            Quaternion rotation = Quaternion.identity;
            float angularVelocity = 0f;
            Vector3 rightAstern = Quaternion.Euler(0f, 170f, 0f) * Vector3.forward;
            for (int i = 0; i < 10; i++)
                rotation = ShipRotationKinematics.StepYaw(rotation, rightAstern, ref angularVelocity, 30f, 30f, 0.1f);
            Assert.That(angularVelocity, Is.GreaterThan(0f));
            // The hull is ~15 degrees right now: this target lies ~170 degrees to its left.
            Vector3 crossed = Quaternion.Euler(0f, -155f, 0f) * Vector3.forward;
            Assert.That(Vector3.SignedAngle(rotation * Vector3.forward, crossed, Vector3.up), Is.LessThan(-150f));

            for (int i = 0; i < 400 && angularVelocity != 0f; i++)
            {
                rotation = ShipRotationKinematics.StepYaw(rotation, crossed, ref angularVelocity, 30f, 30f, 0.1f);
                Assert.That(angularVelocity, Is.GreaterThanOrEqualTo(0f), "The turn keeps its side.");
            }

            Assert.That(Vector3.Angle(rotation * Vector3.forward, crossed), Is.LessThan(0.1f));
        }

        [Test]
        public void GetRemainingYaw_ReversesOnlyWhenTheOtherSideIsShort()
        {
            Vector3 leftAstern = Quaternion.Euler(0f, -170f, 0f) * Vector3.forward;
            Vector3 leftAbeam = Quaternion.Euler(0f, -100f, 0f) * Vector3.forward;

            Assert.That(ShipRotationKinematics.GetRemainingYaw(Vector3.forward, leftAstern, 10f),
                Is.EqualTo(190f).Within(0.01f), "Turning right: keeps turning right past 180 degrees.");
            Assert.That(ShipRotationKinematics.GetRemainingYaw(Vector3.forward, leftAstern, 0f),
                Is.EqualTo(-170f).Within(0.01f), "Not turning: the shorter side.");
            Assert.That(ShipRotationKinematics.GetRemainingYaw(Vector3.forward, leftAbeam, 10f),
                Is.EqualTo(-100f).Within(0.01f), "Under the committed limit: reverses.");
        }

        [Test]
        public void CalculateBankFromYawRate_TracksActualTurnRate()
        {
            float bank = ShipRotationKinematics.CalculateBankFromYawRate(
                15f,
                30f,
                20f);

            Assert.That(bank, Is.EqualTo(-10f).Within(0.001f));
        }

        [Test]
        public void CalculateTurnDuration_UsesDegreesPerSecond()
        {
            float duration = ShipRotationKinematics.CalculateTurnDuration(
                Quaternion.identity,
                Vector3.back,
                15f);

            Assert.That(duration, Is.EqualTo(12f).Within(0.01f));
        }

    }
}
