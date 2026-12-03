using UnityEngine;

namespace EmpireAtWar.Battle.Combat
{
    public interface IImpactVfx
    {
        void Emit(ImpactSurface surface, Vector3 position, Vector3 direction, float size);
    }
}
