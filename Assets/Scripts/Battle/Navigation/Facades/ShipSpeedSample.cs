using EmpireAtWar.Battle.Entities;
using System;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// One ship's speed parts at one moment: top speed = min(data × engine × modifiers, pace cap).
    /// <see cref="IsMoving"/> excludes the hyperspace arrival.
    /// </summary>
    public readonly struct ShipSpeedSample
    {
        public readonly float DataSpeed;
        public readonly float EngineCoefficient;
        public readonly float SpeedMultiplier;
        /// <summary>Group pace limit; <see cref="float.PositiveInfinity"/> when uncapped.</summary>
        public readonly float SpeedCap;
        public readonly float CurrentSpeed;
        public readonly bool IsMoving;
        public readonly bool IsTurningToRoute;
        public readonly bool IsIonDisabled;
        public readonly bool IsAnchored;

        public ShipSpeedSample(float dataSpeed, float engineCoefficient, float speedMultiplier, float speedCap,
            float currentSpeed, bool isMoving, bool isTurningToRoute, bool isIonDisabled, bool isAnchored)
        {
            DataSpeed = dataSpeed;
            EngineCoefficient = engineCoefficient;
            SpeedMultiplier = speedMultiplier;
            SpeedCap = speedCap;
            CurrentSpeed = currentSpeed;
            IsMoving = isMoving;
            IsTurningToRoute = isTurningToRoute;
            IsIonDisabled = isIonDisabled;
            IsAnchored = isAnchored;
        }

        /// <summary>Top speed before the pace cap.</summary>
        public float OwnSpeed => DataSpeed * EngineCoefficient * SpeedMultiplier;
        public float TopSpeed => Math.Min(OwnSpeed, SpeedCap);
    }
}
