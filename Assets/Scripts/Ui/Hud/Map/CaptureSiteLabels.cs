using System;
using EmpireAtWar.Battle.Map;

namespace EmpireAtWar.Ui.Hud.Map
{
    /// <summary>On-screen name of a <see cref="CaptureSiteKind"/>.</summary>
    internal static class CaptureSiteLabels
    {
        public static string GetTitle(CaptureSiteKind kind) => kind switch
        {
            CaptureSiteKind.Mining => "Capture site",
            CaptureSiteKind.Satellite => "Satellite site",
            CaptureSiteKind.Dock => "Merchant Space Dock",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
        };
    }
}
