using UnityEngine;

namespace EmpireAtWar.Battle.Map
{
    public interface IHazardSource
    {
        SpaceHazardData Data { get; }
        bool Contains(Vector3 position, float footprintRadius, bool wasInside);
    }
}
