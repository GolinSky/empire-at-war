using System;

namespace EmpireAtWar.Entities.BaseEntity.EntityFacades
{
    public interface IDamageObserverFacade : IEntityFacade
    {
        event Action Damaged;
    }
}
