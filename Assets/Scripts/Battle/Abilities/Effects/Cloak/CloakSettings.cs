using System;
using UnityEngine.Scripting.APIUpdating;

namespace EmpireAtWar.Battle.Abilities
{
    [Serializable]
    [MovedFrom(false, "EmpireAtWar.Services.ShipAbilities.Abilities", null, null)]
    public sealed class CloakSettings : ShipAbilitySettings
    {
        public override bool CanActivateWhileCloaked => true;
        public override AbilityUnitParts UnitParts => AbilityUnitParts.Cloak;
        public override bool EndsOnCombatOrder => true;

        public override IShipAbility CreateAbility(ShipAbilityDependencies dependencies) =>
            new CloakAbility();
    }
}
