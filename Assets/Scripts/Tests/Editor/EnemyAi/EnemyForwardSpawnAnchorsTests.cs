using System.Collections.Generic;
using EmpireAtWar.Battle.EnemyAi;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>Round 6 (G3): forward anchors rank by distance to the task and skip unsafe or unescorted units.</summary>
    [Category("EnemyAi")]
    public sealed class EnemyForwardSpawnAnchorsTests
    {
        private static readonly Vector3 TASK = new Vector3(0f, 0f, 2000f);
        private readonly EnemyForwardSpawnAnchors.AnchorPicture _picture = new EnemyForwardSpawnAnchors.AnchorPicture();
        private readonly List<ForwardSpawnAnchor> _anchors = new List<ForwardSpawnAnchor>();

        [SetUp]
        public void SetUp()
        {
            _picture.Clear();
            // Own home behind the units; the hostile front far beyond the task.
            _picture.OwnFronts.Add(new Vector3(0f, 0f, -2000f));
            _picture.HostileFronts.Add(new Vector3(0f, 0f, 9000f));
        }

        [Test]
        public void NearestTheTaskComesFirst_KindOnlyBreaksTies()
        {
            Vector3 farWing = new Vector3(0f, 0f, -1000f);
            Vector3 nearShip = new Vector3(0f, 0f, 1500f);
            _picture.Candidates.Add((farWing, EnemyForwardSpawnAnchors.WING));
            _picture.Candidates.Add((nearShip, EnemyForwardSpawnAnchors.SHIP));

            Assert.That(Select(capital: false), Is.True);
            Assert.That(_anchors[0].Position, Is.EqualTo(nearShip));
        }

        [Test]
        public void BeaconLeadsOnlyNearTheBestOtherAnchor()
        {
            Vector3 nearShip = new Vector3(0f, 0f, 1800f);
            _picture.Candidates.Add((nearShip, EnemyForwardSpawnAnchors.SHIP));
            Vector3 farBeacon = new Vector3(3000f, 0f, -500f);
            _picture.Candidates.Add((farBeacon, EnemyForwardSpawnAnchors.BEACON));

            Select(capital: false);
            Assert.That(_anchors[0].Position, Is.EqualTo(nearShip), "A beacon 3,000 away does not lead.");

            _picture.Candidates.RemoveAt(1);
            Vector3 nearBeacon = new Vector3(600f, 0f, 1200f);
            _picture.Candidates.Add((nearBeacon, EnemyForwardSpawnAnchors.BEACON));
            Select(capital: false);
            Assert.That(_anchors[0].Position, Is.EqualTo(nearBeacon));
        }

        [Test]
        public void ShipsLandedThisTickRankBeforeANewSearch()
        {
            _picture.Candidates.Add((new Vector3(0f, 0f, 1900f), EnemyForwardSpawnAnchors.WING));
            Vector3 landed = new Vector3(0f, 0f, 0f);
            _picture.Candidates.Add((landed, EnemyForwardSpawnAnchors.LANDED));
            _picture.OwnShips.Add(landed);

            Select(capital: false);
            Assert.That(_anchors[0].Position, Is.EqualTo(landed));
        }

        [Test]
        public void KnownHostileStructureNearTheUnitRejectsIt()
        {
            Vector3 wing = new Vector3(0f, 0f, 1500f);
            _picture.Candidates.Add((wing, EnemyForwardSpawnAnchors.WING));
            _picture.Hostiles.Add(wing + new Vector3(500f, 0f, 0f));

            Assert.That(Select(capital: false), Is.False);
        }

        [Test]
        public void DeepUnitNeedsThreeOwnShipsNearIt()
        {
            _picture.HostileFronts.Clear();
            _picture.HostileFronts.Add(new Vector3(0f, 0f, 3000f));
            Vector3 deepWing = new Vector3(0f, 0f, 2000f);
            _picture.Candidates.Add((deepWing, EnemyForwardSpawnAnchors.WING));

            Assert.That(Select(capital: false), Is.False);
            for (int i = 0; i < EnemyForwardSpawnAnchors.DEEP_ESCORT_SHIPS; i++)
            {
                _picture.OwnShips.Add(deepWing + new Vector3(100f * i, 0f, 0f));
            }

            Assert.That(Select(capital: false), Is.True);
        }

        [Test]
        public void CapitalNeedsFourOwnShipsNearItsAnchor()
        {
            Vector3 wing = new Vector3(0f, 0f, 1500f);
            _picture.Candidates.Add((wing, EnemyForwardSpawnAnchors.WING));
            for (int i = 0; i < EnemyForwardSpawnAnchors.CAPITAL_ESCORT_SHIPS - 1; i++)
            {
                _picture.OwnShips.Add(wing + new Vector3(100f * i, 0f, 0f));
            }

            Assert.That(Select(capital: false), Is.True);
            Assert.That(Select(capital: true), Is.False);
            _picture.OwnShips.Add(wing + new Vector3(0f, 0f, 100f));
            Assert.That(Select(capital: true), Is.True);
        }

        // W68: a planned attack wave drops under the human spawn rule: no deep or capital escort filter, but known
        // hostiles still reject an anchor.
        [Test]
        public void PlannedWave_SkipsTheEscortFiltersButNotTheHostileClearance()
        {
            _picture.HostileFronts.Clear();
            _picture.HostileFronts.Add(new Vector3(0f, 0f, 3000f));
            Vector3 deepWing = new Vector3(0f, 0f, 2000f);
            _picture.Candidates.Add((deepWing, EnemyForwardSpawnAnchors.WING));

            Assert.That(Select(capital: true), Is.False, "A normal drop needs escorts here.");
            Assert.That(EnemyForwardSpawnAnchors.Select(_picture, TASK, true, _anchors, plannedWave: true), Is.True);

            _picture.Hostiles.Add(deepWing + new Vector3(500f, 0f, 0f));
            Assert.That(EnemyForwardSpawnAnchors.Select(_picture, TASK, true, _anchors, plannedWave: true), Is.False);
        }

        // P6: the pathfinder holds a staging point picked for this task, so ships land beside it first.
        [Test]
        public void Pathfinder_LeadsLandedShipsAndAnchorsNearerTheTask()
        {
            Vector3 landed = new Vector3(0f, 0f, 0f);
            _picture.Candidates.Add((landed, EnemyForwardSpawnAnchors.LANDED));
            _picture.OwnShips.Add(landed);
            Vector3 nearShip = new Vector3(0f, 0f, 1900f);
            _picture.Candidates.Add((nearShip, EnemyForwardSpawnAnchors.SHIP));
            Vector3 pathfinder = new Vector3(400f, 0f, 1200f);
            _picture.Candidates.Add((pathfinder, EnemyForwardSpawnAnchors.PATHFINDER));

            Assert.That(Select(capital: false), Is.True);
            Assert.That(_anchors[0].Position, Is.EqualTo(pathfinder));
            Assert.That(_anchors[0].Kind, Is.EqualTo("pathfinder"), "Deployment rows show anchor=pathfinder.");
            Assert.That(_anchors[1].Position, Is.EqualTo(landed));
        }

        [Test]
        public void Pathfinder_WithAKnownHostileNearIsRejectedLikeOtherAnchors()
        {
            Vector3 pathfinder = new Vector3(0f, 0f, 1500f);
            _picture.Candidates.Add((pathfinder, EnemyForwardSpawnAnchors.PATHFINDER));
            _picture.Hostiles.Add(pathfinder +
                new Vector3(EnemyForwardSpawnAnchors.HOSTILE_CLEAR_RADIUS * 0.5f, 0f, 0f));

            Assert.That(Select(capital: false), Is.False);
        }

        // The pathfinder stands alone by design: no deep escort filter. The capital escort rule stays.
        [Test]
        public void Pathfinder_SkipsTheDeepEscortFilterButNotTheCapitalOne()
        {
            _picture.HostileFronts.Clear();
            _picture.HostileFronts.Add(new Vector3(0f, 0f, 3000f));
            Vector3 deepPathfinder = new Vector3(0f, 0f, 2000f);
            _picture.Candidates.Add((deepPathfinder, EnemyForwardSpawnAnchors.PATHFINDER));

            Assert.That(Select(capital: false), Is.True);
            Assert.That(Select(capital: true), Is.False);
        }

        [Test]
        public void FarTask_OnlyWithoutAnAcceptedAnchorNearIt()
        {
            Vector3 farWing = TASK + new Vector3(0f, 0f, -2.5f * EnemyForwardSpawnAnchors.BEACON_LEAD_RADIUS);
            _picture.Candidates.Add((farWing, EnemyForwardSpawnAnchors.WING));
            Vector3 pathfinder = TASK + new Vector3(100f, 0f, 0f);
            _picture.Candidates.Add((pathfinder, EnemyForwardSpawnAnchors.PATHFINDER));
            Assert.That(EnemyForwardSpawnAnchors.IsFar(_picture, TASK), Is.True,
                "A pathfinder never ends its own task.");

            Vector3 nearWing = TASK + new Vector3(0f, 0f, -0.5f * EnemyForwardSpawnAnchors.BEACON_LEAD_RADIUS);
            _picture.Candidates.Add((nearWing, EnemyForwardSpawnAnchors.WING));
            Assert.That(EnemyForwardSpawnAnchors.IsFar(_picture, TASK), Is.False);

            _picture.Hostiles.Add(nearWing);
            Assert.That(EnemyForwardSpawnAnchors.IsFar(_picture, TASK), Is.True, "A rejected anchor does not count.");
        }

        private bool Select(bool capital) =>
            EnemyForwardSpawnAnchors.Select(_picture, TASK, capital, _anchors);
    }
}
