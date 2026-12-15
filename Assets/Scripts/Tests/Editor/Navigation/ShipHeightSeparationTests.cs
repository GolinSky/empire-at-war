using System.Collections.Generic;
using EmpireAtWar.Battle.Navigation;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Movement
{
    /// <summary>Plan Ship_Height_Separation HS3: who shifts height when hulls meet, to which side, when it returns.</summary>
    [Category("Navigation")]
    public sealed class ShipHeightSeparationTests
    {
        private const float CLIMB_RATE = 30f;
        private const float SPEED = 20f;
        private const float HALF_THICKNESS = 20f;
        private const float ROUTE_LENGTH = 2000f;
        private const float PLAN_SECONDS = 30f;
        private const float NO_FLOOR = float.NegativeInfinity;
        private const float MARGIN = ShipHeightSeparation.SEPARATION_MARGIN;
        // Two equal hulls on one height: either shift is one hull thickness (partner top − own bottom) plus the margin.
        private const float EQUAL_SHIFT = 2f * HALF_THICKNESS + MARGIN;
        private static readonly Vector2 _north = Vector2.up;
        private static readonly Vector2 _south = Vector2.down;
        private static readonly ObstacleContact[] _noObstacles = new ObstacleContact[0];

        [Test]
        public void HeadOn_OnlyTheSmallerShifts()
        {
            var ships = new List<ShipHeightSeparationShip>
            {
                Flying(1, 0f, 0f, _north, 100f, 20f),
                Flying(2, 0f, 170f, _south, 50f, 10f)
            };

            IReadOnlyList<ShipHeightSeparationResult> results = Assign(ships);

            Assert.That(results[0].Target, Is.EqualTo(0f), "The larger ship keeps its height.");
            Assert.That(results[1].Target, Is.EqualTo(EQUAL_SHIFT).Within(0.001f), "Equal shifts: up.");
            Assert.That(results[1].Outcome, Is.EqualTo(ShipHeightOutcome.Shifted));
            Assert.That(results[1].PartnerIndex, Is.EqualTo(0));
        }

        [Test]
        public void EqualHulls_TheLowerEntityIdShifts()
        {
            ShipHeightSeparationShip first = Flying(1, 0f, 0f, _north, 50f, 10f);
            first.EntityId = 9;
            ShipHeightSeparationShip second = Flying(2, 0f, 120f, _south, 50f, 10f);
            second.EntityId = 5;

            IReadOnlyList<ShipHeightSeparationResult> results = Assign(new List<ShipHeightSeparationShip> { first, second });

            Assert.That(results[0].Target, Is.EqualTo(0f));
            Assert.That(results[1].Target, Is.Not.EqualTo(0f), "Entity id 5 yields to entity id 9.");
        }

        [Test]
        public void FlyingMeetsStanding_TheFlyingShipShifts_EvenWhenLarger()
        {
            var ships = new List<ShipHeightSeparationShip>
            {
                Flying(1, 0f, 0f, _north, 100f, 20f),
                Standing(2, 0f, 140f, 30f, 10f, -HALF_THICKNESS, HALF_THICKNESS)
            };

            IReadOnlyList<ShipHeightSeparationResult> results = Assign(ships);

            Assert.That(results[0].Target, Is.Not.EqualTo(0f));
            Assert.That(results[1].Target, Is.EqualTo(0f));
            Assert.That(results[1].Outcome, Is.EqualTo(ShipHeightOutcome.None));
        }

        [Test]
        public void TwoStandingHullsInContact_NobodyShifts()
        {
            var ships = new List<ShipHeightSeparationShip>
            {
                Standing(1, 0f, 0f, 100f, 20f, -HALF_THICKNESS, HALF_THICKNESS),
                Standing(2, 0f, 120f, 50f, 10f, -HALF_THICKNESS, HALF_THICKNESS)
            };

            IReadOnlyList<ShipHeightSeparationResult> results = Assign(ships);

            Assert.That(results[0].Outcome, Is.EqualTo(ShipHeightOutcome.None));
            Assert.That(results[1].Outcome, Is.EqualTo(ShipHeightOutcome.None));
            Assert.That(results[0].Target, Is.EqualTo(0f));
            Assert.That(results[1].Target, Is.EqualTo(0f));
        }

        [Test]
        public void HullsAlreadyOverlapping_ShiftAtOnce_Late()
        {
            var ships = new List<ShipHeightSeparationShip>
            {
                Flying(1, 0f, 0f, _north, 100f, 20f),
                Flying(2, 0f, 120f, _south, 50f, 10f)
            };

            IReadOnlyList<ShipHeightSeparationResult> results = Assign(ships);

            Assert.That(results[1].Target, Is.Not.EqualTo(0f));
            Assert.That(results[1].Outcome, Is.EqualTo(ShipHeightOutcome.Late));
            Assert.That(results[1].Lead, Is.EqualTo(0f));
        }

        // Lead = 42 / 30 + 0.2 = 1.6 s; closing at 40 units/s. A 120-unit gap closes after the lead, 30 within it.
        [TestCase(120f, false)]
        [TestCase(30f, true)]
        public void Partner_ShiftsOnlyInsideTheLeadTime(float gap, bool expectsShift)
        {
            var ships = new List<ShipHeightSeparationShip>
            {
                Flying(1, 0f, 0f, _north, 100f, 20f),
                Flying(2, 0f, 150f + gap, _south, 50f, 10f)
            };

            IReadOnlyList<ShipHeightSeparationResult> results = Assign(ships);

            Assert.That(results[1].Target != 0f, Is.EqualTo(expectsShift));
        }

        // The larger hull's span lower or higher than the smaller one's: the shorter way round is taken.
        [TestCase(-50f, 10f, 10f + HALF_THICKNESS + MARGIN)]
        [TestCase(-10f, 50f, -(HALF_THICKNESS + 10f + MARGIN))]
        public void SmallerShift_IsChosen(float bottom, float top, float expected)
        {
            var ships = new List<ShipHeightSeparationShip>
            {
                Standing(1, 0f, 0f, 100f, 20f, bottom, top),
                Flying(2, 0f, 160f, _south, 50f, 10f)
            };

            IReadOnlyList<ShipHeightSeparationResult> results = Assign(ships);

            Assert.That(results[1].Target, Is.EqualTo(expected).Within(0.001f));
        }

        [Test]
        public void ChosenSideTakenByAThirdShip_TheOtherSide()
        {
            var ships = new List<ShipHeightSeparationShip>
            {
                Flying(1, 0f, 0f, _north, 100f, 20f),
                Flying(2, 0f, 170f, _south, 50f, 10f),
                Standing(3, 0f, 170f, 20f, 10f, 30f, 70f)
            };

            IReadOnlyList<ShipHeightSeparationResult> results = Assign(ships);

            Assert.That(results[1].Target, Is.EqualTo(-EQUAL_SHIFT).Within(0.001f), "Up is taken above it: down.");
        }

        [Test]
        public void BothSidesTaken_NoSide_TargetStaysZero()
        {
            var ships = new List<ShipHeightSeparationShip>
            {
                Flying(1, 0f, 0f, _north, 100f, 20f),
                Flying(2, 0f, 170f, _south, 50f, 10f),
                Standing(3, 0f, 170f, 20f, 10f, 30f, 70f),
                Standing(4, 0f, 170f, 20f, 10f, -70f, -30f)
            };

            IReadOnlyList<ShipHeightSeparationResult> results = Assign(ships);

            Assert.That(results[1].Target, Is.EqualTo(0f));
            Assert.That(results[1].Outcome, Is.EqualTo(ShipHeightOutcome.NoSide));
            Assert.That(results[1].PartnerIndex, Is.EqualTo(0));
        }

        [Test]
        public void ObstacleBandAbove_BlocksUp()
        {
            var ships = new List<ShipHeightSeparationShip>
            {
                Standing(1, 0f, 0f, 100f, 20f, -50f, 10f),
                Flying(2, 0f, 160f, _south, 50f, 10f)
            };
            var field = new ObstacleContact(new Vector3(0f, 0f, 160f), 30f, false, 25f, 100f);

            var separation = new ShipHeightSeparation();
            separation.Assign(ships, new[] { field }, NO_FLOOR);

            Assert.That(separation.Results[1].Target, Is.EqualTo(-(HALF_THICKNESS + 50f + MARGIN)).Within(0.001f),
                "The shorter up shift enters the field: down.");
        }

        [Test]
        public void Floor_BlocksDown()
        {
            var ships = new List<ShipHeightSeparationShip>
            {
                Standing(1, 0f, 0f, 100f, 20f, -10f, 50f),
                Flying(2, 0f, 160f, _south, 50f, 10f)
            };

            var separation = new ShipHeightSeparation();
            separation.Assign(ships, _noObstacles, NO_FLOOR);
            Assert.That(separation.Results[1].Target, Is.LessThan(0f), "Without a floor the shorter way is down.");

            separation.Assign(ships, _noObstacles, -45f);
            Assert.That(separation.Results[1].Target, Is.EqualTo(50f + HALF_THICKNESS + MARGIN).Within(0.001f),
                "Down would reach the floor: up.");
        }

        [Test]
        public void PileOfThree_LargeKeepsHeight_MediumClearsLarge_SmallClearsBoth()
        {
            var ships = new List<ShipHeightSeparationShip>
            {
                Flying(1, 0f, 0f, _north, 100f, 20f),
                Flying(2, 0f, 190f, _south, 60f, 10f),
                Flying(3, 60f, 115f, Vector2.left, 30f, 20f)
            };

            IReadOnlyList<ShipHeightSeparationResult> results = Assign(ships);

            Assert.That(results[0].Target, Is.EqualTo(0f));
            Assert.That(results[1].Target, Is.Not.EqualTo(0f));
            Assert.That(results[2].Target, Is.Not.EqualTo(0f));
            ShipHullSpan large = ships[0].BaseSpan;
            ShipHullSpan medium = ships[1].BaseSpan.Shifted(results[1].Target);
            ShipHullSpan small = ships[2].BaseSpan.Shifted(results[2].Target);
            Assert.That(medium.Overlaps(large), Is.False, "Medium clears large.");
            Assert.That(small.Overlaps(large), Is.False, "Small clears large.");
            Assert.That(small.Overlaps(medium), Is.False, "Small clears medium where it goes.");
            Assert.That(small.Overlaps(ships[1].BaseSpan.Union(medium)), Is.False, "And medium's whole climb.");
        }

        // Shifted up by 42 while the partner is still there: the side stays; the target grows when needed, never
        // shrinks or flips.
        [TestCase(-50f, 10f, EQUAL_SHIFT, false)]
        [TestCase(-10f, 50f, 50f + HALF_THICKNESS + MARGIN, true)]
        public void PartnerStillNear_SideKept(float bottom, float top, float expected, bool extends)
        {
            ShipHeightOutcome outcome = extends ? ShipHeightOutcome.Extended : ShipHeightOutcome.None;
            var ships = new List<ShipHeightSeparationShip>
            {
                Standing(1, 0f, 0f, 100f, 20f, bottom, top),
                Shifted(Flying(2, 0f, 160f, _south, 50f, 10f), EQUAL_SHIFT)
            };

            IReadOnlyList<ShipHeightSeparationResult> results = Assign(ships);

            Assert.That(results[1].Target, Is.EqualTo(expected).Within(0.001f));
            Assert.That(results[1].Outcome, Is.EqualTo(outcome));
        }

        [Test]
        public void PartnerGone_Returns()
        {
            var ships = new List<ShipHeightSeparationShip>
            {
                Standing(1, 0f, -2000f, 100f, 20f, -HALF_THICKNESS, HALF_THICKNESS),
                Shifted(Flying(2, 0f, 160f, _south, 50f, 10f), EQUAL_SHIFT)
            };

            IReadOnlyList<ShipHeightSeparationResult> results = Assign(ships);

            Assert.That(results[1].Target, Is.EqualTo(0f));
            Assert.That(results[1].Outcome, Is.EqualTo(ShipHeightOutcome.Released));
        }

        [Test]
        public void SmallerShipUnderneath_Holds()
        {
            var ships = new List<ShipHeightSeparationShip>
            {
                Shifted(Flying(1, 0f, 0f, _north, 50f, 10f), EQUAL_SHIFT),
                Flying(2, 0f, 0f, _north, 30f, 10f)
            };

            IReadOnlyList<ShipHeightSeparationResult> results = Assign(ships);

            Assert.That(results[0].Target, Is.EqualTo(EQUAL_SHIFT));
            Assert.That(results[0].Outcome, Is.EqualTo(ShipHeightOutcome.Held));
            Assert.That(results[0].PartnerIndex, Is.EqualTo(1));
        }

        // Rule 9: the shift is partner top − own bottom (up) or own top − partner bottom (down), never the overlap depth.
        [TestCase(-100f, 100f, 100f + HALF_THICKNESS + MARGIN)]
        [TestCase(-5f, 15f, -(HALF_THICKNESS + 5f + MARGIN))]
        public void OneSpanContainsTheOther_TopBottomFormulas(float bottom, float top, float expected)
        {
            var ships = new List<ShipHeightSeparationShip>
            {
                Standing(1, 0f, 0f, 100f, 20f, bottom, top),
                Flying(2, 0f, 160f, _south, 50f, 10f)
            };

            IReadOnlyList<ShipHeightSeparationResult> results = Assign(ships);

            Assert.That(results[1].Target, Is.EqualTo(expected).Within(0.001f));
        }

        [Test]
        public void StoppedWhileShifted_ReturnsWhenFree()
        {
            ShipHeightSeparationShip stopped = Standing(1, 0f, 0f, 50f, 10f, -HALF_THICKNESS, HALF_THICKNESS);
            stopped.ClimbRate = CLIMB_RATE;
            var ships = new List<ShipHeightSeparationShip> { Shifted(stopped, EQUAL_SHIFT) };

            IReadOnlyList<ShipHeightSeparationResult> results = Assign(ships);

            Assert.That(results[0].Target, Is.EqualTo(0f));
            Assert.That(results[0].Outcome, Is.EqualTo(ShipHeightOutcome.Released));
        }

        private static IReadOnlyList<ShipHeightSeparationResult> Assign(List<ShipHeightSeparationShip> ships)
        {
            var separation = new ShipHeightSeparation();
            separation.Assign(ships, _noObstacles, NO_FLOOR);
            return separation.Results;
        }

        // A ship flying a straight route at SPEED from (x, z) along heading, base height 0.
        private static ShipHeightSeparationShip Flying(int id, float x, float z, Vector2 heading, float halfLength,
            float halfWidth)
        {
            var start = new Vector3(x, 0f, z);
            Vector3 end = start + new Vector3(heading.x, 0f, heading.y) * ROUTE_LENGTH;
            var route = new ShipRoute(new[] { ShipRoutePiece.Line(start, end) });
            var profile = new ShipSpeedProfile(route, 0f, SPEED);
            profile.Add(PLAN_SECONDS, 0f);
            var span = new ShipHullSpan(-HALF_THICKNESS, HALF_THICKNESS);
            return new ShipHeightSeparationShip
            {
                Id = id,
                EntityId = id,
                Box = new ShipHullBox(new Vector2(x, z), heading, halfLength, halfWidth),
                HalfLength = halfLength,
                HalfWidth = halfWidth,
                BaseSpan = span,
                LiveSpan = span,
                CanYield = true,
                Profile = profile,
                ClimbRate = CLIMB_RATE,
                Route = route
            };
        }

        // A ship that cannot yield (standing), facing north, over the given span.
        private static ShipHeightSeparationShip Standing(int id, float x, float z, float halfLength, float halfWidth,
            float bottom, float top)
        {
            var span = new ShipHullSpan(bottom, top);
            return new ShipHeightSeparationShip
            {
                Id = id,
                EntityId = id,
                Box = new ShipHullBox(new Vector2(x, z), _north, halfLength, halfWidth),
                HalfLength = halfLength,
                HalfWidth = halfWidth,
                BaseSpan = span,
                LiveSpan = span
            };
        }

        // Already at its target height.
        private static ShipHeightSeparationShip Shifted(ShipHeightSeparationShip ship, float target)
        {
            ship.Target = target;
            ship.LiveSpan = ship.BaseSpan.Shifted(target);
            return ship;
        }
    }
}
