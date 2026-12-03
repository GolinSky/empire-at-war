using System.Globalization;
using UnityEngine;

namespace EmpireAtWar.Ui.Menu.Settings
{
    public static class DisplayRateText
    {
        public static string FormatRate(RefreshRate rate) =>
            rate.value.ToString("0.##", CultureInfo.InvariantCulture) + " Hz";
    }
}
