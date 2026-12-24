using System;
using System.Collections.Generic;
using System.Reflection;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Core;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>
    /// Parity of the main force's team request ladder through <see cref="EnemyShipTaskGroup.Evaluate"/> (plan
    /// Enemy_AI_Layers_And_Group_States, step 5): an allied station's defense request against a local fight, a
    /// pull-back and its pause, the turtle and last-stand roles, and what the kept request does to the decision and
    /// the orders. Inputs are built here; no tuned asset values.
    /// </summary>
    [Category("EnemyAi")]
    public sealed class EnemyTeamRequestLadderTests
    {
        private const BindingFlags PRIVATE = BindingFlags.Instance | BindingFlags.NonPublic;
        private const string ALLY_DEFENSE_REASON = "Answering an allied station under pressure.";
        private const string DEFERRED = ";requestDeferred=";
        private const long OWN_SHIP_ID = 1;
        private const long HOSTILE_ID = 50;
        private static readonly Vector3 ALLY_STATION = Vector3.right * 8000f;
        private static readonly Vector3 HOME = Vector3.left * 6000f;

        private readonly List<GameObject> _views = new List<GameObject>();
        private readonly List<Action> _disposals = new List<Action>();
        private BattleClock _clock;

        [SetUp]
        public void SetUp() => _clock = new BattleClock(new SkirmishStateModel());

        [TearDown]
        public void TearDown()
        {
            foreach (Action dispose in _disposals)
            {
                dispose();
            }

            foreach (GameObject view in _views)
            {
                UnityEngine.Object.DestroyImmediate(view);
            }

            _disposals.Clear();
            _views.Clear();
            _clock.Restore(0f);
        }

        // A kept request takes the group over: Hold with the request's reason, the answer's facts, the marker orders.
        [Test]
        public void KeptAllyDefenseRequest_HoldsWithItsReasonAndExecutesTheMarker()
        {
            Scene scene = CreateScene();

            scene.Evaluate(0f, attackerHull: 0f);

            EnemyShipTaskGroup group = scene.Group;
            Assert.That(group.Context.AssaultGate, Does.Not.Contain(DEFERRED));
            Assert.That(group.Decision.State, Is.EqualTo(EnemyStrategicState.Hold));
            Assert.That(group.Decision.Reason, Is.EqualTo(ALLY_DEFENSE_REASON));
            Assert.That(group.Decision.CommittedShipCount, Is.EqualTo(group.Ships.Count));
            Assert.That(group.IsAnsweringTeam, Is.True);
            Assert.That(group.AllyDefenseRequester, Is.EqualTo(TestPlayers.SecondEnemy));
            Assert.That(group.HasMarkerRequest, Is.True);
            Assert.That(group.MarkerPoint, Is.EqualTo(ALLY_STATION));
            Assert.That(group.Executor.ActionReason, Is.EqualTo(ALLY_DEFENSE_REASON),
                "The marker is executed with the request's reason.");
        }

        // N3: a local fight away from the request defers it; an allied station that faces the larger threat is answered
        // anyway.
        [TestCase(false)]
        [TestCase(true)]
        public void LocalFightElsewhere_DefersTheRequestUnlessTheAllyFacesTheLargerThreat(bool allyThreatLarger)
        {
            Scene scene = CreateScene();
            scene.AddHostile(Vector3.right * 300f, 100f);

            scene.Evaluate(0f, attackerHull: allyThreatLarger ? 1e5f : 10f);

            EnemyShipTaskGroup group = scene.Group;
            Assert.That(group.Context.Snapshot.HasLocalThreat, Is.True, "The weak hostile is the group's local fight.");
            if (allyThreatLarger)
            {
                Assert.That(group.Context.AssaultGate, Does.Not.Contain(DEFERRED));
                Assert.That(group.HasMarkerRequest, Is.True);
                Assert.That(group.Decision.Reason, Is.EqualTo(ALLY_DEFENSE_REASON));
                Assert.That(group.AllyDefenseRequester, Is.EqualTo(TestPlayers.SecondEnemy));
                return;
            }

            Assert.That(group.Context.AssaultGate, Does.Contain(DEFERRED + "localFight"));
            Assert.That(group.HasMarkerRequest, Is.False);
            Assert.That(group.MarkerPoint, Is.Null);
            Assert.That(group.IsAnsweringTeam, Is.False);
            Assert.That(group.AllyDefenseRequester, Is.EqualTo(PlayerId.None));
            Assert.That(group.Decision.Reason, Is.Not.EqualTo(ALLY_DEFENSE_REASON));
            Assert.That(group.Executor.ActionReason, Is.Not.EqualTo(ALLY_DEFENSE_REASON));
        }

        // A pull-back defers the request and pauses it; the pause holds while the group retreats under threat and ends
        // once the fight is over.
        [Test]
        public void PullBack_DefersAndPausesTheRequestUntilTheFightIsOver()
        {
            Scene scene = CreateScene();
            scene.AddHostile(Vector3.right * 300f, 1e6f);

            scene.Evaluate(0f, attackerHull: 0f);
            EnemyShipTaskGroup group = scene.Group;
            Assert.That(group.Decision.State, Is.EqualTo(EnemyStrategicState.RetreatValue),
                "An outmatched group with a way home pulls back.");
            Assert.That(group.Context.AssaultGate, Does.Contain(DEFERRED + "pullBack"));
            Assert.That(group.Context.AssaultGate, Does.Not.Contain(DEFERRED + "pullBackPause"));
            Assert.That(group.HasMarkerRequest, Is.False);

            scene.OwnShip.CurrentOrder = UnitOrderType.Retreat;
            scene.Evaluate(1f, attackerHull: 0f);
            Assert.That(group.Context.Snapshot.HasReachedRetreatPoint, Is.False);
            Assert.That(group.Context.AssaultGate, Does.Contain(DEFERRED + "pullBackPause"),
                "Retreating under threat: the request stays paused.");
            Assert.That(group.HasMarkerRequest, Is.False);

            scene.MoveHostile(Vector3.right * 20000f, 2f);
            scene.Evaluate(2f, attackerHull: 0f);
            Assert.That(group.Context.Snapshot.HasLocalThreat, Is.False);
            Assert.That(group.Context.AssaultGate, Does.Not.Contain(DEFERRED));
            Assert.That(group.HasMarkerRequest, Is.True, "The fight is over: the paused request is taken up again.");
            Assert.That(group.Decision.State, Is.EqualTo(EnemyStrategicState.Hold));
            Assert.That(group.Decision.Reason, Is.EqualTo(ALLY_DEFENSE_REASON));
        }

        // W48 and the turtle: a last stand drops every request; a turtle drops all but a retreat. Neither is a deferral.
        [TestCase(true, false)]
        [TestCase(false, true)]
        public void TurtleAndLastStand_DropTheRequestAndKeepTheirOwnStates(bool turtle, bool lastStand)
        {
            Scene scene = CreateScene();
            // As in EnemyShipTaskGroupPlanner: the main force is the reserve, and a last stand gathers at its point.
            scene.ActAsReserve(lastStand ? HOME : (Vector3?)null);

            scene.Evaluate(0f, attackerHull: 0f, new EnemyGroupRole(turtle, lastStand));

            EnemyShipTaskGroup group = scene.Group;
            Assert.That(group.Context.AssaultGate, Does.Not.Contain(DEFERRED));
            Assert.That(group.HasMarkerRequest, Is.False);
            Assert.That(group.MarkerPoint, Is.Null);
            Assert.That(group.IsAnsweringTeam, Is.False);
            Assert.That(group.AllyDefenseRequester, Is.EqualTo(PlayerId.None));
            Assert.That(group.Decision.Reason, Is.Not.EqualTo(ALLY_DEFENSE_REASON));
            Assert.That(group.Executor.ActionReason, Is.Not.EqualTo(ALLY_DEFENSE_REASON));
            EnemyGroupStateList list = turtle ? EnemyGroupStateList.Turtle : EnemyGroupStateList.LastStand;
            Assert.That(list.Allows(group.Decision.State), Is.True, "The role's own state list decides.");
        }

        private Scene CreateScene()
        {
            var catalog = new UnitCombatProfileCatalog(null, null, null, null);
            var damage = new float[ForceComposition.ClassSlots];
            damage[(int)ShipClass.Capital] = 100f;
            damage[(int)ShipClass.Structure] = 100f;
            var profile = new UnitCombatProfile(ShipClass.Capital, 1000f, 0f, damage, damage,
                new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>(), speed: 30f, price: 1000f);
            // Test data only: the catalog has no public way to take a profile without the shipped data assets.
            ((Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog).GetField("_profiles", PRIVATE)
                .GetValue(catalog)).Add(UnitTypeId.Ship(TestUnits.VENATOR), profile);
            return new Scene(catalog, profile, _views, _disposals, _clock);
        }

        private sealed class Scene
        {
            public readonly EnemyShipTaskGroup Group;
            public readonly TestShip OwnShip;
            private readonly PlayerSlot _owner;
            private readonly EntityLocator _entities = new EntityLocator();
            private readonly AiWorldSnapshot _world;
            private readonly TeamIntelRegistry _intel = new TeamIntelRegistry();
            private readonly EnemyStrategicContextBuilder _builder;
            private readonly UnitCombatProfile _profile;
            private readonly List<GameObject> _views;
            private readonly BattleClock _clock;
            private TestEntity _hostile;
            private float _hostileHull;

            public Scene(UnitCombatProfileCatalog catalog, UnitCombatProfile profile, List<GameObject> views,
                List<Action> disposals, BattleClock clock)
            {
                PlayerRoster roster = TestPlayers.CreateTeamGame();
                _owner = roster.Get(TestPlayers.Enemy);
                _profile = profile;
                _views = views;
                _clock = clock;
                _world = new AiWorldSnapshot(_entities);
                var zones = new EmptyZoneSource();
                var zoneSystem = new HomeZonesSystem();
                var navigation = new ShipNavigationService(new NoObstacles(), new TestHazards(),
                    new OfflineSession(PlayerId.None), new BattleClock(null));
                var pressure = new EnemyStationPressureTracker();
                var production = new NoProduction(_owner.Id);
                var recovery = new EnemyRecoveryAnchor(zoneSystem, zones, roster, _entities, new BattleAreaService(roster),
                    new MapModel(), _intel, _owner, production, pressure, _world);
                var vision = new VisionService(roster, false, () => 0f);
                _builder = new EnemyStrategicContextBuilder(new ShipService(), zoneSystem,
                    Array.Empty<IEnemyCaptureObjectiveSource>(), _entities, new SkirmishGame(), roster,
                    new ForceCompositionBuilder(_entities, catalog, _world), _intel, vision, _owner, production,
                    new TestHazards(), zones, navigation, pressure, recovery, _world,
                    new TeamAiPictureRegistry(_intel, roster, zones, catalog, _world), new EnemyFactionModel(null, null),
                    new PlayerRegistry(), new TestMap());
                var orders = new CountingOrders();
                Group = new EnemyShipTaskGroup(1, _builder, new EnemyStrategicDecisionModel(),
                    new EnemyTaskForceExecutor(orders, UnlimitedFocusFireSlots.Instance),
                    new EnemyStrikeCycleAssessor(_builder.StrikeSituation, UnlimitedFocusFireSlots.Instance,
                        TestHitAndRunSettings.OFF), isMainForce: true);
                Add(OWN_SHIP_ID, _owner.Id, Vector3.zero, 1000f);
                OwnShip = new TestShip(OWN_SHIP_ID, _owner.Id, Vector3.zero);
                Group.Ships.Add(OwnShip);
                _world.Initialize();
                disposals.Add(_world.LateDispose);
                disposals.Add(navigation.Dispose);
            }

            public void ActAsReserve(Vector3? lastStandPoint)
            {
                _builder.IsReserve = true;
                _builder.LastStandPoint = lastStandPoint;
            }

            /// <summary>A hostile ship at <paramref name="position"/>; the owner's team sees it every cycle.</summary>
            public void AddHostile(Vector3 position, float hull)
            {
                _hostile = Add(HOSTILE_ID, TestPlayers.Human, position, hull);
                _hostileHull = hull;
                _world.MarkDirty();
            }

            public void MoveHostile(Vector3 position, float now)
            {
                _hostile.Transform.position = position;
                Report(now);
                _world.MarkDirty();
            }

            /// <summary>
            /// One cycle at <paramref name="now"/>: the allied AI's station asks for defense (attackers of
            /// <paramref name="attackerHull"/>, none for 0) and the group evaluates.
            /// </summary>
            public void Evaluate(float now, float attackerHull, EnemyGroupRole role = default)
            {
                _clock.Restore(now);
                _world.MarkDirty();
                if (_hostile != null)
                {
                    Report(now);
                }

                ForceComposition attackers = null;
                if (attackerHull > 0f)
                {
                    attackers = new ForceComposition();
                    attackers.Add(_profile, attackerHull, 0f, 1f);
                }

                _builder.TeamCooperation.RequestDefense(TestPlayers.SecondEnemy, ALLY_STATION, now, attackers);
                Group.Evaluate(new HashSet<string>(), now, role);
            }

            private void Report(float now)
            {
                Vector3 position = _hostile.Transform.position;
                _intel.Get(_owner.Team).Report(new HostileSighting(HOSTILE_ID, UnitTypeId.Ship(TestUnits.VENATOR),
                    TestPlayers.Human, new FormationPoint(position.x, position.z), _hostileHull, 0f, 1f, now));
            }

            private TestEntity Add(long id, PlayerId owner, Vector3 position, float hull)
            {
                var view = new GameObject("Team request unit " + id);
                _views.Add(view);
                view.transform.position = position;
                var entity = new TestEntity(id, owner, new TestHealthModel { Hull = hull }, view.transform)
                    { IsUnit = true, UnitTypeId = UnitTypeId.Ship(TestUnits.VENATOR) };
                _entities.AddEntity(entity);
                return entity;
            }
        }

        private sealed class TestEntity : IEntity, IEntityTransformFacade, ICombatModifiersFacade, IUnitTypeFacade,
            IMiningFacilityFacade, IPlayerBaseFacade, IUnitOrderObserverFacade
        {
            public UnitOrderType CurrentOrder => UnitOrderType.None;
            public IEntity AttackTarget => null;
            public bool IsUnit { get; set; }
            public bool IsMiningFacility => false;
            public float GrossIncome => 0f;
            public float BaseIncome => 0f;
            public bool IsPlayerBase => false;
            public UnitTypeId UnitTypeId { get; set; }
            public CombatModifiers Modifiers { get; } = new CombatModifiers();
            public long Id { get; }
            public IEntityStatus Status { get; }
            public PlayerId Owner { get; }
            public Transform Transform { get; }

            public TestEntity(long id, PlayerId owner, IHealthModelObserver healthModel, Transform transform)
            {
                Id = id;
                Owner = owner;
                Status = healthModel;
                Transform = transform;
            }

            public TFacade GetFacade<TFacade>() where TFacade : IEntityFacade
            {
                TryGetFacade(out TFacade facade);
                return facade;
            }

            public bool TryGetFacade<TFacade>(out TFacade entityFacade) where TFacade : IEntityFacade
            {
                if (TestHealthFacade.TryGet(Status, out entityFacade))
                {
                    return true;
                }

                if (!IsUnit && typeof(TFacade) == typeof(IUnitTypeFacade) ||
                    typeof(TFacade) == typeof(IMiningFacilityFacade) || typeof(TFacade) == typeof(IPlayerBaseFacade) ||
                    !(this is TFacade self))
                {
                    entityFacade = default;
                    return false;
                }

                entityFacade = self;
                return true;
            }
        }

        private sealed class TestHealthModel : IHealthModelObserver
        {
            public event Action OnDestroy { add { } remove { } }
            public event Action OnValueChanged { add { } remove { } }
            public IReadOnlyList<IReadOnlyHardPointModel> HardPointModels => Array.Empty<HardPointModel>();
            public float Hull { get; set; } = 100f;
            public ShipClass ShipClass => ShipClass.Capital;
            public bool HasLiveHardPoints => true;
            public float HullPercentage => 1f;
            public float Shields => 0f;
            public float ShieldPercentage => 0f;
            public bool IsDestroyed => false;
            public bool IsLostShieldGenerator => false;
            public bool HasUnits => true;
            public PlayerId Owner => PlayerId.None;
            public bool HasShields => false;
            public IHardPointTarget[] GetShipUnits(HardPointType type) => Array.Empty<IHardPointTarget>();
        }

        private sealed class TestShip : IShipEntity
        {
            public PlayerId Owner { get; }
            public Vector3 WorldPosition { get; }
            public float NavigationRadius => 5f;
            public float NavigationSpeed => 10f;
            public long EntityId { get; }
            public UnitOrderType CurrentOrder { get; set; }

            public TestShip(long entityId, PlayerId owner, Vector3 position)
            {
                EntityId = entityId;
                Owner = owner;
                WorldPosition = position;
            }
        }

        private sealed class EmptyZoneSource : IReinforcementZoneSource
        {
            public IReadOnlyList<ReinforcementZone> Zones => Array.Empty<ReinforcementZone>();
            public float SquadronCaptureWeight => 0.5f;
            public (float Friendly, float Hostile) GetTeamStrengths(ReinforcementZone zone, PlayerId owner) => default;
        }

        /// <summary>No zones; the owner's default zone (its home without a station) lies at <see cref="HOME"/>.</summary>
        private sealed class HomeZonesSystem : IReinforcementZonesSystem
        {
            public event Action OwnershipChanged { add { } remove { } }
            public void CopyOwnedCapturableZoneBounds(PlayerId owner, List<Bounds> destination) => destination.Clear();
            public int GetOwnedCapturableZoneCount(PlayerId owner) => 0;

            public bool TryGetDefaultZoneCenter(PlayerId owner, out Vector3 position)
            {
                position = HOME;
                return true;
            }

            public bool TryGetCaptureTarget(PlayerId owner, Vector3 origin, out Vector3 position)
            {
                position = default;
                return false;
            }

            public bool TryGetDefaultZoneExitPosition(PlayerId owner, Vector3 shipPosition, float shipRadius,
                out Vector3 position)
            {
                position = default;
                return false;
            }
        }

        private sealed class NoObstacles : IMapObstacleContactProvider
        {
            public float FloorHeight => float.NegativeInfinity;
            public void CopyContacts(List<ObstacleContact> destination) => destination.Clear();
        }

        private sealed class NoProduction : IProductionAccess
        {
            public bool CanProduce => false;
            public bool HasHostBase => false;
            public PlayerId ProductionHost { get; }

            public NoProduction(PlayerId host)
            {
                ProductionHost = host;
            }

            public bool TryGetProductionBase(out IEntity productionBase)
            {
                productionBase = null;
                return false;
            }
        }

        private sealed class SkirmishGame : IGameModelObserver
        {
            public GameMode GameMode => GameMode.Skirmish;
            public PlanetType PlanetType => default;
            public MapSize MapSize => default;
            public IReadOnlyList<PlayerSlot> Players => Array.Empty<PlayerSlot>();
            public BattleVictoryCondition VictoryCondition => BattleVictoryCondition.DestroyEnemyFleet;
            public float StartingMoney => 0f;
        }

        private sealed class CountingOrders : IUnitOrderService
        {
            public event Action<UnitOrder> OrderIssued { add { } remove { } }
            public void IssueMove(IReadOnlyList<IEntity> receivers, Vector3 point, MovePace pace = MovePace.Formation) { }
            public void IssueMove(IReadOnlyList<IEntity> receivers, IReadOnlyList<Vector3> destinations) { }
            public void IssueAttack(IReadOnlyList<IEntity> receivers, IEntity target, MovePace pace = MovePace.Formation) { }
            public void IssueAttack(IReadOnlyList<IEntity> receivers, IEntity target, IReadOnlyList<Vector3> offsets) { }
            public void IssueHardPointAttack(IReadOnlyList<IEntity> receivers, IEntity target, int hardPointId,
                MovePace pace = MovePace.Formation) { }
            public void IssueAttackMove(IReadOnlyList<IEntity> receivers, Vector3 point, MovePace pace = MovePace.Formation) { }
            public void IssueAttackMove(IReadOnlyList<IEntity> receivers, IReadOnlyList<Vector3> destinations) { }
            public void IssueStop(IReadOnlyList<IEntity> receivers) { }
            public void IssueGuard(IReadOnlyList<IEntity> receivers, IEntity friendly) { }
            public void IssueGuard(IReadOnlyList<IEntity> receivers, IEntity friendly, IReadOnlyList<Vector3> offsets) { }
            public void IssueWaypointMove(IReadOnlyList<IEntity> receivers, IReadOnlyList<Vector3> waypoints) { }
            public void IssueHunt(IReadOnlyList<IEntity> receivers) { }
            public void IssueRetreat(IReadOnlyList<IEntity> receivers) { }
            public void IssueRetreat(IReadOnlyList<IEntity> receivers, Vector3 point) { }
        }
    }
}
