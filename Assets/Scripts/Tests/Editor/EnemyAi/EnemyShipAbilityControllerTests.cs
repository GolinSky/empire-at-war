using EmpireAtWar.Battle.Navigation;
using System;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("EnemyAi")]
    public sealed class EnemyShipAbilityControllerTests
    {
        private ShipAbilityCatalog _catalog;

        [SetUp]
        public void SetUp() => _catalog = ScriptableObject.CreateInstance<ShipAbilityCatalog>();

        [TearDown]
        public void TearDown() => UnityEngine.Object.DestroyImmediate(_catalog);

        // Default definitions have no auto-power role; the test abilities carry an auto-use rule instead.
        private EnemyShipAbilityController CreateController(IEntityLocator entities, PlayerRoster roster,
            ShipAbilityService service)
        {
            var clock = new BattleClock(new SkirmishStateModel());
            var combat = new AutoPowerCombatSnapshot(entities, roster, service, null, null, _catalog, clock);
            return new EnemyShipAbilityController(entities, service, roster.Get(TestPlayers.Enemy),
                new ShipAbilityAutoUse(null), combat,
                new AbilityTargetCoordinator(entities, service, combat, _catalog, clock), _catalog,
                new NoHiddenShips());
        }

        private sealed class NoHiddenShips : IEnemyHiddenShips
        {
            public bool StaysHidden(long entityId) => false;
        }

        private static ShipAbilityDefinition CreateRuleDefinition(ShipAbilitySettings settings,
            bool requiresEnemyTarget = false)
        {
            ShipAbilityDefinition definition = new ShipAbilityDefinition();
            BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            Type type = typeof(ShipAbilityDefinition);
            type.GetField("settings", flags).SetValue(definition, settings);
            type.GetField("duration", flags).SetValue(definition, 5f);
            type.GetField("recoveryDelay", flags).SetValue(definition, 5f);
            type.GetField("requiresEnemyTarget", flags).SetValue(definition, requiresEnemyTarget);
            type.GetField("range", flags).SetValue(definition, 20f);
            return definition;
        }

        [TestCase(EnemyAiDifficulty.Easy)]
        [TestCase(EnemyAiDifficulty.UltraHard)]
        public void AutoUseRule_FiresOnTheFirstCheckAtEveryDifficulty(EnemyAiDifficulty difficulty)
        {
            FakeCommand caster = new FakeCommand(CreateRuleDefinition(new AlwaysSettings()));
            EntityLocator entities = new EntityLocator();
            entities.AddEntity(caster.Entity);
            RecordingFactory factory = new RecordingFactory();
            PlayerRoster roster = TestPlayers.CreateDuel(difficulty);
            ShipAbilityService service = new ShipAbilityService(factory, roster,
                new VisionService(roster, false, () => 0f));
            EnemyShipAbilityController controller = CreateController(entities, roster, service);

            controller.Tick();

            Assert.That(caster.Slots[0].State, Is.EqualTo(ShipAbilityState.Active));
            Assert.That(factory.CreatedCount, Is.EqualTo(1));
            service.LateDispose();
        }

        [Test]
        public void AbilityWithoutRoleOrRule_IsNeverUsed()
        {
            FakeCommand caster = new FakeCommand(CreateRuleDefinition(new BoostShieldPowerSettings()));
            EntityLocator entities = new EntityLocator();
            entities.AddEntity(caster.Entity);
            RecordingFactory factory = new RecordingFactory();
            PlayerRoster roster = TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard);
            ShipAbilityService service = new ShipAbilityService(factory, roster,
                new VisionService(roster, false, () => 0f));
            EnemyShipAbilityController controller = CreateController(entities, roster, service);

            controller.Tick();

            Assert.That(factory.CreatedCount, Is.Zero);
            service.LateDispose();
        }

        [Test]
        public void AbilityThatAddsUnits_DoesNotBreakTheCasterScan()
        {
            FakeCommand caster = new FakeCommand(CreateRuleDefinition(new AlwaysSettings()));
            EntityLocator entities = new EntityLocator();
            entities.AddEntity(caster.Entity);
            // Like fighter reinforcements: the ability registers a new unit while the AI scans its casters.
            IEntity reinforcement = new FakeEntity(id: 3, owner: TestPlayers.Enemy,
                health: new FakeHealth(null, 1f), command: null);
            RecordingFactory factory = new RecordingFactory(() => entities.AddEntity(reinforcement));
            PlayerRoster roster = TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard);
            ShipAbilityService service = new ShipAbilityService(factory, roster,
                new VisionService(roster, false, () => 0f));
            EnemyShipAbilityController controller = CreateController(entities, roster, service);

            Assert.DoesNotThrow(controller.Tick);
            Assert.That(caster.Slots[0].State, Is.EqualTo(ShipAbilityState.Active));
            service.LateDispose();
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CasterRemovedBeforeItsTurn_IsSkipped(bool replaceEntity)
        {
            ShipAbilityDefinition definition = CreateRuleDefinition(new AlwaysSettings());
            EntityLocator entities = new EntityLocator();
            // Five casters: the first tick works through four, the fifth waits for the next tick.
            List<LocatedCommand> casters = new List<LocatedCommand>();
            for (int id = 1; id <= 5; id++)
            {
                LocatedCommand caster = new LocatedCommand(definition, entities, id);
                casters.Add(caster);
                entities.AddEntity(caster.OwnEntity);
            }
            PlayerRoster roster = TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard);
            ShipAbilityService service = new ShipAbilityService(new RecordingFactory(), roster,
                new VisionService(roster, false, () => 0f));
            EnemyShipAbilityController controller = CreateController(entities, roster, service);

            controller.Tick();
            entities.RemoveEntity(casters[4].OwnEntity);
            if (replaceEntity)
            {
                entities.AddEntity(new FakeEntity(new FakeHealth(null, 1f), null, TestPlayers.Enemy, 5));
            }

            Assert.DoesNotThrow(controller.Tick);
            Assert.That(casters[4].Slots[0].State, Is.EqualTo(ShipAbilityState.Ready));
            service.LateDispose();
        }

        [TestCase(true)]
        [TestCase(false)]
        public void TargetedRule_TakesTheAutoPowerTarget(bool targetInRange)
        {
            GameObject targetView = new GameObject("Target");
            try
            {
                targetView.transform.position = Vector3.right * (targetInRange ? 5f : 100f);
                FakeCommand caster = new FakeCommand(CreateRuleDefinition(new AlwaysSettings(), requiresEnemyTarget: true));
                EntityLocator entities = new EntityLocator();
                entities.AddEntity(caster.Entity);
                IEntity target = new FakeEntity(new FakeHealth(targetView.transform, 1f) { ShipClass = ShipClass.Frigate },
                    null, TestPlayers.Human, 2);
                entities.AddEntity(target);
                caster.CurrentOrder = UnitOrderType.Attack;
                caster.AttackTarget = target;
                TargetedFactory factory = new TargetedFactory();
                PlayerRoster roster = TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard);
                ShipAbilityService service = new ShipAbilityService(factory, roster,
                    new VisionService(roster, false, () => 0f));
                EnemyShipAbilityController controller = CreateController(entities, roster, service);

                controller.Tick();

                Assert.That(factory.ActivatedTarget, Is.SameAs(targetInRange ? target : null));
                Assert.That(caster.Slots[0].State, Is.EqualTo(targetInRange
                    ? ShipAbilityState.Active : ShipAbilityState.Ready));
                service.LateDispose();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(targetView);
            }
        }

        // Tractor beam and lasers are separate systems; any other running ability still holds the next one back.
        [TestCase(AutoPowerRole.Target, ShipAbilityState.Active)]
        [TestCase(AutoPowerRole.Weapons, ShipAbilityState.Ready)]
        public void RunningTargetAbility_DoesNotHoldBackAnotherAbility(AutoPowerRole runningRole,
            ShipAbilityState expectedSecond)
        {
            ShipAbilityDefinition running = CreateRuleDefinition(new AlwaysSettings());
            typeof(ShipAbilityDefinition).GetField("autoPower", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(running, runningRole);
            FakeCommand caster = new FakeCommand(running, second: CreateRuleDefinition(new AlwaysSettings()));
            EntityLocator entities = new EntityLocator();
            entities.AddEntity(caster.Entity);
            PlayerRoster roster = TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard);
            ShipAbilityService service = new ShipAbilityService(new RecordingFactory(), roster,
                new VisionService(roster, false, () => 0f));
            EnemyShipAbilityController controller = CreateController(entities, roster, service);
            Assert.That(service.TryActivate(caster, caster.Slots[0].Id, null), Is.True);

            controller.Tick();

            Assert.That(caster.Slots[1].State, Is.EqualTo(expectedSecond));
            service.LateDispose();
        }

        [Test]
        public void LockSFoils_CloseWhileTravellingAndReopenWhenTravelEnds()
        {
            ShipAbilityDefinition definition = CreateRuleDefinition(new LockSFoilsSettings());
            BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            Type type = typeof(ShipAbilityDefinition);
            type.GetField("isToggle", flags).SetValue(definition, true);
            type.GetField("canCancel", flags).SetValue(definition, true);
            type.GetField("duration", flags).SetValue(definition, 0f);
            type.GetField("recoveryDelay", flags).SetValue(definition, 0f);
            FakeCommand caster = new FakeCommand(definition, TestAbilities.LOCK_S_FOILS);
            EntityLocator entities = new EntityLocator();
            entities.AddEntity(caster.Entity);
            RecordingFactory factory = new RecordingFactory();
            PlayerRoster roster = TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard);
            ShipAbilityService service = new ShipAbilityService(factory, roster,
                new VisionService(roster, false, () => 0f));
            EnemyShipAbilityController controller = CreateController(entities, roster, service);

            controller.Tick();
            Assert.That(factory.CreatedCount, Is.Zero, "A unit that does not travel keeps its wings open.");

            caster.CurrentOrder = UnitOrderType.Move;
            typeof(EnemyShipAbilityController).GetField("_timeLeft", flags).SetValue(controller, 0f);
            controller.Tick();
            Assert.That(caster.Slots[0].State, Is.EqualTo(ShipAbilityState.Active));

            caster.CurrentOrder = UnitOrderType.None;
            typeof(EnemyShipAbilityController).GetField("_timeLeft", flags).SetValue(controller, 0f);
            controller.Tick();
            Assert.That(factory.StoppedCount, Is.EqualTo(1));
            service.LateDispose();
        }

        // Casters the controller checks per frame (EnemyShipAbilityController.CASTERS_PER_TICK).
        private const int CASTERS_PER_FRAME = 4;

        private void SetDecisionInterval(float seconds)
        {
            UnityEditor.SerializedObject catalog = new UnityEditor.SerializedObject(_catalog);
            catalog.FindProperty("autoPower.decisionInterval").floatValue = seconds;
            catalog.ApplyModifiedPropertiesWithoutUndo();
        }

        private static List<LocatedCommand> AddCasters(EntityLocator entities, ShipAbilityDefinition definition,
            int firstId, int count)
        {
            List<LocatedCommand> casters = new List<LocatedCommand>();
            for (int id = firstId; id < firstId + count; id++)
            {
                LocatedCommand caster = new LocatedCommand(definition, entities, id);
                casters.Add(caster);
                entities.AddEntity(caster.OwnEntity);
            }
            return casters;
        }

        private static int Frames(int casters) => (casters + CASTERS_PER_FRAME - 1) / CASTERS_PER_FRAME;

        // The interval passes every frame (as at 4x speed over a long list): the round still reaches every caster.
        [TestCase(5)]
        [TestCase(41)]
        [TestCase(100)]
        public void IntervalShorterThanARound_EveryCasterIsCheckedOncePerRound(int count)
        {
            SetDecisionInterval(0f);
            CountingSettings settings = new CountingSettings();
            EntityLocator entities = new EntityLocator();
            List<LocatedCommand> casters = AddCasters(entities, CreateRuleDefinition(settings), 1, count);
            PlayerRoster roster = TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard);
            ShipAbilityService service = new ShipAbilityService(new RecordingFactory(), roster,
                new VisionService(roster, false, () => 0f));
            EnemyShipAbilityController controller = CreateController(entities, roster, service);

            for (int frame = 0; frame < Frames(count); frame++)
            {
                controller.Tick();
            }
            foreach (LocatedCommand caster in casters)
            {
                Assert.That(settings.ChecksOf(caster), Is.EqualTo(1), $"caster {caster.OwnEntity.Id}, first round");
            }

            for (int frame = 0; frame < Frames(count); frame++)
            {
                controller.Tick();
            }
            foreach (LocatedCommand caster in casters)
            {
                Assert.That(settings.ChecksOf(caster), Is.EqualTo(2), $"caster {caster.OwnEntity.Id}, second round");
            }
            service.LateDispose();
        }

        [Test]
        public void CasterAddedMidRound_IsCheckedInTheNextRound()
        {
            SetDecisionInterval(0f);
            CountingSettings settings = new CountingSettings();
            ShipAbilityDefinition definition = CreateRuleDefinition(settings);
            EntityLocator entities = new EntityLocator();
            List<LocatedCommand> casters = AddCasters(entities, definition, 1, 3 * CASTERS_PER_FRAME);
            PlayerRoster roster = TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard);
            ShipAbilityService service = new ShipAbilityService(new RecordingFactory(), roster,
                new VisionService(roster, false, () => 0f));
            EnemyShipAbilityController controller = CreateController(entities, roster, service);

            controller.Tick();
            LocatedCommand late = AddCasters(entities, definition, 100, 1)[0];
            for (int frame = 1; frame < Frames(casters.Count); frame++)
            {
                controller.Tick();
            }
            Assert.That(settings.ChecksOf(late), Is.Zero, "The running round keeps its caster list.");

            for (int frame = 0; frame < Frames(casters.Count + 1); frame++)
            {
                controller.Tick();
            }
            Assert.That(settings.ChecksOf(late), Is.EqualTo(1));
            Assert.That(settings.ChecksOf(casters[casters.Count - 1]), Is.EqualTo(2));
            service.LateDispose();
        }

        [Test]
        public void CasterRemovedMidRound_IsSkippedAndTheRoundGoesOn()
        {
            SetDecisionInterval(0f);
            CountingSettings settings = new CountingSettings();
            EntityLocator entities = new EntityLocator();
            List<LocatedCommand> casters = AddCasters(entities, CreateRuleDefinition(settings), 1,
                3 * CASTERS_PER_FRAME);
            PlayerRoster roster = TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard);
            ShipAbilityService service = new ShipAbilityService(new RecordingFactory(), roster,
                new VisionService(roster, false, () => 0f));
            EnemyShipAbilityController controller = CreateController(entities, roster, service);

            controller.Tick();
            LocatedCommand removed = casters[CASTERS_PER_FRAME + 1];
            entities.RemoveEntity(removed.OwnEntity);
            for (int frame = 1; frame < Frames(casters.Count); frame++)
            {
                Assert.DoesNotThrow(controller.Tick);
            }

            Assert.That(settings.ChecksOf(removed), Is.Zero);
            foreach (LocatedCommand caster in casters)
            {
                if (caster != removed)
                {
                    Assert.That(settings.ChecksOf(caster), Is.EqualTo(1), $"caster {caster.OwnEntity.Id}");
                }
            }
            service.LateDispose();
        }

        [Test]
        public void FewCasters_TheIntervalStillPacesTheRounds()
        {
            SetDecisionInterval(1000f);
            CountingSettings settings = new CountingSettings();
            EntityLocator entities = new EntityLocator();
            List<LocatedCommand> casters = AddCasters(entities, CreateRuleDefinition(settings), 1, 2);
            PlayerRoster roster = TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard);
            ShipAbilityService service = new ShipAbilityService(new RecordingFactory(), roster,
                new VisionService(roster, false, () => 0f));
            EnemyShipAbilityController controller = CreateController(entities, roster, service);

            for (int frame = 0; frame < 10; frame++)
            {
                controller.Tick();
            }

            Assert.That(settings.ChecksOf(casters[0]), Is.EqualTo(1));
            Assert.That(settings.ChecksOf(casters[1]), Is.EqualTo(1));
            service.LateDispose();
        }

        // Never activates, so every check of a caster reaches its auto-use rule.
        [Serializable]
        private sealed class CountingSettings : ShipAbilitySettings, IShipAbilityAutoUseRule
        {
            [NonSerialized] private readonly Dictionary<IAbilityCasterFacade, int> _checks =
                new Dictionary<IAbilityCasterFacade, int>();

            public int ChecksOf(IAbilityCasterFacade caster) => _checks.TryGetValue(caster, out int count) ? count : 0;

            public bool ShouldAutoActivate(ShipAbilityDependencies dependencies, IAbilityCasterFacade caster)
            {
                _checks[caster] = ChecksOf(caster) + 1;
                return false;
            }

            public override IShipAbility CreateAbility(ShipAbilityDependencies dependencies) => new CountingAbility();
        }

        private sealed class CountingAbility : IShipAbility
        {
            public void Start(IAbilityCasterFacade caster, ShipAbilityDefinition definition, IEntity target) { }
        }

        [Serializable]
        private sealed class AlwaysSettings : ShipAbilitySettings, IShipAbilityAutoUseRule
        {
            public bool ShouldAutoActivate(ShipAbilityDependencies dependencies, IAbilityCasterFacade caster) => true;

            // ShipAbilityFactoryTests creates every settings type and expects its matching *Ability type.
            public override IShipAbility CreateAbility(ShipAbilityDependencies dependencies) => new AlwaysAbility();
        }

        private sealed class AlwaysAbility : IShipAbility
        {
            public void Start(IAbilityCasterFacade caster, ShipAbilityDefinition definition, IEntity target) { }
        }

        private sealed class TargetedFactory : IShipAbilityFactory
        {
            public int CreatedCount { get; private set; }
            public IEntity ActivatedTarget { get; private set; }

            public IShipAbility Create(ShipAbilityDefinition definition)
            {
                CreatedCount++;
                return new TargetedAbility(this);
            }

            private sealed class TargetedAbility : IShipAbility
            {
                private readonly TargetedFactory _factory;

                public TargetedAbility(TargetedFactory factory) => _factory = factory;

                public void Start(IAbilityCasterFacade caster, ShipAbilityDefinition definition,
                    IEntity target) => _factory.ActivatedTarget = target;
            }
        }

        private sealed class RecordingFactory : IShipAbilityFactory
        {
            private readonly Action _onStart;

            public int CreatedCount { get; private set; }
            public int StoppedCount { get; private set; }

            public RecordingFactory() : this(() => { })
            {
            }

            public RecordingFactory(Action onStart)
            {
                _onStart = onStart;
            }

            public IShipAbility Create(ShipAbilityDefinition definition)
            {
                CreatedCount++;
                return new RecordingAbility(_onStart, () => StoppedCount++);
            }
        }

        private sealed class RecordingAbility : IStoppableShipAbility
        {
            private readonly Action _onStart;
            private readonly Action _onStop;

            public RecordingAbility(Action onStart, Action onStop)
            {
                _onStart = onStart;
                _onStop = onStop;
            }

            public void Start(IAbilityCasterFacade caster, ShipAbilityDefinition definition,
                IEntity target) => _onStart();

            public void Stop() => _onStop();
        }

        private sealed class FakeCommand : IAbilityCasterFacade, IUnitOrderObserverFacade
        {
            public UnitOrderType CurrentOrder { get; set; }
            public IEntity AttackTarget { get; set; }
            public IReadOnlyList<ShipAbilitySlot> Slots { get; }
            public CombatModifiers Modifiers { get; } = new CombatModifiers();
            public Vector3 WorldPosition => Vector3.zero;
            public IEntity Entity { get; }
            public IHealthModelObserver Health { get; }
            public float RadarRange => 20f;

            public FakeCommand(ShipAbilityDefinition definition,
                ShipAbilityId id = TestAbilities.BOOST_SHIELD_POWER, ShipAbilityDefinition second = null)
            {
                Health = new FakeHealth(null, 0f);
                Entity = new FakeEntity(id: 1, owner: TestPlayers.Enemy, health: Health, command: this);
                var first = new ShipAbilitySlot(id: id, definition: definition, owner: this);
                Slots = second == null ? new[] { first }
                    : new[] { first, new ShipAbilitySlot(id: TestAbilities.BOOST_WEAPON_POWER, definition: second, owner: this) };
            }
        }

        // Resolves its entity through the locator like ShipAbilityFacade, so it throws once the unit is removed.
        private sealed class LocatedCommand : IAbilityCasterFacade
        {
            private readonly IEntityLocator _entities;
            private readonly long _id;

            public IReadOnlyList<ShipAbilitySlot> Slots { get; }
            public CombatModifiers Modifiers { get; } = new CombatModifiers();
            public Vector3 WorldPosition => Vector3.zero;
            public IEntity Entity => _entities.GetEntity(_id);
            public IEntity OwnEntity { get; }
            public IHealthModelObserver Health { get; }
            public float RadarRange => 20f;

            public LocatedCommand(ShipAbilityDefinition definition, IEntityLocator entities, long id)
            {
                _entities = entities;
                _id = id;
                Health = new FakeHealth(null, 0f);
                OwnEntity = new FakeEntity(id: id, owner: TestPlayers.Enemy, health: Health, command: this);
                Slots = new[] { new ShipAbilitySlot(id: TestAbilities.BOOST_SHIELD_POWER,
                    definition: definition, owner: this) };
            }
        }

        private sealed class FakeEntity : IEntity
        {
            private readonly IAbilityCasterFacade _command;

            public long Id { get; }
            public IEntityStatus Status { get; }
            public PlayerId Owner { get; }

            public FakeEntity(IHealthModelObserver health, IAbilityCasterFacade command, PlayerId owner,
                long id)
            {
                Id = id;
                Owner = owner;
                Status = health;
                _command = command;
            }

            public TCommand GetFacade<TCommand>() where TCommand : IEntityFacade
            { if (EmpireAtWar.Tests.Editor.TestHealthFacade.TryGet(Status, out TCommand healthFacade))
                {
                    return healthFacade;
                }

                TryGetFacade(out TCommand facade); return facade; }

            public bool TryGetFacade<TCommand>(out TCommand entityCommand)
                where TCommand : IEntityFacade
            { if (EmpireAtWar.Tests.Editor.TestHealthFacade.TryGet(Status, out entityCommand))
                {
                    return true;
                }

                if (Status is TCommand transformFacade) { entityCommand = transformFacade; return true; }
                if (_command is TCommand matching)
                {
                    entityCommand = matching;
                    return true;
                }
                entityCommand = default;
                return false;
            }
        }

        private sealed class FakeHealth : IHealthModelObserver, IEntityTransformFacade, INavigationFootprintFacade
        {
            private readonly float _shieldPercentage;

            public event Action OnDestroy { add { } remove { } }

            public event Action OnValueChanged { add { } remove { } }

            public IReadOnlyList<IReadOnlyHardPointModel> HardPointModels => Array.Empty<HardPointModel>();
            public float Hull => 1f;
            public ShipClass ShipClass { get; set; } = ShipClass.Capital;
            public float NavigationRadius { get; set; }
            public bool HasLiveHardPoints => true;
            public float HullPercentage { get; set; } = 1f;
            public float Shields => _shieldPercentage;
            public float ShieldPercentage => _shieldPercentage;
            public bool IsDestroyed => false;
            public bool IsLostShieldGenerator => false;
            public bool HasUnits => true;
            public PlayerId Owner => TestPlayers.Human;
            public Transform Transform { get; }
            public bool HasShields => true;

            public FakeHealth(Transform transform, float shieldPercentage)
            {
                Transform = transform;
                _shieldPercentage = shieldPercentage;
            }

            public IHardPointTarget[] GetShipUnits(HardPointType hardPointType) =>
                Array.Empty<IHardPointTarget>();
        }
    }
}
