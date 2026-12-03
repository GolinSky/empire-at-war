using System;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;

namespace EmpireAtWar.Battle.Abilities
{
    [Serializable]
    [MovedFrom(false, "EmpireAtWar.Services.ShipAbilities.Abilities", null, null)]
    public sealed class FullSalvoSettings : ShipAbilitySettings
    {
        [SerializeField] private float projectileFireDelayMultiplier = 0.5f;
        [SerializeField] private float otherFireDelayMultiplier = 3f;

        public float ProjectileFireDelayMultiplier => projectileFireDelayMultiplier;
        public float OtherFireDelayMultiplier => otherFireDelayMultiplier;

        public override IShipAbility CreateAbility(ShipAbilityDependencies dependencies) =>
            new FullSalvoAbility(this);
    }
}
