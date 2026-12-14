using System.Collections.Generic;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Lifecycle;

namespace EmpireAtWar.Ui.Hud.Map
{
    [LifecycleOrder(Initialize = LifecycleOrders.HUD_PRESENTERS_INITIALIZE)]
    public sealed class ReinforcementZoneMiniMapMarks :
        IInitializable, ILateTickable, ILateDisposable, IObserver<BattleState>
    {
        private readonly ReinforcementZonesSystem _reinforcementZonesSystem;
        private readonly MiniMapMarkerCollection<ReinforcementZone> _markers;
        private readonly INotifier<BattleState> _battleState;

        private bool _hasMarkers;

        public ReinforcementZoneMiniMapMarks(
            MiniMapData miniMapData,
            ReinforcementZonesSystem reinforcementZonesSystem,
            INotifier<BattleState> battleState)
        {
            _battleState = battleState;
            _markers = new MiniMapMarkerCollection<ReinforcementZone>(miniMapData);
            _reinforcementZonesSystem = reinforcementZonesSystem;
        }

        public void Initialize()
        {
            _battleState.AddObserver(this);
        }

        // Zones are built from the battle map during loading, so they all exist once the battle runs.
        public void UpdateState(BattleState state)
        {
            if (state != BattleState.Running || _hasMarkers)
            {
                return;
            }

            _hasMarkers = true;
            foreach (ReinforcementZone zone in _reinforcementZonesSystem.Zones)
            {
                PlayerId owner = !zone.IsCapturable || zone.IsRevealed ? zone.Owner : PlayerId.None;
                MiniMapMarker marker = new MiniMapMarker(MarkType.ReinforcementZone, owner);
                // Zones are known terrain: always drawn, with the owner from the last sighting.
                marker.SetPosition(zone.Center.x, zone.Center.z);
                marker.SetWorldDiameter(zone.Radius * 2f);
                marker.SetVisible(true);
                RefreshMarker(zone, marker);
                _markers.Add(zone, marker);
            }
        }

        public void LateDispose()
        {
            _battleState.RemoveObserver(this);
            _markers.Clear();
        }

        public void LateTick()
        {
            foreach (KeyValuePair<ReinforcementZone, MiniMapMarker> pair in _markers)
            {
                RefreshMarker(pair.Key, pair.Value);
            }
        }

        private static void RefreshMarker(
            ReinforcementZone zone,
            MiniMapMarker marker)
        {
            if (zone.IsRevealed)
            {
                marker.SetReinforcementZoneState(zone.Owner, zone.IsContested);
            }
            else if (marker.IsContested)
            {
                marker.SetReinforcementZoneState(marker.Owner, false);
            }
        }
    }
}
