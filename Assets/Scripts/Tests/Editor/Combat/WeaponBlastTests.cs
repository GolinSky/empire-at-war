using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Tests.Editor;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EmpireAtWar.Tests.Weapon
{
    [Category("Combat")]
    public sealed class WeaponBlastTests
    {
        private const float DAMAGE = 100f;
        private const float RADIUS = 50f;
        private const float FOOTPRINT = 20f;

        private readonly EntityLocator _entities = new EntityLocator();
        private readonly List<GameObject> _views = new List<GameObject>();
        private WeaponBlast _blast;

        [SetUp]
        public void SetUp() => _blast = new WeaponBlast(_entities, TestPlayers.CreateTeamGame());

        [TearDown]
        public void TearDown()
        {
            foreach (IEntity entity in new List<IEntity>(_entities.Entities)) _entities.RemoveEntity(entity);
            foreach (GameObject view in _views) Object.DestroyImmediate(view);
            _views.Clear();
        }

        [Test]
        public void Detonate_HitsOnlyTheTargetsTeamAroundTheTarget()
        {
            Unit target = AddUnit(TestPlayers.Enemy, 0f);
            Unit neighbor = AddUnit(TestPlayers.Enemy, RADIUS);
            Unit neighborAlly = AddUnit(TestPlayers.SecondEnemy, RADIUS);
            Unit shooter = AddUnit(TestPlayers.Human, RADIUS);
            Unit shooterAlly = AddUnit(TestPlayers.Ally, RADIUS);
            Unit squadron = AddUnit(TestPlayers.Enemy, RADIUS, ShipClass.Bomber);

            Detonate(target);

            Assert.That(neighbor.Hits, Is.EqualTo(new[] { (DAMAGE, TestDamageTypes.PLASMA_CANNON, 0) }));
            Assert.That(neighborAlly.Hits.Count, Is.EqualTo(1));
            Assert.That(target.Hits, Is.Empty);
            Assert.That(shooter.Hits, Is.Empty);
            Assert.That(shooterAlly.Hits, Is.Empty);
            Assert.That(squadron.Hits, Is.Empty);
        }

        [Test]
        public void Detonate_ReachesToTheHullEdge()
        {
            Unit target = AddUnit(TestPlayers.Enemy, 0f);
            Unit touching = AddUnit(TestPlayers.Enemy, RADIUS + FOOTPRINT * 0.9f);
            Unit clear = AddUnit(TestPlayers.Enemy, RADIUS + FOOTPRINT * 1.1f);

            Detonate(target);

            Assert.That(touching.Hits.Count, Is.EqualTo(1));
            Assert.That(clear.Hits, Is.Empty);
        }

        [Test]
        public void Detonate_HitsTheNearestLiveHardPoint()
        {
            Unit target = AddUnit(TestPlayers.Enemy, 0f);
            Unit victim = AddUnit(TestPlayers.Enemy, RADIUS);
            victim.HardPoints = new IHardPointTarget[]
            {
                new Point(0, RADIUS + 10f, false), new Point(1, RADIUS - 5f, false), new Point(2, RADIUS - 10f, true)
            };

            Detonate(target);

            Assert.That(victim.Hits, Is.EqualTo(new[] { (DAMAGE, TestDamageTypes.PLASMA_CANNON, 1) }));
        }

        private void Detonate(Unit target) =>
            _blast.Detonate(target.Entity, Vector3.zero, DAMAGE, TestDamageTypes.PLASMA_CANNON, RADIUS);

        private Unit AddUnit(PlayerId owner, float distance, ShipClass shipClass = ShipClass.Capital)
        {
            GameObject view = new GameObject("Blast victim");
            view.transform.position = Vector3.right * distance;
            _views.Add(view);
            Unit unit = new Unit(view.transform, owner, shipClass);
            unit.Entity = new Entity(unit, _entities, new IEntityFacade[] { unit, new HealthObserverFacade(unit) }, owner,
                _entities.Entities.Count + 1, Array.Empty<IPooledEntityEvents>());
            _entities.AddEntity(unit.Entity);
            return unit;
        }

        private sealed class Unit : IHealthModelObserver, IDamageableFacade, IEntityTransformFacade, INavigationFootprintFacade
        {
            public Unit(Transform transform, PlayerId owner, ShipClass shipClass)
            {
                Transform = transform;
                Owner = owner;
                ShipClass = shipClass;
                HardPoints = new IHardPointTarget[] { new Point(0, transform.position.x, false) };
            }

            public event Action OnDestroy { add { } remove { } }
            public event Action OnValueChanged { add { } remove { } }

            public List<(float, DamageType, int)> Hits { get; } = new List<(float, DamageType, int)>();
            public IEntity Entity { get; set; }
            public IHardPointTarget[] HardPoints { get; set; }
            public Transform Transform { get; }
            public float NavigationRadius => FOOTPRINT;
            public PlayerId Owner { get; }
            public ShipClass ShipClass { get; }
            public bool IsDestroyed => false;
            public bool HasUnits => true;
            public bool HasLiveHardPoints => true;
            public bool HasShields => false;
            public bool IsLostShieldGenerator => false;
            public float Shields => 0f;
            public float ShieldPercentage => 0f;
            public float Hull => 1f;
            public float HullPercentage => 1f;
            public IReadOnlyList<IReadOnlyHardPointModel> HardPointModels => Array.Empty<HardPointModel>();
            public IHardPointTarget[] GetShipUnits(HardPointType type) => HardPoints;
            public void ApplyDamage(float damage, DamageType damageType, int id) => Hits.Add((damage, damageType, id));
        }

        private sealed class Point : IHardPointTarget
        {
            public Point(int id, float distance, bool isDestroyed)
            {
                Id = id;
                Position = Vector3.right * distance;
                IsDestroyed = isDestroyed;
            }

            public event Action OnHardPointHealthChanged { add { } remove { } }
            public event Action OnDestroyed { add { } remove { } }

            public int Id { get; }
            public Vector3 Position { get; }
            public bool IsDestroyed { get; }
            public int Generation => 0;
            public HardPointType HardPointType => HardPointType.Any;
            public float HealthPercentage => IsDestroyed ? 0f : 1f;
            public Transform Transform => null;
            public Transform Pivot => null;
        }
    }
}
