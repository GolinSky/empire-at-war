using EmpireAtWar.Battle.Map;
using EmpireAtWar.Platform.Audio;
using EmpireAtWar.Platform.Input;
using EmpireAtWar.Ui.Base;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Ui.Base.Tooltip;
using EmpireAtWar.Ui.Hud.Notifications;
using UnityEngine;
using UnityEngine.InputSystem;

namespace EmpireAtWar.Ui.Hud.Map
{
    [LifecycleOrder(LateDispose = LifecycleOrders.CAPTURE_SITE_BUILD_UI_LATE_DISPOSE)]
    public sealed class CaptureSiteBuildUiController : UiController, ICaptureSiteBuildPresenter, IInitializable, ITickable, ILateDisposable
    {
        private readonly ICaptureSiteBuildSelection _selection;
        private readonly CaptureSiteData _data;
        private readonly IInterfaceSfxService _interfaceAudio;
        private readonly IBattleNotifications _notifications;
        private readonly TooltipRequests _tooltips;
        private readonly IPointerInput _pointer;
        private readonly IUiPlacement _placement;
        private readonly InputAction _command;
        private CaptureSiteBuildUi _ui;
        private TooltipHoverSubscription _tooltipHover;

        // The Merchant Space Dock is selectable too, but it opens the shop (DockShopUiController).
        private CaptureSite BuildSite =>
            _selection.SelectedSite is { Kind: not CaptureSiteKind.Dock } site ? site : null;

        public CaptureSiteBuildUiController(IUiService uiService, ICaptureSiteBuildSelection selection,
            CaptureSiteData data, ITooltipService tooltipService,
            IInterfaceSfxService interfaceAudio,
            IPointerInput pointer, IUiPlacement placement, InputActionsProvider inputActions,
            IBattleNotifications notifications) : base(uiService, null)
        {
            _notifications = notifications;
            _command = inputActions.Actions.Battle.Command;
            _pointer = pointer;
            _placement = placement;
            _interfaceAudio = interfaceAudio;
            _selection = selection;
            _data = data;
            _tooltips = new TooltipRequests(tooltipService);
        }

        public void Initialize()
        {
            _ui = CreateUi<CaptureSiteBuildUi>();
            _ui.SetMiniMapSlot((RectTransform)_placement.GetParent(UiSlot.MiniMap));
            _ui.SetData(_data);
            _ui.AssignPresenter(this);
            _ui.Initialize();
            _tooltipHover = new TooltipHoverSubscription(_ui.TooltipHover, HandleTooltipHover, _tooltips);
            _selection.SelectionChanged += RefreshSelection;
            _pointer.PrimaryPressed += HandlePointerPressed;
            _command.started += HandleCommandPressed;
            RefreshSelection();
        }

        public void LateDispose()
        {
            _selection.SelectionChanged -= RefreshSelection;
            _pointer.PrimaryPressed -= HandlePointerPressed;
            _command.started -= HandleCommandPressed;
            if (_tooltipHover != null) _tooltipHover.Dispose();
            if (_ui != null)
            {
                _ui.Hide();
                _ui.Dispose();
            }
        }

        private void HandlePointerPressed(Vector2 position)
        {
            if (BuildSite != null && !_ui.ContainsScreenPoint(position))
                _selection.ClearSelection();
        }

        private void HandleCommandPressed(InputAction.CallbackContext context) => HandlePointerPressed(_pointer.Position);

        public void Build(SiteFacilityType type)
        {
            if (!_selection.CanAfford(_data.GetCost(type).Price))
            {
                _interfaceAudio.PlayRejected();
                _notifications.Post(BattleNotificationPriority.Feedback, "Insufficient credits", "credits");
                return;
            }
            _selection.BuildSelected(type);
        }

        private void RefreshSelection()
        {
            _tooltips.HideAll();
            CaptureSite site = BuildSite;
            if (site == null) _ui.Hide();
            else
            {
                _ui.SetFacilities(_data.GetAllowedFacilities(site.Kind));
                _ui.SetPosition(_selection.SelectionScreenPosition);
                Tick();
                _ui.Show();
            }
        }

        public void Tick()
        {
            CaptureSite site = BuildSite;
            if (site == null) return;
            // Follows the structure while the camera moves.
            _ui.SetPosition(_selection.SelectionScreenPosition);
            foreach (SiteFacilityType type in _data.GetAllowedFacilities(site.Kind))
                _ui.SetAvailable(type, _selection.CanAfford(_data.GetCost(type).Price));
        }

        private void HandleTooltipHover(object key, TooltipAnchor anchor, object source)
        {
            SiteFacilityType type = (SiteFacilityType)key;
            _tooltips.Show(source, key, anchor, () => _selection.SelectedSite != null, () =>
            {
                SiteFacilityCost cost = _data.GetCost(type);
                return new TooltipContent(title: cost.Name,
                    description: $"Construct {cost.Name} at this friendly capture site.", stats: new[]
                    {
                        new TooltipStat(label: "Cost (credits)", current: cost.Price),
                        new TooltipStat(label: "Build time (s)", current: cost.BuildTime)
                    }, requirements: new[]
                    {
                        new TooltipRequirement("Friendly empty site", _selection.SelectedSite.CanPlayerBuild),
                        new TooltipRequirement($"{cost.Price:0} credits", _selection.CanAfford(cost.Price))
                    });
            });
        }
    }
}
