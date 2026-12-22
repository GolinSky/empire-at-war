using System;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Core;
using NUnit.Framework;
using NumericsQuaternion = System.Numerics.Quaternion;
using NumericsVector3 = System.Numerics.Vector3;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Navigation")]
    public sealed class ShipMoveModelTests
    {
        [Test]
        public void ArrivingComponent_IgnoresCombatFacingAndAttackVoice()
        {
            UnityEngine.GameObject ship = new UnityEngine.GameObject("Arriving ship");
            try
            {
                ShipMoveComponent movement = ship.AddComponent<ShipMoveComponent>();
                ShipMoveModel model = new ShipMoveModel(new ShipMoveDataStub(), new CombatModifiers());
                typeof(MonoComponent<ShipMoveModel>)
                    .GetMethod("SetModel", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    .Invoke(movement, new object[] { model });
                typeof(ShipMoveComponent).GetField("_modifiers",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    .SetValue(movement, new CombatModifiers());
                bool lookingAt = false;
                movement.LookingAt += _ => lookingAt = true;

                Assert.That(movement.IsMoving, Is.False, "Uninitialized ships must not stop before navigation registration.");
                typeof(ShipMoveComponent).GetField("_isNavigationRegistered",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    .SetValue(movement, true);
                Assert.That(movement.IsMoving, Is.True);
                movement.LookAtTarget(null);
                movement.LookInDirection(UnityEngine.Vector3.right);

                Assert.That(lookingAt, Is.False);
                Assert.That(ship.transform.rotation, Is.EqualTo(UnityEngine.Quaternion.identity));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(ship);
            }
        }

        [Test]
        public void ConfigureSpawnPose_HyperSpaceEntryFollowsStartRotation()
        {
            ShipMoveModel model = new ShipMoveModel(new ShipMoveDataStub(), new CombatModifiers());
            NumericsVector3 destination = new NumericsVector3(12f, 5f, -7f);
            NumericsQuaternion rotation = NumericsQuaternion.CreateFromAxisAngle(
                NumericsVector3.UnitY,
                (float)(Math.PI / 2d));

            model.ConfigureSpawnPose(destination, rotation);

            NumericsVector3 jumpDirection = NumericsVector3.Normalize(destination - model.JumpPosition);
            NumericsVector3 forward = NumericsVector3.Normalize(
                NumericsVector3.Transform(NumericsVector3.UnitZ, rotation));
            Assert.That(NumericsVector3.Distance(jumpDirection, forward), Is.LessThan(0.001f));
            Assert.That(Math.Abs(NumericsQuaternion.Dot(model.StartRotation, rotation)),
                Is.GreaterThan(0.999f));
        }

        [Test]
        public void Request_DeduplicatesWithinPositionTolerance()
        {
            ShipMoveModel model = new ShipMoveModel(new ShipMoveDataStub(), new CombatModifiers());
            model.Request(new NumericsVector3(10f, 0f, 0f));

            Assert.That(model.IsSameRequest(new NumericsVector3(9.96f, 0f, 0f)), Is.True);
            Assert.That(model.IsSameRequest(new NumericsVector3(9.94f, 0f, 0f)), Is.False);
        }

        [Test]
        public void Arrival_ExecutesQueuedDestination()
        {
            ShipMoveModel model = new ShipMoveModel(new ShipMoveDataStub(), new CombatModifiers());
            NumericsVector3 destination = new NumericsVector3(10f, 5f, 0f);

            model.Request(destination);
            Assert.That(model.Phase, Is.EqualTo(MovementPhase.Arriving));
            Assert.That(model.FinishArrival(), Is.EqualTo(destination));
            model.Accept(destination);

            Assert.That(model.Phase, Is.EqualTo(MovementPhase.Moving));
            Assert.That(model.IsMoving, Is.True);
        }

        [TestCase(MovementPhase.Arriving)]
        [TestCase(MovementPhase.Idle)]
        [TestCase(MovementPhase.Moving)]
        public void StopAt_ClearsPendingOrders(MovementPhase phase)
        {
            ShipMoveModel model = new ShipMoveModel(new ShipMoveDataStub(), new CombatModifiers());
            NumericsVector3 destination = new NumericsVector3(10f, 5f, 0f);
            if (phase != MovementPhase.Arriving)
            {
                model.FinishArrival();
            }

            if (phase == MovementPhase.Moving)
            {
                model.Accept(destination);
            }

            model.Request(destination);
            model.StopAt(NumericsVector3.Zero);

            Assert.That(model.Phase, Is.EqualTo(phase == MovementPhase.Arriving
                ? MovementPhase.Arriving : MovementPhase.Idle));
            Assert.That(model.PendingDestination, Is.Null);
            Assert.That(model.LastRequest, Is.Null);
        }

        [Test]
        public void PursueDuringMovement_DefersUntilPathCompletes()
        {
            ShipMoveModel model = new ShipMoveModel(new ShipMoveDataStub(), new CombatModifiers());
            model.FinishArrival();
            model.Accept(new NumericsVector3(10f, 5f, 0f));
            NumericsVector3 pursuit = new NumericsVector3(20f, 5f, 0f);

            model.Defer(pursuit);

            Assert.That(model.IsMoving, Is.True);
            Assert.That(model.TakePending(), Is.EqualTo(pursuit));
        }

        [Test]
        public void SpeedCap_LimitsSpeedOnlyBelowOwnSpeedAndKeepsEngineDamage()
        {
            ShipMoveModel model = new ShipMoveModel(new ShipMoveDataStub(), new CombatModifiers());
            float own = model.Speed;

            model.SetSpeedCap(own * 0.5f);
            Assert.That(model.Speed, Is.EqualTo(own * 0.5f));
            Assert.That(model.BaseSpeed, Is.EqualTo(own), "Pace reports must not see their own cap.");

            model.SetSpeedCap(own * 2f);
            Assert.That(model.Speed, Is.EqualTo(own));

            model.ApplyMoveCoefficient(0.25f);
            Assert.That(model.Speed, Is.EqualTo(model.BaseSpeed));
            Assert.That(model.BaseSpeed, Is.LessThan(own));

            model.SetSpeedCap(float.PositiveInfinity);
            Assert.That(model.Speed, Is.EqualTo(model.BaseSpeed));
        }

        [Test]
        public void HeightOffset_StartsAtZero()
        {
            ShipMoveModel model = new ShipMoveModel(new ShipMoveDataStub(), new CombatModifiers());

            Assert.That(model.HeightOffset, Is.EqualTo(0f));
            Assert.That(model.HeightOffsetTarget, Is.EqualTo(0f));
            Assert.That(model.CurrentHeight, Is.EqualTo(model.Height));
        }

        [TestCase(25f)]
        [TestCase(-25f)]
        public void StepHeightOffset_AtFullSpeed_MovesAtDiveRateAndStopsOnTarget(float target)
        {
            ShipMoveModel model = new ShipMoveModel(new ShipMoveDataStub(), new CombatModifiers());
            float step = model.DiveRate * 0.5f;
            model.SetHeightOffsetTarget(target);

            model.StepHeightOffset(0.5f, model.Speed);
            Assert.That(model.HeightOffset, Is.EqualTo(Math.Sign(target) * step).Within(0.0001f));
            Assert.That(model.CurrentHeight, Is.EqualTo(model.Height + model.HeightOffset));

            // Far more time than the climb needs: the offset lands exactly on the target, never past it.
            model.StepHeightOffset(Math.Abs(target) / model.DiveRate * 10f, model.Speed);
            Assert.That(model.HeightOffset, Is.EqualTo(target));
            Assert.That(model.CurrentHeight, Is.EqualTo(model.Height + target));

            // Back to base height the same way.
            model.SetHeightOffsetTarget(0f);
            model.StepHeightOffset(0.5f, model.Speed);
            Assert.That(model.HeightOffset, Is.EqualTo(target - Math.Sign(target) * step).Within(0.0001f));
            model.StepHeightOffset(Math.Abs(target) / model.DiveRate * 10f, model.Speed);
            Assert.That(model.HeightOffset, Is.EqualTo(0f));
            Assert.That(model.CurrentHeight, Is.EqualTo(model.Height));
        }

        [Test]
        public void StepHeightOffset_StandingShip_KeepsItsHeight()
        {
            ShipMoveModel model = new ShipMoveModel(new ShipMoveDataStub(), new CombatModifiers());
            model.SetHeightOffsetTarget(25f);

            model.StepHeightOffset(10f, 0f);

            Assert.That(model.HeightOffset, Is.EqualTo(0f));
        }

        [Test]
        public void StepHeightOffset_SlowerShip_ChangesHeightInProportion()
        {
            ShipMoveModel model = new ShipMoveModel(new ShipMoveDataStub(), new CombatModifiers());
            model.SetHeightOffsetTarget(25f);

            model.StepHeightOffset(0.5f, 0.5f * model.Speed);

            Assert.That(model.HeightOffset, Is.EqualTo(0.5f * model.DiveRate * 0.5f).Within(0.0001f));
        }

        [Test]
        public void DiveRate_IsNeverAboveClimbRate()
        {
            ShipMoveModel model = new ShipMoveModel(new ShipMoveDataStub(), new CombatModifiers());

            Assert.That(model.DiveRate, Is.GreaterThan(0f).And.LessThanOrEqualTo(model.ClimbRate));
        }

        private sealed class ShipMoveDataStub : IShipMoveData
        {
            public float Speed => 10f;
            public float Height => 5f;
            public float ClimbRate => 10f;
            public float HullBottom => -1f;
            public float HullTop => 1f;
            public float HullHalfLength => 1f;
            public float HullHalfWidth => 1f;
            public float RotationSpeed => 2f;
            public float TurnAcceleration => 2f;
            public float HyperSpaceDuration => 1f;
            public float BodyRotationMaxAngle => 10f;
            public float NavigationRadius => 5f;
            public bool IgnoresMapObstacles => false;
        }
    }
}
