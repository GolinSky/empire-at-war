using EmpireAtWar.Battle.Entities;
using System;

namespace EmpireAtWar.Battle.Health
{
    public interface IDamageObserverFacade : IEntityFacade
    {
        event Action Damaged;
    }
}
