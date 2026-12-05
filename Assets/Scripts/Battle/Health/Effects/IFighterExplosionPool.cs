using UnityEngine;

namespace EmpireAtWar.Battle.Health
{
    public interface IFighterExplosionPool
    {
        /// <summary>
        /// Plays one fighter death explosion at the position; <paramref name="size"/> scales the prefab's size
        /// (1 = an ARC-170).
        /// </summary>
        void Play(Vector3 position, float size);
    }
}
