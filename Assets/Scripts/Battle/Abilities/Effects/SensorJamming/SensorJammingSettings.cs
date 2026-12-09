using System;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;

namespace EmpireAtWar.Battle.Abilities
{
    /// <summary>
    /// Automatic use (player auto-power and AI alike): the Defensive role fires the jammer only while a visible hostile
    /// is inside its range, so an endangered caster shot at from beyond the radius keeps it ready.
    /// </summary>
    [Serializable]
    [MovedFrom(false, "EmpireAtWar.Services.ShipAbilities.Abilities", null, null)]
    public sealed class SensorJammingSettings : ShipAbilitySettings, IShipAbilityAutoPowerCondition
    {
        [SerializeField] private float accuracyMultiplier = 0.8f;
        // Range ring while the caster is selected: the gravity well ring with its own colors.
        [SerializeField] private GravityWellRingVfx viewPrefab;

        public float AccuracyMultiplier => accuracyMultiplier;
        public GravityWellRingVfx ViewPrefab => viewPrefab;

        internal override HardPointType RequiredSubsystem => HardPointType.SensorArray;

        public override IShipAbility CreateAbility(ShipAbilityDependencies dependencies) =>
            new SensorJammingAbility(dependencies.Entities, dependencies.Relations, dependencies.GravityWells, this);

        public bool AllowsAutoPower(ShipAbilityDependencies dependencies, IAbilityCasterFacade caster,
            ShipAbilityDefinition definition)
        {
            Vector3 origin = caster.WorldPosition;
            PlayerId owner = caster.Entity.Owner;
            foreach (IEntity entity in dependencies.Entities.Entities)
            {
                // Same reach as SensorJammingAbility.Advance: hostile units with combat modifiers, planar distance.
                if (entity.Status.IsDestroyed || !dependencies.Relations.IsHostile(owner, entity.Owner) ||
                    !entity.TryGetFacade(out ICombatModifiersFacade _) ||
                    !entity.TryGetFacade(out IEntityTransformFacade transform)) continue;
                Vector3 position = transform.Transform.position;
                if (PlanarGeometry.Distance(origin, position) > definition.Range) continue;
                if (dependencies.Vision != null && !dependencies.Vision.IsVisible(owner, position)) continue;
                return true;
            }
            return false;
        }
    }
}
