using System;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;
using NUnit.Framework;

namespace EmpireAtWar.Tests.Editor
{
    [Category("EnemyAi")]
    public sealed class EnemyStrategicDecisionModelTests
    {
        [Test]
        public void FleetObjective_HuntsEnemyFleet()
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.Hard,
                    ownShipCount: 5, enemyShipCount: 3, ownedCapturableZoneCount: 2,
                    fleetAdvantage: 1.7f, hasOwnBase: false, hasCaptureTarget: false));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.HuntFleet));
        }

        [Test]
        public void ThreatenedCaptureSite_IsDefendedBeforeHuntingFleet()
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.Hard,
                    ownShipCount: 5, enemyShipCount: 3, ownedCapturableZoneCount: 2,
                    fleetAdvantage: 1.7f, hasOwnBase: false, hasThreatenedSite: true));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.CaptureZone));
        }

        [Test]
        public void BaseObjective_AssaultsWhenDifficultyThresholdIsMet()
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyOpponentBase, EnemyAiDifficulty.UltraHard,
                    ownShipCount: 3, enemyShipCount: 3, ownedCapturableZoneCount: 2,
                    fleetAdvantage: EnemyAiDifficultyProfile.Get(EnemyAiDifficulty.UltraHard).RequiredAttackRatio,
                    hasOwnBase: false, hasCaptureTarget: false));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.AssaultBase));
        }

        [TestCase(BattleVictoryCondition.DestroyOpponentBase, EnemyStrategicState.AssaultBase)]
        [TestCase(BattleVictoryCondition.DestroyEnemyFleet, EnemyStrategicState.HuntFleet)]
        public void ClearAdvantage_AttacksInsteadOfCapturing(
            BattleVictoryCondition victoryCondition, EnemyStrategicState expected)
        {
            float pressAdvantage = EnemyAiDifficultyProfile.Get(EnemyAiDifficulty.UltraHard).RequiredAttackRatio *
                                   EnemyStrategicDecisionModel.PRESS_ADVANTAGE_SCALE;
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(victoryCondition, EnemyAiDifficulty.UltraHard,
                    ownShipCount: 12, enemyShipCount: 2, ownedCapturableZoneCount: 0,
                    fleetAdvantage: pressAdvantage, hasThreatenedSite: true));

            Assert.That(decision.State, Is.EqualTo(expected));
        }

        [Test]
        public void ModestAdvantage_KeepsExpanding()
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyOpponentBase, EnemyAiDifficulty.UltraHard,
                    ownShipCount: 8, enemyShipCount: 6, ownedCapturableZoneCount: 0, fleetAdvantage: 1.3f));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.CaptureZone));
        }

        [Test]
        public void AfterLocalFight_ScatteredFleetCanCaptureWithoutGlobalParity()
        {
            EnemyStrategicDecisionModel model = new EnemyStrategicDecisionModel();
            model.Evaluate(CreateSnapshot(BattleVictoryCondition.DestroyOpponentBase, EnemyAiDifficulty.UltraHard,
                ownShipCount: 10, enemyShipCount: 12, ownedCapturableZoneCount: 0,
                fleetAdvantage: 0.16f, hasLocalThreat: true, localAdvantage: 0.4f));

            EnemyStrategicDecision scattered = model.Evaluate(CreateSnapshot(
                BattleVictoryCondition.DestroyOpponentBase, EnemyAiDifficulty.UltraHard,
                ownShipCount: 10, enemyShipCount: 12, ownedCapturableZoneCount: 0,
                fleetAdvantage: 0.16f, hasLocalThreat: true, localAdvantage: 14.39f, isRegrouped: false));
            Assert.That(scattered.State, Is.EqualTo(EnemyStrategicState.CaptureZone));

            EnemyStrategicDecision regrouped = model.Evaluate(CreateSnapshot(
                BattleVictoryCondition.DestroyOpponentBase, EnemyAiDifficulty.UltraHard,
                ownShipCount: 10, enemyShipCount: 12, ownedCapturableZoneCount: 0,
                fleetAdvantage: 0.16f, hasLocalThreat: true, localAdvantage: 14.39f, isRegrouped: true));
            Assert.That(regrouped.State, Is.EqualTo(EnemyStrategicState.CaptureZone));
        }

        [Test]
        public void Engagement_ContinuesWithoutGlobalParity()
        {
            EnemyStrategicDecisionModel model = new EnemyStrategicDecisionModel();
            model.Evaluate(CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard,
                ownShipCount: 3, enemyShipCount: 20, ownedCapturableZoneCount: 1,
                fleetAdvantage: 0.16f, hasCaptureTarget: false, hasLocalThreat: true, localAdvantage: 0.4f));

            EnemyStrategicDecision decision = model.Evaluate(CreateSnapshot(
                BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard,
                ownShipCount: 3, enemyShipCount: 20, ownedCapturableZoneCount: 1,
                fleetAdvantage: 0.16f, hasCaptureTarget: false, hasLocalThreat: true,
                localAdvantage: 14.39f, isRegrouped: true));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.EngageLocal));
        }

        [TestCase(true, EnemyStrategicState.CaptureZone)]
        [TestCase(false, EnemyStrategicState.EngageLocal)]
        public void AfterStationLoss_ScatteredFleetCanTakeAViableLocalObjective(
            bool hasCaptureTarget, EnemyStrategicState expected)
        {
            EnemyStrategicDecisionModel model = new EnemyStrategicDecisionModel();
            model.Evaluate(CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard,
                ownShipCount: 3, enemyShipCount: 20, ownedCapturableZoneCount: 0,
                fleetAdvantage: 0.16f, hasLocalThreat: true, localAdvantage: 0.4f));

            EnemyStrategicDecision decision = model.Evaluate(CreateSnapshot(
                BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard,
                ownShipCount: 3, enemyShipCount: 20, ownedCapturableZoneCount: 0,
                fleetAdvantage: 0.16f, hasCaptureTarget: hasCaptureTarget, hasOwnBase: false,
                hasSafeRetreat: false, hasLocalThreat: true, localAdvantage: 14.39f,
                isRegrouped: false));

            Assert.That(decision.State, Is.EqualTo(expected));
        }

        [Test]
        public void AfterStationLoss_NoTargetOrSiteToGuardHolds()
        {
            EnemyStrategicDecisionModel model = new EnemyStrategicDecisionModel();
            model.Evaluate(CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard,
                ownShipCount: 3, enemyShipCount: 20, ownedCapturableZoneCount: 1,
                fleetAdvantage: 0.16f, hasLocalThreat: true, localAdvantage: 0.4f));

            EnemyStrategicDecision decision = model.Evaluate(CreateSnapshot(
                BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard,
                ownShipCount: 3, enemyShipCount: 20, ownedCapturableZoneCount: 1,
                fleetAdvantage: 0.16f, hasCaptureTarget: false, hasOwnBase: false, hasSafeRetreat: false,
                isRegrouped: false));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.Hold));
        }

        [Test]
        public void CorneredWithoutSafeRetreat_EngagesLocalThreatInsteadOfHolding()
        {
            EnemyStrategicDecisionModel model = new EnemyStrategicDecisionModel();
            model.Evaluate(CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard,
                ownShipCount: 7, enemyShipCount: 20, ownedCapturableZoneCount: 1,
                fleetAdvantage: 0.16f, hasLocalThreat: true, localAdvantage: 0.4f));

            EnemyStrategicDecision decision = model.Evaluate(CreateSnapshot(
                BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard,
                ownShipCount: 7, enemyShipCount: 20, ownedCapturableZoneCount: 1,
                fleetAdvantage: 0.16f, hasCaptureTarget: false, hasOwnBase: true, hasSafeRetreat: false,
                hasLocalThreat: true, localAdvantage: 0.4f, isRegrouped: false));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.EngageLocal));
        }

        [TestCase(EnemyAiDifficulty.Easy)]
        [TestCase(EnemyAiDifficulty.UltraHard)]
        public void ActualStationPressure_TriggersDefenseDespiteLowThreatRatio(EnemyAiDifficulty difficulty)
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, difficulty,
                    ownShipCount: 10, enemyShipCount: 1, ownedCapturableZoneCount: 0,
                    fleetAdvantage: 10f, baseThreatRatio: 0.12f, hasStationPressure: true));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.DefendBase));
            Assert.That(decision.CommittedShipCount, Is.GreaterThan(0));
        }

        [Test]
        public void Recovering_StillDefendsTheBase()
        {
            EnemyStrategicDecisionModel model = new EnemyStrategicDecisionModel();
            EnemyAiDifficultyProfile profile = EnemyAiDifficultyProfile.Get(EnemyAiDifficulty.UltraHard);
            model.Evaluate(CreateSnapshot(BattleVictoryCondition.DestroyOpponentBase, EnemyAiDifficulty.UltraHard,
                ownShipCount: 10, enemyShipCount: 12, ownedCapturableZoneCount: 1, fleetAdvantage: 0.7f,
                hasLocalThreat: true, localAdvantage: 0.4f));

            EnemyStrategicDecision decision = model.Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyOpponentBase, EnemyAiDifficulty.UltraHard,
                    ownShipCount: 10, enemyShipCount: 12, ownedCapturableZoneCount: 1, fleetAdvantage: 0.7f,
                    baseThreatRatio: profile.DefenseThreatRatio * 2f));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.DefendBase));
        }

        [TestCase(BattleVictoryCondition.DestroyEnemyFleet)]
        [TestCase(BattleVictoryCondition.DestroyOpponentBase)]
        public void UltraHard_NeitherAssaultsNorHuntsWhenOutmatched(BattleVictoryCondition victoryCondition)
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(victoryCondition, EnemyAiDifficulty.UltraHard,
                    ownShipCount: 10, enemyShipCount: 12, ownedCapturableZoneCount: 2,
                    fleetAdvantage: 0.7f, hasCaptureTarget: false, hasOwnBase: false));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.Hold));
        }

        [TestCase(BattleVictoryCondition.DestroyEnemyFleet)]
        [TestCase(BattleVictoryCondition.DestroyOpponentBase)]
        public void NoEnemyShipsAndNothingToCapture_AssaultsBase(BattleVictoryCondition victoryCondition)
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(victoryCondition, EnemyAiDifficulty.UltraHard,
                    ownShipCount: 18, enemyShipCount: 0, ownedCapturableZoneCount: 1,
                    fleetAdvantage: 7.67f, hasCaptureTarget: false));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.AssaultBase));
        }

        [Test]
        public void OutmatchedOverall_EngagesWeakerHostilesNearFleet()
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard,
                    ownShipCount: 20, enemyShipCount: 115, ownedCapturableZoneCount: 2,
                    fleetAdvantage: 0.52f, hasCaptureTarget: false,
                    hasLocalThreat: true, localAdvantage: 1.5f));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.EngageLocal));
            // A winnable local fight commits the difficulty's share; the rest stays as reserve.
            float share = EnemyAiDifficultyProfile.Get(EnemyAiDifficulty.UltraHard).CommittedFleetRatio;
            Assert.That(decision.CommittedShipCount, Is.EqualTo((int)Math.Ceiling(20 * (decimal)share)));
            Assert.That(decision.CommittedShipCount, Is.InRange(1, 20));
        }

        [Test]
        public void OutmatchedAwayFromHeldGround_PullsBackToTheGatheringPoint()
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                DisengageSnapshot(localAdvantage: 0.3f, canDisengage: true), now: 0f);

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.RetreatValue));
            Assert.That(decision.CommittedShipCount, Is.EqualTo(5));
        }

        [Test]
        public void OutmatchedWithoutAGatheringPoint_StillFightsInPlace()
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                DisengageSnapshot(localAdvantage: 0.3f, canDisengage: false), now: 0f);

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.EngageLocal));
        }

        [Test]
        public void PullBack_HoldsAgainstAnImmediateReturnToTheFight()
        {
            var model = new EnemyStrategicDecisionModel();
            model.Evaluate(DisengageSnapshot(localAdvantage: 0.3f, canDisengage: true), now: 0f);

            Assert.That(model.Evaluate(DisengageSnapshot(localAdvantage: 1.5f, canDisengage: true), now: 1f).State,
                Is.EqualTo(EnemyStrategicState.RetreatValue));
            Assert.That(model.Evaluate(DisengageSnapshot(localAdvantage: 1.5f, canDisengage: true),
                now: EnemyStrategicDecisionModel.MIN_STATE_SECONDS).State, Is.EqualTo(EnemyStrategicState.EngageLocal));
        }

        // Hit-and-run: the strike ships already pull back and return, so the group keeps its fight.
        [TestCase(EnemyStrikePhase.Strike)]
        [TestCase(EnemyStrikePhase.PullBack)]
        [TestCase(EnemyStrikePhase.Recover)]
        public void OutmatchedWithARunningStrikeCycle_FightsInPlaceInsteadOfDisengaging(EnemyStrikePhase phase)
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                DisengageSnapshot(localAdvantage: 0.3f, canDisengage: true).WithStrikePhase(phase), now: 0f);

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.EngageLocal));
        }

        [Test]
        public void StrikeCycleThatEnded_LetsTheOutmatchedGroupDisengageAgain()
        {
            var model = new EnemyStrategicDecisionModel();
            model.Evaluate(DisengageSnapshot(localAdvantage: 0.3f, canDisengage: true)
                .WithStrikePhase(EnemyStrikePhase.PullBack), now: 0f);

            EnemyStrategicDecision decision = model.Evaluate(
                DisengageSnapshot(localAdvantage: 0.3f, canDisengage: true).WithStrikePhase(EnemyStrikePhase.Idle),
                now: 1f);

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.RetreatValue));
        }

        [TestCase(EnemyStrikePhase.Strike)]
        [TestCase(EnemyStrikePhase.PullBack)]
        [TestCase(EnemyStrikePhase.Recover)]
        public void StrikePhase_DoesNotChangeTheStateOfAGroupThatIsNotOutmatched(EnemyStrikePhase phase)
        {
            EnemyStrategicSnapshot snapshot = DisengageSnapshot(localAdvantage: 1.5f, canDisengage: true);

            EnemyStrategicDecision idle = new EnemyStrategicDecisionModel().Evaluate(snapshot, now: 0f);
            EnemyStrategicDecision cycling = new EnemyStrategicDecisionModel().Evaluate(
                snapshot.WithStrikePhase(phase), now: 0f);

            Assert.That(cycling.State, Is.EqualTo(idle.State));
            Assert.That(cycling.CommittedShipCount, Is.EqualTo(idle.CommittedShipCount));
        }

        private static EnemyStrategicSnapshot DisengageSnapshot(float localAdvantage, bool canDisengage) =>
            new EnemyStrategicSnapshot(BattleVictoryCondition.DestroyOpponentBase, EnemyAiDifficulty.UltraHard,
                ownShipCount: 5, enemyShipCount: 12, ownedCapturableZoneCount: 0, fleetAdvantage: 0.4f,
                baseThreatRatio: 0f, hasCaptureTarget: false, hasEnemyBaseTarget: true, hasOwnBase: true,
                localAdvantage: localAdvantage, hasLocalThreat: true, canDisengage: canDisengage);

        [Test]
        public void OutmatchedNearFleet_CommitsEveryoneToTheFight()
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard,
                    ownShipCount: 20, enemyShipCount: 115, ownedCapturableZoneCount: 2,
                    fleetAdvantage: 0.52f, hasCaptureTarget: false,
                    hasLocalThreat: true, localAdvantage: 0.3f));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.EngageLocal));
            Assert.That(decision.CommittedShipCount, Is.EqualTo(20));
        }

        [TestCase(1.2f, EnemyStrategicState.GuardSite)]
        [TestCase(3f, EnemyStrategicState.AssaultBase)]
        public void CenterGuard_YieldsOnlyToDecisiveAssault(float fleetAdvantage, EnemyStrategicState expected)
        {
            var snapshot = new EnemyStrategicSnapshot(BattleVictoryCondition.DestroyOpponentBase,
                EnemyAiDifficulty.UltraHard, 8, 5, 2, fleetAdvantage, 0f, false, true, true,
                hasRaidTarget: true, hasEconomyRaidTarget: true, hasGuardSite: true, isCenterGuardGoal: true, canAssaultBase: true);

            Assert.That(new EnemyStrategicDecisionModel().Evaluate(snapshot).State, Is.EqualTo(expected));
        }

        [Test]
        public void OutmatchedWithNothingToCapture_RaidsUndefendedStructure()
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard,
                    ownShipCount: 20, enemyShipCount: 115, ownedCapturableZoneCount: 2,
                    fleetAdvantage: 0.52f, hasCaptureTarget: false, hasRaidTarget: true));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.RaidStructures));
        }

        [Test]
        public void OutmatchedWithNoTargetAtAll_Holds()
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard,
                    ownShipCount: 20, enemyShipCount: 115, ownedCapturableZoneCount: 2,
                    fleetAdvantage: 0.52f, hasCaptureTarget: false));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.Hold));
        }

        [Test]
        public void EasyDifficulty_CapturesZoneUntilSaferBaseThresholdIsMet()
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyOpponentBase, EnemyAiDifficulty.Easy,
                    ownShipCount: 3, enemyShipCount: 3, ownedCapturableZoneCount: 0,
                    fleetAdvantage: 1f));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.CaptureZone));
        }

        [Test]
        public void NoShips_RebuildsFleet()
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.Medium,
                    ownShipCount: 0, enemyShipCount: 4, ownedCapturableZoneCount: 0,
                    fleetAdvantage: 0.01f, baseThreatRatio: 5f));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.RebuildFleet));
            Assert.That(decision.CommittedShipCount, Is.EqualTo(0));
        }

        [TestCase(EnemyAiDifficulty.Easy, 5)]
        [TestCase(EnemyAiDifficulty.Medium, 7)]
        [TestCase(EnemyAiDifficulty.Hard, 8)]
        [TestCase(EnemyAiDifficulty.UltraHard, 9)]
        public void Difficulty_CommitsExpectedFleetShare(
            EnemyAiDifficulty difficulty,
            int expectedCommittedShips)
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, difficulty,
                    ownShipCount: 10, enemyShipCount: 1, ownedCapturableZoneCount: 0,
                    fleetAdvantage: 10f, hasCaptureTarget: false, hasOwnBase: false));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.HuntFleet));
            Assert.That(decision.CommittedShipCount, Is.EqualTo(expectedCommittedShips));
        }

        [Test]
        public void AvailableObjective_CapturesRegardlessOfOwnedZoneCount(
            [Values] EnemyAiDifficulty difficulty, [Values(0, 1, 2, 8)] int ownedZoneCount)
        {
            // Ahead, but not by enough to press the attack (see ClearAdvantage_AttacksInsteadOfCapturing).
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, difficulty,
                    ownShipCount: 10, enemyShipCount: 4, ownedCapturableZoneCount: ownedZoneCount,
                    fleetAdvantage: EnemyAiDifficultyProfile.Get(difficulty).RequiredAttackRatio));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.CaptureZone));
        }

        [TestCase(EnemyAiDifficulty.Easy)]
        [TestCase(EnemyAiDifficulty.Medium)]
        [TestCase(EnemyAiDifficulty.Hard)]
        [TestCase(EnemyAiDifficulty.UltraHard)]
        public void BaseThreatAtDifficultyRatio_PreemptsMapControl(EnemyAiDifficulty difficulty)
        {
            EnemyAiDifficultyProfile profile = EnemyAiDifficultyProfile.Get(difficulty);
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, difficulty,
                    ownShipCount: 4, enemyShipCount: 4, ownedCapturableZoneCount: 0,
                    fleetAdvantage: 1f, baseThreatRatio: profile.DefenseThreatRatio));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.DefendBase));
        }

        [TestCase(EnemyAiDifficulty.Easy)]
        [TestCase(EnemyAiDifficulty.UltraHard)]
        public void WeakBaseThreat_DoesNotPullFleetHome(EnemyAiDifficulty difficulty)
        {
            EnemyAiDifficultyProfile profile = EnemyAiDifficultyProfile.Get(difficulty);
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, difficulty,
                    ownShipCount: 4, enemyShipCount: 4, ownedCapturableZoneCount: 2,
                    fleetAdvantage: 4f, baseThreatRatio: profile.DefenseThreatRatio * 0.5f));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.HuntFleet));
        }

        [Test]
        public void OutmatchedFleet_FightsEvenWithSafeHome()
        {
            EnemyAiDifficultyProfile profile = EnemyAiDifficultyProfile.Get(EnemyAiDifficulty.Medium);
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.Medium,
                    ownShipCount: 6, enemyShipCount: 2, ownedCapturableZoneCount: 2,
                    fleetAdvantage: 1f, hasLocalThreat: true, localAdvantage: profile.RetreatAdvantage));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.EngageLocal));
            Assert.That(decision.CommittedShipCount, Is.EqualTo(6));
        }

        [Test]
        public void OutmatchedArmyFarAway_KeepsCapturingInsteadOfRetreating()
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard,
                    ownShipCount: 3, enemyShipCount: 15, ownedCapturableZoneCount: 2,
                    fleetAdvantage: 0.05f));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.CaptureZone));
        }

        [Test]
        public void EvenTeams_ExpandBeforeHunting()
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.Medium,
                    ownShipCount: 5, enemyShipCount: 5, ownedCapturableZoneCount: 2,
                    fleetAdvantage: 1.05f));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.CaptureZone));
        }

        [Test]
        public void NothingLeftToCapture_HuntsWhenMatchupAllows()
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.Medium,
                    ownShipCount: 5, enemyShipCount: 5, ownedCapturableZoneCount: 4,
                    fleetAdvantage: 1.05f, hasCaptureTarget: false));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.HuntFleet));
        }

        [Test]
        public void UnfavorableMatchup_TakesMapControlInsteadOfHunting()
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.Medium,
                    ownShipCount: 6, enemyShipCount: 3, ownedCapturableZoneCount: 2,
                    fleetAdvantage: 0.85f));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.CaptureZone));
        }

        [Test]
        public void ExistingHunt_ResumesExpansionWhenClearAdvantageEnds()
        {
            EnemyStrategicDecisionModel model = new EnemyStrategicDecisionModel();
            EnemyStrategicDecision initial = model.Evaluate(CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.Medium,
                ownShipCount: 6, enemyShipCount: 3, ownedCapturableZoneCount: 2,
                fleetAdvantage: 3f));
            Assert.That(initial.State, Is.EqualTo(EnemyStrategicState.HuntFleet));
            EnemyStrategicSnapshot modestAdvantage = CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet,
                EnemyAiDifficulty.Medium, ownShipCount: 6, enemyShipCount: 3,
                ownedCapturableZoneCount: 2, fleetAdvantage: 1.2f);

            Assert.That(model.Evaluate(modestAdvantage).State, Is.EqualTo(EnemyStrategicState.CaptureZone));
            Assert.That(new EnemyStrategicDecisionModel().Evaluate(modestAdvantage).State,
                Is.EqualTo(EnemyStrategicState.CaptureZone));
        }

        [TestCase(EnemyAiDifficulty.Easy)]
        [TestCase(EnemyAiDifficulty.Medium)]
        [TestCase(EnemyAiDifficulty.Hard)]
        [TestCase(EnemyAiDifficulty.UltraHard)]
        public void NothingToCapture_BaseObjectiveAssaultsAtDifficultyThreshold(EnemyAiDifficulty difficulty)
        {
            EnemyAiDifficultyProfile profile = EnemyAiDifficultyProfile.Get(difficulty);
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyOpponentBase, difficulty,
                    ownShipCount: 6, enemyShipCount: 4, ownedCapturableZoneCount: 2,
                    fleetAdvantage: profile.RequiredAttackRatio, hasCaptureTarget: false));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.AssaultBase));
        }

        [TestCase(EnemyAiDifficulty.Easy)]
        [TestCase(EnemyAiDifficulty.Medium)]
        [TestCase(EnemyAiDifficulty.Hard)]
        [TestCase(EnemyAiDifficulty.UltraHard)]
        public void ClearAdvantage_FleetObjectiveHuntsEnemy(EnemyAiDifficulty difficulty)
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, difficulty,
                    ownShipCount: 10, enemyShipCount: 1, ownedCapturableZoneCount: 2,
                    fleetAdvantage: 10f));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.HuntFleet));
        }

        [TestCase(EnemyAiDifficulty.Easy, 4f, 0.5f, 1.5f)]
        [TestCase(EnemyAiDifficulty.Medium, 2.5f, 0.65f, 1.25f)]
        [TestCase(EnemyAiDifficulty.Hard, 1.25f, 0.8f, 1f)]
        [TestCase(EnemyAiDifficulty.UltraHard, 0.5f, 0.85f, 0.75f)]
        public void DifficultyProfile_UsesExpectedStrategicConfiguration(
            EnemyAiDifficulty difficulty,
            float decisionInterval,
            float committedFleetRatio,
            float defenseThreatRatio)
        {
            EnemyAiDifficultyProfile profile = EnemyAiDifficultyProfile.Get(difficulty);

            Assert.That(profile.DecisionInterval, Is.EqualTo(decisionInterval));
            Assert.That(profile.CommittedFleetRatio, Is.EqualTo(committedFleetRatio));
            Assert.That(profile.DefenseThreatRatio, Is.EqualTo(defenseThreatRatio));
            Assert.That(profile.RetreatAdvantage, Is.LessThan(profile.HuntAdvantage));
            Assert.That(EnemyAiDifficultyProfile.Get(difficulty), Is.SameAs(profile));
        }

        [Test]
        public void SmallRaid_IsAnsweredByADetachmentNotTheWholeFleet()
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard,
                    ownShipCount: 20, enemyShipCount: 1, ownedCapturableZoneCount: 0,
                    fleetAdvantage: 10f, baseThreatRatio: 0.2f, hasStationPressure: true));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.DefendBase));
            Assert.That(decision.CommittedShipCount, Is.GreaterThan(0).And.LessThan(20));
        }

        [Test]
        public void CriticalStation_IsDefendedByTheWholeFleet()
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard,
                    ownShipCount: 20, enemyShipCount: 1, ownedCapturableZoneCount: 0,
                    fleetAdvantage: 10f, baseThreatRatio: 0.2f, hasStationPressure: true, isStationCritical: true));

            Assert.That(decision.CommittedShipCount, Is.EqualTo(20));
        }

        [Test]
        public void StrongerAttackers_GetALargerDefenseDetachment()
        {
            int Committed(float ratio) => new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard,
                    ownShipCount: 20, enemyShipCount: 1, ownedCapturableZoneCount: 0,
                    fleetAdvantage: 10f, baseThreatRatio: ratio, hasStationPressure: true)).CommittedShipCount;

            Assert.That(Committed(0.6f), Is.GreaterThan(Committed(0.2f)));
        }

        [Test]
        public void DifficultyProfile_HarderAiDefendsEarlier()
        {
            Assert.That(EnemyAiDifficultyProfile.Get(EnemyAiDifficulty.UltraHard).DefenseThreatRatio,
                Is.LessThan(EnemyAiDifficultyProfile.Get(EnemyAiDifficulty.Hard).DefenseThreatRatio));
            Assert.That(EnemyAiDifficultyProfile.Get(EnemyAiDifficulty.Hard).DefenseThreatRatio,
                Is.LessThan(EnemyAiDifficultyProfile.Get(EnemyAiDifficulty.Medium).DefenseThreatRatio));
            Assert.That(EnemyAiDifficultyProfile.Get(EnemyAiDifficulty.Medium).DefenseThreatRatio,
                Is.LessThan(EnemyAiDifficultyProfile.Get(EnemyAiDifficulty.Easy).DefenseThreatRatio));
        }

        [Test]
        public void CaptureDetachment_KeepsExpandingDuringMainFleetDefense()
        {
            EnemyStrategicSnapshot snapshot = CreateSnapshot(BattleVictoryCondition.DestroyOpponentBase,
                EnemyAiDifficulty.UltraHard, ownShipCount: 1, enemyShipCount: 3,
                ownedCapturableZoneCount: 0, fleetAdvantage: 3f, hasStationPressure: true);

            Assert.That(new EnemyStrategicDecisionModel().Evaluate(snapshot).State,
                Is.EqualTo(EnemyStrategicState.DefendBase));
            Assert.That(new EnemyStrategicDecisionModel().Evaluate(snapshot, captureDetachment: true).State,
                Is.EqualTo(EnemyStrategicState.CaptureZone));
        }

        [Test]
        public void CaptureDetachment_FightsItsOwnThreatWithoutCaptureTarget()
        {
            EnemyStrategicSnapshot snapshot = CreateSnapshot(BattleVictoryCondition.DestroyOpponentBase,
                EnemyAiDifficulty.UltraHard, ownShipCount: 1, enemyShipCount: 3,
                ownedCapturableZoneCount: 0, fleetAdvantage: 0.2f, localAdvantage: 0.2f,
                hasCaptureTarget: false, hasLocalThreat: true, hasStationPressure: true);

            Assert.That(new EnemyStrategicDecisionModel().Evaluate(snapshot, captureDetachment: true).State,
                Is.EqualTo(EnemyStrategicState.EngageLocal));
        }

        // J1 (battle 20261211_095512): while the station's defense holds, the main force leaves the station to its home
        // guard and hunts, takes a zone or raids under the normal rules; without the release it defends as before.
        [TestCase(true, false, false, EnemyStrategicState.HuntFleet)]
        [TestCase(false, true, false, EnemyStrategicState.CaptureZone)]
        [TestCase(false, false, true, EnemyStrategicState.RaidStructures)]
        public void StrikingBack_MainForceFollowsTheNormalRulesUnderStationPressure(bool canHunt, bool capture,
            bool raid, EnemyStrategicState expected)
        {
            EnemyStrategicSnapshot Snapshot(bool strikesBack) => CreateSnapshot(
                BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard, ownShipCount: 6,
                enemyShipCount: 3, ownedCapturableZoneCount: 1, fleetAdvantage: 3f, baseThreatRatio: 0.5f,
                hasCaptureTarget: capture, hasRaidTarget: raid, hasEconomyRaidTarget: raid, hasStationPressure: true,
                // Station pressure keeps the base assault and must-spend blocked (EnemyStrategicContextBuilder).
                canAssaultBase: false, canHuntFleet: canHunt, mustSpend: false, strikesBack: strikesBack);

            Assert.That(new EnemyStrategicDecisionModel().Evaluate(Snapshot(strikesBack: false)).State,
                Is.EqualTo(EnemyStrategicState.DefendBase), "Without the release the whole main force defends.");
            Assert.That(new EnemyStrategicDecisionModel().Evaluate(Snapshot(strikesBack: true)).State,
                Is.EqualTo(expected));
        }

        [Test]
        public void StrikingBack_LeavesAnOngoingDefenseAtOnce()
        {
            var model = new EnemyStrategicDecisionModel();
            EnemyStrategicSnapshot Snapshot(bool strikesBack) => CreateSnapshot(
                BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard, ownShipCount: 6,
                enemyShipCount: 3, ownedCapturableZoneCount: 1, fleetAdvantage: 3f, baseThreatRatio: 0.5f,
                hasCaptureTarget: false, hasStationPressure: true, canAssaultBase: false, strikesBack: strikesBack);
            Assert.That(model.Evaluate(Snapshot(false), now: 0f).State, Is.EqualTo(EnemyStrategicState.DefendBase));

            EnemyStrategicDecision released = model.Evaluate(Snapshot(true), now: 1f);

            Assert.That(released.State, Is.Not.EqualTo(EnemyStrategicState.DefendBase),
                "The defense's minimum hold does not keep a released main force home.");
        }

        [Test]
        public void HomeGuard_DefendsWithEveryShipItHolds()
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard,
                    ownShipCount: 4, enemyShipCount: 3, ownedCapturableZoneCount: 0,
                    fleetAdvantage: 10f, baseThreatRatio: 0.2f, hasStationPressure: true, isHomeGuard: true));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.DefendBase));
            Assert.That(decision.CommittedShipCount, Is.EqualTo(4),
                "The planner sized the guard to the detachment; a raid-sized share would leave guard ships idle.");
        }

        // J1: detachment share = clamp(hold advantage / defense advantage, MIN_DEFENSE_SHARE, 1).
        [TestCase(6f)]
        [TestCase(3f)]
        [TestCase(2f)]
        public void DetachmentShips_FollowsTheDefenseAdvantage(float advantage)
        {
            const int HOME_SHIPS = 12;
            double share = Math.Min(1.0, Math.Max(EnemyStrategicDecisionModel.MIN_DEFENSE_SHARE,
                EnemyStationPressureTracker.DEFENSE_HOLDS_ADVANTAGE / (double)advantage));

            Assert.That(EnemyDefendBaseState.DetachmentShips(HOME_SHIPS, advantage),
                Is.EqualTo((int)Math.Ceiling(Math.Round(HOME_SHIPS * share, 4))));
        }

        [Test]
        public void DetachmentShips_KeepsTheMinimumShareAndAtLeastOneShip()
        {
            Assert.That(EnemyDefendBaseState.DetachmentShips(9, 6f),
                Is.EqualTo((int)Math.Ceiling(9 * (decimal)EnemyStrategicDecisionModel.MIN_DEFENSE_SHARE)),
                "At advantage 6 the minimum defense share decides.");
            Assert.That(EnemyDefendBaseState.DetachmentShips(9, 3f), Is.EqualTo(6), "Two thirds stay.");
            Assert.That(EnemyDefendBaseState.DetachmentShips(9, 2f), Is.EqualTo(9), "Everyone stays.");
            Assert.That(EnemyDefendBaseState.DetachmentShips(1, float.PositiveInfinity), Is.EqualTo(1));
        }

        // F7 (battle 20261214_190313): the ally raided with 1–3 ships and retreated as soon as defenders arrived. A group
        // below the minimum raid body does not raid.
        [Test]
        public void ExposedMine_IsNotRaidedBelowTheMinimumRaidBody()
        {
            Assert.That(new EnemyStrategicDecisionModel().Evaluate(CreateSnapshot(
                    BattleVictoryCondition.DestroyOpponentBase, EnemyAiDifficulty.UltraHard,
                    EnemyRaidStructuresState.MIN_RAID_SHIPS - 1, 3, 1, 1f,
                    hasRaidTarget: true, hasEconomyRaidTarget: true)).State,
                Is.Not.EqualTo(EnemyStrategicState.RaidStructures));
        }

        [Test]
        public void ExposedMine_InterruptsExpansionDespiteCaptureHysteresis()
        {
            EnemyStrategicDecisionModel model = new EnemyStrategicDecisionModel();
            Assert.That(model.Evaluate(CreateSnapshot(BattleVictoryCondition.DestroyOpponentBase,
                EnemyAiDifficulty.UltraHard, 3, 3, 1, 1f)).State,
                Is.EqualTo(EnemyStrategicState.CaptureZone));

            Assert.That(model.Evaluate(CreateSnapshot(BattleVictoryCondition.DestroyOpponentBase,
                EnemyAiDifficulty.UltraHard, 3, 3, 1, 1f,
                hasRaidTarget: true, hasEconomyRaidTarget: true)).State,
                Is.EqualTo(EnemyStrategicState.RaidStructures));
        }

        [TestCase(true, false, 100f, 1f, EnemyStrategicState.DefendBase)]
        [TestCase(false, true, 100f, 1f, EnemyStrategicState.CaptureZone)]
        [TestCase(false, false, 0.5f, 1f, EnemyStrategicState.EngageLocal)]
        [TestCase(false, false, 100f, 3f, EnemyStrategicState.AssaultBase)]
        public void MiningRaid_DoesNotOverrideEmergencyOrDecisiveAttack(bool stationPressure,
            bool threatenedSite, float localAdvantage, float fleetAdvantage, EnemyStrategicState expected)
        {
            EnemyStrategicDecisionModel model = new EnemyStrategicDecisionModel();
            model.Evaluate(CreateSnapshot(BattleVictoryCondition.DestroyOpponentBase,
                EnemyAiDifficulty.UltraHard, 3, 3, 1, 1f,
                hasRaidTarget: true, hasEconomyRaidTarget: true));

            Assert.That(model.Evaluate(CreateSnapshot(BattleVictoryCondition.DestroyOpponentBase,
                EnemyAiDifficulty.UltraHard, 3, 3, 1, fleetAdvantage,
                hasRaidTarget: true, hasEconomyRaidTarget: true, hasStationPressure: stationPressure,
                // A low local advantage only means something when hostiles are actually near the fleet.
                hasThreatenedSite: threatenedSite, localAdvantage: localAdvantage,
                hasLocalThreat: localAdvantage < 1f)).State, Is.EqualTo(expected));
        }

        // 2026-11-29 F6: a new capture under a local fight needs a clear local margin over the retreat line.
        [Test]
        public void NewCapture_UnderANearlyLostLocalFightIsNotStarted()
        {
            float line = EnemyAiDifficultyProfile.Get(EnemyAiDifficulty.UltraHard).RetreatAdvantage;
            float thin = line * (1f + EnemyStrategicDecisionModel.CAPTURE_LOCAL_MARGIN) * 0.5f;
            float clear = line * EnemyStrategicDecisionModel.CAPTURE_LOCAL_MARGIN * 1.5f;

            EnemyStrategicDecision thinFight = new EnemyStrategicDecisionModel().Evaluate(CreateSnapshot(
                BattleVictoryCondition.DestroyOpponentBase, EnemyAiDifficulty.UltraHard, 3, 3, 1, 1f,
                hasLocalThreat: true, localAdvantage: thin), captureDetachment: true);
            EnemyStrategicDecision clearFight = new EnemyStrategicDecisionModel().Evaluate(CreateSnapshot(
                BattleVictoryCondition.DestroyOpponentBase, EnemyAiDifficulty.UltraHard, 3, 3, 1, 1f,
                hasLocalThreat: true, localAdvantage: clear), captureDetachment: true);

            Assert.That(thinFight.State, Is.Not.EqualTo(EnemyStrategicState.CaptureZone));
            Assert.That(clearFight.State, Is.EqualTo(EnemyStrategicState.CaptureZone));
        }

        // Battle 20261222_182615: a group beside a hostile fleet flipped between raid and local fight every 8 s.
        [Test]
        public void NewRaid_UnderALocalThreatNeedsTheCaptureMargin_ARunningRaidContinues()
        {
            float line = EnemyAiDifficultyProfile.Get(EnemyAiDifficulty.UltraHard).RetreatAdvantage;
            float thin = line * (1f + EnemyStrategicDecisionModel.CAPTURE_LOCAL_MARGIN) * 0.5f;
            float clear = line * EnemyStrategicDecisionModel.CAPTURE_LOCAL_MARGIN * 1.5f;
            EnemyStrategicSnapshot Snapshot(bool threat, float local, bool mustSpend = false, float fleet = 1f) => CreateSnapshot(
                BattleVictoryCondition.DestroyOpponentBase, EnemyAiDifficulty.UltraHard,
                EnemyRaidStructuresState.MIN_RAID_SHIPS, 3, 1, fleet, hasCaptureTarget: false,
                hasRaidTarget: true, hasEconomyRaidTarget: true, hasLocalThreat: threat, localAdvantage: local,
                canAssaultBase: false, canHuntFleet: false, mustSpend: mustSpend);
            var refused = new EnemyStrategicDecisionModel();
            var running = new EnemyStrategicDecisionModel();

            Assert.That(refused.Evaluate(Snapshot(threat: true, thin)).State, Is.EqualTo(EnemyStrategicState.EngageLocal));
            Assert.That(refused.RaidRefused, Is.True);
            Assert.That(new EnemyStrategicDecisionModel().Evaluate(Snapshot(threat: true, clear)).State,
                Is.EqualTo(EnemyStrategicState.RaidStructures), "A clear local margin allows the raid.");
            // Below the must-spend hunt line the raid is the first must-spend rule (0.86 over the last-resort hunt).
            Assert.That(new EnemyStrategicDecisionModel().Evaluate(Snapshot(threat: true, thin, mustSpend: true,
                    fleet: EnemyStrategicDecisionModel.MUST_SPEND_HUNT_ADVANTAGE * 0.5f)).State,
                Is.EqualTo(EnemyStrategicState.RaidStructures), "Must-spend keeps its own order.");
            Assert.That(running.Evaluate(Snapshot(threat: false, thin)).State,
                Is.EqualTo(EnemyStrategicState.RaidStructures), "Without a local threat the rating does not matter.");
            Assert.That(running.Evaluate(Snapshot(threat: true, thin)).State,
                Is.EqualTo(EnemyStrategicState.RaidStructures), "A raid under way continues.");
            Assert.That(running.RaidRefused, Is.False);
        }

        [Test]
        public void CaptureDetachment_KeepsCapturingWhileCombatGroupCanRaidMines()
        {
            EnemyStrategicSnapshot snapshot = CreateSnapshot(BattleVictoryCondition.DestroyOpponentBase,
                EnemyAiDifficulty.UltraHard, 1, 3, 1, 1f,
                hasRaidTarget: true, hasEconomyRaidTarget: true);

            Assert.That(new EnemyStrategicDecisionModel().Evaluate(snapshot, captureDetachment: true).State,
                Is.EqualTo(EnemyStrategicState.CaptureZone));
        }

        [TestCase(true, EnemyStrategicState.CaptureZone)]
        [TestCase(false, EnemyStrategicState.Hold)]
        public void InsufficientTargetForce_ReconsidersNonOffensiveObjectives(bool capture, EnemyStrategicState expected)
        {
            EnemyStrategicSnapshot snapshot = CreateSnapshot(BattleVictoryCondition.DestroyOpponentBase,
                EnemyAiDifficulty.UltraHard, 3, 3, 1, 3f, hasCaptureTarget: capture,
                hasRaidTarget: true, hasEconomyRaidTarget: true);
            EnemyStrategicDecisionModel model = new EnemyStrategicDecisionModel();
            Assert.That(model.Evaluate(snapshot).State, Is.EqualTo(EnemyStrategicState.AssaultBase));
            Assert.That(model.Evaluate(snapshot, allowOffense: false).State, Is.EqualTo(expected));
        }

        [Test]
        public void SecuredCenter_ConsolidatesUntilTheAssaultGateOpens_AndReturnsWhenItCloses()
        {
            var model = new EnemyStrategicDecisionModel();
            EnemyStrategicSnapshot held = CreateSnapshot(BattleVictoryCondition.DestroyOpponentBase,
                EnemyAiDifficulty.UltraHard, 8, 0, 3, 10f, hasCaptureTarget: false,
                canAssaultBase: false, canHuntFleet: false, hasSecuredCenter: true);
            Assert.That(model.Evaluate(held).State, Is.EqualTo(EnemyStrategicState.Consolidate));

            EnemyStrategicSnapshot attack = CreateSnapshot(BattleVictoryCondition.DestroyOpponentBase,
                EnemyAiDifficulty.UltraHard, 8, 0, 3, 10f, hasCaptureTarget: false,
                canAssaultBase: true, canHuntFleet: false, hasSecuredCenter: true);
            Assert.That(model.Evaluate(attack).State, Is.EqualTo(EnemyStrategicState.AssaultBase));
            Assert.That(model.Evaluate(held).State, Is.EqualTo(EnemyStrategicState.Consolidate));
        }

        // 2026-11-27: a held center with no assault gate hunts only when the fleet clearly outmatches the enemy (the
        // context builder then opens CanHuntFleet); a fleet that is only stronger keeps the center.
        [Test]
        public void SecuredCenter_WithoutAssault_HuntsOnlyAtThePressAdvantage()
        {
            EnemyAiDifficultyProfile profile = EnemyAiDifficultyProfile.Get(EnemyAiDifficulty.Medium);
            float press = profile.RequiredAttackRatio * EnemyStrategicDecisionModel.PRESS_ADVANTAGE_SCALE;
            EnemyStrategicSnapshot clearly = CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet,
                EnemyAiDifficulty.Medium, 28, 10, 3, press * 2f, hasCaptureTarget: false,
                canAssaultBase: false, canHuntFleet: true, hasSecuredCenter: true);
            Assert.That(new EnemyStrategicDecisionModel().Evaluate(clearly).State,
                Is.EqualTo(EnemyStrategicState.HuntFleet));

            EnemyStrategicSnapshot onlyStronger = CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet,
                EnemyAiDifficulty.Medium, 28, 10, 3, (profile.RequiredAttackRatio + press) / 2f,
                hasCaptureTarget: false, canAssaultBase: false, canHuntFleet: true, hasSecuredCenter: true);
            Assert.That(new EnemyStrategicDecisionModel().Evaluate(onlyStronger).State,
                Is.EqualTo(EnemyStrategicState.Consolidate));
        }

        // S1 / S2: stations die in every mode. Against the enemy fleet a hunt target away from a station comes first;
        // with none (the fleet sits at its station) the station is assaulted.
        [TestCase(true, EnemyStrategicState.HuntFleet)]
        [TestCase(false, EnemyStrategicState.AssaultBase)]
        public void FleetObjective_AssaultsTheStationWhenNoHuntTargetIsLeft(bool canHuntFleet,
            EnemyStrategicState expected)
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard,
                    ownShipCount: 12, enemyShipCount: 6, ownedCapturableZoneCount: 2,
                    fleetAdvantage: EnemyAiDifficultyProfile.Get(EnemyAiDifficulty.UltraHard).RequiredAttackRatio *
                        EnemyStrategicDecisionModel.PRESS_ADVANTAGE_SCALE,
                    hasCaptureTarget: false, canHuntFleet: canHuntFleet));

            Assert.That(decision.State, Is.EqualTo(expected));
        }

        // S4: in the end game the whole fleet assaults without the center and before further expansion.
        [Test]
        public void EndGame_WholeFleetAssaultsWithoutTheCenter()
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard,
                    ownShipCount: 20, enemyShipCount: 8, ownedCapturableZoneCount: 2,
                    fleetAdvantage: EnemyAiDifficultyProfile.Get(EnemyAiDifficulty.UltraHard).RequiredAttackRatio,
                    canHuntFleet: false, isEndGame: true));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.AssaultBase));
            Assert.That(decision.CommittedShipCount, Is.EqualTo(20));
        }

        // Faction sweep 2026-12-05: the losing side kept landing a few ships, so the must-spend hunt always had a target
        // and the leader never attacked the base. With the assault gate open, the end game goes for the base. H1
        // (battle 20261210_181431): with must-spend the gate need not open; MustSpendEndGame assaults (was HuntFleet).
        [TestCase(true, EnemyStrategicState.AssaultBase)]
        [TestCase(false, EnemyStrategicState.AssaultBase)]
        public void EndGame_OpenAssaultGateBeatsTheMustSpendHunt(bool canAssault, EnemyStrategicState expected)
        {
            float ratio = EnemyAiDifficultyProfile.Get(EnemyAiDifficulty.UltraHard).RequiredAttackRatio;
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard,
                    ownShipCount: 14, enemyShipCount: 3, ownedCapturableZoneCount: 2, fleetAdvantage: ratio * 3f,
                    canAssaultBase: canAssault, canHuntFleet: true, isEndGame: true, mustSpend: true));

            Assert.That(decision.State, Is.EqualTo(expected));
        }

        // User battle 2026-12-06 16:14: 0 raids in 30 min while the center and outer zones could not be taken.
        [TestCase(true, EnemyStrategicState.RaidStructures)]
        [TestCase(false, EnemyStrategicState.GuardSite)]
        public void Sabotage_ANonCapturableHostileZoneLosesItsExposedStructures(bool sabotage,
            EnemyStrategicState expected)
        {
            // A center-guard fleet: without a sabotage target no raid rule applies, so it guards.
            var snapshot = new EnemyStrategicSnapshot(BattleVictoryCondition.DestroyEnemyFleet,
                EnemyAiDifficulty.UltraHard, ownShipCount: 10, enemyShipCount: 10, ownedCapturableZoneCount: 2,
                fleetAdvantage: 1f, baseThreatRatio: 0f, hasCaptureTarget: false, hasEnemyBaseTarget: true,
                hasOwnBase: true, hasRaidTarget: true, hasGuardSite: true, isCenterGuardGoal: true,
                canAssaultBase: false, canHuntFleet: false, hasSabotageTarget: sabotage);

            Assert.That(new EnemyStrategicDecisionModel().Evaluate(snapshot).State, Is.EqualTo(expected));
        }

        [Test]
        public void IsLosingFight_NeedsHalfTheStartRatingAndBelowEven()
        {
            Assert.That(EnemyStrategicDecisionModel.IsLosingFight(0.6f, 1.4f), Is.True);
            Assert.That(EnemyStrategicDecisionModel.IsLosingFight(0.8f, 1.4f), Is.False, "Not yet half the start.");
            Assert.That(EnemyStrategicDecisionModel.IsLosingFight(1.2f, 4f), Is.False, "Still above an even fight.");
            Assert.That(EnemyStrategicDecisionModel.IsLosingFight(0.1f, float.NaN), Is.False, "No fight under way.");
        }

        [Test]
        public void MidGame_SameFleetKeepsExpanding()
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard,
                    ownShipCount: 20, enemyShipCount: 8, ownedCapturableZoneCount: 2,
                    fleetAdvantage: EnemyAiDifficultyProfile.Get(EnemyAiDifficulty.UltraHard).RequiredAttackRatio,
                    canHuntFleet: false));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.CaptureZone));
        }

        // S6: allied human ships at a hostile station pull the main force into their assault.
        [Test]
        public void AllyAssault_JoinsTheAlliedAssault()
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard,
                    ownShipCount: 8, enemyShipCount: 8, ownedCapturableZoneCount: 2,
                    fleetAdvantage: EnemyAiDifficultyProfile.Get(EnemyAiDifficulty.UltraHard).RequiredAttackRatio,
                    canHuntFleet: false, joinsAllyAssault: true));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.AssaultBase));
            Assert.That(decision.Reason, Is.EqualTo("Joining an allied assault."));
        }

        // L1 (20:43 log): after the first station fell the ally hunted the fleet while the second station stood. In the
        // end game and in an allied assault a hunt target no longer pulls the fleet off the station.
        [TestCase(true, false)]
        [TestCase(false, true)]
        public void EndGameOrAllyAssault_KeepsAssaultingWhileAHuntTargetExists(bool isEndGame, bool joinsAllyAssault)
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard,
                    ownShipCount: 12, enemyShipCount: 6, ownedCapturableZoneCount: 2,
                    fleetAdvantage: EnemyAiDifficultyProfile.Get(EnemyAiDifficulty.UltraHard).RequiredAttackRatio *
                        EnemyStrategicDecisionModel.PRESS_ADVANTAGE_SCALE,
                    hasCaptureTarget: false, canHuntFleet: true, isEndGame: isEndGame,
                    joinsAllyAssault: joinsAllyAssault));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.AssaultBase));
        }

        // G3 (2026-11-30): a rich AI at the cap attacks even when outmatched, with the whole fleet; it never holds or
        // pulls back. L7: below an even fight a zone comes before the enemy fleet; the fleet is the last target.
        [TestCase(true, true, 0.5f, EnemyStrategicState.CaptureZone)]
        [TestCase(true, false, 0.5f, EnemyStrategicState.HuntFleet)]
        [TestCase(true, true, 1.5f, EnemyStrategicState.HuntFleet)]
        [TestCase(false, true, 0.5f, EnemyStrategicState.CaptureZone)]
        [TestCase(false, false, 0.5f, EnemyStrategicState.AssaultBase)]
        public void MustSpend_AttacksWithTheWholeFleetEvenWhenOutmatched(bool enemyShips, bool captureTarget,
            float fleetAdvantage, EnemyStrategicState expected)
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard,
                    ownShipCount: 10, enemyShipCount: enemyShips ? 12 : 0, ownedCapturableZoneCount: 2,
                    fleetAdvantage: fleetAdvantage, hasCaptureTarget: captureTarget, canAssaultBase: false,
                    canHuntFleet: false, mustSpend: true));

            Assert.That(decision.State, Is.EqualTo(expected));
            Assert.That(decision.CommittedShipCount, Is.EqualTo(10));
        }

        [Test]
        public void MustSpend_DoesNotDisengageFromALosingLocalFight()
        {
            EnemyAiDifficultyProfile profile = EnemyAiDifficultyProfile.Get(EnemyAiDifficulty.UltraHard);
            EnemyStrategicSnapshot Snapshot(bool mustSpend) => new EnemyStrategicSnapshot(
                BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard, ownShipCount: 6,
                enemyShipCount: 8, ownedCapturableZoneCount: 1, fleetAdvantage: 0.5f, baseThreatRatio: 0f,
                hasCaptureTarget: false, hasEnemyBaseTarget: true, hasOwnBase: true,
                localAdvantage: profile.RetreatAdvantage * 0.5f, hasLocalThreat: true, canDisengage: true,
                canHuntFleet: true, mustSpend: mustSpend);

            Assert.That(new EnemyStrategicDecisionModel().Evaluate(Snapshot(false)).State,
                Is.EqualTo(EnemyStrategicState.RetreatValue), "Without must-spend the outmatched fleet pulls back.");
            Assert.That(new EnemyStrategicDecisionModel().Evaluate(Snapshot(true)).State,
                Is.Not.EqualTo(EnemyStrategicState.RetreatValue));
        }

        // P1c F-c (battle 145834): the capture group engaged at 4.96, fell to 0.89 and 0.59 and fought on to the
        // retreat line; 20 of 22 ships were lost.
        [Test]
        public void LocalFight_ThatTurnedAgainstTheGroupPullsBackAboveTheRetreatLine()
        {
            EnemyAiDifficultyProfile profile = EnemyAiDifficultyProfile.Get(EnemyAiDifficulty.UltraHard);
            float live = (profile.RetreatAdvantage + EnemyStrategicDecisionModel.EVEN_FIGHT) * 0.5f;
            EnemyStrategicSnapshot Snapshot(float fightStart, bool canDisengage = true, bool mustSpend = false) =>
                new EnemyStrategicSnapshot(
                    BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard, ownShipCount: 6,
                    enemyShipCount: 8, ownedCapturableZoneCount: 1, fleetAdvantage: 1f, baseThreatRatio: 0f,
                    hasCaptureTarget: false, hasEnemyBaseTarget: true, hasOwnBase: true, localAdvantage: live,
                    localRaw: live, hasLocalThreat: true, canDisengage: canDisengage, mustSpend: mustSpend,
                    fightStartLocal: fightStart);
            float lost = live * EnemyStrategicDecisionModel.LOSING_FIGHT_DROP * 2f;
            float steady = live * EnemyStrategicDecisionModel.LOSING_FIGHT_DROP * 0.9f;
            var model = new EnemyStrategicDecisionModel();

            EnemyStrategicDecision decision = model.Evaluate(Snapshot(lost), now: 0f);

            Assert.That(live, Is.GreaterThan(profile.RetreatAdvantage), "The live rating is above the retreat line.");
            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.RetreatValue));
            Assert.That(model.Bypass, Is.EqualTo(EnemyStateBypass.LosingFight));
            Assert.That(new EnemyStrategicDecisionModel().Evaluate(Snapshot(steady), now: 0f).State,
                Is.Not.EqualTo(EnemyStrategicState.RetreatValue), "A fight that did not halve is not lost.");
            Assert.That(new EnemyStrategicDecisionModel().Evaluate(Snapshot(float.NaN), now: 0f).State,
                Is.Not.EqualTo(EnemyStrategicState.RetreatValue), "No fight start, no losing fight.");
            Assert.That(new EnemyStrategicDecisionModel().Evaluate(Snapshot(lost, canDisengage: false), now: 0f).State,
                Is.Not.EqualTo(EnemyStrategicState.RetreatValue), "On held ground the group fights on.");
            Assert.That(new EnemyStrategicDecisionModel().Evaluate(Snapshot(lost, mustSpend: true), now: 0f).State,
                Is.Not.EqualTo(EnemyStrategicState.RetreatValue), "Must-spend accepts losses.");
        }

        // Battle 20261206_181755: the Empire AI re-joined an allied assault 8 s after each losing-fight retreat, 8 times.
        [Test]
        public void Assault_LostToALosingFight_WaitsTheRetryTimeBeforeAssaultingAgain()
        {
            EnemyAiDifficultyProfile profile = EnemyAiDifficultyProfile.Get(EnemyAiDifficulty.UltraHard);
            float live = (profile.RetreatAdvantage + EnemyStrategicDecisionModel.EVEN_FIGHT) * 0.5f;
            EnemyStrategicSnapshot Snapshot(bool inFight) => new EnemyStrategicSnapshot(
                BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard, ownShipCount: 10,
                enemyShipCount: 10, ownedCapturableZoneCount: 1, fleetAdvantage: 2f, baseThreatRatio: 0f,
                hasCaptureTarget: false, hasEnemyBaseTarget: true, hasOwnBase: true,
                localAdvantage: inFight ? live : CombatMatchup.MAX_ADVANTAGE, localRaw: inFight ? live : float.NaN,
                hasLocalThreat: inFight, canAssaultBase: true, canDisengage: true, joinsAllyAssault: true,
                fightStartLocal: inFight ? live * EnemyStrategicDecisionModel.LOSING_FIGHT_DROP * 2f : float.NaN);
            var model = new EnemyStrategicDecisionModel();
            const float lostAt = 20f;

            Assert.That(model.Evaluate(Snapshot(false), now: 0f).State, Is.EqualTo(EnemyStrategicState.AssaultBase));
            Assert.That(model.Evaluate(Snapshot(true), now: lostAt).State, Is.EqualTo(EnemyStrategicState.RetreatValue));
            Assert.That(model.Evaluate(Snapshot(false), now: lostAt + EnemyStrategicDecisionModel.ASSAULT_RETRY_SECONDS * 0.5f).State,
                Is.Not.EqualTo(EnemyStrategicState.AssaultBase), "No new assault right after the lost one.");
            Assert.That(model.Evaluate(Snapshot(false), now: lostAt + EnemyStrategicDecisionModel.ASSAULT_RETRY_SECONDS).State,
                Is.EqualTo(EnemyStrategicState.AssaultBase));
        }

        // Battle 20261206_193905: a 10-ship zone group fought on from 0.82 and lost ~15 ships one by one.
        [Test]
        public void CaptureGroup_BelowThePullBackRating_RetreatsEvenWhenItStartedBelowEven()
        {
            EnemyAiDifficultyProfile profile = EnemyAiDifficultyProfile.Get(EnemyAiDifficulty.UltraHard);
            float live = (profile.RetreatAdvantage + EnemyStrategicDecisionModel.CAPTURE_PULL_BACK_ADVANTAGE) * 0.5f;
            EnemyStrategicSnapshot Snapshot(float raw) => new EnemyStrategicSnapshot(
                BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard, ownShipCount: 6,
                enemyShipCount: 8, ownedCapturableZoneCount: 1, fleetAdvantage: 1f, baseThreatRatio: 0f,
                hasCaptureTarget: true, hasEnemyBaseTarget: true, hasOwnBase: true, localAdvantage: raw,
                localRaw: raw, hasLocalThreat: true, canDisengage: true, fightStartLocal: raw);

            Assert.That(live, Is.GreaterThan(profile.RetreatAdvantage));
            Assert.That(new EnemyStrategicDecisionModel().Evaluate(Snapshot(live), captureDetachment: true, now: 0f).State,
                Is.EqualTo(EnemyStrategicState.RetreatValue));
            Assert.That(new EnemyStrategicDecisionModel().Evaluate(Snapshot(live), now: 0f).State,
                Is.Not.EqualTo(EnemyStrategicState.RetreatValue), "The main fleet keeps its own losing-fight rule.");
            Assert.That(new EnemyStrategicDecisionModel().Evaluate(
                    Snapshot(EnemyStrategicDecisionModel.CAPTURE_PULL_BACK_ADVANTAGE * 1.2f), captureDetachment: true,
                    now: 0f).State, Is.Not.EqualTo(EnemyStrategicState.RetreatValue));
        }

        // Battle 20261206_193905: the defense of an allied station flipped with hold answers every 1–8 s.
        [Test]
        public void Defense_StaysWhileTheThreatRemains()
        {
            EnemyAiDifficultyProfile profile = EnemyAiDifficultyProfile.Get(EnemyAiDifficulty.UltraHard);
            EnemyStrategicSnapshot Snapshot(float threat) => new EnemyStrategicSnapshot(
                BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard, ownShipCount: 10,
                enemyShipCount: 10, ownedCapturableZoneCount: 1, fleetAdvantage: 1f, baseThreatRatio: threat,
                hasCaptureTarget: true, hasEnemyBaseTarget: false, hasOwnBase: true);
            var model = new EnemyStrategicDecisionModel();
            float weak = profile.DefenseThreatRatio * 0.9f;

            Assert.That(model.Evaluate(Snapshot(profile.DefenseThreatRatio * 2f), now: 0f).State,
                Is.EqualTo(EnemyStrategicState.DefendBase));
            Assert.That(model.Evaluate(Snapshot(weak), now: EnemyStrategicDecisionModel.MIN_STATE_SECONDS + 1f).State,
                Is.EqualTo(EnemyStrategicState.DefendBase), "A threat still stands: the defense stays.");
            Assert.That(model.Evaluate(Snapshot(0f), now: EnemyStrategicDecisionModel.DEFENSE_COMMIT_SECONDS + 1f).State,
                Is.Not.EqualTo(EnemyStrategicState.DefendBase), "No threat left: the defense ends.");
        }

        // Spectator battle 20261205_182225: a losing group took a team request and held instead of pulling back.
        [Test]
        public void PullBack_OnlyALosingOrOutmatchedRetreatDefersATeamRequest()
        {
            Assert.That(EnemyShipTaskGroup.IsPullingBack(EnemyStrategicState.RetreatValue, EnemyStateBypass.LosingFight), Is.True);
            Assert.That(EnemyShipTaskGroup.IsPullingBack(EnemyStrategicState.RetreatValue, EnemyStateBypass.Disengage), Is.True);
            Assert.That(EnemyShipTaskGroup.IsPullingBack(EnemyStrategicState.RetreatValue, EnemyStateBypass.None), Is.False,
                "A latched or planned retreat still answers the team.");
            Assert.That(EnemyShipTaskGroup.IsPullingBack(EnemyStrategicState.EngageLocal, EnemyStateBypass.StandAndFight), Is.False);
        }

        [Test]
        public void LocalFight_BelowAnEvenFightIsLostOnlyWhenItStartedBetter()
        {
            EnemyStrategicSnapshot Snapshot(float live, float fightStart) => new EnemyStrategicSnapshot(
                BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard, ownShipCount: 6,
                enemyShipCount: 8, ownedCapturableZoneCount: 1, fleetAdvantage: 1f, baseThreatRatio: 0f,
                hasCaptureTarget: false, hasEnemyBaseTarget: true, hasOwnBase: true, localAdvantage: live,
                localRaw: live, hasLocalThreat: true, fightStartLocal: fightStart);
            float even = EnemyStrategicDecisionModel.EVEN_FIGHT;
            float drop = EnemyStrategicDecisionModel.LOSING_FIGHT_DROP;

            Assert.That(EnemyStrategicDecisionModel.IsLosingFight(Snapshot(even * 0.9f, even * 0.9f * drop)), Is.True);
            Assert.That(EnemyStrategicDecisionModel.IsLosingFight(Snapshot(even * 1.1f, even * 5f)), Is.False,
                "A fight still above even is not lost, however far it fell.");
            Assert.That(EnemyStrategicDecisionModel.IsLosingFight(Snapshot(even * 0.9f, even)), Is.False);
        }

        // L1 (2026-11-30 battle): must-spend pulled the ally off a winning allied siege to hunt the fleet.
        [Test]
        public void MustSpend_KeepsAJoinedAlliedAssault()
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard,
                    ownShipCount: 10, enemyShipCount: 25, ownedCapturableZoneCount: 2,
                    fleetAdvantage: 2f, hasCaptureTarget: true, joinsAllyAssault: true, mustSpend: true));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.AssaultBase));
            Assert.That(decision.CommittedShipCount, Is.EqualTo(10));
        }

        // H1 (battles 20261210_165856, _171153, DestroyEnemyFleet): the must-spend hunt fought the losing fleet inside
        // its base and never targeted the station. A fleet sheltering at its base turns the hunt into a base assault.
        [TestCase(true, EnemyStrategicState.AssaultBase)]
        [TestCase(false, EnemyStrategicState.HuntFleet)]
        public void MustSpend_EnemyFleetAtItsBase_AssaultsTheBaseInsteadOfHunting(bool enemyFleetAtBase,
            EnemyStrategicState expected)
        {
            float ratio = EnemyAiDifficultyProfile.Get(EnemyAiDifficulty.UltraHard).RequiredAttackRatio;
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard,
                    ownShipCount: 6, enemyShipCount: 10, ownedCapturableZoneCount: 2, fleetAdvantage: ratio * 2f,
                    hasCaptureTarget: true, canAssaultBase: false, canHuntFleet: false, mustSpend: true,
                    enemyFleetAtBase: enemyFleetAtBase));

            Assert.That(decision.State, Is.EqualTo(expected));
            Assert.That(decision.Reason, Is.EqualTo(enemyFleetAtBase
                ? EnemyAssaultBaseState.MustSpendFleetAtBase.Reason : EnemyHuntFleetState.MustSpend.Reason));
            Assert.That(decision.CommittedShipCount, Is.EqualTo(6), "The whole fleet goes.");
        }

        // H1: below an even fight neither the base assault nor a must-spend hunt into the base: a zone comes first; with
        // nothing else to attack the fleet holds instead of the last-resort hunt under the station's guns.
        [TestCase(true, EnemyStrategicState.CaptureZone)]
        [TestCase(false, EnemyStrategicState.Hold)]
        public void MustSpend_EnemyFleetAtItsBase_BelowAnEvenFight_NeitherAssaultsNorHunts(bool captureTarget,
            EnemyStrategicState expected)
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard,
                    ownShipCount: 6, enemyShipCount: 10, ownedCapturableZoneCount: 2,
                    fleetAdvantage: EnemyStrategicDecisionModel.MUST_SPEND_HUNT_ADVANTAGE * 0.5f,
                    hasCaptureTarget: captureTarget, canAssaultBase: false, canHuntFleet: false, mustSpend: true,
                    enemyFleetAtBase: true));

            Assert.That(decision.State, Is.EqualTo(expected));
        }

        // H1 (battles 20261210_175810, _181431): the end game with must-spend never opened the assault gate, so the winner
        // hunted for 46 min and no station was damaged. There nothing is left to buy: the base goes first.
        [TestCase(true, EnemyStrategicState.AssaultBase)]
        [TestCase(false, EnemyStrategicState.HuntFleet)]
        public void MustSpend_InTheEndGame_AssaultsTheBaseBeforeHunting(bool isEndGame, EnemyStrategicState expected)
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard,
                    ownShipCount: 6, enemyShipCount: 10, ownedCapturableZoneCount: 2,
                    fleetAdvantage: EnemyStrategicDecisionModel.MUST_SPEND_HUNT_ADVANTAGE, hasCaptureTarget: true,
                    canAssaultBase: false, canHuntFleet: false, isEndGame: isEndGame, mustSpend: true));

            Assert.That(decision.State, Is.EqualTo(expected));
            Assert.That(decision.Reason, Is.EqualTo(isEndGame
                ? EnemyAssaultBaseState.MustSpendEndGame.Reason : EnemyHuntFleetState.MustSpend.Reason));
            Assert.That(decision.CommittedShipCount, Is.EqualTo(6), "The whole fleet goes.");
        }

        // H1: below the must-spend line the end game keeps the must-spend order: a zone, else the last-resort hunt.
        [TestCase(true, EnemyStrategicState.CaptureZone)]
        [TestCase(false, EnemyStrategicState.HuntFleet)]
        public void MustSpend_InTheEndGame_BelowTheMustSpendLine_DoesNotAssault(bool captureTarget,
            EnemyStrategicState expected)
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard,
                    ownShipCount: 6, enemyShipCount: 10, ownedCapturableZoneCount: 2,
                    fleetAdvantage: EnemyStrategicDecisionModel.MUST_SPEND_HUNT_ADVANTAGE * 0.5f,
                    hasCaptureTarget: captureTarget, canAssaultBase: false, canHuntFleet: false, isEndGame: true,
                    mustSpend: true));

            Assert.That(decision.State, Is.EqualTo(expected));
            Assert.That(decision.Reason, Is.Not.EqualTo(EnemyAssaultBaseState.MustSpendEndGame.Reason));
        }

        // H1 + L1: a joined allied assault stays the task in the end game.
        [Test]
        public void MustSpend_InTheEndGame_KeepsAJoinedAlliedAssault()
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard,
                    ownShipCount: 10, enemyShipCount: 25, ownedCapturableZoneCount: 2, fleetAdvantage: 2f,
                    hasCaptureTarget: true, canAssaultBase: false, isEndGame: true, joinsAllyAssault: true,
                    mustSpend: true));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.AssaultBase));
            Assert.That(decision.Reason, Is.EqualTo("Joining an allied assault."));
        }

        // H1 + L1: a joined allied assault stays the task whether or not the enemy fleet shelters at its base.
        [Test]
        public void MustSpend_EnemyFleetAtItsBase_KeepsAJoinedAlliedAssault()
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard,
                    ownShipCount: 10, enemyShipCount: 25, ownedCapturableZoneCount: 2, fleetAdvantage: 2f,
                    hasCaptureTarget: true, joinsAllyAssault: true, mustSpend: true, enemyFleetAtBase: true));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.AssaultBase));
            Assert.That(decision.Reason, Is.EqualTo("Joining an allied assault."));
        }

        // L3 (2026-11-30 battle): the smoothed local rating lagged (raw 1.13, smoothed 0.27) and started a retreat.
        [Test]
        public void Disengage_NeedsTheLiveLocalRatingBelowTheRetreatLine()
        {
            EnemyAiDifficultyProfile profile = EnemyAiDifficultyProfile.Get(EnemyAiDifficulty.UltraHard);
            EnemyStrategicSnapshot Snapshot(float raw) => new EnemyStrategicSnapshot(
                BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard, ownShipCount: 6,
                enemyShipCount: 8, ownedCapturableZoneCount: 1, fleetAdvantage: 1f, baseThreatRatio: 0f,
                hasCaptureTarget: false, hasEnemyBaseTarget: true, hasOwnBase: true,
                localAdvantage: profile.RetreatAdvantage * 0.5f, localRaw: raw, hasLocalThreat: true, canDisengage: true);

            Assert.That(new EnemyStrategicDecisionModel().Evaluate(Snapshot(profile.RetreatAdvantage * 0.5f)).State,
                Is.EqualTo(EnemyStrategicState.RetreatValue));
            Assert.That(new EnemyStrategicDecisionModel().Evaluate(Snapshot(profile.RetreatAdvantage * 2f)).State,
                Is.Not.EqualTo(EnemyStrategicState.RetreatValue));
        }

        // L3: a latched retreat ends after MAX_RETREAT_LATCH_SECONDS, and at once for a joined allied assault.
        [TestCase(false)]
        [TestCase(true)]
        public void RetreatLatch_EndsAfterItsCapOrForAnAlliedAssault(bool joinsAllyAssault)
        {
            EnemyAiDifficultyProfile profile = EnemyAiDifficultyProfile.Get(EnemyAiDifficulty.UltraHard);
            var model = new EnemyStrategicDecisionModel();
            model.Evaluate(new EnemyStrategicSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard,
                ownShipCount: 6, enemyShipCount: 8, ownedCapturableZoneCount: 1, fleetAdvantage: 1f,
                baseThreatRatio: 0f, hasCaptureTarget: false, hasEnemyBaseTarget: true, hasOwnBase: true,
                localAdvantage: profile.RetreatAdvantage * 0.5f, hasLocalThreat: true, canDisengage: true), now: 0f);
            EnemyStrategicSnapshot calm = new EnemyStrategicSnapshot(BattleVictoryCondition.DestroyEnemyFleet,
                EnemyAiDifficulty.UltraHard, ownShipCount: 6, enemyShipCount: 8, ownedCapturableZoneCount: 1,
                fleetAdvantage: 2f, baseThreatRatio: 0f, hasCaptureTarget: true, hasEnemyBaseTarget: true,
                hasOwnBase: true, hasReachedRetreatPoint: false, canAssaultBase: true,
                joinsAllyAssault: joinsAllyAssault);

            EnemyStrategicState early = model.Evaluate(calm,
                now: EnemyStrategicDecisionModel.MIN_STATE_SECONDS + 1f).State;
            Assert.That(early == EnemyStrategicState.RetreatValue, Is.EqualTo(!joinsAllyAssault));
            Assert.That(model.Evaluate(calm, now: EnemyStrategicDecisionModel.MAX_RETREAT_LATCH_SECONDS + 1f).State,
                Is.Not.EqualTo(EnemyStrategicState.RetreatValue));
        }

        [Test]
        public void MustSpend_StationPressureStillDefends()
        {
            EnemyStrategicDecision decision = new EnemyStrategicDecisionModel().Evaluate(
                CreateSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard,
                    ownShipCount: 10, enemyShipCount: 5, ownedCapturableZoneCount: 2, fleetAdvantage: 2f,
                    hasStationPressure: true, mustSpend: true));

            Assert.That(decision.State, Is.EqualTo(EnemyStrategicState.DefendBase));
        }

        private static EnemyStrategicSnapshot CreateSnapshot(
            BattleVictoryCondition victoryCondition,
            EnemyAiDifficulty difficulty,
            int ownShipCount,
            int enemyShipCount,
            int ownedCapturableZoneCount,
            float fleetAdvantage,
            float baseThreatRatio = 0f,
            bool hasCaptureTarget = true,
            bool hasOwnBase = true,
            bool hasThreatenedSite = false,
            float localAdvantage = CombatMatchup.MAX_ADVANTAGE,
            bool hasLocalThreat = false,
            bool hasRaidTarget = false,
            bool isRegrouped = true,
            bool hasStationPressure = false,
            bool hasSafeRetreat = true,
            bool hasEconomyRaidTarget = false,
            bool isStationCritical = false, bool canAssaultBase = true, bool canHuntFleet = true,
            bool hasSecuredCenter = false, bool isEndGame = false, bool joinsAllyAssault = false,
            bool mustSpend = false, bool enemyFleetAtBase = false, bool strikesBack = false, bool isHomeGuard = false)
        {
            return new EnemyStrategicSnapshot(
                victoryCondition: victoryCondition,
                difficulty: difficulty,
                ownShipCount: ownShipCount,
                enemyShipCount: enemyShipCount,
                ownedCapturableZoneCount: ownedCapturableZoneCount,
                fleetAdvantage: fleetAdvantage,
                baseThreatRatio: baseThreatRatio,
                hasCaptureTarget: hasCaptureTarget,
                hasEnemyBaseTarget: true,
                hasOwnBase: hasOwnBase,
                hasThreatenedSite: hasThreatenedSite,
                localAdvantage: localAdvantage,
                hasLocalThreat: hasLocalThreat,
                hasRaidTarget: hasRaidTarget,
                isStationCritical: isStationCritical,
                isRegrouped: isRegrouped,
                hasStationPressure: hasStationPressure,
                hasSafeRetreat: hasSafeRetreat,
                hasEconomyRaidTarget: hasEconomyRaidTarget,
                canAssaultBase: canAssaultBase, canHuntFleet: canHuntFleet,
                hasSecuredCenter: hasSecuredCenter, hasGuardSite: hasSecuredCenter,
                isCenterGuardGoal: hasSecuredCenter && !canAssaultBase,
                isEndGame: isEndGame, joinsAllyAssault: joinsAllyAssault, mustSpend: mustSpend,
                enemyFleetAtBase: enemyFleetAtBase, strikesBack: strikesBack, isHomeGuard: isHomeGuard);
        }
    }
}
