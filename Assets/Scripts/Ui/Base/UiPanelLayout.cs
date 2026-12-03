using UnityEngine;

namespace EmpireAtWar.Ui.Base
{
    /// <summary>Bottom panel placement for the production (faction) and ship panels.</summary>
    public static class UiPanelLayout
    {
        private const float FACTION_LEFT = 374f;
        private const float SHIP_LEFT = 554f;
        private const float RIGHT_MARGIN = 8f;
        private const float BOTTOM_MARGIN = 22f;
        private const float FACTION_HEIGHT = 294f;
        private const float FACTION_BOTTOM_MARGIN = 10f;
        private const float SHIP_HEIGHT = 244f;

        public static void SetPanelLayout(RectTransform target, bool isFaction)
        {
            float left = isFaction ? FACTION_LEFT : SHIP_LEFT;
            target.anchorMin = Vector2.zero;
            target.anchorMax = new Vector2(1f, 0f);
            target.pivot = Vector2.zero;
            target.anchoredPosition = new Vector2(left, isFaction ? FACTION_BOTTOM_MARGIN : BOTTOM_MARGIN);
            target.sizeDelta = new Vector2(-left - RIGHT_MARGIN, isFaction ? FACTION_HEIGHT : SHIP_HEIGHT);
        }
    }
}
