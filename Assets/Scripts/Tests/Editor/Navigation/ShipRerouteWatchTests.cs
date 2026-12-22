using EmpireAtWar.Battle.Navigation;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Movement
{
    // Plan Ship_Speed_Planning_SIPP, T6: a flying ship rebuilds its route once when a hull parks on it after it was built.
    [Category("Navigation")]
    public sealed class ShipRerouteWatchTests
    {
        private const int OWN = 1;
        private const int OTHER = 2;
        private const int GROUP = 5;
        private const int REVISION = 7;
        private const float HALF_LENGTH = 40f;
        private const float HALF_WIDTH = 20f;
        private static readonly ShipRoute _route =
            new ShipRoute(new[] { ShipRoutePiece.Line(Vector3.zero, Vector3.forward * 1000f) });
        private static readonly ShipHullBox _onRoute = new ShipHullBox(new Vector2(0f, 500f), Vector2.up, 60f, 30f);

        [Test]
        public void HullParksOnTheRouteLater_RebuildOnce()
        {
            var watch = new ShipRerouteWatch();
            Tick(watch);
            Assert.That(Check(watch, 0), Is.False, "The route was built with nothing on it.");

            Tick(watch, () => watch.AddParked(OTHER, 0, _onRoute));

            Assert.That(Check(watch, 0), Is.True);
            Tick(watch, () => watch.AddParked(OTHER, 0, _onRoute));
            Assert.That(Check(watch, 0), Is.False, "Once per route.");
        }

        [Test]
        public void HullOnTheRouteWhenItWasBuilt_NoRebuild()
        {
            var watch = new ShipRerouteWatch();
            Tick(watch, () => watch.AddParked(OTHER, 0, _onRoute));
            Assert.That(Check(watch, 0), Is.False);

            Tick(watch, () => watch.AddParked(OTHER, 0, _onRoute));

            Assert.That(Check(watch, 0), Is.False);
        }

        // A slot on the route counts from when its owner's route is known; the owner parking there later is the same
        // hull, not a new one.
        [Test]
        public void ShipParksOnItsKnownSlot_NoRebuild()
        {
            var watch = new ShipRerouteWatch();
            var toSlot = new ShipRoute(new[] { ShipRoutePiece.Line(new Vector3(800f, 0f, 500f), new Vector3(0f, 0f, 500f)) });
            Tick(watch, () => watch.AddSlot(OTHER, 0, toSlot, 60f, 30f));
            Assert.That(Check(watch, 0), Is.False);

            var parked = new ShipHullBox(new Vector2(0f, 500f), Vector2.left, 60f, 30f);
            Tick(watch, () => watch.AddParked(OTHER, 0, parked));

            Assert.That(Check(watch, 0), Is.False);
        }

        // A standing hull carries its group only while its own plan waits in the queue.
        [Test]
        public void GroupMateAboutToLeaveOnTheRoute_NoRebuild()
        {
            var watch = new ShipRerouteWatch();
            Tick(watch);
            Assert.That(Check(watch, GROUP), Is.False);

            Tick(watch, () => watch.AddParked(OTHER, GROUP, _onRoute));

            Assert.That(Check(watch, GROUP), Is.False);
        }

        [Test]
        public void GroupMateOffItsLane_ParksOnTheRouteBeforeThisShipIsPast_RebuildOnce()
        {
            var watch = new ShipRerouteWatch();
            Tick(watch);
            Assert.That(Check(watch, GROUP), Is.False);
            ShipRoute toSlot = Line(new Vector3(200f, 0f, 500f), new Vector3(0f, 0f, 500f));

            Tick(watch, () => watch.AddSlot(OTHER, GROUP, toSlot, 60f, 30f));

            Assert.That(Check(watch, GROUP), Is.True);
            Tick(watch, () => watch.AddSlot(OTHER, GROUP, toSlot, 60f, 30f));
            Assert.That(Check(watch, GROUP), Is.False, "Once per route.");
        }

        // The slots of one order land one after the other: one this ship has passed before its mate gets there is no
        // reason to rebuild. The mate standing there after all is.
        [Test]
        public void GroupMateArrivesAfterThisShipIsPast_RebuildOnlyWhenItStandsThere()
        {
            var watch = new ShipRerouteWatch();
            Tick(watch);
            Assert.That(Check(watch, GROUP), Is.False);
            ShipRoute toSlot = Line(new Vector3(800f, 0f, 500f), new Vector3(0f, 0f, 500f));

            Tick(watch, () => watch.AddSlot(OTHER, GROUP, toSlot, 60f, 30f));
            Assert.That(Check(watch, GROUP), Is.False);

            Tick(watch, () => watch.AddParked(OTHER, 0, _onRoute));
            Assert.That(Check(watch, GROUP), Is.True);
        }

        [TestCase(true, false)]
        [TestCase(false, true)]
        public void GroupMateSlotOnTheRoute_IgnoredOnlyWhenBothFlyGroupLanes(bool ownIsOnLane, bool expectsRebuild)
        {
            ShipRoute own = Line(Vector3.zero, Vector3.forward * 1000f);
            own.IsGroupLane = ownIsOnLane;
            ShipRoute mate = Line(new Vector3(200f, 0f, 500f), new Vector3(0f, 0f, 500f));
            mate.IsGroupLane = true;
            var watch = new ShipRerouteWatch();
            Tick(watch);
            Assert.That(watch.ShouldReroute(OWN, GROUP, REVISION, own, 0f, HALF_LENGTH, HALF_WIDTH), Is.False);

            Tick(watch, () => watch.AddSlot(OTHER, GROUP, mate, 60f, 30f));

            Assert.That(watch.ShouldReroute(OWN, GROUP, REVISION, own, 0f, HALF_LENGTH, HALF_WIDTH),
                Is.EqualTo(expectsRebuild));
        }

        [Test]
        public void GroupMateAheadFlyingTheSameWay_NoRebuild()
        {
            var watch = new ShipRerouteWatch();
            Tick(watch);
            Assert.That(Check(watch, GROUP), Is.False);
            ShipRoute ahead = Line(new Vector3(0f, 0f, 200f), new Vector3(0f, 0f, 1200f));

            Tick(watch, () => watch.AddSlot(OTHER, GROUP, ahead, 60f, 30f));

            Assert.That(Check(watch, GROUP), Is.False);
        }

        // A way round does not help against a hull on the destination: the rebuild picks the destination again.
        [Test]
        public void HullParksOnTheDestinationLater_RebuildOnce()
        {
            var onDestination = new ShipHullBox(new Vector2(0f, 1000f), Vector2.up, 60f, 30f);
            var watch = new ShipRerouteWatch();
            Tick(watch);
            Assert.That(Check(watch, 0), Is.False, "The route was built with nothing on its end.");

            Tick(watch, () => watch.AddParked(OTHER, 0, onDestination));

            Assert.That(Check(watch, 0), Is.True);
            Tick(watch, () => watch.AddParked(OTHER, 0, onDestination));
            Assert.That(Check(watch, 0), Is.False, "Once per route.");
        }

        // Slots beside each other are picked that way by the planner: another ship flying to a slot that touches the
        // own one is no reason to pick again.
        [Test]
        public void SlotBesideTheDestination_NoRebuild()
        {
            var watch = new ShipRerouteWatch();
            Tick(watch);
            Assert.That(Check(watch, 0), Is.False);
            var toSlot = new ShipRoute(new[]
            {
                ShipRoutePiece.Line(new Vector3(800f, 0f, 1000f), new Vector3(40f, 0f, 1000f))
            });

            Tick(watch, () => watch.AddSlot(OTHER, 0, toSlot, 60f, 30f));

            Assert.That(Check(watch, 0), Is.False);
        }

        private static ShipRoute Line(Vector3 from, Vector3 to) =>
            new ShipRoute(new[] { ShipRoutePiece.Line(from, to) });

        private static void Tick(ShipRerouteWatch watch, System.Action add = null)
        {
            watch.Begin();
            add?.Invoke();
            watch.Commit();
        }

        private static bool Check(ShipRerouteWatch watch, int group) =>
            watch.ShouldReroute(OWN, group, REVISION, _route, 0f, HALF_LENGTH, HALF_WIDTH);
    }
}
