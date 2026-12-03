using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Entities.Reinforcement;
using EmpireAtWar.Components.Ui;
using EmpireAtWar.Ui.Base;
using EmpireAtWar.Ui.Base.Tooltip;
using MPUIKIT;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace EmpireAtWar
{
    public class SpawnShipView : MonoBehaviour, IInitializePotentialDragHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler, ISpawnShipUi
    {
        private const int DEFAULT_COUNT_VALUE = 1;

        private IReinforcementVisitor _reinforcementVisitor;

        [SerializeField] private Image iconImage;
        [SerializeField] private MPImage backgroundImage;
        [SerializeField] private UiHighlight tutorialHighlight;
        [SerializeField] private TextMeshProUGUI unitCapacityText;
        [SerializeField] private TextMeshProUGUI unitCountText;
        [SerializeField] private TextMeshProUGUI unitNameText;
        [SerializeField] private TooltipTrigger tooltipTrigger;
        private ScrollRect _scrollRect;

        private Color _originColor;
        private Color _blockedColor = Color.gray;

        private int _count;

        private bool _isScrolling;

        public TooltipTrigger TooltipTrigger => tooltipTrigger;
        public UiHighlight TutorialHighlight => tutorialHighlight;

        public UnitRequest Request { get; private set; }

        void ISpawnShipUi.Init(IReinforcementVisitor reinforcementVisitor, UnitRequest request,
            ScrollRect scrollRect)
        {
            Request = request;
            HeroCardPalette.ApplyBackground(backgroundImage, request);
            _originColor = backgroundImage.color;
            tooltipTrigger.SetKey(request);
            _reinforcementVisitor = reinforcementVisitor;
            _scrollRect = scrollRect;
            iconImage.sprite = request.FactionData.Icon;
            unitNameText.text = request.FactionData.DisplayName;
            unitCapacityText.text = request.FactionData.UnitCapacity.ToString();
            _count = DEFAULT_COUNT_VALUE;
            UpdateUnitCountText();
        }

        void ISpawnShipUi.SetUnitCount(int count)
        {
            _count = count;
            UpdateUnitCountText();
            if (_count <= 0)
            {
                Destroy();
            }
        }

        void ISpawnShipUi.Activate(bool isActive)
        {
            backgroundImage.color = isActive ? _originColor : _blockedColor;
        }

        void IInitializePotentialDragHandler.OnInitializePotentialDrag(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left) return;
            _scrollRect.OnInitializePotentialDrag(eventData);
        }

        void IBeginDragHandler.OnBeginDrag(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left) return;
            Vector2 delta = eventData.position - eventData.pressPosition;
            _isScrolling = Mathf.Abs(delta.y) >= Mathf.Abs(delta.x);
            if (_isScrolling)
                _scrollRect.OnBeginDrag(eventData);
            else
                StartPlacement();
        }

        void IDragHandler.OnDrag(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left) return;
            if (!_isScrolling) return;

            // A vertical drag that leaves the list is a placement, not a scroll.
            if (RectTransformUtility.RectangleContainsScreenPoint(
                    _scrollRect.viewport, eventData.position, eventData.pressEventCamera))
            {
                _scrollRect.OnDrag(eventData);
                return;
            }

            _scrollRect.OnEndDrag(eventData);
            _isScrolling = false;
            StartPlacement();
        }

        void IEndDragHandler.OnEndDrag(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left) return;
            if (_isScrolling) _scrollRect.OnEndDrag(eventData);
            _isScrolling = false;
        }

        private void UpdateUnitCountText()
        {
            unitCountText.text = $"x{_count}";
        }

        private void StartPlacement()
        {
            if (_count > 0)
                _reinforcementVisitor.Handle(this);
        }

        private void Destroy()
        {
            _reinforcementVisitor.OnRelease(this);
            _reinforcementVisitor = null;
            Destroy(gameObject);
        }
    }
}
