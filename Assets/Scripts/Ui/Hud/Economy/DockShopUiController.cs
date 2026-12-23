using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Platform.Input;
using EmpireAtWar.Ui.Base;
using EmpireAtWar.Ui.Base.Tooltip;
using UnityEngine;
using UnityEngine.InputSystem;

namespace EmpireAtWar.Ui.Hud.Economy
{
    /// <summary>
    /// Opens the Merchant Space Dock's shop while the local player has its own dock selected. Purchases go through
    /// the station panel's presenter, so both shops share one queue, its limits and its refusals.
    /// </summary>
    public sealed class DockShopUiController : UiController, IDockShopPresenter, IInitializable, ITickable,
        ILateDisposable, IObserver<BattleState>
    {
        private readonly ICaptureSiteBuildSelection _selection;
        private readonly IDockAccess _docks;
        private readonly PlayerSlot _owner;
        private readonly FactionRoster _roster;
        private readonly IUnitRequestFactory _requests;
        private readonly IProductionPresenter _production;
        private readonly IProductionModelObserver _model;
        private readonly IProductionAccess _productionAccess;
        private readonly IEconomyModelObserver _economy;
        private readonly IPointerInput _pointer;
        private readonly INotifier<BattleState> _battleState;
        private readonly InputAction _command;
        private readonly TooltipRequests _tooltips;
        private DockShopUi _ui;
        private TooltipHoverSubscription _tooltipHover;
        private bool _isBattleEnded;

        private bool IsDockSelected =>
            _selection.SelectedSite is { Kind: CaptureSiteKind.Dock } && _docks.OwnsDock(_owner.Id);

        public DockShopUiController(IUiService uiService, ICaptureSiteBuildSelection selection, IDockAccess docks,
            PlayerSlot owner, FactionRoster roster, IUnitRequestFactory requests, IProductionPresenter production,
            IProductionModelObserver model, IProductionAccess productionAccess, IEconomyModelObserver economy,
            ITooltipService tooltipService, IPointerInput pointer, InputActionsProvider inputActions,
            INotifier<BattleState> battleState) : base(uiService)
        {
            _selection = selection;
            _docks = docks;
            _owner = owner;
            _roster = roster;
            _requests = requests;
            _production = production;
            _model = model;
            _productionAccess = productionAccess;
            _economy = economy;
            _pointer = pointer;
            _command = inputActions.Actions.Battle.Command;
            _battleState = battleState;
            _tooltips = new TooltipRequests(tooltipService);
        }

        public void Initialize()
        {
            _ui = CreateUi<DockShopUi>();
            _ui.AssignPresenter(this);
            _ui.Initialize();
            AddShips();
            _tooltipHover = new TooltipHoverSubscription(_ui.TooltipHover, HandleTooltipHover, _tooltips);
            _battleState.AddObserver(this);
            _selection.SelectionChanged += RefreshSelection;
            _pointer.PrimaryPressed += HandlePointerPressed;
            _command.started += HandleCommandPressed;
            RefreshSelection();
        }

        public void LateDispose()
        {
            _battleState.RemoveObserver(this);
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

        public void UpdateState(BattleState state) => _isBattleEnded = state == BattleState.Ended;

        public void Tick()
        {
            if (IsDockSelected) RefreshAvailability();
        }

        public bool TryPurchaseShip(UnitRequest request) => _production.TryPurchaseUnit(request);

        public bool IsUnlocked(UnitRequest request) => _production.IsUnitAvailable(request.FactionData);

        public bool IsQueued(UnitRequest request) => _model.IsQueued(request.Id);

        public bool IsLimitReached(UnitRequest request) => _production.IsUnitLimitReached(request);

        public void Close() => _selection.ClearSelection();

        // The roster already leaves out the classes the battle's rules ban.
        private void AddShips()
        {
            IEnumerable<ShipUnitRequest> ships = _roster.Ships
                .Where(ship => _roster.IsDockShip(ship.Key))
                .Select(ship => _requests.ConstructUnitRequest(ship.Value, ship.Key))
                .OrderBy(_production.GetUnitSortOrder)
                .ThenBy(request => request.FactionData.Price);
            foreach (ShipUnitRequest request in ships)
            {
                _ui.AddShip(request, _production.GetUnitClass(request));
            }
        }

        private void RefreshSelection()
        {
            _tooltips.HideAll();
            if (IsDockSelected)
            {
                RefreshAvailability();
                _ui.Show();
            }
            else
            {
                _ui.Hide();
            }
        }

        private void RefreshAvailability() =>
            _ui.RefreshAvailability(_economy.Money, _isBattleEnded || !_productionAccess.CanProduce);

        private void HandlePointerPressed(Vector2 position)
        {
            if (IsDockSelected && !_ui.ContainsScreenPoint(position)) Close();
        }

        private void HandleCommandPressed(InputAction.CallbackContext context) => HandlePointerPressed(_pointer.Position);

        private void HandleTooltipHover(object key, TooltipAnchor anchor, object source)
        {
            UnitRequest request = (UnitRequest)key;
            _tooltips.Show(source, request.Id, anchor, () => IsDockSelected, () => _production.BuildTooltip(request));
        }
    }
}
