using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Abilities
{
    /// <summary>
    /// Authority: changes with every new order of the unit, even one of the same type, so an ability that moved the
    /// unit can tell when someone else ordered it since.
    /// </summary>
    public interface IOrderRevisionFacade : IEntityFacade
    {
        int OrderRevision { get; }
    }
}
