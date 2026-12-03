using UnityEngine;

namespace EmpireAtWar.Ui.Hud.Map
{
    /// <summary>Marks one world point on the minimap (station, capture site, ship) until cleared.</summary>
    public interface IMiniMapTargetMarker
    {
        void ShowTarget(Vector3 worldPoint);

        void HideTarget();
    }
}
