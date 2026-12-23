using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Ui.Base.Tooltip;
using EmpireAtWar.Ui.Hud.Shared;
using UnityEngine;

namespace EmpireAtWar.Ui.Hud.Map
{
    public sealed class CaptureSiteTooltipSource : IWorldTooltipSource
    {
        private readonly ICaptureSiteDirectory _sites;
        private readonly IHoveredEntityObserver _hover;
        private readonly CaptureSiteData _data;
        private readonly PlayerDisplayNames _playerNames;

        public CaptureSiteTooltipSource(ICaptureSiteDirectory sites, IHoveredEntityObserver hover,
            CaptureSiteData data, PlayerDisplayNames playerNames)
        {
            _sites = sites;
            _hover = hover;
            _data = data;
            _playerNames = playerNames;
        }

        public bool TryGetTooltip(Ray ray, out ITooltipContentProvider provider)
        {
            ICaptureSite site = CaptureSitePointerQuery.Find(_sites.Sites, ray);
            if (site != null)
            {
                provider = new TooltipContentProvider(this, site,
                    () => _hover.CanHover && site.IsRevealed, () => BuildContent(site, _data, _playerNames));
                return true;
            }

            provider = null;
            return false;
        }

        internal static TooltipContent BuildContent(ICaptureSite site, CaptureSiteData data, PlayerDisplayNames playerNames)
        {
            string owner = site.Owner.IsNone ? "Neutral" : playerNames.Get(site.Owner);
            string title = CaptureSiteLabels.GetTitle(site.Kind);
            string howToCapture = "Bring ships or squadrons within capture range. " +
                $"Each squadron contributes {data.SquadronCaptureWeight:P0} of a ship's capture strength.";
            TooltipStat capture = new TooltipStat(label: "Capture (%)", current: site.CaptureProgress * 100f, format: "0");
            if (site.Kind == CaptureSiteKind.Dock)
                return new TooltipContent(title: title,
                    description: $"{howToCapture} The dock cannot be destroyed and can change owner at any time. " +
                        "Select your own dock to buy ships.",
                    stats: new[] { capture }, status: $"Owner: {owner}");

            bool hasFacility = site.State is CaptureSiteState.Constructing or CaptureSiteState.Operational;
            string status = hasFacility ? $"{site.State} · {data.GetCost(site.FacilityType).Name}" : "Empty";
            return new TooltipContent(title: title,
                description: $"{howToCapture} Select a friendly empty site to choose a facility.",
                stats: new[]
                {
                    capture,
                    new TooltipStat(label: "Construction (%)", current: site.ConstructionProgress * 100f, format: "0")
                },
                status: $"Owner: {owner} · {status}");
        }
    }
}
