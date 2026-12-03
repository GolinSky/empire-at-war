using System;

namespace EmpireAtWar.Battle.Entities
{
    public interface IPooledEntityEvents
    {
        event Action Respawned;
        event Action Despawned;
    }
}
