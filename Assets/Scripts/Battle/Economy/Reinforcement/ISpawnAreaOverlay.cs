using System;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.Economy
{
    /// <summary>Shows where a team may deploy reinforcements while a placement is running.</summary>
    public interface ISpawnAreaOverlay
    {
        void Show(PlayerId team, UnitRequest request, Func<Vector3, bool> isPositionValid);

        Vector3 GetPlacementPosition(Vector3 position);

        float GetPlacementSpacing(float minimum);

        void Hide();
    }
}
