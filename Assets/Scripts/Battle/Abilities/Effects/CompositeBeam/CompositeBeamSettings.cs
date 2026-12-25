using EmpireAtWar.Battle.Entities.SpaceStations;
using System;
using EmpireAtWar.Battle.Combat;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Abilities
{
    [Serializable]
    [MovedFrom(false, "EmpireAtWar.Services.ShipAbilities.Abilities", null, null)]
    public sealed class CompositeBeamSettings : ShipAbilitySettings, IShipAbilityTargetRule, IShipAbilityDamageEstimate
    {
        public override AbilityTargetSharing TargetSharing => AbilityTargetSharing.UntilLethal;
        public override bool WaitsForOrderedTarget => true;
        public override AbilityUnitParts UnitParts => AbilityUnitParts.SpinalBeamMuzzle;
        public float EstimateDamage(IEntity target) => damage;

        [Tooltip("The beam's look and sound come from this weapon.")]
        [SerializeField] private WeaponType weaponType;
        [SerializeField] private DamageType damageType;
        [SerializeField] private float damage;

        public WeaponType WeaponType => weaponType;
        public DamageType DamageType => damageType;
        public float Damage => damage;

        public bool CanTarget(IAbilityCasterFacade caster, IEntity target) =>
            target.Status.ShipClass is ShipClass.Frigate or ShipClass.Cruiser or ShipClass.HeavyCruiser or
                ShipClass.Capital or ShipClass.BattleCruiser or ShipClass.Dreadnought ||
            target.IsPlayerBase();

        public override IShipAbility CreateAbility(ShipAbilityDependencies dependencies) =>
            new CompositeBeamAbility(this, dependencies.ImpactPresenter, dependencies.WeaponsData,
                dependencies.Vision, dependencies.Session, dependencies.Effects);
    }
}
