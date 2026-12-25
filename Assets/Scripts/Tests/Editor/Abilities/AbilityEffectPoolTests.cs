using System.Collections.Generic;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Game.Content;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Abilities")]
    public sealed class AbilityEffectPoolTests
    {
        private const string PROJECTILES = "Assets/Prefabs/Vfx/Projectiles/";
        private const string WEAPONS_PATH = "Assets/Settings/Data/Models/Weapon/WeaponsData.asset";

        private readonly List<Object> _created = new List<Object>();
        private AbilityEffectPool _pool;

        [SetUp]
        public void SetUp() => _pool = new AbilityEffectPool();

        [TearDown]
        public void TearDown()
        {
            foreach (Object created in _created)
                if (created != null) Object.DestroyImmediate(created);
            _created.Clear();
        }

        [Test]
        public void IonPulse_ReusedView_ShowsRingAndArcsAgain()
        {
            IonPulseVfx prefab = LoadPrefab<IonPulseVfx>("IonPulseWave");
            IonPulseVfx view = Get(prefab);
            LineRenderer ring = Reference<LineRenderer>(view, "wave");
            IonStunFieldVfx arcs = Reference<IonStunFieldVfx>(view, "ionStunField");
            view.Show(Vector3.zero, Vector3.forward, 60f);
            int ringPoints = ring.positionCount;
            Assert.That(ringPoints, Is.GreaterThan(0));
            Assert.That(arcs.enabled, Is.True);

            view.Release();
            _pool.Return(view);
            Assert.That(ring.positionCount, Is.Zero);
            Assert.That(arcs.enabled, Is.False);

            IonPulseVfx reused = Get(prefab);
            Assert.That(reused, Is.SameAs(view));
            Assert.That(reused.gameObject.activeSelf, Is.True);
            // Every pulse of one ability has the same radius.
            reused.Show(Vector3.one, Vector3.forward, 60f);
            Assert.That(ring.positionCount, Is.EqualTo(ringPoints));
            Assert.That(arcs.enabled, Is.True);
        }

        [TestCase("ProtonBeamView")]
        [TestCase("TractorBeamView")]
        public void Beam_Returned_IsHiddenAndPlaysAgain(string prefabName)
        {
            BeamShot prefab = LoadPrefab<BeamShot>(prefabName);
            WeaponProfile profile = LoadProfile(KnownWeapons.LASER_BEAM);
            Transform muzzle = CreateTransform(Vector3.zero);
            Transform target = CreateTransform(Vector3.forward * 100f);
            BeamShot beam = Get(prefab);
            LineRenderer line = Reference<LineRenderer>(beam, "beam");
            beam.PlayBeam(muzzle, target, 5f, profile);
            Assert.That(line.enabled, Is.True);

            _pool.Return(beam);
            Assert.That(line.enabled, Is.False);
            Assert.That(beam.enabled, Is.False);

            BeamShot reused = Get(prefab);
            Assert.That(reused, Is.SameAs(beam));
            Assert.That(reused.enabled, Is.True);
            reused.PlayBeam(muzzle, target, 5f, profile);
            Assert.That(line.enabled, Is.True);
        }

        [Test]
        public void Shot_InFlight_IsNotReusedUntilCancelled()
        {
            WeaponProfile profile = LoadProfile(TestWeapons.PROTON_TORPEDO);
            Transform muzzle = CreateTransform(Vector3.zero);
            Transform target = CreateTransform(Vector3.forward * 100f);
            ShotEffect first = Get(profile.ShotPrefab);
            first.Fire(muzzle, target, target, Vector3.zero, profile);
            _pool.ReturnOnCompletion(first);

            ShotEffect second = Get(profile.ShotPrefab);
            Assert.That(second, Is.Not.SameAs(first));

            _pool.Cancel(first);
            Assert.That(first.IsLeaseActive, Is.False);
            ShotEffect reused = Get(profile.ShotPrefab);
            Assert.That(reused, Is.SameAs(first));
            Assert.That(() => reused.Fire(muzzle, target, target, Vector3.zero, profile), Throws.Nothing);
        }

        [Test]
        public void DelayedReturn_IsNotReusedBeforeItIsDue()
        {
            BeamShot prefab = LoadPrefab<BeamShot>("TractorBeamView");
            BeamShot fading = Get(prefab);

            _pool.Return(fading, 1000f);

            Assert.That(Get(prefab), Is.Not.SameAs(fading));
        }

        [Test]
        public void Get_IdleViewDestroyedByScene_CreatesNewOne()
        {
            BeamShot prefab = LoadPrefab<BeamShot>("TractorBeamView");
            BeamShot view = Get(prefab);
            _pool.Return(view);
            Object.DestroyImmediate(view.gameObject);

            Assert.That(Get(prefab) != null, Is.True);
        }

        private T Get<T>(T prefab) where T : Component
        {
            T view = _pool.Get(prefab);
            _created.Add(view.gameObject);
            return view;
        }

        private Transform CreateTransform(Vector3 position)
        {
            var created = new GameObject("Ability effect anchor");
            created.transform.position = position;
            _created.Add(created);
            return created.transform;
        }

        private static T LoadPrefab<T>(string name) where T : Component =>
            AssetDatabase.LoadAssetAtPath<T>($"{PROJECTILES}{name}.prefab");

        private static WeaponProfile LoadProfile(WeaponType type) =>
            AssetDatabase.LoadAssetAtPath<WeaponsData>(WEAPONS_PATH).GetProfile(type);

        private static T Reference<T>(Object owner, string field) where T : Object =>
            (T)new SerializedObject(owner).FindProperty(field).objectReferenceValue;
    }
}
