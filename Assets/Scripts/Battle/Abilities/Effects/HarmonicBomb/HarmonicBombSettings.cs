using System;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;

namespace EmpireAtWar.Battle.Abilities
{
    [Serializable]
    [MovedFrom(false, "EmpireAtWar.Services.ShipAbilities.Abilities", null, null)]
    public sealed class HarmonicBombSettings : ShipAbilitySettings, IShipAbilityAutoUseRule
    {
        [SerializeField] private float radius = 210f;
        [SerializeField] private float damage = 360f;
        [SerializeField] private float fighterDamageMultiplier = 2f;
        [Tooltip("Damage to each ship or station whose hull is inside the radius.")]
        [SerializeField] private float shipDamage = 1200f;
        [SerializeField] private DamageType damageType = DamageType.SeismicCharge;
        [SerializeField] private int minimumTargets = 3;
        [SerializeField] private HarmonicBombVfx viewPrefab;

        public float Radius => radius;
        public float Damage => damage;
        public float FighterDamageMultiplier => fighterDamageMultiplier;
        public float ShipDamage => shipDamage;
        public DamageType DamageType => damageType;
        public HarmonicBombVfx ViewPrefab => viewPrefab;

        public bool ShouldAutoActivate(ShipAbilityDependencies dependencies, IAbilityCasterFacade caster) =>
            dependencies.HarmonicBombs.HasEnoughTargets(caster.Entity.Owner, caster.WorldPosition, radius, minimumTargets);

        public override IShipAbility CreateAbility(ShipAbilityDependencies dependencies) =>
            new HarmonicBombAbility(dependencies.HarmonicBombs, this);
    }
}
