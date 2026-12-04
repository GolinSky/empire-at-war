using System.Collections.Generic;

namespace EmpireAtWar.Battle.Navigation
{
    public interface IMapObstacleContactProvider
    {
        void CopyContacts(List<ObstacleContact> destination);
    }
}
