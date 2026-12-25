using System;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;

namespace EmpireAtWar.Battle.Abilities
{
    /// <summary>
    /// Configuration and caster requirements owned by one ability feature.
    /// Each subclass creates its effect with the settings passed to its constructor.
    /// </summary>
    [Serializable]
    public abstract class ShipAbilitySettings
    {
        public virtual HardPointType RequiredSubsystem => HardPointType.Any;
        public virtual bool CanActivateWhileCloaked => false;
        /// <summary>How many automatic casts one target may take; see <see cref="AbilityTargetCoordinator"/>.</summary>
        public virtual AbilityTargetSharing TargetSharing => AbilityTargetSharing.Shared;
        /// <summary>
        /// Automatic use holds the ability for the ship's attack-order target until it is in range, instead of
        /// picking another target meanwhile.
        /// </summary>
        public virtual bool WaitsForOrderedTarget => false;
        /// <summary>The caster's owner may end the ability early even though it is not a toggle (Interdict).</summary>
        public virtual bool OwnerMayEnd => false;
        /// <summary>Parts the unit's installer adds because one of its abilities is of this kind.</summary>
        public virtual AbilityUnitParts UnitParts => AbilityUnitParts.None;
        /// <summary>An order to attack, attack-move, guard or hunt ends the running ability (Cloak).</summary>
        public virtual bool EndsOnCombatOrder => false;
        /// <summary>A retreat order ends the running ability (Interdict: an anchored ship could not leave).</summary>
        public virtual bool EndsOnRetreat => false;
        /// <summary>The unit's voice line for this ability cuts off chatter that is playing.</summary>
        public virtual bool VoiceInterruptsChatter => false;
        /// <summary>Roles the ability gives a ship whatever its guns; the role proposal tool and its check read them.</summary>
        public virtual UnitRole GrantedRoles => UnitRole.None;

        internal bool HasRequiredSubsystem(IHealthModelObserver health)
        {
            HardPointType type = RequiredSubsystem;
            if (type == HardPointType.Any) return true;

            var points = health.HardPointModels;
            for (int i = 0; i < points.Count; i++)
            {
                IReadOnlyHardPointModel point = points[i];
                if (point.HardPointType == type && !point.IsDestroyed) return true;
            }
            return false;
        }

        public virtual float GetEffectDuration(float activeDuration) => activeDuration;

        public abstract IShipAbility CreateAbility(ShipAbilityDependencies dependencies);
    }
}
