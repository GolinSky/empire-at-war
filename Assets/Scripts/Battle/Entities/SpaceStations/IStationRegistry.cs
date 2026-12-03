using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.Entities.SpaceStations
{
    public interface IStationRegistry
    {
        /// <summary>Checks for a living station or, when allowed, a Golan III or Empress with production capacity.</summary>
        bool HasProductionBase(PlayerId owner, bool stationsOnly = false);

        bool TryGetProductionBase(PlayerId owner, out IEntity productionBase, bool stationsOnly = false);

        bool TryGetLivingStation(PlayerId owner, out IEntity station);
    }
}
