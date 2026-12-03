using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Battle.Entities
{
    public interface IVisionFootprintFacade : IEntityFacade
    {
        long EntityId { get; }
        IReadOnlyList<Vector2> WorldHull { get; }
        Rect WorldBounds { get; }
    }
}
