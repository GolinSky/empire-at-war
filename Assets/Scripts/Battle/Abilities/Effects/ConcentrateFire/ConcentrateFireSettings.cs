using System;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Abilities
{
    [Serializable]
    [MovedFrom(false, "EmpireAtWar.Services.ShipAbilities.Abilities", null, null)]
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
