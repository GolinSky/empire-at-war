using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Entities.Squadrons;

namespace EmpireAtWar.Services.Battle
{
    /// <summary>One player's unit and structure factories.</summary>
    public sealed class PlayerUnitFactories
    {
        public ShipFactory Ships { get; }
        public ISquadronSpawner Squadrons { get; }
        public SpaceStationFactory Stations { get; }
        public MiningFacilityFactory MiningFacilities { get; }
        public DefendPlatformFactory DefendPlatforms { get; }

        public PlayerUnitFactories(ShipFactory ships, ISquadronSpawner squadrons, SpaceStationFactory stations,
            MiningFacilityFactory miningFacilities, DefendPlatformFactory defendPlatforms)
        {
            Ships = ships;
            Squadrons = squadrons;
            Stations = stations;
            MiningFacilities = miningFacilities;
            DefendPlatforms = defendPlatforms;
        }
    }
}
