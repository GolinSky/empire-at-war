using System;
using System.Collections.Generic;
using System.Reflection;
using EmpireAtWar.Components.Ui.Tooltip;
using EmpireAtWar.Controllers.Game;
using EmpireAtWar.Entities.BaseEntity;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Models.Players;
using EmpireAtWar.Entities.SuperWeapons;
using EmpireAtWar.Entities.SuperWeapons.Controller;
using EmpireAtWar.Entities.SuperWeapons.Ui;
using EmpireAtWar.Services.Audio;
using EmpireAtWar.Services.PlayerCommands;
using EmpireAtWar.Services.ShipAbilities;
using EmpireAtWar.Services.Vision;
using EmpireAtWar.Services.SuperWeapons;
using EmpireAtWar.Models.Health;
using EmpireAtWar.Services.BattleNotifications;
using EmpireAtWar.Services.Input;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Audio")]
    public sealed class SuperWeaponAudioTests
    {
        [Test]
        public void InterfaceAudio_InitializesBeforePlayerScopesAndReleasesSourcesAndSubscriptions()
        {
            InterfaceSfxData data = ScriptableObject.CreateInstance<InterfaceSfxData>();
            ShipSfxData shipData = ScriptableObject.CreateInstance<ShipSfxData>();
            GameObject root = new GameObject("Interface lifecycle test");
            try
            {
                ShipSfxSources sources = root.AddComponent<ShipSfxSources>();
                AudioSource voice = root.AddComponent<AudioSource>();
                SetField(sources, "voice", voice);
                var relations = TestPlayers.CreateDuel();
                ShipAbilityService abilities = new ShipAbilityService(null, relations,
                    new VisionService(relations, fogEnabled: false));
                InterfaceSfxService service = new InterfaceSfxService(data, shipData, sources);
                AbilityTargetingSfx targeting = new AbilityTargetingSfx(abilities, service,
                    TestPlayers.CreateLocalPlayer(TestPlayers.CreateDuel()));
                LifecycleOrderAttribute order = typeof(InterfaceSfxService).GetCustomAttribute<LifecycleOrderAttribute>();
                Assert.That(order.Initialize, Is.LessThan(LifecycleOrders.PLAYER_SCOPES_INITIALIZE));
                service.Initialize();
                targeting.Initialize();
                Assert.That(service.IsAnnouncing, Is.False);
                AudioSource[] created =
                {
                    (AudioSource)typeof(InterfaceSfxService).GetField("_ui", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(service),
                    (AudioSource)typeof(InterfaceSfxService).GetField("_announcer", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(service)
                };
                foreach (AudioSource source in created)
                {
                    Assert.That(source.spatialBlend, Is.Zero);
                    Assert.That(source.ignoreListenerPause, Is.True);
                    Assert.That(source.playOnAwake, Is.False);
                }
                Assert.That(GetEvent(abilities, "TargetRejected").GetInvocationList(), Has.Length.EqualTo(1));
                Assert.That(GetEvent(abilities, "TargetingCanceled").GetInvocationList(), Has.Length.EqualTo(1));
                targeting.LateDispose();
                service.LateDispose();
                Assert.That(root.transform.childCount, Is.Zero);
                Assert.That(GetEvent(abilities, "TargetRejected"), Is.Null);
                Assert.That(GetEvent(abilities, "TargetingCanceled"), Is.Null);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(data);
                UnityEngine.Object.DestroyImmediate(shipData);
            }
        }

        private static Delegate GetEvent(object instance, string name) => (Delegate)instance.GetType()
            .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(instance);

        [Test]
        public void AnnouncementPriority_ProtectsWarningsAndAllowsDefeatToInterrupt()
        {
            InterfaceSfxData data = ScriptableObject.CreateInstance<InterfaceSfxData>();
            ShipSfxData shipData = ScriptableObject.CreateInstance<ShipSfxData>();
            GameObject root = new GameObject("Announcement priority test");
            AudioClip progress = AudioClip.Create("Progress", 441000, 1, 44100, false);
            AudioClip warning = AudioClip.Create("Warning", 441000, 1, 44100, false);
            AudioClip defeat = AudioClip.Create("Defeat", 441000, 1, 44100, false);
            ShipSfxSources sources = root.AddComponent<ShipSfxSources>();
            SetField(sources, "voice", root.AddComponent<AudioSource>());
            InterfaceSfxService service = new InterfaceSfxService(data, shipData, sources);
            service.Initialize();
            try
            {
                Assert.That(service.TryPlayAnnouncement(progress, AnnouncementPriority.Progress), Is.True);
                Assert.That(service.IsAnnouncing, Is.True);
                Assert.That(service.TryPlayAnnouncement(warning, AnnouncementPriority.Warning), Is.True);
                Assert.That(service.TryPlayAnnouncement(progress, AnnouncementPriority.Progress), Is.False);
                Assert.That(service.TryPlayAnnouncement(progress, AnnouncementPriority.Notification), Is.False);
                Assert.That(service.TryPlayAnnouncement(warning, AnnouncementPriority.Warning), Is.False);
                AudioSource announcer = (AudioSource)typeof(InterfaceSfxService)
                    .GetField("_announcer", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(service);
                service.PlayAnnouncement(progress);
                Assert.That(announcer.clip, Is.SameAs(progress), "Orbital speech replaces a station warning.");
                service.PlayAnnouncement(warning);
                Assert.That(announcer.clip, Is.SameAs(warning), "New orbital speech replaces previous orbital speech.");
                Assert.That(service.TryPlayAnnouncement(defeat, AnnouncementPriority.Defeat), Is.True);
                Assert.That(service.TryPlayAnnouncement(warning, AnnouncementPriority.Warning), Is.False);
                Assert.That(service.TryPlayAnnouncement(defeat, AnnouncementPriority.Defeat), Is.False);
                service.PlayAnnouncement(progress);
                Assert.That(announcer.clip, Is.SameAs(defeat));
            }
            finally
            {
                service.LateDispose();
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(data);
                UnityEngine.Object.DestroyImmediate(shipData);
                UnityEngine.Object.DestroyImmediate(progress);
                UnityEngine.Object.DestroyImmediate(warning);
                UnityEngine.Object.DestroyImmediate(defeat);
            }
        }

        [TestCase(AnnouncementPriority.Progress, false)]
        [TestCase(AnnouncementPriority.Notification, false)]
        [TestCase(AnnouncementPriority.Warning, false)]
        [TestCase(AnnouncementPriority.Warning, true)]
        [TestCase(AnnouncementPriority.Defeat, false)]
        public void StationUpgradeFollowUp_ReservesItsTurnAndAllowsUrgentInterruption(AnnouncementPriority priority, bool orbital)
        {
            InterfaceSfxData data = ScriptableObject.CreateInstance<InterfaceSfxData>();
            ShipSfxData shipData = ScriptableObject.CreateInstance<ShipSfxData>();
            GameObject root = new GameObject("Announcement sequence test");
            AudioClip upgrade = AudioClip.Create("Upgrade", 441000, 1, 44100, false);
            AudioClip construction = AudioClip.Create("Construction", 441000, 1, 44100, false);
            AudioClip interrupt = AudioClip.Create("Interrupt", 441000, 1, 44100, false);
            ShipSfxSources sources = root.AddComponent<ShipSfxSources>();
            SetField(sources, "voice", root.AddComponent<AudioSource>());
            InterfaceSfxService service = new InterfaceSfxService(data, shipData, sources);
            service.Initialize();
            try
            {
                AudioSource announcer = (AudioSource)typeof(InterfaceSfxService)
                    .GetField("_announcer", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(service);
                Assert.That(service.TryPlayStationUpgrade(upgrade, construction), Is.True);
                service.Tick();
                Assert.That(announcer.clip, Is.SameAs(upgrade), "Follow-up waits for playback to finish.");
                announcer.Stop();
                Assert.That(service.IsAnnouncing, Is.True, "The pending follow-up reserves the inter-line gap.");
                bool urgent = priority < AnnouncementPriority.Notification;
                if (orbital) service.PlayAnnouncement(interrupt);
                else Assert.That(service.TryPlayAnnouncement(interrupt, priority), Is.EqualTo(urgent));
                service.Tick();
                Assert.That(announcer.clip, Is.SameAs(urgent ? interrupt : construction));
                announcer.Stop();
                service.Tick();
                Assert.That(service.IsAnnouncing, Is.False, "Follow-up plays once or is cancelled by urgent speech.");
            }
            finally
            {
                service.LateDispose();
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(data);
                UnityEngine.Object.DestroyImmediate(shipData);
                UnityEngine.Object.DestroyImmediate(upgrade);
                UnityEngine.Object.DestroyImmediate(construction);
                UnityEngine.Object.DestroyImmediate(interrupt);
            }
        }

        [TestCase(SuperWeaponType.IonCannon)]
        [TestCase(SuperWeaponType.HypervelocityGun)]
        [TestCase(SuperWeaponType.PlasmaCannon)]
        public void Announcer_SuppressesStartupAndRestoreButAnnouncesPurchaseAndFireableReady(SuperWeaponType type)
        {
            InterfaceSfxData data = ScriptableObject.CreateInstance<InterfaceSfxData>();
            AudioClip bought = AudioClip.Create("Bought", 1, 1, 44100, false);
            AudioClip ready = AudioClip.Create("Ready", 1, 1, 44100, false);
            AudioClip firing = AudioClip.Create("Firing", 1, 1, 44100, false);
            try
            {
                string chargingField = type switch
                {
                    SuperWeaponType.IonCannon => "ionCharging",
                    SuperWeaponType.HypervelocityGun => "hypervelocityCharging",
                    _ => "orbitalBought"
                };
                string availableField = type switch
                {
                    SuperWeaponType.IonCannon => "ionAvailable",
                    SuperWeaponType.HypervelocityGun => "hypervelocityAvailable",
                    _ => "orbitalAvailable"
                };
                string firingField = type switch
                {
                    SuperWeaponType.IonCannon => "ionFiring",
                    SuperWeaponType.HypervelocityGun => "hypervelocityFiring",
                    _ => "orbitalFiring"
                };
                SetField(data, chargingField, bought);
                SetField(data, availableField, ready);
                SetField(data, firingField, firing);
                SuperWeaponModel model = new SuperWeaponModel();
                RecordingInterfaceAudio audio = new RecordingInterfaceAudio();
                FireService fire = new FireService();
                OwnedEntity target = new OwnedEntity(TestPlayers.Enemy);
                IPlayerCommandSink commands = new DirectSuperWeaponSink(new HumanSuperWeaponCommandHandler(
                    TestPlayers.Slot(TestPlayers.CreateDuel(), TestPlayers.Human), model, fire, new PlayerCommandHandlers()), target);
                using InputActionsProvider inputActions = new InputActionsProvider();
                SuperWeaponUiController presenter = new SuperWeaponUiController(
                    superWeaponFireService: fire, viewProvider: null, routeNavigation: null, abilities: null,
                    localPlayer: TestPlayers.CreateLocalPlayer(TestPlayers.CreateDuel()), uiService: null, cancelRouter: null, tooltipService: null,
                    faction: null, bindings: null, battleState: null, model: model,
                    targeting: new SuperWeaponTargetingModel(), unitTargeting: null, data: null,
                    interfaceAudio: audio, interfaceData: data, commands: commands,
                    notifications: new BattleNotificationFeed(), pointer: null, inputActions: inputActions,
                    roster: null, requestFactory: null, economy: null, secondStation: null, productionAccess: null,
                    constructionCancellation: null);
                SetField(presenter, "_view", new View());
                var states = (Dictionary<SuperWeaponType, SuperWeaponState>)typeof(SuperWeaponUiController)
                    .GetField("_lastStates", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(presenter);
                foreach (SuperWeaponType weapon in Enum.GetValues(typeof(SuperWeaponType)))
                    states[weapon] = SuperWeaponState.Unavailable;
                MethodInfo handler = typeof(SuperWeaponUiController).GetMethod("HandleStateChanged",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                model.OnStateChanged += (weapon, state) => handler.Invoke(presenter, new object[] { weapon, state });
                MethodInfo fired = typeof(SuperWeaponUiController).GetMethod("HandleFired",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                fire.Fired += (issuer, weapon, entity) => fired.Invoke(presenter, new object[] { issuer, weapon, entity });

                model.StartCharging(type);
                model.CompleteCharging(type);
                Assert.That(audio.Clips, Is.Empty, "Battle initialization must be silent.");
                presenter.UpdateState(BattleState.Running);
                model.Restore(type, SuperWeaponState.Ready, 0f);
                Assert.That(audio.Clips, Is.Empty, "Save loading must be silent.");
                Assert.That(model.IsRestoring, Is.False);
                model.Consume(type);
                model.StartCharging(type);
                Assert.That(audio.Clips, Is.EqualTo(new[] { bought }));
                model.CompleteCharging(type);
                Assert.That(audio.Clips, Is.EqualTo(new[] { bought }), "A cooldown-blocked charge is not available.");
                model.Tick(SuperWeaponModel.COOLDOWN_DURATION);
                Assert.That(audio.Clips, Is.EqualTo(new[] { bought, ready }));
                MethodInfo submit = typeof(SuperWeaponUiController).GetMethod("HandleTargetSubmitted",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                submit.Invoke(presenter, new object[] { type, null });
                Assert.That(audio.Rejections, Is.EqualTo(1));
                Assert.That(model.CanFire(type), Is.True, "Rejected targets must retain the charge.");
                Assert.That(fire.Shots, Is.Zero);
                fire.Accept = true;
                submit.Invoke(presenter, new object[] { type, target });
                Assert.That(audio.Clips, Is.EqualTo(new[] { bought, ready, firing }));
                Assert.That(fire.Shots, Is.EqualTo(1));
                Assert.That(model.CanFire(type), Is.False);

                submit.Invoke(presenter, new object[] { type, target });
                Assert.That(fire.Shots, Is.EqualTo(1));
                Assert.That(audio.Clips, Has.Count.EqualTo(3), "A host-rejected cooldown command must not announce firing.");
                fired.Invoke(presenter, new object[] { TestPlayers.Enemy, type, new OwnedEntity(TestPlayers.Enemy) });
                Assert.That(audio.Clips, Has.Count.EqualTo(3), "Unrelated strikes must not announce local firing.");
                fired.Invoke(presenter, new object[] { TestPlayers.Enemy, type, new OwnedEntity(TestPlayers.Human) });
                Assert.That(audio.Clips, Is.EqualTo(new[] { bought, ready, firing, firing }),
                    "An incoming enemy strike warns the local player.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(data);
                UnityEngine.Object.DestroyImmediate(bought);
                UnityEngine.Object.DestroyImmediate(ready);
                UnityEngine.Object.DestroyImmediate(firing);
            }
        }

        [TestCase(SuperWeaponType.IonCannon, "I000_RHD6301_ENG", "I000_RHD2401_ENG", "I000_RHD6302_ENG")]
        [TestCase(SuperWeaponType.HypervelocityGun, "I000_EHD6303_ENG", "I000_EHD2402_ENG", "I000_EHD6304_ENG")]
        public void WeaponAnnouncementsUseNamedChargingReadyAndFiringRecordings(
            SuperWeaponType type, string charging, string ready, string firing)
        {
            var data = AssetDatabase.LoadAssetAtPath<InterfaceSfxData>(
                "Assets/Settings/Data/Models/Audio/InterfaceSfxData.asset");
            Assert.That(data.GetOrbitalBought(type).name, Is.EqualTo(charging));
            Assert.That(data.GetOrbitalAvailable(type).name, Is.EqualTo(ready));
            Assert.That(data.GetOrbitalFiring(type).name, Is.EqualTo(firing));
        }

        [Test]
        public void PlasmaRetainsGenericOrbitalAnnouncements()
        {
            var data = AssetDatabase.LoadAssetAtPath<InterfaceSfxData>(
                "Assets/Settings/Data/Models/Audio/InterfaceSfxData.asset");
            using var serialized = new SerializedObject(data);
            Assert.That(data.GetOrbitalBought(SuperWeaponType.PlasmaCannon),
                Is.SameAs(serialized.FindProperty("orbitalBought").objectReferenceValue));
            Assert.That(data.GetOrbitalAvailable(SuperWeaponType.PlasmaCannon),
                Is.SameAs(serialized.FindProperty("orbitalAvailable").objectReferenceValue));
            Assert.That(data.GetOrbitalFiring(SuperWeaponType.PlasmaCannon),
                Is.SameAs(serialized.FindProperty("orbitalFiring").objectReferenceValue));
        }

        private static void SetField(object target, string field, object value) => target.GetType()
            .GetField(field, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(target, value);

        private sealed class RecordingInterfaceAudio : IInterfaceSfxService
        {
            public List<AudioClip> Clips { get; } = new();
            public bool IsAnnouncing => false;
            public int Rejections { get; private set; }
            public void PlayRejected() => Rejections++;
            public void PlayAbilityTargetingCanceled() { }
            public void PlayAnnouncement(AudioClip clip) => Clips.Add(clip);
            public bool TryPlayAnnouncement(AudioClip clip, AnnouncementPriority priority) { Clips.Add(clip); return true; }
            public bool TryPlayStationUpgrade(AudioClip clip, AudioClip newConstruction) { Clips.Add(clip); return true; }
        }

        private sealed class DirectSuperWeaponSink : IPlayerCommandSink
        {
            private readonly ISuperWeaponCommandHandler _handler;
            private readonly IEntity _target;

            public DirectSuperWeaponSink(ISuperWeaponCommandHandler handler, IEntity target)
            {
                _handler = handler;
                _target = target;
            }

            public void Submit(FireSuperWeaponCommand command) => _handler.Fire(command.Type, _target);
            public void Submit(UnitOrderCommand command) => throw new NotSupportedException();
            public void Submit(PurchaseUnitCommand command) => throw new NotSupportedException();
            public void Submit(CancelPurchaseCommand command) => throw new NotSupportedException();
            public void Submit(BuildSiteFacilityCommand command) => throw new NotSupportedException();
            public void Submit(ShipAbilityCommand command) => throw new NotSupportedException();
            public void Submit(DeployReinforcementCommand command) => throw new NotSupportedException();
            public void Submit(PlaceMarkerCommand command) => throw new NotSupportedException();
            public void Submit(DestroyShipCommand command) => throw new NotSupportedException();
        }

        private sealed class FireService : ISuperWeaponFireService
        {
            public bool Accept { get; set; }
            public int Shots { get; private set; }
            public event Action<PlayerId, SuperWeaponType, IEntity> Fired;
            public bool CanTarget(PlayerId owner, IEntity target) => Accept;
            public void Fire(PlayerId issuer, SuperWeaponType type, IEntity target)
            {
                Shots++;
                Fired?.Invoke(issuer, type, target);
            }
        }

        private sealed class OwnedEntity : IEntity
        {
            public long Id => 1;
            public IHealthModelObserver HealthModel => throw new NotSupportedException();
            public PlayerId Owner { get; }
            public OwnedEntity(PlayerId owner) => Owner = owner;
            public bool TryGetFacade<TFacade>(out TFacade entityFacade) where TFacade : IEntityFacade =>
                throw new NotSupportedException();
            public TFacade GetFacade<TFacade>() where TFacade : IEntityFacade => throw new NotSupportedException();
        }

        private sealed class View : ISuperWeaponsView
        {
            public TooltipHoverView TooltipHover => null;
            public event Action<SuperWeaponType> Pressed { add { } remove { } }
            public event Action<SuperWeaponType> PurchaseRequested { add { } remove { } }
            public event Action ToggleRequested { add { } remove { } }
            public event Action CloseRequested { add { } remove { } }
            public void Initialize() { }
            public void Dispose() { }
            public void SetReady(SuperWeaponType type, bool ready) { }
            public void SetRow(SuperWeaponType type, SuperWeaponState state, bool canAct, string detail, float progress) { }
            public void BlinkRejected(SuperWeaponType type) { }
            public void SetPending(SuperWeaponType? type) { }
            public void SetOpen(bool open) { }
            public bool ContainsScreenPoint(Vector2 position) => throw new NotSupportedException();
            public void SetAvailable(bool available) { }
            public void SetBattleAvailable(bool available) { }
        }
    }
}
