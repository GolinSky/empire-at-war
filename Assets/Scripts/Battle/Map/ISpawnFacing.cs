using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.Map
{
    public interface ISpawnFacing
    {
        Quaternion GetRotation(PlayerId owner);

        /// <summary>Heading from <paramref name="position"/> toward the owner's designated enemy spawn.</summary>
        Quaternion GetEnemyFacing(PlayerId owner, Vector3 position);
    }
}
