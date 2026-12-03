using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.Vision
{
    public static class VisionQueries
    {
        public static bool IsVisible(this IVisionService vision, PlayerId viewer, IEntity entity) =>
            entity.TryGetFacade(out IVisionFootprintFacade footprint)
                ? vision.IsVisible(viewer, footprint)
                : vision.IsRevealed(viewer, entity.Id) ||
                  vision.IsVisible(viewer, entity.GetFacade<IEntityTransformFacade>().Transform.position);
    }
}
