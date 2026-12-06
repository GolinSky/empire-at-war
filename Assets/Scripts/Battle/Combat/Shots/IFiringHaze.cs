using UnityEngine;

namespace EmpireAtWar.Battle.Combat
{
    public interface IFiringHaze
    {
        /// <summary>
        /// Leaves one slowly fading puff of dirty dust, about <paramref name="diameter"/> world units wide, at
        /// <paramref name="position"/>. Returns false when the puff was dropped (off camera, too small, or the
        /// battle-wide budget is spent).
        /// </summary>
        bool TryPuff(Vector3 position, float diameter);
    }
}
