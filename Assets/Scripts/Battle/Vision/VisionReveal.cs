using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.Vision
{
    public readonly struct VisionReveal
    {
        public VisionReveal(PlayerId viewer, long entityId)
        {
            Viewer = viewer;
            EntityId = entityId;
        }

        public PlayerId Viewer { get; }
        public long EntityId { get; }
    }
}
