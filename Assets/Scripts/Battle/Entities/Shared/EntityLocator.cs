using System;
using System.Collections.Generic;

namespace EmpireAtWar.Battle.Entities
{
    public class EntityLocator : IEntityLocator
    {
        private readonly Dictionary<long, IEntity> _entities = new Dictionary<long, IEntity>();

        public event Action<IEntity> EntityAdded;

        public event Action<IEntity> EntityRemoved;

        public Dictionary<long, IEntity>.ValueCollection Entities => _entities.Values;

        public void AddEntity(IEntity entity)
        {
            _entities.Add(entity.Id, entity);
            EntityAdded?.Invoke(entity);
        }

        public void RemoveEntity(IEntity entity)
        {
            if (_entities.Remove(entity.Id))
            {
                EntityRemoved?.Invoke(entity);
            }
        }

        public IEntity GetEntity(long entityId)
        {
            if (_entities.ContainsKey(entityId))
            {
                return _entities[entityId];
            }
            throw new Exception("Not entity found with id: " + entityId);
        }

        public bool TryGetEntity(long entityId, out IEntity entity)
        {
            return _entities.TryGetValue(entityId, out entity);
        }
    }
}
