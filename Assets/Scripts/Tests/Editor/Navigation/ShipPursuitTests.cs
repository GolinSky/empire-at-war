using System;
using System.Collections.Generic;
using System.Reflection;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Tests.Editor;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace EmpireAtWar.Tests.Movement
{
    [Category("Navigation")]
    public sealed class ShipPursuitTests
    {
        private GameObject _targetObject;
        private Target _target;
        private Movement _movement;
        private Weapon _weapon;
        private UnitOrderSettings _orderSettings;
        private readonly BattleClock _clock = new BattleClock(new SkirmishStateModel());

        [SetUp]
        public void SetUp()
        {
            _targetObject = new GameObject("Pursuit target");
            _targetObject.transform.position = new Vector3(500f, 0f, 0f);
            _target = new Target(_targetObject.transform);
            _movement = new Movement();
            _weapon = new Weapon();
            _clock.Restore(0f);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_targetObject);
            if (_orderSettings != null) Object.DestroyImmediate(_orderSettings);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Attack_CommitsLegDespiteTargetMotionAndOwnDetour(bool formation)
        {
            AttackTargetState state = new AttackTargetState(null, _weapon, _movement, FreeFocusFireClaim.Instance);
            state.SetData(_target, formation ? Vector3.forward * 20f : Vector3.zero,
                UnitOrderModel.NO_HARD_POINT);
            state.Tick(0.1f);
            Vector3 committed = _movement.Destination;

            _movement.CurrentPosition = new Vector3(100f, 0f, 200f);
            state.Tick(0.1f);
            _target.Transform.position = new Vector3(900f, 0f, 0f);
            for (int i = 0; i < 20; i++) state.Tick(0.1f);

            Assert.That(_movement.MoveCount, Is.EqualTo(1));
            Assert.That(_movement.Destination, Is.EqualTo(committed));
            _movement.FinishLeg();
            state.Tick(0.1f);
            Assert.That(_movement.MoveCount, Is.EqualTo(2));
            Assert.That(Vector3.Distance(_movement.Destination, _target.Transform.position),
                Is.EqualTo(65f).Within(0.001f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Attack_FormationReclosesFromCurrentSideAfterHolding(bool artillery)
        {
            _target.Transform.position = Vector3.right * (artillery ? 180f : 70f);
            if (!artillery)
                Assert.That(ShipEngagement.IsInRange(_movement, _weapon, _target, _target.Transform.position),
                    Is.True, "The normal weapon must start inside its 80 m engagement range.");
            var state = new AttackTargetState(null, _weapon, _movement, FreeFocusFireClaim.Instance,
                artillery ? new ArtilleryCapability(200f) : null);
            state.SetData(_target, Vector3.right * 20f, UnitOrderModel.NO_HARD_POINT);
            state.Tick(0.1f);
            Assert.That(_movement.HeldTarget, Is.SameAs(_target));
            Assert.That(_movement.MoveCount, Is.Zero);

            _target.Transform.position = Vector3.right * 500f;
            state.Tick(0.1f);

            Vector3 destination = Vector3.right * (artillery ? 320f : 435f);
            Assert.That(_movement.Destination, Is.EqualTo(destination));
            Assert.That(_movement.LastPreserveCourse, Is.True);
            _movement.CurrentPosition = Vector3.forward * 100f;
            state.Tick(0.1f);
            Assert.That(_movement.Destination, Is.EqualTo(destination));
            Assert.That(_movement.MoveCount, Is.EqualTo(1));

            state.SetData(new Target(_target.Transform) { Id = 2 }, Vector3.right * 20f,
                UnitOrderModel.NO_HARD_POINT);
            state.Tick(0.1f);
            Assert.That(_movement.Destination.x, Is.GreaterThan(_target.Transform.position.x),
                "A new target must retain the initial assigned formation approach.");
        }

        [Test]
        public void Runner_SameTargetReorderedKeepsHoldAndOnlyUpdatesSlot()
        {
            AbilityCaster caster = new AbilityCaster(_target, _movement, TestAbilities.BOOST_ENGINE_POWER);
            var abilityRelations = TestPlayers.CreateDuel();
            ShipAbilityService abilities = new ShipAbilityService(new AbilityFactory(new RecordingAbility()),
                abilityRelations, new VisionService(abilityRelations, false, () => 0f));
            try
            {
                _target.Transform.position = Vector3.right * 95f;
                UnitOrderModel orders = new UnitOrderModel();
                ShipStateMachine machine = new ShipStateMachine();
                Radar radar = new Radar();
                AttackTargetState attack = new AttackTargetState(null, _weapon, _movement, FreeFocusFireClaim.Instance);
                ShipOrderRunner runner = new ShipOrderRunner(_movement, _weapon, orders, machine,
                    new IdleState(_movement, _weapon, radar, new TargetGroupFactory(), new FakeShipThreats(), FreeFocusFireClaim.Instance, _clock), null, attack, null, null, null, null, abilities, caster, radar, null, new NoTeamContacts(), TestPlayers.Human, FreeFocusFireClaim.Instance, new UnitOrderGroups());
                runner.Start();
                runner.Attack(_target, Vector3.forward * 20f);
                runner.Tick(0.1f);
                Assert.That(_movement.HeldTarget, Is.SameAs(_target));

                runner.Attack(_target, Vector3.back * 20f);
                runner.Tick(0.1f);

                Assert.That(_movement.HeldTarget, Is.SameAs(_target), "The re-issued order must not cancel the hold.");
                Assert.That(_movement.MoveCount, Is.Zero);
                Assert.That(machine.CurrentState, Is.SameAs(attack));
                Assert.That(orders.Offset.Z, Is.EqualTo(-20f));
            }
            finally
            {
                abilities.Clear();
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Runner_GroupAttackApproachesAtSlowestPaceUntilInRangeOrNewOrder(bool reachRange)
        {
            AbilityCaster caster = new AbilityCaster(_target, _movement, TestAbilities.BOOST_ENGINE_POWER);
            var abilityRelations = TestPlayers.CreateDuel();
            ShipAbilityService abilities = new ShipAbilityService(new AbilityFactory(new RecordingAbility()),
                abilityRelations, new VisionService(abilityRelations, false, () => 0f));
            try
            {
                Radar radar = new Radar();
                AttackTargetState attack = new AttackTargetState(null, _weapon, _movement, FreeFocusFireClaim.Instance);
                ShipOrderRunner runner = new ShipOrderRunner(_movement, _weapon, new UnitOrderModel(),
                    new ShipStateMachine(), new IdleState(_movement, _weapon, radar, new TargetGroupFactory(), new FakeShipThreats(), FreeFocusFireClaim.Instance, _clock), null, attack, null, null, null,
                    null, abilities, caster, radar, null, new NoTeamContacts(), TestPlayers.Human, FreeFocusFireClaim.Instance, new UnitOrderGroups());
                PaceCluster pace = new PaceCluster();
                float slower = _movement.PaceSpeed * 0.8f;
                pace.Join(slower);
                runner.Start();

                runner.Attack(_target, Vector3.zero, pace);
                runner.Tick(0.1f);

                Assert.That(_movement.IsMoving, Is.True);
                Assert.That(_movement.SpeedCap, Is.EqualTo(slower));

                if (reachRange)
                {
                    _movement.FinishLeg();
                    _movement.CurrentPosition = _target.Transform.position + Vector3.left * 50f;
                    runner.Tick(0.1f);
                    Assert.That(_movement.HeldTarget, Is.SameAs(_target));
                }
                else runner.Stop();

                Assert.That(_movement.SpeedCap, Is.EqualTo(float.PositiveInfinity));
                Assert.That(pace.Pace, Is.EqualTo(float.PositiveInfinity), "The ship must have left the group.");
            }
            finally
            {
                abilities.Clear();
            }
        }

        [Test]
        public void MovePace_LagCorrectionStuckReleaseAndDoubleClickDrop()
        {
            AbilityCaster caster = new AbilityCaster(_target, _movement, TestAbilities.BOOST_ENGINE_POWER);
            var abilityRelations = TestPlayers.CreateDuel();
            ShipAbilityService abilities = new ShipAbilityService(new AbilityFactory(new RecordingAbility()),
                abilityRelations, new VisionService(abilityRelations, false, () => 0f));
            try
            {
                Radar radar = new Radar();
                NavigateState navigate = new NavigateState(_movement);
                ShipOrderRunner runner = new ShipOrderRunner(_movement, _weapon, new UnitOrderModel(),
                    new ShipStateMachine(), new IdleState(_movement, _weapon, radar, new TargetGroupFactory(), new FakeShipThreats(), FreeFocusFireClaim.Instance, _clock), navigate, null, null, null, null,
                    null, abilities, caster, radar, null, new NoTeamContacts(), TestPlayers.Human, FreeFocusFireClaim.Instance, new UnitOrderGroups());
                PaceClusterTuning tuning = PaceClusterTuning.Default;
                PaceCluster cluster = new PaceCluster(orderId: 1, issuePace: 20f, tuning: tuning);
                _movement.PaceSpeed = 30f;
                _movement.CurrentSpeed = 20f;
                Vector3 destination = new Vector3(1000f, 0f, 0f);
                // Partner is far behind so this ship leads by more than LeadTolerance.
                int partner = cluster.Join(20f, remaining: 1000f);
                _movement.CurrentPosition = new Vector3(500f, 0f, 0f);
                runner.Start();

                runner.MoveTo(destination, cluster);
                runner.Tick(0.1f);
                Assert.That(_movement.SpeedCap, Is.LessThan(20f), "Ship leading the cluster should slow down.");

                // Partner moves far ahead so this ship is behind and runs uncapped to catch up.
                cluster.Report(partner, 20f, remaining: 50f);
                runner.Tick(0.1f);
                Assert.That(_movement.SpeedCap, Is.EqualTo(float.PositiveInfinity), "Ship lagging behind should run uncapped.");

                // Re-issuing MoveTo the same destination with null pace (double right-click) drops pace immediately.
                cluster.Report(partner, 20f, remaining: 500f);
                runner.Tick(0.1f);
                Assert.That(_movement.SpeedCap, Is.EqualTo(20f));
                runner.MoveTo(destination, null);
                Assert.That(_movement.SpeedCap, Is.EqualTo(float.PositiveInfinity));
                Assert.That(cluster.MemberCount, Is.EqualTo(1));

                // Rejoin slow (turning/accelerating at the start of the order): not stuck, keeps the cluster pace.
                runner.MoveTo(destination, cluster);
                _movement.CurrentSpeed = 0f;
                runner.Tick(tuning.StuckDetachTime + 0.1f);
                Assert.That(_movement.SpeedCap, Is.EqualTo(20f), "A ship that has not started moving is not stuck.");
                Assert.That(cluster.MemberCount, Is.EqualTo(2));

                // Once moving, stopping again is stuck: releases cap immediately and detaches after StuckDetachTime.
                _movement.CurrentSpeed = 20f;
                runner.Tick(0.1f);
                _movement.CurrentSpeed = 0f;
                runner.Tick(1f);
                Assert.That(_movement.SpeedCap, Is.EqualTo(float.PositiveInfinity));
                Assert.That(cluster.MemberCount, Is.EqualTo(2));
                runner.Tick(tuning.StuckDetachTime + 0.1f);
                Assert.That(cluster.MemberCount, Is.EqualTo(1));
            }
            finally
            {
                abilities.Clear();
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Attack_TargetKilled_PicksInReachContactAndAttackMovesToItWhenItLeaves(bool formation)
        {
            GameObject deadObject = new GameObject("Dead enemy");
            GameObject fighterObject = new GameObject("Near fighter");
            GameObject capitalObject = new GameObject("Far capital");
            AbilityCaster caster = new AbilityCaster(_target, _movement, TestAbilities.BOOST_ENGINE_POWER);
            var abilityRelations = TestPlayers.CreateDuel();
            ShipAbilityService abilities = new ShipAbilityService(new AbilityFactory(new RecordingAbility()),
                abilityRelations, new VisionService(abilityRelations, false, () => 0f));
            try
            {
                deadObject.transform.position = new Vector3(0f, 0f, 150f);
                fighterObject.transform.position = new Vector3(0f, 0f, 80f);
                capitalObject.transform.position = new Vector3(0f, 0f, 900f);
                Target dead = new Target(deadObject.transform) { Id = 2 };
                dead.Health.IsDestroyed = true;
                Target fighter = new Target(fighterObject.transform) { Id = 3 };
                fighter.Health.ShipClass = ShipClass.Fighter;
                Target capital = new Target(capitalObject.transform) { Id = 4 };
                Radar radar = new Radar();
                radar.Enemies.Add(dead);
                radar.Enemies.Add(fighter);
                radar.Enemies.Add(capital);
                UnitOrderModel orders = new UnitOrderModel();
                ShipStateMachine machine = new ShipStateMachine();
                AttackTargetState attack = new AttackTargetState(null, _weapon, _movement, FreeFocusFireClaim.Instance);
                AttackMoveState attackMove = new AttackMoveState(_movement, _weapon, radar, new FakeShipThreats(), _clock);
                ShipOrderRunner runner = new ShipOrderRunner(_movement, _weapon, orders, machine,
                    new IdleState(_movement, _weapon, radar, new TargetGroupFactory(), new FakeShipThreats(), FreeFocusFireClaim.Instance, _clock), null, attack, attackMove, null, null, null, abilities, caster, radar, null, new NoTeamContacts(), TestPlayers.Human, FreeFocusFireClaim.Instance, new UnitOrderGroups());
                runner.Start();
                Vector3 offset = formation ? Vector3.forward * 20f : Vector3.zero;
                runner.Attack(_target, offset);

                _target.Health.IsDestroyed = true;
                runner.Tick(0.1f);

                Assert.That(orders.Current, Is.EqualTo(UnitOrderType.Attack));
                Assert.That(orders.Target, Is.SameAs(fighter));
                Assert.That(machine.CurrentState, Is.SameAs(attack));
                runner.Tick(0.1f);
                Assert.That(_movement.IsMoving, Is.False);

                // Out of the held reach: the ship follows the fight to engagement range (100 on the fake weapon).
                fighterObject.transform.position = Vector3.forward * 300f;
                runner.Tick(0.1f);
                Assert.That(orders.Current, Is.EqualTo(UnitOrderType.AttackMove), "No idle ship after the target leaves.");
                Assert.That(machine.CurrentState, Is.SameAs(attackMove));
                Assert.That(_movement.IsMoving, Is.True);
                Assert.That(_movement.Destination.z, Is.EqualTo(200f).Within(0.01f));
            }
            finally
            {
                abilities.Clear();
                Object.DestroyImmediate(deadObject);
                Object.DestroyImmediate(fighterObject);
                Object.DestroyImmediate(capitalObject);
            }
        }

        // Battle 2026-12-01 19:07: a Heavy Dreadnought chained attacks onto Vultures and Coyotes after each kill.
        [Test]
        public void Attack_TargetKilled_AShipThatIsNotAnEscortNeverTakesASquadronNext()
        {
            GameObject fighterObject = new GameObject("Near fighter");
            AbilityCaster caster = new AbilityCaster(_target, _movement, TestAbilities.BOOST_ENGINE_POWER)
                { PicksStrikecraft = false };
            var abilityRelations = TestPlayers.CreateDuel();
            ShipAbilityService abilities = new ShipAbilityService(new AbilityFactory(new RecordingAbility()),
                abilityRelations, new VisionService(abilityRelations, false, () => 0f));
            try
            {
                fighterObject.transform.position = new Vector3(0f, 0f, 80f);
                Target fighter = new Target(fighterObject.transform) { Id = 3 };
                fighter.Health.ShipClass = ShipClass.Fighter;
                Radar radar = new Radar();
                radar.Enemies.Add(fighter);
                UnitOrderModel orders = new UnitOrderModel();
                ShipStateMachine machine = new ShipStateMachine();
                AttackTargetState attack = new AttackTargetState(null, _weapon, _movement, FreeFocusFireClaim.Instance);
                AttackMoveState attackMove = new AttackMoveState(_movement, _weapon, radar, new FakeShipThreats(), _clock);
                ShipOrderRunner runner = new ShipOrderRunner(_movement, _weapon, orders, machine,
                    new IdleState(_movement, _weapon, radar, new TargetGroupFactory(), new FakeShipThreats(), FreeFocusFireClaim.Instance, _clock), null, attack, attackMove, null, null, null, abilities, caster, radar, null, new NoTeamContacts(), TestPlayers.Human, FreeFocusFireClaim.Instance, new UnitOrderGroups());
                runner.Start();
                runner.Attack(_target, Vector3.zero);

                _target.Health.IsDestroyed = true;
                runner.Tick(0.1f);

                Assert.That(orders.Target, Is.Not.SameAs(fighter), "Squadrons are left to the guns.");
                Assert.That(orders.Current, Is.EqualTo(UnitOrderType.AttackMove));
            }
            finally
            {
                abilities.Clear();
                Object.DestroyImmediate(fighterObject);
            }
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        public void Attack_StalledApproachRetriesAlternateBearingsWithoutPreservingCourse(bool formation, bool failsImmediately)
        {
            _movement.FailMoves = failsImmediately;
            AttackTargetState state = new AttackTargetState(null, _weapon, _movement, FreeFocusFireClaim.Instance);
            state.SetData(_target, formation ? Vector3.forward * 20f : Vector3.zero,
                UnitOrderModel.NO_HARD_POINT);
            state.Tick(0.1f);
            _movement.Stop();
            _movement.FailMoves = true;
            state.Tick(0.25f);
            Assert.That(_movement.MoveCount, Is.EqualTo(1));

            for (int i = 0; i < 4; i++)
            {
                state.Tick(i == 0 ? 0.25f : 0.5f);
                float angle = 20f * (i / 2 + 1) * (i % 2 == 0 ? 1f : -1f);
                Vector3 bearing = formation ? Vector3.forward : Vector3.left;
                Vector3 expected = _target.Transform.position + Quaternion.AngleAxis(angle, Vector3.up) * bearing * 65f;
                Assert.That(Vector3.Distance(_movement.Destination, expected), Is.LessThan(0.001f));
                Assert.That(_movement.LastPreserveCourse, Is.False);
                Assert.That(_movement.MoveCount, Is.EqualTo(i + 2));
                Assert.That(state.IsComplete, Is.False);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Attack_ProgressResetsStalledBearingAttempts(bool formation)
        {
            _movement.FailMoves = true;
            AttackTargetState state = new AttackTargetState(null, _weapon, _movement, FreeFocusFireClaim.Instance);
            state.SetData(_target, formation ? Vector3.forward * 20f : Vector3.zero,
                UnitOrderModel.NO_HARD_POINT);
            state.Tick(0.1f);
            state.Tick(0.5f);
            state.Tick(0.5f);
            _movement.FailMoves = false;
            state.Tick(0.5f);
            _movement.CurrentPosition = new Vector3(100f, 0f, 0f);
            state.Tick(0.1f);
            _movement.Stop();
            _movement.FailMoves = true;
            state.Tick(0.1f);
            state.Tick(0.5f);

            Vector3 bearing = formation ? Vector3.forward : Vector3.left;
            Vector3 expected = _target.Transform.position + Quaternion.AngleAxis(20f, Vector3.up) * bearing * 65f;
            Assert.That(Vector3.Distance(_movement.Destination, expected), Is.LessThan(0.001f));
            Assert.That(_movement.LastPreserveCourse, Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Attack_NewTargetOrExitResetsStalledBearingAttempts(bool exit)
        {
            _movement.FailMoves = true;
            AttackTargetState state = new AttackTargetState(null, _weapon, _movement, FreeFocusFireClaim.Instance);
            state.SetData(_target);
            state.Tick(0.1f);
            state.Tick(0.5f);
            state.Tick(0.5f);

            if (exit) state.Exit();
            else state.SetData(new Target(_target.Transform) { Id = 2 });
            state.Tick(0.1f);
            state.Tick(0.5f);

            Vector3 expected = _target.Transform.position + Quaternion.AngleAxis(20f, Vector3.up) * Vector3.left * 65f;
            Assert.That(Vector3.Distance(_movement.Destination, expected), Is.LessThan(0.001f));
            Assert.That(_movement.LastPreserveCourse, Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Attack_StalledShipInRangeDoesNotRetry(bool formation)
        {
            _movement.FailMoves = true;
            AttackTargetState state = new AttackTargetState(null, _weapon, _movement, FreeFocusFireClaim.Instance);
            state.SetData(_target, formation ? Vector3.forward * 20f : Vector3.zero,
                UnitOrderModel.NO_HARD_POINT);
            state.Tick(0.1f);
            _target.Transform.position = new Vector3(70f, 0f, 0f);
            state.Tick(0.5f);
            state.Tick(0.5f);

            Assert.That(_movement.MoveCount, Is.EqualTo(1));
            Assert.That(_movement.IsMoving, Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Attack_ClosesInsideOversizedHullUntilAWeaponReaches(bool formation)
        {
            _target.Health.ShipClass = ShipClass.BattleCruiser;
            _target.HasHealthFacade = true;
            _target.NavigationRadius = 550f;
            _weapon.HardPointApproach = Vector3.right * 200f;
            AttackTargetState state = new AttackTargetState(new TargetGroupFactory(), _weapon, _movement, FreeFocusFireClaim.Instance,
                new ArtilleryCapability(100f));
            state.SetData(_target, formation ? Vector3.forward * 20f : Vector3.zero,
                UnitOrderModel.NO_HARD_POINT);

            state.Enter();

            Assert.That(_movement.IsMoving, Is.True);
            Assert.That(_movement.Destination, Is.EqualTo(Vector3.right * 200f));
            _movement.CurrentPosition = Vector3.right * 180f;
            _weapon.HardPointApproach = Vector3.zero;
            state.Tick(0.1f);
            Assert.That(_movement.IsMoving, Is.False);
            Assert.That(_movement.MoveCount, Is.EqualTo(1));

            _weapon.HardPointApproach = Vector3.right * 50f;
            state.Tick(0.1f);
            Assert.That(_movement.Destination, Is.EqualTo(Vector3.right * 230f));
        }

        [Test]
        public void Attack_HardPointScanIsBoundedWhileMovingAndStillDetectsRangeEntry()
        {
            AttackTargetState state = StartOversizedHullApproach();
            _weapon.HardPointApproach = Vector3.zero;

            for (int i = 0; i < 4; i++) state.Tick(0.02f);

            Assert.That(_weapon.HardPointApproachCalls, Is.EqualTo(1));
            Assert.That(_movement.IsMoving, Is.True);
            Assert.That(_movement.MoveCount, Is.EqualTo(1));
            state.Tick(0.021f);
            Assert.That(_weapon.HardPointApproachCalls, Is.EqualTo(2));
            Assert.That(_movement.IsMoving, Is.False);
        }

        [Test]
        public void Attack_HardPointApproachArrivalBypassesScanInterval()
        {
            AttackTargetState state = StartOversizedHullApproach();
            _movement.FinishLeg();
            _weapon.HardPointApproach = Vector3.zero;

            state.Tick(0.001f);

            Assert.That(_weapon.HardPointApproachCalls, Is.EqualTo(2));
            Assert.That(_movement.IsMoving, Is.False);
            Assert.That(_movement.MoveCount, Is.EqualTo(1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Attack_HardPointScanStaysBoundedWhileTargetMoves(bool rotation)
        {
            AttackTargetState state = StartOversizedHullApproach();
            _weapon.HardPointApproach = Vector3.zero;

            for (int i = 0; i < 4; i++)
            {
                if (rotation) _target.Transform.rotation *= Quaternion.Euler(0f, 5f, 0f);
                else _target.Transform.position += Vector3.right;
                state.Tick(0.02f);
            }

            Assert.That(_weapon.HardPointApproachCalls, Is.EqualTo(1),
                "A moving target must not force a full mount scan on every frame of a committed leg.");
            Assert.That(_movement.IsMoving, Is.True);
            state.Tick(0.021f);
            Assert.That(_weapon.HardPointApproachCalls, Is.EqualTo(2));
            Assert.That(_movement.IsMoving, Is.False, "Mount-range entry is still detected within one interval.");
        }

        [Test]
        public void Attack_NewHardPointTargetBypassesScanInterval()
        {
            AttackTargetState state = StartOversizedHullApproach();
            var next = new Target(_target.Transform) { Id = 2, HasHealthFacade = true, NavigationRadius = 550f };
            next.Health.ShipClass = ShipClass.BattleCruiser;
            _weapon.HardPointApproach = Vector3.zero;

            state.SetData(next);
            state.Enter();

            Assert.That(_weapon.HardPointApproachCalls, Is.EqualTo(2));
            Assert.That(_movement.IsMoving, Is.False);
        }

        private AttackTargetState StartOversizedHullApproach()
        {
            _target.Health.ShipClass = ShipClass.BattleCruiser;
            _target.HasHealthFacade = true;
            _target.NavigationRadius = 550f;
            _weapon.HardPointApproach = Vector3.right * 200f;
            var state = new AttackTargetState(new TargetGroupFactory(), _weapon, _movement, FreeFocusFireClaim.Instance);
            state.SetData(_target);
            state.Enter();
            return state;
        }

        // The ship stays at the origin. Engagement range of the fake weapon is 100: a target dying at 500 leaves it
        // short, so it closes to 400; one at 80 is already in reach.
        [TestCase(500f, 400f, true)]
        [TestCase(80f, 0f, false)]
        public void Attack_TargetKilledWithNothingInReach_AttackMovesToFiringRangeOfTheFight(float targetX,
            float expectedX, bool moves)
        {
            _target.Transform.position = Vector3.right * targetX;
            AbilityCaster caster = new AbilityCaster(_target, _movement, TestAbilities.BOOST_ENGINE_POWER);
            var abilityRelations = TestPlayers.CreateDuel();
            ShipAbilityService abilities = new ShipAbilityService(new AbilityFactory(new RecordingAbility()),
                abilityRelations, new VisionService(abilityRelations, false, () => 0f));
            Radar radar = new Radar();
            UnitOrderModel orders = new UnitOrderModel();
            ShipStateMachine machine = new ShipStateMachine();
            IdleState idle = new IdleState(_movement, _weapon, radar, new TargetGroupFactory(), new FakeShipThreats(), FreeFocusFireClaim.Instance, _clock);
            AttackMoveState attackMove = new AttackMoveState(_movement, _weapon, radar, new FakeShipThreats(), _clock);
            ShipOrderRunner runner = new ShipOrderRunner(_movement, _weapon, orders, machine,
                idle, null, new AttackTargetState(null, _weapon, _movement, FreeFocusFireClaim.Instance), attackMove, null, null, null, abilities, caster, radar, null, new NoTeamContacts(), TestPlayers.Human, FreeFocusFireClaim.Instance, new UnitOrderGroups());
            runner.Start();
            runner.Attack(_target, Vector3.zero);
            _movement.FinishLeg();
            int plans = _movement.MoveCount;

            _target.Health.IsDestroyed = true;
            runner.Tick(0.1f);

            Assert.That(orders.Current, Is.EqualTo(UnitOrderType.AttackMove), "No idle back line after the kill.");
            Assert.That(machine.CurrentState, Is.SameAs(attackMove));
            Assert.That(_movement.MoveCount, Is.EqualTo(moves ? plans + 1 : plans));
            if (moves)
                Assert.That(_movement.Destination.x, Is.EqualTo(expectedX).Within(0.01f),
                    "The ship closes to engagement range of where the target died, on its own bearing.");
            Assert.That(_weapon.SpreadsFire, Is.True);
            abilities.Clear();
        }

        // The ship stays at the origin; engagement range of the fake weapon is 100. Idle never gives itself an order.
        [TestCase(ShipClass.Capital)]
        [TestCase(ShipClass.Fighter)]
        public void AttackMove_EndedThenAnEnemyAppearsBeyondReach_StaysIdle(ShipClass enemyClass)
        {
            ShipOrderRunner runner = CreateFightWatchRunner(out Radar radar, out UnitOrderModel orders,
                out ShipAbilityService abilities);
            try
            {
                _target.Transform.position = Vector3.right * 500f;
                _target.Health.ShipClass = enemyClass;
                radar.Enemies.Add(_target);
                for (int i = 0; i < 10; i++) runner.Tick(0.5f);

                Assert.That(orders.Current, Is.EqualTo(UnitOrderType.None));
                Assert.That(_movement.IsMoving, Is.False);
            }
            finally { abilities.Clear(); }
        }

        [Test]
        public void AttackMove_EndedThenStopped_StaysPutWhenAnEnemyAppears()
        {
            ShipOrderRunner runner = CreateFightWatchRunner(out Radar radar, out UnitOrderModel orders,
                out ShipAbilityService abilities);
            try
            {
                runner.Stop();
                _target.Transform.position = Vector3.right * 500f;
                radar.Enemies.Add(_target);
                runner.Tick(0.6f);

                Assert.That(orders.Current, Is.EqualTo(UnitOrderType.None), "A stopped ship never orders itself.");
                Assert.That(_movement.IsMoving, Is.False);
            }
            finally { abilities.Clear(); }
        }

        // The state has held this target past the facing dwell: the hull already turns to it.
        private static void SettleFacing(IShipState state, IEntity target) =>
            ((ShipFacingDwell)state.GetType().GetField("_facingDwell", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(state)).Advance(target, ShipEngagement.FACING_DWELL_SECONDS);

        // A runner whose attack-move on its own spot has just ended with no enemy reported.
        private ShipOrderRunner CreateFightWatchRunner(out Radar radar, out UnitOrderModel orders,
            out ShipAbilityService abilities)
        {
            AbilityCaster caster = new AbilityCaster(_target, _movement, TestAbilities.BOOST_ENGINE_POWER);
            var abilityRelations = TestPlayers.CreateDuel();
            abilities = new ShipAbilityService(new AbilityFactory(new RecordingAbility()),
                abilityRelations, new VisionService(abilityRelations, false, () => 0f));
            radar = new Radar();
            orders = new UnitOrderModel();
            ShipStateMachine machine = new ShipStateMachine();
            IdleState idle = new IdleState(_movement, _weapon, radar, new TargetGroupFactory(), new FakeShipThreats(), FreeFocusFireClaim.Instance, _clock);
            AttackMoveState attackMove = new AttackMoveState(_movement, _weapon, radar, new FakeShipThreats(), _clock);
            ShipOrderRunner runner = new ShipOrderRunner(_movement, _weapon, orders, machine,
                idle, null, new AttackTargetState(null, _weapon, _movement, FreeFocusFireClaim.Instance), attackMove, null, null, null, abilities, caster, radar, null, new NoTeamContacts(), TestPlayers.Human, FreeFocusFireClaim.Instance, new UnitOrderGroups());
            runner.Start();
            runner.AttackMoveTo(Vector3.zero, new AttackMoveEngagement());
            typeof(AttackMoveState).GetField("_nextSearchTime", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(attackMove, float.NegativeInfinity);
            runner.Tick(0.1f);
            Assert.That(orders.Current, Is.EqualTo(UnitOrderType.None), "Setup: the attack-move ended.");
            Assert.That(machine.CurrentState, Is.SameAs(idle));
            return runner;
        }

        [Test]
        public void FindNearestEnemy_PrefersThePreviousTargetClassOverANearerContact()
        {
            GameObject nearObject = new GameObject("Near frigate");
            GameObject farObject = new GameObject("Far corvette");
            try
            {
                nearObject.transform.position = new Vector3(0f, 0f, 200f);
                farObject.transform.position = new Vector3(0f, 0f, 800f);
                Target near = new Target(nearObject.transform) { Id = 2 };
                near.Health.ShipClass = ShipClass.Frigate;
                Target far = new Target(farObject.transform) { Id = 3 };
                far.Health.ShipClass = ShipClass.Corvette;
                IEntity[] candidates = { near, far };

                Assert.That(ShipEngagement.FindNearestEnemy(candidates, _movement, _weapon), Is.SameAs(near));
                Assert.That(ShipEngagement.FindNearestEnemy(candidates, _movement, _weapon, ShipClass.Corvette),
                    Is.SameAs(far));
            }
            finally
            {
                Object.DestroyImmediate(nearObject);
                Object.DestroyImmediate(farObject);
            }
        }

        [Test]
        public void Attack_TargetClosesRange_StopsWithoutAnotherPlan()
        {
            AttackTargetState state = new AttackTargetState(null, _weapon, _movement, FreeFocusFireClaim.Instance);
            state.SetData(_target);
            state.Tick(0.1f);
            _target.Transform.position = new Vector3(95f, 0f, 0f);
            state.Tick(0.1f);

            Assert.That(_movement.IsMoving, Is.False);
            Assert.That(_movement.MoveCount, Is.EqualTo(1));
            Assert.That(_movement.LookTarget, Is.SameAs(_target));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Attack_ArtilleryUsesLauncherRingOnlyForApproach(bool formation)
        {
            ArtilleryCapability artillery = new ArtilleryCapability(200f);
            AttackTargetState state = new AttackTargetState(null, _weapon, _movement, FreeFocusFireClaim.Instance, artillery);
            Vector3 offset = formation ? Vector3.forward * 20f : Vector3.zero;
            state.SetData(_target, offset, UnitOrderModel.NO_HARD_POINT);

            state.Tick(0.1f);

            Vector3 bearing = formation ? Vector3.forward : Vector3.left;
            Assert.That(_movement.Destination, Is.EqualTo(_target.Transform.position + bearing * 180f));
            _movement.CurrentPosition = _movement.Destination;
            _target.Transform.position -= bearing * 18f;
            for (int i = 0; i < 10; i++) state.Tick(0.1f);
            Assert.That(_movement.MoveCount, Is.EqualTo(1));
            Assert.That(_movement.IsMoving, Is.False);

            _target.Transform.position += bearing * 40f;
            state.Tick(0.1f);
            Assert.That(_movement.MoveCount, Is.EqualTo(1));

            _target.Transform.position -= bearing * 100f;
            state.Tick(0.1f);

            Assert.That(_movement.MoveCount, Is.EqualTo(2));
            Assert.That(_movement.Destination, Is.EqualTo(_target.Transform.position + bearing * 180f));
        }

        [Test]
        public void Attack_HoldsAnywhereInReachAndResumesOnlyBeyondIt()
        {
            _target.Transform.position = Vector3.right * 95f;
            Assert.That(ShipEngagement.IsInRange(_movement, _weapon, _target, _target.Transform.position), Is.False,
                "95 m is outside the 80 m pursuit stop distance but inside the 100 m reach.");
            AttackTargetState state = new AttackTargetState(null, _weapon, _movement, FreeFocusFireClaim.Instance);
            state.SetData(_target);

            state.Tick(0.1f);

            Assert.That(_movement.HeldTarget, Is.SameAs(_target));
            Assert.That(_movement.MoveCount, Is.Zero);

            _target.Transform.position = Vector3.right * 150f;
            state.Tick(0.1f);

            Assert.That(_movement.MoveCount, Is.EqualTo(1));
        }

        [Test]
        public void Attack_SameTargetNewSlotKeepsHold()
        {
            _target.Transform.position = Vector3.right * 95f;
            AttackTargetState state = new AttackTargetState(null, _weapon, _movement, FreeFocusFireClaim.Instance);
            state.SetData(_target, Vector3.forward * 20f, UnitOrderModel.NO_HARD_POINT);
            state.Tick(0.1f);

            state.SetData(_target, Vector3.back * 20f, UnitOrderModel.NO_HARD_POINT);
            state.Tick(0.1f);

            Assert.That(_movement.MoveCount, Is.Zero);
            Assert.That(_movement.HeldTarget, Is.SameAs(_target));
        }

        [Test]
        public void Attack_ArtilleryRangeRevisionReplacesCommittedLegAndLastLauncherLossRestoresOrdinaryAttack()
        {
            ArtilleryCapability artillery = new ArtilleryCapability(200f);
            AttackTargetState state = new AttackTargetState(null, _weapon, _movement, FreeFocusFireClaim.Instance, artillery);
            state.SetData(_target);
            state.Tick(0.1f);

            artillery.SetReach(60f);
            state.Tick(0.1f);

            Assert.That(_movement.MoveCount, Is.EqualTo(2));
            Assert.That(_movement.Destination.x, Is.EqualTo(446f).Within(0.001f));

            artillery.SetReach(0f);
            state.Tick(0.1f);

            Assert.That(_movement.MoveCount, Is.EqualTo(3));
            Assert.That(_movement.Destination.x, Is.EqualTo(435f).Within(0.001f));
        }

        [Test]
        public void Attack_ArtilleryBlockedApproachRetriesAtIntervalsAndWaitsForTargetToMove()
        {
            ArtilleryCapability artillery = new ArtilleryCapability(200f);
            AttackTargetState state = new AttackTargetState(null, _weapon, _movement, FreeFocusFireClaim.Instance, artillery);
            _movement.FailMoves = true;
            state.SetData(_target);
            state.Tick(0.1f);
            Vector3 firstDestination = _movement.Destination;

            state.Tick(0.25f);
            Assert.That(_movement.MoveCount, Is.EqualTo(1));
            state.Tick(0.25f);
            Assert.That(_movement.Destination, Is.Not.EqualTo(firstDestination));
            Assert.That(_movement.LastPreserveCourse, Is.False);
            for (int i = 0; i < 20; i++) state.Tick(0.5f);
            Assert.That(_movement.MoveCount, Is.EqualTo(7));

            _target.Transform.position += Vector3.right * 25f;
            state.Tick(0.5f);

            Assert.That(_movement.MoveCount, Is.EqualTo(8));
            Assert.That(_movement.Destination.x, Is.EqualTo(345f).Within(0.001f));
        }

        [TestCase(100f, 150f, 200f)]
        [TestCase(199f, 0f, 200f)]
        [TestCase(95f, 0f, 60f)]
        public void Attack_ArtilleryHoldsAtAnyFiringReach(float distance, float hullRadius, float launcherRange)
        {
            ArtilleryCapability artillery = new ArtilleryCapability(launcherRange);
            AttackTargetState state = new AttackTargetState(null, _weapon, _movement, FreeFocusFireClaim.Instance, artillery);
            _target.Transform.position = Vector3.right * distance;
            _target.HullRadius = hullRadius;
            state.SetData(_target);

            state.Tick(0.1f);

            Assert.That(_movement.MoveCount, Is.EqualTo(0));
            Assert.That(_movement.LookTarget, Is.SameAs(_target));
        }


        [Test]
        public void Attack_StationIsMeasuredToItsNearestStandingHardPoint()
        {
            // The station center is 500 away; the guns reach 100 and a flying ship stops at 80. Hardpoints nearer than
            // the standing one are destroyed or not installed yet, so only the one at x = 150 counts.
            AttackTargetState state = new AttackTargetState(null, _weapon, _movement, FreeFocusFireClaim.Instance);
            _target.IsStructure = true;
            _target.HardPoints = new StationHardPoints(
                new StationHardPoint(new Vector3(90f, 0f, 0f)) { IsDestroyed = true },
                new StationHardPoint(new Vector3(95f, 0f, 0f)) { IsInstalled = false },
                new StationHardPoint(new Vector3(150f, 0f, 0f)));
            _movement.CurrentPosition = new Vector3(40f, 0f, 0f);
            state.SetData(_target);

            state.Tick(0.1f);
            Assert.That(_movement.MoveCount, Is.EqualTo(1), "110 from the standing hardpoint: still closing.");

            _movement.CurrentPosition = new Vector3(50f, 0f, 0f);
            state.Tick(0.1f);
            Assert.That(_movement.HeldTarget, Is.Null, "100 from the hardpoint, the edge of reach: it flies on.");

            _movement.CurrentPosition = new Vector3(70f, 0f, 0f);
            state.Tick(0.1f);

            Assert.That(_movement.HeldTarget, Is.SameAs(_target), "80 from the hardpoint, 430 from the center.");
            Assert.That(_movement.LookTarget, Is.SameAs(_target));
        }

        // Battle 2026-12-23: ships ordered onto a Golan III held where 0-1 of its hardpoints were in reach.
        [Test]
        public void Attack_StructureAtTheEdgeOfReach_ClosesInOnceAndHoldsWhereItsLegEnds()
        {
            AttackTargetState state = new AttackTargetState(null, _weapon, _movement, FreeFocusFireClaim.Instance);
            _target.IsStructure = true;
            _movement.CurrentPosition = new Vector3(405f, 0f, 0f);
            state.SetData(_target);

            state.Tick(0.1f);
            Assert.That(_movement.MoveCount, Is.EqualTo(1), "95 from it: in reach, still not at firing distance.");
            Assert.That(_movement.HeldTarget, Is.Null);

            // The ring is crowded: the leg ends at 90, short of firing distance.
            _movement.CurrentPosition = new Vector3(410f, 0f, 0f);
            _movement.Stop();
            for (int i = 0; i < 50; i++) state.Tick(0.1f);

            Assert.That(_movement.HeldTarget, Is.SameAs(_target));
            Assert.That(_movement.MoveCount, Is.EqualTo(1), "Its guns reach: no more tries.");
        }

        [Test]
        public void Attack_HeldShipClosesInOnceTheNearHardPointsOfAStructureAreDestroyed()
        {
            AttackTargetState state = new AttackTargetState(null, _weapon, _movement, FreeFocusFireClaim.Instance);
            StationHardPoint near = new StationHardPoint(new Vector3(450f, 0f, 0f));
            _target.IsStructure = true;
            _target.HardPoints = new StationHardPoints(near, new StationHardPoint(new Vector3(475f, 0f, 0f)));
            _movement.CurrentPosition = new Vector3(370f, 0f, 0f);
            state.SetData(_target);
            state.Tick(0.1f);
            Assert.That(_movement.HeldTarget, Is.SameAs(_target));
            Assert.That(_movement.MoveCount, Is.Zero);

            near.IsDestroyed = true;
            state.Tick(0.1f);

            Assert.That(_movement.IsMoving, Is.True, "105 from the next hardpoint: out of reach, inside the leave margin.");
            Assert.That(Vector3.Distance(_movement.Destination, _target.Transform.position), Is.LessThan(80f));
        }

        [Test]
        public void AttackMove_StoppedShipClosesOnAStructureOnceItsNearHardPointsAreDestroyed()
        {
            StationHardPoint near = new StationHardPoint(new Vector3(450f, 0f, 0f));
            _target.IsStructure = true;
            _target.HardPoints = new StationHardPoints(near, new StationHardPoint(new Vector3(475f, 0f, 0f)));
            _movement.CurrentPosition = new Vector3(370f, 0f, 0f);
            Radar radar = new Radar();
            radar.Enemies.Add(_target);
            AttackMoveState state = new AttackMoveState(_movement, _weapon, radar, new FakeShipThreats(), _clock);
            // The slot lies behind the ship, farther from the structure.
            state.SetData(Vector3.zero, new AttackMoveEngagement());
            state.Enter();
            Assert.That(_movement.IsMoving, Is.False, "At firing distance: it fights from here.");
            _clock.Restore(1f);
            state.Tick(0.1f);
            Assert.That(_movement.MoveCount, Is.Zero);

            near.IsDestroyed = true;
            _clock.Restore(2f);
            state.Tick(0.1f);

            Assert.That(_movement.IsMoving, Is.True);
            Assert.That(Vector3.Distance(_movement.Destination, _target.Transform.position), Is.LessThan(80f),
                "On to the structure, not back to the slot.");
            state.Exit();
        }

        [Test]
        public void AttackMove_ArrivedAtTheEdgeOfReachOfAStructure_ClosesInOnce()
        {
            _target.IsStructure = true;
            _movement.CurrentPosition = new Vector3(405f, 0f, 0f);
            Radar radar = new Radar();
            radar.Enemies.Add(_target);
            AttackMoveState state = new AttackMoveState(_movement, _weapon, radar, new FakeShipThreats(), _clock);
            state.SetData(_movement.CurrentPosition, new AttackMoveEngagement());
            state.Enter();

            // The first try does not move the ship: the way is blocked.
            for (int i = 1; i <= 30; i++)
            {
                _clock.Restore(i);
                state.Tick(1f);
                if (_movement.IsMoving) _movement.Stop();
            }

            Assert.That(_movement.MoveCount, Is.GreaterThan(0), "95 from it: in reach, not at firing distance.");
            Assert.That(_movement.MoveCount, Is.LessThan(5), "A blocked ship whose guns reach does not keep trying.");
            state.Exit();
        }

        [Test]
        public void HoldRule_MarginAndFiringDistanceDependOnWhetherTheEnemyCanMove()
        {
            _movement.CurrentPosition = new Vector3(395f, 0f, 0f);
            Assert.That(ShipEngagement.CanEngage(_target, _movement, _weapon, isHolding: true), Is.True,
                "A ship 105 away may drift back: the leave margin holds.");
            _target.IsStructure = true;
            Assert.That(ShipEngagement.CanEngage(_target, _movement, _weapon, isHolding: true), Is.False,
                "A structure never comes back into reach.");

            _movement.CurrentPosition = new Vector3(405f, 0f, 0f);
            _movement.MoveToPosition(_target.Transform.position);
            Assert.That(ShipEngagement.CanHoldOn(_target, _movement, _weapon, isHolding: false), Is.False);
            _target.IsStructure = false;
            Assert.That(ShipEngagement.CanHoldOn(_target, _movement, _weapon, isHolding: false), Is.True);
        }

        // User 2026-12-17: the gap to the target depended on its size and layout. Every target is measured the same way.
        [Test]
        public void Attack_ShipIsMeasuredToItsNearestStandingHardPointLikeAStation()
        {
            AttackTargetState state = new AttackTargetState(null, _weapon, _movement, FreeFocusFireClaim.Instance);
            _target.HasStationHull = false;
            _target.HardPoints = new StationHardPoints(
                new StationHardPoint(new Vector3(90f, 0f, 0f)) { IsDestroyed = true },
                new StationHardPoint(new Vector3(150f, 0f, 0f)));
            _movement.CurrentPosition = new Vector3(40f, 0f, 0f);
            state.SetData(_target);

            state.Tick(0.1f);
            Assert.That(_movement.MoveCount, Is.EqualTo(1), "110 from the standing hardpoint: still closing.");

            _movement.CurrentPosition = new Vector3(50f, 0f, 0f);
            state.Tick(0.1f);

            Assert.That(_movement.HeldTarget, Is.SameAs(_target), "100 from the hardpoint, 450 from the center.");
        }

        [TestCase(185f, 190f)]
        [TestCase(205f, 210f)]
        public void Attack_ArtilleryUsesContactFloorAndOrdinaryEngagementWhenLauncherCannotReach(
            float targetHullRadius, float expectedDistance)
        {
            ArtilleryCapability artillery = new ArtilleryCapability(200f);
            AttackTargetState state = new AttackTargetState(null, _weapon, _movement, FreeFocusFireClaim.Instance, artillery);
            // This target models a mobile ship here, so the navigation radius is its live footprint.
            _target.NavigationRadius = targetHullRadius;
            _target.HasStationHull = false;
            state.SetData(_target);

            state.Tick(0.1f);
            _movement.FinishLeg();
            state.Tick(0.1f);

            Assert.That(_movement.MoveCount, Is.EqualTo(1));
            Assert.That(Vector3.Distance(_movement.CurrentPosition, _target.Transform.position),
                Is.EqualTo(expectedDistance).Within(0.001f));
        }

        [Test]
        public void SharedPursuit_NewTargetReplacesCourse_ThenWaitsForArrival()
        {
            _movement.MoveToPosition(Vector3.back * 100f);
            ShipEngagement.Pursue(_movement, _weapon, _target, newTarget: true);
            Assert.That(_movement.Destination.x, Is.EqualTo(435f));
            _target.Transform.position = new Vector3(900f, 0f, 0f);
            for (int i = 0; i < 20; i++) ShipEngagement.Pursue(_movement, _weapon, _target);
            Assert.That(_movement.MoveCount, Is.EqualTo(2));

            _movement.FinishLeg();
            ShipEngagement.Pursue(_movement, _weapon, _target);
            Assert.That(_movement.MoveCount, Is.EqualTo(3));
            Assert.That(_movement.Destination.x, Is.EqualTo(835f));
        }

        [Test]
        public void SharedPursuit_StandoffRespectsTargetHull()
        {
            _target.NavigationRadius = 100f;
            _target.HasStationHull = false;
            ShipEngagement.Pursue(_movement, _weapon, _target);
            Assert.That(Vector3.Distance(_movement.Destination, _target.Transform.position),
                Is.EqualTo(105f));
        }

        [TestCase(0f, 40f, 65f)]
        [TestCase(100f, 40f, 140f)]
        [TestCase(500f, 5f, 505f)]
        public void Attack_FormationSlotUsesBearingAndStopsAtStandoff(
            float targetRadius, float shipRadius, float expectedDistance)
        {
            Vector3 slot = new Vector3(20f, 0f, 40f);
            _target.Transform.position = new Vector3(5000f, 0f, 0f);
            _target.NavigationRadius = targetRadius;
            _target.HasStationHull = false;
            var movement = new Movement { NavigationRadius = shipRadius };
            var state = new AttackTargetState(null, _weapon, movement, FreeFocusFireClaim.Instance);
            state.SetData(_target, slot, UnitOrderModel.NO_HARD_POINT);

            state.Tick(0.1f);

            Vector3 expected = _target.Transform.position + slot.normalized * expectedDistance;
            Assert.That(Vector3.Distance(movement.Destination, expected), Is.LessThan(0.001f));
        }

        [Test]
        public void Attack_FormationSlotUsesLiveContactClearanceAfterTargetReplacement()
        {
            var state = new AttackTargetState(null, _weapon, _movement, FreeFocusFireClaim.Instance);
            Vector3 offset = Vector3.forward * 20f;
            state.SetData(_target, offset, UnitOrderModel.NO_HARD_POINT);
            state.Tick(0.1f);
            _movement.Stop();
            var replacement = new Target(_target.Transform) { Id = 2, NavigationRadius = 200f, HasStationHull = false };
            state.SetData(replacement, offset, UnitOrderModel.NO_HARD_POINT);
            state.Tick(0.1f);
            Assert.That(_movement.Destination, Is.EqualTo(replacement.Transform.position + Vector3.forward * 205f));
        }

        [Test]
        public void SharedPursuit_CoincidentCentersUseStableNonzeroStandoff()
        {
            _movement.CurrentPosition = _target.Transform.position;
            Vector3 first = ShipEngagement.GetStandoffPosition(_movement, _weapon, _target);
            Vector3 second = ShipEngagement.GetStandoffPosition(_movement, _weapon, _target);
            Assert.That(first, Is.EqualTo(second));
            Assert.That(Vector3.Distance(first, _target.Transform.position), Is.EqualTo(65f).Within(0.001f));
        }

        [Test]
        public void SharedPursuit_FormationBearingSurvivesOwnDetour()
        {
            Vector3 offset = Vector3.forward * 20f;
            Vector3 first = ShipEngagement.GetStandoffPosition(_movement, _weapon, _target, offset);
            _movement.CurrentPosition = new Vector3(900f, 0f, 100f);
            Assert.That(ShipEngagement.GetStandoffPosition(_movement, _weapon, _target, offset), Is.EqualTo(first));
            Assert.That(first, Is.EqualTo(_target.Transform.position + Vector3.forward * 65f));
        }

        // Every ship closes to a station's hull, not its map keep-out ring (user 2026-12-05); siege adds its margin.
        [TestCase(true, 321f)]
        [TestCase(false, 320f)]
        public void SharedPursuit_ContactLimitedShipClosesToTheStationHull(bool siegeApproach, float expected)
        {
            _weapon.UseSiegeApproach = siegeApproach;
            _movement.NavigationRadius = 300f;
            _target.NavigationRadius = 200f;
            _target.HullRadius = 20f;

            Assert.That(ShipEngagement.CanEngage(_target, _movement, _weapon), Is.False);
            ShipEngagement.Pursue(_movement, _weapon, _target, newTarget: true);
            Assert.That(Vector3.Distance(_movement.Destination, _target.Transform.position),
                Is.EqualTo(expected).Within(0.001f));

            _movement.FinishLeg();
            Assert.That(ShipEngagement.CanEngage(_target, _movement, _weapon), Is.True);
        }

        [Test]
        public void SharedPursuit_StationStandoffIgnoresTheKeepOutRing()
        {
            _weapon.UseSiegeApproach = true;
            _target.NavigationRadius = 200f;
            _target.HullRadius = 20f;

            ShipEngagement.Pursue(_movement, _weapon, _target, newTarget: true);

            // Ordinary engagement standoff (65): the 200 keep-out ring no longer pushes the ship out to 205.
            Assert.That(Vector3.Distance(_movement.Destination, _target.Transform.position),
                Is.EqualTo(65f).Within(0.001f));
        }

        [Test]
        public void Guard_MovingFriendlyDoesNotReplaceFollowLeg()
        {
            UnitOrderSettings settings = ScriptableObject.CreateInstance<UnitOrderSettings>();
            try
            {
                GuardState state = new GuardState(_movement, _weapon, new Radar(), null, settings, new FakeShipThreats(), FreeFocusFireClaim.Instance, _clock);
                state.SetData(_target, Vector3.zero);
                state.Enter();
                _target.Transform.position = new Vector3(900f, 0f, 0f);
                for (int i = 0; i < 20; i++) state.Tick(0.1f);
                Assert.That(_movement.MoveCount, Is.EqualTo(1));

                _movement.FinishLeg();
                state.Tick(0.1f);
                Assert.That(_movement.MoveCount, Is.EqualTo(2));
                Assert.That(_movement.Destination, Is.EqualTo(_target.Transform.position));
            }
            finally { Object.DestroyImmediate(settings); }
        }

        [Test]
        public void AbilityApproach_MovingTargetDoesNotReplaceLeg()
        {
            AbilityApproachState state = new AbilityApproachState(_movement);
            state.SetData(_target, 100f);
            state.Enter();
            _target.Transform.position = new Vector3(900f, 0f, 0f);
            for (int i = 0; i < 20; i++) state.Tick(0.1f);
            Assert.That(_movement.MoveCount, Is.EqualTo(1));

            _movement.FinishLeg();
            state.Tick(0.1f);
            Assert.That(_movement.MoveCount, Is.EqualTo(2));
        }

        [Test]
        public void AbilityApproach_UsesRangeStandoff()
        {
            AbilityApproachState state = new AbilityApproachState(_movement);
            state.SetData(_target, 100f);
            state.Enter();
            Assert.That(_movement.Destination.x, Is.EqualTo(410f));
            _movement.FinishLeg();
            Assert.That(state.IsInRange, Is.True);
            Assert.That(state.IsComplete, Is.True);
        }

        [Test]
        public void AbilityApproach_FailedPathRetriesThenCompletesWithoutCasting()
        {
            AbilityApproachState state = new AbilityApproachState(_movement);
            state.SetData(_target, 100f);
            state.Enter();
            for (int i = 0; i < 3; i++)
            {
                _movement.Stop();
                state.Tick(0.5f);
            }
            Assert.That(_movement.MoveCount, Is.EqualTo(3));
            Assert.That(state.IsComplete, Is.True);
            Assert.That(state.IsInRange, Is.False);
        }

        [Test]
        public void AbilityApproach_HullContactCountsAsInRangeBeyondCastDistance()
        {
            // A large ship: its navigation radius is its live footprint.
            _target.NavigationRadius = 120f;
            _target.HasStationHull = false;
            AbilityApproachState state = new AbilityApproachState(_movement);
            state.SetData(_target, 100f);
            state.Enter();
            Assert.That(state.IsInRange, Is.False);

            _movement.FinishLeg();
            state.Tick(0.5f);

            Assert.That(state.IsComplete, Is.True);
            Assert.That(state.IsInRange, Is.True);
            Assert.That(Vector3.Distance(_movement.Destination, _target.Transform.position), Is.EqualTo(125f));
        }

        [Test]
        public void AbilityApproach_FailureResumesRemainingWaypoints()
        {
            UnitOrderModel orders = new UnitOrderModel();
            var first = new FormationPoint(10f, 20f);
            var second = new FormationPoint(30f, 40f);
            orders.Replace(UnitOrderType.WaypointMove, first, waypoints: new[] { first, second });
            orders.AdvanceWaypoint(out _);
            ShipStateMachine machine = new ShipStateMachine();
            IdleState idle = new IdleState(_movement, _weapon, new Radar(), new TargetGroupFactory(), new FakeShipThreats(), FreeFocusFireClaim.Instance, _clock);
            machine.SetState(idle);
            NavigateState navigate = new NavigateState(_movement);
            ShipOrderRunner runner = new ShipOrderRunner(_movement, _weapon, orders, machine,
                idle, navigate, null, null, null, null, new AbilityApproachState(_movement), null,
                new AbilityCaster(_target, _movement, TestAbilities.BOOST_ENGINE_POWER), new Radar(), null, new NoTeamContacts(), TestPlayers.Human, FreeFocusFireClaim.Instance, new UnitOrderGroups());

            runner.CastAbility(TestAbilities.TRACTOR_BEAM, _target, 100f);
            Assert.That(runner.CurrentOrder, Is.EqualTo(UnitOrderType.UseAbility));
            for (int i = 0; i < 3; i++)
            {
                _movement.Stop();
                runner.Tick(0.5f);
            }

            Assert.That(runner.CurrentOrder, Is.EqualTo(UnitOrderType.WaypointMove));
            Assert.That(orders.WaypointIndex, Is.EqualTo(1));
            Assert.That(machine.CurrentState, Is.SameAs(navigate));
            Assert.That(_movement.Destination, Is.EqualTo(new Vector3(30f, 0f, 40f)));
        }

        [Test]
        public void AttackMove_ArrivedShip_DoesNotFinishBeforeItsFirstTargetSearch()
        {
            // Seeded so the random first delay is above zero; edit-mode time does not advance between ticks.
            UnityEngine.Random.InitState(7);
            AttackMoveState state = new AttackMoveState(_movement, _weapon, new Radar(), new FakeShipThreats(), _clock);
            state.SetData(Vector3.zero, new AttackMoveEngagement());
            state.Enter();
            _movement.FinishLeg();

            state.Tick(0.1f);

            Assert.That(state.IsComplete, Is.False);
            state.Exit();
        }

        [Test]
        public void AttackMove_SpreadsFireWhileActiveAndMakesNoEnemyTheMainTarget()
        {
            const BindingFlags PRIVATE_INSTANCE = BindingFlags.Instance | BindingFlags.NonPublic;
            _target.Transform.position = Vector3.right * 50f;
            Radar radar = new Radar();
            radar.Enemies.Add(_target);
            AttackMoveState state = new AttackMoveState(_movement, _weapon, radar, new FakeShipThreats(), _clock);
            state.SetData(Vector3.zero, new AttackMoveEngagement());
            state.Enter();
            Assert.That(_weapon.SpreadsFire, Is.True);
            _movement.FinishLeg();
            typeof(AttackMoveState).GetField("_nextSearchTime", PRIVATE_INSTANCE)
                .SetValue(state, float.NegativeInfinity);

            state.Tick(0.1f);

            Assert.That(state.IsEngaging, Is.True);
            Assert.That(_weapon.MainTargetAdds, Is.Zero, "Guns pick their own targets.");
            state.Exit();
            Assert.That(_weapon.SpreadsFire, Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AttackMove_EnRouteShipStopsOnceAnEnemyIsInItsOwnReach(bool isHit)
        {
            const BindingFlags PRIVATE_INSTANCE = BindingFlags.Instance | BindingFlags.NonPublic;
            _target.Transform.position = Vector3.right * 50f;
            _target.Health.ShipClass = ShipClass.Capital;
            Radar radar = new Radar();
            radar.Enemies.Add(_target);
            FakeShipThreats threats = new FakeShipThreats { WasDamagedRecently = isHit };
            if (isHit) threats.SelfAttackers.Add(_target);
            AttackMoveEngagement engagement = new AttackMoveEngagement();
            AttackMoveState state = new AttackMoveState(_movement, _weapon, radar, threats, _clock);
            state.SetData(Vector3.forward * 1000f, engagement);
            state.Enter();
            typeof(AttackMoveState).GetField("_nextSearchTime", PRIVATE_INSTANCE)
                .SetValue(state, float.NegativeInfinity);

            state.Tick(0.1f);

            Assert.That(engagement.Contains(_target), Is.True, "En-route ships report contacts to the group.");
            Assert.That(_movement.IsMoving, Is.False, "The point marks the enemy area: the ship fights from its reach.");
            Assert.That(state.IsEngaging, Is.True);
            Assert.That(_movement.HeldTarget, Is.SameAs(_target));
            state.Exit();
        }

        [Test]
        public void AttackMove_StrikecraftInReachDoNotStopTheApproach()
        {
            const BindingFlags PRIVATE_INSTANCE = BindingFlags.Instance | BindingFlags.NonPublic;
            _target.Transform.position = Vector3.right * 50f;
            _target.Health.ShipClass = ShipClass.Fighter;
            Radar radar = new Radar();
            radar.Enemies.Add(_target);
            Vector3 point = Vector3.forward * 1000f;
            AttackMoveState state = new AttackMoveState(_movement, _weapon, radar, new FakeShipThreats(), _clock);
            state.SetData(point, new AttackMoveEngagement());
            state.Enter();
            int moves = _movement.MoveCount;
            typeof(AttackMoveState).GetField("_nextSearchTime", PRIVATE_INSTANCE)
                .SetValue(state, float.NegativeInfinity);

            state.Tick(0.1f);

            Assert.That(_movement.IsMoving, Is.True);
            Assert.That(_movement.MoveCount, Is.EqualTo(moves));
            Assert.That(_movement.Destination, Is.EqualTo(point));
            Assert.That(_movement.HeldTarget, Is.Null);
            state.Exit();
        }

        [Test]
        public void AttackMove_EnemyBeyondReachDoesNotStopTheApproach()
        {
            const BindingFlags PRIVATE_INSTANCE = BindingFlags.Instance | BindingFlags.NonPublic;
            _target.Transform.position = Vector3.right * 500f;
            Radar radar = new Radar();
            radar.Enemies.Add(_target);
            AttackMoveState state = new AttackMoveState(_movement, _weapon, radar, new FakeShipThreats(), _clock);
            state.SetData(Vector3.forward * 1000f, new AttackMoveEngagement());
            state.Enter();
            typeof(AttackMoveState).GetField("_nextSearchTime", PRIVATE_INSTANCE)
                .SetValue(state, float.NegativeInfinity);

            state.Tick(0.1f);

            Assert.That(_movement.IsMoving, Is.True);
            Assert.That(_movement.HeldTarget, Is.Null);
            state.Exit();
        }

        [Test]
        public void AttackMove_StoppedShortFliesOnWhenNoEnemyStaysInReach()
        {
            const BindingFlags PRIVATE_INSTANCE = BindingFlags.Instance | BindingFlags.NonPublic;
            _target.Transform.position = Vector3.right * 50f;
            Radar radar = new Radar();
            radar.Enemies.Add(_target);
            Vector3 point = Vector3.forward * 1000f;
            AttackMoveState state = new AttackMoveState(_movement, _weapon, radar, new FakeShipThreats(), _clock);
            state.SetData(point, new AttackMoveEngagement());
            state.Enter();
            FieldInfo nextSearch = typeof(AttackMoveState).GetField("_nextSearchTime", PRIVATE_INSTANCE);
            nextSearch.SetValue(state, float.NegativeInfinity);
            state.Tick(0.1f);
            Assert.That(_movement.IsMoving, Is.False);
            int moves = _movement.MoveCount;

            // The enemy drew off beyond reach; the group still sees it.
            _target.Transform.position = Vector3.right * 500f;
            nextSearch.SetValue(state, float.NegativeInfinity);
            state.Tick(0.1f);

            Assert.That(_movement.MoveCount, Is.EqualTo(moves + 1));
            Assert.That(_movement.Destination, Is.EqualTo(point), "It closes in toward its slot, never past it.");
            Assert.That(_movement.IsMoving, Is.True);
            Assert.That(state.IsComplete, Is.False);
            state.Exit();
        }

        // User 2026-12-01: no pull-back. A groupmate stopping short for an enemy in its own reach never holds the rest
        // of the group back (battle 18:42: 48 pull-back moves, a Quasar Fire's goal switched 5 times in 25 s).
        [Test]
        public void AttackMove_RearShipKeepsFlyingToItsSlotWhenAGroupmateStopsShort()
        {
            const BindingFlags PRIVATE_INSTANCE = BindingFlags.Instance | BindingFlags.NonPublic;
            AttackMoveEngagement engagement = new AttackMoveEngagement();
            Movement frontMovement = new Movement { CurrentPosition = Vector3.forward * 500f };
            _target.Transform.position = Vector3.forward * 590f;
            Radar frontRadar = new Radar();
            frontRadar.Enemies.Add(_target);
            AttackMoveState front = new AttackMoveState(frontMovement, _weapon, frontRadar, new FakeShipThreats(), _clock);
            front.SetData(Vector3.forward * 1000f, engagement);
            front.Enter();
            Assert.That(frontMovement.IsMoving, Is.False, "The front ship stops short: an enemy is in its reach.");

            Vector3 slot = Vector3.forward * 900f;
            AttackMoveState rear = new AttackMoveState(_movement, _weapon, new Radar(), new FakeShipThreats(), _clock);
            rear.SetData(slot, engagement);
            rear.Enter();
            FieldInfo nextSearch = typeof(AttackMoveState).GetField("_nextSearchTime", PRIVATE_INSTANCE);
            for (int i = 0; i < 3; i++)
            {
                nextSearch.SetValue(rear, float.NegativeInfinity);
                rear.Tick(0.5f);
            }

            Assert.That(_movement.Destination, Is.EqualTo(slot), "The rear ship flies on to its own slot.");
            Assert.That(_movement.MoveCount, Is.EqualTo(1), "Its goal never changes on the way.");
            front.Exit();
            rear.Exit();
        }

        [Test]
        public void AttackMove_ShipAlreadyInReachStaysWhereItIsEvenWithItsSlotBehindIt()
        {
            const BindingFlags PRIVATE_INSTANCE = BindingFlags.Instance | BindingFlags.NonPublic;
            _target.Transform.position = Vector3.forward * 90f;
            Radar radar = new Radar();
            radar.Enemies.Add(_target);
            int moves = _movement.MoveCount;
            AttackMoveState state = new AttackMoveState(_movement, _weapon, radar, new FakeShipThreats(), _clock);
            // The new order's slot lies behind the ship, away from the enemy.
            state.SetData(Vector3.back * 600f, new AttackMoveEngagement());

            state.Enter();
            typeof(AttackMoveState).GetField("_nextSearchTime", PRIVATE_INSTANCE)
                .SetValue(state, float.NegativeInfinity);
            state.Tick(0.1f);

            Assert.That(_movement.MoveCount, Is.EqualTo(moves), "No turn-around to fly back to the rows.");
            Assert.That(_movement.IsMoving, Is.False);
            Assert.That(_movement.HeldTarget, Is.SameAs(_target));
            state.Exit();
        }

        [Test]
        public void AttackMove_ArrivedShipFacesAnEnemyBeyondReachBowOnWithoutLeavingItsSlot()
        {
            const BindingFlags PRIVATE_INSTANCE = BindingFlags.Instance | BindingFlags.NonPublic;
            _target.Transform.position = Vector3.right * 300f;
            Radar radar = new Radar();
            radar.Enemies.Add(_target);
            AttackMoveState state = new AttackMoveState(_movement, _weapon, radar, new FakeShipThreats(), _clock);
            state.SetData(Vector3.zero, new AttackMoveEngagement());
            state.Enter();
            _movement.FinishLeg();
            int moves = _movement.MoveCount;
            typeof(AttackMoveState).GetField("_nextSearchTime", PRIVATE_INSTANCE)
                .SetValue(state, float.NegativeInfinity);

            state.Tick(0.1f);
            Assert.That(_movement.LookDirection.HasValue, Is.False, "The hull waits out the dwell.");
            state.Tick(ShipEngagement.FACING_DWELL_SECONDS);

            Assert.That(state.IsEngaging, Is.True);
            Assert.That(_movement.LookTarget, Is.Null, "No gun-arc broadside toward an enemy it cannot hit.");
            Assert.That(_movement.LookDirection.HasValue, Is.True);
            Assert.That(Vector3.Angle(_movement.LookDirection.Value, Vector3.right), Is.LessThan(1f), "Bow-on.");
            Assert.That(_movement.MoveCount, Is.EqualTo(moves), "No chase off the slot.");
            Assert.That(state.IsComplete, Is.False);
            state.Exit();
        }

        [Test]
        public void AttackMove_EnemyAtTheEdgeOfReachDoesNotFlipTheHullBetweenGunsAndBow()
        {
            // Between plain reach (to start aiming guns) and held reach (to keep aiming them).
            float edge = 0f;
            float beyond = 0f;
            for (float d = 50f; d < 400f && beyond == 0f; d += 1f)
            {
                _target.Transform.position = Vector3.right * d;
                bool plain = ShipEngagement.CanEngage(_target, _movement, _weapon);
                bool held = ShipEngagement.CanEngage(_target, _movement, _weapon, isHolding: true);
                if (!plain && held && edge == 0f) edge = d;
                if (!held) beyond = d;
            }
            Assert.That(edge, Is.GreaterThan(0f), "Setup: held reach extends past plain reach.");
            _target.Transform.position = Vector3.right * (edge - 5f);
            Radar radar = new Radar();
            radar.Enemies.Add(_target);
            AttackMoveState state = new AttackMoveState(_movement, _weapon, radar, new FakeShipThreats(), _clock);
            state.SetData(Vector3.zero, new AttackMoveEngagement());
            state.Enter();
            typeof(AttackMoveState).GetField("_nextSearchTime", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(state, float.NegativeInfinity);
            state.Tick(0.1f);
            state.Tick(ShipEngagement.FACING_DWELL_SECONDS);
            Assert.That(_movement.LookTarget, Is.SameAs(_target), "In reach: guns aim the hull.");

            _target.Transform.position = Vector3.right * edge;
            state.Tick(0.1f);
            Assert.That(_movement.LookDirection.HasValue, Is.False, "Still in held reach: it keeps aiming guns.");

            _target.Transform.position = Vector3.right * beyond;
            state.Tick(0.1f);
            Assert.That(_movement.LookDirection.HasValue, Is.True, "Out of held reach: bow-on.");

            _target.Transform.position = Vector3.forward * edge;
            state.Tick(0.1f);
            Assert.That(Vector3.Angle(_movement.LookDirection.Value, Vector3.forward), Is.LessThan(1f),
                "Back at the edge it stays bow-on until plain reach.");
            state.Exit();
        }

        [Test]
        public void AttackMove_CloseInThePlannerRefusesIsNotResentWhileTheShipHasNotMoved()
        {
            const BindingFlags PRIVATE_INSTANCE = BindingFlags.Instance | BindingFlags.NonPublic;
            // Engagement range of the fake weapon is 100: the close-in goal (80 away) lies inside the arrival radius.
            _movement.NavigationRadius = 30f;
            _target.Transform.position = Vector3.right * 180f;
            Radar radar = new Radar();
            radar.Enemies.Add(_target);
            AttackMoveState state = new AttackMoveState(_movement, _weapon, radar, new FakeShipThreats(), _clock);
            state.SetData(Vector3.zero, new AttackMoveEngagement());
            state.Enter();
            FieldInfo nextSearch = typeof(AttackMoveState).GetField("_nextSearchTime", PRIVATE_INSTANCE);
            nextSearch.SetValue(state, float.NegativeInfinity);
            state.Tick(0.1f);
            _movement.FailMoves = true;
            nextSearch.SetValue(state, float.NegativeInfinity);
            state.Tick(4f);
            int moves = _movement.MoveCount;
            Assert.That(_movement.Destination.x, Is.EqualTo(80f).Within(0.01f), "First close-in to firing range.");

            for (int i = 0; i < 4; i++)
            {
                nextSearch.SetValue(state, float.NegativeInfinity);
                state.Tick(4f);
            }

            Assert.That(_movement.MoveCount, Is.EqualTo(moves), "The refused close-in is not sent again.");
            state.Exit();
        }

        [Test]
        public void AttackMove_ArrivedShipWithNoEnemyInReachClosesToFiringRangeThenReturnsToItsSlot()
        {
            const BindingFlags PRIVATE_INSTANCE = BindingFlags.Instance | BindingFlags.NonPublic;
            // Engagement range of the fake weapon is 100; the enemy waits beyond it.
            _target.Transform.position = Vector3.right * 300f;
            Radar radar = new Radar();
            radar.Enemies.Add(_target);
            AttackMoveState state = new AttackMoveState(_movement, _weapon, radar, new FakeShipThreats(), _clock);
            state.SetData(Vector3.zero, new AttackMoveEngagement());
            state.Enter();
            FieldInfo nextSearch = typeof(AttackMoveState).GetField("_nextSearchTime", PRIVATE_INSTANCE);
            nextSearch.SetValue(state, float.NegativeInfinity);
            state.Tick(0.1f);
            Assert.That(state.IsEngaging, Is.True);
            int moves = _movement.MoveCount;
            state.Tick(1f);
            Assert.That(_movement.MoveCount, Is.EqualTo(moves), "It first waits on its slot.");

            nextSearch.SetValue(state, float.NegativeInfinity);
            state.Tick(4f);

            Assert.That(_movement.IsMoving, Is.True, "No enemy in its reach for a while: it closes in.");
            Assert.That(Vector3.Distance(_movement.Destination, Vector3.right * 200f), Is.LessThan(0.01f),
                "It stops at firing range of the enemy it faces.");
            Assert.That(state.IsComplete, Is.False);

            _movement.FinishLeg();
            radar.Enemies.Remove(_target);
            nextSearch.SetValue(state, float.NegativeInfinity);
            state.Tick(0.1f);

            Assert.That(_movement.Destination, Is.EqualTo(Vector3.zero), "Nothing left to face: back to its slot.");
            Assert.That(state.IsComplete, Is.False, "The order is not done off the slot.");

            _movement.FinishLeg();
            nextSearch.SetValue(state, float.NegativeInfinity);
            state.Tick(0.1f);

            Assert.That(state.IsComplete, Is.True);
            state.Exit();
        }

        [Test]
        public void AttackMove_ArrivedShipCompletesOnceTheGroupReportsNoEnemy()
        {
            const BindingFlags PRIVATE_INSTANCE = BindingFlags.Instance | BindingFlags.NonPublic;
            _target.Transform.position = Vector3.right * 90f;
            Radar radar = new Radar();
            radar.Enemies.Add(_target);
            AttackMoveState state = new AttackMoveState(_movement, _weapon, radar, new FakeShipThreats(), _clock);
            state.SetData(Vector3.zero, new AttackMoveEngagement());
            state.Enter();
            _movement.FinishLeg();
            FieldInfo nextSearch = typeof(AttackMoveState).GetField("_nextSearchTime", PRIVATE_INSTANCE);
            nextSearch.SetValue(state, float.NegativeInfinity);
            state.Tick(0.1f);
            Assert.That(state.IsEngaging, Is.True);
            int moves = _movement.MoveCount;

            radar.Enemies.Remove(_target);
            nextSearch.SetValue(state, float.NegativeInfinity);
            state.Tick(0.1f);

            Assert.That(state.IsEngaging, Is.False);
            Assert.That(state.IsComplete, Is.True);
            Assert.That(_movement.MoveCount, Is.EqualTo(moves), "The ship stays on its slot.");
            state.Exit();
        }

        [Test]
        public void AttackMove_ShipStoppedFarShortOfItsSlotTriesAgainInsteadOfHolding()
        {
            const BindingFlags PRIVATE_INSTANCE = BindingFlags.Instance | BindingFlags.NonPublic;
            // Beyond reach: an enemy in reach would make the ship fight from here instead.
            _target.Transform.position = Vector3.right * 500f;
            Radar radar = new Radar();
            radar.Enemies.Add(_target);
            Vector3 slot = Vector3.forward * 1000f;
            AttackMoveState state = new AttackMoveState(_movement, _weapon, radar, new FakeShipThreats(), _clock);
            state.SetData(slot, new AttackMoveEngagement());
            state.Enter();
            // The plan found no route: the ship stops where it started, far from its slot.
            _movement.Stop();
            int moves = _movement.MoveCount;
            FieldInfo nextSearch = typeof(AttackMoveState).GetField("_nextSearchTime", PRIVATE_INSTANCE);
            FieldInfo nextRetry = typeof(AttackMoveState).GetField("_nextMoveRetryTime", PRIVATE_INSTANCE);
            nextSearch.SetValue(state, float.NegativeInfinity);
            nextRetry.SetValue(state, float.NegativeInfinity);

            state.Tick(0.1f);

            Assert.That(_movement.MoveCount, Is.EqualTo(moves + 1), "The ship tries its slot again.");
            Assert.That(_movement.Destination, Is.EqualTo(slot));
            Assert.That(_movement.HeldTarget, Is.Null);

            _movement.Stop();
            nextRetry.SetValue(state, float.PositiveInfinity);
            nextSearch.SetValue(state, float.NegativeInfinity);
            state.Tick(ShipEngagement.FACING_DWELL_SECONDS);

            Assert.That(_movement.LookDirection.HasValue, Is.True, "Between tries it turns bow-on to the enemy.");
            Assert.That(_movement.HeldTarget, Is.Null, "A hold would stop the next try.");
            Assert.That(_movement.MoveCount, Is.EqualTo(moves + 1));
            Assert.That(state.IsComplete, Is.False, "The order is not done short of the slot.");
            state.Exit();
        }

        [Test]
        public void AttackMove_StopBesideAnOccupiedSlotIsTheArrival()
        {
            const BindingFlags PRIVATE_INSTANCE = BindingFlags.Instance | BindingFlags.NonPublic;
            _target.Transform.position = Vector3.right * 50f;
            Radar radar = new Radar();
            radar.Enemies.Add(_target);
            // The planner moved the occupied slot two candidate rings (4 radii) away.
            Vector3 slot = Vector3.forward * (_movement.NavigationRadius * 4f);
            AttackMoveState state = new AttackMoveState(_movement, _weapon, radar, new FakeShipThreats(), _clock);
            state.SetData(slot, new AttackMoveEngagement());
            state.Enter();
            _movement.Stop();
            int moves = _movement.MoveCount;
            typeof(AttackMoveState).GetField("_nextSearchTime", PRIVATE_INSTANCE)
                .SetValue(state, float.NegativeInfinity);
            typeof(AttackMoveState).GetField("_nextMoveRetryTime", PRIVATE_INSTANCE)
                .SetValue(state, float.NegativeInfinity);

            state.Tick(0.1f);

            Assert.That(_movement.MoveCount, Is.EqualTo(moves), "No new try beside the slot.");
            Assert.That(_movement.HeldTarget, Is.SameAs(_target));
            state.Exit();
        }

        // Battle 2026-12-14 12:17: ships stopped for an enemy in range wherever they were, also inside another hull;
        // the ships behind flew into them. A ship on a taken spot heads for the free spot ahead and stops there.
        [Test]
        public void AttackMove_EnemyInRangeOnATakenSpot_HeadsForTheFreeSpotAheadAndStopsOnceFree()
        {
            _target.Transform.position = Vector3.right * 500f;
            Radar radar = new Radar();
            radar.Enemies.Add(_target);
            Vector3 point = Vector3.forward * 1000f;
            Vector3 spot = Vector3.forward * 40f;
            AttackMoveState state = new AttackMoveState(_movement, _weapon, radar, new FakeShipThreats(), _clock);
            state.SetData(point, new AttackMoveEngagement());
            state.Enter();
            Assert.That(_movement.IsMoving, Is.True, "No enemy in reach on entry: it flies to its slot.");
            int moves = _movement.MoveCount;

            // The enemy comes into range while another hull stands on the ship's spot.
            _target.Transform.position = Vector3.right * 50f;
            _movement.IsSpotFree = false;
            _movement.StopSpot = spot;
            _clock.Restore(_clock.Elapsed + 1f);
            state.Tick(0.1f);

            Assert.That(_movement.IsMoving, Is.True, "It does not stop inside the other hull.");
            Assert.That(_movement.MoveCount, Is.EqualTo(moves + 1));
            Assert.That(_movement.Destination, Is.EqualTo(spot));

            _clock.Restore(_clock.Elapsed + 1f);
            state.Tick(0.1f);
            Assert.That(_movement.MoveCount, Is.EqualTo(moves + 1), "One free spot per stop: no second search.");

            _movement.IsSpotFree = true;
            _clock.Restore(_clock.Elapsed + 1f);
            state.Tick(0.1f);

            Assert.That(_movement.IsMoving, Is.False, "On a free spot with the enemy in range it stops.");
            state.Exit();
        }

        [Test]
        public void Attack_InReachOnATakenSpotWhileFlyingIn_HeadsForTheFreeSpotAndHoldsWhereItsLegEnds()
        {
            _target.Transform.position = Vector3.right * 150f;
            Vector3 spot = Vector3.right * 10f;
            AttackTargetState state = new AttackTargetState(null, _weapon, _movement, FreeFocusFireClaim.Instance);
            state.SetData(_target);
            state.Tick(0.1f);
            Assert.That(_movement.IsMoving, Is.True, "Beyond reach: it flies its approach leg.");
            int moves = _movement.MoveCount;

            // In reach while another hull stands on the ship's spot.
            _target.Transform.position = Vector3.right * 95f;
            _movement.IsSpotFree = false;
            _movement.StopSpot = spot;
            state.Tick(0.1f);

            Assert.That(_movement.HeldTarget, Is.Null, "It does not hold inside the other hull.");
            Assert.That(_movement.MoveCount, Is.EqualTo(moves + 1));
            Assert.That(_movement.Destination, Is.EqualTo(spot));

            state.Tick(0.1f);
            Assert.That(_movement.MoveCount, Is.EqualTo(moves + 1), "One search per leg.");

            _movement.FinishLeg();
            state.Tick(0.1f);

            Assert.That(_movement.HeldTarget, Is.SameAs(_target), "It holds where its leg ended.");
        }

        [Test]
        public void AttackMove_AfterAKillTurnsToTheNextEnemyWithoutMoving()
        {
            const BindingFlags PRIVATE_INSTANCE = BindingFlags.Instance | BindingFlags.NonPublic;
            GameObject nextObject = new GameObject("Next enemy");
            try
            {
                _target.Transform.position = Vector3.right * 50f;
                nextObject.transform.position = Vector3.forward * 60f;
                Target next = new Target(nextObject.transform) { Id = 2 };
                Radar radar = new Radar();
                radar.Enemies.Add(_target);
                radar.Enemies.Add(next);
                AttackMoveState state = new AttackMoveState(_movement, _weapon, radar, new FakeShipThreats(), _clock);
                state.SetData(Vector3.zero, new AttackMoveEngagement());
                state.Enter();
                _movement.FinishLeg();
                FieldInfo nextSearch = typeof(AttackMoveState).GetField("_nextSearchTime", PRIVATE_INSTANCE);
                typeof(AttackMoveState).GetField("_facingTarget", PRIVATE_INSTANCE).SetValue(state, _target);
                state.Tick(0.1f);
                Assert.That(_movement.HeldTarget, Is.SameAs(_target));
                int moves = _movement.MoveCount;

                _target.Health.IsDestroyed = true;
                nextSearch.SetValue(state, float.NegativeInfinity);
                state.Tick(0.1f);

                Assert.That(state.IsEngaging, Is.True);
                Assert.That(_movement.HeldTarget, Is.SameAs(next));
                Assert.That(_movement.MoveCount, Is.EqualTo(moves));
                state.Exit();
            }
            finally { Object.DestroyImmediate(nextObject); }
        }

        [Test]
        public void Attack_HeldShipKeepsHoldingInsideTheLeaveMargin()
        {
            _target.Transform.position = Vector3.right * 95f;
            AttackTargetState state = new AttackTargetState(null, _weapon, _movement, FreeFocusFireClaim.Instance);
            state.SetData(_target);
            state.Tick(0.1f);
            Assert.That(_movement.HeldTarget, Is.SameAs(_target));
            float reach = _weapon.GetEngagementRange(_target.Health.ShipClass);

            // Just beyond reach, still inside reach x the leave margin: no new approach.
            _target.Transform.position = Vector3.right *
                (reach * (1f + ShipEngagement.HELD_REACH_FACTOR) * 0.5f);
            for (int i = 0; i < 5; i++) state.Tick(0.1f);
            Assert.That(_movement.MoveCount, Is.Zero);
            Assert.That(_movement.HeldTarget, Is.SameAs(_target));

            _target.Transform.position = Vector3.right * (reach * ShipEngagement.HELD_REACH_FACTOR + 5f);
            state.Tick(0.1f);
            Assert.That(_movement.MoveCount, Is.EqualTo(1));
        }

        [Test]
        public void Idle_StationAttackerOutranksANearerCorvetteAsMainTarget()
        {
            GameObject corvetteObject = new GameObject("Near corvette");
            try
            {
                corvetteObject.transform.position = Vector3.right * 30f;
                Target corvette = new Target(corvetteObject.transform) { Id = 2, HasOrders = true };
                corvette.Health.ShipClass = ShipClass.Corvette;
                _target.Transform.position = Vector3.forward * 90f;
                _target.Health.ShipClass = ShipClass.Frigate;
                Radar radar = new Radar();
                radar.Enemies.Add(corvette);
                radar.Enemies.Add(_target);
                FakeShipThreats threats = new FakeShipThreats();
                threats.StationAttackers.Add(_target);
                IdleState state = new IdleState(_movement, _weapon, radar, new TargetGroupFactory(), threats, FreeFocusFireClaim.Instance, _clock);

                state.Tick(0.1f);
                Assert.That(_movement.LookTarget, Is.Null, "Guns fire at once; the hull waits out the dwell.");
                state.Tick(ShipEngagement.FACING_DWELL_SECONDS);

                Assert.That(_movement.LookTarget, Is.SameAs(_target));
                Assert.That(_movement.MoveCount, Is.Zero, "Idle never moves, not even to fight.");
                Assert.That(ShipEngagement.SelectThreat(new IEntity[] { corvette, _target }, _movement, _weapon,
                    new FakeShipThreats(), FreeFocusFireClaim.Instance), Is.SameAs(_target), "Without threats the bigger hull still wins.");
                threats.StationAttackers.Clear();
                threats.SelfAttackers.Add(corvette);
                Assert.That(ShipEngagement.SelectThreat(new IEntity[] { corvette, _target }, _movement, _weapon,
                    threats, FreeFocusFireClaim.Instance), Is.SameAs(corvette), "An attacker of this ship outranks a bigger hull.");
            }
            finally { Object.DestroyImmediate(corvetteObject); }
        }

        [Test]
        public void SelectThreat_ShipBuiltForShipsTakesAWarshipBeforeASquadronAttackingIt()
        {
            GameObject squadronObject = new GameObject("Bombers");
            try
            {
                squadronObject.transform.position = Vector3.right * 30f;
                Target squadron = new Target(squadronObject.transform) { Id = 2 };
                squadron.Health.ShipClass = ShipClass.Bomber;
                _target.Transform.position = Vector3.forward * 90f;
                _target.Health.ShipClass = ShipClass.Frigate;
                FakeShipThreats threats = new FakeShipThreats();
                threats.SelfAttackers.Add(squadron);
                threats.StationAttackers.Add(squadron);

                Assert.That(_weapon.PreferredTarget, Is.EqualTo(TargetPreference.Ships));
                Assert.That(ShipEngagement.SelectThreat(new IEntity[] { squadron, _target }, _movement, _weapon,
                    threats, FreeFocusFireClaim.Instance), Is.SameAs(_target), "Heavy guns leave squadrons to lasers while a ship is near.");
                Assert.That(ShipEngagement.Outranks(_target, squadron, _weapon, threats), Is.True);
                Assert.That(ShipEngagement.Outranks(squadron, _target, _weapon, threats), Is.False);
                Assert.That(ShipEngagement.SelectThreat(new IEntity[] { squadron }, _movement, _weapon, threats, FreeFocusFireClaim.Instance),
                    Is.SameAs(squadron), "Without a ship the squadron is still fought.");
            }
            finally { Object.DestroyImmediate(squadronObject); }
        }

        // Zone macro (user 2026-12-07): an anti-strikecraft escort takes squadrons first, the one attacking team wings
        // before the rest, even over a ship attacking it.
        [Test]
        public void SelectThreat_EscortTakesTheSquadronAttackingTeamWingsFirst()
        {
            GameObject bomberObject = new GameObject("Bombers");
            GameObject fighterObject = new GameObject("Fighters");
            try
            {
                bomberObject.transform.position = Vector3.forward * 30f;
                fighterObject.transform.position = Vector3.forward * 60f;
                Target bombers = new Target(bomberObject.transform) { Id = 2 };
                bombers.Health.ShipClass = ShipClass.Bomber;
                Target fighters = new Target(fighterObject.transform) { Id = 3 };
                fighters.Health.ShipClass = ShipClass.Fighter;
                _target.Transform.position = Vector3.forward * 20f;
                _target.Health.ShipClass = ShipClass.Frigate;
                _weapon.PreferredTarget = TargetPreference.Strikecraft;
                FakeShipThreats threats = new FakeShipThreats();
                threats.SelfAttackers.Add(_target);
                IEntity[] candidates = { _target, bombers, fighters };

                Assert.That(ShipEngagement.SelectThreat(candidates, _movement, _weapon, threats,
                    FreeFocusFireClaim.Instance), Is.SameAs(bombers), "Squadrons first, the nearest of equal focus.");
                threats.StrikecraftAttackers.Add(fighters);
                Assert.That(ShipEngagement.SelectThreat(candidates, _movement, _weapon, threats,
                    FreeFocusFireClaim.Instance), Is.SameAs(fighters), "The squadron attacking team wings first.");
                Assert.That(ShipEngagement.Outranks(fighters, bombers, _weapon, threats), Is.True);
                Assert.That(ShipEngagement.Outranks(_target, bombers, _weapon, threats), Is.False);
                threats.PicksStrikecraft = false;
                Assert.That(ShipEngagement.SelectThreat(candidates, _movement, _weapon, threats,
                    FreeFocusFireClaim.Instance), Is.SameAs(_target), "Other ships leave squadrons to their guns.");
            }
            finally
            {
                Object.DestroyImmediate(bomberObject);
                Object.DestroyImmediate(fighterObject);
            }
        }

        // User 2026-12-01: only anti-strikecraft escorts pick squadrons; other ships leave them to their guns.
        [TestCase(UnitRole.AntiStrikecraft, ShipClass.Corvette, true)]
        [TestCase(UnitRole.AntiStrikecraft | UnitRole.Fast, ShipClass.Frigate, true)]
        [TestCase(UnitRole.AntiStrikecraft | UnitRole.Carrier, ShipClass.Frigate, false)]
        [TestCase(UnitRole.AntiStrikecraft, ShipClass.Cruiser, false)]
        [TestCase(UnitRole.AntiStrikecraft, ShipClass.BattleCruiser, false)]
        [TestCase(UnitRole.Dps, ShipClass.Corvette, false)]
        public void PicksStrikecraft_OnlyAntiStrikecraftEscortsThatAreNotCarriers(UnitRole roles, ShipClass shipClass,
            bool picks)
        {
            Assert.That(ShipEngagement.PicksStrikecraft(roles, shipClass), Is.EqualTo(picks));
        }

        [Test]
        public void SelectThreat_ShipThatDoesNotPickStrikecraftNeverTargetsASquadron()
        {
            GameObject squadronObject = new GameObject("Bombers");
            try
            {
                squadronObject.transform.position = Vector3.right * 30f;
                Target squadron = new Target(squadronObject.transform) { Id = 2 };
                squadron.Health.ShipClass = ShipClass.Bomber;
                _target.Transform.position = Vector3.forward * 90f;
                _target.Health.ShipClass = ShipClass.Frigate;
                FakeShipThreats threats = new FakeShipThreats { PicksStrikecraft = false };
                threats.SelfAttackers.Add(squadron);

                Assert.That(ShipEngagement.SelectThreat(new IEntity[] { squadron }, _movement, _weapon, threats,
                    FreeFocusFireClaim.Instance), Is.Null, "Squadrons alone: the hull keeps its heading.");
                Assert.That(ShipEngagement.SelectThreat(new IEntity[] { squadron, _target }, _movement, _weapon,
                    threats, FreeFocusFireClaim.Instance), Is.SameAs(_target));
            }
            finally { Object.DestroyImmediate(squadronObject); }
        }

        [Test]
        public void SelectThreat_EnemyAheadBeatsAnAttackerBehindTheHull()
        {
            GameObject behindObject = new GameObject("Frigate astern");
            try
            {
                behindObject.transform.position = Vector3.back * 60f;
                Target behind = new Target(behindObject.transform) { Id = 2, HasOrders = true };
                behind.Health.ShipClass = ShipClass.Frigate;
                _target.Transform.position = Vector3.forward * 90f;
                _target.Health.ShipClass = ShipClass.Frigate;
                _movement.Forward = Vector3.forward;
                FakeShipThreats threats = new FakeShipThreats();
                threats.SelfAttackers.Add(behind);

                Assert.That(ShipEngagement.SelectThreat(new IEntity[] { behind, _target }, _movement, _weapon,
                    threats, FreeFocusFireClaim.Instance), Is.SameAs(_target), "No 180° turn while an enemy is ahead.");
                Assert.That(ShipEngagement.SelectThreat(new IEntity[] { behind }, _movement, _weapon,
                    threats, FreeFocusFireClaim.Instance), Is.SameAs(behind), "With nothing ahead the ship turns.");
            }
            finally { Object.DestroyImmediate(behindObject); }
        }

        [Test]
        public void Idle_UnderFireTargetsATeamVisibleHostileInReachBeyondOwnRadar()
        {
            _target.Transform.position = Vector3.forward * 90f;
            FakeShipThreats threats = new FakeShipThreats { WasDamagedRecently = true };
            threats.TeamVisible.Add(_target);
            IdleState state = new IdleState(_movement, _weapon, new Radar(), new TargetGroupFactory(), threats, FreeFocusFireClaim.Instance, _clock);

            state.Tick(0.1f);
            state.Tick(ShipEngagement.FACING_DWELL_SECONDS);

            Assert.That(_movement.LookTarget, Is.SameAs(_target));
        }

        [Test]
        public void Idle_EnemyLeavingReachBeforeTheDwellNeverTurnsTheHull()
        {
            // Engagement range of the fake weapon is 100: the enemy passes through reach and flies off.
            _target.Transform.position = Vector3.forward * 90f;
            Radar radar = new Radar();
            radar.Enemies.Add(_target);
            IdleState state = new IdleState(_movement, _weapon, radar, new TargetGroupFactory(), new FakeShipThreats(),
                FreeFocusFireClaim.Instance, _clock);

            state.Tick(0.1f);
            _target.Transform.position = Vector3.forward * 1000f;
            state.Tick(ShipEngagement.FACING_DWELL_SECONDS);

            Assert.That(_movement.LookTarget, Is.Null, "A passing enemy never swings the hull.");
            Assert.That(_movement.MoveCount, Is.Zero);
        }

        [Test]
        public void Hunt_NoVisibleEnemiesRemainsActiveAndStopsPreviousMovement()
        {
            UnitOrderSettings settings = ScriptableObject.CreateInstance<UnitOrderSettings>();
            try
            {
                var players = TestPlayers.CreateDuel();
                HuntState state = new HuntState(_movement, _weapon, null, new EntityLocator(), null,
                    new VisionService(players, true, () => 0f), settings,
                    TestPlayers.Human, FreeFocusFireClaim.Instance, new FakeShipThreats());
                _movement.MoveToPosition(Vector3.forward * 100f);
                state.Enter();
                state.Tick(0.1f);
                Assert.That(state.IsComplete, Is.False);
                Assert.That(_movement.IsMoving, Is.False);
            }
            finally { Object.DestroyImmediate(settings); }
        }

        [TestCase(0)]
        [TestCase(2)]
        [TestCase(3)]
        public void Hunt_DropsTargetAsSoonAsTeamVisionIsLost(int owner)
        {
            UnitOrderSettings settings = ScriptableObject.CreateInstance<UnitOrderSettings>();
            try
            {
                var players = TestPlayers.CreateTeamGame();
                var vision = new VisionService(players, true, () => 0f);
                PlayerId side = new PlayerId(owner);
                if (owner == 3) _target.Owner = TestPlayers.Human;
                var locator = new EntityLocator();
                locator.AddEntity(_target);
                HuntState state = new HuntState(_movement, _weapon, null, locator, players, vision, settings, side, FreeFocusFireClaim.Instance,
                    new FakeShipThreats());
                const BindingFlags PRIVATE_INSTANCE = BindingFlags.Instance | BindingFlags.NonPublic;
                typeof(HuntState).GetField("_target", PRIVATE_INSTANCE).SetValue(state, _target);
                typeof(HuntState).GetField("_retargetTimer", PRIVATE_INSTANCE).SetValue(state, 100f);
                _movement.MoveToPosition(_target.Transform.position);

                state.Tick(0.1f);

                Assert.That(typeof(HuntState).GetField("_target", PRIVATE_INSTANCE).GetValue(state), Is.Null);
                Assert.That(_movement.IsMoving, Is.False);
            }
            finally { Object.DestroyImmediate(settings); }
        }

        [Test]
        public void AbilityApproach_SuccessfulCastResumesGuard()
        {
            AbilityCaster caster = new AbilityCaster(_target, _movement, TestAbilities.BOOST_ENGINE_POWER);
            RecordingAbility ability = new RecordingAbility();
            var abilityRelations = TestPlayers.CreateDuel();
            ShipAbilityService abilities = new ShipAbilityService(new AbilityFactory(ability),
                abilityRelations, new VisionService(abilityRelations, false, () => 0f));
            UnitOrderModel orders = new UnitOrderModel();
            ShipStateMachine machine = new ShipStateMachine();
            _orderSettings = ScriptableObject.CreateInstance<UnitOrderSettings>();
            GuardState guard = new GuardState(_movement, _weapon, new Radar(), null, _orderSettings, new FakeShipThreats(), FreeFocusFireClaim.Instance, _clock);
            IdleState idle = new IdleState(_movement, _weapon, new Radar(), new TargetGroupFactory(), new FakeShipThreats(), FreeFocusFireClaim.Instance, _clock);
            ShipOrderRunner runner = new ShipOrderRunner(_movement, _weapon, orders, machine,
                idle, null, null, null, guard, null, new AbilityApproachState(_movement), abilities, caster, new Radar(), null, new NoTeamContacts(), TestPlayers.Human, FreeFocusFireClaim.Instance, new UnitOrderGroups());
            runner.Start();
            runner.Guard(_target, Vector3.forward * 20f);
            runner.CastAbility(TestAbilities.BOOST_ENGINE_POWER, _target, 100f);
            _movement.FinishLeg();

            runner.Tick(0.1f);

            Assert.That(ability.StartCount, Is.EqualTo(1));
            Assert.That(runner.CurrentOrder, Is.EqualTo(UnitOrderType.Guard));
            Assert.That(machine.CurrentState, Is.SameAs(guard));
            Assert.That(_movement.Destination, Is.EqualTo(_target.Transform.position + Vector3.forward * 20f));
            abilities.Clear();
        }

        [Test]
        public void Guard_RepeatedExplicitOrderCancelsCloak()
        {
            AbilityCaster caster = new AbilityCaster(_target, _movement, TestAbilities.CLOAK);
            var abilityRelations = TestPlayers.CreateDuel();
            ShipAbilityService abilities = new ShipAbilityService(new AbilityFactory(new CloakAbility()),
                abilityRelations, new VisionService(abilityRelations, false, () => 0f));
            UnitOrderModel orders = new UnitOrderModel();
            ShipStateMachine machine = new ShipStateMachine();
            _orderSettings = ScriptableObject.CreateInstance<UnitOrderSettings>();
            GuardState guard = new GuardState(_movement, _weapon, new Radar(), null, _orderSettings, new FakeShipThreats(), FreeFocusFireClaim.Instance, _clock);
            ShipOrderRunner runner = new ShipOrderRunner(_movement, _weapon, orders, machine,
                new IdleState(_movement, _weapon, new Radar(), new TargetGroupFactory(), new FakeShipThreats(), FreeFocusFireClaim.Instance, _clock), null, null, null, guard, null, null, abilities, caster,
                new Radar(), null, new NoTeamContacts(), TestPlayers.Human, FreeFocusFireClaim.Instance, new UnitOrderGroups());
            runner.Start();
            runner.Guard(_target, Vector3.forward * 20f);
            Assert.That(abilities.TryActivate(caster, TestAbilities.CLOAK, null), Is.True);
            Assert.That(caster.Modifiers.IsCloaked, Is.True);

            runner.Guard(_target, Vector3.forward * 20f);

            Assert.That(caster.Modifiers.IsCloaked, Is.False);
            Assert.That(caster.Slots[0].State, Is.EqualTo(ShipAbilityState.Recovering));
            Assert.That(_movement.MoveCount, Is.EqualTo(1));
            abilities.Clear();
        }

        [Test]
        public void AttackMove_SameDestinationNewEngagementReplacesMembership()
        {
            AbilityCaster caster = new AbilityCaster(_target, _movement, TestAbilities.BOOST_ENGINE_POWER);
            var abilityRelations = TestPlayers.CreateDuel();
            ShipAbilityService abilities = new ShipAbilityService(new AbilityFactory(new RecordingAbility()),
                abilityRelations, new VisionService(abilityRelations, false, () => 0f));
            Radar radar = new Radar();
            AttackMoveState attackMove = new AttackMoveState(_movement, _weapon, radar, new FakeShipThreats(), _clock);
            ShipOrderRunner runner = new ShipOrderRunner(_movement, _weapon, new UnitOrderModel(),
                new ShipStateMachine(), new IdleState(_movement, _weapon, radar, new TargetGroupFactory(), new FakeShipThreats(), FreeFocusFireClaim.Instance, _clock), null, null, attackMove,
                null, null, null, abilities, caster, radar, null, new NoTeamContacts(), TestPlayers.Human, FreeFocusFireClaim.Instance, new UnitOrderGroups());
            runner.Start();
            AttackMoveEngagement first = new AttackMoveEngagement();
            AttackMoveEngagement second = new AttackMoveEngagement();
            runner.AttackMoveTo(Vector3.forward * 100f, first);
            first.Report(0, new[] { _target });

            runner.AttackMoveTo(Vector3.forward * 100f, second);

            Assert.That(first.Contains(_target), Is.False);
            Assert.DoesNotThrow(() => second.Report(0, new[] { _target }));
            Assert.That(second.Contains(_target), Is.True);
            Assert.That(_movement.MoveCount, Is.EqualTo(2));
            runner.Release();
        }

        [Test]
        public void AnchoredShip_RefusesMovementOrdersAndStillAttacks()
        {
            AbilityCaster caster = new AbilityCaster(_target, _movement, TestAbilities.BOOST_ENGINE_POWER);
            var relations = TestPlayers.CreateDuel();
            ShipAbilityService abilities = new ShipAbilityService(new AbilityFactory(new RecordingAbility()),
                relations, new VisionService(relations, false, () => 0f));
            Radar radar = new Radar();
            UnitOrderModel orders = new UnitOrderModel();
            ShipStateMachine machine = new ShipStateMachine();
            AttackTargetState attack = new AttackTargetState(null, _weapon, _movement, FreeFocusFireClaim.Instance);
            ShipOrderRunner runner = new ShipOrderRunner(_movement, _weapon, orders, machine,
                new IdleState(_movement, _weapon, radar, new TargetGroupFactory(), new FakeShipThreats(), FreeFocusFireClaim.Instance, _clock), null, attack, null, null, null,
                new AbilityApproachState(_movement), abilities, caster, radar, null, new NoTeamContacts(), TestPlayers.Human, FreeFocusFireClaim.Instance, new UnitOrderGroups());
            runner.Start();
            caster.Modifiers.AddMovementAnchor();

            runner.MoveTo(new Vector3(500f, 0f, 0f));
            runner.MoveAlong(new[] { new Vector3(500f, 0f, 0f) });
            runner.AttackMoveTo(new Vector3(500f, 0f, 0f), new AttackMoveEngagement());
            runner.Hunt();
            runner.Guard(_target, Vector3.zero);
            runner.CastAbility(TestAbilities.TRACTOR_BEAM, _target, 100f);
            Assert.That(orders.Current, Is.EqualTo(UnitOrderType.None));
            Assert.That(runner.CurrentOrder, Is.EqualTo(UnitOrderType.None), "An anchored ship cannot approach to cast.");
            Assert.That(_movement.MoveCount, Is.Zero);

            runner.Attack(_target, Vector3.zero);
            Assert.That(orders.Current, Is.EqualTo(UnitOrderType.Attack));
            runner.MoveTo(new Vector3(500f, 0f, 0f));
            Assert.That(orders.Current, Is.EqualTo(UnitOrderType.Attack), "A refused order keeps the current one.");
            abilities.Clear();
        }

        [Test]
        public void AnchoredAttack_HoldsAndTurnsWithoutApproachLegs()
        {
            AttackTargetState state = new AttackTargetState(null, _weapon, _movement, FreeFocusFireClaim.Instance);
            _movement.IsAnchored = true;
            state.SetData(_target, Vector3.zero, UnitOrderModel.NO_HARD_POINT);
            for (int i = 0; i < 40; i++) state.Tick(0.1f);

            Assert.That(_movement.MoveCount, Is.Zero, "An anchored ship must not plan approach or stall-retry legs.");
            Assert.That(_movement.LookTarget, Is.SameAs(_target));
            Assert.That(state.HasReachedRange, Is.False, "A target out of reach is not reached.");

            _target.Transform.position = Vector3.right * 70f;
            state.Tick(0.1f);
            Assert.That(_movement.HeldTarget, Is.SameAs(_target));
            Assert.That(state.HasReachedRange, Is.True);

            _target.Transform.position = Vector3.right * 500f;
            _movement.IsAnchored = false;
            state.Tick(0.1f);
            Assert.That(_movement.MoveCount, Is.EqualTo(1), "Once the well ends the ship approaches again.");
        }

        [Test]
        public void AbilityFacing_NewOrdersWaitAndCastsAreRefusedUntilFacingEnds()
        {
            AbilityCaster caster = new AbilityCaster(_target, _movement, TestAbilities.BOOST_ENGINE_POWER);
            var relations = TestPlayers.CreateDuel();
            ShipAbilityService abilities = new ShipAbilityService(new AbilityFactory(new RecordingAbility()),
                relations, new VisionService(relations, false, () => 0f));
            Radar radar = new Radar();
            UnitOrderModel orders = new UnitOrderModel();
            ShipStateMachine machine = new ShipStateMachine();
            IdleState idle = new IdleState(_movement, _weapon, radar, new TargetGroupFactory(), new FakeShipThreats(), FreeFocusFireClaim.Instance, _clock);
            AttackTargetState attack = new AttackTargetState(null, _weapon, _movement, FreeFocusFireClaim.Instance);
            AbilityApproachState approach = new AbilityApproachState(_movement);
            ShipOrderRunner runner = new ShipOrderRunner(_movement, _weapon, orders, machine,
                idle, null, attack, null, null, null, approach, abilities, caster, radar, null,
                new NoTeamContacts(), TestPlayers.Human, FreeFocusFireClaim.Instance, new UnitOrderGroups());
            runner.Start();
            runner.BeginAbilityFacing();

            runner.Attack(_target, Vector3.zero);
            runner.CastAbility(TestAbilities.TRACTOR_BEAM, _target, 100f);

            Assert.That(runner.IsAbilityFacing, Is.True, "An order must not cancel an ability that steers the hull.");
            Assert.That(orders.Current, Is.EqualTo(UnitOrderType.Attack));
            Assert.That(machine.CurrentState, Is.SameAs(idle));

            runner.EndAbilityFacing();

            Assert.That(machine.CurrentState, Is.SameAs(attack), "The waiting order starts once facing ends.");
            abilities.Clear();
        }

        [Test]
        public void AnchoredShip_RetreatEndsTheGravityWellAndLeaves()
        {
            AbilityCaster caster = new AbilityCaster(_target, _movement, TestAbilities.INTERDICT);
            var relations = TestPlayers.CreateDuel();
            ShipAbilityService abilities = new ShipAbilityService(new AbilityFactory(new AnchorAbility()),
                relations, new VisionService(relations, false, () => 0f));
            Radar radar = new Radar();
            UnitOrderModel orders = new UnitOrderModel();
            ShipStateMachine machine = new ShipStateMachine();
            ShipOrderRunner runner = new ShipOrderRunner(_movement, _weapon, orders, machine,
                new IdleState(_movement, _weapon, radar, new TargetGroupFactory(), new FakeShipThreats(), FreeFocusFireClaim.Instance, _clock), new NavigateState(_movement), null, null, null, null,
                new AbilityApproachState(_movement), abilities, caster, radar, null, new NoTeamContacts(), TestPlayers.Human, FreeFocusFireClaim.Instance, new UnitOrderGroups());
            runner.Start();
            Assert.That(abilities.TryActivate(caster, TestAbilities.INTERDICT, null), Is.True);
            Assert.That(caster.Modifiers.IsAnchored, Is.True);

            runner.Retreat(new Vector3(500f, 0f, 0f));

            Assert.That(caster.Slots[0].State, Is.Not.EqualTo(ShipAbilityState.Active));
            Assert.That(caster.Modifiers.IsAnchored, Is.False);
            Assert.That(orders.Current, Is.EqualTo(UnitOrderType.Retreat));
            Assert.That(_movement.MoveCount, Is.EqualTo(1));
            abilities.Clear();
        }

        private sealed class AbilityCaster : IAbilityCasterFacade
        {
            private readonly Movement _movement;
            public IReadOnlyList<ShipAbilitySlot> Slots { get; }
            public CombatModifiers Modifiers { get; } = new CombatModifiers();
            public Vector3 WorldPosition => _movement.CurrentPosition;
            public IEntity Entity { get; }
            public IHealthModelObserver Health => Entity.Health();
            public float RadarRange => 100f;
            public bool PicksStrikecraft { get; set; } = true;
            public AbilityCaster(IEntity entity, Movement movement, ShipAbilityId id)
            {
                Entity = entity;
                _movement = movement;
                ShipAbilityDefinition definition = new ShipAbilityDefinition();
                typeof(ShipAbilityDefinition).GetField("settings", BindingFlags.NonPublic | BindingFlags.Instance)
                    .SetValue(definition, id switch
                    {
                        TestAbilities.CLOAK => new CloakSettings(),
                        TestAbilities.INTERDICT => new GravityWellSettings(),
                        _ => (ShipAbilitySettings)new BoostEnginePowerSettings()
                    });
                typeof(ShipAbilityDefinition).GetField("canCancel", BindingFlags.NonPublic | BindingFlags.Instance)
                    .SetValue(definition, true);
                Slots = new[] { new ShipAbilitySlot(this, definition, id) };
            }
        }

        [TestCase("attack")]
        [TestCase("formation")]
        [TestCase("minimum-range")]
        [TestCase("hardpoint")]
        [TestCase("artillery")]
        [TestCase("attack-move")]
        [TestCase("guard")]
        [TestCase("hunt")]
        public void CombatRangeHold_AllBranchesHoldAndFaceTheTargetAndCancelOnExit(string branch)
        {
            const BindingFlags PRIVATE_INSTANCE = BindingFlags.Instance | BindingFlags.NonPublic;
            _target.Transform.position = Vector3.right * 40f;
            _orderSettings = ScriptableObject.CreateInstance<UnitOrderSettings>();
            Radar radar = new Radar();
            radar.Enemies.Add(_target);
            IShipState state;
            if (branch == "attack-move")
            {
                _target.Transform.position = Vector3.right * 95f;
                var attackMove = new AttackMoveState(_movement, _weapon, radar, new FakeShipThreats(), _clock);
                attackMove.SetData(Vector3.zero, new AttackMoveEngagement());
                attackMove.Enter();
                // Attack-move turns to its enemy only once the ship has reached its slot.
                _movement.FinishLeg();
                typeof(AttackMoveState).GetField("_facingTarget", PRIVATE_INSTANCE).SetValue(attackMove, _target);
                SettleFacing(attackMove, _target);
                state = attackMove;
            }
            else if (branch == "guard")
            {
                var guard = new GuardState(_movement, _weapon, radar, null, _orderSettings, new FakeShipThreats(), FreeFocusFireClaim.Instance, _clock);
                guard.SetData(_target, Vector3.zero);
                typeof(GuardState).GetField("_engagementTarget", PRIVATE_INSTANCE).SetValue(guard, _target);
                SettleFacing(guard, _target);
                state = guard;
            }
            else if (branch == "hunt")
            {
                var players = TestPlayers.CreateDuel();
                var vision = new VisionService(players, true, () => 0f);
                vision.Register(TestPlayers.Human, _target.Transform, 100f);
                var hunt = new HuntState(_movement, _weapon, null, new EntityLocator(), players,
                    vision, _orderSettings, TestPlayers.Human, FreeFocusFireClaim.Instance, new FakeShipThreats());
                typeof(HuntState).GetField("_target", PRIVATE_INSTANCE).SetValue(hunt, _target);
                typeof(HuntState).GetField("_retargetTimer", PRIVATE_INSTANCE).SetValue(hunt, 100f);
                SettleFacing(hunt, _target);
                state = hunt;
            }
            else
            {
                if (branch == "artillery") _target.Transform.position = Vector3.right * 180f;
                if (branch == "hardpoint")
                {
                    _target.Health.ShipClass = ShipClass.BattleCruiser;
                    _target.NavigationRadius = 150f;
                    _target.HasHealthFacade = true;
                }
                var attack = new AttackTargetState(new TargetGroupFactory(), _weapon, _movement, FreeFocusFireClaim.Instance,
                    branch == "artillery" ? new ArtilleryCapability(200f) : null);
                attack.SetData(_target, branch == "formation" ? Vector3.forward * 20f : Vector3.zero,
                    UnitOrderModel.NO_HARD_POINT);
                if (branch == "minimum-range") _movement.MoveToPosition(Vector3.forward * 100f);
                attack.Enter();
                state = attack;
            }

            state.Tick(0.1f);
            Assert.That(_movement.HeldTarget, Is.SameAs(_target));
            Assert.That(_movement.LookTarget, Is.SameAs(_target));

            state.Exit();
            Assert.That(_movement.HeldTarget, Is.Null);
            Assert.That(_movement.IsMoving, Is.False);
        }

        [Test]
        public void Attack_ChangingTargetCancelsOldHoldBeforeNextTick()
        {
            _target.Transform.position = Vector3.right * 40f;
            var state = new AttackTargetState(null, _weapon, _movement, FreeFocusFireClaim.Instance);
            state.SetData(_target);
            state.Tick(0.1f);

            state.SetData(new Target(_target.Transform) { Id = 2 });

            Assert.That(_movement.HeldTarget, Is.Null);
            Assert.That(_movement.IsMoving, Is.False);
        }

        [Test]
        public void Guard_LosingTargetAtHomeCancelsHoldWithoutStartingFollow()
        {
            const BindingFlags PRIVATE_INSTANCE = BindingFlags.Instance | BindingFlags.NonPublic;
            _orderSettings = ScriptableObject.CreateInstance<UnitOrderSettings>();
            _movement.CurrentPosition = _target.Transform.position;
            var radar = new Radar();
            radar.Enemies.Add(_target);
            var state = new GuardState(_movement, _weapon, radar, null, _orderSettings, new FakeShipThreats(), FreeFocusFireClaim.Instance, _clock);
            state.SetData(_target, Vector3.zero);
            typeof(GuardState).GetField("_engagementTarget", PRIVATE_INSTANCE).SetValue(state, _target);
            state.Tick(0.1f);
            int plans = _movement.MoveCount;

            radar.Enemies.Remove(_target);
            state.Tick(0.1f);

            Assert.That(_movement.HeldTarget, Is.Null);
            Assert.That(_movement.IsMoving, Is.False);
            Assert.That(_movement.MoveCount, Is.EqualTo(plans));
        }

        private sealed class AbilityFactory : IShipAbilityFactory
        {
            private readonly IShipAbility _ability;
            public AbilityFactory(IShipAbility ability) => _ability = ability;
            public IShipAbility Create(ShipAbilityDefinition definition) => _ability;
        }

        private sealed class AnchorAbility : IStoppableShipAbility
        {
            private IAbilityCasterFacade _caster;
            public void Start(IAbilityCasterFacade caster, ShipAbilityDefinition definition, IEntity target)
            {
                _caster = caster;
                caster.Modifiers.AddMovementAnchor();
            }

            public void Stop()
            {
                if (_caster == null) return;
                _caster.Modifiers.RemoveMovementAnchor();
                _caster = null;
            }
        }

        private sealed class RecordingAbility : IShipAbility
        {
            public int StartCount { get; private set; }
            public void Start(IAbilityCasterFacade caster, ShipAbilityDefinition definition, IEntity target) => StartCount++;
        }

        private sealed class Movement : IShipMovement
        {
            private IEntity _heldTarget;
            public IEntity HeldTarget => _heldTarget;
            public IEntity LookTarget { get; private set; }
            public Vector3 CurrentPosition { get; set; }
            public Vector3 Forward { get; set; } = Vector3.forward;
            public Vector3 Destination { get; private set; }
            public bool IsMoving { get; private set; }
            public bool IsArriving { get; set; }
            public bool FailMoves { get; set; }
            public bool LastPreserveCourse { get; private set; }
            public float NavigationRadius { get; set; } = 5f;
            public int MoveCount { get; private set; }
            public float CurrentSpeed { get; set; } = 10f;
            public float PaceSpeed { get; set; } = 10f;
            public float UndamagedPaceSpeed { get; set; } = 10f;
            public bool IsAnchored { get; set; }
            public float SpeedCap { get; private set; } = float.PositiveInfinity;
            public void SetSpeedCap(float cap) => SpeedCap = cap;
            public int OrderGroup { get; private set; }
            public void JoinOrderGroup(int group, ShipGroupFormation formation) => OrderGroup = group;
            public void MoveToPosition(Vector3 position, bool preserveCourse = false)
            {
                CancelCombatHold();
                Destination = position; IsMoving = !FailMoves; LastPreserveCourse = preserveCourse; MoveCount++;
            }
            public void FinishLeg() { CurrentPosition = Destination; IsMoving = false; }
            public void LookAtTarget(IEntity target) => LookTarget = target;
            public Vector3? LookDirection { get; private set; }
            public void LookInDirection(Vector3 direction) => LookDirection = direction;
            public float GetRange(Vector3 position) => Vector3.Distance(CurrentPosition, position);
            public void Stop() { CancelCombatHold(); IsMoving = false; }
            // False: another hull or slot is on the spot the ship flies over. StopSpot: the free spot ahead, if any.
            public bool IsSpotFree { get; set; } = true;
            public Vector3? StopSpot { get; set; }
            public bool CanStopHere() => IsSpotFree;
            public bool TryFindStopSpot(out Vector3 spot)
            {
                spot = StopSpot ?? default;
                return StopSpot.HasValue;
            }
            public void HoldPosition(IEntity target)
            {
                if (ReferenceEquals(_heldTarget, target)) return;
                Stop();
                _heldTarget = target;
            }
            public void CancelCombatHold() => _heldTarget = null;
        }

        private sealed class Weapon : IWeaponComponent
        {
            public bool UseSiegeApproach { get; set; }
            public Vector3 HardPointApproach { get; set; }
            public int HardPointApproachCalls { get; private set; }
            public float AttackDistance => 100f;
            public TargetPreference PreferredTarget { get; set; } = TargetPreference.Ships;
            public float GetEngagementRange(ShipClass targetClass) => 100f;
            public bool HasEnoughRange(float distance, float contactDistance, ShipClass targetClass) =>
                distance <= Mathf.Max(80f, contactDistance * 1.15f);
            public bool IsWithinReach(float distance, float contactDistance, ShipClass targetClass) =>
                distance <= Mathf.Max(100f, contactDistance * 1.15f);
            public bool CanUseSiegeApproach(IEntity target) => UseSiegeApproach;
            public bool TryGetHardPointApproach(TargetGroup target, out Vector3 offset)
            {
                HardPointApproachCalls++;
                offset = HardPointApproach;
                return true;
            }
            public int MainTargetAdds { get; private set; }
            public void AddTarget(TargetGroup data, AttackType type)
            {
                if (type != AttackType.Base) MainTargetAdds++;
            }

            public void AddBaseTarget(IEntity enemy) { }
            public bool HasTarget(IDamageableFacade healthFacade) => false;
            public void ResetTarget() { }
            public bool SpreadsFire { get; private set; }
            public void SetSpreadFire(bool spreads) => SpreadsFire = spreads;
            public void Release() { }
        }

        private sealed class Radar : IRadarComponent
        {
            public ObservableList<IEntity> Enemies { get; } = new ObservableList<IEntity>();
            public bool HasEnemy(IEntity entity) => Enemies.Contains(entity);
        }

        private sealed class ArtilleryCapability : IArtilleryCapability
        {
            private float _range;
            public int ArtilleryRevision { get; private set; }
            public ArtilleryCapability(float range) => _range = range;
            public float GetArtilleryRange(ShipClass targetClass) => _range;

            public void SetReach(float range)
            {
                _range = range;
                ArtilleryRevision++;
            }
        }

        private sealed class Target : IEntity, IEntityTransformFacade, INavigationFootprintFacade, IStationHullFacade,
            IDamageableFacade, IUnitOrderObserverFacade, IStructureKindFacade
        {
            /// <summary>A station, platform or mining facility: it never moves.</summary>
            public bool IsStructure { get; set; }
            public StructureKind Kind => StructureKind.DefendPlatform;
            public int TypeId => 0;
            public long Id { get; set; } = 1;
            public Health Health { get; } = new Health();
            public IEntityStatus Status => Health;
            public PlayerId Owner { get; set; } = TestPlayers.Enemy;
            public Transform Transform { get; }
            public float NavigationRadius { get; set; } = 5f;
            public float HullRadius { get; set; }
            public bool HasStationHull { get; set; } = true;
            public bool HasHealthFacade { get; set; }
            // Mobile units (ships, squadrons) take orders; structures such as satellites do not.
            public bool HasOrders { get; set; }
            /// <summary>Null: the target exposes no hardpoints.</summary>
            public StationHardPoints HardPoints { get; set; }
            public UnitOrderType CurrentOrder => UnitOrderType.None;
            public IEntity AttackTarget => null;
            public float HullBottom => -1f;
            public float HullTop => 1f;
            public float GetHullRadius(Vector3 center) => HullRadius;
            public bool IsHullBox(Collider collider) => false;
            public void ApplyDamage(float damage, DamageType damageType, int id) => throw new NotSupportedException();
            public Target(Transform transform) => Transform = transform;
            public T GetFacade<T>() where T : IEntityFacade =>
                EmpireAtWar.Tests.Editor.TestHealthFacade.TryGet(Status, out T healthFacade) ? healthFacade :
                this is T facade ? facade : throw new InvalidOperationException(typeof(T).Name);
            public bool TryGetFacade<T>(out T facade) where T : IEntityFacade
            { if (EmpireAtWar.Tests.Editor.TestHealthFacade.TryGet(Status, out facade)) return true;

                if (HardPoints is T hardPoints)
                { facade = hardPoints; return true; }
                if ((HasStationHull || typeof(T) != typeof(IStationHullFacade)) &&
                    (HasHealthFacade || typeof(T) != typeof(IDamageableFacade)) &&
                    (HasOrders || typeof(T) != typeof(IUnitOrderObserverFacade)) &&
                    (IsStructure || typeof(T) != typeof(IStructureKindFacade)) && this is T found)
                { facade = found; return true; }
                facade = default;
                return false;
            }
        }

        private sealed class StationHardPoints : IHardPointsFacade
        {
            public StationHardPoints(params IHardPointStatus[] hardPoints) => HardPoints = hardPoints;

            public IReadOnlyList<IHardPointStatus> HardPoints { get; }
        }

        private sealed class StationHardPoint : IHardPointStatus
        {
            public StationHardPoint(Vector3 position) => Position = position;

            public event Action OnHardPointHealthChanged { add { } remove { } }
            public event Action OnDestroyed { add { } remove { } }

            public HardPointType HardPointType => HardPointType.Weapon;
            public float HealthPercentage => 1f;
            public int Id => 0;
            public int Generation => 0;
            public bool IsDestroyed { get; set; }
            public Vector3 Position { get; }
            public Transform Transform => null;
            public Transform Pivot => null;
            public float Health => 1f;
            public float MaxHealth => 1f;
            public bool IsInstalled { get; set; } = true;

            public bool TryGetWeaponType(out WeaponType weaponType)
            {
                weaponType = default;
                return false;
            }

            public bool TryGetWeaponProfile(out WeaponProfile profile)
            {
                profile = null;
                return false;
            }
        }

        private sealed class Health : IHealthModelObserver
        {
            public event Action OnDestroy { add { } remove { } }
            public event Action OnValueChanged { add { } remove { } }
            public IReadOnlyList<IReadOnlyHardPointModel> HardPointModels => Array.Empty<HardPointModel>();
            public float Hull => 1f;
            public ShipClass ShipClass { get; set; } = ShipClass.Capital;
            public bool HasLiveHardPoints => true;
            public float HullPercentage => 1f;
            public float Shields => 1f;
            public float ShieldPercentage => 1f;
            public bool IsDestroyed { get; set; }
            public bool IsLostShieldGenerator => false;
            public bool HasUnits => true;
            public PlayerId Owner => TestPlayers.Enemy;
            public bool HasShields => true;
            public IHardPointTarget[] GetShipUnits(HardPointType type) => Array.Empty<IHardPointTarget>();
        }
    }
}
