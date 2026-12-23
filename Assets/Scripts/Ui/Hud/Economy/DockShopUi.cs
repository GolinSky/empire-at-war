using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Ui.Base;
using EmpireAtWar.Ui.Base.Tooltip;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace EmpireAtWar.Ui.Hud.Economy
{
    /// <summary>Ship cards of the Merchant Space Dock. Locked ships stay visible, dimmed.</summary>
    public sealed class DockShopUi : BaseUi
    {
        [SerializeField] private RectTransform panel;
        [SerializeField] private RectTransform cardsRow;
        [SerializeField] private FactionUnitView cardPrefab;
        [SerializeField] private TMP_Text emptyText;
        [SerializeField] private Button closeButton;
        [SerializeField] private TooltipHoverView tooltipHover;

        private readonly List<FactionUnitView> _cards = new List<FactionUnitView>();
        private IDockShopPresenter _presenter;

        public override UiSlot Slot => UiSlot.Contextual;

        public TooltipHoverView TooltipHover => tooltipHover;

        public bool ContainsScreenPoint(Vector2 position) =>
            IsVisible && RectTransformUtility.RectangleContainsScreenPoint(panel, position, null);

        public void AssignPresenter(IDockShopPresenter presenter)
        {
            if (_presenter != null)
            {
                throw new InvalidOperationException("DockShopUi presenter can only be assigned once.");
            }

            _presenter = presenter;
        }

        public void Initialize()
        {
            closeButton.onClick.AddListener(_presenter.Close);
            Hide();
        }

        public void Dispose() => closeButton.onClick.RemoveListener(_presenter.Close);

        public override void Show()
        {
            transform.SetAsLastSibling();
            base.Show();
        }

        public void AddShip(ShipUnitRequest request, ShipClass shipClass)
        {
            FactionUnitView card = Instantiate(cardPrefab, cardsRow);
            card.SetData(request.FactionData, _presenter.TryPurchaseShip, request);
            card.SetClassFrame(shipClass);
            tooltipHover.Register(card.TooltipTrigger);
            _cards.Add(card);
            emptyText.gameObject.SetActive(false);
        }

        public void RefreshAvailability(float credits, bool isClosed)
        {
            foreach (FactionUnitView card in _cards)
            {
                UnitRequest request = card.Request;
                card.RenderAvailability(_presenter.IsUnlocked(request), credits >= card.FactionData.Price,
                    _presenter.IsQueued(request), isClosed, _presenter.IsLimitReached(request));
            }
        }
    }
}
