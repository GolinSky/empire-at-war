using UnityEngine;

namespace EmpireAtWar.Battle.Abilities
{
    public interface IIonPulseVfx
    {
        void Show(Vector3 position, Vector3 direction, float radius);
        void Release();
    }
}
