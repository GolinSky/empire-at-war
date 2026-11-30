using System.Collections.Generic;
using System.Reflection;
using EmpireAtWar.Components.Ship.Health;
using EmpireAtWar.Entities.BaseEntity.EntityFacades;
using EmpireAtWar.Services.UnitExplosion;
using EmpireAtWar.ViewComponents.Health;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using VContainer;
using VContainer.Unity;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Health")]
    public sealed class HardPointExplosionPoolTests
    {
        private const int PREWARM_COUNT = 16;

        private readonly List<GameObject> _gameObjects = new List<GameObject>();
        private HardPointExplosionPool _pool;
        private Transform _anchor;

        [SetUp]
        public void SetUp()
        {
            GameObject prefab = Track(new GameObject("ExplosionVfx"));
            ParticleSystem particles = prefab.AddComponent<ParticleSystem>();
            ParticleSystemRenderer prefabRenderer = prefab.GetComponent<ParticleSystemRenderer>();
            ExplosionVfx explosion = prefab.AddComponent<ExplosionVfx>();
            SerializedObject serialized = new SerializedObject(explosion);
            serialized.FindProperty("particles").objectReferenceValue = particles;
            SerializedProperty renderers = serialized.FindProperty("renderers");
            renderers.arraySize = 1;
            renderers.GetArrayElementAtIndex(0).objectReferenceValue = prefabRenderer;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            _anchor = Track(new GameObject("HardPoint")).transform;
            var camera = Track(new GameObject("Battle Camera")).AddComponent<UnityEngine.Camera>();
            _pool = new HardPointExplosionPool(explosion, camera, PREWARM_COUNT);
            _pool.Initialize();
            Track(Root().gameObject);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject gameObject in _gameObjects)
            {
                Object.DestroyImmediate(gameObject);
            }

            _gameObjects.Clear();
        }

        [Test]
        public void Initialize_PrewarmsExplosions()
        {
            Assert.That(Root().childCount, Is.EqualTo(PREWARM_COUNT));
            Assert.That(PlayingExplosions(), Is.Empty);
        }

        [Test]
        public void Play_StartsAtAnchor()
        {
            _anchor.position = Vector3.right * 10f;

            _pool.Play(_anchor, null, 1f, HardPointType.Any);

            Assert.That(PlayingExplosions(), Has.Count.EqualTo(1));
            Assert.That(PlayingExplosions()[0].transform.position, Is.EqualTo(_anchor.position));
            Assert.That(Renderer(PlayingExplosions()[0]).forceRenderingOff, Is.False);
        }

        [Test]
        public void Tick_FollowsMovingAnchor()
        {
            _pool.Play(_anchor, null, 1f, HardPointType.Any);
            _anchor.position = Vector3.forward * 25f;

            _pool.Tick();

            Assert.That(PlayingExplosions()[0].transform.position, Is.EqualTo(_anchor.position));
        }

        [Test]
        public void Tick_FollowsOwnerFogVisibility()
        {
            FakeFogVisibility fog = new FakeFogVisibility { IsHiddenByFog = true };
            _pool.Play(_anchor, fog, 1f, HardPointType.Any);
            Assert.That(Renderer(PlayingExplosions()[0]).forceRenderingOff, Is.True);

            fog.IsHiddenByFog = false;
            _pool.Tick();

            Assert.That(Renderer(PlayingExplosions()[0]).forceRenderingOff, Is.False);
        }

        [Test]
        public void Tick_AfterAnchorDestroyed_KeepsLastPosition()
        {
            _anchor.position = Vector3.right * 5f;
            _pool.Play(_anchor, null, 1f, HardPointType.Any);
            ExplosionVfx explosion = PlayingExplosions()[0];
            Object.DestroyImmediate(_anchor.gameObject);

            _pool.Tick();

            Assert.That(explosion.transform.position, Is.EqualTo(Vector3.right * 5f));
        }

        [Test]
        public void Tick_AfterAnchorDestroyed_StopsLoopingExplosionAndReusesIt()
        {
            _pool.Play(_anchor, null, 1f, HardPointType.Any);
            ExplosionVfx looping = PlayingExplosions()[0];
            ParticleSystem particles = looping.GetComponent<ParticleSystem>();
            ParticleSystem.MainModule main = particles.main;
            main.loop = true;
            Object.DestroyImmediate(_anchor.gameObject);

            _pool.Tick();

            Assert.That(particles.isEmitting, Is.False);

            _pool.Tick();
            for (int i = 0; i < PREWARM_COUNT; i++)
            {
                _pool.Play(Track(new GameObject("HardPoint")).transform, null, 1f, HardPointType.Any);
            }

            Assert.That(Root().childCount, Is.EqualTo(PREWARM_COUNT));
        }

        [Test]
        public void Play_WhileEveryExplosionPlays_AddsOne()
        {
            for (int i = 0; i <= PREWARM_COUNT; i++)
            {
                _pool.Play(_anchor, null, 1f, HardPointType.Any);
            }

            Assert.That(Root().childCount, Is.EqualTo(PREWARM_COUNT + 1));
            Assert.That(PlayingExplosions(), Has.Count.EqualTo(PREWARM_COUNT + 1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Tick_AfterAnchorOrParentDisabled_StopsLoopingExplosion(bool disableParent)
        {
            GameObject parent = Track(new GameObject("Owner"));
            _anchor.SetParent(parent.transform);
            _pool.Play(_anchor, null, 1f, HardPointType.Any);
            ExplosionVfx explosion = PlayingExplosions()[0];
            (disableParent ? parent : _anchor.gameObject).SetActive(false);

            _pool.Tick();

            Assert.That(explosion.GetComponent<ParticleSystem>().isEmitting, Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void HardPoint_RestoredOrReenabledBeforeTick_RetiresOldFire(bool disable)
        {
            HardPoint hardPoint = _anchor.gameObject.AddComponent<HardPoint>();
            SerializedObject serialized = new SerializedObject(hardPoint);
            serialized.FindProperty("destroyedVfxAnchor").objectReferenceValue =
                Track(new GameObject("VfxAnchor")).transform;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            ContainerBuilder builder = new ContainerBuilder();
            builder.RegisterInstance<IHardPointExplosionPool>(_pool);
            builder.RegisterInstance<IFogVisibilityFacade>(new VisibleFogFacade());
            builder.RegisterComponent(hardPoint);
            using IObjectResolver container = builder.Build();
            hardPoint.UpdateData(0f);
            ExplosionVfx oldFire = PlayingExplosions()[0];

            if (disable)
            {
                GameObject owner = Track(new GameObject("Owner"));
                _anchor.SetParent(owner.transform);
                owner.SetActive(false);
                // EditMode does not dispatch lifecycle callbacks on ordinary runtime MonoBehaviours.
                typeof(HardPoint).GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(hardPoint, null);
                owner.SetActive(true);
            }
            else
            {
                hardPoint.UpdateData(1f);
            }

            Assert.That(oldFire.GetComponent<ParticleSystem>().isEmitting, Is.False);
            hardPoint.UpdateData(0f);
            Assert.That(oldFire.GetComponent<ParticleSystem>().isEmitting, Is.False);
            Assert.That(PlayingExplosions().FindAll(e => e.GetComponent<ParticleSystem>().isEmitting), Has.Count.EqualTo(1));
        }

        [Test]
        public void HardPoint_Destroyed_KeepsBurningWhileUnitIsHealedAndHitAgain()
        {
            HardPoint hardPoint = _anchor.gameObject.AddComponent<HardPoint>();
            SerializedObject serialized = new SerializedObject(hardPoint);
            serialized.FindProperty("destroyedVfxAnchor").objectReferenceValue =
                Track(new GameObject("VfxAnchor")).transform;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            ContainerBuilder builder = new ContainerBuilder();
            builder.RegisterInstance<IHardPointExplosionPool>(_pool);
            builder.RegisterInstance<IFogVisibilityFacade>(new VisibleFogFacade());
            builder.RegisterComponent(hardPoint);
            using IObjectResolver container = builder.Build();
            hardPoint.UpdateData(0f);
            ExplosionVfx fire = PlayingExplosions()[0];

            // Healing the hull never revives a destroyed hardpoint, so its health stays at zero.
            hardPoint.UpdateData(0f);

            Assert.That(hardPoint.IsDestroyed, Is.True);
            Assert.That(PlayingExplosions(), Is.EquivalentTo(new[] { fire }));
            Assert.That(fire.GetComponent<ParticleSystem>().isEmitting, Is.True);
        }

        [Test]
        public void Play_ReusedExplosionReceivesNewWorldScale()
        {
            _pool.Play(_anchor, null, 8f, HardPointType.Any);
            ExplosionVfx explosion = PlayingExplosions()[0];
            Assert.That(explosion.transform.lossyScale, Is.EqualTo(Vector3.one * 8f));
            explosion.Clear();
            _pool.Tick();

            _pool.Play(_anchor, null, 1.5f, HardPointType.Any);

            Assert.That(PlayingExplosions()[0], Is.SameAs(explosion));
            Assert.That(explosion.transform.lossyScale, Is.EqualTo(Vector3.one * 1.5f));
        }

        [Test]
        public void HardPoint_DestructionFollowsSeparateAnchorWithoutMovingCombatPivot()
        {
            HardPoint hardPoint = _anchor.gameObject.AddComponent<HardPoint>();
            Transform vfxAnchor = new GameObject("DestroyedVfxAnchor").transform;
            vfxAnchor.SetParent(_anchor, false);
            vfxAnchor.localPosition = Vector3.up * 5f;
            SerializedObject serialized = new SerializedObject(hardPoint);
            serialized.FindProperty("destroyedVfxAnchor").objectReferenceValue = vfxAnchor;
            serialized.FindProperty("destroyedVfxScale").floatValue = 3f;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            ContainerBuilder builder = new ContainerBuilder();
            builder.RegisterInstance<IHardPointExplosionPool>(_pool);
            builder.RegisterInstance<IFogVisibilityFacade>(new VisibleFogFacade());
            builder.RegisterComponent(hardPoint);
            using IObjectResolver container = builder.Build();
            Vector3 combatPosition = hardPoint.Position;

            hardPoint.UpdateData(0f);
            ExplosionVfx explosion = PlayingExplosions()[0];

            Assert.That(hardPoint.Position, Is.EqualTo(combatPosition));
            Assert.That(explosion.transform.position, Is.EqualTo(vfxAnchor.position));
            Assert.That(explosion.transform.lossyScale, Is.EqualTo(Vector3.one * 3f));
            _anchor.SetPositionAndRotation(Vector3.right * 10f, Quaternion.Euler(0f, 90f, 0f));
            _pool.Tick();
            Assert.That(explosion.transform.position, Is.EqualTo(vfxAnchor.position));
            hardPoint.UpdateData(1f);
            Assert.That(explosion.GetComponent<ParticleSystem>().isEmitting, Is.False);
        }

        [Test]
        public void Play_AfterExplosionFinished_ReusesIt()
        {
            _pool.Play(_anchor, null, 1f, HardPointType.Any);
            ExplosionVfx finished = PlayingExplosions()[0];
            finished.GetComponent<ParticleSystem>().Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            _pool.Tick();
            for (int i = 0; i < PREWARM_COUNT; i++)
            {
                _pool.Play(_anchor, null, 1f, HardPointType.Any);
            }

            Assert.That(Root().childCount, Is.EqualTo(PREWARM_COUNT));
            Assert.That(finished.IsPlaying, Is.True);
        }

        [Test]
        public void Tick_LoopingFireTooSmallOnScreen_PausesEmissionUntilCloser()
        {
            GameObject prefab = Track(new GameObject("FireVfx"));
            ParticleSystem particles = prefab.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = particles.main;
            main.startSize = 10f;
            GameObject fire = Track(new GameObject("Fire"));
            fire.transform.SetParent(prefab.transform);
            ParticleSystem fireParticles = fire.AddComponent<ParticleSystem>();
            ExplosionVfx explosion = prefab.AddComponent<ExplosionVfx>();
            SerializedObject serialized = new SerializedObject(explosion);
            serialized.FindProperty("particles").objectReferenceValue = particles;
            SerializedProperty renderers = serialized.FindProperty("renderers");
            renderers.arraySize = 1;
            renderers.GetArrayElementAtIndex(0).objectReferenceValue = prefab.GetComponent<ParticleSystemRenderer>();
            SerializedProperty sustained = serialized.FindProperty("sustainedEmitters");
            sustained.arraySize = 1;
            sustained.GetArrayElementAtIndex(0).objectReferenceValue = fireParticles;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            // Camera at the origin looking along +z, 1080 pixels high, so screen sizes do not depend on the Editor.
            var camera = Track(new GameObject("Fire Camera")).AddComponent<UnityEngine.Camera>();
            camera.farClipPlane = 1_000_000f;
            RenderTexture target = new RenderTexture(1920, 1080, 0);
            camera.targetTexture = target;
            try
            {
                var pool = new HardPointExplosionPool(explosion, camera, 1);
                pool.Initialize();
                Transform root = GameObject.Find("FireVfxPool").transform;
                Track(root.gameObject);
                ParticleSystem playingFire = root.GetChild(0).GetChild(0).GetComponent<ParticleSystem>();

                _anchor.position = Vector3.forward * 50f;
                pool.Play(_anchor, null, 1f, HardPointType.Any);
                Assert.That(playingFire.emission.enabled, Is.True);

                // A 10-unit fire this far away covers well under a pixel.
                _anchor.position = Vector3.forward * 500_000f;
                pool.Tick();
                Assert.That(playingFire.emission.enabled, Is.False);

                _anchor.position = Vector3.forward * 50f;
                pool.Tick();
                Assert.That(playingFire.emission.enabled, Is.True);
            }
            finally
            {
                camera.targetTexture = null;
                Object.DestroyImmediate(target);
            }
        }

        [Test]
        public void Tick_LoopingFire_ShowsMoreFireCloseAndMoreSmokeFar()
        {
            GameObject prefab = Track(new GameObject("DetailVfx"));
            ParticleSystem particles = prefab.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = particles.main;
            main.startSize = 10f;
            ParticleSystem fire = AddChildEmitter(prefab, "Fire");
            ParticleSystem smoke = AddChildEmitter(prefab, "Smoke");
            ExplosionVfx explosion = prefab.AddComponent<ExplosionVfx>();
            SerializedObject serialized = new SerializedObject(explosion);
            serialized.FindProperty("particles").objectReferenceValue = particles;
            SetReferences(serialized.FindProperty("renderers"), prefab.GetComponent<ParticleSystemRenderer>());
            SetReferences(serialized.FindProperty("sustainedEmitters"), fire, smoke);
            SetReferences(serialized.FindProperty("fireEmitters"), fire);
            SetReferences(serialized.FindProperty("smokeEmitters"), smoke);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            float authoredFire = fire.emission.rateOverTimeMultiplier;
            float authoredSmoke = smoke.emission.rateOverTimeMultiplier;

            // Camera at the origin looking along +z, 1080 pixels high, so screen sizes do not depend on the Editor.
            var camera = Track(new GameObject("Detail Camera")).AddComponent<UnityEngine.Camera>();
            camera.farClipPlane = 1_000_000f;
            RenderTexture target = new RenderTexture(1920, 1080, 0);
            camera.targetTexture = target;
            try
            {
                var pool = new HardPointExplosionPool(explosion, camera, 1);
                pool.Initialize();
                Transform root = GameObject.Find("DetailVfxPool").transform;
                Track(root.gameObject);
                ParticleSystem playingFire = root.GetChild(0).Find("Fire").GetComponent<ParticleSystem>();
                ParticleSystem playingSmoke = root.GetChild(0).Find("Smoke").GetComponent<ParticleSystem>();

                // A 10-unit fire 30 units away fills a large part of the screen.
                _anchor.position = Vector3.forward * 30f;
                pool.Play(_anchor, null, 1f, HardPointType.Any);
                Assert.That(playingFire.emission.rateOverTimeMultiplier, Is.EqualTo(authoredFire));
                Assert.That(playingSmoke.emission.rateOverTimeMultiplier, Is.LessThan(authoredSmoke));

                // The same fire 2000 units away is a few pixels wide, still above the pause cutoff.
                _anchor.position = Vector3.forward * 2000f;
                pool.Tick();
                Assert.That(playingFire.emission.enabled, Is.True);
                Assert.That(playingFire.emission.rateOverTimeMultiplier, Is.LessThan(authoredFire));
                Assert.That(playingSmoke.emission.rateOverTimeMultiplier, Is.EqualTo(authoredSmoke));

                _anchor.position = Vector3.forward * 30f;
                pool.Tick();
                Assert.That(playingFire.emission.rateOverTimeMultiplier, Is.EqualTo(authoredFire));
            }
            finally
            {
                camera.targetTexture = null;
                Object.DestroyImmediate(target);
            }
        }

        [Test]
        public void Play_HardPointType_ShowsOnlyItsEmittersAndAppliesItsSize()
        {
            GameObject prefab = Track(new GameObject("TypedVfx"));
            ParticleSystem particles = prefab.AddComponent<ParticleSystem>();
            ParticleSystem engineTrail = AddChildEmitter(prefab, "EngineTrail");
            ParticleSystem shieldArcs = AddChildEmitter(prefab, "ShieldArcs");
            ExplosionVfx explosion = prefab.AddComponent<ExplosionVfx>();
            SerializedObject serialized = new SerializedObject(explosion);
            serialized.FindProperty("particles").objectReferenceValue = particles;
            SetReferences(serialized.FindProperty("renderers"), prefab.GetComponent<ParticleSystemRenderer>());
            SerializedProperty types = serialized.FindProperty("typeEffects");
            types.arraySize = 2;
            SetTypeEffect(types.GetArrayElementAtIndex(0), HardPointType.Engines, engineTrail.gameObject, 1.5f);
            SetTypeEffect(types.GetArrayElementAtIndex(1), HardPointType.ShieldGenerator, shieldArcs.gameObject, 1f);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            var pool = new HardPointExplosionPool(explosion, Track(new GameObject("Type Camera")).AddComponent<UnityEngine.Camera>(), 1);
            pool.Initialize();
            Transform root = GameObject.Find("TypedVfxPool").transform;
            Track(root.gameObject);
            Transform playing = root.GetChild(0);

            pool.Play(_anchor, null, 2f, HardPointType.Engines);
            Assert.That(playing.Find("EngineTrail").gameObject.activeSelf, Is.True);
            Assert.That(playing.Find("ShieldArcs").gameObject.activeSelf, Is.False);
            Assert.That(playing.lossyScale.x, Is.EqualTo(3f).Within(0.001f));

            // The same pooled effect is reused for another type.
            pool.Clear();
            pool.Play(_anchor, null, 2f, HardPointType.ShieldGenerator);
            Assert.That(playing.Find("EngineTrail").gameObject.activeSelf, Is.False);
            Assert.That(playing.Find("ShieldArcs").gameObject.activeSelf, Is.True);
            Assert.That(playing.lossyScale.x, Is.EqualTo(2f).Within(0.001f));

            pool.Clear();
            pool.Play(_anchor, null, 2f, HardPointType.Hangar);
            Assert.That(playing.Find("EngineTrail").gameObject.activeSelf, Is.False);
            Assert.That(playing.Find("ShieldArcs").gameObject.activeSelf, Is.False);
            Assert.That(playing.lossyScale.x, Is.EqualTo(2f).Within(0.001f));
        }

        private ParticleSystem AddChildEmitter(GameObject parent, string name)
        {
            GameObject child = Track(new GameObject(name));
            child.transform.SetParent(parent.transform);
            return child.AddComponent<ParticleSystem>();
        }

        private static void SetReferences(SerializedProperty array, params Object[] references)
        {
            array.arraySize = references.Length;
            for (int i = 0; i < references.Length; i++)
            {
                array.GetArrayElementAtIndex(i).objectReferenceValue = references[i];
            }
        }

        private static void SetTypeEffect(SerializedProperty effect, HardPointType type, GameObject extras, float size)
        {
            effect.FindPropertyRelative("type").intValue = (int)type;
            effect.FindPropertyRelative("extras").objectReferenceValue = extras;
            effect.FindPropertyRelative("sizeMultiplier").floatValue = size;
        }

        private Transform Root() => GameObject.Find("ExplosionVfxPool").transform;

        private static ParticleSystemRenderer Renderer(ExplosionVfx explosion) =>
            explosion.GetComponent<ParticleSystemRenderer>();

        private List<ExplosionVfx> PlayingExplosions()
        {
            List<ExplosionVfx> playing = new List<ExplosionVfx>();
            foreach (Transform child in Root())
            {
                ExplosionVfx explosion = child.GetComponent<ExplosionVfx>();
                if (explosion.IsPlaying)
                {
                    playing.Add(explosion);
                }
            }

            return playing;
        }

        private GameObject Track(GameObject gameObject)
        {
            _gameObjects.Add(gameObject);
            return gameObject;
        }

        private sealed class FakeFogVisibility : IFogVisibilityFacade
        {
            public event System.Action<bool> VisibilityChanged { add { } remove { } }
            public bool IsHiddenByFog { get; set; }
        }
    }
}
