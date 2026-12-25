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
        [Tooltip("Share of the damage left at the edge of the radius; damage falls in a straight line from full at the center.")]
        [SerializeField, Range(0f, 1f)] private float edgeDamageFraction = 0.25f;
        [SerializeField] private DamageType damageType;
        [SerializeField] private int minimumTargets = 3;
        [Tooltip("Farthest Slave I flies to drop the charge on the densest fighter group.")]
        [SerializeField] private float dropRange = 250f;
        [Tooltip("Seconds Slave I chases the group before releasing the charge where it is.")]
        [SerializeField] private float maxFlightTime = 6f;
        [Tooltip("Seconds from release to detonation.")]
        [SerializeField] private float fuse = 1.5f;
        [Tooltip("How much one bomber counts against one fighter when choosing where to drop.")]
        [SerializeField] private float bomberWeight = 2f;
        [SerializeField] private HarmonicBombVfx viewPrefab;

        public float Radius => radius;
        public int MinimumTargets => minimumTargets;
        public float DropRange => dropRange;
        public float MaxFlightTime => maxFlightTime;
        public float Fuse => fuse;
        public float BomberWeight => bomberWeight;
        public float Damage => damage;
        public float FighterDamageMultiplier => fighterDamageMultiplier;
        public float ShipDamage => shipDamage;
        public float EdgeDamageFraction => edgeDamageFraction;
        public DamageType DamageType => damageType;
        public HarmonicBombVfx ViewPrefab => viewPrefab;
        public override bool VoiceInterruptsChatter => true;

        public bool ShouldAutoActivate(ShipAbilityDependencies dependencies, IAbilityCasterFacade caster) =>
            dependencies.HarmonicBombs.FindDropPoint(caster.Entity.Owner, caster.WorldPosition, this, out _) >=
            minimumTargets;

        public override IShipAbility CreateAbility(ShipAbilityDependencies dependencies) =>
            new HarmonicBombAbility(dependencies.HarmonicBombs, this, dependencies.Session);
    }
}
