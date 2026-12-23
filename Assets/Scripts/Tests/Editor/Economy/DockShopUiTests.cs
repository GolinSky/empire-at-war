using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using EmpireAtWar.Platform.Assets;
using EmpireAtWar.Platform.Input;
using EmpireAtWar.Ui.Base;
using EmpireAtWar.Ui.Hud.Economy;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>The Merchant Space Dock's shop: what it lists, when it opens and where a purchase goes.</summary>
    [Category("Economy")]
    public sealed class DockShopUiTests
    {
        private const float CREDITS = 1000000f;

        private CachedAssetService _assets;
        private ShipsData _shipsData;
        private DockSelection _selection;
        private DockAccess _docks;
        private PurchaseLog _commands;
        private InputActionsProvider _input;
        private DockShopUi _ui;
        private DockShopUiController _controller;

        [SetUp]
        public void SetUp()
        {
            _assets = new CachedAssetService(new AddressableHandleLoader());
            _shipsData = _assets.Load<ShipsData>(nameof(ShipsData));
            _selection = new DockSelection();
            _docks = new DockAccess();
            _commands = new PurchaseLog();
            _input = new InputActionsProvider();
        }

        [TearDown]
        public void TearDown()
        {
            CloseShop();
            _input.Dispose();
            _assets.Dispose();
        }

        [Test]
        public void Shop_ListsExactlyTheDockShipsOfTheBattlesRoster([Values] BattleRuleset ruleset)
        {
            BattleRules rules = GetRules(ruleset);
            foreach (FactionDefinition definition in _assets.Load<FactionCatalog>(nameof(FactionCatalog)).Factions)
            {
                FactionRoster roster = CreateRoster(definition, rules);
                OpenShop(roster, stationLevel: 1);

                ShipType[] listed = Cards().Select(card => ((ShipUnitRequest)card.Request).Key).ToArray();
                Assert.That(listed, Is.EquivalentTo(definition.DockShips.Where(roster.Ships.ContainsKey)), definition.name);
                Assert.That(listed.Select(GetShipClass).All(rules.Allows), Is.True, definition.name);
                GameObject empty = ((Component)new SerializedObject(_ui).FindProperty("emptyText").objectReferenceValue).gameObject;
                Assert.That(empty.activeSelf, Is.EqualTo(listed.Length == 0), definition.name);
                CloseShop();
            }
        }

        // Every shipped faction sells something at the dock, so the empty shop needs a faction of its own.
        [Test]
        public void Shop_WithoutDockShips_ShowsTheEmptyText()
        {
            FactionDefinition definition = Object.Instantiate(
                _assets.Load<FactionCatalog>(nameof(FactionCatalog)).Get(FactionType.Rebellion));
            try
            {
                var serialized = new SerializedObject(definition);
                serialized.FindProperty("dockShips").arraySize = 0;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                _docks.IsOwner = true;

                OpenShop(CreateRoster(definition, GetRules(BattleRuleset.Standard)), stationLevel: 1);
                _selection.Select(CreateSite(CaptureSiteKind.Dock));

                Assert.That(_ui.IsVisible, Is.True);
                Assert.That(Cards(), Is.Empty);
                Assert.That(((Component)new SerializedObject(_ui).FindProperty("emptyText").objectReferenceValue)
                    .gameObject.activeInHierarchy, Is.True);
            }
            finally
            {
                CloseShop();
                Object.DestroyImmediate(definition);
            }
        }

        [Test]
        public void Shop_OpensOnlyWhileTheOwnDockIsSelected()
        {
            OpenShop(CreateStandardRoster(), stationLevel: 1);
            Assert.That(_ui.IsVisible, Is.False, "nothing selected");

            _selection.Select(CreateSite(CaptureSiteKind.Dock));
            Assert.That(_ui.IsVisible, Is.False, "dock of somebody else");

            _docks.IsOwner = true;
            _selection.Select(CreateSite(CaptureSiteKind.Mining));
            Assert.That(_ui.IsVisible, Is.False, "other site kind");

            _selection.Select(CreateSite(CaptureSiteKind.Dock));
            Assert.That(_ui.IsVisible, Is.True);

            _selection.ClearSelection();
            Assert.That(_ui.IsVisible, Is.False, "deselected or lost");
        }

        [Test]
        public void ShipCard_IsLockedBelowItsStationLevel_AndSubmitsThePurchaseWhenUnlocked()
        {
            FactionRoster roster = CreateStandardRoster();
            int level = roster.Ships.Where(ship => roster.IsDockShip(ship.Key)).Max(ship => ship.Value.AvailableLevel);
            Assume.That(level, Is.GreaterThan(1));
            _docks.IsOwner = true;

            OpenShop(roster, stationLevel: 1);
            _selection.Select(CreateSite(CaptureSiteKind.Dock));
            foreach (FactionUnitView card in Cards())
            {
                Assert.That(card.gameObject.activeSelf, Is.True, "Locked ships stay visible.");
                Assert.That(BuyButton(card).interactable, Is.EqualTo(card.FactionData.AvailableLevel <= 1), card.RequestId);
            }

            CloseShop();
            OpenShop(roster, level);
            _selection.Select(CreateSite(CaptureSiteKind.Dock));
            FactionUnitView locked = Cards().First(card => card.FactionData.AvailableLevel == level);
            Assert.That(BuyButton(locked).interactable, Is.True);
            BuyButton(locked).onClick.Invoke();

            PurchaseUnitCommand command = _commands.Purchases.Single();
            Assert.That(command.Issuer, Is.EqualTo(TestPlayers.Human));
            Assert.That(command.Kind, Is.EqualTo(UnitRequestKind.Ship));
            Assert.That(command.Key, Is.EqualTo((int)((ShipUnitRequest)locked.Request).Key));
        }

        [Test]
        public void CloseButton_DropsTheSelection()
        {
            _docks.IsOwner = true;
            OpenShop(CreateStandardRoster(), stationLevel: 1);
            _selection.Select(CreateSite(CaptureSiteKind.Dock));

            ((Button)new SerializedObject(_ui).FindProperty("closeButton").objectReferenceValue).onClick.Invoke();

            Assert.That(_selection.SelectedSite, Is.Null);
            Assert.That(_ui.IsVisible, Is.False);
        }

        private void OpenShop(FactionRoster roster, int stationLevel)
        {
            _ui = Object.Instantiate(AssetDatabase.LoadAssetAtPath<DockShopUi>("Assets/Prefabs/Ui/Economy/DockShopUi.prefab"));
            PlayerSlot owner = TestPlayers.Slot(TestPlayers.CreateDuel(), TestPlayers.Human);
            var levels = _assets.Load<StationLevelData>(nameof(StationLevelData));
            var model = new ProductionModel(levels, roster);
            var economy = new EconomyModel(null, CREDITS);
            var access = new OwnBaseAccess();
            // The second station's level counts for unlocks, so it stands in for a developed main station.
            var secondStation = new SecondStationLevelModel { IsBuilt = true };
            while (secondStation.CurrentLevel < stationLevel) secondStation.CompleteLevelUpgrade();
            var production = new ProductionUiController(
                uiService: null, placement: null, cancelRouter: null, commands: _commands, owner: owner,
                model: model, research: null, unitRequestFactory: null, routeNavigation: null,
                tooltipService: null, economy: economy, hud: null, battleState: null, roster: roster,
                reinforcements: null, assets: _assets, shipsData: _shipsData, interfaceAudio: null, notifications: null,
                secondStation: secondStation, stationLevels: levels, productionAccess: access,
                productionMenusProvider: null, unitTooltips: null);
            _controller = new DockShopUiController(new ShopUiService(_ui), _selection, _docks, owner, roster,
                new UnitRequestFactory(), production, model, access, economy, tooltipService: null, new IdlePointer(),
                _input, new ReplayNotifier<BattleState>(BattleState.Running));
            _controller.Initialize();
        }

        private void CloseShop()
        {
            if (_controller == null) return;
            _controller.LateDispose();
            _controller = null;
            Object.DestroyImmediate(_ui.gameObject);
        }

        private FactionUnitView[] Cards() => _ui.GetComponentsInChildren<FactionUnitView>(true);

        private static Button BuyButton(FactionUnitView card) =>
            (Button)new SerializedObject(card).FindProperty("purchaseButton").objectReferenceValue;

        private CaptureSite CreateSite(CaptureSiteKind kind)
        {
            PlayerRoster players = TestPlayers.CreateDuel();
            return new CaptureSite(new SiteView(), TestPlayers.CreateLocalPlayer(players),
                new CaptureSiteModel(players, 10f, 1f, TestPlayers.Human, SiteFacilityType.None),
                _assets.Load<CaptureSiteData>(nameof(CaptureSiteData)), kind);
        }

        private FactionRoster CreateStandardRoster() => CreateRoster(
            _assets.Load<FactionCatalog>(nameof(FactionCatalog)).Get(FactionType.Rebellion), GetRules(BattleRuleset.Standard));

        private FactionRoster CreateRoster(FactionDefinition definition, BattleRules rules) => new FactionRoster(
            definition,
            _assets.Load<MiningFacilityCatalog>(nameof(MiningFacilityCatalog)),
            _assets.Load<DefendPlatformCatalog>(nameof(DefendPlatformCatalog)),
            _assets.Load<SuperWeaponCatalog>(nameof(SuperWeaponCatalog)),
            rules, _assets, _shipsData);

        private BattleRules GetRules(BattleRuleset ruleset) =>
            _assets.Load<BattleRulesCatalog>(nameof(BattleRulesCatalog)).Get(ruleset);

        private ShipClass GetShipClass(ShipType ship) =>
            _assets.Load<ShipData>(_shipsData.GetShipDataPath(ship)).ShipClass;

        // The real selection needs a scene camera and pointer gestures; its dock rule is covered by CaptureSiteTests.
        private sealed class DockSelection : ICaptureSiteBuildSelection
        {
            public event Action SelectionChanged;
            public CaptureSite SelectedSite { get; private set; }
            public Vector2 SelectionScreenPosition => Vector2.zero;
            public bool CanAfford(float price) => throw new NotSupportedException();
            public void BuildSelected(SiteFacilityType facilityType) => throw new NotSupportedException();
            public void ClearSelection() => Select(null);

            public void Select(CaptureSite site)
            {
                SelectedSite = site;
                SelectionChanged?.Invoke();
            }
        }

        private sealed class DockAccess : IDockAccess
        {
            public bool IsOwner { get; set; }
            public bool OwnsDock(PlayerId player) => IsOwner && player == TestPlayers.Human;
        }

        private sealed class OwnBaseAccess : IProductionAccess
        {
            public bool CanProduce => true;
            public bool HasHostBase => true;
            public PlayerId ProductionHost => TestPlayers.Human;
            public bool TryGetProductionBase(out IEntity productionBase) => throw new NotSupportedException();
        }

        private sealed class ShopUiService : IUiService
        {
            private readonly DockShopUi _shop;
            public ShopUiService(DockShopUi shop) => _shop = shop;
            public TUi CreateUi<TUi>() where TUi : BaseUi => (TUi)(BaseUi)_shop;
            public void SetHudVisible(bool isVisible) { }
            public void SetContentLayout(bool isFaction, bool isGroup) { }
            public void SetContentVisible(bool isVisible) { }
        }

        private sealed class IdlePointer : IPointerInput
        {
            public event Action<Vector2> PrimaryPressed { add { } remove { } }
            public event Action<Vector2> PrimaryReleased { add { } remove { } }
            public Vector2 Position => Vector2.zero;
            public bool HasPosition => false;
            public int ClickCount => 0;
        }

        private sealed class PurchaseLog : IPlayerCommandSink
        {
            public List<PurchaseUnitCommand> Purchases { get; } = new List<PurchaseUnitCommand>();
            public void Submit(PurchaseUnitCommand command) => Purchases.Add(command);
            public void Submit(UnitOrderCommand command) => throw new NotSupportedException();
            public void Submit(CancelPurchaseCommand command) => throw new NotSupportedException();
            public void Submit(BuildSiteFacilityCommand command) => throw new NotSupportedException();
            public void Submit(FireSuperWeaponCommand command) => throw new NotSupportedException();
            public void Submit(ShipAbilityCommand command) => throw new NotSupportedException();
            public void Submit(DeployReinforcementCommand command) => throw new NotSupportedException();
            public void Submit(PlaceMarkerCommand command) => throw new NotSupportedException();
            public void Submit(DestroyShipCommand command) => throw new NotSupportedException();
        }

        private sealed class SiteView : ICaptureSiteComponent
        {
            public Vector3 Center => Vector3.zero;
            public float Radius => 1f;
            public float CaptureDuration => 1f;
            public Vector3 FacilityPosition => Vector3.zero;
            public float PointerHitDistance(Ray ray) => float.PositiveInfinity;

            public void Render(OwnerRelation owner, CaptureSiteState state, SiteFacilityType facilityType,
                string facilityName, OwnerRelation capturer, float captureProgress, float constructionProgress,
                bool isContested, OwnerRelation contestingFirst = OwnerRelation.Neutral,
                OwnerRelation contestingSecond = OwnerRelation.Neutral) { }

            public void SetVisibility(bool isVisible, bool showStatus) { }
        }
    }
}
