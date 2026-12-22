using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Platform.Assets;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using GameEntity = EmpireAtWar.Battle.Entities.IEntity;

namespace EmpireAtWar.Tests.Editor
{
    // 2026-11-28: retreats went to the nearest held zone in a straight line, through the center and the zones the enemy
    // held. FindWithdrawPoint now skips a point whose route passes through hostile ground (IsRouteThrough).
    [Category("EnemyAi")]
    public sealed class WithdrawRouteTests
    {
        private static readonly Vector3 CENTER = Vector3.zero;
        private const float RADIUS = 500f;

        [Test]
        public void RouteAcrossTheCircle_IsThrough()
        {
            Assert.That(EnemyWithdrawRoute.IsRouteThrough(new Vector3(0f, 0f, -2400f),
                new Vector3(200f, 0f, 2400f), CENTER, RADIUS), Is.True);
        }

        [Test]
        public void RoutePastTheCircle_IsNotThrough()
        {
            Assert.That(EnemyWithdrawRoute.IsRouteThrough(new Vector3(-2000f, 0f, -1500f),
                new Vector3(-2000f, 0f, 1500f), CENTER, RADIUS), Is.False);
        }

        [Test]
        public void RouteEndingBeforeTheCircle_IsNotThrough()
        {
            Assert.That(EnemyWithdrawRoute.IsRouteThrough(new Vector3(0f, 0f, -2400f),
                new Vector3(0f, 0f, -RADIUS * 2f), CENTER, RADIUS), Is.False);
        }

        [Test]
        public void RouteLeavingTheCircleItStartsIn_IsNotThrough()
        {
            Assert.That(EnemyWithdrawRoute.IsRouteThrough(new Vector3(100f, 0f, 0f),
                new Vector3(0f, 0f, 2400f), CENTER, RADIUS), Is.False, "The group is leaving the ground it fights on.");
        }

        [Test]
        public void HeightIsIgnored()
        {
            Assert.That(EnemyWithdrawRoute.IsRouteThrough(new Vector3(0f, 900f, -2400f),
                new Vector3(0f, -900f, 2400f), CENTER, RADIUS), Is.True);
        }

        // Battle 20261222_182615: only a force twice as strong blocked a retreat, so groups flew past fleets they could
        // not beat.
        [Test]
        public void EqualForceOnTheRoute_CutsItOff()
        {
            Scene scene = CreateScene(HOME);
            scene.Report(BLOCKER, Vector3.right * 1500f, 0f);

            Assert.That(scene.Route.IsCutOff(Vector3.zero, EAST), Is.True, "An even fight is not a way out.");
            Assert.That(scene.Route.LastRouteCheck.BlockerShips, Is.EqualTo(1));

            scene.AddOwnStrength(2);
            Assert.That(scene.Route.IsCutOff(Vector3.zero, EAST), Is.False, "A clearly stronger group breaks through.");
        }

        [TestCase(0f, 600f)]
        [TestCase(-1500f, 0f)]
        public void ForceBesideOrBehindTheGroup_DoesNotCutItOff(float x, float z)
        {
            Scene scene = CreateScene(HOME);
            scene.Report(BLOCKER, new Vector3(x, 0f, z), 0f);

            Assert.That(scene.Route.IsCutOff(Vector3.zero, EAST), Is.False);
            Assert.That(scene.Route.LastRouteCheck.BlockerShips, Is.Zero);
        }

        [Test]
        public void HostileBlocksTheRouteItsWeaponsReach()
        {
            const float OFFSET = EnemyWithdrawRoute.MIN_BLOCK_REACH + 300f;
            Scene scene = CreateScene(HOME);
            StubEntity hostile = scene.Report(BLOCKER, new Vector3(1500f, 0f, OFFSET), 0f);

            hostile.WeaponRange = OFFSET - 100f;
            Assert.That(scene.Route.IsCutOff(Vector3.zero, EAST), Is.False, "Its guns do not reach the route.");

            hostile.WeaponRange = OFFSET + 100f;
            Assert.That(scene.Route.IsCutOff(Vector3.zero, EAST), Is.True);
            Assert.That(scene.Route.LastRouteCheck.Reach, Is.EqualTo(hostile.WeaponRange));
        }

        // Home is nearer than the north zone, but once a way is cut off the held zones come before it.
        [Test]
        public void CutOffCandidate_FallsThroughToTheNextZoneThenHome()
        {
            Scene scene = CreateScene(HOME);
            Assert.That(scene.Find(), Is.EqualTo(EAST), "The cheapest point while every way is open.");

            scene.Report(BLOCKER, Vector3.right * 1500f, 0f);
            Assert.That(scene.Find(), Is.EqualTo(NORTH));
            Assert.That(scene.Route.LastWithdrawBlock, Is.EqualTo(EnemyWithdrawBlock.None));

            scene.Report(BLOCKER + 1, Vector3.forward * 1500f, 0f);
            Assert.That(scene.Find(), Is.EqualTo(HOME));

            scene.Report(BLOCKER + 2, Vector3.back * 1500f, 0f);
            Assert.That(scene.Find(), Is.Null, "No open way: the group stands and fights.");
            Assert.That(scene.Route.LastWithdrawBlock, Is.EqualTo(EnemyWithdrawBlock.CutOff));
        }

        [Test]
        public void KeptPoint_IsDroppedWhenAFleetMovesOntoItsRouteAndHeldBackUntilTheHoldEnds()
        {
            const float DROPPED_AT = 1f;
            Scene scene = CreateScene(HOME);
            Assert.That(scene.Route.KeepsRetreatPoint(Vector3.zero, EAST, 0f), Is.True, "The way is open.");

            scene.Report(BLOCKER, Vector3.right * 1500f, DROPPED_AT);
            Assert.That(scene.Route.KeepsRetreatPoint(Vector3.zero, EAST, DROPPED_AT), Is.False);

            scene.Forget(BLOCKER, DROPPED_AT + 1f);
            Assert.That(scene.Find(), Is.EqualTo(NORTH), "Inside the hold the dropped point is not picked again.");

            scene.Report(BLOCKER + 1, Vector3.forward * 1500f, DROPPED_AT + 2f);
            Assert.That(scene.Route.KeepsRetreatPoint(Vector3.zero, NORTH, DROPPED_AT + 2f), Is.True,
                "Inside the hold the replacement stands.");

            const float HOLD_END = DROPPED_AT + EnemyWithdrawRoute.CUT_OFF_HOLD_SECONDS;
            scene.SetTime(HOLD_END);
            Assert.That(scene.Route.KeepsRetreatPoint(Vector3.zero, NORTH, HOLD_END), Is.False);
            Assert.That(scene.Find(), Is.EqualTo(EAST), "After the hold the first point is offered again.");
        }

        private const long BLOCKER = 10;
        private static readonly Vector3 EAST = Vector3.right * 3000f;
        private static readonly Vector3 NORTH = Vector3.forward * 4000f;
        private static readonly Vector3 HOME = Vector3.back * 3500f;

        private readonly List<GameObject> _views = new List<GameObject>();
        private BattleClock _clock;

        [SetUp]
        public void SetUp() => _clock = new BattleClock(new SkirmishStateModel());

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject view in _views)
            {
                UnityEngine.Object.DestroyImmediate(view);
            }

            _views.Clear();
            _clock.Restore(0f);
        }

        private Scene CreateScene(Vector3 home) => new Scene(home, _views, _clock);

        /// <summary>
        /// One own ship at the origin in a local fight, two held zones (<see cref="EAST"/>, <see cref="NORTH"/>) and hostile
        /// ships of the same type, so one hostile is an equal force whatever the shipped balance is.
        /// </summary>
        private sealed class Scene
        {
            private static readonly UnitTypeId SHIP = UnitTypeId.Ship(ShipType.Venator);

            private readonly EnemyStrategicContextBuilder _builder;
            private readonly EntityLocator _locator = new EntityLocator();
            private readonly HostileIntelModel _intel;
            private readonly TeamAiPicture _picture;
            private readonly UnitCombatProfile _profile;
            private readonly Vector3 _home;
            private readonly List<GameObject> _views;
            private readonly BattleClock _clock;

            public Scene(Vector3 home, List<GameObject> views, BattleClock clock)
            {
                _home = home;
                _views = views;
                _clock = clock;
                PlayerRoster roster = TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard);
                PlayerSlot owner = roster.Get(TestPlayers.Enemy);
                var catalog = new UnitCombatProfileCatalog(new ProjectAssets(),
                    AssetDatabase.LoadAssetAtPath<ShipsData>("Assets/Settings/Data/Ship/Shared/ShipsData.asset"),
                    AssetDatabase.LoadAssetAtPath<WeaponsData>("Assets/Settings/Data/Models/Weapon/WeaponsData.asset"),
                    AssetDatabase.LoadAssetAtPath<DamageMatrixData>(
                        "Assets/Settings/Data/Models/Weapon/DamageMatrixData.asset"));
                _profile = catalog.Get(SHIP);
                var world = new AiWorldSnapshot(_locator);
                var intel = new TeamIntelRegistry();
                var zones = new ZoneSource(roster, owner.Id, EAST, NORTH);
                var pictures = new TeamAiPictureRegistry(intel, roster, zones, catalog, world);
                _builder = new EnemyStrategicContextBuilder(null, null, Array.Empty<IEnemyCaptureObjectiveSource>(),
                    _locator, null, roster, new ForceCompositionBuilder(_locator, catalog, world), intel,
                    new VisionService(roster, false, () => 0f), owner, null, new TestHazards(), zones, null,
                    new EnemyStationPressureTracker(), null, world, pictures, new EnemyFactionModel(null, null),
                    new PlayerRegistry(), new TestMap());
                _intel = intel.Get(owner.Team);
                _picture = pictures.GetOrCreate(owner);
                _builder.Group.OwnShips.Add(new StubShip(1, owner.Id));
                _builder.Group.LocalThreatForce.AddNew(_profile, false);
                AddOwnStrength(1);
                SetTime(0f);
            }

            public EnemyRouteSafety Route => _builder.RouteSafety;

            public Vector3? Find() => Route.FindWithdrawPoint(Vector3.zero, _home);

            public void AddOwnStrength(int ships)
            {
                for (int i = 0; i < ships; i++)
                {
                    _builder.Group.OwnForce.AddNew(_profile, false);
                }
            }

            /// <summary>A new hostile ship at <paramref name="position"/>, known to the team from <paramref name="now"/>.</summary>
            public StubEntity Report(long id, Vector3 position, float now)
            {
                var view = new GameObject("Route hostile " + id);
                _views.Add(view);
                view.transform.position = position;
                var hostile = new StubEntity(id, new StubHealth(_profile), view.transform);
                _locator.AddEntity(hostile);
                _intel.Report(new HostileSighting(id, SHIP, hostile.Owner, new FormationPoint(position.x, position.z),
                    _profile.Hull, _profile.Shields, 1f, now));
                SetTime(now);
                return hostile;
            }

            public void Forget(long id, float now)
            {
                _intel.Forget(id);
                SetTime(now);
            }

            public void SetTime(float now)
            {
                _clock.Restore(now);
                _picture.Refresh(now);
            }
        }

        /// <summary>Loads shipped data by GUID or by asset name.</summary>
        private sealed class ProjectAssets : IAssetService
        {
            public TSource Load<TSource>(string key) where TSource : UnityEngine.Object
            {
                string path = AssetDatabase.GUIDToAssetPath(key);
                if (string.IsNullOrEmpty(path))
                {
                    path = AssetDatabase.FindAssets($"{key} t:{typeof(TSource).Name}").Select(AssetDatabase.GUIDToAssetPath)
                        .Single(candidate => Path.GetFileNameWithoutExtension(candidate) == key);
                }

                return AssetDatabase.LoadAssetAtPath<TSource>(path);
            }

            public TComponent LoadComponent<TComponent>(string key) where TComponent : Component =>
                throw new NotSupportedException(key);
        }

        private sealed class StubEntity : GameEntity, IEntityTransformFacade, IUnitTypeFacade, IUnitCombatObserverFacade
        {
            public long Id { get; }
            public IEntityStatus Status { get; }
            public PlayerId Owner => TestPlayers.Human;
            public Transform Transform { get; }
            public UnitTypeId UnitTypeId => UnitTypeId.Ship(ShipType.Venator);
            public float WeaponRange { get; set; }
            public float RadarRange => WeaponRange;
            public GameEntity Target => null;

            public StubEntity(long id, IEntityStatus status, Transform transform)
            {
                Id = id;
                Status = status;
                Transform = transform;
            }

            public bool IsAttacking(GameEntity target) => false;

            public bool TryGetFacade<TFacade>(out TFacade facade) where TFacade : IEntityFacade
            {
                if (TestHealthFacade.TryGet(Status, out facade))
                {
                    return true;
                }

                facade = this is TFacade self ? self : default;
                return this is TFacade;
            }

            public TFacade GetFacade<TFacade>() where TFacade : IEntityFacade =>
                TryGetFacade(out TFacade facade) ? facade : throw new InvalidOperationException(typeof(TFacade).Name);
        }

        private sealed class StubHealth : IHealthModelObserver
        {
            private readonly UnitCombatProfile _profile;

            public event Action OnDestroy { add { } remove { } }
            public event Action OnValueChanged { add { } remove { } }
            public ShipClass ShipClass => _profile.ShipClass;
            public IReadOnlyList<IReadOnlyHardPointModel> HardPointModels => Array.Empty<IReadOnlyHardPointModel>();
            public float Hull => _profile.Hull;
            public float HullPercentage => 1f;
            public float Shields => _profile.Shields;
            public float ShieldPercentage => 1f;
            public bool IsDestroyed => false;
            public bool IsLostShieldGenerator => false;
            public bool HasUnits => true;
            public bool HasLiveHardPoints => true;
            public bool HasShields => _profile.Shields > 0f;
            public PlayerId Owner => TestPlayers.Human;

            public StubHealth(UnitCombatProfile profile)
            {
                _profile = profile;
            }

            public IHardPointTarget[] GetShipUnits(HardPointType hardPointType) => Array.Empty<IHardPointTarget>();
        }

        private sealed class StubShip : IShipEntity
        {
            public PlayerId Owner { get; }
            public Vector3 WorldPosition => Vector3.zero;
            public float NavigationRadius => 5f;
            public float NavigationSpeed => 30f;
            public long EntityId { get; }
            public UnitOrderType CurrentOrder => UnitOrderType.None;

            public StubShip(long id, PlayerId owner)
            {
                EntityId = id;
                Owner = owner;
            }
        }

        private sealed class ZoneSource : IReinforcementZoneSource
        {
            public IReadOnlyList<ReinforcementZone> Zones { get; }
            public float SquadronCaptureWeight => 0.5f;
            public (float Friendly, float Hostile) GetTeamStrengths(ReinforcementZone zone, PlayerId owner) => default;

            public ZoneSource(PlayerRoster roster, PlayerId owner, params Vector3[] centers)
            {
                var zones = new List<ReinforcementZone>();
                foreach (Vector3 center in centers)
                {
                    zones.Add(new ReinforcementZone(new ZoneView(center), TestPlayers.CreateLocalPlayer(roster),
                        new ReinforcementZoneModel(roster, owner, 10f, 1f, true)));
                }

                Zones = zones;
            }
        }

        private sealed class ZoneView : IReinforcementZoneComponent
        {
            public Vector3 Center { get; }
            public float Radius => 10f;
            public PlayerId StartingOwner => PlayerId.None;
            public bool IsCapturable => true;
            public float CaptureDuration => 10f;

            public ZoneView(Vector3 center)
            {
                Center = center;
            }

            public void SetVisibility(bool isVisible, bool showCaptureUi) { }

            public void Render(OwnerRelation owner, OwnerRelation capturer, float captureProgress, bool isContested,
                OwnerRelation contestingFirst = OwnerRelation.Neutral, OwnerRelation contestingSecond = OwnerRelation.Neutral) { }
        }
    }
}
