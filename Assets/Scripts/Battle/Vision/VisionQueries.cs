using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.Vision
{
    public static class VisionQueries
    {
        public static bool IsVisible(this IVisionService vision, PlayerId viewer, IEntity entity)
        {
            if (entity.TryGetFacade(out IVisionFootprintFacade footprint))
            {
                return vision.IsVisible(viewer, footprint);
            }

            Vector3 position = entity.GetFacade<IEntityTransformFacade>().Transform.position;
            if (vision.IsRevealed(viewer, entity.Id) || vision.IsVisible(viewer, position))
            {
                return true;
            }

            // A station is hundreds of units wide: it is seen once vision reaches its hull, not only its center.
            // Looked up last, so targets in plain sight (gun checks on squadrons and platforms) pay nothing for it.
            return entity.TryGetFacade(out IStationHullFacade hull) &&
                   vision.IsAreaVisible(viewer, position, hull.GetHullRadius(position));
        }
    }
}
