using System;
using System.Collections.Generic;
using System.Reflection;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>
    /// P6 pathfinder (user 2026-12-05): a free fighter or interceptor wing goes ahead to a far task; without one the
    /// cheapest corvette does; a lost pathfinder is replaced.
    /// </summary>
    [Category("EnemyAi")]
    public sealed class EnemyPathfinderTests
    {
        private const string SHARED_DATA = "Assets/Settings/Data/Factions/Shared/";
        private static readonly Vector3 TASK = new Vector3(0f, 0f, 4000f);
        private static readonly Vector3 STAGING = new Vector3(0f, 0f, 3200f);

        [Test]
        public void SpareGroupWing_IsThePathfinderAndALostOneIsReplaced()
        {
            using var wings = new WingSetup(6);
            EnemySquadronCommander commander = wings.Commander;

            Assert.That(commander.SetPathfinderTask(TASK), Is.True);
            ISquadronFacade first = commander.Assignments.PathfinderWing;
            Assert.That(first, Is.Not.Null);
            Assert.That(commander.Assignments.CenterGroup.Members, Has.No.Member(first),
                "The pathfinder leaves group A.");

            ((Wing)first).Kill();
            Assert.That(commander.Assignments.PathfinderWing, Is.Null);
            Assert.That(commander.SetPathfinderTask(TASK), Is.True);
            Assert.That(commander.Assignments.PathfinderWing, Is.Not.Null.And.Not.SameAs(first));

            commander.SetPathfinderTask(null);
            Assert.That(commander.Assignments.PathfinderWing, Is.Null, "No far task: the pathfinder is released.");
        }

        [Test]
        public void NoSpareGroupWing_LeavesThePathfinderToTheCorvette()
        {
            using var wings = new WingSetup(4);

            Assert.That(wings.Commander.SetPathfinderTask(TASK), Is.False);
            Assert.That(wings.Commander.Assignments.PathfinderWing, Is.Null);
            Assert.That(wings.Commander.Assignments.CenterGroup.Members.Count, Is.EqualTo(4));
        }

        [Test]
        public void NoFreeWing_TheCheapestCorvetteHoldsTheStagingPointAndALostOneIsReplaced()
        {
            var faction = CreateFaction(out ShipType cheapType, out ShipType dearType);
            var locator = new EntityLocator();
            var dear = AddShip(locator, 1, dearType, ShipClass.Corvette);
            var cheap = AddShip(locator, 2, cheapType, ShipClass.Corvette);
            var capital = AddShip(locator, 3, cheapType, ShipClass.Capital);
            var ships = new List<IShipEntity> { dear.Ship, cheap.Ship, capital.Ship };
            var wingSide = new WingSide { Staging = STAGING };
            var orders = new MoveRecorder();
            var controller = CreateController(faction, locator, orders, wingSide);

            Assert.That(controller.SelectPathfinder(ships, TASK), Is.SameAs(cheap.Ship));
            Assert.That(wingSide.Task, Is.EqualTo(TASK));
            Assert.That(orders.Moves, Is.EqualTo(new[] { (cheap.Entity.Id, STAGING) }));
            Assert.That(controller.SelectPathfinder(ships, TASK), Is.SameAs(cheap.Ship));
            Assert.That(orders.Moves.Count, Is.EqualTo(1), "A held point is not ordered again.");

            cheap.Entity.IsDestroyed = true;
            ships.Remove(cheap.Ship);
            Assert.That(controller.SelectPathfinder(ships, TASK), Is.SameAs(dear.Ship));
            Assert.That(wingSide.Releases, Is.EqualTo(new[] { EnemyWingPatrol.PATHFINDER_LOST }));
            Assert.That(orders.Moves[orders.Moves.Count - 1], Is.EqualTo((dear.Entity.Id, STAGING)));
        }

        [Test]
        public void FreeWingOrNoRally_TakesNoCorvette()
        {
            var faction = CreateFaction(out ShipType cheapType, out _);
            var locator = new EntityLocator();
            var ships = new List<IShipEntity>
            {
                AddShip(locator, 1, cheapType, ShipClass.Corvette).Ship,
                AddShip(locator, 2, cheapType, ShipClass.Corvette).Ship
            };
            var wingSide = new WingSide { Staging = STAGING, WingServes = true };
            var orders = new MoveRecorder();
            var controller = CreateController(faction, locator, orders, wingSide);

            Assert.That(controller.SelectPathfinder(ships, TASK), Is.Null);
            wingSide.WingServes = false;
            Assert.That(controller.SelectPathfinder(ships, null), Is.Null);
            Assert.That(wingSide.Task, Is.Null);
            Assert.That(orders.Moves, Is.Empty);
        }

        private static EnemyPatrolShipController CreateController(EnemyFactionModel faction, EntityLocator locator,
            MoveRecorder orders, WingSide wingSide) =>
            new EnemyPatrolShipController(null, null, faction, locator, orders,
                TestPlayers.CreateDuel().Get(TestPlayers.Enemy), wingSide, NoForwardSpawnAnchors.Instance);

        /// <summary>Two shipped ship types with different prices, read from the faction data (no tuned value pinned).</summary>
        private static EnemyFactionModel CreateFaction(out ShipType cheap, out ShipType dear)
        {
            var catalog = AssetDatabase.LoadAssetAtPath<FactionCatalog>(SHARED_DATA + "FactionCatalog.asset");
            var roster = new FactionRoster(catalog.Get(FactionType.Empire),
                AssetDatabase.LoadAssetAtPath<MiningFacilityCatalog>(SHARED_DATA + "MiningFacilityCatalog.asset"),
                AssetDatabase.LoadAssetAtPath<DefendPlatformCatalog>(SHARED_DATA + "DefendPlatformCatalog.asset"),
                AssetDatabase.LoadAssetAtPath<SuperWeaponCatalog>(SHARED_DATA + "SuperWeaponCatalog.asset"),
                new BattleRules(100), null, null);
            var faction = new EnemyFactionModel(null, roster);
            cheap = default;
            dear = default;
            bool hasFirst = false;
            foreach (KeyValuePair<ShipType, FactionData> pair in faction.ShipFactionData)
            {
                if (!hasFirst)
                {
                    cheap = pair.Key;
                    hasFirst = true;
                    continue;
                }
                float first = faction.ShipFactionData[cheap].Price;
                if (pair.Value.Price == first)
                {
                    continue;
                }

                dear = pair.Value.Price > first ? pair.Key : cheap;
                cheap = pair.Value.Price > first ? cheap : pair.Key;
                return faction;
            }
            Assert.Fail("The faction needs two ship types with different prices.");
            return faction;
        }

        private static (ShipEntity Entity, Ship Ship) AddShip(EntityLocator locator, long id, ShipType type,
            ShipClass shipClass)
        {
            var entity = new ShipEntity(id, type, shipClass);
            locator.AddEntity(entity);
            return (entity, new Ship(id));
        }

        private sealed class WingSetup : IDisposable
        {
            public EnemySquadronCommander Commander { get; }

            public WingSetup(int groupWings)
            {
                PlayerRoster roster = TestPlayers.CreateDuel();
                var locator = new EntityLocator();
                var catalog = new UnitCombatProfileCatalog(null, null, null, null);
                var profiles = (Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                    .GetField("_profiles", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(catalog);
                profiles.Add(UnitTypeId.Squadron(SquadronType.Vulture), new UnitCombatProfile(ShipClass.Fighter, 1f, 0f,
                    Array.Empty<float>(), Array.Empty<float>(), Array.Empty<float>(), Array.Empty<UnitCombatProfile>()));
                var battleState = new ReplayNotifier<BattleState>(BattleState.Running);
                Commander = new EnemySquadronCommander(Array.Empty<IEnemyCaptureObjectiveSource>(), null, locator,
                    roster, null, catalog, null, new TeamIntelRegistry(), roster.Get(TestPlayers.Enemy), null, null,
                    battleState, new AiWorldSnapshot(locator), new EnemyAiScheduler(battleState), null,
                    UnlimitedFocusFireSlots.Instance);
                for (int i = 1; i <= groupWings; i++)
                {
                    var wing = new Wing(i);
                    locator.AddEntity(wing);
                    Commander.Track(wing, SquadronType.Vulture);
                    Commander.Assignments.CenterGroup.Members.Add(wing);
                }
            }

            public void Dispose() => Commander.LateDispose();
        }

        private sealed class Wing : IEntity, IEntityStatus, ISquadronFacade, IUnitTypeFacade
        {
            public event Action OnDestroy { add { } remove { } }
            public event Action Released;
            public long Id { get; }
            public long EntityId => Id;
            public IEntityStatus Status => this;
            public PlayerId Owner => TestPlayers.Enemy;
            public bool IsDestroyed { get; private set; }
            public bool HasUnits => true;
            public ShipClass ShipClass => ShipClass.Fighter;
            public UnitTypeId UnitTypeId => UnitTypeId.Squadron(SquadronType.Vulture);
            public Vector3 WorldPosition => Vector3.zero;
            public bool IsEngaging => false;
            public float IdleLeashRadius => 0f;

            public Wing(long id) => Id = id;

            public void Kill()
            {
                IsDestroyed = true;
                Released?.Invoke();
            }

            public void Guard(IEntity friendly, Vector3 offset) { }
            public void AttackMoveTo(Vector3 worldPosition) { }
            public void Hunt() { }

            public TFacade GetFacade<TFacade>() where TFacade : IEntityFacade => (TFacade)(object)this;

            public bool TryGetFacade<TFacade>(out TFacade facade) where TFacade : IEntityFacade
            {
                if (this is TFacade found)
                {
                    facade = found;
                    return true;
                }
                facade = default;
                return false;
            }
        }

        private sealed class ShipEntity : IEntity, IEntityStatus, IUnitTypeFacade
        {
            public event Action OnDestroy { add { } remove { } }
            public long Id { get; }
            public IEntityStatus Status => this;
            public PlayerId Owner => TestPlayers.Enemy;
            public bool IsDestroyed { get; set; }
            public bool HasUnits => true;
            public ShipClass ShipClass { get; }
            public UnitTypeId UnitTypeId { get; }

            public ShipEntity(long id, ShipType type, ShipClass shipClass)
            {
                Id = id;
                UnitTypeId = UnitTypeId.Ship(type);
                ShipClass = shipClass;
            }

            public TFacade GetFacade<TFacade>() where TFacade : IEntityFacade => (TFacade)(object)this;

            public bool TryGetFacade<TFacade>(out TFacade facade) where TFacade : IEntityFacade
            {
                if (this is TFacade found)
                {
                    facade = found;
                    return true;
                }
                facade = default;
                return false;
            }
        }

        private sealed class Ship : IShipEntity
        {
            public PlayerId Owner => TestPlayers.Enemy;
            public Vector3 WorldPosition => Vector3.zero;
            public float NavigationRadius => 5f;
            public float NavigationSpeed => 1f;
            public long EntityId { get; }
            public UnitOrderType CurrentOrder => UnitOrderType.None;

            public Ship(long id) => EntityId = id;
        }

        /// <summary>The wing side of the pathfinder (<see cref="EnemySquadronCommander"/>) needs patrol safety and navigation to pick a staging point; this stand-in hands one out.</summary>
        private sealed class WingSide : IEnemySquadronCommander
        {
            public bool WingServes { get; set; }
            public Vector3 Staging { get; set; }
            public Vector3? Task { get; private set; }
            public List<string> Releases { get; } = new List<string>();
            public bool NeedsPatrolWing => false;

            public bool SetPathfinderTask(Vector3? task)
            {
                Task = task;
                return task.HasValue && WingServes;
            }

            public bool TryUsePathfinderShip(IShipEntity ship, out Vector3 staging)
            {
                staging = Staging;
                return true;
            }

            public void ReleasePathfinderShip(string reason) => Releases.Add(reason);

            public bool TryGetPathfinder(out Vector3 position, out Vector3 task)
            {
                position = default;
                task = default;
                return false;
            }

            public void SetStationDefense(Vector3? position) { }
            public void SetZoneScoutTarget(Vector3? target) { }
            public void Command(ISquadronFacade squadron, SquadronType squadronType) { }
            public void SetOuterWingCount(int count) { }
            public void SetWingPatrol(bool enabled) { }

            public bool TryGetSpawnBeacon(out Vector3 position)
            {
                position = default;
                return false;
            }
        }

        private sealed class MoveRecorder : IUnitOrderService
        {
            public event Action<UnitOrder> OrderIssued { add { } remove { } }

            public List<(long Id, Vector3 Point)> Moves { get; } = new List<(long, Vector3)>();

            public void IssueMove(IReadOnlyList<IEntity> receivers, Vector3 point, MovePace pace = MovePace.Formation)
            {
                foreach (IEntity receiver in receivers)
                {
                    Moves.Add((receiver.Id, point));
                }
            }

            public void IssueMove(IReadOnlyList<IEntity> receivers, IReadOnlyList<Vector3> destinations) =>
                throw new NotSupportedException();
            public void IssueAttack(IReadOnlyList<IEntity> receivers, IEntity target, MovePace pace = MovePace.Formation) =>
                throw new NotSupportedException();
            public void IssueAttack(IReadOnlyList<IEntity> receivers, IEntity target, IReadOnlyList<Vector3> offsets) =>
                throw new NotSupportedException();
            public void IssueHardPointAttack(IReadOnlyList<IEntity> receivers, IEntity target, int hardPointId,
                MovePace pace = MovePace.Formation) => throw new NotSupportedException();
            public void IssueAttackMove(IReadOnlyList<IEntity> receivers, Vector3 point, MovePace pace = MovePace.Formation) =>
                throw new NotSupportedException();
            public void IssueAttackMove(IReadOnlyList<IEntity> receivers, IReadOnlyList<Vector3> destinations) =>
                throw new NotSupportedException();
            public void IssueStop(IReadOnlyList<IEntity> receivers) => throw new NotSupportedException();
            public void IssueGuard(IReadOnlyList<IEntity> receivers, IEntity friendly) => throw new NotSupportedException();
            public void IssueGuard(IReadOnlyList<IEntity> receivers, IEntity friendly, IReadOnlyList<Vector3> offsets) =>
                throw new NotSupportedException();
            public void IssueWaypointMove(IReadOnlyList<IEntity> receivers, IReadOnlyList<Vector3> waypoints) =>
                throw new NotSupportedException();
            public void IssueHunt(IReadOnlyList<IEntity> receivers) => throw new NotSupportedException();
            public void IssueRetreat(IReadOnlyList<IEntity> receivers) => throw new NotSupportedException();
            public void IssueRetreat(IReadOnlyList<IEntity> receivers, Vector3 point) => throw new NotSupportedException();
        }
    }
}
