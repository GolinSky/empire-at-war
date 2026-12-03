using EmpireAtWar.Battle.Entities;
namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// Radius around the entity that ship navigation keeps other hulls out of.
    /// </summary>
    public interface INavigationFootprintFacade : IEntityFacade
    {
        float NavigationRadius { get; }
    }
}
