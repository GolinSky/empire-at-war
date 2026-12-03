using System;

namespace EmpireAtWar.Battle.Entities
{
    public interface IDamageObserverFacade : IEntityFacade
    {
        event Action Damaged;
    }
}
