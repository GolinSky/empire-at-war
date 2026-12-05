using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Lifecycle;

namespace EmpireAtWar.Battle.Flow
{
    /// <summary>A spectated skirmish shows the whole map; the AI players keep their own fog.</summary>
    public sealed class SpectatorFogLift : IInitializable
    {
        private readonly VisionService _vision;

        public SpectatorFogLift(VisionService vision)
        {
            _vision = vision;
        }

        // The spectator views as PlayerId.None (SpectatorLocalPlayer).
        public void Initialize() => _vision.SetFogLifted(PlayerId.None, true);
    }
}
