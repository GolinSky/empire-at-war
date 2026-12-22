using System;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;

namespace EmpireAtWar.Battle.Abilities
{
    /// <summary>Automatic use: on the auto-power target (a warship or structure in range) whenever Luke can fire.</summary>
    [Serializable]
    [MovedFrom(false, "EmpireAtWar.Services.ShipAbilities.Abilities", null, null)]
    public sealed class LuckyShotSettings : ShipAbilitySettings, IShipAbilityTargetRule, IShipAbilityAutoUseRule
    {
        [SerializeField] private float damage = 8000f;
        [SerializeField] private float windup = 1.25f;
        [SerializeField] private WeaponProfile projectile;

        public float Damage => damage;
        public float Windup => windup;
        public WeaponProfile Projectile => projectile;

        public bool CanTarget(ShipClass shipClass) => shipClass is ShipClass.Corvette or ShipClass.Frigate or
            ShipClass.Cruiser or ShipClass.HeavyCruiser or ShipClass.Capital or ShipClass.BattleCruiser or
            ShipClass.Dreadnought or ShipClass.Structure;

        public bool CanTarget(IAbilityCasterFacade caster, IEntity target)
        {
            return CanTarget(target.Status.ShipClass) && target.TryGetFacade(out IDamageableFacade _) &&
                   IsLukeAlive(caster);
        }

        public bool ShouldAutoActivate(ShipAbilityDependencies dependencies, IAbilityCasterFacade caster) =>
            IsLukeAlive(caster);

        private static bool IsLukeAlive(IAbilityCasterFacade caster)
        {
            var members = caster.Health.GetShipUnits(HardPointType.Any);
            return members.Length > 0 && members[0].Id == 0 && !members[0].IsDestroyed;
        }

        public override IShipAbility CreateAbility(ShipAbilityDependencies dependencies) =>
            new LuckyShotAbility(this, dependencies.Entities, dependencies.ImpactPresenter, dependencies.Vision,
                dependencies.Session, dependencies.Effects);
    }
}
