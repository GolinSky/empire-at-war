using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Ui.Base.Tooltip;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace EmpireAtWar.Ui.Hud.Economy
{
    public sealed class ResearchBuffIcon : MonoBehaviour
    {
        [SerializeField] private Image icon;
        [SerializeField] private TMP_Text tier;
        [SerializeField] private TooltipTrigger tooltipTrigger;

        public TooltipTrigger TooltipTrigger => tooltipTrigger;

        internal void UseLargeTile()
        {
            ((RectTransform)transform).sizeDelta = new Vector2(39f, 34f);
            var left = new Vector2(0f, .5f);
            var right = new Vector2(1f, .5f);
            LargeResearchTileLayout.Place(icon.rectTransform, left, left, new Vector2(3f, 0f), new Vector2(28f, 28f));
            LargeResearchTileLayout.Place(tier.rectTransform, right, right, new Vector2(-2f, 0f), new Vector2(10f, 16f));
        }

        public void Render(ResearchType type, Sprite sprite, int completedTiers)
        {
            tooltipTrigger.SetKey(type);
            icon.sprite = sprite;
            icon.color = new Color(1f, 1f, 1f, completedTiers > 0 ? 1f : 0.5f);
            tier.text = completedTiers == 0 ? "–" : LargeResearchTileLayout.FormatTier(completedTiers);
        }
    }
}
