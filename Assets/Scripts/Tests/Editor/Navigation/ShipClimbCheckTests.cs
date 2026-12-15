using EmpireAtWar.Battle.Navigation;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Movement
{
    /// <summary>Plan Ship_Height_Separation HS2: a height change is clear of map obstacles in its swept band and of
    /// the map floor.</summary>
    [Category("Navigation")]
    public sealed class ShipClimbCheckTests
    {
        private const float HALF_LENGTH = 20f;
        private const float HALF_WIDTH = 8f;
        private const float NO_FLOOR = float.NegativeInfinity;

        private static ShipHullBox HullAt(float x, float z) =>
            new ShipHullBox(new Vector2(x, z), Vector2.up, HALF_LENGTH, HALF_WIDTH);

        [TestCase(-120f, true)]
        [TestCase(-100f, false)]
        [TestCase(-90f, false)]
        public void Floor_HullMustStayAboveIt(float floor, bool expectedClear)
        {
            Assert.That(ShipClimbCheck.IsClear(HullAt(0f, 0f), new ShipHullSpan(-100f, -80f),
                new ObstacleContact[0], floor), Is.EqualTo(expectedClear));
        }

        [Test]
        public void ObstacleBand_ContainingTheSweptSpanOrInsideIt_Blocks_AboveIt_DoesNot()
        {
            var swept = new ShipHullSpan(-50f, 50f);

            Assert.That(ShipClimbCheck.IsClear(HullAt(0f, 0f), swept,
                new[] { new ObstacleContact(Vector3.zero, 10f, false, -200f, 200f) }, NO_FLOOR), Is.False,
                "The band contains the swept span.");
            Assert.That(ShipClimbCheck.IsClear(HullAt(0f, 0f), swept,
                new[] { new ObstacleContact(Vector3.zero, 10f, false, -10f, 10f) }, NO_FLOOR), Is.False,
                "The swept span contains the band.");
            Assert.That(ShipClimbCheck.IsClear(HullAt(0f, 0f), swept,
                new[] { new ObstacleContact(Vector3.zero, 10f, false, 100f, 200f) }, NO_FLOOR), Is.True,
                "The band lies above the swept span.");
        }

        [Test]
        public void Obstacle_ApartInThePlane_OrAShip_IsIgnored()
        {
            var swept = new ShipHullSpan(-50f, 50f);

            Assert.That(ShipClimbCheck.IsClear(HullAt(0f, 0f), swept,
                new[] { new ObstacleContact(new Vector3(100f, 0f, 0f), 10f, false) }, NO_FLOOR), Is.True);
            Assert.That(ShipClimbCheck.IsClear(HullAt(0f, 0f), swept,
                new[] { new ObstacleContact(Vector3.zero, 10f, true) }, NO_FLOOR), Is.True,
                "Ship contacts are not map obstacles.");
        }

        // A ship flying at -241 climbs 130 units: its hull enters the asteroid field band (-150..110), but only where a
        // field is.
        [Test]
        public void ShipAtMinus241ClimbingIntoTheFieldBand_IsBlockedOnlyWhereTheFieldIs()
        {
            const float HEIGHT = -241f;
            const float HULL_HALF_HEIGHT = 30f;
            var field = new ObstacleContact(new Vector3(200f, 0f, 0f), 50f, false, -150f, 110f);
            var level = new ShipHullSpan(HEIGHT - HULL_HALF_HEIGHT, HEIGHT + HULL_HALF_HEIGHT);
            var climb = new ShipHullSpan(HEIGHT - HULL_HALF_HEIGHT, HEIGHT + 130f + HULL_HALF_HEIGHT);
            ObstacleContact[] obstacles = { field };

            Assert.That(ShipClimbCheck.IsClear(HullAt(200f, 0f), climb, obstacles, NO_FLOOR), Is.False);
            Assert.That(ShipClimbCheck.IsClear(HullAt(0f, 0f), climb, obstacles, NO_FLOOR), Is.True);
            Assert.That(ShipClimbCheck.IsClear(HullAt(200f, 0f), level, obstacles, NO_FLOOR), Is.True,
                "Without the climb the hull passes under the field.");
        }

        [Test]
        public void Route_ObstacleInsideTheStretchBlocks_BeyondToDistanceItDoesNot()
        {
            var route = new ShipRoute(new[]
            {
                ShipRoutePiece.Line(new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, 1000f))
            });
            var swept = new ShipHullSpan(-50f, 50f);
            ObstacleContact[] obstacles = { new ObstacleContact(new Vector3(0f, 0f, 500f), 20f, false) };

            Assert.That(ShipClimbCheck.IsClear(route, 0f, 600f, HALF_LENGTH, HALF_WIDTH, swept, obstacles, NO_FLOOR),
                Is.False);
            Assert.That(ShipClimbCheck.IsClear(route, 0f, 400f, HALF_LENGTH, HALF_WIDTH, swept, obstacles, NO_FLOOR),
                Is.True);
            Assert.That(ShipClimbCheck.IsClear(route, 600f, 2000f, HALF_LENGTH, HALF_WIDTH, swept, obstacles, NO_FLOOR),
                Is.True, "Behind the stretch, distances clamped to the route.");
        }

        // A disc off a rotated box's corner: inside the box's padded extents on both axes, yet outside the corner.
        [Test]
        public void OverlapsDisc_NearARotatedCornerButOutside_IsFalse()
        {
            Vector2 forward = new Vector2(1f, 1f).normalized;
            var side = new Vector2(forward.y, -forward.x);
            var box = new ShipHullBox(Vector2.zero, forward, 10f, 5f);
            // Box frame (12, 7): 2 units past the corner on each axis, 2.83 from the corner.
            Vector2 center = forward * 12f + side * 7f;

            Assert.That(box.OverlapsDisc(center, 2.5f), Is.False);
            Assert.That(box.OverlapsDisc(center, 3f), Is.True);
            Assert.That(box.OverlapsDisc(forward * 9f, 0.5f), Is.True, "A disc inside the box.");
        }
    }
}
