using EmpireAtWar.Lifecycle;
using EmpireAtWar.Ui.Hud.CoreGame;

namespace EmpireAtWar.Ui.Hud.Flow
{
    /// <summary>Spectated skirmish: the core HUD hides reinforcements, production and unit actions.</summary>
    public sealed class SpectatorHud : IInitializable
    {
        private const string MODE_LABEL = "SPECTATOR";

        private readonly CoreGameUiController _core;

        public SpectatorHud(CoreGameUiController core)
        {
            _core = core;
        }

        public void Initialize() => _core.SetMode(MODE_LABEL, true);
    }
}
