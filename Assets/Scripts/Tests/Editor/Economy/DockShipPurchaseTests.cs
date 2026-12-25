using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Platform.Audio;
using EmpireAtWar.Platform.Saves;
using EmpireAtWar.Ui.Hud.Notifications;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>The Merchant Space Dock's ships are sold to its owner only; what is paid for always finishes.</summary>
    [Category("Economy")]
    public sealed class DockShipPurchaseTests
    {
        private const string SHARED_DATA = "Assets/Settings/Data/Factions/Shared/";

        private readonly PlayerSlot _owner = TestPlayers.CreateDuel().Get(TestPlayers.Human);
        private readonly UnitRequestFactory _requests = new UnitRequestFactory();
        private FactionRoster _roster;
        private StationLevelData _levels;
        private TestDockAccess _docks;
        private RecordingWallet _wallet;
        private RecordingPool _pool;
        private ProductionModel _model;
        private FactionResearchModel _research;
        private ProductionService _service;

        [SetUp]
        public void SetUp()
        {
            _roster = new FactionRoster(Load<FactionCatalog>().Get(TestFactions.REBELLION), Load<MiningFacilityCatalog>(),
                Load<DefendPlatformCatalog>(), Load<SuperWeaponCatalog>(), new BattleRules(100), null, null);
            _levels = Load<StationLevelData>();
            _docks = new TestDockAccess();
            StartProduction(_docks);
        }

        [TearDown]
        public void TearDown() => _service.LateDispose();

        [Test]
        public void DockShip_IsSoldOnlyToTheDockOwner()
        {
            ShipUnitRequest request = CreateDockShipRequest();

            _service.TryPurchaseUnit(request);
            _docks.Owner = TestPlayers.Enemy;
            _service.TryPurchaseUnit(request);

            Assert.That(_model.QueuedItems, Is.Empty);
            Assert.That(_wallet.Spent, Is.Empty, "A refused purchase costs nothing.");

            _docks.Owner = TestPlayers.Human;
            _service.TryPurchaseUnit(request);

            Assert.That(_model.QueuedItems.Single().UnitRequest, Is.SameAs(request));
            Assert.That(_wallet.Spent, Is.EqualTo(new[] { request }));
        }

        [Test]
        public void BattleWithoutCaptureSites_SellsStationShipsButNoDockShip()
        {
            _service.LateDispose();
            StartProduction(new NoDockAccess());
            ShipUnitRequest stationShip = CreateRequest(_roster.Ships.First(ship =>
                !_roster.IsDockShip(ship.Key) && !ship.Value.IsUnique).Key);

            _service.TryPurchaseUnit(CreateDockShipRequest());
            _service.TryPurchaseUnit(stationShip);

            Assert.That(_model.QueuedItems.Single().UnitRequest, Is.SameAs(stationShip));
        }

        [Test]
        public void QueuedDockShips_FinishAfterTheDockIsLost()
        {
            ShipUnitRequest request = CreateDockShipRequest();
            _docks.Owner = TestPlayers.Human;
            _service.TryPurchaseUnit(request);
            _service.TryPurchaseUnit(request);

            _docks.Owner = TestPlayers.Enemy;
            _model.Advance(2f * request.FactionData.BuildTime);

            Assert.That(_pool.Added, Is.EqualTo(new[] { request, request }));
            Assert.That(_wallet.Refunded, Is.Empty);
        }

        [Test, Category("GameFlow")]
        public void RestoredSave_KeepsItsQueuedDockShip_WithoutTheDock()
        {
            ShipUnitRequest request = CreateDockShipRequest();
            _docks.Owner = TestPlayers.Human;
            _service.TryPurchaseUnit(request);
            PlayerSave save = PlayerSave.Create(_owner.Id);
            CreateSaveSource().Capture(save);

            _service.LateDispose();
            StartProduction(new NoDockAccess());
            CreateSaveSource().RestoreBeforeUnits(JsonUtility.FromJson<PlayerSave>(JsonUtility.ToJson(save)));

            Assert.That(_model.QueuedItems.Single().UnitRequest.Id, Is.EqualTo(request.Id));
            _model.Advance(request.FactionData.BuildTime);
            Assert.That(_pool.Added.Single().Id, Is.EqualTo(request.Id));
            Assert.That(_wallet.Refunded, Is.Empty);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void StationLevelCard_NamesADockShipOnlyForTheDockOwner(bool ownsDock)
        {
            FactionDefinition definition = Object.Instantiate(_roster.Definition);
            try
            {
                KeyValuePair<ShipType, FactionData> dockShip = _roster.Ships.First(ship =>
                    _roster.IsDockShip(ship.Key) && ship.Value.AvailableLevel > 1);
                // The card lists only the first unlocks, so the dock ship must be the first of its level.
                definition.Ships.Clear();
                definition.Ships.Add(dockShip.Key, dockShip.Value);
                _roster = new FactionRoster(definition, Load<MiningFacilityCatalog>(), Load<DefendPlatformCatalog>(),
                    Load<SuperWeaponCatalog>(), new BattleRules(100), null, null);
                _service.LateDispose();
                StartProduction(_docks);
                _docks.Owner = ownsDock ? TestPlayers.Human : TestPlayers.Enemy;
                var feed = new BattleNotificationFeed();
                feed.SetAccepting(true);
                var notifier = new EconomyNotifier(feed, _service, null, _model, _research, _roster, _levels);

                notifier.ShowReplicated(FactionFeedbackKind.StationUpgraded, null, dockShip.Value.AvailableLevel);

                Assert.That(feed.Visible.Single().Text.Contains(dockShip.Value.Name), Is.EqualTo(ownsDock));
            }
            finally
            {
                Object.DestroyImmediate(definition);
            }
        }

        private void StartProduction(IDockAccess docks)
        {
            _wallet = new RecordingWallet();
            _pool = new RecordingPool();
            _model = new ProductionModel(_levels, _roster);
            _research = new FactionResearchModel(_roster);
            _service = new ProductionService(new NullSelection(), _wallet, _pool, new NullEconomy(), new OwnBaseAccess(),
                _model, _research, null, _owner, new EntityLocator(), new SecondStationLevelModel(),
                TestPlayers.CreateLocalPlayer(TestPlayers.CreateDuel()), _roster, docks);
            _service.Initialize();
        }

        private HumanProductionSaveSource CreateSaveSource() => new HumanProductionSaveSource(new PlayerSaveRegistry(),
            _owner, _model, _research, _service, new NullEconomy(), _requests, _roster, Load<FactionCatalog>(), _levels,
            new SecondStationLevelModel(), TestSaveMigrations.Load());

        private ShipUnitRequest CreateDockShipRequest() => CreateRequest(_roster.Ships.First(ship =>
            _roster.IsDockShip(ship.Key) && !ship.Value.IsUnique).Key);

        private ShipUnitRequest CreateRequest(ShipType ship) => _requests.ConstructUnitRequest(_roster.Ships[ship], ship);

        private static T Load<T>() where T : ScriptableObject
        {
            T data = AssetDatabase.LoadAssetAtPath<T>(SHARED_DATA + typeof(T).Name + ".asset");
            Assert.That(data, Is.Not.Null, typeof(T).Name);
            return data;
        }

        private sealed class OwnBaseAccess : IProductionAccess
        {
            public bool CanProduce => true;
            public bool HasHostBase => true;
            public PlayerId ProductionHost => TestPlayers.Human;
            public bool TryGetProductionBase(out IEntity productionBase) => throw new System.NotSupportedException();
        }

        private sealed class RecordingWallet : IWallet
        {
            public List<UnitRequest> Spent { get; } = new List<UnitRequest>();
            public List<UnitRequest> Refunded { get; } = new List<UnitRequest>();

            public bool TrySpend(UnitRequest unitRequest)
            {
                Spent.Add(unitRequest);
                return true;
            }

            public void Refund(UnitRequest unitRequest) => Refunded.Add(unitRequest);
        }

        private sealed class RecordingPool : IReinforcementPool
        {
            public List<UnitRequest> Added { get; } = new List<UnitRequest>();
            public void Add(UnitRequest request) => Added.Add(request);
        }

        private sealed class NullEconomy : IEconomyProvider
        {
            public void AddMoney(float amount) { }
            public void AddProvider(IIncomeProvider provider) { }
            public void RemoveProvider(IIncomeProvider provider) { }
            public void RecalculateIncome(IIncomeProvider provider) { }
        }

        private sealed class NullSelection : ISelectionService
        {
            public ISelectionContext PlayerSelectionContext => null;
            public ISelectionContext OtherSelectionContext => null;
            public void RemoveSelectable(ISelectionContext selectionContext) { }
            public void SelectEntity(IEntity entity) => throw new System.NotSupportedException();
            public void SelectEntities(IReadOnlyList<IEntity> entities) => throw new System.NotSupportedException();
            public void SelectCurrentUnitsByType(UnitTypeId unitTypeId) { }
            public void AddObserver(IObserver<ISelectionSubject> observer) { }
            public void RemoveObserver(IObserver<ISelectionSubject> observer) { }
        }
    }
}
