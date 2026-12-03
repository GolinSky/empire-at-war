using System;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Abilities
{
    [Serializable]
    [MovedFrom(false, "EmpireAtWar.Services.ShipAbilities.Abilities", null, null)]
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
