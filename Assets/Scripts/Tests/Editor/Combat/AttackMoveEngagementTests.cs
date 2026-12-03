using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using NUnit.Framework;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Combat")]
    public sealed class AttackMoveEngagementTests
    {
        private static readonly Func<IEntity, float> BY_ID = enemy => enemy.Id;
        private static readonly Func<IEntity, bool> ANY = enemy => true;

        // G6 (2026-11-30): a transit attack-move flies past contacts; a blocking force that holds it long enough turns
        // the whole group into a normal attack-move.
        [Test]
        public void Transit_FallsBackToANormalAttackMoveAfterALongBlock()
        {
            Assert.That(new AttackMoveEngagement().IsTransit(0f), Is.False);
            var engagement = new AttackMoveEngagement(transit: true);
            Assert.That(engagement.IsTransit(0f), Is.True);

            engagement.ReportTransitBlocked(10f);
            Assert.That(engagement.IsTransit(10f + AttackMoveEngagement.TRANSIT_BLOCK_SECONDS * 0.5f), Is.True);
            for (float now = 10f; now <= 10f + AttackMoveEngagement.TRANSIT_BLOCK_SECONDS; now += 1f)
                engagement.ReportTransitBlocked(now);
            Assert.That(engagement.IsTransit(10f + AttackMoveEngagement.TRANSIT_BLOCK_SECONDS), Is.False);
        }

        // N2 (2026-11-30 battle): a member shot from any side ends the transit for the whole group at once.
        [Test]
        public void Transit_EndsForTheWholeGroupWhenAMemberIsShot()
        {
            var engagement = new AttackMoveEngagement(transit: true);
            engagement.EndTransit();

            Assert.That(engagement.IsTransit(0f), Is.False);
            Assert.That(engagement.IsTransit(1000f), Is.False, "It stays a normal attack-move.");
        }

        [Test]
        public void Transit_ABreakInTheBlockRestartsTheClock()
        {
            var engagement = new AttackMoveEngagement(transit: true);
            engagement.ReportTransitBlocked(0f);
            float later = AttackMoveEngagement.TRANSIT_BLOCK_GAP_SECONDS + 1f;
            engagement.ReportTransitBlocked(later);

            Assert.That(engagement.IsTransit(AttackMoveEngagement.TRANSIT_BLOCK_SECONDS + 1f), Is.True,
                "The block restarted after the gap.");
        }

        [Test]
        public void Transit_OnlyACapitalOrEnoughShipsAheadBlock()
        {
            Assert.That(AttackMoveEngagement.TransitBlocks(1, false), Is.False, "One small ship never stops a transit.");
            Assert.That(AttackMoveEngagement.TransitBlocks(AttackMoveEngagement.TRANSIT_BLOCKING_SHIPS, false), Is.True);
            Assert.That(AttackMoveEngagement.TransitBlocks(1, true), Is.True);
        }

        [Test]
        public void SelectTarget_SpreadsMembersAcrossEnemyGroup()
        {
            AttackMoveEngagement engagement = new AttackMoveEngagement();
            FakeEntity[] enemies = { new FakeEntity(1), new FakeEntity(2), new FakeEntity(3) };
            HashSet<IEntity> picked = new HashSet<IEntity>();
            for (int i = 0; i < enemies.Length; i++)
            {
                int member = engagement.Join();
                engagement.Report(member, enemies);
                picked.Add(engagement.SelectTarget(member, BY_ID, ANY));
            }

            Assert.That(picked, Is.EquivalentTo(enemies));
        }

        [Test]
        public void SelectTarget_PreferredEnemyOutranksNearerAndLessAttackedOnes()
        {
            AttackMoveEngagement engagement = new AttackMoveEngagement();
            FakeEntity near = new FakeEntity(1);
            FakeEntity preferred = new FakeEntity(2);
            int first = engagement.Join();
            int second = engagement.Join();
            engagement.Report(first, new IEntity[] { near, preferred });
            Func<IEntity, bool> isPreferred = enemy => enemy == preferred;

            Assert.That(engagement.HasPreferred(isPreferred), Is.True);
            Assert.That(engagement.SelectTarget(first, BY_ID, isPreferred), Is.SameAs(preferred));
            Assert.That(engagement.SelectTarget(second, BY_ID, isPreferred), Is.SameAs(preferred));
            Assert.That(engagement.HasPreferred(enemy => false), Is.False);
        }

        [Test]
        public void SelectTarget_UsesEnemiesDetectedByOtherMembers()
        {
            AttackMoveEngagement engagement = new AttackMoveEngagement();
            FakeEntity enemy = new FakeEntity(1);
            int spotter = engagement.Join();
            int blind = engagement.Join();
            engagement.Report(spotter, new IEntity[] { enemy });
            engagement.Report(blind, Array.Empty<IEntity>());

            Assert.That(engagement.SelectTarget(blind, BY_ID, ANY), Is.SameAs(enemy));
        }

        [Test]
        public void SelectTarget_SkipsIneligibleEnemiesAndReturnsNullWhenNoneQualify()
        {
            AttackMoveEngagement engagement = new AttackMoveEngagement();
            FakeEntity outside = new FakeEntity(1);
            FakeEntity inside = new FakeEntity(2);
            int member = engagement.Join();
            engagement.Report(member, new IEntity[] { outside, inside });

            Assert.That(engagement.SelectTarget(member, BY_ID, ANY, enemy => enemy == inside), Is.SameAs(inside));
            Assert.That(engagement.SelectTarget(member, BY_ID, ANY, enemy => false), Is.Null);
        }

        [Test]
        public void SelectTarget_InReachEnemyRanksBeforeAFarOneWithFewerAttackers()
        {
            AttackMoveEngagement engagement = new AttackMoveEngagement();
            FakeEntity inReach = new FakeEntity(1);
            FakeEntity far = new FakeEntity(2);
            int other = engagement.Join();
            int member = engagement.Join();
            engagement.Report(other, new IEntity[] { inReach, far });
            Func<IEntity, int> priority = enemy => enemy == inReach ? 1 : 0;
            Assert.That(engagement.SelectTarget(other, BY_ID, ANY, priority: priority), Is.SameAs(inReach));

            // Without the priority the far enemy wins on fewer attackers; with it the enemy in reach comes first.
            Assert.That(engagement.SelectTarget(member, BY_ID, ANY), Is.SameAs(far));
            Assert.That(engagement.SelectTarget(member, BY_ID, ANY, priority: priority), Is.SameAs(inReach));
            Func<IEntity, bool> isPreferred = enemy => enemy == far;
            Assert.That(engagement.SelectTarget(member, BY_ID, isPreferred, priority: priority), Is.SameAs(far),
                "With a preferred filter (squadron callers) the preferred class still comes first.");
        }

        [Test]
        public void SelectTarget_ShipFacingRankPutsReachBeforePreferredBeforeThreat()
        {
            AttackMoveEngagement engagement = new AttackMoveEngagement();
            FakeEntity inReach = new FakeEntity(3);
            FakeEntity preferred = new FakeEntity(1);
            FakeEntity threat = new FakeEntity(2);
            int member = engagement.Join();
            engagement.Report(member, new IEntity[] { inReach, preferred, threat });
            Func<IEntity, int> rank = enemy => AttackMoveEngagement.ShipFacingRank(enemy == inReach, false,
                enemy == preferred, enemy == threat ? 2 : 0);

            Assert.That(engagement.SelectTarget(member, BY_ID, enemy => false, priority: rank), Is.SameAs(inReach));
            engagement.Report(member, new IEntity[] { preferred, threat });
            Assert.That(engagement.SelectTarget(member, BY_ID, enemy => false, priority: rank), Is.SameAs(preferred));
        }

        [Test]
        public void SelectTarget_ShipFacingRankPutsAnEnemyAheadBeforeAPreferredOrThreateningOneBehind()
        {
            AttackMoveEngagement engagement = new AttackMoveEngagement();
            FakeEntity ahead = new FakeEntity(3);
            FakeEntity behind = new FakeEntity(1);
            int member = engagement.Join();
            engagement.Report(member, new IEntity[] { ahead, behind });
            Func<IEntity, int> rank = enemy => AttackMoveEngagement.ShipFacingRank(true, enemy == ahead,
                enemy == behind, enemy == behind ? 2 : 0);

            Assert.That(engagement.SelectTarget(member, BY_ID, enemy => false, priority: rank), Is.SameAs(ahead));
        }

        [Test]
        public void KeepsFacing_WhileTheTargetIsReportedAliveAndInHeldReachOrNoEnemyIs()
        {
            AttackMoveEngagement engagement = new AttackMoveEngagement();
            FakeEntity target = new FakeEntity(1);
            int member = engagement.Join();
            engagement.Report(member, new IEntity[] { target });
            Func<bool> enemyInReach = () => true;
            Func<bool> noEnemyInReach = () => false;

            Assert.That(engagement.KeepsFacing(target, ANY, enemyInReach), Is.True);
            Assert.That(engagement.KeepsFacing(null, ANY, noEnemyInReach), Is.False);
            Assert.That(engagement.KeepsFacing(target, enemy => false, enemyInReach), Is.False,
                "Out of held reach while another enemy is in it.");
            Assert.That(engagement.KeepsFacing(target, enemy => false, noEnemyInReach), Is.True,
                "Out of held reach with no enemy in it: no hunting between far targets.");
            target.Health.IsDestroyedValue = true;
            Assert.That(engagement.KeepsFacing(target, ANY, noEnemyInReach), Is.False, "Destroyed.");
            target.Health.IsDestroyedValue = false;
            engagement.Report(member, Array.Empty<IEntity>());
            Assert.That(engagement.KeepsFacing(target, ANY, noEnemyInReach), Is.False, "No longer reported.");
        }

        [Test]
        public void Contains_DropsDestroyedAndUnreportedEnemies()
        {
            AttackMoveEngagement engagement = new AttackMoveEngagement();
            FakeEntity destroyed = new FakeEntity(1);
            FakeEntity lost = new FakeEntity(2);
            int member = engagement.Join();
            engagement.Report(member, new IEntity[] { destroyed, lost });

            destroyed.Health.IsDestroyedValue = true;
            Assert.That(engagement.Contains(destroyed), Is.False);
            engagement.Report(member, Array.Empty<IEntity>());
            Assert.That(engagement.Contains(lost), Is.False);
            Assert.That(engagement.SelectTarget(member, BY_ID, ANY), Is.Null);
        }

        [Test]
        public void Leave_ReleasesClaimAndContacts()
        {
            AttackMoveEngagement engagement = new AttackMoveEngagement();
            FakeEntity near = new FakeEntity(1);
            FakeEntity far = new FakeEntity(2);
            int leaver = engagement.Join();
            int stayer = engagement.Join();
            engagement.Report(leaver, new IEntity[] { near, far });
            engagement.Report(stayer, new IEntity[] { near, far });
            Assert.That(engagement.SelectTarget(leaver, BY_ID, ANY), Is.SameAs(near));

            engagement.Leave(leaver);

            Assert.That(engagement.SelectTarget(stayer, BY_ID, ANY), Is.SameAs(near));
        }

        [Test]
        public void Contains_HoldsWhileAnyMemberReportsAndLeaveDropsReports()
        {
            AttackMoveEngagement engagement = new AttackMoveEngagement();
            FakeEntity enemy = new FakeEntity(1);
            int first = engagement.Join();
            int second = engagement.Join();
            engagement.Report(first, new IEntity[] { enemy });
            engagement.Report(second, new IEntity[] { enemy });

            engagement.Report(first, Array.Empty<IEntity>());
            Assert.That(engagement.Contains(enemy), Is.True);
            engagement.Leave(second);
            Assert.That(engagement.Contains(enemy), Is.False);
        }

        [Test]
        public void SelectTarget_ReselectingReleasesThePreviousClaim()
        {
            AttackMoveEngagement engagement = new AttackMoveEngagement();
            FakeEntity near = new FakeEntity(1);
            FakeEntity far = new FakeEntity(2);
            int member = engagement.Join();
            int other = engagement.Join();
            engagement.Report(member, new IEntity[] { near, far });

            Assert.That(engagement.SelectTarget(member, BY_ID, ANY), Is.SameAs(near));
            // Re-selecting drops the member's own claim, so it does not count against the nearest enemy.
            Assert.That(engagement.SelectTarget(member, BY_ID, ANY), Is.SameAs(near));
            Assert.That(engagement.SelectTarget(other, BY_ID, ANY), Is.SameAs(far));
        }

        private sealed class FakeEntity : IEntity
        {
            public long Id { get; }
            public FakeHealth Health { get; } = new FakeHealth();
            public IEntityStatus Status => Health;
            public PlayerId Owner => TestPlayers.Enemy;

            public FakeEntity(long id) => Id = id;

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

        private sealed class FakeHealth : IHealthModelObserver
        {
            public event Action OnDestroy { add { } remove { } }

            public event Action OnValueChanged { add { } remove { } }

            public bool IsDestroyedValue { get; set; }
            public IReadOnlyList<IReadOnlyHardPointModel> HardPointModels => Array.Empty<HardPointModel>();
            public float Hull => 1f;
            public ShipClass ShipClass => ShipClass.Capital;
            public bool HasLiveHardPoints => true;
            public float HullPercentage => 1f;
            public float Shields => 1f;
            public float ShieldPercentage => 1f;
            public bool IsDestroyed => IsDestroyedValue;
            public bool IsLostShieldGenerator => false;
            public bool HasUnits => true;
            public PlayerId Owner => TestPlayers.Enemy;
            public bool HasShields => true;

            public IHardPointModel[] GetShipUnits(HardPointType type) =>
                Array.Empty<IHardPointModel>();
        }
    }
}
