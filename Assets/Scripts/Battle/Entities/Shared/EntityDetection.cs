using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Battle.Combat;

namespace EmpireAtWar.Battle.Entities
{
    public static class EntityDetection
    {
        public static bool IsCloaked(this IEntity entity) =>
            entity.TryGetFacade(out ICombatModifiersFacade combat) && combat.Modifiers.IsCloaked;

        /// <summary>Alive, has units left and not cloaked: radar can see it and attack-move can engage it.</summary>
        public static bool IsDetectable(this IEntity entity) =>
            !entity.Status.IsDestroyed && entity.Status.HasUnits && !entity.IsCloaked();

        /// <summary>
        /// True while the local player's fog of war hides the entity, exactly as it is drawn.
        /// Entities of the local team are never hidden.
        /// </summary>
        public static bool IsHiddenByFog(this IEntity entity) =>
            entity.TryGetFacade(out IFogVisibilityFacade fog) && fog.IsHiddenByFog;
    }
}
