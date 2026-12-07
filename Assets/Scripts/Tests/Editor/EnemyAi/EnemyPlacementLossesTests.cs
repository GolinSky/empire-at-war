using EmpireAtWar.Battle.EnemyAi;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    // Run I (2026-12-08): the structure placement service's loss memory became its own class; these pin its rules.
    [Category("EnemyAi")]
    public sealed class EnemyPlacementLossesTests
    {
        private const float PLACEMENT_RADIUS = 50f;
        private const float STATION_RADIUS = 100f;

        [Test]
        public void DestroyedPosition_ExcludesPointsWithinThePlacementRadius()
        {
            var losses = new EnemyPlacementLosses(PLACEMENT_RADIUS, STATION_RADIUS);
            losses.RecordDestroyed(Vector3.zero);

            Assert.That(losses.IsNearRecentDestroyedPosition(Vector3.right * (PLACEMENT_RADIUS * 0.9f)), Is.True);
            Assert.That(losses.IsNearRecentDestroyedPosition(Vector3.right * (PLACEMENT_RADIUS * 1.1f)), Is.False);
            Assert.That(losses.GetNearestDestroyedDistance(Vector3.forward * 30f), Is.EqualTo(30f).Within(0.001f));
        }

        [Test]
        public void DestroyedPositions_KeepOnlyTheMostRecentTen()
        {
            var losses = new EnemyPlacementLosses(PLACEMENT_RADIUS, STATION_RADIUS);
            for (int i = 0; i <= 10; i++)
            {
                losses.RecordDestroyed(Vector3.right * (i * 1000f));
            }

            Assert.That(losses.IsNearRecentDestroyedPosition(Vector3.zero), Is.False, "The oldest point is forgotten.");
            Assert.That(losses.IsNearRecentDestroyedPosition(Vector3.right * 10000f), Is.True);
        }

        [Test]
        public void LostBase_ClosesItsAreaUntilCleared()
        {
            var losses = new EnemyPlacementLosses(PLACEMENT_RADIUS, STATION_RADIUS);
            Assert.That(losses.BaseLostAt, Is.EqualTo(float.NegativeInfinity));

            losses.RecordBaseLost(Vector3.zero, 12f);

            Assert.That(losses.BaseLostAt, Is.EqualTo(12f));
            Assert.That(losses.IsInLostBaseArea(Vector3.right * STATION_RADIUS), Is.True);
            Assert.That(losses.IsInLostBaseArea(Vector3.right * 5000f), Is.False);

            losses.Clear();

            Assert.That(losses.IsInLostBaseArea(Vector3.right * STATION_RADIUS), Is.False);
            Assert.That(losses.BaseLostAt, Is.EqualTo(float.NegativeInfinity));
        }
    }
}
