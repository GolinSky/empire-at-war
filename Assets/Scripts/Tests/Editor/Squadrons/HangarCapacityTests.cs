using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using NUnit.Framework;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Squadrons")]
    public sealed class HangarCapacityTests
    {
        private static readonly HangarBay[] TWO_BAYS =
        {
            new HangarBay(SquadronType.AWing, reserve: 6, maxActive: 3),
            new HangarBay(SquadronType.YWing, reserve: 4, maxActive: 2)
        };

        [Test]
        public void NoShipCap_LaunchesTheBaysSum()
        {
            var data = new Data(TWO_BAYS, shipCap: -1);

            Assert.That(HangarCapacity.Launches(data), Is.True);
            Assert.That(HangarCapacity.MaxLaunched(data), Is.EqualTo(5));
            Assert.That(HangarCapacity.LaunchedPerBay(data).Select(bay => bay.Count), Is.EqualTo(new[] { 3, 2 }));
        }

        [Test]
        public void ShipCapBelowTheBays_FillsBaysInOrderUpToTheCap()
        {
            var data = new Data(TWO_BAYS, shipCap: 4);

            Assert.That(HangarCapacity.MaxLaunched(data), Is.EqualTo(4));
            Assert.That(HangarCapacity.LaunchedPerBay(data).ToArray(),
                Is.EqualTo(new[] { (SquadronType.AWing, 3), (SquadronType.YWing, 1) }));
        }

        [Test]
        public void ShipCapZero_LaunchesNothing()
        {
            var data = new Data(TWO_BAYS, shipCap: 0);

            Assert.That(HangarCapacity.Launches(data), Is.False);
            Assert.That(HangarCapacity.MaxLaunched(data), Is.EqualTo(0));
            Assert.That(HangarCapacity.LaunchedPerBay(data), Is.Empty);
        }

        [Test]
        public void NoBays_LaunchesNothing()
        {
            var data = new Data(new HangarBay[0], shipCap: -1);

            Assert.That(HangarCapacity.Launches(data), Is.False);
            Assert.That(HangarCapacity.MaxLaunched(data), Is.EqualTo(0));
        }

        private sealed class Data : IHangarData
        {
            public Data(IReadOnlyList<HangarBay> bays, int shipCap)
            {
                HangarBays = bays;
                HangarMaxActive = shipCap;
            }

            public IReadOnlyList<HangarBay> HangarBays { get; }
            public int HangarMaxActive { get; }
            public float HangarInitialDelay => 0f;
            public float HangarLaunchInterval => 0f;
        }
    }
}
