using UnityEngine;

namespace EmpireAtWar.Battle.Health
{
    public interface IFighterExplosionPool
    {
        /// <summary>Plays one fighter death explosion at the position.</summary>
        void Play(Vector3 position);
    }
}
