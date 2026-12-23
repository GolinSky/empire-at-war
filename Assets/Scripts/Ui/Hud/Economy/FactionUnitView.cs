using System;
using DG.Tweening;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Ui.Base;
using EmpireAtWar.Ui.Base.Tooltip;
using MPUIKIT;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace EmpireAtWar.Ui.Hud.Economy
{
    public class FactionUnitView : MonoBehaviour
    {
        private const float CLASS_FRAME_WIDTH = 2f;
        private const float QUEUE_PULSE_DURATION = 0.7f;
        private static readonly Color32 QUEUE_PULSE_ORANGE = new(255, 156, 66, 255);

        private Func<UnitRequest, bool> _purchase;

        [SerializeField] private TooltipTrigger tooltipTrigger;
        [SerializeField] private TextMeshProUGUI unitPriceText;
        [SerializeField] private RectTransform priceHolder;
        [SerializeField] private TMP_Text unitNameText;
        [SerializeField] private TextMeshProUGUI tierText;
        [SerializeField] private Image unitIconImage;
        [SerializeField] private Button purchaseButton;
        [SerializeField] private MPImage cardBackground;
        [SerializeField] private UiHighlight tutorialHighlight;
        [SerializeField] private Graphic queuedHighlight;
        private Tween _queuePulse;
        private UnitRequest _unitRequest;
        private (bool unlocked, bool affordable, bool queued, bool ended, bool atLimit)? _availability;

        public TooltipTrigger TooltipTrigger => tooltipTrigger;
        public UiHighlight TutorialHighlight => tutorialHighlight;
        public string RequestId => _unitRequest.Id;
        public UnitRequest Request => _unitRequest;
        public FactionData FactionData { get; private set; }
        public ShipClass UnitClass { get; private set; }

        public void SetClassFrame(ShipClass shipClass)
        {
            UnitClass = shipClass;
            if (shipClass == ShipClass.Structure) return;

            cardBackground.OutlineColor = shipClass switch
            {
                ShipClass.Fighter or ShipClass.Interceptor or ShipClass.Bomber or ShipClass.HeroStrikecraft =>
                    new Color32(222, 223, 218, 255),
                ShipClass.Corvette => new Color32(141, 182, 153, 255),
                ShipClass.Frigate => new Color32(134, 172, 213, 255),
                ShipClass.Cruiser => new Color32(180, 160, 209, 255),
                ShipClass.HeavyCruiser => new Color32(196, 146, 193, 255),
                ShipClass.Capital => new Color32(214, 164, 121, 255),
                ShipClass.BattleCruiser => new Color32(199, 133, 138, 255),
                ShipClass.Dreadnought => new Color32(212, 102, 108, 255),
                _ => throw new ArgumentOutOfRangeException(nameof(shipClass))
            };
            cardBackground.OutlineWidth = CLASS_FRAME_WIDTH;
        }

        public void RenderAvailability(bool unlocked, bool affordable, bool queued, bool battleEnded,
            bool atLimit = false)
        {
            var availability = (unlocked, affordable, queued, battleEnded, atLimit);
            if (_availability == availability) return;
            _availability = availability;
            purchaseButton.interactable = unlocked && !battleEnded && !atLimit;
            unitIconImage.color = new Color(1f, 1f, 1f, unlocked ? 1f : 0.25f);
            unitPriceText.color = affordable ? new Color32(242, 240, 230, 255) : new Color32(232, 110, 108, 255);
            queuedHighlight.gameObject.SetActive(queued);
            if (queued) StartQueuePulse();
            else StopQueuePulse();
        }

        /// <param name="purchase">Buys the unit; false when the purchase was refused.</param>
        public void SetData(FactionData factionData, Func<UnitRequest, bool> purchase, UnitRequest unitRequest)
        {
            FactionData = factionData;
            HeroCardPalette.ApplyBackground(cardBackground, unitRequest);
            unitIconImage.sprite = factionData.Icon;
            unitPriceText.text = factionData.Price.ToString();
            unitNameText.text = factionData.DisplayName;
            tierText.text = unitRequest is ResearchUnitRequest research ? $"T{research.Tier}" : "";
            purchaseButton.onClick.AddListener(HandleClick);
            _purchase = purchase;
            _unitRequest = unitRequest;
            tooltipTrigger.SetKey(unitRequest);
        }

        internal void RenderLargeResearchTile(Sprite sprite, int researchTier)
        {
            const float SIZE = LargeResearchTiles.CARD_SIZE;
            var top = new Vector2(.5f, 1f);
            unitIconImage.sprite = sprite;
            cardBackground.OutlineWidth = 0f;
            RectTransform tile = unitIconImage.rectTransform;
            LargeResearchTileLayout.Place(tile, top, top, new Vector2(0f, -4f), new Vector2(SIZE, SIZE));

            unitNameText.rectTransform.SetParent(tile, false);
            unitNameText.alignment = TextAlignmentOptions.Center;
            unitNameText.fontSizeMax = 16f;
            LargeResearchTileLayout.Place(unitNameText.rectTransform, top, top, new Vector2(0f, -SIZE * .825f),
                new Vector2(SIZE - 15f, SIZE * .155f));

            tierText.rectTransform.SetParent(tile, false);
            LargeResearchTileLayout.Place(tierText.rectTransform, Vector2.one, Vector2.one, new Vector2(-8f, -7f),
                new Vector2(21f, 14f));
            if (researchTier > 0)
            {
                tierText.text = LargeResearchTileLayout.FormatTier(researchTier);
                string suffix = " " + tierText.text;
                if (unitNameText.text.EndsWith(suffix, StringComparison.Ordinal))
                    unitNameText.text = unitNameText.text.Substring(0, unitNameText.text.Length - suffix.Length);
            }

            LargeResearchTileLayout.Place(priceHolder, top, top, new Vector2(0f, -SIZE - 6f), new Vector2(68f, 18f));
        }

        private void OnEnable() => StartQueuePulse();

        private void OnDisable() => StopQueuePulse();

        private void StartQueuePulse()
        {
            if (!Application.isPlaying || _queuePulse != null || !isActiveAndEnabled ||
                !queuedHighlight.gameObject.activeInHierarchy) return;

            _queuePulse = queuedHighlight.DOColor(QUEUE_PULSE_ORANGE, QUEUE_PULSE_DURATION)
                .SetEase(Ease.InOutSine)
                .SetLoops(-1, LoopType.Yoyo)
                .SetUpdate(true);
        }

        private void StopQueuePulse()
        {
            if (_queuePulse == null) return;

            _queuePulse.Rewind();
            _queuePulse.Kill();
            _queuePulse = null;
        }

        private void OnDestroy()
        {
            purchaseButton.onClick.RemoveListener(HandleClick);
        }

        private void HandleClick()
        {
            if (!_purchase(_unitRequest)) UiRejectBlink.Play(cardBackground);
        }

        public void SetActive(bool isActive)
        {
            gameObject.SetActive(isActive);
        }

        public void Destroy()
        {
            if (Application.isPlaying) Destroy(gameObject);
            else DestroyImmediate(gameObject);
        }
    }
}
