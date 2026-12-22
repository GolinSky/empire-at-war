using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;
using System;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;

namespace EmpireAtWar.Battle.Abilities
{
    [Serializable]
    [MovedFrom(false, "EmpireAtWar.Services.ShipAbilities.Abilities", null, null)]
    public sealed class TractorBeamSettings : ShipAbilitySettings, IShipAbilityTargetRule
    {
        [SerializeField] private float speedMultiplier = 0.25f;
        [SerializeField] private WeaponProfile beam;

        public float SpeedMultiplier => speedMultiplier;
        internal override HardPointType RequiredSubsystem => HardPointType.TractorBeam;
        public WeaponProfile Beam => beam;
        public override AbilityTargetSharing TargetSharing => AbilityTargetSharing.Exclusive;

        /// <summary>Only ships of a lower class than the caster; strikecraft and structures are immune.</summary>
        public bool CanTarget(ShipClass caster, ShipClass target) =>
            target.HullTier() > 0 && target.HullTier() < caster.HullTier();

        public bool CanTarget(IAbilityCasterFacade caster, IEntity target) =>
            CanTarget(caster.Entity.Status.ShipClass, target.Status.ShipClass) &&
            target.TryGetFacade(out ICombatModifiersFacade _);

        public override IShipAbility CreateAbility(ShipAbilityDependencies dependencies) =>
            new TractorBeamAbility(this, dependencies.Effects);
    }
}
