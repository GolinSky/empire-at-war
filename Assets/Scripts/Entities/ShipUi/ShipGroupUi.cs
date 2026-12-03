using EmpireAtWar.Components.Ui.Tooltip;
using System.Collections.Generic;
using EmpireAtWar.Models.Factions;
using EmpireAtWar.Entities.Squadrons;
using System;
using EmpireAtWar.Models.ShipUi;
using EmpireAtWar.Services.ShipAbilities;
using EmpireAtWar.Ui.Base;
using UnityEngine;

namespace EmpireAtWar.Entities.ShipUi
{
    public class ShipGroupUi : BaseUi
    {
        private const float CARD_WIDTH = 80f;
        private const float GROUP_SPACING = 10f;

        private IShipUiModelObserver _model;
        private IShipIconProvider _icons;
        private IShipUiPresenter _presenter;
        private Action<long, string, Vector2> _openDestroy;

        [SerializeField] private ShipSelectionGroupView groupPrefab;
        [SerializeField] private TooltipHoverView tooltipHover;
        private readonly List<ShipSelectionGroupView> _groups = new List<ShipSelectionGroupView>();
        private int _groupCount;
        private RectTransform _content;
        private RectTransform _viewport;

        private Vector2 _lastSize;

        private bool _layoutDirty;
        private bool _isInitialized;
        private bool _isRouteActive = true;

        public override UiSlot Slot => UiSlot.ShipContent;

        public TooltipHoverView TooltipHover => tooltipHover;

        public void SetIcons(IShipIconProvider icons) => _icons = icons;

        public void Initialize()
        {
            SetParent(transform.parent);
            _model.OnSelectionChanged += UpdateVisibility;
            _isInitialized = true;
            UpdateVisibility();
        }

        public void Dispose()
        {
            if (!_isInitialized) return;
            _model.OnSelectionChanged -= UpdateVisibility;
            ClearGroups();
            HideUnusedGroups();
            _isInitialized = false;
        }

        public void SetModel(IShipUiModelObserver model) => _model = model;

        public void AssignDestroyHandler(Action<long, string, Vector2> openDestroy) => _openDestroy = openDestroy;

        public void AssignPresenter(IShipUiPresenter presenter)
        {
            if (_presenter != null)
                throw new InvalidOperationException("ShipGroupUi presenter can only be assigned once.");
            _presenter = presenter;
        }

        private void OnDestroy() => Dispose();

        public void ClearGroups()
        {
            if (_groupCount > 0)
                _content.sizeDelta = new Vector2(0f, _content.sizeDelta.y);
            // Groups stay active here: a refresh reuses most of them, and deactivating then reactivating
            // re-ran OnDisable/OnEnable and rebuilt every card mesh. HideUnusedGroups deactivates the leftovers.
            for (int i = 0; i < _groupCount; i++)
                _groups[i].Clear();
            _groupCount = 0;
            _layoutDirty = true;
        }

        public void HideUnusedGroups()
        {
            for (int i = _groupCount; i < _groups.Count; i++)
                if (_groups[i].gameObject.activeSelf) _groups[i].gameObject.SetActive(false);
        }

        public void AddGroup(ShipType shipType, string displayName, IReadOnlyList<ShipUiEntry> ships,
            Action<ShipAbilityId> pressAbility, ShipAutoPowerUiState autoPower, Action toggleAutoPower)
        {
            ShipSelectionGroupView group = GetGroup();
            group.Configure(shipType, _icons.GetShipIcon(shipType), displayName, ships, _model,
                _presenter.SelectShipGroup, _presenter.SelectShip, pressAbility, autoPower, toggleAutoPower, _openDestroy);
            group.gameObject.SetActive(true);
            _layoutDirty = true;
        }

        public void AddGroup(SquadronType squadronType, string displayName, IReadOnlyList<ShipUiEntry> squadrons,
            Action<ShipAbilityId> pressAbility, ShipAutoPowerUiState autoPower, Action toggleAutoPower)
        {
            ShipSelectionGroupView group = GetGroup();
            group.Configure(squadronType, _icons.GetSquadronIcon(squadronType), displayName, squadrons, _model,
                _presenter.SelectSquadronGroup, _presenter.SelectShip, pressAbility, autoPower, toggleAutoPower);
            group.gameObject.SetActive(true);
            _layoutDirty = true;
        }

        // The first "select all" otherwise instantiates every group and entry card in one frame.
        // The ship layout stays inactive until a selection, and Awake runs on first activation, so each
        // group is activated once at the scene root before it is parked under this panel.
        public void Prewarm(int groupCount)
        {
            while (_groups.Count < groupCount)
            {
                ShipSelectionGroupView group = Instantiate(groupPrefab);
                group.gameObject.SetActive(true);
                group.PrewarmEntries();
                group.gameObject.SetActive(false);
                group.transform.SetParent(transform, false);
                group.SetTooltipHover(tooltipHover);
                _groups.Add(group);
            }
        }

        private ShipSelectionGroupView GetGroup()
        {
            if (_groupCount == _groups.Count) CreateGroup();
            return _groups[_groupCount++];
        }

        private ShipSelectionGroupView CreateGroup()
        {
            ShipSelectionGroupView group = Instantiate(groupPrefab, transform);
            group.SetTooltipHover(tooltipHover);
            _groups.Add(group);
            return group;
        }

        public override void SetParent(Transform parent)
        {
            base.SetParent(parent);
            _content = (RectTransform)parent;
            _viewport = (RectTransform)parent.parent;
            _layoutDirty = true;
        }

        public override void Show()
        {
            _isRouteActive = true;
            base.Show();
            UpdateVisibility();
            _layoutDirty = true;
        }

        public override void Hide()
        {
            _isRouteActive = false;
            base.Hide();
            UpdateVisibility();
        }

        private void UpdateVisibility()
        {
            if (_isRouteActive && _model.HasShips) base.Show();
            else base.Hide();
        }

        private void LateUpdate()
        {
            if (!IsVisible) return;
            Vector2 size = _viewport.rect.size;
            if (!_layoutDirty && size == _lastSize) return;
            _lastSize = size;
            _layoutDirty = false;
            if (_groupCount == 0) return;

            float x = 0f;
            for (int i = 0; i < _groupCount; i++)
            {
                _groups[i].SetLayout(x, CARD_WIDTH, size.y);
                x += _groups[i].GetWidth(CARD_WIDTH) + GROUP_SPACING;
            }
            _content.sizeDelta = new Vector2(Mathf.Max(0f, x - GROUP_SPACING - size.x), 0f);
        }


    }
}
