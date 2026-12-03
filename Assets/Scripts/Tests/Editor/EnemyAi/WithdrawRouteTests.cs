using EmpireAtWar.Battle.EnemyAi;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    // 2026-11-28: retreats went to the nearest held zone in a straight line, through the centre and the zones the enemy
    // held. FindWithdrawPoint now skips a point whose route passes through hostile ground (IsRouteThrough).
    [Category("EnemyAi")]
    public sealed class WithdrawRouteTests
    {
        private static readonly Vector3 CENTRE = Vector3.zero;
        private const float RADIUS = 500f;

        [Test]
        public void RouteAcrossTheCircle_IsThrough()
        {
            Assert.That(EnemyStrategicContextBuilder.IsRouteThrough(new Vector3(0f, 0f, -2400f),
                new Vector3(200f, 0f, 2400f), CENTRE, RADIUS), Is.True);
        }

        [Test]
        public void RoutePastTheCircle_IsNotThrough()
        {
            Assert.That(EnemyStrategicContextBuilder.IsRouteThrough(new Vector3(-2000f, 0f, -1500f),
                new Vector3(-2000f, 0f, 1500f), CENTRE, RADIUS), Is.False);
        }

        [Test]
        public void RouteEndingBeforeTheCircle_IsNotThrough()
        {
            Assert.That(EnemyStrategicContextBuilder.IsRouteThrough(new Vector3(0f, 0f, -2400f),
                new Vector3(0f, 0f, -RADIUS * 2f), CENTRE, RADIUS), Is.False);
        }

        [Test]
        public void RouteLeavingTheCircleItStartsIn_IsNotThrough()
        {
            Assert.That(EnemyStrategicContextBuilder.IsRouteThrough(new Vector3(100f, 0f, 0f),
                new Vector3(0f, 0f, 2400f), CENTRE, RADIUS), Is.False, "The group is leaving the ground it fights on.");
        }

        [Test]
        public void HeightIsIgnored()
        {
            Assert.That(EnemyStrategicContextBuilder.IsRouteThrough(new Vector3(0f, 900f, -2400f),
                new Vector3(0f, -900f, 2400f), CENTRE, RADIUS), Is.True);
        }
    }
}
