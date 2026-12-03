using System;
using EmpireAtWar.Components.AttackComponent;
using EmpireAtWar.Entities.BaseEntity;
using EmpireAtWar.Entities.BaseEntity.EntityFacades;
using EmpireAtWar.Entities.Units;
using UnityEngine;

namespace EmpireAtWar.Services.ShipAbilities.Abilities
{
    [Serializable]
    public sealed class ProtonBeamSettings : ShipAbilitySettings, IShipAbilityTargetRule, IShipAbilityDamageEstimate
    {
        public override AbilityTargetSharing TargetSharing => AbilityTargetSharing.UntilLethal;
        public override bool WaitsForOrderedTarget => true;
        public float EstimateDamage(IEntity target) => damage;

        /// <summary>Beams are ship weapons: they never fire at squadrons.</summary>
        public bool CanTarget(IAbilityCasterFacade caster, IEntity target) => !target.HealthModel.ShipClass.IsStrikecraft();

        [SerializeField] private DamageType damageType = DamageType.Beam;

        [SerializeField] private float damage;

        [SerializeField] private Color beamColor = new Color(0.04f, 0.32f, 1f, 1f);

        public float Damage => damage;
        public DamageType DamageType => damageType;
        public Color BeamColor => beamColor;

        public override IShipAbility CreateAbility(ShipAbilityDependencies dependencies) =>
            new ProtonBeamAbility(this, dependencies.ImpactPresenter, dependencies.WeaponsData,
                dependencies.Vision, dependencies.Session);
    }
}
