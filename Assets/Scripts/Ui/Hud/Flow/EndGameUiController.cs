using EmpireAtWar.Platform.Input;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Lifecycle;
using System;
using EmpireAtWar.Ui.Base;
using EmpireAtWar.Ui.Base.Tooltip;

namespace EmpireAtWar.Ui.Hud.Flow
{
    public sealed class EndGameUiController : UiController, IEndGamePresenter, IObserver<BattleResult>, IOrderedDisposable
    {
        private readonly INotifier<BattleResult> _battleVictoryNotifier;
        private readonly EndGameUi _view;
        private readonly Action _returnToMenu;
        private readonly EndGameLossCatalog _lossCatalog;
        private readonly PlanetCatalog _planets;
        private BattleResult _result;
        private readonly TooltipRequests _tooltips;
        private readonly TooltipHoverSubscription _tooltipHover;
        private bool _isLeaving;
        private bool _isShown;

        public EndGameUiController(IUiService uiService, IUiCancelRouter cancelRouter,
            INotifier<BattleResult> battleVictoryNotifier,
            ITooltipService tooltipService, Action returnToMenu, EndGameLossCatalog lossCatalog,
            PlanetCatalog planets) : base(uiService, cancelRouter)
        {
            _planets = planets;
            _battleVictoryNotifier = battleVictoryNotifier;
            _view = CreateUi<EndGameUi>();
            _returnToMenu = returnToMenu;
            _lossCatalog = lossCatalog;
            _tooltips = new TooltipRequests(tooltipService);
            _view.AssignPresenter(this);
            _view.Initialize();
            _tooltipHover = new TooltipHoverSubscription(_view.TooltipHover,
                HandleTooltipHover, _tooltips);
            _view.Hide();
            _battleVictoryNotifier.AddObserver(this);
        }

        public void Dispose()
        {
            _battleVictoryNotifier.RemoveObserver(this);
            _tooltipHover.Dispose();
            if (_view != null)
            {
                _view.Hide();
                _view.Dispose();
            }
        }

        public void UpdateState(BattleResult result)
        {
            if (result.Mode == GameMode.BattleSimulation) return;
            _result = result;
            _isShown = true;
            _view.ShowResult(result, _planets.Get(result.Planet).DisplayName,
                _lossCatalog.Describe(result.PlayerLosses), _lossCatalog.Describe(result.EnemyLosses));
        }

        public void ReturnToMenu()
        {
            if (_isLeaving) return;
            _isLeaving = true;
            _tooltips.HideAll();
            _returnToMenu();
        }

        private void HandleTooltipHover(object key, TooltipAnchor anchor, object source) =>
            _tooltips.Show(source, key, anchor, () => _isShown && !_isLeaving, () =>
                new TooltipContent(title: (string)key, description: (string)key == "Objective"
                    ? _result.Mode == GameMode.Survival
                        ? $"Keep at least one human station standing and defeat all {SurvivalModel.WAVE_COUNT} waves."
                        : _result.VictoryCondition == BattleVictoryCondition.DestroyEnemyFleet
                        ? "Destroy the opposing bases and fleets. The enemy must also run out of reserves." : "Destroy the opposing bases to win the battle."
                    : "Return to the main menu to set up another battle."));
    }
}
