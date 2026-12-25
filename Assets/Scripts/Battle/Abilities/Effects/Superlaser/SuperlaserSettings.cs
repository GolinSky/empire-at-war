using EmpireAtWar.Battle.Entities.SpaceStations;
using System;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;

namespace EmpireAtWar.Battle.Abilities
{
    /// <summary>Spinal superlaser: one sustained beam from the bound muzzle against frigates and larger, stations and structures.</summary>
    [Serializable]
    [MovedFrom(false, "EmpireAtWar.Services.ShipAbilities.Abilities", null, null)]
    public sealed class SuperlaserSettings : ShipAbilitySettings, IShipAbilityTargetRule, IShipAbilityTargetPriority,
        IShipAbilityDamageEstimate
    {
        public override AbilityTargetSharing TargetSharing => AbilityTargetSharing.UntilLethal;
        public override bool WaitsForOrderedTarget => true;
        public override AbilityUnitParts UnitParts => AbilityUnitParts.SpinalBeamMuzzle;
        // A capital-killing beam.
        public override UnitRole GrantedRoles => UnitRole.AntiCapital;
        public float EstimateDamage(IEntity target) => damage * GetDamageMultiplier(target);

        [Tooltip("The beam's look and sound come from this weapon.")]
        [SerializeField] private WeaponType weaponType;
        [SerializeField] private DamageType damageType;
        [SerializeField] private float damage;
        [SerializeField] private Color beamColor = new Color(1f, 0.12f, 0.08f, 1f);

        [Header("Damage scale by target")]
        [SerializeField] private float vsStation = 4f;
        [SerializeField] private float vsStructure = 2f;
        [SerializeField] private float vsDreadnought = 1.5f;
        [SerializeField] private float vsBattleCruiser = 1f;
        [SerializeField] private float vsCapital = 0.8f;
        [SerializeField] private float vsHeavyCruiser = 0.6f;
        [SerializeField] private float vsCruiser = 0.5f;
        [SerializeField] private float vsOther = 0.2f;

        public WeaponType WeaponType => weaponType;
        public DamageType DamageType => damageType;
        public float Damage => damage;
        public Color BeamColor => beamColor;
        public float VsStation => vsStation;
        public float VsStructure => vsStructure;
        public float VsDreadnought => vsDreadnought;
        public float VsBattleCruiser => vsBattleCruiser;
        public float VsCapital => vsCapital;
        public float VsHeavyCruiser => vsHeavyCruiser;
        public float VsCruiser => vsCruiser;
        public float VsOther => vsOther;

        /// <summary>Scale on the whole beam (shields and hull) against this target.</summary>
        public float GetDamageMultiplier(IEntity target)
        {
            if (target.IsPlayerBase()) return vsStation;
            return target.Status.ShipClass switch
            {
                ShipClass.Structure => vsStructure,
                ShipClass.Dreadnought => vsDreadnought,
                ShipClass.BattleCruiser => vsBattleCruiser,
                ShipClass.Capital => vsCapital,
                ShipClass.HeavyCruiser => vsHeavyCruiser,
                ShipClass.Cruiser => vsCruiser,
                _ => vsOther
            };
        }

        public bool CanTarget(IAbilityCasterFacade caster, IEntity target) =>
            target.Status.ShipClass is ShipClass.Frigate or ShipClass.Cruiser or ShipClass.HeavyCruiser or
                ShipClass.Capital or ShipClass.BattleCruiser or ShipClass.Dreadnought or ShipClass.Structure ||
            target.IsPlayerBase();

        // Automatic order, shared with Ion Pulse: station or structure > Dreadnought > BattleCruiser > Capital, then
        // any other valid ship.
        public int GetTargetPriority(IEntity target)
        {
            if (target.IsPlayerBase() || target.Status.ShipClass == ShipClass.Structure) return 4;
            return target.Status.ShipClass switch
            {
                ShipClass.Dreadnought => 3,
                ShipClass.BattleCruiser => 2,
                ShipClass.Capital => 1,
                _ => 0
            };
        }

        public override IShipAbility CreateAbility(ShipAbilityDependencies dependencies) =>
            new SuperlaserAbility(this, dependencies.ImpactPresenter, dependencies.WeaponsData,
                dependencies.Vision, dependencies.Session, dependencies.Effects);
    }
}
