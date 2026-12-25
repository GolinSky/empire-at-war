using System;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Abilities
{
    [Serializable]
    [MovedFrom(false, "EmpireAtWar.Services.ShipAbilities.Abilities", null, null)]
    public sealed class PowerToMainBatteriesSettings : ShipAbilitySettings
    {
        [SerializeField] private float fireDelayMultiplier = 0.5f;
        [SerializeField] private CombatStatModifier statModifier = new CombatStatModifier(1f, 1f, 0.25f, 0.5f, 1f);

        public float FireDelayMultiplier => fireDelayMultiplier;
        public CombatStatModifier StatModifier => statModifier;
        public override AbilityUnitParts UnitParts => AbilityUnitParts.WeaponPowerBeacons;

        public override IShipAbility CreateAbility(ShipAbilityDependencies dependencies) =>
            new PowerToMainBatteriesAbility(this);
    }
}
