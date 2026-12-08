using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.Map
{
    public interface ISpawnFacing
    {
        Quaternion GetRotation(PlayerId owner);

        /// <summary>
        /// The one landing heading for the player's automatic preview and the AI: from <paramref name="position"/>
        /// toward <see cref="TryGetHostileCenter"/>; with no such center, toward the owner's designated enemy spawn.
        /// </summary>
        Quaternion GetLandingFacing(PlayerId owner, Vector3 position);

        /// <summary>
        /// Center of the hostile ships the owner's team sees near <paramref name="position"/>; false when there are
        /// none or the center lies on the position.
        /// </summary>
        bool TryGetHostileCenter(PlayerId owner, Vector3 position, out Vector3 center);
    }
}
