using EmpireAtWar.Battle.Navigation;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Platform.Audio;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Abilities")]
    public sealed class HarmonicBombTests
    {
        private readonly EntityLocator _entities = new EntityLocator();
        private HarmonicBombService _bombs;
        private GameObject _poolRoot;
        private readonly List<GameObject> _hullObjects = new();

        [Test]
        public void RefractionSphereExpandsHoldsAndCollapsesBeforeThePlanarWave()
        {
            ShipAbilityDefinition definition = AssetDatabase.LoadAssetAtPath<ShipAbilityCatalog>(
                "Assets/Settings/Data/Models/ShipAbilities/ShipAbilityCatalog.asset").Get(TestAbilities.HARMONIC_BOMB);
            var settings = (HarmonicBombSettings)definition.Settings;
            var view = UnityEngine.Object.Instantiate(settings.ViewPrefab);
            try
            {
                using var serialized = new SerializedObject(view);
                float ignition = serialized.FindProperty("ignitionDuration").floatValue;
                float hold = serialized.FindProperty("holdDuration").floatValue;
                float collapse = serialized.FindProperty("collapseDuration").floatValue;
                float markerDuration = settings.Fuse - (ignition + hold + collapse);
                using var wave = new SerializedObject(view.Shockwave);
                var fireRing = (MeshRenderer)wave.FindProperty("fireRing").objectReferenceValue;

                view.ShowMarker(Vector3.zero, settings.Fuse, settings.Radius);
                Assert.That(view.Shockwave.IsRefracting, Is.False);
                view.Advance(markerDuration + ignition * 0.25f);
                Assert.That(view.Shockwave.IsRefracting, Is.True);
                Assert.That(fireRing.enabled, Is.False);
                float expandingRadius = view.VisibilityRadius;

                view.Advance(ignition * 0.75f + hold * 0.25f);
                float peakRadius = view.VisibilityRadius;
                Assert.That(peakRadius, Is.GreaterThan(expandingRadius).And.LessThan(settings.Radius));
                view.Advance(hold * 0.5f);
                Assert.That(view.VisibilityRadius, Is.EqualTo(peakRadius));
                view.Advance(hold * 0.25f + collapse * 0.75f);
                Assert.That(view.VisibilityRadius, Is.LessThan(peakRadius));
                Assert.That(fireRing.enabled, Is.False);

                view.BeginBlast(settings.Radius);
                Assert.That(view.Shockwave.IsRefracting, Is.False);
                Assert.That(fireRing.enabled, Is.True);
                view.Advance(view.WaveTravelTime(settings.Radius));
                Assert.That(view.VisibilityRadius, Is.EqualTo(settings.Radius).Within(settings.Radius * 0.0001f));

                view.ShowMarker(Vector3.zero, settings.Fuse, settings.Radius);
                Assert.That(view.Shockwave.IsRefracting, Is.False);
                Assert.That(fireRing.gameObject.activeInHierarchy, Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(view.gameObject);
            }
        }

        [Test]
        public void DetonationDamagesEachHostileMemberInsideTheSphereOncePerBomb()
        {
            PlayerRoster roster = TestPlayers.CreateTeamGame();
            VisionService vision = new VisionService(roster, false, () => 0f);
            DetonationAudio audio = new DetonationAudio();
            _bombs = CreateService(roster, vision, audio);
            ShipAbilityDefinition definition = AssetDatabase.LoadAssetAtPath<ShipAbilityCatalog>(
                "Assets/Settings/Data/Models/ShipAbilities/ShipAbilityCatalog.asset").Get(TestAbilities.HARMONIC_BOMB);
            var settings = (HarmonicBombSettings)definition.Settings;
            Assert.That(definition.RequiresEnemyTarget, Is.False);
            float radius = settings.Radius;
            Wing center = AddWing(TestPlayers.Enemy, 0f);
            Wing edge = AddWing(TestPlayers.Enemy, radius * 1.5f, radius);
            Wing outside = AddWing(TestPlayers.Enemy, radius * 1.01f, radius * 3f);
            Wing movedIn = AddWing(TestPlayers.Enemy, radius * 3f);
            Wing hero = AddWing(TestPlayers.Enemy, TestUnits.BOBA_FETT_SLAVE_I, 0f);
            Wing ally = AddWing(TestPlayers.Ally, 0f);
            Wing own = AddWing(TestPlayers.Human, 0f);
            Wing above = AddWing(TestPlayers.Enemy, 0f);
            above.Units[0].Position = Vector3.up * (radius + 1f);
            Vector3 emptyDrop = new Vector3(500f, 4f, -250f);
            _bombs.Drop(TestPlayers.Enemy, emptyDrop, settings.Fuse, settings);
            for (int i = 0; i < 2; i++)
                _bombs.Drop(TestPlayers.Human, Vector3.zero, settings.Fuse, settings);
            _poolRoot = GameObject.Find("Harmonic Bombs");

            _bombs.Advance(1f);
            Assert.That(center.Hits, Is.Empty);
            Assert.That(audio.Cues, Is.Empty);
            movedIn.Units[0].Position = Vector3.zero;
            _bombs.Advance(settings.Fuse - 1f);
            _bombs.Advance(settings.ViewPrefab.WaveDuration);
            float fighterDamage = settings.Damage * settings.FighterDamageMultiplier;
            Assert.That(fighterDamage, Is.GreaterThan(0f));
            Assert.That(center.Hits, Is.EqualTo(new[] { (fighterDamage, TestDamageTypes.SEISMIC_CHARGE, 0),
                (fighterDamage, TestDamageTypes.SEISMIC_CHARGE, 0) }));
            // Damage falls from full at the center to the edge fraction at the radius.
            Assert.That(settings.EdgeDamageFraction, Is.LessThan(1f));
            Assert.That(edge.Hits.Select(hit => (hit.Item2, hit.Item3)), Is.EqualTo(new[] {
                (TestDamageTypes.SEISMIC_CHARGE, 1), (TestDamageTypes.SEISMIC_CHARGE, 1) }));
            Assert.That(edge.Hits.Select(hit => hit.Item1),
                Is.All.EqualTo(fighterDamage * settings.EdgeDamageFraction).Within(0.01f));
            Assert.That(movedIn.Hits.Count, Is.EqualTo(2));
            Assert.That(hero.Hits.Count, Is.EqualTo(2));
            Assert.That(outside.Hits, Is.Empty);
            Assert.That(above.Hits, Is.Empty);
            Assert.That(ally.Hits, Is.Empty);
            Assert.That(own.Hits, Is.Empty);
            Assert.That(audio.Cues, Is.EquivalentTo(new[] { (TestPlayers.Enemy, emptyDrop),
                (TestPlayers.Human, Vector3.zero), (TestPlayers.Human, Vector3.zero) }));
        }

        [Test]
        public void AutomaticDropCountsOnlyVisibleLiveHostileMembersInsideTheRadius()
        {
            PlayerRoster roster = TestPlayers.CreateTeamGame();
            VisionService vision = new VisionService(roster, true, () => 0f);
            _bombs = CreateService(roster, vision, new DetonationAudio());
            // The last fighter sits outside the 40 m radar, so it is never visible.
            Wing enemy = AddWing(TestPlayers.Enemy, 1f, 15f, 35f, 45f);
            AddWing(TestPlayers.Ally, 0f, 0f, 0f);
            GameObject radar = new GameObject("Vision source");
            try
            {
                Assert.That(Enough(), Is.False);
                vision.Register(TestPlayers.Human, radar.transform, 40f);
                Assert.That(Enough(), Is.True);
                enemy.Units[0].IsDestroyed = true;
                Assert.That(Enough(), Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(radar);
            }
        }

        // A damage callback that throws must not leave this bomb's hits for the next bomb to deal again.
        [Test]
        public void ThrowingDamageCallback_NextBombDoesNotReplayTheOldHits()
        {
            PlayerRoster roster = TestPlayers.CreateTeamGame();
            VisionService vision = new VisionService(roster, false, () => 0f);
            _bombs = CreateService(roster, vision, new DetonationAudio());
            ShipAbilityDefinition definition = AssetDatabase.LoadAssetAtPath<ShipAbilityCatalog>(
                "Assets/Settings/Data/Models/ShipAbilities/ShipAbilityCatalog.asset").Get(TestAbilities.HARMONIC_BOMB);
            var settings = (HarmonicBombSettings)definition.Settings;
            // Both wings throw once: whichever the locator yields first stops the blast and the other
            // stays queued with its throw armed, so a replay would surface as an exception.
            Wing first = AddWing(TestPlayers.Enemy, 0f);
            Wing second = AddWing(TestPlayers.Enemy, 0f);
            first.ThrowsOnNextHit = true;
            second.ThrowsOnNextHit = true;
            _bombs.Drop(TestPlayers.Human, Vector3.zero, settings.Fuse, settings);
            _poolRoot = GameObject.Find("Harmonic Bombs");

            Assert.Throws<InvalidOperationException>(() => _bombs.Advance(settings.Fuse + 1f));
            Assert.That(first.ThrowsOnNextHit ^ second.ThrowsOnNextHit, Is.True,
                "The blast stopped at the first throwing callback.");

            _bombs.Drop(TestPlayers.Human, new Vector3(5000f, 0f, 0f), settings.Fuse, settings);
            Assert.DoesNotThrow(() => _bombs.Advance(settings.Fuse + 1f),
                "A bomb far away must not deal the first bomb's damage.");
            Assert.That(first.Hits, Is.Empty);
            Assert.That(second.Hits, Is.Empty);
        }

        [Test]
        public void DetonationHitsEveryHostileShipWhoseHullReachesTheBlast()
        {
            PlayerRoster roster = TestPlayers.CreateTeamGame();
            VisionService vision = new VisionService(roster, false, () => 0f);
            _bombs = CreateService(roster, vision, new DetonationAudio());
            ShipAbilityDefinition definition = AssetDatabase.LoadAssetAtPath<ShipAbilityCatalog>(
                "Assets/Settings/Data/Models/ShipAbilities/ShipAbilityCatalog.asset").Get(TestAbilities.HARMONIC_BOMB);
            var settings = (HarmonicBombSettings)definition.Settings;
            const float FOOTPRINT = 120f;
            Hull touching = AddHull(TestPlayers.Enemy, settings.Radius + FOOTPRINT * 0.9f, FOOTPRINT);
            Hull clear = AddHull(TestPlayers.Enemy, settings.Radius + FOOTPRINT * 1.1f, FOOTPRINT);
            Hull ally = AddHull(TestPlayers.Ally, 0f, FOOTPRINT);
            _bombs.Drop(TestPlayers.Human, Vector3.zero, settings.Fuse, settings);
            _poolRoot = GameObject.Find("Harmonic Bombs");

            _bombs.Advance(settings.Fuse);
            _bombs.Advance(settings.ViewPrefab.WaveDuration);

            Assert.That(settings.ShipDamage, Is.GreaterThan(0f));
            AssertSingleHit(touching, settings.ShipDamage * Falloff(settings, settings.Radius - FOOTPRINT * 0.1f));
            Assert.That(clear.Hits, Is.Empty);
            Assert.That(ally.Hits, Is.Empty);
        }

        [Test]
        public void EdgeTargetIsHitWhenTheFrontArrivesNotAtDetonation()
        {
            (ShipAbilityDefinition definition, HarmonicBombSettings settings) = CreateBombService();
            float distance = settings.Radius * 0.9f;
            float arrival = ArrivalAge(settings, distance);
            Wing edge = AddWing(TestPlayers.Enemy, distance);
            _bombs.Drop(TestPlayers.Human, Vector3.zero, settings.Fuse, settings);
            _poolRoot = GameObject.Find("Harmonic Bombs");

            _bombs.Advance(settings.Fuse);
            Assert.That(edge.Hits, Is.Empty, "The front has not travelled at detonation.");
            _bombs.Advance(arrival * 0.9f);
            Assert.That(edge.Hits, Is.Empty, "The front has not reached the target yet.");
            _bombs.Advance(arrival * 0.2f);
            Assert.That(edge.Hits.Count, Is.EqualTo(1));
        }

        [Test]
        public void SmallStepsHitEachTargetOnce()
        {
            (ShipAbilityDefinition definition, HarmonicBombSettings settings) = CreateBombService();
            float radius = settings.Radius;
            Wing wing = AddWing(TestPlayers.Enemy, 0f, radius * 0.25f, radius * 0.5f, radius * 0.75f, radius);
            Hull hull = AddHull(TestPlayers.Enemy, radius, 40f);
            _bombs.Drop(TestPlayers.Human, Vector3.zero, settings.Fuse, settings);
            _poolRoot = GameObject.Find("Harmonic Bombs");

            const float STEP = 0.01f;
            for (float time = 0f; time < settings.Fuse + settings.ViewPrefab.WaveDuration; time += STEP)
                _bombs.Advance(STEP);

            Assert.That(wing.Hits.Select(hit => hit.Item3), Is.EquivalentTo(new[] { 0, 1, 2, 3, 4 }));
            Assert.That(hull.Hits.Count, Is.EqualTo(1));
        }

        [Test]
        public void TargetThatLeavesBeforeTheFrontArrivesIsNotHit()
        {
            (ShipAbilityDefinition definition, HarmonicBombSettings settings) = CreateBombService();
            float distance = settings.Radius * 0.9f;
            Wing fleeing = AddWing(TestPlayers.Enemy, distance);
            _bombs.Drop(TestPlayers.Human, Vector3.zero, settings.Fuse, settings);
            _poolRoot = GameObject.Find("Harmonic Bombs");

            _bombs.Advance(settings.Fuse);
            _bombs.Advance(ArrivalAge(settings, distance) * 0.5f);
            fleeing.Units[0].Position = Vector3.right * (settings.Radius * 2f);
            _bombs.Advance(settings.ViewPrefab.WaveDuration);

            Assert.That(fleeing.Hits, Is.Empty);
        }

        [Test]
        public void ShipIsHitWhenTheFrontReachesItsHullNotItsCenter()
        {
            (ShipAbilityDefinition definition, HarmonicBombSettings settings) = CreateBombService();
            const float FOOTPRINT = 120f;
            float hullDistance = settings.Radius * 0.4f;
            Hull hull = AddHull(TestPlayers.Enemy, hullDistance + FOOTPRINT, FOOTPRINT);
            float hullArrival = ArrivalAge(settings, hullDistance);
            Assert.That(ArrivalAge(settings, hullDistance + FOOTPRINT), Is.GreaterThan(hullArrival * 1.1f));
            _bombs.Drop(TestPlayers.Human, Vector3.zero, settings.Fuse, settings);
            _poolRoot = GameObject.Find("Harmonic Bombs");

            _bombs.Advance(settings.Fuse);
            _bombs.Advance(hullArrival * 0.9f);
            Assert.That(hull.Hits, Is.Empty);
            _bombs.Advance(hullArrival * 0.2f);
            AssertSingleHit(hull, settings.ShipDamage * Falloff(settings, hullDistance));
        }

        [Test]
        public void ClearMidWaveStopsLaterHits()
        {
            (ShipAbilityDefinition definition, HarmonicBombSettings settings) = CreateBombService();
            Wing center = AddWing(TestPlayers.Enemy, 0f);
            Wing edge = AddWing(TestPlayers.Enemy, settings.Radius * 0.9f);
            _bombs.Drop(TestPlayers.Human, Vector3.zero, settings.Fuse, settings);
            _poolRoot = GameObject.Find("Harmonic Bombs");

            _bombs.Advance(settings.Fuse);
            Assert.That(center.Hits.Count, Is.EqualTo(1));
            // Clearing disposes the view pool, which destroys the bomb view and its root.
            LogAssert.Expect(LogType.Error, new Regex("Destroy may not be called from edit mode"));
            LogAssert.Expect(LogType.Error, new Regex("Destroy may not be called from edit mode"));
            _bombs.Clear();
            _bombs.Advance(settings.ViewPrefab.WaveDuration);

            Assert.That(center.Hits.Count, Is.EqualTo(1));
            Assert.That(edge.Hits, Is.Empty);
        }

        private (ShipAbilityDefinition, HarmonicBombSettings) CreateBombService()
        {
            PlayerRoster roster = TestPlayers.CreateTeamGame();
            VisionService vision = new VisionService(roster, false, () => 0f);
            _bombs = CreateService(roster, vision, new DetonationAudio());
            ShipAbilityDefinition definition = AssetDatabase.LoadAssetAtPath<ShipAbilityCatalog>(
                "Assets/Settings/Data/Models/ShipAbilities/ShipAbilityCatalog.asset").Get(TestAbilities.HARMONIC_BOMB);
            return (definition, (HarmonicBombSettings)definition.Settings);
        }

        // Seconds after detonation until the front reaches the distance, read from the bomb's own shockwave.
        private static float ArrivalAge(HarmonicBombSettings settings, float distance)
        {
            float age = settings.ViewPrefab.Shockwave.AgeAt(distance, settings.Radius);
            Assert.That(age, Is.GreaterThan(0f).And.LessThan(settings.ViewPrefab.WaveDuration));
            return age;
        }

        private bool Enough()
        {
            var settings = (HarmonicBombSettings)AssetDatabase.LoadAssetAtPath<ShipAbilityCatalog>(
                "Assets/Settings/Data/Models/ShipAbilities/ShipAbilityCatalog.asset").Get(TestAbilities.HARMONIC_BOMB).Settings;
            Assume.That(settings.Radius, Is.GreaterThan(45f));
            return _bombs.FindDropPoint(TestPlayers.Human, Vector3.zero, settings, out _) >= settings.MinimumTargets;
        }

        [Test]
        public void DropPointLandsOnTheDensestGroupNotTheCaster()
        {
            (_, HarmonicBombSettings settings) = CreateBombService();
            float offset = settings.DropRange * 0.5f;
            Wing cluster = AddWing(TestPlayers.Enemy, offset - 10f, offset, offset + 10f, offset + 20f);
            // In reach, but too far from the group for one blast to cover both.
            AddWing(TestPlayers.Enemy, -(settings.DropRange + settings.Radius * 0.9f));

            int count = _bombs.FindDropPoint(TestPlayers.Human, Vector3.zero, settings, out Vector3 point);

            Assert.That(count, Is.EqualTo(cluster.Units.Length));
            Assert.That(Vector3.Distance(point, new Vector3(offset + 5f, 0f, 0f)), Is.LessThan(1f),
                "The charge lands in the middle of the group.");
        }

        [Test]
        public void DropPointNeverLeavesTheDropRange()
        {
            (_, HarmonicBombSettings settings) = CreateBombService();
            Assert.That(settings.DropRange, Is.GreaterThan(0f));
            float distance = settings.DropRange + settings.Radius * 0.5f;
            AddWing(TestPlayers.Enemy, distance, distance, distance);
            AddWing(TestPlayers.Enemy, settings.DropRange + settings.Radius * 1.5f);

            int count = _bombs.FindDropPoint(TestPlayers.Human, Vector3.zero, settings, out Vector3 point);

            Assert.That(count, Is.EqualTo(3), "Fighters beyond drop range + radius are out of reach.");
            Assert.That(point.magnitude, Is.EqualTo(settings.DropRange).Within(0.01f));
        }

        [Test]
        public void DropPointPrefersBombersOverAnEqualFighterGroup()
        {
            (_, HarmonicBombSettings settings) = CreateBombService();
            Assert.That(settings.BomberWeight, Is.GreaterThan(1f));
            float offset = settings.Radius * 1.2f;
            Assume.That(offset, Is.LessThan(settings.DropRange + settings.Radius));
            AddWing(TestPlayers.Enemy, -offset, -offset, -offset);
            AddWing(TestPlayers.Enemy, ShipClass.Bomber, offset, offset, offset);

            _bombs.FindDropPoint(TestPlayers.Human, Vector3.zero, settings, out Vector3 point);

            Assert.That(point.x, Is.GreaterThan(0f));
        }

        [Test]
        public void SlaveIFliesToTheGroupAndDropsOnArrival()
        {
            (ShipAbilityDefinition definition, HarmonicBombSettings settings) = CreateBombService();
            Assert.That(definition.Duration, Is.Zero, "The slot stays active until the charge drops.");
            float offset = settings.DropRange * 0.8f;
            Wing cluster = AddWing(TestPlayers.Enemy, offset, offset, offset);
            Slave slave = new Slave(TestPlayers.Human, _entities);
            var ability = new HarmonicBombAbility(_bombs, settings, new Session(true));
            var fires = new List<ShipAbilityFire>();
            ability.Fired += fires.Add;

            ability.Start(slave, definition, null);
            Assert.That(Vector3.Distance(slave.Destination, Vector3.right * offset), Is.LessThan(1f));
            ability.Advance(0.1f);
            Assert.That(ability.IsComplete, Is.False, "No drop before Slave I gets there.");

            slave.WorldPosition = slave.Destination;
            ability.Advance(0.1f);
            Assert.That(ability.IsComplete, Is.True);
            Assert.That(fires.Single().Origin, Is.EqualTo(slave.Destination));
            _poolRoot = GameObject.Find("Harmonic Bombs");
            _bombs.Advance(settings.Fuse);
            _bombs.Advance(settings.ViewPrefab.WaveDuration);
            Assert.That(cluster.Hits.Count, Is.EqualTo(cluster.Units.Length));
        }

        [Test]
        public void AnotherOrderReleasesTheChargeWhereSlaveIIs()
        {
            (ShipAbilityDefinition definition, HarmonicBombSettings settings) = CreateBombService();
            AddWing(TestPlayers.Enemy, settings.DropRange * 0.8f);
            Slave slave = new Slave(TestPlayers.Human, _entities);
            var ability = new HarmonicBombAbility(_bombs, settings, new Session(true));
            var fires = new List<ShipAbilityFire>();
            ability.Fired += fires.Add;
            ability.Start(slave, definition, null);

            slave.WorldPosition = new Vector3(5f, 0f, 30f);
            slave.MoveTo(new Vector3(-500f, 0f, 0f));
            ability.Advance(0.1f);

            Assert.That(ability.IsComplete, Is.True);
            Assert.That(fires.Single().Origin, Is.EqualTo(slave.WorldPosition));
            _poolRoot = GameObject.Find("Harmonic Bombs");
        }

        [Test]
        public void LongChaseReleasesTheChargeAtMaxFlightTime()
        {
            (ShipAbilityDefinition definition, HarmonicBombSettings settings) = CreateBombService();
            Assert.That(settings.MaxFlightTime, Is.GreaterThan(0f));
            AddWing(TestPlayers.Enemy, settings.DropRange * 0.8f);
            Slave slave = new Slave(TestPlayers.Human, _entities);
            var ability = new HarmonicBombAbility(_bombs, settings, new Session(true));
            ability.Start(slave, definition, null);

            ability.Advance(settings.MaxFlightTime * 0.9f);
            Assert.That(ability.IsComplete, Is.False);
            ability.Advance(settings.MaxFlightTime * 0.2f);
            Assert.That(ability.IsComplete, Is.True);
            _poolRoot = GameObject.Find("Harmonic Bombs");
        }

        [Test]
        public void OnlineClientNeverFliesAndDropsWhereTheHostSays()
        {
            (ShipAbilityDefinition definition, HarmonicBombSettings settings) = CreateBombService();
            float offset = settings.DropRange * 0.8f;
            Wing cluster = AddWing(TestPlayers.Enemy, offset, offset);
            Slave slave = new Slave(TestPlayers.Human, _entities);
            var ability = new HarmonicBombAbility(_bombs, settings, new Session(false));

            ability.Start(slave, definition, null);
            ability.Advance(settings.MaxFlightTime * 2f);
            Assert.That(slave.Orders, Is.Zero);
            Assert.That(ability.IsComplete, Is.False);

            ability.FireReplica(new ShipAbilityFire(Vector3.right * offset, Vector3.zero, 0f, 0f));
            Assert.That(ability.IsComplete, Is.True);
            _poolRoot = GameObject.Find("Harmonic Bombs");
            _bombs.Advance(settings.Fuse);
            _bombs.Advance(settings.ViewPrefab.WaveDuration);
            Assert.That(cluster.Hits.Count, Is.EqualTo(cluster.Units.Length));
        }

        private sealed class Session : IMatchSession
        {
            public Session(bool isAuthority) => IsAuthority = isAuthority;
            public bool IsOnline => !IsAuthority;
            public bool IsAuthority { get; }
            public PlayerId LocalPlayerId => TestPlayers.Human;
        }

        // Slave I: its position, the move orders the charge gives it, and the order revision.
        private sealed class Slave : IAbilityCasterFacade, IMoveFacade, IOrderRevisionFacade
        {
            public Slave(PlayerId owner, IEntityLocator locator)
            {
                Wing health = new Wing(owner, Array.Empty<float>());
                Entity = new Entity(health, locator, new IEntityFacade[] { this }, owner, 9999,
                    Array.Empty<IPooledEntityEvents>());
            }

            public Vector3 WorldPosition { get; set; }
            public Vector3 Destination { get; private set; }
            public int Orders { get; private set; }
            public int OrderRevision => Orders;
            public IEntity Entity { get; }
            public float NavigationRadius => 0f;
            public float PaceSpeed => 0f;

            public void MoveTo(Vector3 worldPosition, PaceCluster pace = null)
            {
                Destination = worldPosition;
                Orders++;
            }

            public CombatModifiers Modifiers => throw new NotSupportedException();
            public IHealthModelObserver Health => throw new NotSupportedException();
            public float RadarRange => throw new NotSupportedException();
            public IReadOnlyList<ShipAbilitySlot> Slots => throw new NotSupportedException();
        }

        [Test]
        public void NoTargetsDropsAtTheCaster()
        {
            (_, HarmonicBombSettings settings) = CreateBombService();
            Vector3 caster = new Vector3(10f, 0f, 20f);

            Assert.That(_bombs.FindDropPoint(TestPlayers.Human, caster, settings, out Vector3 point), Is.Zero);
            Assert.That(point, Is.EqualTo(caster));
        }

        private HarmonicBombService CreateService(PlayerRoster roster, VisionService vision, DetonationAudio audio)
        {
            GameObject camera = new GameObject("Seismic Charge Test Camera");
            _hullObjects.Add(camera);
            return new HarmonicBombService(_entities, roster, vision,
                new HarmonicBombEffects(vision, TestPlayers.CreateLocalPlayer(roster), audio,
                    camera.AddComponent<UnityEngine.Camera>()));
        }

        private sealed class DetonationAudio : IWorldSfxService
        {
            public readonly List<(PlayerId, Vector3)> Cues = new();

            public void StopOneShots(SfxProfile sound) { }

            public bool TryPlayOneShot(PlayerId owner, SfxProfile sound, Vector3 position)
            {
                Assert.That(sound.GetClip().name, Is.EqualTo("EXP_SIZEMIC_CHARGE_2"));
                Cues.Add((owner, position));
                return true;
            }
        }

        [TearDown]
        public void TearDown()
        {
            if (_poolRoot != null) UnityEngine.Object.DestroyImmediate(_poolRoot);
            foreach (IEntity entity in new List<IEntity>(_entities.Entities)) _entities.RemoveEntity(entity);
            foreach (GameObject hull in _hullObjects) UnityEngine.Object.DestroyImmediate(hull);
            _hullObjects.Clear();
        }

        // Expected falloff at a hull or member distance from the center: full at 0, the edge fraction at the radius.
        private static float Falloff(HarmonicBombSettings settings, float distance) =>
            Mathf.Lerp(1f, settings.EdgeDamageFraction, distance / settings.Radius);

        private static void AssertSingleHit(Hull hull, float expectedDamage)
        {
            Assert.That(hull.Hits.Count, Is.EqualTo(1));
            Assert.That(hull.Hits[0].Item1, Is.EqualTo(expectedDamage).Within(0.01f));
            Assert.That((hull.Hits[0].Item2, hull.Hits[0].Item3), Is.EqualTo((TestDamageTypes.SEISMIC_CHARGE, 0)));
        }

        private Hull AddHull(PlayerId owner, float distance, float footprint)
        {
            GameObject view = new GameObject("Seismic Charge Test Hull");
            view.transform.position = Vector3.right * distance;
            _hullObjects.Add(view);
            Hull hull = new Hull(view.transform, footprint);
            Wing health = new Wing(owner, Array.Empty<float>());
            _entities.AddEntity(new Entity(health, _entities,
                new IEntityFacade[] { hull, new HealthObserverFacade(health) }, owner, _entities.Entities.Count + 1,
                Array.Empty<IPooledEntityEvents>()));
            return hull;
        }

        private sealed class Hull : IDamageableFacade, IEntityTransformFacade, INavigationFootprintFacade
        {
            public List<(float, DamageType, int)> Hits { get; } = new();
            public Transform Transform { get; }
            public float NavigationRadius { get; }

            public Hull(Transform transform, float navigationRadius)
            {
                Transform = transform;
                NavigationRadius = navigationRadius;
            }

            public void ApplyDamage(float damage, DamageType damageType, int id) => Hits.Add((damage, damageType, id));
        }

        private Wing AddWing(PlayerId owner, params float[] distances) =>
            AddWing(owner, TestUnits.TIE_FIGHTER, distances);

        private Wing AddWing(PlayerId owner, ShipClass shipClass, params float[] distances)
        {
            Wing wing = AddWing(owner, TestUnits.TIE_FIGHTER, distances);
            wing.ShipClass = shipClass;
            return wing;
        }

        private Wing AddWing(PlayerId owner, SquadronType type, params float[] distances)
        {
            Wing wing = new Wing(owner, distances);
            _entities.AddEntity(new Entity(wing, _entities,
                new IEntityFacade[] { wing, new UnitTypeFacade(UnitTypeId.Squadron(type)), new HealthObserverFacade(wing) },
                owner, _entities.Entities.Count + 1, Array.Empty<IPooledEntityEvents>()));
            return wing;
        }

        private sealed class Member : IHardPointTarget
        {
            public int Id { get; set; }
            public Vector3 Position { get; set; }
            public bool IsDestroyed { get; set; }
            public int Generation => 0;
            public HardPointType HardPointType => HardPointType.Any;
            public float HealthPercentage => IsDestroyed ? 0f : 1f;
            public Transform Transform => null;
            public Transform Pivot => null;
            public event Action OnHardPointHealthChanged { add { } remove { } }
            public event Action OnDestroyed { add { } remove { } }
        }

        private sealed class Wing : IHealthModelObserver, ISquadronMembersFacade, IDamageableFacade
        {
            public List<(float, DamageType, int)> Hits { get; } = new();
            public Member[] Units { get; }
            public IReadOnlyList<IHardPointTarget> Members => Units;
            public PlayerId Owner { get; }

            public Wing(PlayerId owner, float[] distances)
            {
                Owner = owner;
                Units = new Member[distances.Length];
                for (int i = 0; i < Units.Length; i++)
                    Units[i] = new Member { Id = i, Position = Vector3.right * distances[i] };
            }

            public void Kill() => throw new InvalidOperationException("Seismic Charge must use the damage system.");

            public bool ThrowsOnNextHit { get; set; }

            public void ApplyDamage(float damage, DamageType damageType, int id)
            {
                if (ThrowsOnNextHit)
                {
                    ThrowsOnNextHit = false;
                    throw new InvalidOperationException("Damage callback failed.");
                }
                Hits.Add((damage, damageType, id));
            }

            public ShipClass ShipClass { get; set; } = ShipClass.Fighter;
            public bool IsDestroyed => false;
            public bool HasUnits => true;
            public bool HasLiveHardPoints => true;
            public bool HasShields => false;
            public bool IsLostShieldGenerator => false;
            public float Shields => 0f;
            public float ShieldPercentage => 0f;
            public float Hull => 1f;
            public float HullPercentage => 1f;
            public IReadOnlyList<IReadOnlyHardPointModel> HardPointModels => Array.Empty<HardPointModel>();
            public IHardPointTarget[] GetShipUnits(HardPointType type) => Units;
            public event Action OnDestroy { add { } remove { } }
            public event Action OnValueChanged { add { } remove { } }
        }
    }
}
