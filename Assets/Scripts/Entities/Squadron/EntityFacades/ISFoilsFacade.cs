using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Components.Squadrons.Flight;

namespace EmpireAtWar.Entities.Squadrons.EntityFacades
{
    public interface ISFoilsFacade : IEntityFacade
    {
        SFoilsModel Model { get; }
    }
}
