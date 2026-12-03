using System.Collections.Generic;
using EmpireAtWar.Battle.Navigation;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>A map without obstacles: every pace-cluster link segment is clear.</summary>
    public sealed class EmptyObstacles : IMapObstacleContactProvider
    {
        public void CopyContacts(List<ObstacleContact> destination) { }
    }
}
