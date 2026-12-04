using EmpireAtWar.Battle.Health;
using UnityEngine;

namespace EmpireAtWar.Battle.Entities.Squadrons
{
    /// <summary>Target checks squadron flight and selection share: a living target and its hardpoint radius.</summary>
    public static class SquadronTargetRules
    {
        private const float MIN_TARGET_RADIUS = 2f;

        public static bool IsAlive(IEntity entity) =>
            entity != null && !entity.Status.IsDestroyed && entity.Status.HasUnits;

        /// <summary>Largest distance from the target's centre to any of its hardpoints.</summary>
        public static float GetRadius(IEntity entity)
        {
            Vector3 center = entity.GetFacade<IEntityTransformFacade>().Transform.position;
            float radius = MIN_TARGET_RADIUS;
            foreach (IHardPointTarget unit in entity.Health().GetShipUnits(HardPointType.Any))
            {
                radius = Mathf.Max(radius, Vector3.Distance(center, unit.Position));
            }

            return radius;
        }
    }
}
