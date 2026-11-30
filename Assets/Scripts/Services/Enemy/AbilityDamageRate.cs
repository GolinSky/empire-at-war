using System;
using EmpireAtWar.Components.AttackComponent;
using EmpireAtWar.Entities.Units;

namespace EmpireAtWar.Services.Enemy
{
    /// <summary>
    /// G8.2: sustained damage of a damage ability for the AI's combat rating: damage per cast over one full cycle
    /// (active time plus recovery), times the ability's own multiplier against each target class.
    /// </summary>
    public readonly struct AbilityDamageRate
    {
        public DamageType DamageType { get; }
        public float DamagePerSecond { get; }
        public Func<ShipClass, float> ClassMultiplier { get; }

        public AbilityDamageRate(DamageType damageType, float damagePerCast, float cycleSeconds,
            Func<ShipClass, float> classMultiplier)
        {
            DamageType = damageType;
            DamagePerSecond = cycleSeconds > 0f ? damagePerCast / cycleSeconds : 0f;
            ClassMultiplier = classMultiplier;
        }
    }
}
