using System;
using EmpireAtWar.Battle.Health;
using UnityEngine.Scripting.APIUpdating;

namespace EmpireAtWar.Battle.Abilities
{
    [Serializable]
    [MovedFrom(false, "EmpireAtWar.Services.ShipAbilities.Abilities", null, null)]
    public sealed class SensorJammingSettings : ShipAbilitySettings
    {
        internal override HardPointType RequiredSubsystem => HardPointType.SensorArray;

        public override IShipAbility CreateAbility(ShipAbilityDependencies dependencies) =>
            new SensorJammingAbility(dependencies.Entities, dependencies.Relations, this);
    }
}
