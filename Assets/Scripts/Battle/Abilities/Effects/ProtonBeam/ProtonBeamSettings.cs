using System;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;

namespace EmpireAtWar.Battle.Abilities
{
    [Serializable]
    [MovedFrom(false, "EmpireAtWar.Services.ShipAbilities.Abilities", null, null)]
    public sealed class ProtonBeamSettings : ShipAbilitySettings, IShipAbilityTargetRule, IShipAbilityDamageEstimate
    {
        public override AbilityTargetSharing TargetSharing => AbilityTargetSharing.UntilLethal;
        public override bool WaitsForOrderedTarget => true;
        public float EstimateDamage(IEntity target) => damage;

        /// <summary>Beams are ship weapons: they never fire at squadrons.</summary>
        public bool CanTarget(IAbilityCasterFacade caster, IEntity target) => !target.Status.ShipClass.IsStrikecraft();

        [Tooltip("The beam's look and sound come from this weapon.")]
        [SerializeField] private WeaponType weaponType;
        [SerializeField] private DamageType damageType;

        [SerializeField] private float damage;

        [SerializeField] private Color beamColor = new Color(0.04f, 0.32f, 1f, 1f);

        public float Damage => damage;
        public WeaponType WeaponType => weaponType;
        public DamageType DamageType => damageType;
        public Color BeamColor => beamColor;

        public override IShipAbility CreateAbility(ShipAbilityDependencies dependencies) =>
            new ProtonBeamAbility(this, dependencies.ImpactPresenter, dependencies.WeaponsData,
                dependencies.Vision, dependencies.Session, dependencies.Effects);
    }
}
