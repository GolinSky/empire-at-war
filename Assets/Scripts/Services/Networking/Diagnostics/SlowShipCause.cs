using System;

namespace EmpireAtWar.Services.Networking.Diagnostics
{
    /// <summary>Why a moving ship flies below <see cref="SlowShipClassifier.SLOW_SPEED_RATIO"/> of its data speed; several can hold.</summary>
    [Flags]
    public enum SlowShipCause
    {
        None = 0,
        Pace = 1,
        Ability = 2,
        Engine = 4,
        EnemyEffect = 8,
        Turn = 16,
        /// <summary>No limit applies: accelerating, braking or the route speed profile.</summary>
        Other = 32,
    }
}
