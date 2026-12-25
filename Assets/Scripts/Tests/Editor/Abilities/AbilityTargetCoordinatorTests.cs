using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Combat;
using System;
using System.Collections.Generic;
using System.Reflection;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>
    /// One coordinator picks automatic ability targets for every ship: a target the player chose wins, a tractor
    /// beam target takes one beam, and a ship takes only the lasers its remaining health needs.
    /// </summary>
    [Category("Abilities")]
    public sealed class AbilityTargetCoordinatorTests
    {
        private const float RANGE = 100f;
        private const float LASER_DAMAGE = 100f;
        private const float HEALTHY = 1000000f;
        private const float NEARLY_DEAD = 1f;
        private static readonly BindingFlags FLAGS = BindingFlags.Instance | BindingFlags.NonPublic;
        private readonly List<GameObject> _views = new List<GameObject>();
        private ShipAbilityCatalog _catalog;
        private EntityLocator _entities;
        private ShipAbilityService _service;
        private AutoPowerCombatSnapshot _combat;
        private AbilityTargetCoordinator _targets;
        private long _nextId = 1;

        [SetUp]
        public void SetUp()
        {
            _catalog = ScriptableObject.CreateInstance<ShipAbilityCatalog>();
            _entities = new EntityLocator();
            PlayerRoster roster = TestPlayers.CreateDuel();
            _service = new ShipAbilityService(new BeamFactory(), roster, new VisionService(roster, false, () => 0f));
            var clock = new BattleClock(new SkirmishStateModel());
            _combat = new AutoPowerCombatSnapshot(_entities, roster, _service, null, null, _catalog, clock);
            _targets = new AbilityTargetCoordinator(_entities, _service, _combat, _catalog, clock);
        }

        [TearDown]
        public void TearDown()
        {
            _service.Clear();
            _targets.LateDispose();
            foreach (GameObject view in _views) UnityEngine.Object.DestroyImmediate(view);
            _views.Clear();
            UnityEngine.Object.DestroyImmediate(_catalog);
        }

        [Test]
        public void TractorBeam_OneTarget_TakesOneBeam()
        {
            FakeCaster first = AddTractorCaster();
            FakeCaster second = AddTractorCaster();
            IEntity frigate = AddShip(ShipClass.Frigate, RANGE * 0.2f);

            Assert.That(FindTarget(first), Is.SameAs(frigate));
            Assert.That(FindTarget(second), Is.Null);
            Assert.That(FindTarget(first), Is.SameAs(frigate), "A caster keeps its own reserved target.");
        }

        [Test]
        public void TractorBeam_TwoTargets_GetOneBeamEach()
        {
            FakeCaster first = AddTractorCaster();
            FakeCaster second = AddTractorCaster();
            IEntity near = AddShip(ShipClass.Frigate, RANGE * 0.2f);
            IEntity far = AddShip(ShipClass.Frigate, RANGE * 0.5f);

            Assert.That(FindTarget(first), Is.SameAs(near));
            Assert.That(FindTarget(second), Is.SameAs(far));
        }

        [Test]
        public void TractorBeam_AttackOrderTargetInRange_IgnoresTheLimit()
        {
            FakeCaster first = AddTractorCaster();
            FakeCaster second = AddTractorCaster();
            IEntity frigate = AddShip(ShipClass.Frigate, RANGE * 0.2f);
            second.AttackTarget = frigate;

            Assert.That(FindTarget(first), Is.SameAs(frigate));
            Assert.That(FindTarget(second), Is.SameAs(frigate));
        }

        [Test]
        public void TractorBeam_AttackOrderTargetOutOfRange_PicksAnotherTargetAtOnce()
        {
            FakeCaster caster = AddTractorCaster();
            IEntity near = AddShip(ShipClass.Frigate, RANGE * 0.2f);
            caster.AttackTarget = AddShip(ShipClass.Frigate, RANGE * 1.5f);

            Assert.That(FindTarget(caster), Is.SameAs(near));
        }

        // Battle 2026-12-01 19:07: automatic Assault sent a Heavy Dreadnought after Coyote bombers.
        [TestCase(true)]
        [TestCase(false)]
        public void OnlySquadronsInRange_OnlyAnEscortCasterOpensOnThem(bool picksStrikecraft)
        {
            FakeCaster caster = AddCaster(new AssaultSettings(), TestAbilities.ASSAULT);
            caster.PicksStrikecraft = picksStrikecraft;
            IEntity fighters = AddShip(ShipClass.Fighter, RANGE * 0.2f);

            Assert.That(FindTarget(caster), Is.SameAs(picksStrikecraft ? fighters : null));
        }

        [Test]
        public void RemovedCaster_FreesItsTarget()
        {
            FakeCaster first = AddTractorCaster();
            FakeCaster second = AddTractorCaster();
            IEntity frigate = AddShip(ShipClass.Frigate, RANGE * 0.2f);
            FindTarget(first);

            _entities.RemoveEntity(first.Entity);

            Assert.That(FindTarget(second), Is.SameAs(frigate));
        }

        [Test]
        public void Laser_NearlyDeadShip_TakesOneBeam()
        {
            FakeCaster first = AddLaserCaster();
            FakeCaster second = AddLaserCaster();
            IEntity capital = AddShip(ShipClass.Capital, RANGE * 0.2f, NEARLY_DEAD);

            Assert.That(FindTarget(first), Is.SameAs(capital));
            Assert.That(FindTarget(second), Is.Null);
        }

        [Test]
        public void Laser_HealthyShip_TakesEveryBeam()
        {
            FakeCaster first = AddLaserCaster();
            FakeCaster second = AddLaserCaster();
            IEntity capital = AddShip(ShipClass.Capital, RANGE * 0.2f, HEALTHY);

            Assert.That(FindTarget(first), Is.SameAs(capital));
            Assert.That(FindTarget(second), Is.SameAs(capital));
        }

        [Test]
        public void Laser_Station_TakesEveryBeamWhateverItsHealth()
        {
            FakeCaster first = AddLaserCaster();
            FakeCaster second = AddLaserCaster();
            IEntity station = AddStation(RANGE * 0.2f, NEARLY_DEAD);

            Assert.That(FindTarget(first), Is.SameAs(station));
            Assert.That(FindTarget(second), Is.SameAs(station));
        }

        // An automatic Xyston superlaser opened on nearly dead Dreadnoughts while healthy ships stood in range.
        [Test]
        public void Laser_NearlyDeadHighRankShip_LosesToAHealthyLowerRankShip()
        {
            FakeCaster caster = AddLaserCaster();
            AddShip(ShipClass.Dreadnought, RANGE * 0.2f, NEARLY_DEAD);
            IEntity capital = AddShip(ShipClass.Capital, RANGE * 0.5f, HEALTHY);

            Assert.That(FindTarget(caster), Is.SameAs(capital));
        }

        [Test]
        public void Laser_ShipLeftWithLittleAfterAnotherBeam_SecondBeamPicksAnotherShip()
        {
            FakeCaster first = AddLaserCaster();
            FakeCaster second = AddLaserCaster();
            var estimate = (IShipAbilityDamageEstimate)first.Slots[0].Definition.Settings;
            IEntity probe = AddShip(ShipClass.Capital, RANGE * 3f);
            // One beam lands fully; what is left for the second is below its minimum share.
            float beam = estimate.EstimateDamage(probe);
            IEntity weakened = AddShip(ShipClass.Capital, RANGE * 0.2f,
                beam * (1f + ShipAbilityOverkill.MIN_DAMAGE_SHARE * 0.5f));
            IEntity healthy = AddShip(ShipClass.Capital, RANGE * 0.5f, HEALTHY);

            Assert.That(FindTarget(first), Is.SameAs(weakened));
            Assert.That(FindTarget(second), Is.SameAs(healthy));
        }

        [Test]
        public void Laser_AttackOrderOnNearlyDeadShip_PicksAHealthyShipInstead()
        {
            FakeCaster caster = AddLaserCaster();
            caster.AttackTarget = AddShip(ShipClass.Dreadnought, RANGE * 0.2f, NEARLY_DEAD);
            IEntity capital = AddShip(ShipClass.Capital, RANGE * 0.5f, HEALTHY);

            Assert.That(FindTarget(caster), Is.SameAs(capital));
        }

        [Test]
        public void Laser_AttackOrderOnHealthyShip_StillWins()
        {
            FakeCaster caster = AddLaserCaster();
            IEntity capital = AddShip(ShipClass.Capital, RANGE * 0.5f, HEALTHY);
            AddShip(ShipClass.Dreadnought, RANGE * 0.2f, HEALTHY);
            caster.AttackTarget = capital;

            Assert.That(FindTarget(caster), Is.SameAs(capital));
        }

        [Test]
        public void Laser_RunningBeamHoldsTheTargetUntilItEnds()
        {
            FakeCaster first = AddLaserCaster();
            FakeCaster second = AddLaserCaster();
            IEntity capital = AddShip(ShipClass.Capital, RANGE * 0.2f, NEARLY_DEAD);
            ShipAbilitySlot slot = first.Slots[0];

            Assert.That(_service.TryActivate(first, slot.Id, capital), Is.True);
            Assert.That(FindTarget(second), Is.Null, "A manual or automatic beam in flight covers the ship.");

            _service.Advance(slot.Definition.Duration);
            Assert.That(slot.State, Is.EqualTo(ShipAbilityState.Recovering));
            Assert.That(FindTarget(second), Is.SameAs(capital));
        }

        [Test]
        public void OpenTargetPick_BlocksTheAutomaticStartUntilItCloses()
        {
            FakeCaster caster = AddLaserCaster();
            IEntity capital = AddShip(ShipClass.Capital, RANGE * 0.2f, HEALTHY);

            _service.Press(new[] { caster.Entity }, caster.Slots[0].Id);
            Assert.That(_service.IsWaitingForTarget, Is.True);
            Assert.That(FindTarget(caster), Is.Null);

            _service.CancelTargeting();
            Assert.That(FindTarget(caster), Is.SameAs(capital));
        }

        [Test]
        public void CastOrder_BlocksTheAutomaticStart()
        {
            FakeCaster caster = AddLaserCaster();
            AddShip(ShipClass.Capital, RANGE * 0.2f, HEALTHY);
            caster.CurrentOrder = UnitOrderType.UseAbility;

            Assert.That(FindTarget(caster), Is.Null);
        }

        private IEntity FindTarget(FakeCaster caster)
        {
            _combat.Capture();
            return _targets.FindTarget(caster, caster.Slots[0]);
        }

        private FakeCaster AddTractorCaster() => AddCaster(new TractorBeamSettings(), TestAbilities.TRACTOR_BEAM);

        private FakeCaster AddLaserCaster()
        {
            var settings = new SuperlaserSettings();
            typeof(SuperlaserSettings).GetField("damage", FLAGS).SetValue(settings, LASER_DAMAGE);
            return AddCaster(settings, TestAbilities.XYSTON_SUPERLASER);
        }

        private FakeCaster AddCaster(ShipAbilitySettings settings, ShipAbilityId id)
        {
            var definition = new ShipAbilityDefinition();
            Type type = typeof(ShipAbilityDefinition);
            type.GetField("settings", FLAGS).SetValue(definition, settings);
            type.GetField("requiresEnemyTarget", FLAGS).SetValue(definition, true);
            type.GetField("range", FLAGS).SetValue(definition, RANGE);
            type.GetField("duration", FLAGS).SetValue(definition, 5f);
            type.GetField("recoveryDelay", FLAGS).SetValue(definition, 5f);
            var caster = new FakeCaster(_nextId++, definition, id, CreateView(0f));
            _entities.AddEntity(caster.Entity);
            return caster;
        }

        private IEntity AddShip(ShipClass shipClass, float distance, float hull = HEALTHY)
        {
            var entity = new FakeEntity(_nextId++, TestPlayers.Human, new FakeHealth(CreateView(distance), shipClass, hull),
                new UnitTypeFacade(UnitTypeId.Ship(TestUnits.CORELLIAN_CORVETTE)));
            _entities.AddEntity(entity);
            return entity;
        }

        private IEntity AddStation(float distance, float hull)
        {
            var entity = new FakeEntity(_nextId++, TestPlayers.Human,
                new FakeHealth(CreateView(distance), ShipClass.Structure, hull), new PlayerBaseFacade());
            _entities.AddEntity(entity);
            return entity;
        }

        private Transform CreateView(float distance)
        {
            var view = new GameObject("Ability target");
            view.transform.position = Vector3.right * distance;
            _views.Add(view);
            return view.transform;
        }

        private sealed class BeamFactory : IShipAbilityFactory
        {
            public IShipAbility Create(ShipAbilityDefinition definition) => new Beam();
        }

        private sealed class Beam : IShipAbility, ITargetedShipAbility
        {
            public IEntity Target { get; private set; }

            public void Start(IAbilityCasterFacade caster, ShipAbilityDefinition definition, IEntity target) =>
                Target = target;
        }

        private sealed class FakeCaster : IAbilityCasterFacade, IUnitOrderObserverFacade
        {
            private IEntity _attackTarget;

            public IReadOnlyList<ShipAbilitySlot> Slots { get; }
            public CombatModifiers Modifiers { get; } = new CombatModifiers();
            public Vector3 WorldPosition => Vector3.zero;
            public IEntity Entity { get; }
            public IHealthModelObserver Health { get; }
            public float RadarRange => RANGE * 2f;
            public bool PicksStrikecraft { get; set; } = true;
            public UnitOrderType CurrentOrder { get; set; }

            public IEntity AttackTarget
            {
                get => _attackTarget;
                set
                {
                    _attackTarget = value;
                    CurrentOrder = UnitOrderType.Attack;
                }
            }

            public FakeCaster(long id, ShipAbilityDefinition definition, ShipAbilityId abilityId, Transform transform)
            {
                var health = new FakeHealth(transform, ShipClass.Dreadnought, HEALTHY);
                Health = health;
                Entity = new FakeEntity(id, TestPlayers.Enemy, health, this);
                Slots = new[] { new ShipAbilitySlot(this, definition, abilityId) };
            }
        }

        private sealed class FakeEntity : IEntity
        {
            private readonly IEntityFacade[] _facades;

            public long Id { get; }
            public IEntityStatus Status { get; }
            public PlayerId Owner { get; }

            public FakeEntity(long id, PlayerId owner, FakeHealth health, params IEntityFacade[] facades)
            {
                Id = id;
                Owner = owner;
                Status = health;
                _facades = new IEntityFacade[facades.Length + 1];
                _facades[0] = health;
                facades.CopyTo(_facades, 1);
            }

            public TFacade GetFacade<TFacade>() where TFacade : IEntityFacade
            { if (EmpireAtWar.Tests.Editor.TestHealthFacade.TryGet(Status, out TFacade healthFacade)) return healthFacade;

                TryGetFacade(out TFacade facade);
                return facade;
            }

            public bool TryGetFacade<TFacade>(out TFacade facade) where TFacade : IEntityFacade
            { if (EmpireAtWar.Tests.Editor.TestHealthFacade.TryGet(Status, out facade)) return true;

                foreach (IEntityFacade candidate in _facades)
                    if (candidate is TFacade matching)
                    {
                        facade = matching;
                        return true;
                    }
                facade = default;
                return false;
            }
        }

        private sealed class FakeHealth : IHealthModelObserver, IEntityTransformFacade, INavigationFootprintFacade,
            ICombatModifiersFacade
        {
            public event Action OnDestroy { add { } remove { } }
            public event Action OnValueChanged { add { } remove { } }

            public IReadOnlyList<IReadOnlyHardPointModel> HardPointModels => Array.Empty<IReadOnlyHardPointModel>();
            public float Hull { get; }
            public ShipClass ShipClass { get; }
            public float NavigationRadius => 0f;
            public bool HasLiveHardPoints => true;
            public float HullPercentage => 1f;
            public float Shields => 0f;
            public float ShieldPercentage => 0f;
            public bool IsDestroyed => false;
            public bool IsLostShieldGenerator => false;
            public bool HasUnits => true;
            public PlayerId Owner => TestPlayers.Human;
            public Transform Transform { get; }
            public bool HasShields => false;
            public CombatModifiers Modifiers { get; } = new CombatModifiers();

            public FakeHealth(Transform transform, ShipClass shipClass, float hull)
            {
                Transform = transform;
                ShipClass = shipClass;
                Hull = hull;
            }

            public IHardPointTarget[] GetShipUnits(HardPointType hardPointType) => Array.Empty<IHardPointTarget>();
        }
    }
}
