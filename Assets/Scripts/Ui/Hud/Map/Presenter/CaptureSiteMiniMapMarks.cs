using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Lifecycle;

namespace EmpireAtWar.Ui.Hud.Map
{
    /// <summary>
    /// Marks every discovered capture site with its last seen owner; a facility seen built shows its own unit marker instead.
    /// </summary>
    [LifecycleOrder(Initialize = LifecycleOrders.HUD_PRESENTERS_INITIALIZE)]
    public sealed class CaptureSiteMiniMapMarks : IInitializable, ILateTickable, ILateDisposable,
        IObserver<BattleState>
    {
        private readonly ICaptureSiteDirectory _captureSitesSystem;

        private readonly MiniMapMarkerCollection<ICaptureSite> _markers;
        private readonly INotifier<BattleState> _battleState;
        private readonly ILocalPlayer _localPlayer;

        private bool _running;

        public CaptureSiteMiniMapMarks(
            ICaptureSiteDirectory captureSitesSystem,
            MiniMapData miniMapData,
            INotifier<BattleState> battleState,
            ILocalPlayer localPlayer)
        {
            _battleState = battleState;
            _localPlayer = localPlayer;
            _markers = new MiniMapMarkerCollection<ICaptureSite>(miniMapData);
            _captureSitesSystem = captureSitesSystem;
        }

        public void Initialize()
        {
            _captureSitesSystem.SitesChanged += RefreshSites;
            _battleState.AddObserver(this);
        }

        // Sites are built from the battle map during loading, so they all exist once the battle runs.
        public void UpdateState(BattleState state)
        {
            if (state != BattleState.Running || _running)
            {
                return;
            }

            _running = true;
            RefreshSites();
        }

        private void RefreshSites()
        {
            if (!_running) return;
            _markers.Clear();
            foreach (ICaptureSite site in _captureSitesSystem.Sites)
            {
                MiniMapMarker marker = new MiniMapMarker(ToMarkType(site.Kind), site.Owner);
                marker.SetPosition(site.Center.x, site.Center.z);
                marker.SetVisible(site.IsDiscovered);
                _markers.Add(site, marker);
            }
        }

        private static MarkType ToMarkType(CaptureSiteKind kind) => kind switch
        {
            CaptureSiteKind.Mining => MarkType.CaptureSite,
            CaptureSiteKind.Satellite => MarkType.SatelliteSite,
            CaptureSiteKind.Dock => MarkType.MerchantDock,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
        };

        public void LateDispose()
        {
            _captureSitesSystem.SitesChanged -= RefreshSites;
            _battleState.RemoveObserver(this);
            _markers.Clear();
        }

        public void LateTick()
        {
            foreach (KeyValuePair<ICaptureSite, MiniMapMarker> pair in _markers.Pairs)
            {
                RefreshMarker(pair.Key, pair.Value);
            }
        }

        private void RefreshMarker(ICaptureSite site, MiniMapMarker marker)
        {
            if (site.IsRevealed)
            {
                marker.SetOwner(site.Owner);
                marker.SetVisible(!site.IsOperational);
            }
            else
            {
                // Out of sight only a friendly facility keeps its own marker; any other discovered site shows
                // its last seen owner, so a lost or enemy-held site never drops off the minimap.
                marker.SetVisible(site.IsDiscovered && !(site.IsOperational && _localPlayer.IsFriendly(site.Owner)));
            }
        }
    }
}
