using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Components.Ui.Tooltip;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Entities.UnitActions.Ui
{
    public sealed class UnitActionsView : MonoBehaviour, IUnitActionsView
    {
        [SerializeField] private List<UnitActionButton> buttons;
        [SerializeField] private TooltipHoverView tooltipHover;

        private bool _isAvailable = true;
        private bool _isVisible;

        public event Action<UnitActionId> ActionPressed;

        public TooltipHoverView TooltipHover => tooltipHover;

        public void Initialize()
        {
            foreach (UnitActionButton button in buttons)
            {
                button.Initialize();
                button.Pressed += HandlePressed;
            }
            SetPending(null);
        }

        public void Dispose()
        {
            foreach (UnitActionButton button in buttons)
            {
                button.Pressed -= HandlePressed;
                button.Dispose();
            }
        }

        public void SetVisible(bool visible)
        {
            _isVisible = visible;
            gameObject.SetActive(visible && _isAvailable);
        }

        public void SetAvailable(bool available)
        {
            _isAvailable = available;
            gameObject.SetActive(_isVisible && available);
        }

        public void SetAvailable(UnitActionId action, bool available)
        {
            foreach (UnitActionButton button in buttons)
                if (button.ActionId == action) button.SetAvailable(available);
        }

        public void SetPending(UnitActionId? action)
        {
            foreach (UnitActionButton button in buttons)
                button.SetPending(action == button.ActionId);
        }

        private void HandlePressed(UnitActionId action) => ActionPressed?.Invoke(action);
    }
}
