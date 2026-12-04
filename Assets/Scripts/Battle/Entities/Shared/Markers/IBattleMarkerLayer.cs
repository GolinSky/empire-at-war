using System.Collections.Generic;
using EmpireAtWar.Battle.Orders;
using UnityEngine;

namespace EmpireAtWar.Battle.Entities
{
    public interface IBattleMarkerLayer : ISelectableMarkers
    {
        new IReadOnlyList<IBattleMarker> Markers { get; }
        IReadOnlyList<ISelectableMarker> ISelectableMarkers.Markers => Markers;
        BattleMarker CreateShipMarker(Sprite icon, Transform anchor);
        void Attach(RectTransform root, bool isSquadron);
        void Register(IBattleMarker marker);
        void Unregister(IBattleMarker marker);
        void InvalidateMembership(long entityId);
        void RegisterHull(IBattleHull hull);
        void UnregisterHull(IBattleHull hull);
    }
}
