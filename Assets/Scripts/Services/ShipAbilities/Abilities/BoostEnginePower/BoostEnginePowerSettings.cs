using System;
using UnityEngine;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Services.ShipAbilities.Abilities
{
    [Serializable]
    public sealed class BoostEnginePowerSettings : ShipAbilitySettings
    {
        [SerializeField] private CombatStatModifier statModifier;

        public CombatStatModifier StatModifier => statModifier;

        public override IShipAbility CreateAbility(ShipAbilityDependencies dependencies) =>
            new StatModifierAbility(statModifier);
    }
}
