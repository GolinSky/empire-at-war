using System;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Abilities
{
    [Serializable]
    [MovedFrom(false, "EmpireAtWar.Services.ShipAbilities.Abilities", null, null)]
    public sealed class BoostWeaponPowerSettings : ShipAbilitySettings
    {
        [SerializeField] private CombatStatModifier statModifier;
        [SerializeField] private float shotIntervalMultiplier = 0.5f;

        public CombatStatModifier StatModifier => statModifier;
        public override AbilityUnitParts UnitParts => AbilityUnitParts.WeaponPowerBeacons;
        public float ShotIntervalMultiplier => shotIntervalMultiplier;

        public override IShipAbility CreateAbility(ShipAbilityDependencies dependencies) =>
            new BoostWeaponPowerAbility(this);
    }
}
