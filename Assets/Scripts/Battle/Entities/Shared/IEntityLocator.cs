using System;
using System.Collections.Generic;

namespace EmpireAtWar.Battle.Entities
{
    public interface IEntityLocator
    {
        event Action<IEntity> EntityAdded;

        event Action<IEntity> EntityRemoved;

        Dictionary<long, IEntity>.ValueCollection Entities { get; }

        void AddEntity(IEntity entity);

        void RemoveEntity(IEntity entity);

        IEntity GetEntity(long entityId);

        bool TryGetEntity(long entityId, out IEntity entity);
    }
}
