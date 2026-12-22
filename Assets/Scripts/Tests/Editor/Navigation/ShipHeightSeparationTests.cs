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
        // Parity with the baseline: melees of this many ships in a square of this side, over this many ticks each.
        private const int PARITY_SEEDS = 30;
        private const int PARITY_TICKS = 8;
        private const int PARITY_SHIPS = 40;
        private const float PARITY_AREA = 2000f;
        private const float PARITY_FLOOR = -260f;
        private static readonly float[] _parityHeights = { 80f, 65f, 38f, -22f, -68f, -154f };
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
        public void FlyingMeetsAnchored_TheFlyingShipShifts_EvenWhenLarger()
        {
            var ships = new List<ShipHeightSeparationShip>
            {
                Flying(1, 0f, 0f, _north, 100f, 20f),
                Anchored(2, 0f, 140f, 30f, 10f, -HALF_THICKNESS, HALF_THICKNESS)
            };

            IReadOnlyList<ShipHeightSeparationResult> results = Assign(ships);

            Assert.That(results[0].Target, Is.Not.EqualTo(0f));
            Assert.That(results[1].Target, Is.EqualTo(0f));
            Assert.That(results[1].Outcome, Is.EqualTo(ShipHeightOutcome.None));
        }

        [Test]
        public void TwoStandingHullsInContact_OnlyTheSmallerShifts()
        {
            var ships = new List<ShipHeightSeparationShip>
            {
                Idle(1, 0f, 0f, 100f, 20f),
                Idle(2, 0f, 120f, 50f, 10f)
            };

            IReadOnlyList<ShipHeightSeparationResult> results = Assign(ships);

            Assert.That(results[0].Target, Is.EqualTo(0f));
            Assert.That(results[0].Outcome, Is.EqualTo(ShipHeightOutcome.None));
            Assert.That(Mathf.Abs(results[1].Target), Is.EqualTo(EQUAL_SHIFT).Within(0.001f));
            Assert.That(results[1].Outcome, Is.EqualTo(ShipHeightOutcome.Late));
        }

        [Test]
        public void TwoStandingHullsApart_NobodyShifts()
        {
            var ships = new List<ShipHeightSeparationShip> { Idle(1, 0f, 0f, 100f, 20f), Idle(2, 35f, 0f, 50f, 10f) };

            IReadOnlyList<ShipHeightSeparationResult> results = Assign(ships);

            Assert.That(results[0].Outcome, Is.EqualTo(ShipHeightOutcome.None));
            Assert.That(results[1].Outcome, Is.EqualTo(ShipHeightOutcome.None));
        }

        [Test]
        public void LargerFlyingShipOverAStandingOne_TheStandingShipShifts()
        {
            var ships = new List<ShipHeightSeparationShip>
            {
                Flying(1, 0f, 0f, _north, 100f, 20f),
                Idle(2, 0f, 160f, 50f, 10f)
            };

            IReadOnlyList<ShipHeightSeparationResult> results = Assign(ships);

            Assert.That(results[0].Target, Is.EqualTo(0f));
            Assert.That(results[1].Target, Is.Not.EqualTo(0f));
            Assert.That(results[1].Outcome, Is.EqualTo(ShipHeightOutcome.Shifted), "Before the hulls touch.");
        }

        // Who yields must not depend on who still flies: the partner of a ship that stops mid-pass must not shift too.
        [Test]
        public void SmallerShipStopsWhileShifted_ItKeepsItsHeight_TheLargerStaysDown()
        {
            var ships = new List<ShipHeightSeparationShip>
            {
                Flying(1, 0f, 0f, _north, 100f, 20f),
                Shifted(Idle(2, 0f, 60f, 50f, 10f), EQUAL_SHIFT)
            };

            IReadOnlyList<ShipHeightSeparationResult> results = Assign(ships);

            Assert.That(results[0].Target, Is.EqualTo(0f));
            Assert.That(results[1].Target, Is.EqualTo(EQUAL_SHIFT));
        }

        // Side by side, clear of the long hull's box but inside the circle its corners sweep.
        [TestCase(false)]
        [TestCase(true)]
        public void NeighbourInsideTheSweptCircle_ShiftsOnlyWhileTheLongHullTurns(bool isTurning)
        {
            ShipHeightSeparationShip longHull = Idle(1, 0f, 0f, 200f, 20f);
            longHull.IsTurning = isTurning;
            var ships = new List<ShipHeightSeparationShip> { longHull, Idle(2, 100f, 0f, 50f, 10f) };

            IReadOnlyList<ShipHeightSeparationResult> results = Assign(ships);

            Assert.That(results[0].Target, Is.EqualTo(0f));
            Assert.That(results[1].Target != 0f, Is.EqualTo(isTurning));
        }

        [Test]
        public void NeighbourOutsideTheSweptCircle_Stays()
        {
            ShipHeightSeparationShip longHull = Idle(1, 0f, 0f, 200f, 20f);
            longHull.IsTurning = true;
            var ships = new List<ShipHeightSeparationShip> { longHull, Idle(2, 215f, 0f, 50f, 10f) };

            Assert.That(Assign(ships)[1].Outcome, Is.EqualTo(ShipHeightOutcome.None));
        }

        [Test]
        public void TwoTurningHulls_CirclesOverlap_OnlyTheSmallerShifts()
        {
            ShipHeightSeparationShip large = Idle(1, 0f, 0f, 100f, 20f);
            large.IsTurning = true;
            ShipHeightSeparationShip small = Idle(2, 130f, 0f, 50f, 10f);
            small.IsTurning = true;

            IReadOnlyList<ShipHeightSeparationResult> results =
                Assign(new List<ShipHeightSeparationShip> { large, small });

            Assert.That(results[0].Target, Is.EqualTo(0f));
            Assert.That(results[1].Target, Is.Not.EqualTo(0f));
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
                Anchored(1, 0f, 0f, 100f, 20f, bottom, top),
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
                Anchored(3, 0f, 170f, 20f, 10f, 30f, 70f)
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
                Anchored(3, 0f, 170f, 20f, 10f, 30f, 70f),
                Anchored(4, 0f, 170f, 20f, 10f, -70f, -30f)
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
                Anchored(1, 0f, 0f, 100f, 20f, -50f, 10f),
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
                Anchored(1, 0f, 0f, 100f, 20f, -10f, 50f),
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
                Anchored(1, 0f, 0f, 100f, 20f, bottom, top),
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
                Anchored(1, 0f, -2000f, 100f, 20f, -HALF_THICKNESS, HALF_THICKNESS),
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
                Anchored(1, 0f, 0f, 100f, 20f, bottom, top),
                Flying(2, 0f, 160f, _south, 50f, 10f)
            };

            IReadOnlyList<ShipHeightSeparationResult> results = Assign(ships);

            Assert.That(results[1].Target, Is.EqualTo(expected).Within(0.001f));
        }

        [Test]
        public void StandingWhileShifted_ReturnsWhenFree()
        {
            var ships = new List<ShipHeightSeparationShip> { Shifted(Idle(1, 0f, 0f, 50f, 10f), EQUAL_SHIFT) };

            IReadOnlyList<ShipHeightSeparationResult> results = Assign(ships);

            Assert.That(results[0].Target, Is.EqualTo(0f));
            Assert.That(results[0].Outcome, Is.EqualTo(ShipHeightOutcome.Released));
        }

        [Test]
        public void AnchoredWhileShifted_KeepsItsHeight()
        {
            ShipHeightSeparationShip anchored = Anchored(1, 0f, 0f, 50f, 10f, -HALF_THICKNESS, HALF_THICKNESS);
            var ships = new List<ShipHeightSeparationShip> { Shifted(anchored, EQUAL_SHIFT) };

            IReadOnlyList<ShipHeightSeparationResult> results = Assign(ships);

            Assert.That(results[0].Target, Is.EqualTo(EQUAL_SHIFT));
            Assert.That(results[0].Outcome, Is.EqualTo(ShipHeightOutcome.None));
        }

        // A save taken mid-climb restores a part of the shift: the climb goes on.
        [Test]
        public void StandingPartWayUp_StillOverlapped_ClimbsOn()
        {
            var ships = new List<ShipHeightSeparationShip>
            {
                Idle(1, 0f, 0f, 100f, 20f),
                Shifted(Idle(2, 0f, 60f, 50f, 10f), 0.25f * EQUAL_SHIFT)
            };

            IReadOnlyList<ShipHeightSeparationResult> results = Assign(ships);

            Assert.That(results[1].Target, Is.EqualTo(EQUAL_SHIFT).Within(0.001f));
            Assert.That(results[1].Outcome, Is.EqualTo(ShipHeightOutcome.Extended));
        }

        // H1: pairs whose heights do not matter are skipped and samples stop at the limit asked for; every decision must
        // stay what measuring every pair over the whole window gives.
        [Test]
        public void RandomMelees_SameResultsAsMeasuringEveryPair()
        {
            var separation = new ShipHeightSeparation();
            var baseline = new ShipHeightSeparationBaseline();
            var seen = new HashSet<ShipHeightOutcome>();
            for (int seed = 0; seed < PARITY_SEEDS; seed++)
            {
                var random = new System.Random(seed);
                List<ShipHeightSeparationShip> ships = Melee(random);
                ObstacleContact[] obstacles = Fields(random);
                for (int tick = 0; tick < PARITY_TICKS; tick++)
                {
                    separation.Assign(ships, obstacles, PARITY_FLOOR);
                    baseline.Assign(ships, obstacles, PARITY_FLOOR);
                    for (int i = 0; i < ships.Count; i++)
                    {
                        ShipHeightSeparationResult actual = separation.Results[i];
                        ShipHeightSeparationResult expected = baseline.Results[i];
                        string ship = $"Seed {seed}, tick {tick}, ship {i}";
                        Assert.That(actual.Outcome, Is.EqualTo(expected.Outcome), ship);
                        Assert.That(actual.Target, Is.EqualTo(expected.Target), ship);
                        Assert.That(actual.PartnerIndex, Is.EqualTo(expected.PartnerIndex), ship);
                        Assert.That(actual.Lead, Is.EqualTo(expected.Lead), ship);
                        seen.Add(actual.Outcome);
                    }
                    Advance(ships, separation.Results, random);
                }
            }
            Assert.That(seen, Is.EquivalentTo(System.Enum.GetValues(typeof(ShipHeightOutcome))),
                "The melees must reach every outcome, or the comparison proves little.");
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

        // A standing ship that can change height, facing north, base height 0.
        private static ShipHeightSeparationShip Idle(int id, float x, float z, float halfLength, float halfWidth)
        {
            ShipHeightSeparationShip ship = Anchored(id, x, z, halfLength, halfWidth, -HALF_THICKNESS, HALF_THICKNESS);
            ship.CanYield = true;
            ship.ClimbRate = CLIMB_RATE;
            return ship;
        }

        // A standing ship that cannot change height, facing north, over the given span.
        private static ShipHeightSeparationShip Anchored(int id, float x, float z, float halfLength, float halfWidth,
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

        // Ships of mixed sizes on neighbouring, partly overlapping heights in a tight square, a quarter of them standing
        // (some anchored, some turning), the rest on a line and an arc with a speed change.
        private static List<ShipHeightSeparationShip> Melee(System.Random random)
        {
            var ships = new List<ShipHeightSeparationShip>();
            for (int i = 0; i < PARITY_SHIPS; i++)
            {
                float halfLength = 20f * random.Next(1, 12);
                float halfWidth = halfLength * Range(random, 0.2f, 0.8f);
                float middle = _parityHeights[random.Next(_parityHeights.Length)];
                float thickness = Range(random, 5f, 50f);
                float angle = Range(random, -Mathf.PI, Mathf.PI);
                var heading = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
                float x = Range(random, 0f, PARITY_AREA);
                float z = Range(random, 0f, PARITY_AREA);
                ShipHeightSeparationShip ship;
                if (random.Next(4) == 0)
                {
                    ship = Anchored(i + 1, x, z, halfLength, halfWidth, middle - thickness, middle + thickness);
                    ship.ClimbRate = CLIMB_RATE;
                    ship.CanYield = random.Next(4) != 0;
                    ship.IsTurning = random.Next(3) == 0;
                }
                else
                {
                    ship = Flying(i + 1, x, z, heading, halfLength, halfWidth);
                    ship.BaseSpan = ship.LiveSpan = new ShipHullSpan(middle - thickness, middle + thickness);
                    ShipRoutePiece line = ShipRoutePiece.Line(new Vector3(x, 0f, z),
                        new Vector3(x, 0f, z) + new Vector3(heading.x, 0f, heading.y) * Range(random, 10f, 150f));
                    ShipRoutePiece arc = ShipRoutePiece.Arc(line.End, line.EndTangent, Range(random, 50f, 400f),
                        Range(random, -0.01f, 0.01f));
                    ship.Route = new ShipRoute(new[] { line, arc });
                    ship.Profile = new ShipSpeedProfile(ship.Route, 0f, Range(random, 0f, 60f));
                    ship.Profile.Add(2f, Range(random, 0f, 10f));
                    ship.Profile.Add(PLAN_SECONDS, 0f);
                }
                // Equal hulls and equal entity ids too: the tie-breaks.
                ship.EntityId = random.Next(PARITY_SHIPS);
                ship.IgnoresMapObstacles = random.Next(4) == 0;
                ships.Add(ship);
            }
            return ships;
        }

        private static ObstacleContact[] Fields(System.Random random)
        {
            var fields = new ObstacleContact[6];
            for (int i = 0; i < fields.Length; i++)
            {
                var position = new Vector3(Range(random, 0f, PARITY_AREA), 0f, Range(random, 0f, PARITY_AREA));
                fields[i] = new ObstacleContact(position, Range(random, 20f, 120f), false, 20f, 110f);
            }
            return fields;
        }

        // One second on: the decided targets are held, hulls climb toward them and fly on, off their plan by a little (a
        // ship without a plan of its own flies freely); some flying ships stop where they are.
        private static void Advance(List<ShipHeightSeparationShip> ships,
            IReadOnlyList<ShipHeightSeparationResult> results, System.Random random)
        {
            for (int i = 0; i < ships.Count; i++)
            {
                ShipHeightSeparationShip ship = ships[i];
                ship.Target = results[i].Target;
                float offset = ship.LiveSpan.Bottom - ship.BaseSpan.Bottom;
                ship.LiveSpan = ship.BaseSpan.Shifted(Mathf.MoveTowards(offset, ship.Target, CLIMB_RATE));
                if (ship.Profile != null)
                {
                    ship.Age += 1f;
                    ship.Profile.Evaluate(ship.Age, out ship.RouteDistance, out _);
                    ShipHullBox planned = ship.Profile.HullAt(ship.Age, ship.HalfLength, ship.HalfWidth);
                    var drift = new Vector2(Range(random, -5f, 5f), Range(random, -5f, 5f));
                    ship.Box = new ShipHullBox(planned.Center + drift, planned.Forward, ship.HalfLength, ship.HalfWidth);
                    if (random.Next(10) == 0)
                    {
                        ship.CanYield = random.Next(4) != 0;
                        ship.IsTurning = random.Next(3) == 0;
                        ship.Profile = null;
                        ship.Route = null;
                    }
                }
                ships[i] = ship;
            }
        }

        private static float Range(System.Random random, float min, float max) =>
            Mathf.Lerp(min, max, (float)random.NextDouble());
    }
}
