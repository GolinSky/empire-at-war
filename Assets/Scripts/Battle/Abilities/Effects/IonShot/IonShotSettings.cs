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
    public sealed class IonShotSettings : ShipAbilitySettings, IShipAbilityTargetRule
    {
        [SerializeField] private WeaponProfile projectile;
        [SerializeField] private float disableDuration = 1.5f;

        public WeaponProfile Projectile => projectile;
        public float DisableDuration => disableDuration;
        public override UnitRole GrantedRoles => UnitRole.IonSpecialist;

        public override float GetEffectDuration(float activeDuration) => disableDuration;

        public bool CanTarget(IAbilityCasterFacade caster, IEntity target)
        {
            if (!target.TryGetFacade(out ICombatModifiersFacade _)) return false;
            foreach (IHardPointTarget member in caster.Health.GetShipUnits(HardPointType.Any))
                if (!member.IsDestroyed) return true;
            return false;
        }

        public override IShipAbility CreateAbility(ShipAbilityDependencies dependencies) =>
            new IonShotAbility(this, dependencies.Vision, dependencies.Session, dependencies.Effects);
    }
}
