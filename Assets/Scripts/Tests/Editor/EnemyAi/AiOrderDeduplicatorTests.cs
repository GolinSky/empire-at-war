using EmpireAtWar.Battle.Combat;
using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>Round 5, E9: an AI order is sent again only for a new target or a destination moved over 50.</summary>
    [Category("EnemyAi")]
    public sealed class AiOrderDeduplicatorTests
    {
        [Test]
        public void SamePoint_IsNotSentAgainWhileTheOrderRuns()
        {
            var orders = new RecordingOrders();
            float now = 0f;
            var filter = new AiOrderDeduplicator(orders, () => now);
            var ship = new OrderedEntity(UnitOrderType.AttackMove);

            filter.IssueAttackMove(new IEntity[] { ship }, new Vector3(100f, 0f, 0f));
            filter.IssueAttackMove(new IEntity[] { ship }, new Vector3(100f + 0.8f * AiOrderDeduplicator.SAME_POINT_DISTANCE, 0f, 0f));

            Assert.That(orders.Issued, Is.EqualTo(new[] { "AttackMove:1" }));

            now = AiOrderDeduplicator.REPOINT_SECONDS;
            filter.IssueAttackMove(new IEntity[] { ship }, new Vector3(100f + 2f * AiOrderDeduplicator.SAME_POINT_DISTANCE, 0f, 0f));
            Assert.That(orders.Issued, Is.EqualTo(new[] { "AttackMove:1", "AttackMove:1" }));
        }

        // Battle 20261206_181755: a moving defense line re-pointed running attack-moves every 0.5–1.5 s.
        [Test]
        public void RunningMove_NewPointWaitsForTheRepointTime()
        {
            var orders = new RecordingOrders();
            float now = 0f;
            var filter = new AiOrderDeduplicator(orders, () => now);
            var ship = new OrderedEntity(UnitOrderType.AttackMove);
            var far = new Vector3(1000f, 0f, 0f);

            filter.IssueAttackMove(new IEntity[] { ship }, Vector3.zero);
            now = AiOrderDeduplicator.REPOINT_SECONDS * 0.5f;
            filter.IssueAttackMove(new IEntity[] { ship }, far);
            Assert.That(orders.Issued, Is.EqualTo(new[] { "AttackMove:1" }));

            now = AiOrderDeduplicator.REPOINT_SECONDS;
            filter.IssueAttackMove(new IEntity[] { ship }, far);
            Assert.That(orders.Issued, Is.EqualTo(new[] { "AttackMove:1", "AttackMove:1" }));
        }

        [Test]
        public void Attack_IsSentAgainOnlyForANewTarget()
        {
            var orders = new RecordingOrders();
            var filter = new AiOrderDeduplicator(orders);
            var ship = new OrderedEntity(UnitOrderType.Attack);
            var first = new OrderedEntity(UnitOrderType.None);
            var second = new OrderedEntity(UnitOrderType.None);

            filter.IssueAttack(new IEntity[] { ship }, first);
            filter.IssueAttack(new IEntity[] { ship }, first);
            filter.IssueAttack(new IEntity[] { ship }, second);

            Assert.That(orders.Issued, Is.EqualTo(new[] { "Attack:1", "Attack:1" }));
        }

        // Hit-and-run: a pull-back clears the order memory, so the next strike on the same target passes.
        [Test]
        public void Attack_OnTheSameTargetPassesAgainAfterARetreat()
        {
            var orders = new RecordingOrders();
            var filter = new AiOrderDeduplicator(orders);
            var target = new OrderedEntity(UnitOrderType.None);
            var ship = new OrderedEntity(UnitOrderType.Attack) { AttackTarget = target };

            filter.IssueAttack(new IEntity[] { ship }, target);
            filter.IssueAttack(new IEntity[] { ship }, target);
            filter.IssueRetreat(new IEntity[] { ship }, new Vector3(500f, 0f, 0f));
            filter.IssueAttack(new IEntity[] { ship }, target);

            Assert.That(orders.Issued, Is.EqualTo(new[] { "Attack:1", "Retreat:1", "Attack:1" }));
        }

        // X5: another issuer re-targeted the ship; the same attack is not a repeat.
        [Test]
        public void Attack_IsSentAgainWhenTheShipNowAttacksAnotherTarget()
        {
            var orders = new RecordingOrders();
            var filter = new AiOrderDeduplicator(orders);
            var target = new OrderedEntity(UnitOrderType.None);
            var other = new OrderedEntity(UnitOrderType.None);
            var ship = new OrderedEntity(UnitOrderType.Attack) { AttackTarget = target };

            filter.IssueAttack(new IEntity[] { ship }, target);
            filter.IssueAttack(new IEntity[] { ship }, target);
            ship.AttackTarget = other;
            filter.IssueAttack(new IEntity[] { ship }, target);

            Assert.That(orders.Issued, Is.EqualTo(new[] { "Attack:1", "Attack:1" }));
        }

        // X6: an attack with formation offsets is filtered like any attack and passes again for a moved slot.
        [Test]
        public void OffsetAttack_EndedOnTheSameTargetWaits_ANewSlotPasses()
        {
            var orders = new RecordingOrders();
            var filter = new AiOrderDeduplicator(orders);
            var stopped = new OrderedEntity(UnitOrderType.None);
            var target = new OrderedEntity(UnitOrderType.None);
            var slot = new[] { Vector3.zero };
            var movedSlot = new[] { new Vector3(2f * AiOrderDeduplicator.SAME_POINT_DISTANCE, 0f, 0f) };

            filter.IssueAttack(new IEntity[] { stopped }, target, slot);
            filter.IssueAttack(new IEntity[] { stopped }, target, slot);
            filter.IssueAttack(new IEntity[] { stopped }, target, movedSlot);

            Assert.That(orders.Issued, Is.EqualTo(new[] { "Attack:1", "Attack:1" }));
        }

        // X5: a ship that left the group keeps no memory; back in the group, the same order reaches it.
        [Test]
        public void RetainOnly_ForgetsShipsOutsideTheGroup()
        {
            var orders = new RecordingOrders();
            var filter = new AiOrderDeduplicator(orders);
            var kept = new OrderedEntity(UnitOrderType.AttackMove);
            var left = new OrderedEntity(UnitOrderType.AttackMove);

            filter.IssueAttackMove(new IEntity[] { kept, left }, Vector3.zero);
            filter.RetainOnly(new IEntity[] { kept });
            filter.IssueAttackMove(new IEntity[] { kept, left }, Vector3.zero);

            Assert.That(orders.Issued, Is.EqualTo(new[] { "AttackMove:2", "AttackMove:1" }));
            Assert.That(orders.Receivers[1], Is.EqualTo(new IEntity[] { left }));
        }

        [Test]
        public void EndedMove_IsRepairedAtOnceButEndedAttackOnTheSameTargetWaits()
        {
            var orders = new RecordingOrders();
            var filter = new AiOrderDeduplicator(orders);
            var stopped = new OrderedEntity(UnitOrderType.None);
            var target = new OrderedEntity(UnitOrderType.None);

            filter.IssueAttackMove(new IEntity[] { stopped }, Vector3.zero);
            filter.IssueAttackMove(new IEntity[] { stopped }, Vector3.zero);
            filter.IssueAttack(new IEntity[] { stopped }, target);
            filter.IssueAttack(new IEntity[] { stopped }, target);

            Assert.That(orders.Issued, Is.EqualTo(new[] { "AttackMove:1", "AttackMove:1", "Attack:1" }));
        }

        [Test]
        public void OnlyNewReceivers_GetARepeatedOrder()
        {
            var orders = new RecordingOrders();
            var filter = new AiOrderDeduplicator(orders);
            var sent = new OrderedEntity(UnitOrderType.Move);
            var fresh = new OrderedEntity(UnitOrderType.None);

            filter.IssueMove(new IEntity[] { sent }, Vector3.one);
            filter.IssueMove(new IEntity[] { sent, fresh }, Vector3.one);

            Assert.That(orders.Issued, Is.EqualTo(new[] { "Move:1", "Move:1" }));
            Assert.That(orders.Receivers[1], Is.EqualTo(new IEntity[] { fresh }));
        }

        [Test]
        public void AnotherOrder_ResetsTheMemory()
        {
            var orders = new RecordingOrders();
            float now = 0f;
            var filter = new AiOrderDeduplicator(orders, () => now);
            var ship = new OrderedEntity(UnitOrderType.AttackMove);

            filter.IssueAttackMove(new IEntity[] { ship }, Vector3.zero);
            now = AiOrderDeduplicator.ORDER_DWELL_SECONDS;
            filter.IssueStop(new IEntity[] { ship });
            filter.IssueAttackMove(new IEntity[] { ship }, Vector3.zero);

            Assert.That(orders.Issued, Is.EqualTo(new[] { "AttackMove:1", "Stop:1", "AttackMove:1" }));
        }

        // 2026-11-29 F1: a ship held by its own gravity well refuses moves; the filter does not send them.
        [Test]
        public void AnchoredShip_GetsNoMoveTypeOrdersButStillAttacks()
        {
            var orders = new RecordingOrders();
            var filter = new AiOrderDeduplicator(orders);
            var anchored = new OrderedEntity(UnitOrderType.None);
            anchored.Modifiers.AddMovementAnchor();
            var free = new OrderedEntity(UnitOrderType.None);
            var target = new OrderedEntity(UnitOrderType.None);
            IEntity[] both = { anchored, free };

            filter.IssueAttackMove(both, Vector3.zero);
            filter.IssueMove(both, new[] { Vector3.zero, Vector3.zero });
            filter.IssueGuard(both, target);
            filter.IssueHunt(new IEntity[] { anchored });
            filter.IssueAttack(both, target);

            Assert.That(orders.Issued, Is.EqualTo(new[] { "AttackMove:1", "Move:1", "Guard:1", "Attack:2" }));
            Assert.That(orders.Receivers[0], Is.EqualTo(new IEntity[] { free }));
        }

        // 2026-11-29 F7: a far-off running move keeps its point for a shift small against the way still to go.
        [Test]
        public void RunningMove_SmallShiftAgainstTheRemainingWayIsNotSent()
        {
            var view = new GameObject("Ordered ship");
            try
            {
                var orders = new RecordingOrders();
                float now = 0f;
                var filter = new AiOrderDeduplicator(orders, () => now);
                var ship = new PlacedEntity(UnitOrderType.AttackMove, view.transform);
                const float remaining = 1000f;
                float small = remaining * AiOrderDeduplicator.RUNNING_POINT_SHARE * 0.5f;
                float large = remaining * AiOrderDeduplicator.RUNNING_POINT_SHARE * 2f;
                Assert.That(small, Is.GreaterThan(AiOrderDeduplicator.SAME_POINT_DISTANCE));

                filter.IssueAttackMove(new IEntity[] { ship }, new Vector3(remaining, 0f, 0f));
                now = AiOrderDeduplicator.REPOINT_SECONDS;
                filter.IssueAttackMove(new IEntity[] { ship }, new Vector3(remaining, 0f, small));
                Assert.That(orders.Issued, Is.EqualTo(new[] { "AttackMove:1" }));

                filter.IssueAttackMove(new IEntity[] { ship }, new Vector3(remaining, 0f, large));
                Assert.That(orders.Issued, Is.EqualTo(new[] { "AttackMove:1", "AttackMove:1" }));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(view);
            }
        }

        // 2026-11-30 turn-back fix F4: a ship with an enemy in held reach keeps its order unless sent toward the fight.
        [Test]
        public void FightingShip_KeepsItsOrderUnlessTheNewPointLiesTowardTheFight()
        {
            var orders = new RecordingOrders();
            var filter = new AiOrderDeduplicator(orders);
            var ship = new FightingEntity { NearestEnemy = new Vector3(0f, 0f, 500f) };
            IEntity[] receivers = { ship };

            filter.IssueAttackMove(receivers, new Vector3(0f, 0f, -800f));
            filter.IssueMove(receivers, new Vector3(600f, 0f, -100f));
            filter.IssueGuard(receivers, new FightingEntity());
            filter.IssueHunt(receivers);
            Assert.That(orders.Issued, Is.Empty, "Orders away from the fight, or without a point, are kept out.");
            Assert.That(ship.Kept, Is.EqualTo(new[]
                { UnitOrderType.AttackMove, UnitOrderType.Move, UnitOrderType.Guard, UnitOrderType.Hunt }));

            filter.IssueAttackMove(receivers, new Vector3(300f, 0f, 200f));
            filter.IssueRetreat(receivers);
            Assert.That(orders.Issued, Is.EqualTo(new[] { "AttackMove:1", "Retreat:1" }));
        }

        [Test]
        public void FightingShip_AttackPassesOnlyOnATargetInReach()
        {
            var orders = new RecordingOrders();
            var filter = new AiOrderDeduplicator(orders);
            var inReach = new OrderedEntity(UnitOrderType.None);
            var elsewhere = new OrderedEntity(UnitOrderType.None);
            var ship = new FightingEntity { NearestEnemy = new Vector3(0f, 0f, 500f), InReach = inReach };

            filter.IssueAttack(new IEntity[] { ship }, elsewhere);
            filter.IssueAttack(new IEntity[] { ship }, inReach);

            Assert.That(orders.Issued, Is.EqualTo(new[] { "Attack:1" }));
            Assert.That(ship.Kept, Is.EqualTo(new[] { UnitOrderType.Attack }), "No position: an attack elsewhere waits.");
        }

        [Test]
        public void ShipWithNoEnemyInReach_GetsEveryOrder()
        {
            var orders = new RecordingOrders();
            var filter = new AiOrderDeduplicator(orders);
            var ship = new FightingEntity();

            filter.IssueAttackMove(new IEntity[] { ship }, new Vector3(0f, 0f, -800f));
            filter.IssueHunt(new IEntity[] { ship });

            Assert.That(orders.Issued, Is.EqualTo(new[] { "AttackMove:1", "Hunt:1" }));
        }

        // 2026-11-30 turn-back fix S1: strike/overflow and hold/guard flips wait out the order dwell.
        [Test]
        public void RunningOrder_AnotherOrderTypeWaitsOutTheDwell()
        {
            var orders = new RecordingOrders();
            float now = 0f;
            var filter = new AiOrderDeduplicator(orders, () => now);
            var target = new OrderedEntity(UnitOrderType.None);
            var ship = new OrderedEntity(UnitOrderType.Attack) { AttackTarget = target };
            IEntity[] receivers = { ship };

            filter.IssueAttack(receivers, target);
            now = AiOrderDeduplicator.ORDER_DWELL_SECONDS * 0.5f;
            filter.IssueAttackMove(receivers, new Vector3(500f, 0f, 0f));
            filter.IssueGuard(receivers, new OrderedEntity(UnitOrderType.None));
            filter.IssueStop(receivers);
            Assert.That(orders.Issued, Is.EqualTo(new[] { "Attack:1" }));

            now = AiOrderDeduplicator.ORDER_DWELL_SECONDS;
            filter.IssueAttackMove(receivers, new Vector3(500f, 0f, 0f));
            Assert.That(orders.Issued, Is.EqualTo(new[] { "Attack:1", "AttackMove:1" }));
        }

        [Test]
        public void RunningAttack_AnotherTargetWaitsOutTheDwell()
        {
            var orders = new RecordingOrders();
            float now = 0f;
            var filter = new AiOrderDeduplicator(orders, () => now);
            var first = new OrderedEntity(UnitOrderType.None);
            var second = new OrderedEntity(UnitOrderType.None);
            var ship = new OrderedEntity(UnitOrderType.Attack) { AttackTarget = first };
            IEntity[] receivers = { ship };

            filter.IssueAttack(receivers, first);
            filter.IssueAttack(receivers, second);
            Assert.That(orders.Issued, Is.EqualTo(new[] { "Attack:1" }));

            now = AiOrderDeduplicator.ORDER_DWELL_SECONDS;
            filter.IssueAttack(receivers, second);
            Assert.That(orders.Issued, Is.EqualTo(new[] { "Attack:1", "Attack:1" }));
        }

        [Test]
        public void Dwell_EndsAtOnceWhenTheOrderEndsOrTheTargetIsLost()
        {
            var orders = new RecordingOrders();
            var filter = new AiOrderDeduplicator(orders, () => 0f);
            var ended = new OrderedEntity(UnitOrderType.AttackMove);
            var destroyedTarget = new OrderedEntity(UnitOrderType.None);
            var killer = new OrderedEntity(UnitOrderType.Attack) { AttackTarget = destroyedTarget };
            var cloakedTarget = new OrderedEntity(UnitOrderType.None);
            var hunter = new OrderedEntity(UnitOrderType.Attack) { AttackTarget = cloakedTarget };

            filter.IssueAttackMove(new IEntity[] { ended }, Vector3.zero);
            filter.IssueAttack(new IEntity[] { killer }, destroyedTarget);
            filter.IssueAttack(new IEntity[] { hunter }, cloakedTarget);
            ended.CurrentOrder = UnitOrderType.None;
            destroyedTarget.Health.IsDestroyed = true;
            cloakedTarget.Modifiers.SetCloaked(true);

            filter.IssueGuard(new IEntity[] { ended }, new OrderedEntity(UnitOrderType.None));
            filter.IssueAttackMove(new IEntity[] { killer }, Vector3.zero);
            filter.IssueAttack(new IEntity[] { hunter }, new OrderedEntity(UnitOrderType.None));

            Assert.That(orders.Issued, Is.EqualTo(new[]
                { "AttackMove:1", "Attack:1", "Attack:1", "Guard:1", "AttackMove:1", "Attack:1" }));
        }

        [Test]
        public void Dwell_RetreatAndAnAttackOnAnEnemyInReachPassAtOnce()
        {
            var orders = new RecordingOrders();
            var filter = new AiOrderDeduplicator(orders, () => 0f);
            var inReach = new OrderedEntity(UnitOrderType.None);
            var elsewhere = new OrderedEntity(UnitOrderType.None);
            var ship = new FightingEntity { CurrentOrder = UnitOrderType.AttackMove, InReach = inReach };
            IEntity[] receivers = { ship };

            filter.IssueAttackMove(receivers, Vector3.zero);
            filter.IssueAttack(receivers, elsewhere);
            filter.IssueAttack(receivers, inReach);
            filter.IssueRetreat(receivers);

            Assert.That(orders.Issued, Is.EqualTo(new[] { "AttackMove:1", "Attack:1", "Retreat:1" }));
            Assert.That(ship.Kept, Is.EqualTo(new[] { UnitOrderType.Attack }));
            Assert.That(ship.KeptReasons, Is.EqualTo(new[] { "dwell" }));
        }

        [Test]
        public void Retreat_HoldsOtherOrdersUntilItEnds()
        {
            var orders = new RecordingOrders();
            var filter = new AiOrderDeduplicator(orders, () => 0f);
            var ship = new OrderedEntity(UnitOrderType.Retreat);

            filter.IssueRetreat(new IEntity[] { ship }, new Vector3(500f, 0f, 0f));
            filter.IssueAttackMove(new IEntity[] { ship }, Vector3.zero);
            ship.CurrentOrder = UnitOrderType.None;
            filter.IssueAttackMove(new IEntity[] { ship }, Vector3.zero);

            Assert.That(orders.Issued, Is.EqualTo(new[] { "Retreat:1", "AttackMove:1" }));
        }


        // Battle 20261207_171735: a moving retreat point re-sent the retreat within 2 s and turned the ships each time.
        [Test]
        public void RunningRetreat_KeepsItsPointUntilTheNewOneIsAnotherGoal()
        {
            var orders = new RecordingOrders();
            var filter = new AiOrderDeduplicator(orders, () => 0f);
            var ship = new OrderedEntity(UnitOrderType.Retreat);

            filter.IssueRetreat(new IEntity[] { ship }, new Vector3(500f, 0f, 0f));
            filter.IssueRetreat(new IEntity[] { ship },
                new Vector3(500f + AiOrderDeduplicator.SAME_POINT_DISTANCE * 0.5f, 0f, 0f));
            filter.IssueRetreat(new IEntity[] { ship }, new Vector3(-500f, 0f, 0f));

            Assert.That(orders.Issued, Is.EqualTo(new[] { "Retreat:1", "Retreat:1" }));
        }

        // 2026-11-30 turn-back fix N3: an order the ship got elsewhere (its own hand-off, another issuer, or this
        // filter before RetainOnly forgot it) also holds AI orders of another type or target for the dwell.
        [Test]
        public void ShipsOwnRecentOrder_HoldsAnotherOrderUntilItIsOld()
        {
            var orders = new RecordingOrders();
            float now = 0f;
            var filter = new AiOrderDeduplicator(orders, () => now);
            var target = new OrderedEntity(UnitOrderType.None);
            var ship = new FightingEntity
            {
                CurrentOrder = UnitOrderType.Attack, AttackTarget = target,
                CurrentOrderAge = AiOrderDeduplicator.ORDER_DWELL_SECONDS * 0.5f
            };
            IEntity[] receivers = { ship };

            filter.IssueAttackMove(receivers, Vector3.zero);
            filter.IssueAttack(receivers, new OrderedEntity(UnitOrderType.None));
            Assert.That(orders.Issued, Is.Empty);
            Assert.That(ship.KeptReasons, Is.EqualTo(new[] { "dwell", "dwell" }));

            filter.IssueAttack(receivers, target);
            Assert.That(orders.Issued, Is.EqualTo(new[] { "Attack:1" }), "The order it already runs is no switch.");

            // The re-sent attack restarts the order (ShipOrderRunner.Issue zeroes its age), so the filter clock and
            // the ship's age both run a full dwell from that send.
            now = AiOrderDeduplicator.ORDER_DWELL_SECONDS;
            ship.CurrentOrderAge = AiOrderDeduplicator.ORDER_DWELL_SECONDS;
            filter.IssueAttackMove(receivers, Vector3.zero);
            Assert.That(orders.Issued, Is.EqualTo(new[] { "Attack:1", "AttackMove:1" }));
        }

        [Test]
        public void ShipsOwnRecentOrder_ThatEndedOrLostItsTarget_HoldsNothing()
        {
            var orders = new RecordingOrders();
            var filter = new AiOrderDeduplicator(orders, () => 0f);
            var idle = new FightingEntity { CurrentOrderAge = 0f };
            var lost = new OrderedEntity(UnitOrderType.None);
            lost.Health.IsDestroyed = true;
            var killer = new FightingEntity
                { CurrentOrder = UnitOrderType.Attack, AttackTarget = lost, CurrentOrderAge = 0f };

            filter.IssueAttackMove(new IEntity[] { idle }, Vector3.zero);
            filter.IssueAttackMove(new IEntity[] { killer }, Vector3.zero);

            Assert.That(orders.Issued, Is.EqualTo(new[] { "AttackMove:1", "AttackMove:1" }));
        }

        [Test]
        public void IsTowardFight_WithinNinetyDegreesOfTheEnemyBearing()
        {
            Vector3 enemy = new Vector3(0f, 0f, 100f);
            Assert.That(AiOrderDeduplicator.IsTowardFight(Vector3.zero, enemy, new Vector3(100f, 0f, 1f)), Is.True);
            Assert.That(AiOrderDeduplicator.IsTowardFight(Vector3.zero, enemy, new Vector3(100f, 0f, -1f)), Is.False);
        }

        private sealed class FightingEntity : IEntity, IUnitOrderObserverFacade, IShipEngagementFacade
        {
            private static long _nextId = 2000;

            public long Id { get; } = ++_nextId;
            public IEntityStatus Status => null;
            public PlayerId Owner => TestPlayers.Enemy;
            public UnitOrderType CurrentOrder { get; set; } = UnitOrderType.None;
            public IEntity AttackTarget { get; set; }
            public float CurrentOrderAge { get; set; } = float.MaxValue;
            public Vector3 WorldPosition => Vector3.zero;
            public Vector3? NearestEnemy { get; set; }
            public IEntity InReach { get; set; }
            public List<UnitOrderType> Kept { get; } = new List<UnitOrderType>();
            public List<string> KeptReasons { get; } = new List<string>();

            public bool TryGetNearestEnemyInHeldReach(out Vector3 enemyPosition)
            {
                enemyPosition = NearestEnemy ?? default;
                return NearestEnemy.HasValue;
            }

            public bool IsInHeldReach(IEntity enemy) => enemy == InReach;
            public void NoteOrderKept(UnitOrderType refused, string reason)
            {
                Kept.Add(refused);
                KeptReasons.Add(reason);
            }

            public TFacade GetFacade<TFacade>() where TFacade : IEntityFacade
            { if (EmpireAtWar.Tests.Editor.TestHealthFacade.TryGet(Status, out TFacade healthFacade))
                {
                    return healthFacade;
                }

                TryGetFacade(out TFacade facade);
                return facade;
            }

            public bool TryGetFacade<TFacade>(out TFacade facade) where TFacade : IEntityFacade
            { if (EmpireAtWar.Tests.Editor.TestHealthFacade.TryGet(Status, out facade))
                {
                    return true;
                }

                if (this is TFacade self)
                {
                    facade = self;
                    return true;
                }
                facade = default;
                return false;
            }
        }

        private sealed class PlacedEntity : IEntity, IUnitOrderObserverFacade, IEntityTransformFacade
        {
            private static long _nextId = 1000;

            public long Id { get; } = ++_nextId;
            public IEntityStatus Status => null;
            public PlayerId Owner => TestPlayers.Enemy;
            public UnitOrderType CurrentOrder { get; }
            public IEntity AttackTarget => null;
            public Transform Transform { get; }

            public PlacedEntity(UnitOrderType currentOrder, Transform transform)
            {
                CurrentOrder = currentOrder;
                Transform = transform;
            }

            public TFacade GetFacade<TFacade>() where TFacade : IEntityFacade
            { if (EmpireAtWar.Tests.Editor.TestHealthFacade.TryGet(Status, out TFacade healthFacade))
                {
                    return healthFacade;
                }

                TryGetFacade(out TFacade facade);
                return facade;
            }

            public bool TryGetFacade<TFacade>(out TFacade facade) where TFacade : IEntityFacade
            { if (EmpireAtWar.Tests.Editor.TestHealthFacade.TryGet(Status, out facade))
                {
                    return true;
                }

                if (this is TFacade self)
                {
                    facade = self;
                    return true;
                }
                facade = default;
                return false;
            }
        }

        private sealed class RecordingOrders : IUnitOrderService
        {
            public List<string> Issued { get; } = new List<string>();
            public List<IReadOnlyList<IEntity>> Receivers { get; } = new List<IReadOnlyList<IEntity>>();

            public event Action<UnitOrder> OrderIssued { add { } remove { } }

            private void Record(string order, IReadOnlyList<IEntity> receivers)
            {
                Issued.Add($"{order}:{receivers.Count}");
                Receivers.Add(receivers);
            }

            public void IssueMove(IReadOnlyList<IEntity> receivers, Vector3 point, MovePace pace = MovePace.Formation) =>
                Record("Move", receivers);
            public void IssueMove(IReadOnlyList<IEntity> receivers, IReadOnlyList<Vector3> destinations) =>
                Record("Move", receivers);
            public void IssueAttack(IReadOnlyList<IEntity> receivers, IEntity target, MovePace pace = MovePace.Formation) => Record("Attack", receivers);
            public void IssueAttack(IReadOnlyList<IEntity> receivers, IEntity target, IReadOnlyList<Vector3> offsets) =>
                Record("Attack", receivers);
            public void IssueHardPointAttack(IReadOnlyList<IEntity> receivers, IEntity target, int hardPointId, MovePace pace = MovePace.Formation) =>
                Record("HardPointAttack", receivers);
            public void IssueAttackMove(IReadOnlyList<IEntity> receivers, Vector3 point, MovePace pace = MovePace.Formation) => Record("AttackMove", receivers);
            public void IssueAttackMove(IReadOnlyList<IEntity> receivers, IReadOnlyList<Vector3> destinations) =>
                Record("AttackMove", receivers);
            public void IssueStop(IReadOnlyList<IEntity> receivers) => Record("Stop", receivers);
            public void IssueGuard(IReadOnlyList<IEntity> receivers, IEntity friendly) => Record("Guard", receivers);
            public void IssueGuard(IReadOnlyList<IEntity> receivers, IEntity friendly, IReadOnlyList<Vector3> offsets) =>
                Record("Guard", receivers);
            public void IssueWaypointMove(IReadOnlyList<IEntity> receivers, IReadOnlyList<Vector3> waypoints) =>
                Record("WaypointMove", receivers);
            public void IssueHunt(IReadOnlyList<IEntity> receivers) => Record("Hunt", receivers);
            public void IssueRetreat(IReadOnlyList<IEntity> receivers) => Record("Retreat", receivers);
            public void IssueRetreat(IReadOnlyList<IEntity> receivers, Vector3 point) => Record("Retreat", receivers);
        }

        private sealed class OrderedEntity : IEntity, IUnitOrderObserverFacade, ICombatModifiersFacade
        {
            public CombatModifiers Modifiers { get; } = new CombatModifiers();

            private static long _nextId;

            public long Id { get; } = ++_nextId;
            public TargetHealth Health { get; } = new TargetHealth();
            public IEntityStatus Status => Health;
            public PlayerId Owner => TestPlayers.Enemy;
            public UnitOrderType CurrentOrder { get; set; }
            public IEntity AttackTarget { get; set; }

            public OrderedEntity(UnitOrderType currentOrder) => CurrentOrder = currentOrder;

            public TFacade GetFacade<TFacade>() where TFacade : IEntityFacade
            { if (EmpireAtWar.Tests.Editor.TestHealthFacade.TryGet(Status, out TFacade healthFacade))
                {
                    return healthFacade;
                }

                TryGetFacade(out TFacade facade);
                return facade;
            }

            public bool TryGetFacade<TFacade>(out TFacade facade) where TFacade : IEntityFacade
            { if (EmpireAtWar.Tests.Editor.TestHealthFacade.TryGet(Status, out facade))
                {
                    return true;
                }

                if (this is TFacade self)
                {
                    facade = self;
                    return true;
                }
                facade = default;
                return false;
            }
        }

        private sealed class TargetHealth : IHealthModelObserver
        {
            public event Action OnDestroy { add { } remove { } }
            public event Action OnValueChanged { add { } remove { } }
            public ShipClass ShipClass => ShipClass.Capital;
            public IReadOnlyList<IReadOnlyHardPointModel> HardPointModels => Array.Empty<IReadOnlyHardPointModel>();
            public float Hull => 1f;
            public float HullPercentage => 1f;
            public float Shields => 1f;
            public float ShieldPercentage => 1f;
            public bool IsDestroyed { get; set; }
            public bool IsLostShieldGenerator => false;
            public bool HasUnits => !IsDestroyed;
            public bool HasLiveHardPoints => !IsDestroyed;
            public bool HasShields => true;
            public PlayerId Owner => TestPlayers.Human;

            public IHardPointTarget[] GetShipUnits(HardPointType hardPointType) => Array.Empty<IHardPointTarget>();
        }
    }
}
