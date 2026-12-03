using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using System;
using UnityEngine.Scripting.APIUpdating;

namespace EmpireAtWar.Battle.Abilities
{
    [Serializable]
    [MovedFrom(false, "EmpireAtWar.Services.ShipAbilities.Abilities", null, null)]
    public sealed class RapidDeploymentSettings : ShipAbilitySettings, IShipAbilityReadiness
    {
        public bool IsReady(IAbilityCasterFacade caster) =>
            caster.Entity.GetFacade<IHangarFacade>().CanLaunchImmediately;

        public override IShipAbility CreateAbility(ShipAbilityDependencies dependencies) =>
            new RapidDeploymentAbility();
    }
}
