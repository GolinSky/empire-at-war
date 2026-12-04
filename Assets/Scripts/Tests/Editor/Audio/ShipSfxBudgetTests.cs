using EmpireAtWar.Battle.Combat;
using System;
using System.Reflection;
using System.Collections.Generic;
using System.Runtime.Serialization;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Platform.Audio;
using EmpireAtWar.Platform.Camera;
using NUnit.Framework;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Jobs;
using Utilities.ScriptUtils.Math;
using UnityCamera = UnityEngine.Camera;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Audio")]
    public sealed class ShipSfxBudgetTests
    {
        private const BindingFlags PRIVATE_INSTANCE = BindingFlags.Instance | BindingFlags.NonPublic;
        private ShipSfxData _data;
        private ShipSfxService _service;
        private Array _slots;
        private Type _slotType;

        [SetUp]
        public void SetUp()
        {
            _data = ScriptableObject.CreateInstance<ShipSfxData>();
            SetField(_data, "engineVoices", 2);
            SetField(_data, "perShipVoices", 2);
            // Slot selection is pure bookkeeping; no AudioSource or mixer is needed for these tests.
            _service = (ShipSfxService)FormatterServices.GetUninitializedObject(typeof(ShipSfxService));
            _slotType = typeof(ShipSfxService).GetNestedType("VoiceSlot", BindingFlags.NonPublic);
            _slots = Array.CreateInstance(_slotType, 4);
            SetField(_service, "_data", _data);
            SetField(_service, "_slots", _slots);
            // Cooldowns run on battle time (W8-h).
            SetField(_service, "_clock", new BattleClock(new SkirmishStateModel()));
        }

        [TearDown]
        public void TearDown() => UnityEngine.Object.DestroyImmediate(_data);

        [Test]
        public void DifferentEngineProfilesShareTheEngineCapEvenWithFreeSlots()
        {
            AddSlot(0, Profile(10f), true);
            AddSlot(1, Profile(10f), true);
            Assert.That(FindSlot(Profile(10f), true), Is.EqualTo(-1));
        }

        [Test]
        public void StrongerEngineReplacesAnEngineRatherThanAQuieterWeapon()
        {
            AddSlot(0, Profile(10f), true);
            AddSlot(1, Profile(15f), true);
            AddSlot(2, Profile(1f), false);
            Assert.That(FindSlot(Profile(20f), true), Is.EqualTo(0));
        }

        [Test]
        public void FullEngineBudgetDoesNotBlockOtherSounds()
        {
            AddSlot(0, Profile(10f), true);
            AddSlot(1, Profile(10f), true);
            Assert.That(FindSlot(Profile(5f), false), Is.GreaterThanOrEqualTo(2));
        }

        [Test]
        public void ShipsOwnWeaponsDoNotBlockItsEngine()
        {
            var ship = new ShipSfxHandle(100, default, null, null);
            AddSlot(0, Profile(60f), false, ship);
            AddSlot(1, Profile(60f), false, ship);
            Assert.That(FindSlot(ship, Profile(10f), true), Is.GreaterThanOrEqualTo(2));
        }

        [Test]
        public void ShipAtItsVoiceCapReplacesAWeaponRatherThanItsEngine()
        {
            var ship = new ShipSfxHandle(100, default, null, null);
            AddSlot(0, Profile(1f), true, ship);
            AddSlot(1, Profile(30f), false, ship);
            AddSlot(2, Profile(30f), false, ship);
            Assert.That(FindSlot(ship, Profile(50f), false), Is.EqualTo(1));
        }

        [Test]
        public void HigherPriorityWinsASlotEvenAtTheScreenEdge()
        {
            for (int i = 0; i < 4; i++) AddSlot(i, Profile(60f), false);
            Assert.That(FindSlot(Profile(80f), false, 0.27f), Is.GreaterThanOrEqualTo(0));
            Assert.That(FindSlot(Profile(50f), false, 1f), Is.EqualTo(-1));
        }

        [Test]
        public void VoiceSilencedByTheCameraIsReplacedFirst()
        {
            AddSlot(0, Profile(30f), false);
            AddSlot(1, Profile(90f), false, gain: 0f);
            AddSlot(2, Profile(30f), false);
            AddSlot(3, Profile(30f), false);
            Assert.That(FindSlot(Profile(40f), false, 1f), Is.EqualTo(1));
        }

        [Test]
        public void AnnouncementBlocksUnitChatterBeforeItTouchesTheVoiceSource()
        {
            SetField(_service, "_interfaceSfx", new AnnouncingInterface());
            Assert.That(_service.TryPlayVoice(null), Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void HostileAudio_UsesHullOrFiringRevealAndStillHonorsCloak(bool firingReveal)
        {
            var root = new GameObject("Audio vision test");
            var cameraData = ScriptableObject.CreateInstance<CameraData>();
            SetField(cameraData, "<ZoomRange>k__BackingField", new FloatRange());
            var transforms = new TransformAccessArray(1);
            var audible = new NativeArray<byte>(1, Allocator.Temp);
            try
            {
                UnityCamera camera = root.AddComponent<UnityCamera>();
                CameraService cameraService = root.AddComponent<CameraService>();
                SetField(cameraService, "sceneCamera", camera);
                var unitObject = new GameObject("Hull");
                unitObject.transform.SetParent(root.transform);
                unitObject.transform.position = new Vector3(0f, 0f, 100f);
                var entity = new AudibleEntity(unitObject.transform);
                var entities = new EntityLocator();
                entities.AddEntity(entity);
                var players = TestPlayers.CreateDuel();
                var player = TestPlayers.CreateLocalPlayer(players);
                var vision = new VisionService(players, true, () => 0f);
                var source = new GameObject("Vision source");
                source.transform.SetParent(root.transform);
                source.transform.position = new Vector3(0f, 0f, 150f);
                if (firingReveal) vision.Reveal(player.Id, entity.Id, 5f);
                else vision.Register(player.Id, source.transform, 5f);
                Assert.That(vision.IsVisible(player.Id, unitObject.transform.position), Is.False);
                SetField(_service, "_cameraService", cameraService);
                SetField(_service, "_cameraData", cameraData);
                SetField(_service, "_visionService", vision);
                SetField(_service, "_localPlayer", player);
                SetField(_service, "_entities", entities);
                var handle = new ShipSfxHandle(entity.Id, entity.Owner, entity.Health(), entity.Modifiers);
                object[] gainArgs = { entity.Owner, handle, unitObject.transform.position, false, 0f };
                MethodInfo getGain = typeof(ShipSfxService).GetMethod("GetGain", PRIVATE_INSTANCE);
                Assert.That((float)getGain.Invoke(_service, gainArgs), Is.GreaterThan(0f));

                var ambience = (ShipAmbienceService)FormatterServices.GetUninitializedObject(typeof(ShipAmbienceService));
                transforms.Add(unitObject.transform);
                SetField(ambience, "_units", new List<IEntity> { entity });
                SetField(ambience, "_transforms", transforms);
                SetField(ambience, "_audible", audible);
                SetField(ambience, "_vision", vision);
                SetField(ambience, "_player", player);
                MethodInfo refreshMask = typeof(ShipAmbienceService).GetMethod("RefreshMask", PRIVATE_INSTANCE);
                refreshMask.Invoke(ambience, null);
                Assert.That(audible[0], Is.EqualTo(1));

                entity.Modifiers.SetCloaked(true);
                Assert.That((float)getGain.Invoke(_service, gainArgs), Is.Zero);
                refreshMask.Invoke(ambience, null);
                Assert.That(audible[0], Is.Zero);
                entity.Modifiers.SetCloaked(false);
                vision.Unregister(source.transform);
                vision.ForgetReveals(entity.Id);
                Assert.That((float)getGain.Invoke(_service, gainArgs), Is.Zero);
                refreshMask.Invoke(ambience, null);
                Assert.That(audible[0], Is.Zero);
            }
            finally
            {
                transforms.Dispose();
                audible.Dispose();
                UnityEngine.Object.DestroyImmediate(cameraData);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private sealed class AudibleEntity : IEntity, ICombatModifiersFacade
        {
            private readonly ShipVisionFootprintFacade _footprint;
            public long Id => 42;
            public PlayerId Owner => TestPlayers.Enemy;
            public IEntityStatus Status { get; } = new HealthStub();
            public CombatModifiers Modifiers { get; } = new CombatModifiers();

            public AudibleEntity(Transform transform) => _footprint = new ShipVisionFootprintFacade(transform, Id,
                new[] { new Vector2(-20f, -50f), new Vector2(20f, -50f), new Vector2(0f, 50f) });

            public bool TryGetFacade<TFacade>(out TFacade entityFacade) where TFacade : IEntityFacade
            { if (EmpireAtWar.Tests.Editor.TestHealthFacade.TryGet(Status, out entityFacade)) return true;

                if (_footprint is TFacade footprint) { entityFacade = footprint; return true; }
                if (this is TFacade modifiers) { entityFacade = modifiers; return true; }
                entityFacade = default;
                return false;
            }

            public TFacade GetFacade<TFacade>() where TFacade : IEntityFacade =>
                EmpireAtWar.Tests.Editor.TestHealthFacade.TryGet(Status, out TFacade healthFacade) ? healthFacade :
                TryGetFacade(out TFacade facade) ? facade : throw new InvalidOperationException();
        }

        private void AddSlot(int index, SfxProfile sound, bool engine, ShipSfxHandle owner = null,
            float gain = 1f, bool weapon = false)
        {
            object slot = Activator.CreateInstance(_slotType);
            _slotType.GetField("Owner").SetValue(slot, owner ?? new ShipSfxHandle(index, default, null, null));
            _slotType.GetField("Sound").SetValue(slot, sound);
            _slotType.GetField("Gain").SetValue(slot, gain);
            _slotType.GetField("Level").SetValue(slot, gain);
            _slotType.GetField("IsWeapon").SetValue(slot, weapon);
            _slotType.GetField("EndsAt").SetValue(slot, 10f);
            _slotType.GetField("VolumeScale").SetValue(slot, 1f);
            _slotType.GetField("IsEngine").SetValue(slot, engine);
            _slots.SetValue(slot, index);
        }

        [Test]
        public void HyperspaceBypassesBurstBudgetAndKeepsCameraAttenuation()
        {
            var root = new GameObject("Hyperspace audio test");
            var clip = AudioClip.Create("Hyperspace exit", 44100, 1, 44100, false);
            var cameraData = ScriptableObject.CreateInstance<CameraData>();
            SetField(cameraData, "<ZoomRange>k__BackingField", new FloatRange());
            try
            {
                AudioSource source = SetUpFullStartWindow(root, cameraData, out Queue<float> starts);
                var hyperspace = Profile(80f);
                SetField(hyperspace, "clip", clip);
                SetField(_data, "hyperspace", hyperspace);
                var regular = Profile(30f);
                SetField(regular, "clip", clip);
                var ship = new ShipSfxHandle(100, TestPlayers.Human, new HealthStub(), null);
                var landing = new Vector3(0f, 0f, 100f);

                Assert.That(_service.TryPlayOneShot(ship, regular, landing), Is.False);
                Assert.That(_service.TryPlayOneShot(ship, hyperspace, -landing), Is.False);
                Assert.That(_service.TryPlayOneShot(ship, hyperspace, landing), Is.True);
                Assert.That(source.clip, Is.SameAs(clip));
                Assert.That(starts.Count, Is.EqualTo(_data.StartsPerWindow));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(cameraData);
                UnityEngine.Object.DestroyImmediate(clip);
            }
        }

        [Test]
        public void ImportantCuesPassAFullStartWindowButWeaponsDoNot()
        {
            var root = new GameObject("Start window test");
            var clip = AudioClip.Create("Explosion", 44100, 1, 44100, false);
            var cameraData = ScriptableObject.CreateInstance<CameraData>();
            SetField(cameraData, "<ZoomRange>k__BackingField", new FloatRange());
            try
            {
                SetUpFullStartWindow(root, cameraData, out Queue<float> starts);
                var explosion = Profile(65f);
                SetField(explosion, "clip", clip);
                var loudWeapon = Profile(90f);
                SetField(loudWeapon, "clip", clip);
                var ship = new ShipSfxHandle(100, TestPlayers.Human, new HealthStub(), null);
                var landing = new Vector3(0f, 0f, 100f);
                MethodInfo request = typeof(ShipSfxService).GetMethod("Request", PRIVATE_INSTANCE);

                Assert.That(request.Invoke(_service, new object[]
                {
                    ship.Owner, ship, loudWeapon, landing, null, false, 1f, 1f, 0f, false, false, true, false
                }), Is.False, "Weapon bursts stay throttled whatever their priority.");
                Assert.That(_service.TryPlayOneShot(ship, explosion, landing), Is.True);
                Assert.That(starts.Count, Is.EqualTo(_data.StartsPerWindow));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(cameraData);
                UnityEngine.Object.DestroyImmediate(clip);
            }
        }

        [Test]
        public void ShieldImpactSkipsTheShipVoiceCapAndTheStartThrottle()
        {
            var root = new GameObject("Shield impact test");
            var clip = AudioClip.Create("Shield impact", 44100, 1, 44100, false);
            var cameraData = ScriptableObject.CreateInstance<CameraData>();
            SetField(cameraData, "<ZoomRange>k__BackingField", new FloatRange());
            try
            {
                AudioSource source = SetUpFullStartWindow(root, cameraData, out Queue<float> starts);
                var impact = Profile(50f);
                SetField(impact, "clip", clip);
                SetField(impact, "maxInstances", 3);
                SetField(_data, "shieldImpact", impact);
                var ship = new ShipSfxHandle(100, TestPlayers.Human, new HealthStub(), null);
                AddSlot(0, Profile(60f), false, ship);
                AddSlot(1, Profile(60f), false, ship);
                var hit = new Vector3(0f, 0f, 100f);

                Assert.That(_service.TryPlayOneShot(ship, impact, hit), Is.False, "A regular ship cue waits for the throttle.");
                Assert.That(_service.TryPlayShieldImpact(ship, hit), Is.True);
                Assert.That(source.clip, Is.SameAs(clip));
                Assert.That(starts.Count, Is.EqualTo(_data.StartsPerWindow));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(cameraData);
                UnityEngine.Object.DestroyImmediate(clip);
            }
        }

        [Test]
        public void WeaponsShareOneBudgetThatNeverLowersCues()
        {
            var root = new GameObject("Weapon budget test");
            try
            {
                var sources = root.AddComponent<ShipSfxSources>();
                var audioSources = new AudioSource[4];
                for (int i = 0; i < audioSources.Length; i++) audioSources[i] = root.AddComponent<AudioSource>();
                SetField(sources, "sfx", audioSources);
                SetField(sources, "voice", audioSources[0]);
                SetField(_service, "_sources", sources);
                SetField(_service, "_interfaceSfx", new AnnouncingInterface { IsAnnouncing = false });
                SetField(_service, "_hasDuckState", true);
                var loud = Profile(30f);
                SetField(loud, "volume", 1f);
                AddSlot(0, loud, false, weapon: true);
                AddSlot(1, loud, false, weapon: true);
                AddSlot(2, loud, false, weapon: true);
                AddSlot(3, loud, false);
                typeof(ShipSfxService).GetMethod("ApplyMix", PRIVATE_INSTANCE).Invoke(_service, null);
                float weapons = Mathf.Sqrt(3f) * audioSources[0].volume;
                Assert.That(weapons, Is.LessThan(1f), "All guns together stay under full scale.");
                Assert.That(audioSources[1].volume, Is.EqualTo(audioSources[0].volume).Within(0.001f));
                Assert.That(audioSources[3].volume, Is.EqualTo(1f).Within(0.001f),
                    "The number of guns firing must not lower a cue.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void MixSumsByPowerAndEnginesKeepTheirOwnBudget()
        {
            var root = new GameObject("Mix test");
            try
            {
                var sources = root.AddComponent<ShipSfxSources>();
                var audioSources = new AudioSource[4];
                for (int i = 0; i < audioSources.Length; i++) audioSources[i] = root.AddComponent<AudioSource>();
                SetField(sources, "sfx", audioSources);
                SetField(sources, "voice", audioSources[0]);
                SetField(_service, "_sources", sources);
                SetField(_service, "_interfaceSfx", new AnnouncingInterface { IsAnnouncing = false });
                SetField(_service, "_hasDuckState", true);
                var loud = Profile(30f);
                SetField(loud, "volume", 1f);
                AddSlot(0, loud, true);
                AddSlot(1, loud, true);
                AddSlot(2, loud, true);
                AddSlot(3, loud, false);
                typeof(ShipSfxService).GetMethod("ApplyMix", PRIVATE_INSTANCE).Invoke(_service, null);
                Assert.That(audioSources[0].volume, Is.EqualTo(1f / Mathf.Sqrt(3f)).Within(0.001f));
                Assert.That(audioSources[3].volume, Is.EqualTo(1f).Within(0.001f),
                    "Engine loops must not lower other battle sounds.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void LocalFeedbackBypassesWeaponBurstBudgetAndCameraAttenuation()
        {
            var root = new GameObject("Local feedback test");
            var clip = AudioClip.Create("Shield cue", 44100, 1, 44100, false);
            try
            {
                var sources = root.AddComponent<ShipSfxSources>();
                var audioSources = new AudioSource[4];
                for (int i = 0; i < audioSources.Length; i++) audioSources[i] = root.AddComponent<AudioSource>();
                SetField(sources, "sfx", audioSources);
                SetField(sources, "voice", audioSources[0]);
                SetField(_service, "_sources", sources);
                SetField(_service, "_audioService", new RecordingAudio());
                SetField(_service, "_localPlayer", TestPlayers.CreateLocalPlayer(TestPlayers.CreateDuel()));
                SetField(_service, "_cooldowns", new Dictionary<SfxProfile, float>());
                var starts = new Queue<float>(new[] { 0f, 0f, 0f });
                SetField(_service, "_starts", starts);
                SetField(_service, "_timeFrame", Time.frameCount);
                var sound = Profile(150f);
                SetField(sound, "clip", clip);
                SetField(sound, "localFeedback", true);
                SetField(sound, "cooldown", 0.15f);
                var ship = new ShipSfxHandle(100, TestPlayers.Human, new HealthStub(), null);
                Assert.That(_service.TryPlayOneShot(ship, sound, new Vector3(999f, 0f, -999f)), Is.True);
                Assert.That(starts.Count, Is.EqualTo(3), "Feedback must not consume weapon burst slots.");
                Assert.That(_service.TryPlayOneShot(ship, sound, Vector3.zero), Is.False, "Feedback still obeys its own cooldown.");
                object slot = _slots.GetValue(3);
                Assert.That(_slotType.GetField("Gain").GetValue(slot), Is.EqualTo(1f));
                Assert.That(_slotType.GetField("Pan").GetValue(slot), Is.EqualTo(0f));
                Assert.That(audioSources[3].priority, Is.LessThan(128));
                Assert.That(audioSources[3].spatialBlend, Is.Zero);
                var weapon = Profile(30f);
                SetField(weapon, "volume", 1f);
                AddSlot(0, weapon, false);
                AddSlot(1, weapon, false);
                SetField(_service, "_interfaceSfx", new AnnouncingInterface { IsAnnouncing = false });
                SetField(_service, "_hasDuckState", true);
                typeof(ShipSfxService).GetMethod("ApplyMix", PRIVATE_INSTANCE).Invoke(_service, null);
                Assert.That(audioSources[3].volume, Is.EqualTo(sound.Volume).Within(0.001f),
                    "Battle mix normalization must not reduce local ability feedback.");
                Assert.That(audioSources[0].volume, Is.EqualTo(1f / Mathf.Sqrt(2f)).Within(0.001f));
                var enemy = new ShipSfxHandle(101, TestPlayers.Enemy, new HealthStub(), null);
                Assert.That(_service.TryPlayOneShot(enemy, sound, Vector3.zero), Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(clip);
            }
        }

        private AudioSource SetUpFullStartWindow(GameObject root, CameraData cameraData, out Queue<float> starts)
        {
            var camera = root.AddComponent<UnityCamera>();
            var cameraService = root.AddComponent<CameraService>();
            SetField(cameraService, "sceneCamera", camera);
            SetField(_service, "_cameraService", cameraService);
            SetField(_service, "_cameraData", cameraData);
            SetField(_service, "_localPlayer", TestPlayers.CreateLocalPlayer(TestPlayers.CreateDuel()));
            SetField(_service, "_audioService", new RecordingAudio());
            var sources = root.AddComponent<ShipSfxSources>();
            var source = root.AddComponent<AudioSource>();
            SetField(sources, "sfx", new AudioSource[] { null, null, null, source });
            SetField(_service, "_sources", sources);
            SetField(_service, "_cooldowns", new Dictionary<SfxProfile, float>());
            SetField(_service, "_timeFrame", Time.frameCount);
            starts = new Queue<float>(new float[_data.StartsPerWindow]);
            SetField(_service, "_starts", starts);
            return source;
        }

        private sealed class RecordingAudio : IAudioService
        {
            public void Play(AudioSource source, AudioClip clip, float volume, bool loop) { source.clip = clip; }
            public void Stop(AudioSource source) { }
            public void PlayOneShot(AudioSource source, AudioClip clip, float volume) => throw new NotSupportedException();
            public void Pause(AudioSource source) => throw new NotSupportedException();
            public void UnPause(AudioSource source) => throw new NotSupportedException();
            public void SetGamePaused(bool paused) => throw new NotSupportedException();
        }

        private sealed class HealthStub : IHealthModelObserver
        {
            public event Action OnDestroy { add { } remove { } }
            public event Action OnValueChanged { add { } remove { } }
            public ShipClass ShipClass => ShipClass.Cruiser;
            public IReadOnlyList<IReadOnlyHardPointModel> HardPointModels => Array.Empty<HardPointModel>();
            public float Hull => 1f;
            public float HullPercentage => 1f;
            public float Shields => 0f;
            public float ShieldPercentage => 0f;
            public bool IsDestroyed => false;
            public bool IsLostShieldGenerator => false;
            public bool HasUnits => true;
            public bool HasLiveHardPoints => false;
            public bool HasShields => false;
            public PlayerId Owner => TestPlayers.Human;
            public IHardPointTarget[] GetShipUnits(HardPointType hardPointType) => Array.Empty<IHardPointTarget>();
        }

        private int FindSlot(SfxProfile sound, bool engine) =>
            FindSlot(new ShipSfxHandle(100, default, null, null), sound, engine);

        private int FindSlot(SfxProfile sound, bool engine, float gain) =>
            FindSlot(new ShipSfxHandle(100, default, null, null), sound, engine, gain);

        private int FindSlot(ShipSfxHandle ship, SfxProfile sound, bool engine, float gain = 1f) =>
            (int)typeof(ShipSfxService).GetMethod("FindSlot", PRIVATE_INSTANCE)
                .Invoke(_service, new object[] { ship, sound, gain, engine });

        private static SfxProfile Profile(float priority)
        {
            var profile = new SfxProfile();
            SetField(profile, "priority", priority);
            return profile;
        }

        private static void SetField(object target, string name, object value) =>
            target.GetType().GetField(name, PRIVATE_INSTANCE).SetValue(target, value);

        private sealed class AnnouncingInterface : IInterfaceSfxService
        {
            public bool IsAnnouncing { get; set; } = true;
            public void PlayRejected() => throw new NotSupportedException();
            public void PlayAbilityTargetingCanceled() => throw new NotSupportedException();
            public void PlayAnnouncement(AudioClip clip) => throw new NotSupportedException();
            public bool TryPlayAnnouncement(AudioClip clip, AnnouncementPriority priority) => throw new NotSupportedException();
            public bool TryPlayStationUpgrade(AudioClip clip, AudioClip newConstruction) => throw new NotSupportedException();
        }
    }
}
