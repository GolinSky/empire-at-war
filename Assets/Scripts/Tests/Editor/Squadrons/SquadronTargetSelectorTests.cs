using System;
using System.Collections.Generic;
using System.Reflection;
using EmpireAtWar.Components.AttackComponent;
using EmpireAtWar.Components.Squadrons.Flight;
using EmpireAtWar.Components.Squadrons.Icon;
using EmpireAtWar.Components.Weapon;
using EmpireAtWar.Entities.BaseEntity.Orders;
using EmpireAtWar.Entities.Squadrons.Data;
using EmpireAtWar.Entities.Units;
using EmpireAtWar.Services.UnitOrders;
using EmpireAtWar.Utils;
using EmpireAtWar.Components.Combat;
using EmpireAtWar.Components.Ship.Health;
using EmpireAtWar.Components.Squadrons.Health;
using EmpireAtWar.Entities.BaseEntity;
using EmpireAtWar.Entities.BaseEntity.EntityFacades;
using EmpireAtWar.Entities.Ship.EntityFacades;
using EmpireAtWar.Entities.Squadrons;
using EmpireAtWar.Models.Health;
using EmpireAtWar.Models.Players;
using EmpireAtWar.Models.Selection;
using EmpireAtWar.Services.OwnedAreas;
using EmpireAtWar.Services.Vision;
using EmpireAtWar.Services.Squadrons;
using EmpireAtWar.Components.Radar;
using EmpireAtWar.Components.Hangar;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Squadrons")]
    public sealed class SquadronTargetSelectorTests
    {
        private readonly List<GameObject> _objects = new List<GameObject>();
        private readonly List<IEntity> _candidates = new List<IEntity>();
        private readonly List<ScriptableObject> _assets = new List<ScriptableObject>();
        private EntityLocator _locator;
        private VisionSpy _vision;

        [SetUp]
        public void SetUp()
        {
            _locator = new EntityLocator();
            _vision = new VisionSpy();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject item in _objects) UnityEngine.Object.DestroyImmediate(item);
            _objects.Clear();
            foreach (ScriptableObject asset in _assets) UnityEngine.Object.DestroyImmediate(asset);
            _assets.Clear();
            _candidates.Clear();
        }

        [TestCase(false, ShipClass.Fighter)]
        [TestCase(true, ShipClass.Fighter)]
        [TestCase(false, ShipClass.Bomber)]
        [TestCase(true, ShipClass.Bomber)]
        public void Selection_PreservesClassPreferenceAndFirstTie(bool seen, ShipClass squadronClass)
        {
            ShipClass preferred = squadronClass == ShipClass.Bomber ? ShipClass.Capital : ShipClass.Fighter;
            ShipClass other = squadronClass == ShipClass.Bomber ? ShipClass.Fighter : ShipClass.Capital;
            AddTarget(6f, other);
            IEntity expected = AddTarget(10f, preferred);
            AddTarget(10f, preferred);

            Assert.That(Select(CreateSelector(squadronClass), seen), Is.SameAs(expected));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void BomberSelection_RanksAnyShipAheadOfNearerStrikecraft(bool seen)
        {
            AddTarget(3f, ShipClass.Fighter);
            IEntity ship = AddTarget(90f, ShipClass.Frigate);

            Assert.That(Select(CreateSelector(ShipClass.Bomber), seen), Is.SameAs(ship));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FighterSelection_RanksAnyStrikecraftAheadOfNearerShip(bool seen)
        {
            AddTarget(3f, ShipClass.Capital);
            IEntity bomber = AddTarget(90f, ShipClass.Bomber);

            Assert.That(Select(CreateSelector(ShipClass.Interceptor), seen), Is.SameAs(bomber));
        }

        [TestCase(ShipClass.Bomber, ShipClass.Frigate, true)]
        [TestCase(ShipClass.Bomber, ShipClass.Fighter, false)]
        [TestCase(ShipClass.Fighter, ShipClass.Bomber, true)]
        [TestCase(ShipClass.Interceptor, ShipClass.Structure, false)]
        public void OnRoleOrNull_KeepsOnlyTheSquadronsKindOfTarget(ShipClass squadron, ShipClass target, bool kept)
        {
            IEntity candidate = AddTarget(1f, target);

            Assert.That(CreateSelector(squadron).OnRoleOrNull(candidate), kept ? Is.SameAs(candidate) : Is.Null);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void BomberSelection_FallsBackToStrikecraftWithoutShips(bool seen)
        {
            IEntity fighter = AddTarget(3f, ShipClass.Fighter);

            Assert.That(Select(CreateSelector(ShipClass.Bomber), seen), Is.SameAs(fighter));
        }

        [Test]
        public void BomberGuard_JoinsShipTheGuardedUnitFightsBeyondGuardArea()
        {
            AddTarget(5f, ShipClass.Frigate);
            IEntity fought = AddTarget(500f, ShipClass.Capital);

            Assert.That(CreateSelector(ShipClass.Bomber).SelectGuardTarget(Guarded(fought), Vector3.zero, 100f),
                Is.SameAs(fought));
        }

        [Test]
        public void BomberGuard_SkipsFoughtStrikecraftAndHiddenShips()
        {
            IEntity near = AddTarget(5f, ShipClass.Frigate);
            IEntity fighter = AddTarget(500f, ShipClass.Fighter);
            IEntity hidden = AddTarget(600f, ShipClass.Capital);
            _vision.Hidden.Add(hidden.GetFacade<IEntityTransformFacade>().Transform.position);
            SquadronTargetSelector selector = CreateSelector(ShipClass.Bomber);

            Assert.That(selector.SelectGuardTarget(Guarded(fighter), Vector3.zero, 100f), Is.SameAs(near));
            Assert.That(selector.SelectGuardTarget(Guarded(hidden), Vector3.zero, 100f), Is.SameAs(near));
            Assert.That(selector.SelectGuardTarget(Guarded(null), Vector3.zero, 100f), Is.SameAs(near));
        }

        [Test]
        public void FighterGuard_IgnoresShipTheGuardedUnitFights()
        {
            IEntity near = AddTarget(5f, ShipClass.Fighter);
            IEntity fought = AddTarget(500f, ShipClass.Capital);

            Assert.That(CreateSelector().SelectGuardTarget(Guarded(fought), Vector3.zero, 100f), Is.SameAs(near));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Selection_RejectsWorseAndDistantCandidatesBeforeCloakOrVision(bool seen)
        {
            IEntity expected = AddTarget(3f);
            IEntity worse = AddTarget(20f);
            IEntity distant = AddTarget(200f);
            IEntity dead = AddTarget(1f);
            ((HealthStub)dead.HealthModel).IsDestroyed = true;
            IEntity ally = AddTarget(1f, owner: TestPlayers.Human);

            Assert.That(Select(CreateSelector(), seen), Is.SameAs(expected));
            Assert.That(Combat(expected).Reads, Is.EqualTo(1));
            foreach (IEntity rejected in new[] { worse, distant, dead, ally })
                Assert.That(Combat(rejected).Reads, Is.Zero);
            Assert.That(_vision.Reads, Is.EqualTo(1));
        }

        [TestCase(0, true)]
        [TestCase(2, true)]
        [TestCase(1, true)]
        [TestCase(0, false)]
        [TestCase(2, false)]
        [TestCase(1, false)]
        public void Selection_RejectsCloakedAndHiddenTargetsForEverySide(int owner, bool seen)
        {
            PlayerId side = new PlayerId(owner);
            PlayerId enemy = side == TestPlayers.Enemy ? TestPlayers.Human : TestPlayers.Enemy;
            IEntity cloaked = AddTarget(1f, owner: enemy);
            Combat(cloaked).Value.SetCloaked(true);
            IEntity hidden = AddTarget(2f, owner: enemy);
            _vision.Hidden.Add(hidden.GetFacade<IEntityTransformFacade>().Transform.position);
            IEntity visible = AddTarget(3f, owner: enemy);

            Assert.That(Select(CreateSelector(side: side), seen), Is.SameAs(visible));
            Assert.That(_vision.Reads, Is.EqualTo(2));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Selection_UsesHullVisibilityWhenTheCenterIsHidden(bool seen)
        {
            IEntity target = AddTarget(30f, ShipClass.Capital, hasFootprint: true);
            _vision.Hidden.Add(target.GetFacade<IEntityTransformFacade>().Transform.position);

            Assert.That(Select(CreateSelector(ShipClass.Bomber), seen), Is.SameAs(target));
            Assert.That(_vision.Reads, Is.EqualTo(1));
            Assert.That(Combat(target).Reads, Is.EqualTo(1));
        }

        [Test]
        public void SelectNear_RechecksCloakAndHealthOnNextSearch()
        {
            IEntity first = AddTarget(1f);
            IEntity second = AddTarget(2f);
            SquadronTargetSelector selector = CreateSelector();
            Assert.That(Select(selector, false), Is.SameAs(first));
            Combat(first).Value.SetCloaked(true);
            Assert.That(Select(selector, false), Is.SameAs(second));
            ((HealthStub)second.HealthModel).IsDestroyed = true;
            Assert.That(Select(selector, false), Is.Null);
            Combat(first).Value.SetCloaked(false);
            Assert.That(Select(selector, false), Is.SameAs(first));
        }

        [Test]
        public void SelectNear_UsesRadarMembershipAndRadarTieOrder()
        {
            IEntity first = AddTarget(10f);
            IEntity second = AddTarget(10f);
            _candidates.Reverse();
            SquadronTargetSelector selector = CreateSelector();
            Assert.That(Select(selector, false), Is.SameAs(second));
            _candidates.Remove(second);
            Assert.That(Select(selector, false), Is.SameAs(first));
            _candidates.Clear();
            Assert.That(Select(selector, false), Is.Null);
        }

        [Test]
        public void SelectSeen_FindsTargetsAcrossNegativeAndPositiveCellEdges()
        {
            IEntity target = AddTarget(0f);
            target.GetFacade<IEntityTransformFacade>().Transform.position = new Vector3(-501f, 0f, 501f);
            SquadronTargetSelector selector = CreateSelector();
            Assert.That(selector.SelectSeen(new Vector3(-490f, 0f, 490f), 20f), Is.SameAs(target));
            Assert.That(selector.SelectSeen(new Vector3(-490f, 0f, 490f), 10f), Is.Null);
        }

        private IEntity Select(SquadronTargetSelector selector, bool seen) => seen
            ? selector.SelectSeen(Vector3.zero, 100f)
            : selector.SelectNear(new RadarStub(_candidates), Vector3.zero, 100f);

        [TestCase(false)]
        [TestCase(true)]
        public void Hunt_WithoutVisibleTargets_PersistsBeforeAndAfterAKill(bool hadTarget)
        {
            const BindingFlags PRIVATE_INSTANCE = BindingFlags.Instance | BindingFlags.NonPublic;
            GameObject root = new GameObject("HuntingSquadron");
            _objects.Add(root);
            Squadron squadron = root.AddComponent<Squadron>();
            SquadronData data = ScriptableObject.CreateInstance<SquadronData>();
            UnitOrderSettings settings = ScriptableObject.CreateInstance<UnitOrderSettings>();
            try
            {
                var flight = new FlightStub(data);
                var pilot = new SquadronPilot(flight);
                var weapon = new WeaponSpy();
                var orders = new UnitOrderModel();
                typeof(Squadron).GetField("_orders", PRIVATE_INSTANCE).SetValue(squadron, orders);
                typeof(Squadron).GetField("_focusFire", PRIVATE_INSTANCE).SetValue(squadron, FreeFocusFireClaim.Instance);
                typeof(Squadron).GetField("_flight", PRIVATE_INSTANCE).SetValue(squadron, flight);
                typeof(Squadron).GetField("_pilot", PRIVATE_INSTANCE).SetValue(squadron, pilot);
                typeof(Squadron).GetField("_weapon", PRIVATE_INSTANCE).SetValue(squadron, weapon);
                typeof(Squadron).GetField("_orderSettings", PRIVATE_INSTANCE).SetValue(squadron, settings);
                typeof(Squadron).GetField("_targetSelector", PRIVATE_INSTANCE).SetValue(squadron, CreateSelector());
                if (hadTarget)
                {
                    IEntity killed = AddTarget(1f);
                    pilot.Engage(killed);
                    ((HealthStub)killed.HealthModel).IsDestroyed = true;
                    typeof(Squadron).GetField("_engaged", PRIVATE_INSTANCE).SetValue(squadron, killed);
                }

                squadron.Hunt();
                MethodInfo update = typeof(Squadron).GetMethod("UpdateOrder", PRIVATE_INSTANCE);
                for (int i = 0; i < 3; i++) update.Invoke(squadron, new object[] { 1f });

                Assert.That(orders.Current, Is.EqualTo(UnitOrderType.Hunt));
                Assert.That(typeof(Squadron).GetField("_engaged", PRIVATE_INSTANCE).GetValue(squadron), Is.Null);
                Assert.That(pilot.HasArrived, Is.True);
                Assert.That(weapon.ResetCount, Is.EqualTo(hadTarget ? 1 : 0));
                if (hadTarget) Assert.That(pilot.LoiterCenter, Is.EqualTo(flight.Centroid));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(data);
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        // Leash tests: engage radius 100, leash factor 1.5 -> targets beyond 150 from the post or guarded unit are dropped.
        private const float LEASH_ENGAGE_RADIUS = 100f;
        private const float LEASH_FACTOR = 1.5f;
        private const BindingFlags LEASH_FIELDS = BindingFlags.Instance | BindingFlags.NonPublic;

        [TestCase(200f, false)]
        [TestCase(120f, true)]
        public void IdleSquadron_DropsTargetBeyondLeashAndFliesBackToItsPost(float targetDistance, bool staysEngaged)
        {
            Vector3 post = new Vector3(-50f, 0f, 0f);
            IEntity target = AddTarget(targetDistance);
            target.GetFacade<IEntityTransformFacade>().Transform.position = post + Vector3.forward * targetDistance;
            Squadron squadron = CreateLeashSquadron(CreateSelector(), out SquadronPilot pilot, out WeaponSpy weapon,
                out _);
            pilot.Loiter(post);
            EngageForTest(squadron, pilot, target);

            UpdateOrderOnce(squadron);

            Assert.That(Engaged(squadron), staysEngaged ? Is.SameAs(target) : Is.Null);
            Assert.That(pilot.IsFighting, Is.EqualTo(staysEngaged));
            Assert.That(pilot.IsTravelling, Is.EqualTo(!staysEngaged));
            Assert.That(pilot.LoiterCenter, Is.EqualTo(post));
            Assert.That(weapon.ResetCount, Is.EqualTo(staysEngaged ? 0 : 1));
        }

        [Test]
        public void IdleSquadron_AfterAKill_ReturnsToItsPostInsteadOfLoiteringAtTheFight()
        {
            Vector3 post = new Vector3(-50f, 0f, 0f);
            IEntity killed = AddTarget(1f);
            Squadron squadron = CreateLeashSquadron(CreateSelector(), out SquadronPilot pilot, out WeaponSpy weapon,
                out _);
            pilot.Loiter(post);
            EngageForTest(squadron, pilot, killed);
            ((HealthStub)killed.HealthModel).IsDestroyed = true;

            UpdateOrderOnce(squadron);

            Assert.That(Engaged(squadron), Is.Null);
            Assert.That(pilot.IsTravelling, Is.True);
            Assert.That(pilot.LoiterCenter, Is.EqualTo(post));
            Assert.That(weapon.ResetCount, Is.EqualTo(1));
        }

        [TestCase(200f, false)]
        [TestCase(120f, true)]
        public void GuardingSquadron_DropsTargetBeyondLeashFromGuardedUnit(float targetDistance, bool staysEngaged)
        {
            IEntity target = AddTarget(targetDistance);
            IEntity guarded = Guarded(null);
            Squadron squadron = CreateLeashSquadron(CreateSelector(), out SquadronPilot pilot, out WeaponSpy weapon,
                out UnitOrderModel orders);
            orders.Replace(UnitOrderType.Guard, target: guarded);
            EngageForTest(squadron, pilot, target);

            UpdateOrderOnce(squadron);

            Assert.That(orders.Current, Is.EqualTo(UnitOrderType.Guard));
            Assert.That(Engaged(squadron), staysEngaged ? Is.SameAs(target) : Is.Null);
            Assert.That(pilot.IsFighting, Is.EqualTo(staysEngaged));
            Assert.That(pilot.HasArrived, Is.EqualTo(!staysEngaged), "Beyond the leash the squadron escorts again.");
            Assert.That(weapon.ResetCount, Is.EqualTo(staysEngaged ? 0 : 1));
        }

        [Test]
        public void GuardingBomber_KeepsGuardedUnitsTargetBeyondLeash()
        {
            IEntity fought = AddTarget(500f, ShipClass.Frigate);
            IEntity guarded = Guarded(fought);
            Squadron squadron = CreateLeashSquadron(CreateSelector(ShipClass.Bomber), out SquadronPilot pilot,
                out WeaponSpy weapon, out UnitOrderModel orders);
            orders.Replace(UnitOrderType.Guard, target: guarded);
            EngageForTest(squadron, pilot, fought);

            UpdateOrderOnce(squadron);

            Assert.That(Engaged(squadron), Is.SameAs(fought));
            Assert.That(pilot.IsFighting, Is.True);
            Assert.That(weapon.ResetCount, Is.Zero);
        }

        [Test]
        public void ReplicaSquadron_DoesNotPickItsOwnTargets()
        {
            IEntity enemy = AddTarget(5f);
            Squadron squadron = CreateLeashSquadron(CreateSelector(), out SquadronPilot pilot, out WeaponSpy weapon,
                out UnitOrderModel orders);
            typeof(Squadron).GetField("_radar", LEASH_FIELDS).SetValue(squadron, new RadarStub(new[] { enemy }));
            typeof(Squadron).GetField("_isReplica", LEASH_FIELDS).SetValue(squadron, true);
            pilot.Loiter(Vector3.zero);

            UpdateOrderOnce(squadron);

            Assert.That(Engaged(squadron), Is.Null, "Online clients follow the host's squadron, not local picks.");
            Assert.That(pilot.IsFighting, Is.False);
            Assert.That(orders.Current, Is.EqualTo(UnitOrderType.None));
            Assert.That(weapon.ResetCount, Is.Zero);
        }

        [Test]
        public void EscortOnAttackOrder_FightsStrikecraftAroundTheTargetThenReturnsToIt()
        {
            IEntity ship = AddTarget(50f, ShipClass.Capital);
            IEntity enemyFighter = AddTarget(60f, ShipClass.Fighter);
            Squadron squadron = CreateLeashSquadron(CreateSelector(), out SquadronPilot pilot, out _,
                out UnitOrderModel orders);
            orders.Replace(UnitOrderType.Attack, target: ship);
            EngageForTest(squadron, pilot, ship);

            UpdateOrderOnce(squadron);

            Assert.That(Engaged(squadron), Is.SameAs(enemyFighter));
            Assert.That(orders.Current, Is.EqualTo(UnitOrderType.Attack));
            Assert.That(orders.Target, Is.SameAs(ship), "The ordered target stays the order's target.");

            ((HealthStub)enemyFighter.HealthModel).IsDestroyed = true;
            UpdateOrderOnce(squadron);

            Assert.That(Engaged(squadron), Is.SameAs(ship));
            Assert.That(pilot.IsFighting, Is.True);
        }

        [Test]
        public void EscortOnAttackOrder_DropsAChaseBeyondTheLeashAndReturnsToTheTarget()
        {
            IEntity ship = AddTarget(0f, ShipClass.Capital);
            IEntity enemyFighter = AddTarget(200f, ShipClass.Fighter);
            Squadron squadron = CreateLeashSquadron(CreateSelector(), out SquadronPilot pilot, out _,
                out UnitOrderModel orders);
            orders.Replace(UnitOrderType.Attack, target: ship);
            EngageForTest(squadron, pilot, enemyFighter);
            typeof(Squadron).GetField("_coverAnchor", LEASH_FIELDS).SetValue(squadron, Vector3.zero);
            typeof(Squadron).GetField("_coverRadius", LEASH_FIELDS).SetValue(squadron, LEASH_ENGAGE_RADIUS);

            UpdateOrderOnce(squadron);

            Assert.That(Engaged(squadron), Is.SameAs(ship));
        }

        [Test]
        public void BomberOnAttackOrder_KeepsTheTargetWhileStrikecraftAreNear()
        {
            IEntity ship = AddTarget(50f, ShipClass.Capital);
            AddTarget(60f, ShipClass.Fighter);
            Squadron squadron = CreateLeashSquadron(CreateSelector(ShipClass.Bomber), out SquadronPilot pilot, out _,
                out UnitOrderModel orders);
            orders.Replace(UnitOrderType.Attack, target: ship);
            EngageForTest(squadron, pilot, ship);

            UpdateOrderOnce(squadron);

            Assert.That(Engaged(squadron), Is.SameAs(ship));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void BomberOnAttackMove_StrikesShipsOnly(bool hasShip)
        {
            IEntity enemyFighter = AddTarget(5f, ShipClass.Fighter);
            IEntity ship = hasShip ? AddTarget(50f, ShipClass.Frigate) : null;
            Squadron squadron = CreateLeashSquadron(CreateSelector(ShipClass.Bomber), out SquadronPilot pilot, out _,
                out UnitOrderModel orders);
            typeof(Squadron).GetField("_radar", LEASH_FIELDS).SetValue(squadron,
                new RadarStub(hasShip ? new[] { enemyFighter, ship } : new[] { enemyFighter }));
            orders.Replace(UnitOrderType.AttackMove, FormationConversion.ToPoint(Vector3.forward * 1000f));
            pilot.FlyTo(Vector3.forward * 1000f);

            UpdateOrderOnce(squadron);

            Assert.That(Engaged(squadron), hasShip ? Is.SameAs(ship) : Is.Null);
        }

        [Test]
        public void EscortOnAttackMove_LeavesAShipForStrikecraft()
        {
            IEntity ship = AddTarget(5f, ShipClass.Frigate);
            IEntity enemyBomber = AddTarget(50f, ShipClass.Bomber);
            Squadron squadron = CreateLeashSquadron(CreateSelector(), out SquadronPilot pilot, out _,
                out UnitOrderModel orders);
            typeof(Squadron).GetField("_radar", LEASH_FIELDS).SetValue(squadron,
                new RadarStub(new[] { ship, enemyBomber }));
            orders.Replace(UnitOrderType.AttackMove, FormationConversion.ToPoint(Vector3.forward * 1000f));
            EngageForTest(squadron, pilot, ship);

            UpdateOrderOnce(squadron);

            Assert.That(Engaged(squadron), Is.SameAs(enemyBomber));
        }

        private Squadron CreateLeashSquadron(SquadronTargetSelector selector, out SquadronPilot pilot,
            out WeaponSpy weapon, out UnitOrderModel orders)
        {
            GameObject root = new GameObject("LeashedSquadron");
            _objects.Add(root);
            Squadron squadron = root.AddComponent<Squadron>();
            SquadronData data = ScriptableObject.CreateInstance<SquadronData>();
            UnitOrderSettings settings = ScriptableObject.CreateInstance<UnitOrderSettings>();
            _assets.Add(data);
            _assets.Add(settings);
            typeof(SquadronData).GetField("<GuardRadius>k__BackingField", LEASH_FIELDS)
                .SetValue(data, LEASH_ENGAGE_RADIUS);
            typeof(UnitOrderSettings).GetField("squadronGuardEngageRadius", LEASH_FIELDS)
                .SetValue(settings, LEASH_ENGAGE_RADIUS);
            typeof(UnitOrderSettings).GetField("squadronLeashFactor", LEASH_FIELDS).SetValue(settings, LEASH_FACTOR);

            var flight = new FlightStub(data);
            pilot = new SquadronPilot(flight);
            weapon = new WeaponSpy();
            orders = new UnitOrderModel();
            typeof(Squadron).GetField("_orders", LEASH_FIELDS).SetValue(squadron, orders);
            typeof(Squadron).GetField("_focusFire", LEASH_FIELDS).SetValue(squadron, FreeFocusFireClaim.Instance);
            typeof(Squadron).GetField("_flight", LEASH_FIELDS).SetValue(squadron, flight);
            typeof(Squadron).GetField("_pilot", LEASH_FIELDS).SetValue(squadron, pilot);
            typeof(Squadron).GetField("_weapon", LEASH_FIELDS).SetValue(squadron, weapon);
            typeof(Squadron).GetField("_orderSettings", LEASH_FIELDS).SetValue(squadron, settings);
            typeof(Squadron).GetField("_targetSelector", LEASH_FIELDS).SetValue(squadron, selector);
            typeof(Squadron).GetField("_radar", LEASH_FIELDS).SetValue(squadron, new RadarStub(Array.Empty<IEntity>()));
            typeof(Squadron).GetField("_attackDataFactory", LEASH_FIELDS).SetValue(squadron, new AttackDataStub());
            typeof(Squadron).GetProperty("Data", LEASH_FIELDS).SetValue(squadron, data);
            return squadron;
        }

        private static void EngageForTest(Squadron squadron, SquadronPilot pilot, IEntity target)
        {
            pilot.Engage(target);
            typeof(Squadron).GetField("_engaged", LEASH_FIELDS).SetValue(squadron, target);
        }

        private static void UpdateOrderOnce(Squadron squadron) =>
            typeof(Squadron).GetMethod("UpdateOrder", LEASH_FIELDS).Invoke(squadron, new object[] { 1f });

        private static object Engaged(Squadron squadron) =>
            typeof(Squadron).GetField("_engaged", LEASH_FIELDS).GetValue(squadron);

        [TestCase(UnitOrderType.Attack, UnitOrderType.None)]
        [TestCase(UnitOrderType.Guard, UnitOrderType.None)]
        [TestCase(UnitOrderType.Hunt, UnitOrderType.Hunt)]
        public void TargetDestroyedBetweenOrderCallbacks_LeavesEngageBeforePilotReadsView(
            UnitOrderType order, UnitOrderType expectedOrder)
        {
            const BindingFlags PRIVATE_INSTANCE = BindingFlags.Instance | BindingFlags.NonPublic;
            GameObject root = new GameObject("Squadron with deferred orders");
            _objects.Add(root);
            Squadron squadron = root.AddComponent<Squadron>();
            SquadronIconComponent icon = root.AddComponent<SquadronIconComponent>();
            SquadronData data = ScriptableObject.CreateInstance<SquadronData>();
            try
            {
                var flight = new FlightStub(data, 1);
                var pilot = new SquadronPilot(flight);
                var weapon = new WeaponSpy();
                var orders = new UnitOrderModel();
                IEntity target = AddTarget(1f);
                orders.Replace(order, target: target);
                pilot.Engage(target);
                typeof(Squadron).GetField("_orders", PRIVATE_INSTANCE).SetValue(squadron, orders);
                typeof(Squadron).GetField("_focusFire", PRIVATE_INSTANCE).SetValue(squadron, FreeFocusFireClaim.Instance);
                typeof(Squadron).GetField("_flight", PRIVATE_INSTANCE).SetValue(squadron, flight);
                typeof(Squadron).GetField("_pilot", PRIVATE_INSTANCE).SetValue(squadron, pilot);
                typeof(Squadron).GetField("_weapon", PRIVATE_INSTANCE).SetValue(squadron, weapon);
                typeof(Squadron).GetField("_icon", PRIVATE_INSTANCE).SetValue(squadron, icon);
                typeof(Squadron).GetProperty("Data", PRIVATE_INSTANCE).SetValue(squadron, data);
                typeof(Squadron).GetField("_engaged", PRIVATE_INSTANCE).SetValue(squadron, target);
                ((HealthStub)target.HealthModel).IsDestroyed = true;
                GameObject targetView = target.GetFacade<IEntityTransformFacade>().Transform.gameObject;
                _objects.Remove(targetView);
                UnityEngine.Object.DestroyImmediate(targetView);

                // No scheduler/order callback runs between target destruction and this frame.
                Assert.DoesNotThrow(squadron.Tick);

                Assert.That(orders.Current, Is.EqualTo(expectedOrder));
                Assert.That(typeof(Squadron).GetField("_engaged", PRIVATE_INSTANCE).GetValue(squadron), Is.Null);
                Assert.That(pilot.HasArrived, Is.True);
                Assert.That(weapon.ResetCount, Is.EqualTo(1));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(data);
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void IconAnchor_UsesReplicatedRootOnClientsAndSimulatedCentroidOnAuthority(bool isReplica)
        {
            const BindingFlags PRIVATE_INSTANCE = BindingFlags.Instance | BindingFlags.NonPublic;
            GameObject root = new GameObject("Squadron marker position");
            _objects.Add(root);
            Squadron squadron = root.AddComponent<Squadron>();
            SquadronIconComponent icon = root.AddComponent<SquadronIconComponent>();
            SquadronData data = ScriptableObject.CreateInstance<SquadronData>();
            try
            {
                var flight = new FlightStub(data);
                var pilot = new SquadronPilot(flight);
                pilot.Loiter(Vector3.zero);
                var marker = new BattleMarker(null, null, null, null, isSquadron: true);
                typeof(SquadronIconComponent).GetField("_marker", PRIVATE_INSTANCE).SetValue(icon, marker);
                typeof(SquadronIconComponent).GetField("_isReleased", PRIVATE_INSTANCE).SetValue(icon, false);
                typeof(Squadron).GetField("_orders", PRIVATE_INSTANCE).SetValue(squadron, new UnitOrderModel());
                typeof(Squadron).GetField("_flight", PRIVATE_INSTANCE).SetValue(squadron, flight);
                typeof(Squadron).GetField("_pilot", PRIVATE_INSTANCE).SetValue(squadron, pilot);
                typeof(Squadron).GetField("_icon", PRIVATE_INSTANCE).SetValue(squadron, icon);
                typeof(Squadron).GetField("_isReplica", PRIVATE_INSTANCE).SetValue(squadron, isReplica);
                typeof(Squadron).GetField("_replicaAnchor", PRIVATE_INSTANCE)
                    .SetValue(squadron, new SquadronReplicaAnchor(flight, pilot));
                typeof(Squadron).GetProperty("Data", PRIVATE_INSTANCE).SetValue(squadron, data);

                for (int frame = 1; frame <= 2; frame++)
                {
                    Vector3 replicatedPosition = new Vector3(frame * 1000f, 0f, 0f);
                    Vector3 simulatedPosition = -replicatedPosition;
                    // The receiver wrote the host pose after the preceding frame's local flight step.
                    flight.Centroid = replicatedPosition;
                    flight.StepCentroid = simulatedPosition;

                    squadron.Tick(0.1f);

                    Assert.That(flight.Centroid, Is.EqualTo(simulatedPosition),
                        "The visual flight simulation still advances.");
                    Assert.That(marker.Position, Is.EqualTo(isReplica ? replicatedPosition : simulatedPosition),
                        "The icon must use the correct position source on every frame.");
                }
            }
            finally
            {
                // The test owns an unregistered marker and does not initialize visibility subscriptions.
                typeof(SquadronIconComponent).GetField("_isReleased", PRIVATE_INSTANCE).SetValue(icon, true);
                UnityEngine.Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void IconSampling_FiringRevealRespectsEntityTeamCloakFogAndExpiry()
        {
            const BindingFlags PRIVATE_INSTANCE = BindingFlags.Instance | BindingFlags.NonPublic;
            GameObject root = new GameObject("Revealed squadron marker");
            _objects.Add(root);
            SquadronIconComponent icon = root.AddComponent<SquadronIconComponent>();
            PlayerRoster players = TestPlayers.CreateTeamGame();
            float clock = 0f;
            var vision = new VisionService(players, true, () => clock);
            var modifiers = new CombatModifiers();
            var fog = new FogStub();
            typeof(SquadronIconComponent).GetMethod("Construct", PRIVATE_INSTANCE).Invoke(icon, new object[]
            {
                vision, TestPlayers.CreateLocalPlayer(players), new SelectionModel(), TestPlayers.Enemy,
                null, null, 42L, modifiers, fog
            });
            var marker = (BattleMarker)typeof(SquadronIconComponent).GetField("_marker", PRIVATE_INSTANCE).GetValue(icon);

            marker.SampleVisibility();
            Assert.That(marker.IsVisible, Is.False, "There are no vision circles at the squadron point.");
            vision.Reveal(TestPlayers.Human, 43, 5f);
            vision.Reveal(TestPlayers.SecondEnemy, 42, 5f);
            marker.SampleVisibility();
            Assert.That(marker.IsVisible, Is.False, "Another entity or an opposing team's reveal must not expose this marker.");

            vision.Reveal(TestPlayers.Ally, 42, 5f);
            marker.SampleVisibility();
            Assert.That(marker.IsVisible, Is.True, "An allied firing reveal exposes the marker outside point vision.");
            modifiers.SetCloaked(true);
            marker.SampleVisibility();
            Assert.That(marker.IsVisible, Is.False, "Cloak wins over an active reveal.");
            modifiers.SetCloaked(false);
            marker.SampleVisibility();
            Assert.That(marker.IsVisible, Is.True);
            fog.IsHiddenByFog = true;
            marker.SampleVisibility();
            Assert.That(marker.IsVisible, Is.False, "A concealed hull must not contribute its marker.");
            fog.IsHiddenByFog = false;
            marker.SampleVisibility();
            Assert.That(marker.IsVisible, Is.True);

            clock = 5f;
            vision.Tick();
            marker.SampleVisibility();
            Assert.That(marker.IsVisible, Is.False, "The next marker sample removes an expired reveal.");
        }

        private sealed class AttackDataStub : IAttackDataFactory
        {
            public AttackData ConstructData(IEntity entity, HardPointType hardPointType = HardPointType.Any) => null;
            public AttackData ConstructHardPointData(IEntity entity, int hardPointId) =>
                throw new NotSupportedException();
        }

        private sealed class FogStub : IFogVisibilityFacade
        {
            public event Action<bool> VisibilityChanged { add { } remove { } }
            public bool IsHiddenByFog { get; set; }
        }

        private sealed class FlightStub : ISquadronFlightComponent
        {
            public FlightStub(IFighterFlightData data, int count = 0) { Data = data; Count = count; }
            public string Id => "flight";
            public IFighterFlightData Data { get; }
            public int Count { get; }
            public Vector3 Centroid { get; set; } = new Vector3(10f, 0f, 20f);
            public Vector3? StepCentroid { get; set; }
            public Vector3 Heading => Vector3.forward;
            public Vector3 FighterCentroid => Centroid;
            public bool IsAlive(int index) => true;
            public Vector3 GetPosition(int index) => Centroid;
            public Vector3 GetForward(int index) => Heading;
            public void Steer(int index, Vector3 target, float speed) { }
            public void SetSpeedCap(float cap) { }
            public void Shift(Vector3 offset) => Centroid += offset;
            public void Step(float deltaTime)
            {
                if (StepCentroid.HasValue) Centroid = StepCentroid.Value;
            }
            public void Respawn(Vector3 position, Quaternion rotation) => throw new NotSupportedException();
        }

        private sealed class WeaponSpy : IWeaponComponent
        {
            public int ResetCount { get; private set; }
            public string Id => "weapon";
            public float AttackDistance => throw new NotSupportedException();
            public TargetPreference PreferredTarget => throw new NotSupportedException();
            public float GetEngagementRange(ShipClass targetClass) => throw new NotSupportedException();
            public void AddTarget(AttackData attackData, AttackType attackType) { }
            public bool HasTarget(IHealthFacade healthFacade) => throw new NotSupportedException();
            public bool HasEnoughRange(float distance, float contactDistance, ShipClass targetClass) => throw new NotSupportedException();
            public bool IsWithinReach(float distance, float contactDistance, ShipClass targetClass) => throw new NotSupportedException();
            public bool MainBatteryReaches(IEntity target, float contactDistance, float reachFactor, bool isHolding) => throw new NotSupportedException();
            public bool CanUseSiegeApproach(IEntity target) => throw new NotSupportedException();
            public bool TryGetHardPointApproach(AttackData target, out Vector3 offset) =>
                throw new NotSupportedException();
            public void ResetTarget() { ResetCount++; }
            public void SetSpreadFire(bool spreads) { }
            public void Release() => throw new NotSupportedException();
        }

        private SquadronTargetSelector CreateSelector(ShipClass shipClass = ShipClass.Fighter, PlayerId? side = null)
        {
            PlayerRoster roster = TestPlayers.CreateTeamGame();
            return new SquadronTargetSelector(new SquadronTargetIndex(_locator, roster), _vision, roster,
                side ?? TestPlayers.Human, new SquadronHealthData { ShipClass = shipClass }, FreeFocusFireClaim.Instance);
        }

        private IEntity AddTarget(float distance, ShipClass shipClass = ShipClass.Fighter, PlayerId? owner = null,
            bool hasFootprint = false)
        {
            GameObject item = new GameObject("Target");
            _objects.Add(item);
            item.transform.position = Vector3.forward * distance;
            var facades = new List<IEntityFacade> { new EntityTransformFacade(item.transform), new CombatSpy() };
            if (hasFootprint)
                facades.Add(new ShipVisionFootprint(item.transform, _candidates.Count + 1, new[]
                {
                    new Vector2(-5f, -10f), new Vector2(5f, -10f), new Vector2(0f, 10f)
                }));
            Entity entity = new Entity(new HealthStub { ShipClass = shipClass }, _locator,
                facades.ToArray(),
                owner ?? TestPlayers.Enemy, _candidates.Count + 1, System.Array.Empty<IPooledEntityEvents>(),
                System.Array.Empty<IHangarLaunchEvents>());
            _locator.AddEntity(entity);
            _candidates.Add(entity);
            return entity;
        }

        private IEntity Guarded(IEntity fought)
        {
            GameObject item = new GameObject("Guarded");
            _objects.Add(item);
            return new Entity(new HealthStub { ShipClass = ShipClass.Frigate }, _locator,
                new IEntityFacade[] { new EntityTransformFacade(item.transform), new CombatObserverStub(fought) },
                TestPlayers.Human, 1000 + _objects.Count, System.Array.Empty<IPooledEntityEvents>(),
                System.Array.Empty<IHangarLaunchEvents>());
        }

        private sealed class CombatObserverStub : IUnitCombatObserverFacade
        {
            public CombatObserverStub(IEntity target) { Target = target; }
            public float WeaponRange => throw new NotSupportedException();
            public float RadarRange => throw new NotSupportedException();
            public IEntity Target { get; }
            public bool IsAttacking(IEntity target) => throw new NotSupportedException();
        }

        private static CombatSpy Combat(IEntity entity) => (CombatSpy)entity.GetFacade<ICombatModifiersFacade>();

        private sealed class RadarStub : IRadarComponent
        {
            public string Id => "radar";
            public UnityEngine.Rendering.ObservableList<IEntity> Enemies { get; } =
                new UnityEngine.Rendering.ObservableList<IEntity>();
            public RadarStub(IList<IEntity> candidates)
            {
                foreach (IEntity candidate in candidates) Enemies.Add(candidate);
            }
            public bool HasEnemy(IEntity entity) => Enemies.Contains(entity);
        }

        private sealed class CombatSpy : ICombatModifiersFacade
        {
            public CombatModifiers Value { get; } = new CombatModifiers();
            public int Reads { get; private set; }
            public CombatModifiers Modifiers { get { Reads++; return Value; } }
        }

        private sealed class VisionSpy : IVisionService
        {
            public event Action<PlayerId, long, bool> RevealChanged { add { } remove { } }
            public float FiringRevealSeconds => 5f;
            public bool IsRevealed(PlayerId viewer, long entityId) => false;
            public HashSet<Vector3> Hidden { get; } = new HashSet<Vector3>();
            public int Reads { get; private set; }
            public bool IsVisible(PlayerId viewer, Vector3 position) { Reads++; return !Hidden.Contains(position); }
            public bool IsVisible(PlayerId viewer, IVisionFootprintFacade footprint) { Reads++; return true; }
            public void Reveal(PlayerId viewer, long entityId, float duration) => throw new NotSupportedException();
            public bool FogEnabled => true;
            public bool IsFogLifted(PlayerId viewer) => false;
            public IReadOnlyList<OwnedCircle> Sources => throw new NotSupportedException();
            public void Register(PlayerId owner, Transform source, float radius) => throw new NotSupportedException();
            public void Unregister(Transform source) => throw new NotSupportedException();
            public bool IsAreaVisible(PlayerId viewer, Vector3 position, float radius) => throw new NotSupportedException();
        }

        private sealed class SquadronHealthData : ISquadronHealthData
        {
            public float LeaderHull => 0f;
            public float LeaderShields => 0f;
            public bool ProtectLeaderUntilEscortsLost => false;
            public ShipClass ShipClass { get; set; }
            public float MemberHull => 1f;
            public float MemberShields => 0f;
            public float ShieldRegenerateValue => 0f;
            public float ShieldRegenerateDelay => 0f;
            public float LaserShieldDamageMultiplier => 1f;
        }

        private sealed class HealthStub : IHealthModelObserver
        {
            public event Action OnDestroy { add { } remove { } }
            public event Action OnValueChanged { add { } remove { } }
            public ShipClass ShipClass { get; set; }
            public IReadOnlyList<IReadOnlyHardPointModel> HardPointModels => Array.Empty<HardPointModel>();
            public float Hull => 1f;
            public float HullPercentage => 1f;
            public float Shields => 0f;
            public float ShieldPercentage => 0f;
            public bool IsDestroyed { get; set; }
            public bool IsLostShieldGenerator => false;
            public bool HasUnits => !IsDestroyed;
            public bool HasLiveHardPoints => !IsDestroyed;
            public bool HasShields => false;
            public PlayerId Owner => TestPlayers.Enemy;
            public IHardPointModel[] GetShipUnits(HardPointType type) => Array.Empty<IHardPointModel>();
        }
    }
}
