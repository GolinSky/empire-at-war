using System;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.Economy
{
    /// <summary>Shows where a team may deploy reinforcements while a placement is running.</summary>
    public interface ISpawnAreaOverlay
    {
        /// <param name="height">The previews' height; the grid is drawn there so the camera angle cannot shift it.</param>
        /// <param name="getHeading">The previews' current heading, read on every redraw for ship hull clearance.</param>
        void Show(PlayerId team, UnitRequest request, float height, Func<Vector3, bool> isPositionValid,
            Func<Quaternion> getHeading);

        Vector3 GetPlacementPosition(Vector3 position);

        float GetPlacementSpacing(float minimum);

        void Hide();
    }
}
