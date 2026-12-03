using System;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;
using EmpireAtWar.Battle.Health;

namespace EmpireAtWar.Battle.Abilities
{
    [Serializable]
    [MovedFrom(false, "EmpireAtWar.Services.ShipAbilities.Abilities", null, null)]
    public sealed class FighterCoordinationSettings : ShipAbilitySettings
    {
        [SerializeField] private float commandRadius = 750f;

        public float CommandRadius => commandRadius;

        internal override HardPointType RequiredSubsystem => HardPointType.CommandArray;

        public override IShipAbility CreateAbility(ShipAbilityDependencies dependencies) =>
            new FighterCoordinationAbility(dependencies.Entities, this, dependencies.Relations);
    }
}
