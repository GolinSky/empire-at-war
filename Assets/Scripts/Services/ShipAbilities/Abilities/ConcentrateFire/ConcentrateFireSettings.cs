using System;
using EmpireAtWar.Components.Combat;
using UnityEngine;

namespace EmpireAtWar.Services.ShipAbilities.Abilities
{
    [Serializable]
    public sealed class ConcentrateFireSettings : ShipAbilitySettings
    {
        [SerializeField] private CombatStatModifier allyStatModifier;

        [SerializeField] private float commandRadius;
        [SerializeField] private float targetDamageMultiplier = 1f;

        public CombatStatModifier AllyStatModifier => allyStatModifier;
        public float CommandRadius => commandRadius;
        public float TargetDamageMultiplier => targetDamageMultiplier;
        // The bonus applies to the target the ship is attacking.
        public override bool WaitsForOrderedTarget => true;

        public override IShipAbility CreateAbility(ShipAbilityDependencies dependencies) =>
            new ConcentrateFireAbility(dependencies.Entities, this);
    }
}
