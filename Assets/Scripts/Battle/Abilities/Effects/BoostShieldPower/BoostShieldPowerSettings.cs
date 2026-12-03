using System;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Abilities
{
    [Serializable]
    [MovedFrom(false, "EmpireAtWar.Services.ShipAbilities.Abilities", null, null)]
    public sealed class BoostShieldPowerSettings : ShipAbilitySettings
    {
        [SerializeField] private CombatStatModifier statModifier;

        public CombatStatModifier StatModifier => statModifier;

        public override IShipAbility CreateAbility(ShipAbilityDependencies dependencies) =>
            new StatModifierAbility(statModifier);
    }
}
