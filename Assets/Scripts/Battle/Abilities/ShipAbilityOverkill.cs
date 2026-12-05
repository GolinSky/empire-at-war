using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Health;

namespace EmpireAtWar.Battle.Abilities
{
    /// <summary>
    /// How much of an <see cref="AbilityTargetSharing.UntilLethal"/> beam a ship still needs. Stations and structures
    /// take every beam. A ship is covered once the other casters' beams will kill it, and a beam is wasted on it when
    /// what is left of its shields and hull would absorb less than <see cref="MIN_DAMAGE_SHARE"/> of the beam: an
    /// automatic Xyston superlaser opened on nearly dead ships while healthy ones stood in range.
    /// </summary>
    public static class ShipAbilityOverkill
    {
        public const float MIN_DAMAGE_SHARE = 0.5f;

        /// <summary>The other casters' claimed damage already kills the target.</summary>
        public static bool IsCovered(IEntity target, float claimedDamage) =>
            !TakesEveryBeam(target) && claimedDamage >= Remaining(target);

        /// <summary>Less than <see cref="MIN_DAMAGE_SHARE"/> of this cast would land before the target dies.</summary>
        public static bool IsWasted(ShipAbilityDefinition definition, IEntity target, float claimedDamage) =>
            definition.Settings is IShipAbilityDamageEstimate estimate && !TakesEveryBeam(target) &&
            Remaining(target) - claimedDamage < estimate.EstimateDamage(target) * MIN_DAMAGE_SHARE;

        private static bool TakesEveryBeam(IEntity target) =>
            target.IsPlayerBase() || target.Status.ShipClass == ShipClass.Structure;

        private static float Remaining(IEntity target)
        {
            IHealthModelObserver health = target.Health();
            return health.Hull + health.Shields;
        }
    }
}
