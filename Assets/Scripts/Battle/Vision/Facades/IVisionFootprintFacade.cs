using EmpireAtWar.Battle.Entities;
using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Battle.Vision
{
    public interface IVisionFootprintFacade : IEntityFacade
    {
        long EntityId { get; }
        IReadOnlyList<Vector2> WorldHull { get; }
        Rect WorldBounds { get; }
    }
}
