using DG.Tweening;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Navigation;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Movement
{
    // Plan Ship_Speed_Planning_SIPP, rule 5: the movement player flies a speed plan along its route, heading untouched.
    [Category("Navigation")]
    public sealed class ShipSpeedPlanFollowTests
    {
        private const float SPEED = 35f;
        private const float ROTATION_SPEED = 15f;
        private const float TURN_ACCELERATION = 10f;
        private const float FRAME = 0.02f;

        [Test]
        public void PlanThatWaits_StopsOnTheRouteWithoutTurning_ThenGoes()
        {
            var root = new GameObject("Waiting ship");
            var body = new GameObject("Body");
            body.transform.SetParent(root.transform, false);
            var motion = new ShipMovementTweenPlayer(root.transform, body.transform, root.AddComponent<LineRenderer>(),
                Ease.Linear);
            try
            {
                var route = new ShipRoute(new[] { ShipRoutePiece.Line(Vector3.zero, Vector3.forward * 1000f) });
                motion.PlayPath(new ShipNavigationPlan(route, Vector3.forward * 1000f, null, 0f, 1000f / SPEED), SPEED,
                    ROTATION_SPEED, TURN_ACCELERATION, 0f, null);
                for (float t = 0f; t < 5f; t += FRAME) motion.Tick(FRAME);
                // Plan: brake to a stop now, wait 10 s, then accelerate on.
                var plan = new ShipSpeedProfile(route, motion.RouteDistance, motion.CurrentSpeed);
                float acceleration = motion.RouteAcceleration;
                plan.Add(motion.CurrentSpeed / acceleration, -acceleration);
                plan.WaitUntil(plan.EndTime + 10f);
                plan.Add(SPEED / acceleration, acceleration);
                motion.SetSpeedPlan(motion.AvoidanceRevision, plan);
                Quaternion heading = root.transform.rotation;

                bool pivoted = false;
                float slowest = float.MaxValue;
                for (float t = 0f; t < 25f; t += FRAME)
                {
                    motion.Tick(FRAME);
                    pivoted |= motion.IsTurningToRoute;
                    slowest = Mathf.Min(slowest, motion.CurrentSpeed);
                }

                Assert.That(pivoted, Is.False, "A ship waiting on its plan never pivots.");
                Assert.That(Quaternion.Angle(heading, root.transform.rotation), Is.LessThan(1f));
                Assert.That(slowest, Is.LessThan(ShipPursuitFollower.PIVOT_SPEED), "It stopped to wait.");
                Assert.That(motion.CurrentSpeed, Is.GreaterThan(SPEED * 0.5f), "It went on when the plan said so.");
            }
            finally
            {
                motion.Release();
                Object.DestroyImmediate(root);
            }
        }
    }
}
