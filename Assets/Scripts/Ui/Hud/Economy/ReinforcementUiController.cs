using EmpireAtWar.Platform.Input;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Map;
using System;
using EmpireAtWar.Ui.Base;
using UnityEngine;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Ui.Base.Tooltip;
using EmpireAtWar.Ui.Hud.CoreGame;

namespace EmpireAtWar.Ui.Hud.Economy
{
    public class ReinforcementUiController : UiController, IReinforcementPresenter,
        IInitializable, ILateDisposable, ISkirmishUiRoute, IReinforcementPanelObserver
    {
        private readonly IReinforcementService _reinforcementService;
        private readonly ISkirmishRouteNavigation _routeNavigation;
        private readonly ICoreGameHudStatus _hud;
        private ReinforcementUi _ui;

        private readonly ReinforcementModel _model;
        private readonly ReinforcementData _data;
        private readonly TooltipRequests _tooltips;
        private readonly UnitRosterTooltips _unitTooltips;
        private readonly IPointerInput _pointerInput;
        // Own request set: hiding the hazard tooltip must not hide the roster tooltips.
        private readonly TooltipRequests _hazardTooltips;
        private TooltipHoverSubscription _tooltipHover;

        private bool _isTooltipActive;

        private bool _isDisposed;

        public event Action Opened;
        public bool IsOpen { get; private set; }

        public ReinforcementUiController(
            IUiService uiService,
            IUiCancelRouter cancelRouter,
            IReinforcementService reinforcementService,
            ISkirmishRouteNavigation routeNavigation,
            ITooltipService tooltipService,
            ReinforcementModel model,
            ReinforcementData data,
            ICoreGameHudStatus hud,
            UnitRosterTooltips unitTooltips,
            IPointerInput pointerInput) : base(uiService, cancelRouter)
        {
            _unitTooltips = unitTooltips;
            _pointerInput = pointerInput;
            _hazardTooltips = new TooltipRequests(tooltipService);
            _reinforcementService = reinforcementService;
            _model = model;
            _data = data;
            _routeNavigation = routeNavigation;
            _hud = hud;
            _tooltips = new TooltipRequests(tooltipService);
        }

        public void Initialize()
        {
            _model.OnCapacityChanged += UpdatePopulationCapacity;
            _model.OnReinforcementAdded += OnReinforcementAdded;
            _model.PlacementHazardUpdated += ShowPlacementHazard;
            UpdatePopulationCapacity(_model.CurrentUnitCapacity);
            _routeNavigation.SetRouteActive(
                SkirmishUiRoutePosition.Reinforcement,
                false);
            _routeNavigation.RegisterRoute(
                SkirmishUiRoutePosition.Reinforcement,
                this);
        }

        private void ShowPlacementHazard()
        {
            SpaceHazardData hazard = _model.PlacementHazard;
            if (hazard == null)
            {
                _hazardTooltips.HideAll();
                return;
            }

            _hazardTooltips.Show(this, hazard, new TooltipAnchor(TooltipAnchorKind.Cursor,
                _pointerInput.Position.x, _pointerInput.Position.y), () => _model.IsTrySpawning,
                () => new TooltipContent(title: hazard.DisplayName,
                    description: "Reinforcements cannot arrive inside this hazard."));
        }

        public void LateDispose()
        {
            if (_isDisposed) return;
            _isDisposed = true;
            _model.OnCapacityChanged -= UpdatePopulationCapacity;
            _model.OnReinforcementAdded -= OnReinforcementAdded;
            _model.PlacementHazardUpdated -= ShowPlacementHazard;
            _routeNavigation.UnregisterRoute(
                SkirmishUiRoutePosition.Reinforcement,
                this);

            if (_tooltipHover != null) _tooltipHover.Dispose();
            if (_ui != null)
            {
                _ui.Hide();
                _ui.Dispose();
            }
        }

        public void TrySpawnReinforcement(UnitRequest request)
        {
            _reinforcementService.TrySpawnReinforcement(request);
        }

        private void UpdatePopulationCapacity(int current) =>
            _hud.SetPopulationCapacity(current, _model.MaxUnitCapacity);

        private void OnReinforcementAdded(UnitRequest request) =>
            _hud.NotifyReinforcementReady();

        public void Show()
        {
            _routeNavigation.SetRouteActive(
                SkirmishUiRoutePosition.Reinforcement,
                true);
        }

        public void Hide()
        {
            _routeNavigation.SetRouteActive(
                SkirmishUiRoutePosition.Reinforcement,
                false);
        }

        public void Activate(bool isActive)
        {
            if (_isDisposed) return;
            _isTooltipActive = isActive;
            if (!isActive) _tooltips.HideAll();
            if (_ui == null)
            {
                _ui = CreateUi<ReinforcementUi>();

                _ui.SetModel(_model);
                _ui.AssignPresenter(this);
                _ui.SetData(_data);
                _ui.Initialize();
                _tooltipHover = new TooltipHoverSubscription(
                    _ui.TooltipHover,
                    HandleTooltipHover, _tooltips);
            }

            IsOpen = isActive;
            if (isActive)
            {
                _ui.Show();
                Opened?.Invoke();
            }
            else
            {
                _ui.Hide();
            }
        }

        private string DeployAllHint(UnitRequest request)
        {
            int count = _model.GetDeployableCount(request);
            return count > 1 ? $" Shift + drag deploys all ({count})." : string.Empty;
        }

        private void HandleTooltipHover(object key, TooltipAnchor anchor, object source)
        {
            if (key is UnitRequest request)
                _tooltips.Show(source, request.Id, anchor, () => _isTooltipActive && _model.GetReserveCount(request) > 0,
                    () => _unitTooltips.Build(request, new[]
                    {
                        new TooltipStat(label: "Available reserves", current: _model.GetReserveCount(request)),
                        new TooltipStat(label: "Fleet capacity", current: request.FactionData.UnitCapacity),
                        new TooltipStat(label: "Used fleet capacity", current: _model.CurrentUnitCapacity, max: _model.MaxUnitCapacity)
                    }, status: $"Uses {request.FactionData.UnitCapacity} fleet capacity.\n" +
                        (request.FactionData.UnitCapacity > _model.CapacityLeft
                        ? "Fleet capacity limit reached" : ReinforcementModel.UsesCapacity(request)
                            ? "Drag to a visible, unblocked location. Ships need clear, reachable space. Release to deploy." +
                              DeployAllHint(request)
                            : "Drag to a visible, unblocked location clear of reinforcement zones and capture sites. Release to deploy." +
                              DeployAllHint(request))));
            else
                _tooltips.Show(source, key, anchor, () => _isTooltipActive,
                    () => new TooltipContent(title: "Reinforcements", description: "Close the reinforcement panel."));
        }
    }
}
