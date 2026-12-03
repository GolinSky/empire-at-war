using UnityEngine;

namespace EmpireAtWar.Battle.Map
{
    public interface IObstacleBoundsSource
    {
        Bounds WorldBounds { get; }
    }
}
