using EmpireAtWar.Ui.Menu.Skirmish;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using System.Collections.Generic;
using System.Reflection;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Platform.Camera;
using EmpireAtWar.Platform.Input;
using EmpireAtWar.Platform.Networking;
using EmpireAtWar.Platform.Saves;
using EmpireAtWar.Ui.Base.Tooltip;
using EmpireAtWar.Ui.Hud.Map;
using EmpireAtWar.Ui.Hud.Shared;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Capture")]
    public sealed class CaptureSiteTests
    {
        private GameObject _tooltipObject;
        private FakeView _view;
        private PlayerRoster _roster;
        private PlayerDisplayNames _playerNames;
        private CaptureSiteData _data;
        private CaptureSite _presenter;

        [SetUp]
        public void SetUp()
        {
            _tooltipObject = new GameObject("Capture site tooltip");
            _tooltipObject.SetActive(false);
            _view = new FakeView();
            _roster = TestPlayers.CreateDuel();
            _playerNames = new PlayerDisplayNames(
                new OnlineMatchService(null, new OnlineRecoveryProgress(), new SteamPlatform(apiEnabled: false), new SkirmishLobbySetup(TestStartingMoney.Default, TestGameDefaults.Load()), TestGameDefaults.Load()), _roster,
                TestFactionCatalog.Load());
            _data = AssetDatabase.LoadAssetAtPath<CaptureSiteData>(
                "Assets/Settings/Data/Models/CaptureSites/CaptureSiteData.asset");
            Assert.That(_data, Is.Not.Null);
            _presenter = new CaptureSite(_view, TestPlayers.CreateLocalPlayer(_roster),
                new CaptureSiteModel(_roster, 10f, 1f), _data);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_tooltipObject);
        }

        [TestCase(CaptureSiteState.Neutral, "Owner: Neutral · Empty")]
        [TestCase(CaptureSiteState.Owned, "Owner: Player 1 · Empty")]
        [TestCase(CaptureSiteState.Constructing, "Owner: Player 1 · Constructing · Battle Asteroid")]
        [TestCase(CaptureSiteState.Operational, "Owner: Player 1 · Operational · Battle Asteroid")]
        public void TooltipShowsFacilityOnlyAfterConstructionStarts(CaptureSiteState state, string expectedStatus)
        {
            PlayerId owner = state == CaptureSiteState.Neutral ? PlayerId.None : TestPlayers.Human;
            _presenter.Restore(owner, state, PlayerId.None, 0f, SiteFacilityType.BattleAsteroid, 0f);

            TooltipContent tooltip = CaptureSiteTooltipSource.BuildContent(_presenter, _data, _playerNames);

            Assert.That(tooltip.Status, Is.EqualTo(expectedStatus));
        }

        [Test]
        public void PointerInsideCaptureRadius_RequiresARevealedMeshHit()
        {
            var sites = new[] { _presenter };
            var ray = new Ray(Vector3.up * 10f, Vector3.down);
            Assert.That(_presenter.Contains(Vector3.zero), Is.True);
            _presenter.SetVisibility(true);
            Assert.That(CaptureSitePointerQuery.Find(sites, ray), Is.Null);

            _view.HitDistance = 10f;
            Assert.That(CaptureSitePointerQuery.Find(sites, ray), Is.SameAs(_presenter));
            _presenter.SetVisibility(false);
            Assert.That(CaptureSitePointerQuery.Find(sites, ray), Is.Null);
        }

        [Test]
        public void MiningSite_CaptureRangeExceedsVisualRing()
        {
            Assert.That(_presenter.CaptureRadius, Is.GreaterThan(_presenter.Radius));
            Assert.That(_presenter.Contains(Vector3.right * _presenter.Radius * 1.2f), Is.True);
            Assert.That(_presenter.Contains(Vector3.right * _presenter.CaptureRadius * 1.1f), Is.False);
        }

        [Test]
        public void EmptySite_RingRemainsAvailableWithoutCaptureStatus()
        {
            _presenter.TickCapture(1f, TestPlayers.DuelTally(_roster, 0f, 0f));
            _presenter.SetVisibility(true);
            Assert.That(_view.IsVisible, Is.True);
            Assert.That(_view.ShowStatus, Is.False);
        }

        [Test]
        public void UnseenSite_StaysHiddenUntilSeen_ThenStaysDrawn(
            [Values] CaptureSiteKind kind, [Values(true, false)] bool enemyOwned)
        {
            CaptureSite site = CreateSite(kind, enemyOwned ? TestPlayers.Enemy : PlayerId.None);
            Assert.That(_view.IsVisible, Is.False);
            site.SetVisibility(false);
            Assert.That(_view.IsVisible, Is.False);
            Assert.That(site.IsDiscovered, Is.False);

            site.SetVisibility(true);
            Assert.That(_view.IsVisible, Is.True);
            site.SetVisibility(false);
            Assert.That(_view.IsVisible, Is.True);
            Assert.That(site.IsDiscovered, Is.True);
        }

        [Test]
        public void SiteOwnedByTheLocalPlayer_IsDrawnWithoutVision([Values] CaptureSiteKind kind)
        {
            CreateSite(kind, TestPlayers.Human);
            Assert.That(_view.IsVisible, Is.True);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void MiniMapMark_AppearsOnceTheSiteIsDiscovered(bool runningBeforeDiscovery)
        {
            MiniMapData data = ScriptableObject.CreateInstance<MiniMapData>();
            try
            {
                CaptureSite site = CreateSite(CaptureSiteKind.Satellite, TestPlayers.Enemy);
                var marks = new CaptureSiteMiniMapMarks(new SiteDirectory(site), data, null,
                    TestPlayers.CreateLocalPlayer(_roster));
                if (!runningBeforeDiscovery) site.SetVisibility(true);
                marks.UpdateState(BattleState.Running);
                MiniMapMarker marker = data.Markers[0];
                marks.LateTick();
                Assert.That(marker.Visible, Is.EqualTo(!runningBeforeDiscovery));

                site.SetVisibility(true);
                marks.LateTick();
                Assert.That(marker.Visible, Is.True);
                site.SetVisibility(false);
                marks.LateTick();
                Assert.That(marker.Visible, Is.True);
            }
            finally
            {
                Object.DestroyImmediate(data);
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void Save_KeepsWhetherTheSiteWasDiscovered(bool discovered)
        {
            _presenter.SetVisibility(discovered);
            _presenter.SetVisibility(false);
            var source = new CaptureSitesSaveSource(CreateSystem());
            var save = new BattleSave();
            source.Capture(save);
            BattleSave loaded = BattleSave.FromJson(save.ToJson());

            _presenter.RestoreDiscovered(!discovered);
            source.RestoreAfterUnits(new BattleRestoreContext(loaded));

            Assert.That(_presenter.IsDiscovered, Is.EqualTo(discovered));
            Assert.That(_view.IsVisible, Is.EqualTo(discovered));
        }

        [Test, Category("Networking")]
        public void HostSnapshots_DoNotRevealSitesTheLocalPlayerHasNotSeen()
        {
            var replication = new CaptureSitesReplicatedState(null, null, CreateSystem());
            replication.Apply(SiteSnapshot(TestPlayers.Enemy, CaptureSiteState.Owned));
            _presenter.SetVisibility(false);
            Assert.That(_presenter.Owner, Is.EqualTo(TestPlayers.Enemy));
            Assert.That(_view.IsVisible, Is.False);
        }

        private CaptureSite CreateSite(CaptureSiteKind kind, PlayerId owner) =>
            new CaptureSite(_view, TestPlayers.CreateLocalPlayer(_roster),
                new CaptureSiteModel(_roster, 10f, 1f, owner), _data, kind);

        private sealed class SiteDirectory : ICaptureSiteDirectory
        {
            public SiteDirectory(params ICaptureSite[] sites) => Sites = sites;

            public event System.Action SitesChanged { add { } remove { } }
            public IReadOnlyList<ICaptureSite> Sites { get; }
        }

        [TestCase(1f, 0f)]
        [TestCase(0f, 1f)]
        [TestCase(1f, 1f)]
        public void Capture_StatusRequiresVision_RingRemainsAvailable(float human, float enemy)
        {
            _presenter.TickCapture(1f, TestPlayers.DuelTally(_roster, human, enemy));
            _presenter.SetVisibility(true);
            Assert.That(_view.IsVisible, Is.True);
            Assert.That(_view.ShowStatus, Is.True);

            _presenter.SetVisibility(false);
            Assert.That(_view.IsVisible, Is.True);
            Assert.That(_view.ShowStatus, Is.False);

            _presenter.TickCapture(1f, TestPlayers.DuelTally(_roster, 0f, 0f));
            _presenter.SetVisibility(true);
            Assert.That(_view.IsVisible, Is.True);
            Assert.That(_view.ShowStatus, Is.False);

            _presenter.SetVisibility(false);
            Assert.That(_view.IsVisible, Is.True);
            Assert.That(_view.ShowStatus, Is.False);
            Assert.That(_presenter.IsRevealed, Is.False);
        }

        [TestCase(CaptureSiteState.Owned)]
        [TestCase(CaptureSiteState.Constructing)]
        [TestCase(CaptureSiteState.Operational)]
        public void RestoreCapturedSite_LeavesRingStateToViewAndHidesStatus(CaptureSiteState state)
        {
            _presenter.Restore(TestPlayers.Human, state, PlayerId.None, 0f,
                SiteFacilityType.Mining, 0f);
            _presenter.SetVisibility(true);
            Assert.That(_view.IsVisible, Is.True);
            Assert.That(_view.ShowStatus, Is.False);
            Assert.That(_presenter.IsRevealed, Is.True);
        }

        [Test]
        public void CaptureCompleted_KeepsEmptySiteRingAndHidesStatus()
        {
            _presenter.TickCapture(1f, TestPlayers.DuelTally(_roster, 1f, 0f));
            _presenter.SetVisibility(true);
            Assert.That(_view.IsVisible, Is.True);

            _presenter.TickCapture(10f, TestPlayers.DuelTally(_roster, 1f, 0f));
            _presenter.SetVisibility(true);
            Assert.That(_presenter.Owner, Is.EqualTo(TestPlayers.Human));
            Assert.That(_view.IsVisible, Is.True);
            Assert.That(_view.ShowStatus, Is.False);
        }

        [Test]
        public void RestoreCaptureInProgress_RevealsRing()
        {
            _presenter.Restore(PlayerId.None, CaptureSiteState.Neutral, TestPlayers.Enemy, 0.2f,
                SiteFacilityType.Mining, 0f);
            _presenter.SetVisibility(true);
            Assert.That(_view.IsVisible, Is.True);
            Assert.That(_view.ShowStatus, Is.True);
        }

        [Test]
        public void RestoreUntouchedNeutralSite_KeepsRingAvailable()
        {
            _presenter.Restore(PlayerId.None, CaptureSiteState.Neutral, PlayerId.None, 0f,
                SiteFacilityType.Mining, 0f);
            _presenter.SetVisibility(true);
            Assert.That(_view.IsVisible, Is.True);
        }

        [Test]
        public void StatusChanges_EmptyNeutralizationClearsReminderWithoutDestruction()
        {
            _presenter.Restore(TestPlayers.Enemy, CaptureSiteState.Owned, PlayerId.None, 0f,
                SiteFacilityType.Mining, 0f);
            var changes = new List<CaptureSiteStatusChange>();
            _presenter.StatusChanged += changes.Add;

            _presenter.TickCapture(20f, TestPlayers.DuelTally(_roster, 1f, 0f));
            _presenter.TickCapture(10f, TestPlayers.DuelTally(_roster, 1f, 0f));

            Assert.That(changes.Count, Is.EqualTo(2));
            Assert.That(changes[0].Transition, Is.EqualTo(CaptureSiteStatusTransition.OwnershipLost));
            Assert.That(changes[0].PreviousOwner, Is.EqualTo(TestPlayers.Enemy));
            Assert.That(changes[0].Owner, Is.EqualTo(PlayerId.None));
            Assert.That(changes[1].Transition, Is.EqualTo(CaptureSiteStatusTransition.Captured));
            Assert.That(changes[1].Owner, Is.EqualTo(TestPlayers.Human));
            Assert.That(changes[1].Site, Is.SameAs(_presenter));
        }

        [TestCase(SiteFacilityType.Mining, false)]
        [TestCase(SiteFacilityType.Mining, true)]
        [TestCase(SiteFacilityType.BattleAsteroid, false)]
        [TestCase(SiteFacilityType.BattleAsteroid, true)]
        public void StatusChanges_CompletionAndDestructionAreSingleTransitions(SiteFacilityType type, bool complete)
        {
            _presenter.Restore(TestPlayers.Human, CaptureSiteState.Owned, PlayerId.None, 0f, type, 0f);
            var changes = new List<CaptureSiteStatusChange>();
            _presenter.StatusChanged += changes.Add;
            _presenter.StartConstruction(type);
            _presenter.SetFacility(42);
            _presenter.SetConstructionProgress(complete ? 1f : 0.5f);
            _presenter.SetConstructionProgress(complete ? 1f : 0.5f);
            Assert.That(changes.Count, Is.EqualTo(complete ? 2 : 1));
            Assert.That(changes[0].Transition, Is.EqualTo(CaptureSiteStatusTransition.ConstructionStarted));
            if (complete) Assert.That(changes[1].Transition, Is.EqualTo(CaptureSiteStatusTransition.Built));

            _presenter.ReleaseFacility();
            _presenter.ReleaseFacility();

            Assert.That(changes.Count, Is.EqualTo(complete ? 3 : 2));
            CaptureSiteStatusChange destroyed = changes[changes.Count - 1];
            Assert.That(destroyed.Transition, Is.EqualTo(CaptureSiteStatusTransition.Destroyed));
            Assert.That(destroyed.PreviousOwner, Is.EqualTo(TestPlayers.Human));
            Assert.That(destroyed.Position, Is.EqualTo(_view.FacilityPosition));
            Assert.That(_presenter.FacilityId, Is.Zero);
        }

        [Test, Category("Networking")]
        [TestCase(CaptureSiteState.Owned, CaptureSiteStatusTransition.OwnershipLost)]
        [TestCase(CaptureSiteState.Constructing, CaptureSiteStatusTransition.Destroyed)]
        [TestCase(CaptureSiteState.Operational, CaptureSiteStatusTransition.Destroyed)]
        public void HostSnapshots_SuppressBaselineAndDuplicatesAndClassifyLoss(
            CaptureSiteState state, CaptureSiteStatusTransition expected)
        {
            CaptureSitesSystem system = CreateSystem();
            var replication = new CaptureSitesReplicatedState(null, null, system);
            var changes = new List<CaptureSiteStatusChange>();
            var baselines = new List<CaptureSiteStatusChange>();
            system.StatusChanged += changes.Add;
            _presenter.StatusChanged += baselines.Add;
            string owned = SiteSnapshot(TestPlayers.Human, state);
            replication.Apply(owned);
            replication.Apply(owned);
            Assert.That(changes, Is.Empty);
            Assert.That(baselines.Count, Is.EqualTo(1));
            Assert.That(baselines[0].Transition, Is.EqualTo(CaptureSiteStatusTransition.Baseline));

            string neutral = SiteSnapshot(PlayerId.None, CaptureSiteState.Neutral);
            replication.Apply(neutral);
            replication.Apply(neutral);
            Assert.That(changes.Count, Is.EqualTo(1));
            Assert.That(changes[0].Transition, Is.EqualTo(expected));
            Assert.That(changes[0].PreviousOwner, Is.EqualTo(TestPlayers.Human));
        }

        private static string SiteSnapshot(PlayerId owner, CaptureSiteState state) =>
            "{\"Sites\":[" + JsonUtility.ToJson(CaptureSiteSave.Create(owner, state, PlayerId.None,
                0f, SiteFacilityType.Mining, state == CaptureSiteState.Operational ? 1f : 0f, 0)) + "]}";

        [Test, Category("Networking")]
        public void HostSnapshots_ReportConstructionPurchaseOnceWithoutReplayingBaseline()
        {
            CaptureSitesSystem system = CreateSystem();
            var replication = new CaptureSitesReplicatedState(null, null, system);
            var changes = new List<CaptureSiteStatusChange>();
            system.StatusChanged += changes.Add;
            replication.Apply(SiteSnapshot(TestPlayers.Human, CaptureSiteState.Owned));
            string constructing = SiteSnapshot(TestPlayers.Human, CaptureSiteState.Constructing);
            replication.Apply(constructing);
            replication.Apply(constructing);
            Assert.That(changes.Count, Is.EqualTo(1));
            Assert.That(changes[0].Transition, Is.EqualTo(CaptureSiteStatusTransition.ConstructionStarted));
            Assert.That(changes[0].Site, Is.SameAs(_presenter));
        }

        [Test]
        public void Dock_IsNamedInTheTooltip_AndOffersNoConstruction()
        {
            _presenter = CreateDock(TestPlayers.Human);
            _presenter.SetVisibility(true);

            TooltipContent tooltip = CaptureSiteTooltipSource.BuildContent(_presenter, _data, _playerNames);

            Assert.That(_presenter.CanPlayerBuild, Is.False);
            Assert.That(tooltip.Title, Is.EqualTo("Merchant Space Dock"));
            Assert.That(tooltip.Status, Is.EqualTo("Owner: Player 1"));
            Assert.That(tooltip.Description, Does.Not.Contain("choose a facility"));
        }

        [TestCase(CaptureSiteKind.Mining, MarkType.CaptureSite)]
        [TestCase(CaptureSiteKind.Satellite, MarkType.SatelliteSite)]
        [TestCase(CaptureSiteKind.Dock, MarkType.MerchantDock)]
        public void MiniMapMark_ShowsTheSiteKind_WithAShippedIcon(CaptureSiteKind kind, MarkType expected)
        {
            MiniMapData data = ScriptableObject.CreateInstance<MiniMapData>();
            try
            {
                var marks = new CaptureSiteMiniMapMarks(new SiteDirectory(CreateSite(kind, PlayerId.None)), data, null,
                    TestPlayers.CreateLocalPlayer(_roster));
                marks.UpdateState(BattleState.Running);
                Assert.That(data.Markers[0].MarkType, Is.EqualTo(expected));
                Assert.That(AssetDatabase.LoadAssetAtPath<MiniMapData>(
                    "Assets/Settings/Data/Models/MiniMap/MiniMapData.asset").GetIcon(expected), Is.Not.Null);
            }
            finally
            {
                Object.DestroyImmediate(data);
            }
        }

        [Test, Category("Networking")]
        public void HostSnapshots_NeutralizedDock_ReportsNoDestruction()
        {
            _presenter = CreateDock(PlayerId.None);
            CaptureSitesSystem system = CreateSystem();
            var replication = new CaptureSitesReplicatedState(null, null, system);
            var changes = new List<CaptureSiteStatusChange>();
            int lost = 0;
            system.SiteLost += (owner, type) => lost++;
            system.StatusChanged += changes.Add;
            replication.Apply(DockSnapshot(TestPlayers.Human, CaptureSiteState.Owned));

            replication.Apply(DockSnapshot(PlayerId.None, CaptureSiteState.Neutral));

            Assert.That(lost, Is.Zero);
            Assert.That(changes.Count, Is.EqualTo(1));
            Assert.That(changes[0].Transition, Is.EqualTo(CaptureSiteStatusTransition.OwnershipLost));
        }

        [Test]
        public void DockPrefab_HullAlwaysBlocksShips_AndFitsInsideTheCaptureRange()
        {
            Assert.That(_data.GetAllowedFacilities(CaptureSiteKind.Dock), Is.Empty);
            GameObject root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Prefabs/View/CaptureSites/MerchantDockCaptureSite.prefab"));
            try
            {
                CaptureSiteComponent view = root.GetComponent<CaptureSiteComponent>();
                view.Configure(CaptureSiteKind.Dock, PlayerId.None);
                view.ConfigureSettings(_data.GetSettings(CaptureSiteKind.Dock));
                view.SetVisibility(false, false);
                Physics.SyncTransforms();

                Assert.That(view.RockObstacles.Count, Is.EqualTo(1));
                Assert.That(view.RockObstacles[0].gameObject.activeInHierarchy, Is.True,
                    "An unscouted dock still blocks ships.");
                Assert.That(view.RockObstacles[0].Contact.Radius, Is.EqualTo(view.HullRadius).Within(0.5f));
                Assert.That(view.Radius, Is.GreaterThan(view.HullRadius));
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void OwnsDock_IsTrueOnlyForTheOwner_UntilTheDockIsLost()
        {
            _roster = TestPlayers.CreateTeamGame();
            _presenter = CreateDock(PlayerId.None);
            CaptureSitesSystem system = CreateSystem();
            Assert.That(system.OwnsDock(TestPlayers.Human), Is.False, "neutral");

            SetOwner(TestPlayers.Human);
            Assert.That(system.OwnsDock(TestPlayers.Human), Is.True);
            Assert.That(system.OwnsDock(TestPlayers.Ally), Is.False, "An ally of the owner may not buy.");
            Assert.That(system.OwnsDock(TestPlayers.Enemy), Is.False);

            SetOwner(TestPlayers.Enemy);
            Assert.That(system.OwnsDock(TestPlayers.Human), Is.False, "recaptured");
            Assert.That(system.OwnsDock(TestPlayers.Enemy), Is.True);

            SetOwner(PlayerId.None);
            Assert.That(system.OwnsDock(TestPlayers.Enemy), Is.False, "neutralized");
        }

        [Test]
        public void OwnsDock_IgnoresOtherSiteKinds()
        {
            _presenter = CreateSite(CaptureSiteKind.Mining, TestPlayers.Human);
            Assert.That(CreateSystem().OwnsDock(TestPlayers.Human), Is.False);
            Assert.That(new NoDockAccess().OwnsDock(TestPlayers.Human), Is.False);
        }

        [Test]
        public void ClickOnADock_SelectsOnlyTheLocalPlayersOwn_EvenWithoutVision([Values] bool isVisible)
        {
            _roster = TestPlayers.CreateTeamGame();
            _presenter = CreateDock(PlayerId.None);
            _view.HitDistance = 10f;
            var gestures = new ClickGestures();
            using var camera = new SceneCameraStub();
            var selection = new CaptureSiteBuildSelection(camera, gestures, new NoCancelRouter(),
                TestPlayers.CreateLocalPlayer(_roster), null, null);
            selection.Attach(new[] { _presenter });

            foreach (PlayerId owner in new[] { PlayerId.None, TestPlayers.Ally, TestPlayers.Enemy })
            {
                SetOwner(owner);
                _presenter.SetVisibility(isVisible);
                gestures.Click();
                Assert.That(selection.SelectedSite, Is.Null, $"owner {owner}");
            }

            SetOwner(TestPlayers.Human);
            _presenter.SetVisibility(isVisible);
            gestures.Click();
            Assert.That(selection.SelectedSite, Is.SameAs(_presenter));

            SetOwner(TestPlayers.Enemy);
            selection.ClearIfUnselectable();
            Assert.That(selection.SelectedSite, Is.Null, "Losing the dock drops the selection, which closes the shop.");
        }

        private void SetOwner(PlayerId owner) => _presenter.Restore(owner,
            owner.IsNone ? CaptureSiteState.Neutral : CaptureSiteState.Owned, PlayerId.None, 0f, SiteFacilityType.None, 0f);

        private CaptureSite CreateDock(PlayerId owner) => new CaptureSite(_view, TestPlayers.CreateLocalPlayer(_roster),
            new CaptureSiteModel(_roster, 10f, 1f, owner, SiteFacilityType.None), _data, CaptureSiteKind.Dock);

        private static string DockSnapshot(PlayerId owner, CaptureSiteState state) =>
            "{\"Sites\":[" + JsonUtility.ToJson(CaptureSiteSave.Create(owner, state, PlayerId.None,
                0f, SiteFacilityType.None, 0f, 0)) + "]}";

        private CaptureSitesSystem CreateSystem()
        {
            var system = _tooltipObject.AddComponent<CaptureSitesSystem>();
            typeof(CaptureSitesSystem).GetField("_data", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(system,
                AssetDatabase.LoadAssetAtPath<CaptureSiteData>("Assets/Settings/Data/Models/CaptureSites/CaptureSiteData.asset"));
            typeof(CaptureSitesSystem).GetField("_playerRoster", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(system, _roster);
            typeof(CaptureSitesSystem).GetField("_buildSelection", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(system, new CaptureSiteBuildSelection(null, null, null, null, null, null));
            var sites = (List<CaptureSite>)typeof(CaptureSitesSystem)
                .GetField("_sites", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(system);
            sites.Add(_presenter);
            return system;
        }

        [TestCase(SiteFacilityType.Mining)]
        [TestCase(SiteFacilityType.BattleAsteroid)]
        [TestCase(SiteFacilityType.QuadLaserSatellite)]
        public void ConstructionStartedEmitsOnlyAfterSuccessfulPaymentAndNotRestore(SiteFacilityType type)
        {
            if (type == SiteFacilityType.QuadLaserSatellite)
            {
                var data = AssetDatabase.LoadAssetAtPath<CaptureSiteData>(
                    "Assets/Settings/Data/Models/CaptureSites/CaptureSiteData.asset");
                _presenter = new CaptureSite(_view, TestPlayers.CreateLocalPlayer(_roster),
                    new CaptureSiteModel(_roster, 10f, 1f), data, CaptureSiteKind.Satellite);
            }
            CaptureSitesSystem system = CreateSystem();
            var registry = new PlayerRegistry();
            var builder = new BuilderStub();
            registry.RegisterSiteBuilder(TestPlayers.Human, builder);
            typeof(CaptureSitesSystem).GetField("_playerRegistry", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(system, registry);
            int starts = 0;
            int statusStarts = 0;
            _presenter.StatusChanged += change =>
            {
                if (change.Transition == CaptureSiteStatusTransition.ConstructionStarted) statusStarts++;
            };
            system.ConstructionStarted += (payer, facility) =>
            {
                Assert.That(payer, Is.EqualTo(TestPlayers.Human));
                Assert.That(facility, Is.EqualTo(type));
                Assert.That(_presenter.State, Is.EqualTo(CaptureSiteState.Constructing));
                starts++;
            };
            _presenter.Restore(TestPlayers.Human, CaptureSiteState.Constructing, PlayerId.None, 0, type, 0.5f);
            Assert.That(starts, Is.Zero);
            _presenter.Restore(TestPlayers.Human, CaptureSiteState.Owned, PlayerId.None, 0, type, 0);
            MethodInfo start = typeof(CaptureSitesSystem).GetMethod("TryStartConstruction", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(start.Invoke(system, new object[] { _presenter, type, TestPlayers.Human }), Is.False);
            Assert.That(starts, Is.Zero);
            Assert.That(statusStarts, Is.Zero);
            Assert.That(builder.BuildCount, Is.Zero);
            builder.CanSpend = true;
            Assert.That(start.Invoke(system, new object[] { _presenter, type, TestPlayers.Human }), Is.True);
            Assert.That(starts, Is.EqualTo(1));
            Assert.That(statusStarts, Is.EqualTo(1));
            Assert.That(builder.BuildCount, Is.EqualTo(1));
            Assert.That(_presenter.FacilityId, Is.EqualTo(1));
            Assert.That(_presenter.IsCapturable, Is.False);
            builder.ProgressChanged(0.5f);
            Assert.That(_presenter.ConstructionProgress, Is.EqualTo(0.5f));
            builder.Destroyed();
            Assert.That(_presenter.State, Is.EqualTo(CaptureSiteState.Neutral));
            Assert.That(_presenter.FacilityId, Is.Zero);
        }

        private sealed class ClickGestures : IPointerGestures
        {
            public event System.Action<Vector2> WorldClicked;
            public event System.Action<Vector2> WorldPressed { add { } remove { } }
            public event System.Action<Vector2> WorldCommandPressed { add { } remove { } }
            public event System.Action<Vector2> WorldCommanded { add { } remove { } }
            public event System.Action<Vector2> DragStarted { add { } remove { } }
            public event System.Action<Vector2> DragChanged { add { } remove { } }
            public event System.Action<Vector2> DragEnded { add { } remove { } }
            public event System.Action DragCanceled { add { } remove { } }
            public int CommandClickCount => 0;

            public void Click() => WorldClicked?.Invoke(Vector2.zero);
        }

        private sealed class NoCancelRouter : IUiCancelRouter
        {
            public event System.Action CancelUnhandled { add { } remove { } }
            public void Focus(IUiCancelHandler handler) { }
            public void Unfocus(IUiCancelHandler handler) { }
        }

        private sealed class SceneCameraStub : ICameraService, System.IDisposable
        {
            public UnityEngine.Camera SceneCamera { get; } =
                new GameObject("Capture site camera").AddComponent<UnityEngine.Camera>();
            public Vector3 CameraPosition => Vector3.zero;
            public Transform CameraTransform => SceneCamera.transform;
            public Vector3 CameraForward => Vector3.forward;
            public float FieldOfView => 60f;
            public float ZoomTargetHeight => 0f;
            public Vector3 GetWorldPoint(Vector2 screenPoint, Vector3 position) => Vector3.zero;
            public RaycastHit ScreenPointToRay(Vector2 screenPoint) => default;
            public int ScreenPointRaycastAll(Vector2 screenPoint, RaycastHit[] results) => 0;
            public Vector3 WorldToViewportPoint(Vector3 currentPosition) => Vector3.zero;
            public Vector2 WorldToScreenPoint(Vector3 position) => Vector2.zero;
            public IReadOnlyList<Vector3> GetGroundFootprint(Vector2 mapMin, Vector2 mapMax) => new List<Vector3>();
            public void MoveTo(Vector3 worldPoint) { }
            public void SetPose(Vector3 position, Quaternion rotation) { }
            public void RestorePose(Vector3 position, Quaternion rotation, float zoomTargetHeight) { }
            public void SetCullingMask(LayerMask mask) { }
            public void Dispose() => Object.DestroyImmediate(SceneCamera.gameObject);
        }

        private sealed class BuilderStub : ISiteFacilityBuilder
        {
            public bool CanSpend;
            public int BuildCount;
            public System.Action<float> ProgressChanged;
            public System.Action Destroyed;
            public bool CanAfford(float price) => CanSpend;
            public bool TrySpend(float price) => CanSpend;
            public long Build(SiteFacilityType facilityType, Vector3 position, System.Action onDestroyed,
                System.Action<float> onConstructionProgress)
            {
                BuildCount++;
                ProgressChanged = onConstructionProgress;
                Destroyed = onDestroyed;
                return 1;
            }
        }

        private sealed class FakeView : ICaptureSiteComponent
        {
            public Vector3 Center { get; }
            public float HitDistance { get; set; } = float.PositiveInfinity;
            public float PointerHitDistance(Ray ray) => HitDistance;
            public float Radius => 30f;
            public float CaptureDuration => 10f;
            public Vector3 FacilityPosition => Vector3.zero;
            public bool IsVisible { get; private set; }
            public bool ShowStatus { get; private set; }

            public FakeView(Vector3 center = default)
            {
                Center = center;
            }

            public void Render(OwnerRelation owner, CaptureSiteState state, SiteFacilityType facilityType,
                string facilityName, OwnerRelation capturer, float captureProgress,
                float constructionProgress, bool isContested,
                OwnerRelation contestingFirst = OwnerRelation.Neutral,
                OwnerRelation contestingSecond = OwnerRelation.Neutral) { }

            public void SetVisibility(bool isVisible, bool showStatus)
            {
                IsVisible = isVisible;
                ShowStatus = isVisible && showStatus;
            }
        }
    }
}
