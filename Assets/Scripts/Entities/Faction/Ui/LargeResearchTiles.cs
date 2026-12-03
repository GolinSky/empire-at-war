using EmpireAtWar.Controllers.Factions;
using EmpireAtWar.Models.Factions;
using UnityEngine;
using UnityEngine.UI;

namespace EmpireAtWar.Entities.Faction.Ui
{
    public sealed class LargeResearchTiles : MonoBehaviour
    {
        internal const float CARD_SIZE = 96f;
        private const int COLUMNS = 6;
        private const int ROWS = 2;
        private const float GAP = 8f;
        private const float STATUS_HEIGHT = 44f;

        [SerializeField] private GridLayoutGroup researchGrid;
        [SerializeField] private RectTransform headerDivider;
        [SerializeField] private Sprite levelIcon;
        [SerializeField] private Sprite[] cardIcons;
        [SerializeField] private Sprite[] statusIcons;

        private float _originalDividerWidth;

        internal void Configure(RectTransform cards, RectTransform buffs)
        {
            _originalDividerWidth = headerDivider.rect.width;
            researchGrid.constraintCount = COLUMNS;
            researchGrid.cellSize = new Vector2(CARD_SIZE + 10f, CARD_SIZE + 27f);
            researchGrid.spacing = new Vector2(GAP, GAP);
            float width = COLUMNS * researchGrid.cellSize.x + (COLUMNS - 1) * GAP;
            float height = ROWS * researchGrid.cellSize.y + (ROWS - 1) * GAP;
            cards.sizeDelta = new Vector2(width, height);
            cards.anchoredPosition = new Vector2(cards.anchoredPosition.x, buffs.anchoredPosition.y - STATUS_HEIGHT);
            buffs.sizeDelta = new Vector2(width, STATUS_HEIGHT);
        }

        internal void SetPopupWidth(RectTransform popup, RectTransform cards, bool research, float originalWidth)
        {
            float width = research ? cards.rect.width + 2f * cards.anchoredPosition.x : originalWidth;
            popup.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            headerDivider.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,
                research ? cards.rect.width : _originalDividerWidth);
        }

        internal void ApplyCard(FactionUnitView card)
        {
            if (card.Request is ResearchUnitRequest research)
                card.RenderLargeResearchTile(cardIcons[(int)research.Key], research.Tier);
            else
                card.RenderLargeResearchTile(levelIcon, 0);
        }

        internal Sprite GetStatusIcon(ResearchType type) => statusIcons[(int)type];

        internal static void Place(RectTransform rect, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        internal static string FormatTier(int tier) => tier switch
        {
            1 => "I",
            2 => "II",
            3 => "III",
            4 => "IV",
            5 => "V",
            _ => tier.ToString()
        };
    }
}
