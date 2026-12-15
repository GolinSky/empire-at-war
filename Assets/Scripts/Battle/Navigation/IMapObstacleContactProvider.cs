using System.Collections.Generic;

namespace EmpireAtWar.Battle.Navigation
{
    public interface IMapObstacleContactProvider
    {
        void CopyContacts(List<ObstacleContact> destination);

        /// <summary>The lowest height a hull may reach (the planet surface ceiling).</summary>
        float FloorHeight { get; }
    }
}
