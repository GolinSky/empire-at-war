using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace EmpireAtWar.Ui.Base.Tooltip
{
    public sealed class TooltipHeaderView : MonoBehaviour
    {
        [SerializeField] private Image icon;
        [SerializeField] private TextMeshProUGUI title;
        [SerializeField] private TextMeshProUGUI subtitle;
        [SerializeField] private TextMeshProUGUI shortcut;
        [SerializeField] private TextMeshProUGUI population;

        public void CollectFonts(ISet<TMP_FontAsset> fonts)
        {
            fonts.Add(title.font);
            fonts.Add(subtitle.font);
            fonts.Add(shortcut.font);
            fonts.Add(population.font);
        }

        public void Render(TooltipContent content, TooltipIconData icons)
        {
            icon.gameObject.SetActive(!string.IsNullOrEmpty(content.IconKey));
            if (!string.IsNullOrEmpty(content.IconKey)) icon.sprite = icons.Resolve(content.IconKey);
            title.text = content.Title;
            subtitle.text = content.Subtitle;
            subtitle.gameObject.SetActive(!string.IsNullOrEmpty(content.Subtitle));
            shortcut.text = content.Shortcut;
            shortcut.gameObject.SetActive(!string.IsNullOrEmpty(content.Shortcut));
            population.text = $"x{content.PopulationCost}";
            population.gameObject.SetActive(content.PopulationCost > 0);
        }
    }
}
