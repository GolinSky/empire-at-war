using UnityEngine;

namespace EmpireAtWar.Ui.Hud.Map
{
    public interface IMiniMapPositionConvector
    {
        Vector2 GetPosition(Vector3 worldPos);
        Vector2 GetSize(float worldDiameter);
    }
}
