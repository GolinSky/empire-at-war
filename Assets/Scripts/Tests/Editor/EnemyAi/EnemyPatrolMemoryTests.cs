using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("EnemyAi")]
    public sealed class EnemyPatrolMemoryTests
    {
        [TestCase(true)]
        [TestCase(false)]
        public void StalledPatrolSwitchesOrReleasesAndDoesNotImmediatelyRetry(bool hasAlternative)
        {
            var roster = TestPlayers.CreateDuel();
            var owner = roster.Get(TestPlayers.Enemy);
            var registry = new TeamIntelRegistry();
            var entities = new EntityLocator();
            var patrol = new EnemyPatrolService(registry, owner, null, null, Array.Empty<ICaptureSiteDirectory>(),
                new VisionService(roster, true, () => 0f), new OpenAreas(), entities, roster, new AiWorldSnapshot(entities));
            patrol.Memory.NextSampleTime = float.PositiveInfinity;
            patrol.Memory.Register("stalled", new FormationPoint(10f, 0f), EnemyPatrolPointKind.Sector, 1f);
            if (hasAlternative)
            {
                patrol.Memory.Register("other", new FormationPoint(100f, 0f), EnemyPatrolPointKind.Sector, 1f);
            }

            Assert.That(patrol.TryGetTarget("unit", Vector3.zero, _ => true, out var first), Is.True);
            Assert.That(first.x, Is.EqualTo(10f));
            var progress = (Dictionary<string, (float Distance, float At)>)typeof(EnemyPatrolService)
                .GetField("_progress", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(patrol);
            progress["unit"] = (10f, BattleClock.CurrentElapsed - 31f);

            Assert.That(patrol.TryGetTarget("unit", Vector3.zero, _ => true, out var next), Is.EqualTo(hasAlternative));
            if (hasAlternative)
            {
                Assert.That(next.x, Is.EqualTo(100f));
            }

            Assert.That(patrol.TryGetTarget("unit", Vector3.zero, _ => true, out var retry), Is.EqualTo(hasAlternative));
            if (hasAlternative)
            {
                Assert.That(retry.x, Is.EqualTo(100f));
            }
        }

        [Test]
        public void UnseenSectorBeatsRecentlyObservedSectorAtEqualDistance()
        {
            var memory = new EnemyPatrolMemory();
            memory.Register("seen", new FormationPoint(10f, 0f), EnemyPatrolPointKind.Sector, 1f);
            memory.Register("unseen", new FormationPoint(-10f, 0f), EnemyPatrolPointKind.Sector, 1f);
            memory.Observe("seen", 29f);

            Assert.That(memory.Select(default, 30f, _ => true, out _).Id, Is.EqualTo("unseen"));
        }

        [Test]
        public void AlliedMineReturnsToTopAfterItBecomesStale()
        {
            var memory = new EnemyPatrolMemory();
            memory.Register("mine", new FormationPoint(10f, 0f), EnemyPatrolPointKind.AlliedMine, 5f);
            memory.Register("sector", new FormationPoint(-10f, 0f), EnemyPatrolPointKind.Sector, 1f);
            memory.Observe("mine", 30f);
            Assert.That(memory.Select(default, 30f, _ => true, out _).Id, Is.EqualTo("sector"));

            memory.Observe("sector", 100f);
            Assert.That(memory.Select(default, 100f, _ => true, out _).Id, Is.EqualTo("mine"));
        }

        [Test]
        public void BlockedOrUnsafePointsAreExcludedEvenWhenMoreValuable()
        {
            var memory = new EnemyPatrolMemory();
            memory.Register("blocked", new FormationPoint(1f, 0f), EnemyPatrolPointKind.AlliedMine, 5f);
            memory.Register("unsafe", new FormationPoint(2f, 0f), EnemyPatrolPointKind.Mine, 3f);
            memory.Register("safe", new FormationPoint(20f, 0f), EnemyPatrolPointKind.Sector, 1f);

            Assert.That(memory.Select(default, 100f, point => point.Id == "safe", out _).Id, Is.EqualTo("safe"));
        }

        [Test]
        public void StalePatrolAndIntelUseTheSameScore()
        {
            var memory = new EnemyPatrolMemory();
            memory.Register("sector", new FormationPoint(10f, 0f), EnemyPatrolPointKind.Sector, 1f);
            memory.Register("intel", new FormationPoint(-10f, 0f), EnemyPatrolPointKind.Intel, 1f);
            memory.Observe("intel", 90f);
            Assert.That(memory.Select(default, 100f, _ => true, out _).Id, Is.EqualTo("sector"));

            memory.Observe("sector", 100f);
            Assert.That(memory.Select(default, 100f, _ => true, out _).Id, Is.EqualTo("intel"));
        }

        [Test]
        public void RefreshingPointMetadataPreservesVisitTimeAndExpiredIntelCanBeRemoved()
        {
            var memory = new EnemyPatrolMemory();
            memory.Register("intel:1", default, EnemyPatrolPointKind.Intel, 1f);
            memory.Observe("intel:1", 12f);
            var point = memory.Register("intel:1", new FormationPoint(5f, 4f), EnemyPatrolPointKind.HostileStructure, 2f);
            Assert.That(point.LastSeenTime, Is.EqualTo(12f));
            memory.Remove("intel:1");
            Assert.That(memory.Entries, Is.Empty);
        }

        [Test]
        public void SelectReturnsBestEligibleAndStopsCheckingAfterRunnerUp()
        {
            var memory = new EnemyPatrolMemory();
            memory.Register("far", new FormationPoint(400f, 0f), EnemyPatrolPointKind.Sector, 1f);
            memory.Register("nearest", new FormationPoint(10f, 0f), EnemyPatrolPointKind.Sector, 1f);
            memory.Register("near", new FormationPoint(100f, 0f), EnemyPatrolPointKind.Sector, 1f);
            memory.Register("mid", new FormationPoint(200f, 0f), EnemyPatrolPointKind.Sector, 1f);
            var checkedIds = new List<string>();

            EnemyPatrolPoint best = memory.Select(default, 0f, point =>
            {
                checkedIds.Add(point.Id);
                return point.Id != "nearest";
            }, out float runnerUp);

            memory.TryGet("mid", out EnemyPatrolPoint mid);
            Assert.That(best.Id, Is.EqualTo("near"), "The highest-scoring eligible point wins.");
            Assert.That(runnerUp, Is.EqualTo(mid.Score(default, 0f)));
            Assert.That(checkedIds, Is.EqualTo(new[] { "nearest", "near", "mid" }),
                "Eligibility runs in score order and stops after the runner-up.");
        }

        [TestCase(EnemyAiDifficulty.Easy, 3, false, false)]
        [TestCase(EnemyAiDifficulty.Medium, 3, false, true)]
        [TestCase(EnemyAiDifficulty.Hard, 3, true, false)]
        [TestCase(EnemyAiDifficulty.Medium, 1, false, false)]
        public void PatrolShipYieldsOnlyToCriticalStationOrLastShip(EnemyAiDifficulty difficulty, int ships,
            bool stationCritical, bool expected)
        {
            Assert.That(EnemyPatrolShipController.CanPatrol(difficulty, ships, stationCritical), Is.EqualTo(expected));
        }


        // P6 (user 2026-12-09): the stealth scout goes to the hostile-held zone where the most hostile ships were seen
        // long ago (never an own zone, fresh sightings do not count); once it has seen that zone, the next one.
        [Test]
        public void StealthScoutTarget_MostStaleHostileShips_ThenTheNextOnceSeen()
        {
            var roster = TestPlayers.CreateDuel();
            PlayerSlot owner = roster.Get(TestPlayers.Enemy);
            var registry = new TeamIntelRegistry();
            var entities = new EntityLocator();
            var zones = new ZoneSource();
            Vector3[] centers = { Vector3.zero, new Vector3(2000f, 0f, 0f), new Vector3(4000f, 0f, 0f) };
            PlayerId[] owners = { TestPlayers.Human, TestPlayers.Human, TestPlayers.Enemy };
            for (int i = 0; i < centers.Length; i++)
            {
                zones.Items.Add(new ReinforcementZone(new ZoneView(centers[i]), TestPlayers.CreateLocalPlayer(roster),
                    new ReinforcementZoneModel(roster, owners[i], 10f, 1f, true)));
            }

            var patrol = new EnemyPatrolService(registry, owner, null, zones, Array.Empty<ICaptureSiteDirectory>(),
                new VisionService(roster, true, () => 0f), new OpenAreas(), entities, roster, new AiWorldSnapshot(entities));
            patrol.Memory.NextSampleTime = float.PositiveInfinity;
            for (int i = 0; i < centers.Length; i++)
            {
                patrol.Memory.Register($"relay:{i}", new FormationPoint(centers[i].x, centers[i].z),
                    EnemyPatrolPointKind.Relay, 3f);
            }

            const float NOW = 100f;
            float stale = NOW - IntelConfidence.FRESH_AGE - 10f;
            new BattleClock(null).Restore(NOW);
            HostileIntelModel intel = registry.Get(owner.Team);
            long id = 1;
            void Seen(PlayerId by, Vector3 at, float seenAt) => intel.Report(new HostileSighting(id++,
                UnitTypeId.Ship(TestUnits.VENATOR), by, new FormationPoint(at.x, at.z), 100f, 0f, 1f, seenAt));
            Seen(TestPlayers.Human, centers[0], stale);
            Seen(TestPlayers.Human, centers[0], NOW);
            Seen(TestPlayers.Human, centers[0], NOW);
            Seen(TestPlayers.Human, centers[1], stale);
            Seen(TestPlayers.Human, centers[1], stale);
            Seen(TestPlayers.Human, centers[2], stale);
            Seen(TestPlayers.Human, centers[2], stale);
            Seen(TestPlayers.Human, centers[2], stale);

            Assert.That(patrol.TryGetStealthScoutTarget(null, _ => true, out string first, out _, out int firstStale),
                Is.True);
            Assert.That(first, Is.EqualTo("relay:1"), "Two stale ships beat one stale and two fresh; own zones never.");
            Assert.That(firstStale, Is.EqualTo(2));
            Assert.That(patrol.TryGetStealthScoutTarget(first, _ => true, out string held, out _, out _), Is.True);
            Assert.That(held, Is.EqualTo(first), "The target holds until it is seen.");

            patrol.Memory.Observe(first, NOW);
            Assert.That(patrol.WasJustSeen(first), Is.True);
            Assert.That(patrol.TryGetStealthScoutTarget(first, _ => true, out string next, out _, out int nextStale),
                Is.True);
            Assert.That(next, Is.EqualTo("relay:0"));
            Assert.That(nextStale, Is.EqualTo(1));
        }

        private sealed class OpenAreas : IBattleAreaService
        {
            public IReadOnlyList<OwnedCircle> Get(BattleAreaLayer layer) => Array.Empty<OwnedCircle>();
            public bool IsBlocked(PlayerId team, Vector3 position) => false;
            public bool IsStructureExcluded(Vector3 position, float margin) => false;
            public bool TryGetOrderSnap(Vector3 position, out Vector3 center) { center = default; return false; }
        }


        private sealed class ZoneSource : IReinforcementZoneSource
        {
            public List<ReinforcementZone> Items { get; } = new List<ReinforcementZone>();
            public IReadOnlyList<ReinforcementZone> Zones => Items;
            public float SquadronCaptureWeight => 0.5f;
            public (float Friendly, float Hostile) GetTeamStrengths(ReinforcementZone zone, PlayerId owner) => default;
        }

        private sealed class ZoneView : IReinforcementZoneComponent
        {
            public Vector3 Center { get; }
            public float Radius => 500f;
            public PlayerId StartingOwner => PlayerId.None;
            public bool IsCapturable => true;
            public float CaptureDuration => 10f;
            public ZoneView(Vector3 center) => Center = center;
            public void SetVisibility(bool isVisible, bool showCaptureUi) { }
            public void Render(OwnerRelation owner, OwnerRelation capturer, float captureProgress, bool isContested,
                OwnerRelation contestingFirst = OwnerRelation.Neutral, OwnerRelation contestingSecond = OwnerRelation.Neutral) { }
        }
    }
}
