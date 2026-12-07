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
                    Assert.That(later.State, Is.EqualTo(EnemyStrategicState.HuntFleet), $"rule {i}");
                }
            }
            Assert.That(rules[rules.Count - 1], Is.SameAs(EnemyHoldState.NoTarget), "Hold is the fallback rule.");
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
    }
}
