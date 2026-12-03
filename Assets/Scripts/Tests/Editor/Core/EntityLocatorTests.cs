using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Players;
using NUnit.Framework;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Core")]
    public sealed class EntityLocatorTests
    {
        [Test]
        public void Entities_EnumeratesLiveContentsWithoutAllocatingThroughLocatorInterface()
        {
            IEntityLocator locator = new EntityLocator();
            var first = new FakeEntity(1);
            var second = new FakeEntity(2);
            locator.AddEntity(first);
            locator.AddEntity(second);
            foreach (IEntity entity in locator.Entities) _ = entity.Id;

            long total = 0;
            GcAllocationAssert.DoesNotAllocate(() =>
            {
                total = 0;
                for (int iteration = 0; iteration < 100; iteration++)
                    foreach (IEntity entity in locator.Entities) total += entity.Id;
            });

            Assert.That(total, Is.EqualTo(300));
            locator.RemoveEntity(first);
            Assert.That(locator.Entities, Is.EquivalentTo(new[] { second }));
        }

        private sealed class FakeEntity : IEntity
        {
            public long Id { get; }
            public IEntityStatus Status => null;
            public PlayerId Owner => TestPlayers.Human;

            public FakeEntity(long id)
            {
                Id = id;
            }

            public TCommand GetFacade<TCommand>() where TCommand : IEntityFacade
            { if (EmpireAtWar.Tests.Editor.TestHealthFacade.TryGet(Status, out TCommand healthFacade)) return healthFacade;
 TryGetFacade(out TCommand facade); return facade; }

            public bool TryGetFacade<TCommand>(out TCommand entityCommand)
                where TCommand : IEntityFacade
            { if (EmpireAtWar.Tests.Editor.TestHealthFacade.TryGet(Status, out entityCommand)) return true;

                entityCommand = default;
                return false;
            }
        }
    }
}
