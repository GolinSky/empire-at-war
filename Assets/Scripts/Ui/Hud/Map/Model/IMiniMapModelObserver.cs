using System;
using System.Collections.Generic;
using UnityEngine;
using EmpireAtWar.Core;

namespace EmpireAtWar.Ui.Hud.Map
{
    public interface IMiniMapModelObserver : IModelObserver
    {
        event Action<MiniMapMarker> OnMarkerAdded;

        event Action<MiniMapMarker> OnMarkerRemoved;

        event Action<MiniMapAlertType, Vector3> OnAlertAdded;

        MarkView MarkViewPrefab { get;}
        MiniMapSquadronBadge SquadronBadgePrefab { get; }
        Vector2Range MapRange { get; }
        CameraMarkData CameraMark { get;}
        IReadOnlyList<MiniMapMarker> Markers { get; }
        IReadOnlyList<MiniMapObstacle> Obstacles { get; }
        IReadOnlyList<MiniMapHazard> Hazards { get; }
        bool IsInputBlocked { get; }

        Sprite GetIcon(MarkType markType);
    }
}
