using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;
using NUnit.Framework;

namespace EmpireAtWar.Tests.Editor
{
    [Category("EnemyAi")]
    public sealed class EnemyGroupStateTests
    {
        [Test]
        public void EveryStrategicState_HasItsOwnStateClass()
        {
            foreach (EnemyStrategicState state in Enum.GetValues(typeof(EnemyStrategicState)))
            {
                Assert.That(EnemyGroupStateMachine.State(state).Id, Is.EqualTo(state));
            }
        }

        [Test]
        public void NeedsQuickShips_MatchesOldStateIsCaptureZoneOrRebuildFleet()
        {
            AssertFact(provider => provider.NeedsQuickShips,
                state => state == EnemyStrategicState.CaptureZone || state == EnemyStrategicState.RebuildFleet,
                "state == CaptureZone || state == RebuildFleet");
        }

        [Test]
        public void DefendsBase_MatchesOldStateIsDefendBase()
        {
            AssertFact(provider => provider.DefendsBase, state => state == EnemyStrategicState.DefendBase,
                "state == DefendBase");
        }

        [Test]
        public void AssaultsBase_MatchesOldStateIsAssaultBase()
        {
            AssertFact(provider => provider.AssaultsBase, state => state == EnemyStrategicState.AssaultBase,
                "state == AssaultBase");
        }

        [Test]
        public void PrefersAssaultCapitals_MatchesOldStateIsConsolidateAssaultOrRaid()
        {
            AssertFact(provider => provider.PrefersAssaultCapitals,
                state => state is EnemyStrategicState.Consolidate or EnemyStrategicState.AssaultBase or
                    EnemyStrategicState.RaidStructures,
                "state is Consolidate or AssaultBase or RaidStructures");
        }

        [Test]
        public void IsFighting_MatchesOldStateIsACombatOrRetreatState()
        {
            AssertFact(provider => provider.IsFighting,
                state => state is EnemyStrategicState.EngageLocal or EnemyStrategicState.DefendBase or
                    EnemyStrategicState.HuntFleet or EnemyStrategicState.AssaultBase or
                    EnemyStrategicState.RaidStructures or EnemyStrategicState.RetreatValue,
                "state is EngageLocal or DefendBase or HuntFleet or AssaultBase or RaidStructures or RetreatValue");
        }

        [Test]
        public void DirectCombatAi_AnswersAsAnAssault()
        {
            IEnemyAiStateProvider direct = new DirectCombatAiState(null, default);

            Assert.That(direct.CurrentState, Is.EqualTo(EnemyStrategicState.AssaultBase));
            Assert.That(direct.NeedsQuickShips, Is.False);
            Assert.That(direct.DefendsBase, Is.False);
            Assert.That(direct.AssaultsBase, Is.True);
            Assert.That(direct.PrefersAssaultCapitals, Is.True);
            Assert.That(direct.IsFighting, Is.True);
        }

        private static void AssertFact(Func<IEnemyAiStateProvider, bool> fact, Func<EnemyStrategicState, bool> old,
            string oldExpression)
        {
            var provider = new FixedStateProvider();
            foreach (EnemyStrategicState state in Enum.GetValues(typeof(EnemyStrategicState)))
            {
                provider.CurrentState = state;
                Assert.That(fact(provider), Is.EqualTo(old(state)), $"{state}: {oldExpression}");
            }
        }

        [Test]
        public void Rules_AreScoredByWeight_AssaultBeforeHuntOnEqualWeight()
        {
            IReadOnlyList<EnemyStrategicRule> rules = EnemyGroupStateMachine.Rules;
            for (int i = 1; i < rules.Count; i++)
            {
                EnemyStrategicRule earlier = rules[i - 1];
                EnemyStrategicRule later = rules[i];
                Assert.That(earlier.Weight, Is.GreaterThanOrEqualTo(later.Weight), $"rule {i}");
                if (earlier.Weight == later.Weight)
                {
                    Assert.That(earlier.State, Is.EqualTo(EnemyStrategicState.AssaultBase), $"rule {i - 1}");
                    // Two equal AssaultBase rules pick the same state; order matters only against a hunt.
                    Assert.That(later.State == EnemyStrategicState.HuntFleet ||
                        later.State == EnemyStrategicState.AssaultBase, Is.True, $"rule {i}");
                }
            }
            Assert.That(rules[rules.Count - 1], Is.SameAs(EnemyHoldState.NoTarget), "Hold is the fallback rule.");
            var order = new List<EnemyStrategicRule>(rules);
            Assert.That(order.IndexOf(EnemyAssaultBaseState.MustSpendEndGame),
                Is.LessThan(order.IndexOf(EnemyHuntFleetState.MustSpend)), "H1: the end-game assault wins the 0.88 tie.");
        }

        [Test]
        public void RunnerUp_CanBeASecondRuleOfTheWinningState()
        {
            var model = new EnemyStrategicDecisionModel();
            EnemyStrategicDecision decision = model.Evaluate(new EnemyStrategicSnapshot(
                BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.Hard,
                ownShipCount: 6, enemyShipCount: 4, ownedCapturableZoneCount: 0,
                fleetAdvantage: EnemyStrategicDecisionModel.MUST_SPEND_HUNT_ADVANTAGE, baseThreatRatio: 0f,
                hasCaptureTarget: false, hasEnemyBaseTarget: false, hasOwnBase: false,
                canHuntFleet: true, mustSpend: true));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.HuntFleet));
            Assert.That(decision.Reason, Is.EqualTo(EnemyHuntFleetState.MustSpend.Reason));
            Assert.That(model.BestScore, Is.EqualTo(EnemyHuntFleetState.MustSpend.Weight));
            Assert.That(model.RunnerUpScore, Is.EqualTo(EnemyHuntFleetState.MustSpendLastResort.Weight));
        }

        [Test]
        public void OnlyTheRetreat_RefusesToExit_UntilTheGatheringPointOrTheLatchTime()
        {
            EnemyStrategicSnapshot away = Snapshot(hasReachedRetreatPoint: false);
            EnemyGroupState retreat = EnemyGroupStateMachine.State(EnemyStrategicState.RetreatValue);

            Assert.That(retreat.CanExit(away, 0f), Is.False);
            Assert.That(retreat.CanExit(away, EnemyStrategicDecisionModel.MAX_RETREAT_LATCH_SECONDS), Is.True);
            Assert.That(retreat.CanExit(Snapshot(hasReachedRetreatPoint: true), 0f), Is.True);
            foreach (EnemyStrategicState state in Enum.GetValues(typeof(EnemyStrategicState)))
            {
                if (state != EnemyStrategicState.RetreatValue)
                {
                    Assert.That(EnemyGroupStateMachine.State(state).CanExit(away, 0f), Is.True, state.ToString());
                }
            }
        }

        [Test]
        public void DefendBase_HoldsLongerWhileTheStationIsThreatened()
        {
            EnemyGroupState defend = EnemyGroupStateMachine.State(EnemyStrategicState.DefendBase);

            Assert.That(defend.MinSeconds(Snapshot(baseThreatRatio: 0.5f)),
                Is.EqualTo(EnemyStrategicDecisionModel.DEFENSE_COMMIT_SECONDS));
            Assert.That(defend.MinSeconds(Snapshot(baseThreatRatio: 0f)),
                Is.EqualTo(EnemyStrategicDecisionModel.MIN_STATE_SECONDS));
            Assert.That(EnemyGroupStateMachine.State(EnemyStrategicState.CaptureZone).MinSeconds(Snapshot(baseThreatRatio: 0.5f)),
                Is.EqualTo(EnemyStrategicDecisionModel.MIN_STATE_SECONDS));
        }

        [Test]
        public void Exit_ClearsOnlyTheStatesOwnMemory()
        {
            var memory = new EnemyTaskForceMemory();
            memory.HasCaptureTarget = true;
            memory.NoFiringSince = 5f;
            memory.DefenseAdvance = 3f;

            EnemyGroupStateMachine.State(EnemyStrategicState.CaptureZone).Exit(memory);
            Assert.That(memory.HasCaptureTarget, Is.False);
            Assert.That(memory.NoFiringSince, Is.EqualTo(5f), "Capture leaves the defense memory alone.");

            EnemyGroupStateMachine.State(EnemyStrategicState.DefendBase).Exit(memory);
            Assert.That(memory.NoFiringSince, Is.EqualTo(-1f));
            Assert.That(memory.DefenseAdvance, Is.EqualTo(0f));
        }

        [Test]
        public void GroupKindLists_AllowExactlyTheirStates()
        {
            foreach (EnemyStrategicState state in Enum.GetValues(typeof(EnemyStrategicState)))
            {
                Assert.That(EnemyGroupStateList.MainForce.Allows(state), Is.True, state.ToString());
                Assert.That(EnemyGroupStateList.CaptureDetachment.Allows(state), Is.EqualTo(state is
                    EnemyStrategicState.CaptureZone or EnemyStrategicState.EngageLocal or EnemyStrategicState.GuardSite or
                    EnemyStrategicState.RebuildFleet or EnemyStrategicState.Hold), state.ToString());
                Assert.That(EnemyGroupStateList.Turtle.Allows(state), Is.EqualTo(state is
                    EnemyStrategicState.DefendBase or EnemyStrategicState.Hold or EnemyStrategicState.RebuildFleet or
                    EnemyStrategicState.RetreatValue), state.ToString());
                Assert.That(EnemyGroupStateList.LastStand.Allows(state), Is.EqualTo(state is
                    EnemyStrategicState.DefendBase or EnemyStrategicState.GuardSite or EnemyStrategicState.EngageLocal or
                    EnemyStrategicState.RebuildFleet), state.ToString());
            }
        }

        [Test]
        public void CaptureDetachment_NeverScoresAHunt_ButCanStillBeForcedToRetreat()
        {
            EnemyStrategicSnapshot huntable = new EnemyStrategicSnapshot(
                BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.Hard,
                ownShipCount: 6, enemyShipCount: 4, ownedCapturableZoneCount: 0,
                fleetAdvantage: 5f, baseThreatRatio: 0f,
                hasCaptureTarget: false, hasEnemyBaseTarget: false, hasOwnBase: false, canHuntFleet: true);
            Assert.That(new EnemyStrategicDecisionModel().Evaluate(huntable).State, Is.EqualTo(EnemyStrategicState.HuntFleet));
            Assert.That(new EnemyStrategicDecisionModel().Evaluate(huntable, captureDetachment: true).State,
                Is.EqualTo(EnemyStrategicState.Hold));

            EnemyAiDifficultyProfile profile = EnemyAiDifficultyProfile.Get(EnemyAiDifficulty.Hard);
            EnemyStrategicSnapshot outmatched = new EnemyStrategicSnapshot(
                BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.Hard,
                ownShipCount: 6, enemyShipCount: 4, ownedCapturableZoneCount: 0,
                fleetAdvantage: 1f, baseThreatRatio: 0f,
                hasCaptureTarget: true, hasEnemyBaseTarget: false, hasOwnBase: false,
                hasLocalThreat: true, localAdvantage: profile.RetreatAdvantage * 0.5f, canDisengage: true);
            Assert.That(new EnemyStrategicDecisionModel().Evaluate(outmatched, captureDetachment: true).State,
                Is.EqualTo(EnemyStrategicState.RetreatValue), "Forced entries are not limited by the scored list.");
        }

        private static EnemyStrategicSnapshot Snapshot(bool hasReachedRetreatPoint = true, float baseThreatRatio = 0f) =>
            new EnemyStrategicSnapshot(BattleVictoryCondition.DestroyOpponentBase, EnemyAiDifficulty.Hard,
                ownShipCount: 6, enemyShipCount: 4, ownedCapturableZoneCount: 1, fleetAdvantage: 1f,
                baseThreatRatio: baseThreatRatio, hasCaptureTarget: true, hasEnemyBaseTarget: true, hasOwnBase: true,
                hasReachedRetreatPoint: hasReachedRetreatPoint);

        private sealed class FixedStateProvider : IEnemyAiStateProvider
        {
            public EnemyStrategicState CurrentState { get; set; }
            public int ActiveShipCount => 0;

            public bool TryGetReinforcementRally(out UnityEngine.Vector3 rally, out bool defendHome)
            {
                rally = default;
                defendHome = false;
                return false;
            }
        }
    }
}
