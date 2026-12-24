using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Core;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Navigation")]
    public sealed class SpawnFacingServiceTests
    {
        [Test]
        public void GetRotation_FacesEveryStationTowardMapCenterOnce()
        {
            // The default size range is centered on the origin.
            CountingMapModel mapModel = new CountingMapModel(new Dictionary<PlayerId, Vector3>
            {
                { TestPlayers.Human, new Vector3(-10f, 3f, 0f) },
                { TestPlayers.Enemy, new Vector3(20f, 9f, 0f) },
            });
            SpawnFacingService service = new SpawnFacingService(mapModel, TestPlayers.CreateDuel(), new NoTeamContacts());

            Quaternion playerRotation = service.GetRotation(TestPlayers.Human);
            Quaternion opponentRotation = service.GetRotation(TestPlayers.Enemy);
            service.GetRotation(TestPlayers.Human);

            Assert.That(mapModel.PositionRequestCount, Is.EqualTo(2));
            Assert.That(
                Quaternion.Angle(playerRotation, Quaternion.LookRotation(Vector3.right)),
                Is.LessThan(0.001f));
            Assert.That(
                Quaternion.Angle(opponentRotation, Quaternion.LookRotation(Vector3.left)),
                Is.LessThan(0.001f));
        }

        [Test]
        public void GetEnemyFacing_TurnsTowardTheNearestHostileSpawnAndKeepsIt()
        {
            // The ally sits closest, so it must be skipped; Enemy is the nearest hostile spawn.
            CountingMapModel mapModel = new CountingMapModel(new Dictionary<PlayerId, Vector3>
            {
                { TestPlayers.Human, Vector3.zero },
                { TestPlayers.Ally, new Vector3(5f, 0f, 0f) },
                { TestPlayers.Enemy, new Vector3(0f, 0f, 50f) },
                { TestPlayers.SecondEnemy, new Vector3(-80f, 0f, 0f) },
            });
            SpawnFacingService service =
                new SpawnFacingService(mapModel, TestPlayers.CreateTeamGame(), new NoTeamContacts());

            Quaternion fromOrigin = service.GetEnemyFacing(TestPlayers.Human, Vector3.zero);
            int requestsAfterChoice = mapModel.PositionRequestCount;
            // Standing much closer to the second enemy must not switch the target.
            Quaternion fromWest = service.GetEnemyFacing(TestPlayers.Human, new Vector3(-60f, 4f, 50f));

            Assert.That(Quaternion.Angle(fromOrigin, Quaternion.LookRotation(Vector3.forward)), Is.LessThan(0.001f));
            Assert.That(Quaternion.Angle(fromWest, Quaternion.LookRotation(Vector3.right)), Is.LessThan(0.001f));
            Assert.That(mapModel.PositionRequestCount, Is.EqualTo(requestsAfterChoice));
        }

        [Test]
        public void GetLandingFacing_FacesTheCenterOfVisibleHostileShipsNearThePosition()
        {
            Landing landing = new Landing();
            Vector3 first = new Vector3(300f, 0f, 0f);
            Vector3 second = new Vector3(300f, 0f, 100f);
            landing.AddHostile(first, visible: true);
            landing.AddHostile(second, visible: true);
            // Visible but beyond the radius: it must not pull the center.
            landing.AddHostile(new Vector3(0f, 0f, -SpawnFacingService.LANDING_FACING_RADIUS * 2f), visible: true);

            Quaternion facing = landing.Service.GetLandingFacing(TestPlayers.Human, Vector3.zero);

            Vector3 center = (first + second) * 0.5f;
            Assert.That(Quaternion.Angle(facing, Quaternion.LookRotation(center)), Is.LessThan(0.01f));
            Assert.That(landing.Service.TryGetHostileCenter(TestPlayers.Human, Vector3.zero, out Vector3 found), Is.True);
            Assert.That(Vector3.Distance(found, center), Is.LessThan(0.01f));
        }

        [Test]
        public void GetLandingFacing_WithNoHostileNear_FacesTheEnemySpawn()
        {
            Landing landing = new Landing();

            Quaternion facing = landing.Service.GetLandingFacing(TestPlayers.Human, Vector3.zero);

            Assert.That(Quaternion.Angle(facing, Quaternion.LookRotation(Landing.ENEMY_STATION)), Is.LessThan(0.01f));
        }

        [Test]
        public void GetLandingFacing_HostileCenterOnThePosition_FacesTheEnemySpawn()
        {
            Landing landing = new Landing();
            Vector3 position = new Vector3(200f, 0f, 0f);
            landing.AddHostile(position + Vector3.up * 5f, visible: true);

            Quaternion facing = landing.Service.GetLandingFacing(TestPlayers.Human, position);

            Assert.That(landing.Service.TryGetHostileCenter(TestPlayers.Human, position, out _), Is.False);
            Assert.That(Quaternion.Angle(facing, Quaternion.LookRotation(Landing.ENEMY_STATION - position)),
                Is.LessThan(0.01f));
        }

        [Test]
        public void GetLandingFacing_IgnoresHostileShipsTheTeamCannotSee()
        {
            Landing landing = new Landing();
            landing.AddHostile(new Vector3(300f, 0f, 0f), visible: false);

            Quaternion facing = landing.Service.GetLandingFacing(TestPlayers.Human, Vector3.zero);

            Assert.That(Quaternion.Angle(facing, Quaternion.LookRotation(Landing.ENEMY_STATION)), Is.LessThan(0.01f));
        }

        [TearDown]
        public void DestroyHostiles()
        {
            foreach (GameObject hull in Landing.Hulls)
            {
                UnityEngine.Object.DestroyImmediate(hull);
            }

            Landing.Hulls.Clear();
        }

        /// <summary>A duel with fog on: the real team contacts and vision decide what the Human team sees.</summary>
        private sealed class Landing
        {
            public static readonly Vector3 ENEMY_STATION = new Vector3(0f, 0f, 1500f);
            public static readonly List<GameObject> Hulls = new List<GameObject>();

            private readonly EntityLocator _entities = new EntityLocator();
            private readonly VisionService _vision;
            private long _nextId = 1;

            public SpawnFacingService Service { get; }

            public Landing()
            {
                PlayerRoster roster = TestPlayers.CreateDuel();
                _vision = new VisionService(roster, true, () => 0f);
                TeamContactService contacts = new TeamContactService(_entities, _vision, roster,
                    new BattleClock(new SkirmishStateModel()));
                CountingMapModel mapModel = new CountingMapModel(new Dictionary<PlayerId, Vector3>
                {
                    { TestPlayers.Human, new Vector3(0f, 0f, -1500f) },
                    { TestPlayers.Enemy, ENEMY_STATION },
                });
                Service = new SpawnFacingService(mapModel, roster, contacts);
            }

            public void AddHostile(Vector3 position, bool visible)
            {
                GameObject hull = new GameObject("HostileShip");
                Hulls.Add(hull);
                hull.transform.position = position;
                HostileShip ship = new HostileShip(_nextId++, hull.transform);
                _entities.AddEntity(ship);
                if (visible)
                {
                    _vision.Reveal(TestPlayers.Human, ship.Id, 100f);
                }
            }
        }

        private sealed class HostileShip : IEntity, IEntityStatus, IVisionFootprintFacade, IEntityTransformFacade,
            IUnitTypeFacade
        {
            public HostileShip(long id, Transform transform)
            {
                Id = id;
                Transform = transform;
            }

            public event Action OnDestroy
            {
                add { }
                remove { }
            }

            public long Id { get; }
            public IEntityStatus Status => this;
            public PlayerId Owner => TestPlayers.Enemy;
            public bool IsDestroyed => false;
            public bool HasUnits => true;
            public ShipClass ShipClass => default;
            public long EntityId => Id;
            public IReadOnlyList<Vector2> WorldHull => Array.Empty<Vector2>();
            public Rect WorldBounds => default;
            public Transform Transform { get; }
            public UnitTypeId UnitTypeId => UnitTypeId.Ship(TestUnits.ARQUITENS);

            public bool TryGetFacade<TFacade>(out TFacade entityFacade) where TFacade : IEntityFacade
            {
                if (this is TFacade facade)
                {
                    entityFacade = facade;
                    return true;
                }

                entityFacade = default;
                return false;
            }

            public TFacade GetFacade<TFacade>() where TFacade : IEntityFacade =>
                TryGetFacade(out TFacade facade) ? facade : throw new KeyNotFoundException(typeof(TFacade).Name);
        }

        private sealed class CountingMapModel : IMapModelObserver
        {
            private readonly Dictionary<PlayerId, Vector3> _positions;

            public int PositionRequestCount { get; private set; }
            public Vector2Range SizeRange { get; } = new Vector2Range();

            public CountingMapModel(Dictionary<PlayerId, Vector3> positions)
            {
                _positions = positions;
            }

            public Vector3 GetStationPosition(PlayerId owner)
            {
                PositionRequestCount++;
                return _positions[owner];
            }
        }
    }
}
