using System;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using UnityEngine.Scripting.APIUpdating;

namespace EmpireAtWar.Battle.Abilities
{
    /// <summary>Automatic use: as soon as an escort is missing.</summary>
    [Serializable]
    [MovedFrom(false, "EmpireAtWar.Services.ShipAbilities.Abilities", null, null)]
    public sealed class ReplenishWingmenSettings : ShipAbilitySettings, IShipAbilityReadiness, IShipAbilityAutoUseRule
    {
        public bool IsReady(IAbilityCasterFacade caster) =>
            caster.Entity.GetFacade<IReplenishWingmenFacade>().CanReplenishWingmen;

        public bool ShouldAutoActivate(ShipAbilityDependencies dependencies, IAbilityCasterFacade caster) =>
            IsReady(caster);

        public override IShipAbility CreateAbility(ShipAbilityDependencies dependencies) =>
            new ReplenishWingmenAbility();
    }
}
