using System;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Core;
using NumericsQuaternion = System.Numerics.Quaternion;
using NumericsVector3 = System.Numerics.Vector3;

namespace EmpireAtWar.Battle.Entities.Ships
{
    [Serializable]
    public class ShipMoveModel : Model, IShipEngineAudioObserver
    {
        private const float OFFSET_HYPERSPACE_JUMP = 1000f;
        private const float POSITION_TOLERANCE = 0.05f;
        // Height per unit flown while a ship dives or climbs clear of another hull (~14°).
        private const float DIVE_SLOPE = 0.25f;
        private const float MIN_DIVE_RATE_SHARE = 0.25f;

        private readonly IShipMoveData _shipMoveData;

        private readonly CombatModifiers _modifiers;

        private float _speedCoefficient = 1f;

        /// <summary>Own top speed: data, engine damage and combat modifiers, before any group speed cap.</summary>
        public float BaseSpeed => _shipMoveData.Speed * _speedCoefficient * _modifiers.SpeedMultiplier;
        /// <summary><see cref="BaseSpeed"/> without engine damage; reference for the pace straggler floor.</summary>
        public float UndamagedSpeed => _shipMoveData.Speed * _modifiers.SpeedMultiplier;
        public float Speed => Math.Min(BaseSpeed, SpeedCap);
        public float DataSpeed => _shipMoveData.Speed;
        /// <summary>Engine damage factor: 1 intact, down to the data's minimum with every engine lost.</summary>
        public float EngineCoefficient => _speedCoefficient;
        /// <summary>Group pace limit; <see cref="float.PositiveInfinity"/> when uncapped.</summary>
        public float SpeedCap { get; private set; } = float.PositiveInfinity;
        /// <summary>Base height: the ship type's flight level. Routes and destinations stay at this height.</summary>
        public float Height => _shipMoveData.Height;
        /// <summary>Shift off <see cref="Height"/> now (plan Ship_Height_Separation); never part of a route.</summary>
        public float HeightOffset { get; private set; }
        public float HeightOffsetTarget { get; private set; }
        /// <summary>Visible height: <see cref="Height"/> + <see cref="HeightOffset"/>.</summary>
        public float CurrentHeight => Height + HeightOffset;
        public float ClimbRate => _shipMoveData.ClimbRate;
        /// <summary>Units per second the height changes at full speed: the dive slope times the ship's speed, so a
        /// height change is a shallow dive along the flight path; never above <see cref="ClimbRate"/>, and slow hulls
        /// keep a share of it so they still clear in time.</summary>
        public float DiveRate => Math.Clamp(DIVE_SLOPE * Speed, MIN_DIVE_RATE_SHARE * ClimbRate, ClimbRate);
        public float HullBottom => _shipMoveData.HullBottom;
        public float HullTop => _shipMoveData.HullTop;
        public float RotationSpeed => _shipMoveData.RotationSpeed;
        public float TurnAcceleration => _shipMoveData.TurnAcceleration;
        public float HyperSpaceDuration => _shipMoveData.HyperSpaceDuration;
        public float BodyRotationMaxAngle => _shipMoveData.BodyRotationMaxAngle;
        public float NavigationRadius => _shipMoveData.NavigationRadius;
        /// <summary>Baked hull half-length and half-width: the box speed planning keeps clear.</summary>
        public float HullHalfLength => _shipMoveData.HullHalfLength;
        public float HullHalfWidth => _shipMoveData.HullHalfWidth;
        public bool IgnoresMapObstacles => _shipMoveData.IgnoresMapObstacles;
        public MovementPhase Phase { get; private set; } = MovementPhase.Arriving;
        public NumericsVector3 Destination { get; private set; }
        public NumericsVector3? PendingDestination { get; private set; }
        public NumericsVector3? LastRequest { get; private set; }
        public bool IsMoving => Phase == MovementPhase.Moving ||
            Phase == MovementPhase.Arriving && PendingDestination.HasValue;
        public NumericsVector3 JumpPosition { get; private set; }
        public NumericsQuaternion StartRotation { get; private set; } = NumericsQuaternion.Identity;
        public NumericsVector3 HyperSpacePosition { get; private set; }

        public ShipMoveModel(IShipMoveData shipMoveData, CombatModifiers modifiers)
        {
            _shipMoveData = shipMoveData;
            _modifiers = modifiers;
        }

        public void ConfigureSpawnPose(NumericsVector3 position, NumericsQuaternion rotation)
        {
            HyperSpacePosition = position;
            StartRotation = rotation;
            JumpPosition = position - NumericsVector3.Transform(NumericsVector3.UnitZ,
                rotation) * OFFSET_HYPERSPACE_JUMP;
        }

        public void ApplyMoveCoefficient(float coefficient) => _speedCoefficient = coefficient;

        public void SetSpeedCap(float cap) => SpeedCap = cap;

        public void SetHeightOffsetTarget(float target) => HeightOffsetTarget = target;

        /// <summary>A loaded ship: the height it was saved at gives back its offset, held until something sets a new
        /// target. Saves carry the live position, never the offset itself.</summary>
        public void RestoreHeight(float savedHeight)
        {
            float offset = savedHeight - Height;
            HeightOffset = Math.Abs(offset) < POSITION_TOLERANCE ? 0f : offset;
            HeightOffsetTarget = HeightOffset;
        }

        /// <summary>Moves the offset toward its target by at most <see cref="ClimbRate"/> × <paramref name="deltaTime"/>.</summary>
        /// <summary>Moves the offset toward its target along the dive path: <see cref="DiveRate"/> at full speed, less in
        /// proportion while slower, nothing while the ship stands.</summary>
        public void StepHeightOffset(float deltaTime, float currentSpeed)
        {
            float speed = Speed;
            if (speed <= 0f || currentSpeed <= 0f) return;
            float gap = HeightOffsetTarget - HeightOffset;
            float step = DiveRate * Math.Min(1f, currentSpeed / speed) * deltaTime;
            HeightOffset = Math.Abs(gap) <= step ? HeightOffsetTarget : HeightOffset + Math.Sign(gap) * step;
        }

        public bool IsSameRequest(NumericsVector3 destination) =>
            LastRequest.HasValue && PositionsEqual(LastRequest.Value, destination);

        public bool HasDestination(NumericsVector3 destination) =>
            (Phase != MovementPhase.Arriving || PendingDestination.HasValue) &&
            PositionsEqual(Destination, destination);

        public void Request(NumericsVector3 destination)
        {
            LastRequest = destination;
            if (Phase == MovementPhase.Arriving) PendingDestination = destination;
        }

        public void Accept(NumericsVector3 destination)
        {
            Destination = destination;
            PendingDestination = null;
            Phase = MovementPhase.Moving;
        }

        public void Queue(NumericsVector3 destination)
        {
            Destination = destination;
            PendingDestination = destination;
        }

        public void Defer(NumericsVector3 destination) => PendingDestination = destination;

        public NumericsVector3? TakePending()
        {
            NumericsVector3? pending = PendingDestination;
            PendingDestination = null;
            return pending;
        }

        public NumericsVector3? FinishArrival()
        {
            NumericsVector3? pending = TakePending();
            Phase = MovementPhase.Idle;
            return pending;
        }

        public void Arrive(NumericsVector3 position)
        {
            Destination = position;
            Phase = MovementPhase.Idle;
        }

        public void StopAt(NumericsVector3 position)
        {
            PendingDestination = null;
            LastRequest = null;
            Destination = position;
            if (Phase != MovementPhase.Arriving) Phase = MovementPhase.Idle;
        }

        private static bool PositionsEqual(NumericsVector3 first, NumericsVector3 second) =>
            Math.Abs(first.X - second.X) < POSITION_TOLERANCE &&
            Math.Abs(first.Y - second.Y) < POSITION_TOLERANCE &&
            Math.Abs(first.Z - second.Z) < POSITION_TOLERANCE;
    }
}
