using System;
using UnityEngine;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Services.ShipAbilities.Abilities
{
    [Serializable]
    public sealed class CompositeBeamSettings : ShipAbilitySettings, IShipAbilityTargetRule, IShipAbilityDamageEstimate
    {
        public override AbilityTargetSharing TargetSharing => AbilityTargetSharing.UntilLethal;
        public override bool WaitsForOrderedTarget => true;
        public float EstimateDamage(IEntity target) => damage;

        [SerializeField] private float damage;

        public float Damage => damage;

        public bool CanTarget(IAbilityCasterFacade caster, IEntity target) =>
            target.HealthModel.ShipClass is ShipClass.Frigate or ShipClass.Cruiser or ShipClass.HeavyCruiser or
                ShipClass.Capital or ShipClass.BattleCruiser or ShipClass.Dreadnought ||
            target.IsPlayerBase();

        public override IShipAbility CreateAbility(ShipAbilityDependencies dependencies) =>
            new CompositeBeamAbility(this, dependencies.ImpactPresenter, dependencies.WeaponsData,
                dependencies.Vision, dependencies.Session);
    }
}
