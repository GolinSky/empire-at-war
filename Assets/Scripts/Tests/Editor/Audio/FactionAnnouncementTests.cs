using EmpireAtWar.Battle.Vision;
using System;
using System.Collections.Generic;
using System.Reflection;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using EmpireAtWar.Platform.Audio;
using EmpireAtWar.Platform.Camera;
using EmpireAtWar.Platform.Networking;
using EmpireAtWar.Platform.Networking.Messages;
using EmpireAtWar.Ui.Hud.Notifications;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Audio")]
    public sealed class FactionAnnouncementTests
    {
        private const string DATA_PATH = "Assets/Settings/Data/Models/Audio/InterfaceSfxData.asset";
        private readonly List<UnityEngine.Object> _created = new();
        private RecordingAudio _audio;
        private FactionAnnouncerSet _clips;
        private ReinforcementModel _capacity;
        private BattleClock _clock;
        private ShipSfxData _ships;
        private FactionAnnouncer _announcer;
        private EconomyAnnouncer _economy;
        private BattlefieldAnnouncer _battlefield;
        private CaptureSiteAnnouncer _siteAnnouncer;

        [SetUp]
        public void SetUp()
        {
            _audio = new RecordingAudio();
            _clips = new FactionAnnouncerSet();
            foreach (FieldInfo field in typeof(FactionAnnouncerSet).GetFields(BindingFlags.Instance | BindingFlags.NonPublic))
                if (field.FieldType == typeof(AudioClip)) field.SetValue(_clips, Clip(field.Name));
            var capturePool = new RandomAudioClips();
            typeof(RandomFromArray<AudioClip>)
                .GetField("array", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(capturePool, new[] { Clip("Captured") });
            SetField(_clips, "miningCaptured", capturePool);
            var attackPool = new RandomAudioClips();
            typeof(RandomFromArray<AudioClip>)
                .GetField("array", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(attackPool, new[] { Clip("StationUnderAttack") });
            SetField(_clips, "stationUnderAttack", attackPool);
            _capacity = new ReinforcementModel(new BattleRules(20));
            _ships = AssetDatabase.LoadAssetAtPath<ShipSfxData>("Assets/Settings/Data/Models/Audio/ShipSfxData.asset");
            var local = TestPlayers.CreateLocalPlayer(TestPlayers.CreateDuel());
            _clock = new BattleClock(new SkirmishStateModel());
            _announcer = new FactionAnnouncer(_audio, null, null, null);
            SetField(_announcer, "_clips", _clips);
            _economy = new EconomyAnnouncer(_announcer, _ships, null, null, null, null, _capacity);
            _battlefield = new BattlefieldAnnouncer(_announcer, _economy, local, null, null, new CameraStub(), _clock);
            _siteAnnouncer = new CaptureSiteAnnouncer(null, local, _announcer);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (UnityEngine.Object item in _created) UnityEngine.Object.DestroyImmediate(item);
            _created.Clear();
        }

        [Test]
        public void EveryFactionHasCompleteAnnouncerAndBorrowsRebellionExceptConstruction()
        {
            InterfaceSfxData data = AssetDatabase.LoadAssetAtPath<InterfaceSfxData>(DATA_PATH);
            foreach (FactionDefinition faction in TestFactionCatalog.Load().Factions)
            {
                FactionAnnouncerSet set = data.GetAnnouncer(faction.FactionType);
                foreach (PropertyInfo property in typeof(FactionAnnouncerSet).GetProperties())
                    Assert.That(property.GetValue(set), Is.InstanceOf<AudioClip>(), faction.Key + "." + property.Name);
            }
            foreach (PropertyInfo property in typeof(FactionAnnouncerSet).GetProperties())
            {
                if (property.Name == nameof(FactionAnnouncerSet.StationUnderAttack) ||
                    property.Name == nameof(FactionAnnouncerSet.MiningCaptured) ||
                    property.Name == nameof(FactionAnnouncerSet.UnitProduction) ||
                    property.Name == nameof(FactionAnnouncerSet.BuildingStarted)) continue;
                Assert.That(property.GetValue(data.GetAnnouncer(TestFactions.REPUBLIC)),
                    Is.SameAs(property.GetValue(data.GetAnnouncer(TestFactions.REBELLION))), property.Name);
                Assert.That(property.GetValue(data.GetAnnouncer(TestFactions.SEPARATIST)),
                    Is.SameAs(property.GetValue(data.GetAnnouncer(TestFactions.REBELLION))), property.Name);
            }
        }

        [TestCase(TestFactions.REPUBLIC, "I000_EHD4613_ENG")]
        [TestCase(TestFactions.SEPARATIST, "I000_RHD4706_ENG")]
        [TestCase(TestFactions.REBELLION, "I000_RHD4713_ENG")]
        [TestCase(TestFactions.EMPIRE, "I000_EHD4606_ENG")]
        public void UnitProductionClipsAreSplitAcrossFourFactions(FactionType faction, string clipName)
        {
            InterfaceSfxData data = AssetDatabase.LoadAssetAtPath<InterfaceSfxData>(DATA_PATH);
            Assert.That(data.GetAnnouncer(faction).UnitProduction.name, Is.EqualTo(clipName));
        }

        [TestCase(TestFactions.REPUBLIC, "I000_EHD4616_ENG")]
        [TestCase(TestFactions.EMPIRE, "I000_EHD4616_ENG")]
        [TestCase(TestFactions.SEPARATIST, "I000_RHD4718_ENG")]
        [TestCase(TestFactions.REBELLION, "I000_RHD4718_ENG")]
        public void BuildingStartedClipsMatchFaction(FactionType faction, string clipName)
        {
            InterfaceSfxData data = AssetDatabase.LoadAssetAtPath<InterfaceSfxData>(DATA_PATH);
            Assert.That(data.GetAnnouncer(faction).BuildingStarted.name, Is.EqualTo(clipName));
        }

        [TestCase(SiteFacilityType.Mining)]
        [TestCase(SiteFacilityType.BattleAsteroid)]
        public void LocalConstructionAnnouncesOnceAndEnemyConstructionStaysSilent(SiteFacilityType type)
        {
            InvokeSite("HandleConstructionStarted", TestPlayers.Enemy, type);
            Assert.That(_audio.Clips, Is.Empty);
            InvokeSite("HandleConstructionStarted", TestPlayers.Human, type);
            InvokeSite("HandleConstructionStarted", TestPlayers.Human, type);
            Assert.That(_audio.Clips, Is.EqualTo(new[] { _clips.BuildingStarted }));
            Assert.That(_audio.Priorities, Is.EqualTo(new[] { AnnouncementPriority.Progress }));
        }

        [TestCase(SiteFacilityType.QuadLaserSatellite)]
        [TestCase(SiteFacilityType.MissileSatellite)]
        [TestCase(SiteFacilityType.RepairSatellite)]
        public void LocalSatelliteCompletionAndLossReuseConstructionAndUnitLossCues(SiteFacilityType type)
        {
            InvokeSite("HandleConstructionCompleted", TestPlayers.Enemy, type);
            InvokeSite("HandleLost", TestPlayers.Enemy, type);
            InvokeSite("HandleConstructionCompleted", TestPlayers.Human, SiteFacilityType.Mining);
            Assert.That(_audio.Clips, Is.Empty);
            InvokeSite("HandleConstructionCompleted", TestPlayers.Human, type);
            InvokeSite("HandleLost", TestPlayers.Human, type);
            Assert.That(_audio.Clips, Is.EqualTo(new[] { _clips.ConstructionComplete, _clips.UnitDestroyed }));
            Assert.That(_audio.Priorities,
                Is.EqualTo(new[] { AnnouncementPriority.Progress, AnnouncementPriority.Notification }));
        }

        [Test]
        public void AcceptedResearchAndCancelUseDistinctProgressCuesAndThrottleRepeats()
        {
            var request = new ResearchUnitRequest(new FactionData(), default, 1);
            InvokeEconomy("HandlePurchaseAccepted", request);
            InvokeEconomy("HandlePurchaseAccepted", request);
            InvokeEconomy("HandlePurchaseCanceled", request);
            Assert.That(_audio.Clips, Is.EqualTo(new[] { _clips.UpgradeProgress, _clips.UpgradeCanceled }));
            Assert.That(_audio.Priorities, Is.All.EqualTo(AnnouncementPriority.Progress));
        }

        [Test]
        public void ReplicatedFeedback_OnlyLocalClientReceivesLiveResearchAnnouncement()
        {
            var message = new PlayerEconomyFeedbackMessage
            {
                Owner = TestPlayers.Enemy,
                Kind = FactionFeedbackKind.ResearchCompleted
            };
            var receiver = new ClientPlayerEconomyFeedback(new OnlineSession(false, TestPlayers.Human),
                _economy, null, null, null, new EconomyNotifier(new BattleNotificationFeed(), null, null, null, null, null, null));

            receiver.Receive(message);
            Assert.That(_audio.Clips, Is.Empty);
            message.Owner = TestPlayers.Human;
            var hostReceiver = new ClientPlayerEconomyFeedback(new OnlineSession(true, TestPlayers.Human),
                _economy, null, null, null, new EconomyNotifier(new BattleNotificationFeed(), null, null, null, null, null, null));
            hostReceiver.Receive(message);
            Assert.That(_audio.Clips, Is.Empty, "The host already announces its local service events.");

            receiver.Receive(message);
            Assert.That(_audio.Clips, Is.EqualTo(new[] { _clips.UpgradeComplete }));
        }

        [Test]
        public void ReplicatedDeployment_UsesAcceptedPopulationWithoutChangingClientState()
        {
            var request = new ShipUnitRequest(new FactionData(), default);

            _economy.AnnounceReplicated(FactionFeedbackKind.ReinforcementDeployed, request, 20, 1);

            Assert.That(_audio.Clips, Is.EqualTo(new[] { _clips.UnitCapReached }));
            Assert.That(_capacity.CurrentUnitCapacity, Is.Zero, "Audio must not simulate or restore gameplay state.");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AcceptedUnitPurchaseAnnouncesProduction(bool squadron)
        {
            UnitRequest request = squadron
                ? new SquadronUnitRequest(new FactionData(), default)
                : new ShipUnitRequest(new FactionData(), default);
            InvokeEconomy("HandlePurchaseAccepted", request);
            InvokeEconomy("HandlePurchaseCanceled", request);
            Assert.That(_audio.Clips, Is.EqualTo(new[] { _clips.UnitProduction }));
            Assert.That(_audio.Priorities, Is.EqualTo(new[] { AnnouncementPriority.Progress }));
        }

        [Test]
        public void ShipAndSquadronOrdersShareProductionCooldown()
        {
            InvokeEconomy("HandlePurchaseAccepted", new ShipUnitRequest(new FactionData(), default));
            InvokeEconomy("HandlePurchaseAccepted", new SquadronUnitRequest(new FactionData(), default));
            Assert.That(_audio.Clips, Is.EqualTo(new[] { _clips.UnitProduction }));
            ReadyAt[_clips.UnitProduction] = Time.unscaledTime;
            InvokeEconomy("HandlePurchaseAccepted", new SquadronUnitRequest(new FactionData(), default));
            Assert.That(_audio.Clips, Is.EqualTo(new[] { _clips.UnitProduction, _clips.UnitProduction }));
        }

        [Test]
        public void SquadronConstructionCompletionSharesEightSecondCooldownWithStructures()
        {
            var request = new SquadronUnitRequest(new FactionData(), default);
            InvokeEconomy("HandleUnitProduced", request);
            var readyAt = ReadyAt;
            Assert.That(readyAt[_clips.ConstructionComplete], Is.EqualTo(Time.unscaledTime + 8f));
            InvokeEconomy("HandleUnitProduced", request);
            InvokeSite("HandleConstructionCompleted", TestPlayers.Human, SiteFacilityType.QuadLaserSatellite);
            Assert.That(_audio.Clips, Is.EqualTo(new[] { _clips.ConstructionComplete }));

            readyAt[_clips.ConstructionComplete] = Time.unscaledTime;
            InvokeSite("HandleConstructionCompleted", TestPlayers.Human, SiteFacilityType.QuadLaserSatellite);
            Assert.That(readyAt[_clips.ConstructionComplete], Is.EqualTo(Time.unscaledTime + 8f));
            InvokeEconomy("HandleUnitProduced", request);
            Assert.That(_audio.Clips, Is.EqualTo(new[] { _clips.ConstructionComplete, _clips.ConstructionComplete }));

            readyAt[_clips.ConstructionComplete] = Time.unscaledTime;
            InvokeEconomy("HandleUnitProduced", request);
            Assert.That(_audio.Clips.Count, Is.EqualTo(3));
        }

        [Test]
        public void StructurePurchaseDoesNotAnnounceUnitProduction()
        {
            InvokeEconomy("HandlePurchaseAccepted", new MiningFacilityUnitRequest(new FactionData(), default));
            Assert.That(_audio.Clips, Is.Empty);
        }

        [Test]
        public void CapacityRestoreIsSilentAndLivePlacementRearmsAfterCapacityDrops()
        {
            SetField(_capacity, "_currentUnitCapacity", 20);
            InvokeEconomy("HandleCapacityChanged", 20);
            Assert.That(_audio.Clips, Is.Empty, "Restoring capacity must never announce.");
            InvokeEconomy("HandleDeployed", new ShipUnitRequest(new FactionData(), default));
            Assert.That(_audio.Clips, Is.EqualTo(new[] { _clips.UnitCapReached }));
            InvokeEconomy("HandleCapacityRejected");
            Assert.That(_audio.Clips.Count, Is.EqualTo(1), "Rejections share the cap cooldown.");
            InvokeEconomy("HandleCapacityChanged", 19);
            ReadyAt.Clear();
            InvokeEconomy("HandleDeployed", new ShipUnitRequest(new FactionData(), default));
            Assert.That(_audio.Clips, Is.EqualTo(new[] { _clips.UnitCapReached, _clips.UnitCapReached }));
        }

        [Test]
        public void StructurePlacementAtFullCapacityDoesNotAnnounceReinforcementsOrCap()
        {
            SetField(_capacity, "_currentUnitCapacity", 20);
            InvokeEconomy("HandleDeployed", new MiningFacilityUnitRequest(new FactionData(), default));
            Assert.That(_audio.Clips, Is.Empty);
        }

        [Test]
        public void MineCaptureOnlyAnnouncesLocalNeutralCapture()
        {
            InvokeSite("HandleCaptured", TestPlayers.Enemy, TestPlayers.Human, SiteFacilityType.Mining);
            InvokeSite("HandleCaptured", default(PlayerId), TestPlayers.Enemy, SiteFacilityType.Mining);
            Assert.That(_audio.Clips, Is.Empty);
            InvokeSite("HandleCaptured", default(PlayerId), TestPlayers.Human, SiteFacilityType.Mining);
            Assert.That(_audio.Clips.Count, Is.EqualTo(1));
            Assert.That(_audio.Clips[0].name, Is.EqualTo("Captured"));
        }

        [Test]
        public void MineWarningsAreLocalAndPerEntityCooldownSuppressesRepeatedDamage()
        {
            var localDamage = new DamageEvents();
            var local = new EntityStub(TestPlayers.Human, new MineFacade(), localDamage);
            var enemyDamage = new DamageEvents();
            var enemy = new EntityStub(TestPlayers.Enemy, new MineFacade(), enemyDamage);
            InvokeBattlefield("HandleEntityAdded", local);
            InvokeBattlefield("HandleEntityAdded", enemy);
            enemyDamage.Raise();
            Assert.That(_audio.Clips, Is.Empty);
            localDamage.Raise();
            localDamage.Raise();
            Assert.That(_audio.Clips, Is.EqualTo(new[] { _clips.MiningUnderAttack }));
            var subscriptions = (System.Collections.IDictionary)GetField(_battlefield, "_subscriptions");
            SetField(subscriptions[local], "DamageReadyAt", -1f);
            ReadyAt.Clear();
            localDamage.Raise();
            Assert.That(_audio.Clips.Count, Is.EqualTo(2));
            InvokeBattlefield("HandleEntityRemoved", local);
            localDamage.Raise();
            Assert.That(_audio.Clips.Count, Is.EqualTo(2), "Removed entities must be unsubscribed.");
        }

        [Test]
        public void UnitLossThrottlesMassCasualtiesAndIgnoresDespawnAndEnemyLoss()
        {
            var first = LocalShip(new Vector3(0.5f, 0.5f, 1f));
            var second = LocalShip(new Vector3(0.5f, 0.5f, 1f));
            var enemy = new EntityStub(TestPlayers.Enemy, new UnitFacade());
            InvokeBattlefield("HandleEntityRemoved", first);
            Assert.That(_audio.Clips, Is.Empty, "Alive despawn must be silent.");
            InvokeBattlefield("HandleEntityAdded", first);
            enemy.Health.Destroy();
            first.Health.Destroy();
            second.Health.Destroy();
            InvokeBattlefield("HandleEntityRemoved", enemy);
            InvokeBattlefield("HandleEntityRemoved", first);
            InvokeBattlefield("HandleEntityRemoved", second);
            Assert.That(_audio.Clips, Is.EqualTo(new[] { _clips.UnitDestroyed }));
        }

        [TestCase(0f, true)]
        [TestCase(4.9f, true)]
        [TestCase(5.1f, false)]
        public void UnitLossUsesFiveSecondCameraMemory(float secondsSinceSeen, bool expected)
        {
            var ship = LocalShip(new Vector3(0.5f, 0.5f, 1f));
            var subscriptions = (System.Collections.IDictionary)GetField(_battlefield, "_subscriptions");
            SetField(subscriptions[ship], "LastSeenAt", Time.unscaledTime - secondsSinceSeen);
            ship.GetFacade<IEntityTransformFacade>().Transform.position = new Vector3(2f, 0.5f, 1f);
            ship.Health.Destroy();
            InvokeBattlefield("HandleEntityRemoved", ship);
            Assert.That(_audio.Clips.Count, Is.EqualTo(expected ? 1 : 0));
        }

        [TestCase(4.9f, true)]
        [TestCase(5f, true)]
        [TestCase(5.1f, false)]
        public void CameraMemoryIncludesExactFiveSecondBoundary(float secondsSinceSeen, bool expected)
        {
            const float NOW = 10f;
            var ship = LocalShip(new Vector3(0.5f, 0.5f, 1f));
            var subscriptions = (System.Collections.IDictionary)GetField(_battlefield, "_subscriptions");
            SetField(subscriptions[ship], "LastSeenAt", NOW - secondsSinceSeen);
            ship.GetFacade<IEntityTransformFacade>().Transform.position = new Vector3(2f, 0.5f, 1f);
            object actual = typeof(BattlefieldAnnouncer)
                .GetMethod("WasRecentlyOnCamera", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(_battlefield, new object[] { ship, NOW });
            Assert.That(actual, Is.EqualTo(expected));
        }

        [TestCase(2f, 0.5f, 1f)]
        [TestCase(0.5f, 0.5f, -1f)]
        public void UnitNeverSeenOnCameraIsSilent(float x, float y, float z)
        {
            var ship = LocalShip(new Vector3(x, y, z));
            _battlefield.Tick();
            ship.Health.Destroy();
            InvokeBattlefield("HandleEntityRemoved", ship);
            Assert.That(_audio.Clips, Is.Empty);
        }

        [Test]
        public void TickRemembersShipSeenAfterSpawnWhenCameraMovesAway()
        {
            var ship = LocalShip(new Vector3(2f, 0.5f, 1f));
            Transform transform = ship.GetFacade<IEntityTransformFacade>().Transform;
            transform.position = new Vector3(0.5f, 0.5f, 1f);
            _battlefield.Tick();
            transform.position = new Vector3(2f, 0.5f, 1f);
            ship.Health.Destroy();
            InvokeBattlefield("HandleEntityRemoved", ship);
            Assert.That(_audio.Clips, Is.EqualTo(new[] { _clips.UnitDestroyed }));
        }

        [Test]
        public void ShipOnCameraAtDestructionDoesNotWaitForNextTick()
        {
            var ship = LocalShip(new Vector3(2f, 0.5f, 1f));
            ship.GetFacade<IEntityTransformFacade>().Transform.position = new Vector3(0.5f, 0.5f, 1f);
            ship.Health.Destroy();
            Assert.That(_audio.Clips, Is.EqualTo(new[] { _clips.UnitDestroyed }));
        }

        [Test]
        public void DelayedRemovalAfterTransformDestructionDoesNotRepeatLossCue()
        {
            var ship = LocalShip(new Vector3(0.5f, 0.5f, 1f));
            ship.Health.Destroy();
            Assert.That(_audio.Clips, Is.EqualTo(new[] { _clips.UnitDestroyed }));
            UnityEngine.Object.DestroyImmediate(ship.GetFacade<IEntityTransformFacade>().Transform.gameObject);
            ReadyAt.Clear();
            Assert.DoesNotThrow(() => _battlefield.Tick());
            Assert.DoesNotThrow(() => InvokeBattlefield("HandleEntityRemoved", ship));
            Assert.That(_audio.Clips.Count, Is.EqualTo(1));
        }

        [Test]
        public void SeeingDeadCorpseBeforeDelayedRemovalDoesNotAnnounceLoss()
        {
            var ship = LocalShip(new Vector3(2f, 0.5f, 1f));
            ship.Health.Destroy();
            ship.GetFacade<IEntityTransformFacade>().Transform.position = new Vector3(0.5f, 0.5f, 1f);
            _battlefield.Tick();
            InvokeBattlefield("HandleEntityRemoved", ship);
            Assert.That(_audio.Clips, Is.Empty);
        }

        [Test]
        public void DespawnUnsubscribesFromHealthDestruction()
        {
            var ship = LocalShip(new Vector3(0.5f, 0.5f, 1f));
            InvokeBattlefield("HandleEntityRemoved", ship);
            ship.Health.Destroy();
            Assert.That(_audio.Clips, Is.Empty);
        }

        [Test]
        public void FogHiddenShipDoesNotAccumulateCameraVisibility()
        {
            var fog = new FogEvents();
            var ship = LocalShip(new Vector3(0.5f, 0.5f, 1f), fog);
            _battlefield.Tick();
            ship.Health.Destroy();
            InvokeBattlefield("HandleEntityRemoved", ship);
            Assert.That(_audio.Clips, Is.Empty);
        }

        [Test]
        public void EnemyFleetAnnouncesFirstRevealThenRequiresAQuietPeriod()
        {
            var fog = new FogEvents();
            var enemy = new EntityStub(TestPlayers.Enemy, new UnitFacade(), fog);
            InvokeBattlefield("HandleEntityAdded", enemy);
            Assert.That(_audio.Clips, Is.Empty, "Initial binding and restore must be silent.");
            fog.SetVisible(true);
            Assert.That(_audio.Clips, Is.EqualTo(new[] { _clips.EnemyFleetApproaching }));
            fog.SetVisible(false);
            fog.SetVisible(true);
            Assert.That(_audio.Clips.Count, Is.EqualTo(1));
            fog.SetVisible(false);
            SetField(_battlefield, "_fleetQuietSince", _clock.Elapsed - 21f);
            ReadyAt.Clear();
            fog.SetVisible(true);
            Assert.That(_audio.Clips.Count, Is.EqualTo(2));
        }

        [Test]
        public void DefeatPlaysOnceAndSuppressesLaterNotifications()
        {
            var result = new BattleResult(Array.Empty<FactionType>(), BattleOutcome.EnemyVictory,
                default, default, TestFactions.REPUBLIC, 0, 1, false, true);
            _announcer.UpdateState(result);
            _announcer.UpdateState(result);
            InvokeEconomy("HandleCapacityRejected");
            Assert.That(_audio.Clips, Is.EqualTo(new[] { _clips.Defeated }));
            Assert.That(_audio.Priorities, Is.EqualTo(new[] { AnnouncementPriority.Defeat }));
        }

        [Test]
        public void SimulationResultNeverAnnouncesDefeat()
        {
            _announcer.UpdateState(new BattleResult(Array.Empty<FactionType>(), BattleOutcome.EnemyVictory,
                default, default, TestFactions.REPUBLIC, 0, 1, false, true, GameMode.BattleSimulation));
            Assert.That(_audio.Clips, Is.Empty);
        }

        [Test]
        public void MineDeathAnnouncesDestroyedAtSiteLossAndNotAgainAtRemoval()
        {
            var mine = new EntityStub(TestPlayers.Human, new MineFacade(), new DamageEvents());
            InvokeBattlefield("HandleEntityAdded", mine);
            mine.Health.Destroy();
            InvokeSite("HandleLost", TestPlayers.Human, SiteFacilityType.Mining);
            Assert.That(_audio.Clips, Is.EqualTo(new[] { _clips.MiningDestroyed }));
            Assert.That(_audio.Priorities, Is.EqualTo(new[] { AnnouncementPriority.Warning }));
            ReadyAt.Clear();
            InvokeBattlefield("HandleEntityRemoved", mine);
            Assert.That(_audio.Clips, Is.EqualTo(new[] { _clips.MiningDestroyed }));
        }

        [Test]
        public void EnemyMineAndNonMiningSiteLossStaySilent()
        {
            InvokeSite("HandleLost", TestPlayers.Enemy, SiteFacilityType.Mining);
            InvokeSite("HandleLost", TestPlayers.Human, SiteFacilityType.BattleAsteroid);
            Assert.That(_audio.Clips, Is.Empty);
        }

        [TestCase("HandleCapacityRejected")]
        [TestCase("HandleResearchCompleted")]
        public void RefusedNotificationCanPlayOnImmediateRetry(string handler)
        {
            object[] arguments = handler == "HandleResearchCompleted" ? new object[] { default(ResearchType) } : Array.Empty<object>();
            _audio.Accept = false;
            InvokeEconomy(handler, arguments);
            Assert.That(_audio.Clips, Is.Empty);
            _audio.Accept = true;
            InvokeEconomy(handler, arguments);
            InvokeEconomy(handler, arguments);
            Assert.That(_audio.Clips, Is.EqualTo(new[]
            {
                handler == "HandleResearchCompleted" ? _clips.UpgradeComplete : _clips.UnitCapReached
            }));
            Assert.That(_audio.Priorities, Is.EqualTo(new[] { AnnouncementPriority.Notification }));
        }

        [Test]
        public void RefusedUnitLossDoesNotSilenceTheNextCasualty()
        {
            var first = LocalShip(new Vector3(0.5f, 0.5f, 1f));
            var second = LocalShip(new Vector3(0.5f, 0.5f, 1f));
            _audio.Accept = false;
            first.Health.Destroy();
            _audio.Accept = true;
            second.Health.Destroy();
            Assert.That(_audio.Clips, Is.EqualTo(new[] { _clips.UnitDestroyed }));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RefusedDamageWarningDoesNotConsumeEntityCooldown(bool station)
        {
            var damage = new DamageEvents();
            IEntityFacade facility = station ? new StationEvents() : new MineFacade();
            var entity = new EntityStub(TestPlayers.Human, facility, damage);
            InvokeBattlefield("HandleEntityAdded", entity);
            _audio.Accept = false;
            damage.Raise();
            Assert.That(_audio.Clips, Is.Empty);
            _audio.Accept = true;
            damage.Raise();
            damage.Raise();
            Assert.That(_audio.Clips, Is.EqualTo(new[] { station ? _clips.StationUnderAttack : _clips.MiningUnderAttack }));
            Assert.That(_audio.Priorities, Is.EqualTo(new[] { AnnouncementPriority.Warning }));
        }

        [Test]
        public void RefusedCaptureDoesNotConsumeCaptureCooldown()
        {
            _audio.Accept = false;
            InvokeSite("HandleCaptured", PlayerId.None, TestPlayers.Human, SiteFacilityType.Mining);
            _audio.Accept = true;
            InvokeSite("HandleCaptured", PlayerId.None, TestPlayers.Human, SiteFacilityType.Mining);
            InvokeSite("HandleCaptured", PlayerId.None, TestPlayers.Human, SiteFacilityType.Mining);
            Assert.That(_audio.Clips.Count, Is.EqualTo(1));
            Assert.That(_audio.Clips[0].name, Is.EqualTo("Captured"));
        }

        [Test]
        public void RefusedMineDestructionDoesNotSilenceTheNextMine()
        {
            _audio.Accept = false;
            InvokeSite("HandleLost", TestPlayers.Human, SiteFacilityType.Mining);
            _audio.Accept = true;
            InvokeSite("HandleLost", TestPlayers.Human, SiteFacilityType.Mining);
            Assert.That(_audio.Clips, Is.EqualTo(new[] { _clips.MiningDestroyed }));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void StationUpgradeRetriesRefusalAndOnlyFollowsWithNewUnlocks(bool unlocks)
        {
            _economy = CreateEconomyAnnouncer(CreateRoster(unlocks), new NoDockAccess());
            _audio.Accept = false;
            _economy.AnnounceStationUpgrade(2);
            Assert.That(_audio.Clips, Is.Empty);
            _audio.Accept = true;
            _economy.AnnounceStationUpgrade(2);
            _economy.AnnounceStationUpgrade(2);
            Assert.That(_audio.Clips, Is.EqualTo(new[] { _clips.StationUpgraded }));
            Assert.That(_audio.FollowUps, Is.EqualTo(new[] { unlocks ? _clips.NewConstruction : null }));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void StationUpgrade_FollowsWithADockShipOnlyForTheDockOwner(bool ownsDock)
        {
            FactionRoster roster = CreateRoster(true);
            TestFactionRosters.SetDockShips(roster.Definition, default(ShipType));
            _economy = CreateEconomyAnnouncer(roster,
                new TestDockAccess { Owner = ownsDock ? TestPlayers.Human : TestPlayers.Enemy });

            _economy.AnnounceStationUpgrade(2);

            Assert.That(_audio.Clips, Is.EqualTo(new[] { _clips.StationUpgraded }));
            Assert.That(_audio.FollowUps, Is.EqualTo(new[] { ownsDock ? _clips.NewConstruction : null }));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void StationUpgradeRoutesEnemyAndHostedProductionHost(bool hosted)
        {
            _economy = CreateEconomyAnnouncer(CreateRoster(true), new NoDockAccess());
            _battlefield = new BattlefieldAnnouncer(_announcer, _economy,
                TestPlayers.CreateLocalPlayer(TestPlayers.CreateTeamGame()),
                new ProductionAccessStub(hosted ? TestPlayers.Ally : TestPlayers.Human), null, new CameraStub(), _clock);
            var level = new StationEvents();
            var station = new EntityStub(hosted ? TestPlayers.Ally : TestPlayers.Enemy, level);
            InvokeBattlefield("HandleEntityAdded", station);
            Assert.That(_audio.Clips, Is.Empty, "Binding a restored station must stay silent.");
            level.Upgrade(2);
            Assert.That(_audio.Clips, Is.EqualTo(new[] { hosted ? _clips.StationUpgraded : _clips.EnemyStationUpgraded }));
            Assert.That(_audio.Priorities, Is.EqualTo(new[] { AnnouncementPriority.Notification }));
            Assert.That(_audio.FollowUps.Count, Is.EqualTo(hosted ? 1 : 0));
            InvokeBattlefield("HandleEntityRemoved", station);
            ReadyAt.Clear();
            level.Upgrade(3);
            Assert.That(_audio.Clips.Count, Is.EqualTo(1), "Removed stations must be unsubscribed.");
        }

        private EconomyAnnouncer CreateEconomyAnnouncer(FactionRoster roster, IDockAccess docks)
        {
            PlayerRoster players = TestPlayers.CreateDuel();
            var production = new ProductionService(null, null, null, null, null, null, null, null,
                players.Get(TestPlayers.Human), null, null, TestPlayers.CreateLocalPlayer(players), roster, docks);
            return new EconomyAnnouncer(_announcer, _ships, production, null, roster, null, _capacity);
        }

        private FactionRoster CreateRoster(bool unlocks)
        {
            var definition = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<FactionDefinition>(
                "Assets/Settings/Data/Factions/Republic/RepublicFaction.asset"));
            _created.Add(definition);
            definition.Ships.Clear();
            definition.Squadrons.Clear();
            SetField(definition, "miningFacilities", Array.Empty<MiningFacilityType>());
            SetField(definition, "defendPlatforms", Array.Empty<DefendPlatformType>());
            SetField(definition, "superWeapons", Array.Empty<SuperWeaponType>());
            if (unlocks)
            {
                var ship = new FactionData();
                SetField(ship, "<AvailableLevel>k__BackingField", 2);
                definition.Ships.Add(default, ship);
            }
            return new FactionRoster(definition, null, null, null, new BattleRules(100), null, null);
        }

        private AudioClip Clip(string name)
        {
            AudioClip clip = AudioClip.Create(name, 1, 1, 44100, false);
            _created.Add(clip);
            return clip;
        }

        private EntityStub LocalShip(Vector3 viewportPosition, IFogVisibilityFacade fog = null)
        {
            var root = new GameObject("Visible ship test");
            _created.Add(root);
            root.transform.position = viewportPosition;
            var ship = new EntityStub(TestPlayers.Human, new UnitFacade(),
                new TransformFacade(root.transform), fog ?? new VisibleFogFacade());
            InvokeBattlefield("HandleEntityAdded", ship);
            return ship;
        }

        private void InvokeSite(string method, params object[] arguments) => typeof(CaptureSiteAnnouncer)
            .GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(_siteAnnouncer, arguments);

        private Dictionary<AudioClip, float> ReadyAt => (Dictionary<AudioClip, float>)GetField(_announcer, "_readyAt");

        private void InvokeEconomy(string method, params object[] arguments) => typeof(EconomyAnnouncer)
            .GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(_economy, arguments);
        private void InvokeBattlefield(string method, params object[] arguments) => typeof(BattlefieldAnnouncer)
            .GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(_battlefield, arguments);
        private static object GetField(object target, string field) => target.GetType()
            .GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
        private static void SetField(object target, string field, object value) => target.GetType()
            .GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).SetValue(target, value);

        private sealed class EntityStub : IEntity
        {
            private readonly IEntityFacade[] _facades;
            public HealthStub Health { get; } = new();
            public long Id => 1;
            public IEntityStatus Status => Health;
            public PlayerId Owner { get; }
            public EntityStub(PlayerId owner, params IEntityFacade[] facades) { Owner = owner; _facades = facades; }
            public bool TryGetFacade<T>(out T facade) where T : IEntityFacade
            { if (EmpireAtWar.Tests.Editor.TestHealthFacade.TryGet(Status, out facade)) return true;

                foreach (IEntityFacade candidate in _facades)
                    if (candidate is T match) { facade = match; return true; }
                facade = default;
                return false;
            }
            public T GetFacade<T>() where T : IEntityFacade => EmpireAtWar.Tests.Editor.TestHealthFacade.TryGet(Status, out T healthFacade) ? healthFacade :
                TryGetFacade(out T facade)
                ? facade : throw new InvalidOperationException("Missing test facade.");
        }

        private sealed class MineFacade : IMiningFacilityFacade { public float GrossIncome => 0f; public float BaseIncome => 0f; }
        private sealed class StationEvents : IStationLevelFacade
        {
            public event Action<int> LevelUpgraded = delegate { };
            public int CurrentLevel { get; private set; } = 1;
            public void Upgrade(int level) { CurrentLevel = level; LevelUpgraded(level); }
        }
        private sealed class ProductionAccessStub : IProductionAccess
        {
            public bool CanProduce => true;
            public bool HasHostBase => CanProduce;
            public PlayerId ProductionHost { get; }
            public ProductionAccessStub(PlayerId host) => ProductionHost = host;
            public bool TryGetProductionBase(out IEntity productionBase) { productionBase = null; return false; }
        }
        private sealed class TransformFacade : IEntityTransformFacade
        {
            public Transform Transform { get; }
            public TransformFacade(Transform transform) => Transform = transform;
        }

        private sealed class CameraStub : ICameraService
        {
            public Vector3 CameraPosition => default;
            public Transform CameraTransform => null;
            public Vector3 CameraForward => Vector3.forward;
            public float FieldOfView => 60f;
            public UnityEngine.Camera SceneCamera => null;
            public float ZoomTargetHeight => 0f;
            public Vector3 GetWorldPoint(Vector2 point, Vector3 origin) => default;
            public RaycastHit ScreenPointToRay(Vector2 point) => default;
            public int ScreenPointRaycastAll(Vector2 point, RaycastHit[] results) => 0;
            public Vector3 WorldToViewportPoint(Vector3 point) => point;
            public Vector2 WorldToScreenPoint(Vector3 point) => default;
            public IReadOnlyList<Vector3> GetGroundFootprint(Vector2 min, Vector2 max) => Array.Empty<Vector3>();
            public void MoveTo(Vector3 point) { }
            public void SetPose(Vector3 position, Quaternion rotation) { }
            public void RestorePose(Vector3 position, Quaternion rotation, float zoomTargetHeight) { }
            public void SetCullingMask(LayerMask mask) { }
        }
        private sealed class UnitFacade : IUnitTypeFacade
        {
            public UnitTypeId UnitTypeId => UnitTypeId.Ship(default);
        }
        private sealed class DamageEvents : IDamageObserverFacade
        {
            public event Action Damaged = delegate { };
            public void Raise() => Damaged();
        }
        private sealed class FogEvents : IFogVisibilityFacade
        {
            public event Action<bool> VisibilityChanged = delegate { };
            public bool IsHiddenByFog { get; private set; } = true;
            public void SetVisible(bool visible) { IsHiddenByFog = !visible; VisibilityChanged(visible); }
        }
        private sealed class HealthStub : IHealthModelObserver
        {
            public event Action OnDestroy = delegate { };
            public event Action OnValueChanged { add { } remove { } }
            public ShipClass ShipClass => ShipClass.Cruiser;
            public IReadOnlyList<IReadOnlyHardPointModel> HardPointModels => Array.Empty<HardPointModel>();
            public float Hull => 1f;
            public float HullPercentage => 1f;
            public float Shields => 0f;
            public float ShieldPercentage => 0f;
            public bool IsDestroyed { get; private set; }
            public void Destroy() { IsDestroyed = true; OnDestroy(); }
            public bool IsLostShieldGenerator => false;
            public bool HasUnits => !IsDestroyed;
            public bool HasLiveHardPoints => false;
            public bool HasShields => false;
            public PlayerId Owner => TestPlayers.Human;
            public IHardPointTarget[] GetShipUnits(HardPointType hardPointType) => Array.Empty<IHardPointTarget>();
        }

        private sealed class RecordingAudio : IInterfaceSfxService
        {
            public readonly List<AudioClip> Clips = new();
            public readonly List<AnnouncementPriority> Priorities = new();
            public readonly List<AudioClip> FollowUps = new();
            public bool Accept = true;
            public bool IsAnnouncing => false;
            public void PlayRejected() { }
            public void PlayAbilityTargetingCanceled() { }
            public void PlayAnnouncement(AudioClip clip) => TryPlayAnnouncement(clip, AnnouncementPriority.Warning);
            public bool TryPlayAnnouncement(AudioClip clip, AnnouncementPriority priority)
            {
                if (!Accept) return false;
                Clips.Add(clip);
                Priorities.Add(priority);
                return true;
            }
            public bool TryPlayStationUpgrade(AudioClip clip, AudioClip newConstruction)
            {
                if (!TryPlayAnnouncement(clip, AnnouncementPriority.Notification)) return false;
                FollowUps.Add(newConstruction);
                return true;
            }
        }
    }
}
