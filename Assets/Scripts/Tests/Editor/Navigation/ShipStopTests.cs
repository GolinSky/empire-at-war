using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Orders;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Navigation")]
    public sealed class ShipStopTests
    {
        [TestCase(UnitOrderType.WaypointMove)]
        [TestCase(UnitOrderType.Retreat)]
        [TestCase(UnitOrderType.Attack)]
        public void Stop_ClearsOrderAndMainTargetAndEntersIdle(UnitOrderType order)
        {
            UnitOrderModel model = new UnitOrderModel();
            FormationPoint destination = new FormationPoint(10f, 20f);
            if (order == UnitOrderType.WaypointMove)
                model.Replace(order, destination,
                    waypoints: new[] { destination, new FormationPoint(30f, 40f) });
            else if (order == UnitOrderType.Retreat)
                model.Replace(order, destination);
            else model.Replace(order);
            FakeMovement movement = new FakeMovement();
            FakeWeapon weapon = new FakeWeapon();
            IdleState idle = new IdleState(movement, weapon, null, null, new FakeShipThreats(), FreeFocusFireClaim.Instance,
                new BattleClock(new SkirmishStateModel()));
            ShipStateMachine stateMachine = new ShipStateMachine();
            stateMachine.SetState(new PassiveState());
            ShipOrderRunner runner = new ShipOrderRunner(orders: model, stateMachine: stateMachine, movement: movement, weapon: weapon,
                idleState: idle, navigateState: null, attackTargetState: null, attackMoveState: null, guardState: null, huntState: null,
                abilityApproachState: null, abilities: null, abilityCaster: null, radar: null, telemetrySource: null,
                teamContacts: new NoTeamContacts(), owner: TestPlayers.Human, focusFire: FreeFocusFireClaim.Instance,
                orderGroups: new UnitOrderGroups());

            runner.Stop();

            Assert.That(model.Current, Is.EqualTo(UnitOrderType.None));
            Assert.That(stateMachine.CurrentState, Is.SameAs(idle));
            Assert.That(weapon.ResetCount, Is.GreaterThanOrEqualTo(1));
            Assert.That(movement.StopCount, Is.EqualTo(1));
            Assert.That(model.AdvanceWaypoint(out _), Is.False);
        }

        private sealed class PassiveState : IShipState
        {
            public bool IsComplete => false;

            public void Enter() { }

            public void Tick(float deltaTime) { }

            public void Exit() { }
        }

        private sealed class FakeWeapon : IWeaponComponent
        {
            public int ResetCount { get; private set; }
            public float AttackDistance => 100f;
            public TargetPreference PreferredTarget => TargetPreference.Ships;

            public float GetEngagementRange(ShipClass targetClass) => 100f;

            public void AddTarget(TargetGroup data, AttackType type) { }

            public void AddBaseTarget(IEntity enemy) { }

            public bool HasTarget(IDamageableFacade healthFacade) => false;

            public bool HasEnoughRange(float distance, float contactDistance, ShipClass targetClass) => true;
            public bool IsWithinReach(float distance, float contactDistance, ShipClass targetClass) => true;
            public bool MainBatteryReaches(IEntity target, float contactDistance, float reachFactor, bool isHolding) => true;
            public bool CanUseSiegeApproach(IEntity target) => false;
            public bool TryGetHardPointApproach(TargetGroup target, out Vector3 offset) =>
                throw new System.NotSupportedException();

            public void ResetTarget() => ResetCount++;
            public void SetSpreadFire(bool spreads) { }

            public void Release() { }
        }

        private sealed class FakeMovement : IShipMovement
        {
            public Vector3 CurrentPosition => Vector3.zero;
            public Vector3 Forward => Vector3.forward;
            public bool IsMoving => false;
            public bool IsArriving => false;
            public float NavigationRadius => 1f;
            public float CurrentSpeed => 1f;
            public float PaceSpeed => 1f;
            public float UndamagedPaceSpeed => 1f;
            public bool IsAnchored => false;
            public void SetSpeedCap(float cap) { }
            public void JoinOrderGroup(int group, ShipGroupFormation formation) { }
            public int StopCount { get; private set; }

            public void MoveToPosition(Vector3 position, bool preserveCourse = false) { }

            public void HoldPosition(IEntity target) { Stop(); }
            public void CancelCombatHold() { }

            public void LookAtTarget(IEntity target) { }
            public void LookInDirection(Vector3 direction) { }

            public float GetRange(Vector3 position) => 0f;

            public void Stop() => StopCount++;
            public bool CanStopHere() => true;
            public bool TryFindStopSpot(out Vector3 spot)
            {
                spot = default;
                return false;
            }
        }
    }
}
