using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Composition;
using NUnit.Framework;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Economy")]
    public sealed class ProductionAccessTests
    {
        [Test]
        public void HostedAccess_UsesOnlyLivingHostBases()
        {
            EntityLocator entities = new EntityLocator();
            Base host = new Base(1, TestPlayers.Human);
            Base enemy = new Base(2, TestPlayers.Enemy);
            entities.AddEntity(enemy);
            HostedProductionAccess access = new HostedProductionAccess(TestPlayers.Human, new StationRegistry(entities),
                TestPlayers.CreateDuel());
            Assert.That(access.CanProduce, Is.False);
            entities.AddEntity(host);
            Assert.That(access.TryGetProductionBase(out IEntity found), Is.True);
            Assert.That(found, Is.SameAs(host));
            host.Health.Destroyed = true;
            Assert.That(access.CanProduce, Is.False);
            Base replacement = new Base(3, TestPlayers.Human);
            entities.AddEntity(replacement);
            Assert.That(access.CanProduce, Is.True);
            entities.RemoveEntity(replacement);
            Assert.That(access.CanProduce, Is.False);
        }

        [Test]
        public void SelfAccess_DoesNotBorrowHostileProduction()
        {
            EntityLocator entities = new EntityLocator();
            entities.AddEntity(new Base(1, TestPlayers.Human));
            SelfProductionAccess access = new SelfProductionAccess(TestPlayers.Enemy, new StationRegistry(entities),
                TestPlayers.CreateTeamGame());
            Assert.That(access.CanProduce, Is.False);
        }

        [Test]
        public void SelfAccess_BorrowsAlliedBaseOnlyAfterOwnBaseFalls()
        {
            EntityLocator entities = new EntityLocator();
            Base own = new Base(1, TestPlayers.Human);
            Base ally = new Base(2, TestPlayers.Ally);
            entities.AddEntity(ally);
            entities.AddEntity(own);
            SelfProductionAccess access = new SelfProductionAccess(TestPlayers.Human, new StationRegistry(entities),
                TestPlayers.CreateTeamGame());

            Assert.That(access.TryGetProductionBase(out IEntity found), Is.True);
            Assert.That(found, Is.SameAs(own));
            Assert.That(access.HasHostBase, Is.True);

            own.Health.Destroyed = true;
            Assert.That(access.TryGetProductionBase(out found), Is.True);
            Assert.That(found, Is.SameAs(ally));
            Assert.That(access.CanProduce, Is.True);
            Assert.That(access.HasHostBase, Is.False);

            ally.Health.Destroyed = true;
            Assert.That(access.CanProduce, Is.False);
        }

        [Test]
        public void StationOnlyAccess_SkipsPlatformsAndUsesOwnOrAlliedStations()
        {
            EntityLocator entities = new EntityLocator();
            Base ownPlatform = new Base(1, TestPlayers.Human);
            Base alliedPlatform = new Base(2, TestPlayers.Ally);
            entities.AddEntity(ownPlatform);
            entities.AddEntity(alliedPlatform);
            StationRegistry stations = new StationRegistry(entities);
            var roster = TestPlayers.CreateTeamGame();
            var access = new SelfProductionAccess(TestPlayers.Human, stations, roster, stationsOnly: true);
            var unrestricted = new SelfProductionAccess(TestPlayers.Human, stations, roster);

            Assert.That(access.CanProduce, Is.False);
            Assert.That(access.HasHostBase, Is.False);
            Assert.That(unrestricted.TryGetProductionBase(out IEntity found), Is.True);
            Assert.That(found, Is.SameAs(ownPlatform));

            Base alliedStation = new Base(3, TestPlayers.Ally, isStation: true);
            entities.AddEntity(alliedStation);
            Assert.That(access.TryGetProductionBase(out found), Is.True);
            Assert.That(found, Is.SameAs(alliedStation));
            Assert.That(access.HasHostBase, Is.False);

            Base ownStation = new Base(4, TestPlayers.Human, isStation: true);
            entities.AddEntity(ownStation);
            Assert.That(access.TryGetProductionBase(out found), Is.True);
            Assert.That(found, Is.SameAs(ownStation));
            Assert.That(access.HasHostBase, Is.True);

            ownStation.Health.Destroyed = true;
            alliedStation.Health.Destroyed = true;
            Assert.That(access.CanProduce, Is.False);
            Assert.That(unrestricted.CanProduce, Is.True);
        }

        [Test]
        public void HostedLevel_InitialSyncFailureUnsubscribesFromHost()
        {
            var host = new ProductionModel(null, null) { CurrentLevel = 5 };
            var ally = new EnemyFactionModel(null, null);
            var failure = new InvalidOperationException("Initial ally level update failed");
            ally.OnLevelUpgraded += _ => throw failure;
            Assert.That(Assert.Throws<InvalidOperationException>(() => new HostedFactionLevel(host, ally)),
                Is.SameAs(failure));

            host.CurrentLevel = 4;
            Assert.That(ally.CurrentLevel, Is.EqualTo(5));
        }

        [Test]
        public void HostedLevel_CopiesInitialLevelAndChangesUntilDisposed()
        {
            ProductionModel host = new ProductionModel(null, null) { CurrentLevel = 5 };
            EnemyFactionModel ally = new EnemyFactionModel(null, null);
            HostedFactionLevel binding = new HostedFactionLevel(host, ally);
            Assert.That(ally.CurrentLevel, Is.EqualTo(5));
            host.CurrentLevel = 4;
            Assert.That(ally.CurrentLevel, Is.EqualTo(4));
            binding.Dispose();
            host.CurrentLevel = 3;
            Assert.That(ally.CurrentLevel, Is.EqualTo(4));
        }

        private sealed class Base : IEntity
        {
            private readonly IProductionBaseFacade _production = new ProductionBaseFacade();
            private readonly IPlayerBaseFacade _station;
            public long Id { get; }
            public PlayerId Owner { get; }
            public Health Health { get; } = new Health();
            public IEntityStatus Status => Health;
            public Base(long id, PlayerId owner, bool isStation = false)
            {
                Id = id;
                Owner = owner;
                if (isStation) _station = new PlayerBaseFacade();
            }

            public bool TryGetFacade<T>(out T facade) where T : IEntityFacade
            { if (EmpireAtWar.Tests.Editor.TestHealthFacade.TryGet(Status, out facade)) return true;

                if (_production is T production)
                {
                    facade = production;
                    return true;
                }

                if (_station is T station)
                {
                    facade = station;
                    return true;
                }

                facade = default;
                return false;
            }

            public T GetFacade<T>() where T : IEntityFacade =>
                EmpireAtWar.Tests.Editor.TestHealthFacade.TryGet(Status, out T healthFacade) ? healthFacade :
                TryGetFacade(out T facade) ? facade : throw new InvalidOperationException(typeof(T).Name);
        }

        private sealed class Health : IHealthModelObserver
        {
            public bool Destroyed;
            public event Action OnDestroy { add { } remove { } }
            public event Action OnValueChanged { add { } remove { } }
            public ShipClass ShipClass => default;
            public IReadOnlyList<IReadOnlyHardPointModel> HardPointModels => Array.Empty<HardPointModel>();
            public float Hull => Destroyed ? 0 : 100;
            public float HullPercentage => Destroyed ? 0 : 1;
            public float Shields => 0;
            public float ShieldPercentage => 0;
            public bool IsDestroyed => Destroyed;
            public bool IsLostShieldGenerator => false;
            public bool HasUnits => !Destroyed;
            public bool HasLiveHardPoints => !Destroyed;
            public bool HasShields => false;
            public PlayerId Owner => TestPlayers.Human;
            public IHardPointTarget[] GetShipUnits(HardPointType type) => Array.Empty<IHardPointTarget>();
        }
    }
}
