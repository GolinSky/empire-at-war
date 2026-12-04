using System.Collections.Generic;
using EmpireAtWar.Lifecycle;

namespace EmpireAtWar.Composition
{
    [LifecycleOrder(Dispose = LifecycleOrders.ENTITY_SCOPES_DISPOSE)]
    public sealed class EntityScopeOwnership : IOrderedDisposable
    {
        private readonly List<EntityScope> _scopes = new List<EntityScope>();

        public int Count => _scopes.Count;

        public void Register(EntityScope scope) => _scopes.Add(scope);

        public void Unregister(EntityScope scope) => _scopes.Remove(scope);

        public void Dispose()
        {
            EntityScope[] scopes = _scopes.ToArray();
            _scopes.Clear();
            var failures = new CleanupFailures();
            for (int index = scopes.Length - 1; index >= 0; index--)
                failures.DisposeScope(scopes[index]);
            failures.ThrowIfAny();
        }
    }
}
