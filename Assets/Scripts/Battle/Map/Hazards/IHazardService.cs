using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using UnityEngine;

namespace EmpireAtWar.Battle.Map
{
    public interface IHazardService
    {
        event Action<IEntity, SpaceHazardData> Entered;
        IReadOnlyList<IHazardSource> Sources { get; }
        bool BlocksReinforcement(Vector3 position);
        bool TryGetHazardAt(Vector3 position, out SpaceHazardData data);
        float GetPathCost(Vector3 position);
    }
}
