using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Platform.Camera;
using EmpireAtWar.Platform.Input;
using UnityEngine;

namespace EmpireAtWar.Battle.Map
{
    /// <summary>
    /// The capture site the local player clicked to build on, or its own dock to buy from. <see cref="CaptureSitesSystem"/> attaches its sites
    /// and clears the selection when a site stops being selectable or starts construction.
    /// </summary>
    public sealed class CaptureSiteBuildSelection : ICaptureSiteBuildSelection, IUiCancelHandler
    {
        private readonly ICameraService _cameraService;
        private readonly IPointerGestures _gestures;
        private readonly IUiCancelRouter _cancelRouter;
        private readonly ILocalPlayer _localPlayer;
        private readonly IPlayerCommandSink _commands;
        private readonly IPlayerRegistry _playerRegistry;
        private IReadOnlyList<CaptureSite> _sites;
        private CaptureSite _selectedSite;

        public event Action SelectionChanged = delegate { };

        public CaptureSite SelectedSite => _selectedSite;
        public Vector2 SelectionScreenPosition => _cameraService.WorldToScreenPoint(_selectedSite.FacilityPosition);

        public CaptureSiteBuildSelection(ICameraService cameraService, IPointerGestures gestures,
            IUiCancelRouter cancelRouter, ILocalPlayer localPlayer, IPlayerCommandSink commands,
            IPlayerRegistry playerRegistry)
        {
            _cameraService = cameraService;
            _gestures = gestures;
            _cancelRouter = cancelRouter;
            _localPlayer = localPlayer;
            _commands = commands;
            _playerRegistry = playerRegistry;
        }

        public bool CanAfford(float price) => _playerRegistry.GetSiteBuilder(_localPlayer.Id).CanAfford(price);

        public void Attach(IReadOnlyList<CaptureSite> sites)
        {
            _sites = sites;
            _gestures.WorldClicked += HandleWorldClicked;
        }

        public void Detach()
        {
            _gestures.WorldClicked -= HandleWorldClicked;
            _cancelRouter.Unfocus(this);
        }

        public bool TryCancel()
        {
            if (_selectedSite == null)
            {
                return false;
            }

            ClearSelection();
            return true;
        }

        public void ClearSelection()
        {
            if (_selectedSite == null)
            {
                return;
            }

            _selectedSite = null;
            _cancelRouter.Unfocus(this);
            SelectionChanged.Invoke();
        }

        public void ClearIfSelected(CaptureSite site)
        {
            if (site == _selectedSite)
            {
                ClearSelection();
            }
        }

        public void ClearIfUnselectable()
        {
            if (_selectedSite != null && !IsSelectable(_selectedSite))
                ClearSelection();
        }

        public void BuildSelected(SiteFacilityType facilityType)
        {
            if (_selectedSite != null && IsSelectable(_selectedSite))
            {
                _commands.Submit(new BuildSiteFacilityCommand(_localPlayer.Id, IndexOf(_selectedSite), facilityType));
            }
        }

        private void HandleWorldClicked(Vector2 screenPosition)
        {
            ClearSelection();
            Ray ray = _cameraService.SceneCamera.ScreenPointToRay(screenPosition);
            CaptureSite site = CaptureSitePointerQuery.Find(_sites, ray) ?? FindLocalPlayerDock(ray);
            if (site == null || !IsSelectable(site)) return;

            _selectedSite = site;
            SelectionChanged.Invoke();
            _cancelRouter.Focus(this);
        }

        // The pointer query skips sites out of vision; the owner's dock stays drawn there and stays open for business.
        private CaptureSite FindLocalPlayerDock(Ray ray)
        {
            foreach (CaptureSite site in _sites)
            {
                if (site.IsLocalPlayerDock && !float.IsPositiveInfinity(site.PointerHitDistance(ray)))
                {
                    return site;
                }
            }

            return null;
        }

        private int IndexOf(CaptureSite site)
        {
            for (int i = 0; i < _sites.Count; i++)
                if (EqualityComparer<CaptureSite>.Default.Equals(_sites[i], site)) return i;
            return -1;
        }

        /// <summary>A revealed site the local player can build on, or its own dock, which opens the shop.</summary>
        private static bool IsSelectable(CaptureSite site) =>
            site.IsLocalPlayerDock || site.CanPlayerBuild && site.IsRevealed;
    }
}
