using EmpireAtWar.Battle.Entities;
namespace EmpireAtWar.Battle.Navigation
{
    public interface IShipArrivalFacade : IEntityFacade
    {
        bool IsArriving { get; }
    }
}
