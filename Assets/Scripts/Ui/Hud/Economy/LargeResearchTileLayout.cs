using UnityEngine;

namespace EmpireAtWar.Ui.Hud.Economy
{
    /// <summary>Rect placement and tier numerals shared by the large research tiles, unit cards and buff icons.</summary>
    internal static class LargeResearchTileLayout
    {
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
