using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Ui.Base;

namespace EmpireAtWar.Ui.Hud.Economy
{
    /// <summary>Shows the placement controls from the start of a reinforcement drag until it ends.</summary>
    public sealed class PlacementControlsUiController : UiController, IInitializable, ILateDisposable
    {
        private readonly IReinforcementModelObserver _reinforcements;
        private PlacementControlsUi _ui;

        public PlacementControlsUiController(IUiService uiService, IReinforcementModelObserver reinforcements)
            : base(uiService)
        {
            _reinforcements = reinforcements;
        }

        public void Initialize()
        {
            _ui = CreateUi<PlacementControlsUi>();
            _ui.Hide();
            _reinforcements.OnPlacementStarted += _ui.ShowControls;
            _reinforcements.OnPlacementEnded += _ui.Hide;
        }

        public void LateDispose()
        {
            _reinforcements.OnPlacementStarted -= _ui.ShowControls;
            _reinforcements.OnPlacementEnded -= _ui.Hide;
        }
    }
}
