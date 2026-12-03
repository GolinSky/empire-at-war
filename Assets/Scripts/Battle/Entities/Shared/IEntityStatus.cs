using System;

namespace EmpireAtWar.Battle.Entities
{
    /// <summary>The life state every entity exposes. Full health reads go through <c>IHealthObserverFacade</c>.</summary>
    public interface IEntityStatus
    {
        event Action OnDestroy;

        bool IsDestroyed { get; }
        bool HasUnits { get; }
        ShipClass ShipClass { get; }
    }
}
