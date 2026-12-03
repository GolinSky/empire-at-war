using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Entities.SpaceStation
{
    public interface IStationDurabilityFacade : IEntityFacade
    {
        float MaximumDurability { get; }
    }
}
