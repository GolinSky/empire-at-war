using System;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Orders;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;

namespace EmpireAtWar.Battle.Abilities
{
    /// <summary>Automatic use: the wings close while the unit travels and reopen once it stops travelling.</summary>
    [Serializable]
    [MovedFrom(false, "EmpireAtWar.Services.ShipAbilities.Abilities", null, null)]
    public sealed class LockSFoilsSettings : ShipAbilitySettings, IShipAbilityAutoUseRule, IShipAbilityAutoStopRule
    {
        [SerializeField] private CombatStatModifier statModifier;
        public CombatStatModifier StatModifier => statModifier;
        public override AbilityUnitParts UnitParts => AbilityUnitParts.SFoils;

        public bool ShouldAutoActivate(ShipAbilityDependencies dependencies, IAbilityCasterFacade caster) =>
            IsTravelling(caster);

        public bool ShouldAutoStop(ShipAbilityDependencies dependencies, IAbilityCasterFacade caster) =>
            !IsTravelling(caster);

        private static bool IsTravelling(IAbilityCasterFacade caster) =>
            caster.Entity.GetFacade<IUnitOrderObserverFacade>().CurrentOrder is
                UnitOrderType.Move or UnitOrderType.WaypointMove or UnitOrderType.Retreat;

        public override IShipAbility CreateAbility(ShipAbilityDependencies dependencies) =>
            new LockSFoilsAbility(this);
    }
}
