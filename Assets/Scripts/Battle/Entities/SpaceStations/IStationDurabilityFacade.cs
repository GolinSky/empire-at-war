using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Entities.SpaceStations
{
    public interface IStationDurabilityFacade : IEntityFacade
    {
        float MaximumDurability { get; }
    }
}
