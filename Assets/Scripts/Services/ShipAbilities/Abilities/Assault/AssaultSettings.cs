using System;
using EmpireAtWar.Components.Combat;
using UnityEngine;

namespace EmpireAtWar.Services.ShipAbilities.Abilities
{
    [Serializable]
    public sealed class AssaultSettings : ShipAbilitySettings
    {
        [SerializeField] private CombatStatModifier statModifier;

        public CombatStatModifier StatModifier => statModifier;
        // The bonus applies to the target the ship is attacking.
        public override bool WaitsForOrderedTarget => true;

        public override IShipAbility CreateAbility(ShipAbilityDependencies dependencies) =>
            new AssaultAbility(this);
    }
}
