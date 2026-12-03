using System;
using EmpireAtWar.Battle.Entities;
using NUnit.Framework;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Core")]
    public sealed class EntityOwnershipLifecycleTests
    {
        [Test]
        public void PoolEvents_RestoreSameIdentityAndStopAfterFinalDisposal()
        {
            EntityLocator entities = new EntityLocator();
            PoolEvents pool = new PoolEvents();
            Entity entity = new Entity(null, entities, Array.Empty<IEntityFacade>(), TestPlayers.Human, 17,
                new IPooledEntityEvents[] { pool });

            entity.Initialize();
            Assert.That(entities.GetEntity(17), Is.SameAs(entity));
            pool.Despawn();
            Assert.That(entities.TryGetEntity(17, out _), Is.False);
            pool.Respawn();
            Assert.That(entities.GetEntity(17), Is.SameAs(entity));
            Assert.That(entity.Owner, Is.EqualTo(TestPlayers.Human));
            pool.Despawn();
            pool.Respawn();
            entity.LateDispose();
            pool.Despawn();
            pool.Respawn();
            Assert.That(entities.TryGetEntity(17, out _), Is.False);
        }

        private sealed class PoolEvents : IPooledEntityEvents
        {
            public event Action Respawned;
            public event Action Despawned;

            public void Respawn() => Respawned?.Invoke();
            public void Despawn() => Despawned?.Invoke();
        }
    }
}
