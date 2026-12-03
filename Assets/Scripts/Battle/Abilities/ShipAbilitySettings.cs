using System;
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
        internal virtual HardPointType RequiredSubsystem => HardPointType.Any;
        internal virtual bool CanActivateWhileCloaked => false;
        /// <summary>How many automatic casts one target may take; see <see cref="AbilityTargetCoordinator"/>.</summary>
        public virtual AbilityTargetSharing TargetSharing => AbilityTargetSharing.Shared;
        /// <summary>
        /// Automatic use holds the ability for the ship's attack-order target until it is in range, instead of
        /// picking another target meanwhile.
        /// </summary>
        public virtual bool WaitsForOrderedTarget => false;
        /// <summary>The caster's owner may end the ability early even though it is not a toggle (Interdict).</summary>
        public virtual bool OwnerMayEnd => false;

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
