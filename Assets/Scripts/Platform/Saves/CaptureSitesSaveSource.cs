using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Map;

namespace EmpireAtWar.Platform.Saves
{
    /// <summary>
    /// Capture-site ownership, capture and construction progress. An occupied site is linked to its restored
    /// facility again, so losing the facility frees the site as before.
    /// </summary>
    public sealed class CaptureSitesSaveSource : IBattleSaveSource
    {
        private readonly ICaptureSiteSaveState _sites;

        public CaptureSitesSaveSource(ICaptureSiteSaveState sites)
        {
            _sites = sites;
        }

        public void Capture(BattleSave save) => save.CaptureSites = _sites.SitePresenters.Select(site =>
            CaptureSiteSave.Create(site.Owner, site.State, site.CapturingPlayer, site.CaptureProgress,
                site.FacilityType, site.ConstructionProgress, site.FacilityId, site.IsDiscovered)).ToArray();

        public void RestoreBeforeUnits(BattleSave save)
        {
            if (save.CaptureSites.Length != _sites.SitePresenters.Count)
                throw new InvalidOperationException(
                    $"Saved {save.CaptureSites.Length} capture sites; the map has {_sites.SitePresenters.Count}.");
        }

        public void RestoreAfterUnits(BattleRestoreContext context)
        {
            IReadOnlyList<CaptureSite> sites = _sites.SitePresenters;
            CaptureSiteSave[] saves = context.Save.CaptureSites;
            if (saves.Length != sites.Count)
                throw new InvalidOperationException($"Saved {saves.Length} capture sites; the map has {sites.Count}.");
            for (int i = 0; i < sites.Count; i++)
            {
                CaptureSite site = sites[i];
                CaptureSiteSave save = saves[i];
                site.Restore(save.Owner, save.State, save.CapturingPlayer, save.CaptureProgress, save.FacilityType,
                    save.ConstructionProgress);
                site.RestoreDiscovered(save.Discovered);
                if (!site.HasFacility) continue;
                site.SetFacility(save.FacilityId);
                if (context.MiningFacilities.TryGetValue(save.FacilityId, out var facility))
                {
                    facility.GetFacade<IUnitDestroyedFacade>().Destroyed += site.ReleaseFacility;
                    facility.GetFacade<IConstructionFacade>().ProgressChanged += site.SetConstructionProgress;
                    site.SetConstructionProgress(facility.GetFacade<IConstructionFacade>().Progress);
                }
                else
                {
                    var platform = context.DefendPlatforms[save.FacilityId];
                    platform.GetFacade<IUnitDestroyedFacade>().Destroyed += site.ReleaseFacility;
                    platform.GetFacade<IConstructionFacade>().ProgressChanged += site.SetConstructionProgress;
                    site.SetConstructionProgress(platform.GetFacade<IConstructionFacade>().Progress);
                }
            }
        }
    }
}
