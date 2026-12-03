using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Models.Players;

namespace EmpireAtWar.Battle.Entities.Squadrons
{
    /// <summary>Launches bought squadrons from the hangar of the owner's space station.</summary>
    public sealed class SquadronLauncher : ISquadronLauncher
    {
        private readonly IStationRegistry _stationRegistry;

        public SquadronLauncher(IStationRegistry stationRegistry)
        {
            _stationRegistry = stationRegistry;
        }

        public bool TryLaunchFromStation(PlayerId owner, SquadronType squadronType, out ISquadronFacade squadron)
        {
            if (_stationRegistry.TryGetLivingStation(owner, out IEntity station) &&
                station.TryGetFacade(out IHangarFacade hangar))
            {
                squadron = hangar.Launch(squadronType);
                return true;
            }

            squadron = null;
            return false;
        }
    }
}
