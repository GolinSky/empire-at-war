using UnityEngine;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.Map
{
    public sealed class CenteredSpawnFacing : ISpawnFacing
    {
        public Quaternion GetRotation(PlayerId owner) => Quaternion.identity;

        // Survival waves have no enemy spawn, so reinforcements keep the station's fixed heading.
        public Quaternion GetLandingFacing(PlayerId owner, Vector3 position) => Quaternion.identity;

        public bool TryGetHostileCenter(PlayerId owner, Vector3 position, out Vector3 center)
        {
            center = default;
            return false;
        }
    }
}
