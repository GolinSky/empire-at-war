using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Health
{
    /// <summary>Full health reads (hull, shields, hardpoints). Hot readers resolve it once per target and cache it.</summary>
    public interface IHealthObserverFacade : IEntityFacade
    {
        IHealthModelObserver Health { get; }
    }
}
