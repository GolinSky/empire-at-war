using System;
using System.Collections.Generic;
using System.Reflection;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using NUnit.Framework;
using UnityEngine;
using GameEntity = EmpireAtWar.Battle.Entities.IEntity;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>Round 10 strength rating (W61–W64, W67, W48/W49 decision parts). Relations only, no tuned values.</summary>
    [Category("EnemyAi")]
    public sealed class EnemyStrengthRatingTests
    {
        private const BindingFlags PRIVATE = BindingFlags.Instance | BindingFlags.NonPublic;
        private const float SHIP_SPEED = 30f;

        private readonly List<GameObject> _views = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject view in _views)
            {
                UnityEngine.Object.DestroyImmediate(view);
            }

            _views.Clear();
        }

        // W64
        [Test]
        public void Smoother_DropBelowTheRetreatLineMustLastBeforeItCounts()
        {
            const float LINE = 0.5f;
            var smoother = new EnemyAdvantageSmoother();
            smoother.Sample(2f, 1f, 0f, retreatLine: LINE);
            smoother.Sample(LINE * 0.8f, 1f, 0.5f, retreatLine: LINE);
            Assert.That(smoother.Local, Is.GreaterThan(LINE), "One sample below the line is noise.");

            smoother.Sample(LINE * 0.8f, 1f, 0.5f + EnemyAdvantageSmoother.RETREAT_CONFIRM_SECONDS * 0.5f,
                retreatLine: LINE);
            Assert.That(smoother.Local, Is.GreaterThan(LINE));

            smoother.Sample(LINE * 0.8f, 1f, 0.5f + EnemyAdvantageSmoother.RETREAT_CONFIRM_SECONDS, retreatLine: LINE);
            Assert.That(smoother.Local, Is.LessThanOrEqualTo(LINE), "A sustained drop counts.");
        }

        [Test]
        public void Smoother_FarBelowTheRetreatLineCountsAtOnce()
        {
            const float LINE = 0.5f;
            var smoother = new EnemyAdvantageSmoother();
            smoother.Sample(2f, 1f, 0f, retreatLine: LINE);
            smoother.Sample(LINE * EnemyAdvantageSmoother.FAR_BELOW_SHARE * 0.5f, 1f, 0.5f, retreatLine: LINE);

            Assert.That(smoother.Local, Is.LessThan(LINE * EnemyAdvantageSmoother.FAR_BELOW_SHARE));
        }

        [Test]
        public void Smoother_RetreatLineDoesNotDelayTheRise()
        {
            const float LINE = 0.5f;
            var withLine = new EnemyAdvantageSmoother();
            var withoutLine = new EnemyAdvantageSmoother();
            foreach (var smoother in new[] { withLine, withoutLine })
            {
                bool lined = smoother == withLine;
                smoother.Sample(0.2f, 1f, 0f, retreatLine: lined ? LINE : 0f);
                smoother.Sample(3f, 1f, 1f, retreatLine: lined ? LINE : 0f);
            }

            Assert.That(withLine.Local, Is.EqualTo(withoutLine.Local).Within(1e-5f));
        }

        [Test]
        public void Difficulty_HarderNeverRetreatsEarlierThanEasier()
        {
            EnemyAiDifficulty[] order =
                { EnemyAiDifficulty.Easy, EnemyAiDifficulty.Medium, EnemyAiDifficulty.Hard, EnemyAiDifficulty.UltraHard };
            for (int i = 1; i < order.Length; i++)
            {
                Assert.That(EnemyAiDifficultyProfile.Get(order[i]).RetreatAdvantage,
                    Is.LessThanOrEqualTo(EnemyAiDifficultyProfile.Get(order[i - 1]).RetreatAdvantage), order[i].ToString());
            }

            Assert.That(EnemyAiDifficultyProfile.Get(EnemyAiDifficulty.UltraHard).RetreatAdvantage,
                Is.LessThan(EnemyAiDifficultyProfile.Get(EnemyAiDifficulty.Hard).RetreatAdvantage));
        }

        // W67
        [Test]
        public void TradeLedger_WithoutFightsTheCorrectionIsNeutral()
        {
            Assert.That(new EnemyTradeLedger().GetCorrection(10f), Is.EqualTo(1f));
        }

        [Test]
        public void TradeLedger_BetterThanPredictedTradeRaisesTheCorrectionWithinItsBound()
        {
            var ledger = new EnemyTradeLedger();
            ledger.RecordPrediction(1f, 4000f, 4000f, 0f);
            ledger.RecordLoss(false, 4000f, 1f);
            float correction = ledger.GetCorrection(1f);
            Assert.That(correction, Is.GreaterThan(1f));

            for (int i = 0; i < 100; i++)
            {
                ledger.RecordLoss(false, 100000f, 1f);
            }

            Assert.That(ledger.GetCorrection(1f), Is.GreaterThanOrEqualTo(correction)
                .And.LessThanOrEqualTo(EnemyTradeLedger.MAX_CORRECTION));
        }

        [Test]
        public void TradeLedger_WorseThanPredictedTradeLowersTheCorrectionWithinItsBound()
        {
            var ledger = new EnemyTradeLedger();
            ledger.RecordPrediction(3f, 4000f, 4000f, 0f);
            ledger.RecordLoss(true, 4000f, 1f);
            Assert.That(ledger.GetCorrection(1f), Is.LessThan(1f));

            for (int i = 0; i < 100; i++)
            {
                ledger.RecordLoss(true, 100000f, 1f);
            }

            Assert.That(ledger.GetCorrection(1f), Is.GreaterThanOrEqualTo(EnemyTradeLedger.MIN_CORRECTION));
        }

        [Test]
        public void TradeLedger_CorrectionFadesBackTowardNeutral()
        {
            var ledger = new EnemyTradeLedger();
            ledger.RecordPrediction(1f, 4000f, 4000f, 0f);
            ledger.RecordLoss(false, 8000f, 0f);
            float fresh = ledger.GetCorrection(0f);
            float later = ledger.GetCorrection(EnemyTradeLedger.MEMORY_SECONDS * 3f);

            Assert.That(later, Is.GreaterThanOrEqualTo(1f).And.LessThan(fresh));
        }

        [Test]
        public void TradeLedger_GoodTradesRaiseTheExpectedGainOfAnAttack()
        {
            var fresh = new EnemyTradeLedger();
            var proven = new EnemyTradeLedger();
            proven.RecordPrediction(1f, 4000f, 4000f, 0f);
            proven.RecordLoss(false, 8000f, 0f);

            Assert.That(proven.ExpectedGain(0.9f, 5000f, 5000f, 1000f, 0f),
                Is.GreaterThan(fresh.ExpectedGain(0.9f, 5000f, 5000f, 1000f, 0f)));
        }

        [Test]
        public void FightRecorder_CountsHostileDeathsOfItsFightOnly()
        {
            var ledgers = new Dictionary<TeamId, EnemyTradeLedger>();
            EnemyTradeLedger Ledger(TeamId team)
            {
                if (!ledgers.TryGetValue(team, out EnemyTradeLedger ledger))
                {
                    ledgers.Add(team, ledger = new EnemyTradeLedger());
                }

                return ledger;
            }
            var team = new TeamId(0);
            var destroyed = new HashSet<long>();
            var recorder = new EnemyFightRecorder(Ledger);

            recorder.RecordOwnLoss(4000f, 0f);
            recorder.TrackHostile(5, team, 4000f);
            Assert.That(ledgers.Count, Is.Zero, "Nothing counts outside a fight.");

            recorder.Update(1f, true, team, 1f, 4000f, 4000f, destroyed.Contains);
            Assert.That(recorder.IsActive, Is.True);
            recorder.TrackHostile(5, team, 4000f);
            destroyed.Add(5);
            recorder.Update(2f, true, team, 1f, 4000f, 4000f, destroyed.Contains);
            Assert.That(Ledger(team).GetCorrection(2f), Is.GreaterThan(1f), "A destroyed hostile of the fight counts.");

            recorder.Update(2f + EnemyFightRecorder.FIGHT_END_SECONDS, false, team, 1f, 0f, 0f, destroyed.Contains);
            Assert.That(recorder.IsActive, Is.False, "The fight ends after a quiet pause.");
        }

        // Battle 20261222_182615: Player3 lost 64 ships and still read a correction of 2.00 for minutes. Its fights kept
        // the prediction of the first contact while losses went on, and every group counted the same hostile deaths.
        [Test]
        public void FightRecorder_LongLosingFightDoesNotEndWithACorrectionAboveOne()
        {
            Assert.That(CorrectionAfterLongFight(0.8f, ownLossPerMinute: 12000f, hostileLossPerMinute: 4000f),
                Is.LessThanOrEqualTo(1f));
        }

        [Test]
        public void FightRecorder_LongWinningFightStillRaisesTheCorrection()
        {
            Assert.That(CorrectionAfterLongFight(1f, ownLossPerMinute: 4000f, hostileLossPerMinute: 12000f),
                Is.GreaterThan(1f));
        }

        [Test]
        public void FightRecorder_PredictsAgainOnceTheFightStartIsRetaken()
        {
            const float MAX_AGE = EnemyLocalFightBuilder.FIGHT_START_MAX_AGE_SECONDS;
            var team = new TeamId(0);
            var ledger = new EnemyTradeLedger();
            var expected = new EnemyTradeLedger();
            var recorder = new EnemyFightRecorder(_ => ledger);

            recorder.Update(0f, true, team, 0.8f, 20000f, 2000f, _ => false);
            recorder.Update(MAX_AGE * 0.5f, true, team, 0.8f, 20000f, 60000f, _ => false);
            expected.RecordPrediction(0.8f, 20000f, 2000f, 0f);
            Assert.That(ledger.GetRecords(MAX_AGE * 0.5f).PredictedHostile,
                Is.EqualTo(expected.GetRecords(MAX_AGE * 0.5f).PredictedHostile).Within(0.1f), "Same fight start.");

            recorder.Update(MAX_AGE, true, team, 0.8f, 20000f, 60000f, _ => false);
            expected.RecordPrediction(0.8f, 20000f, 60000f, MAX_AGE);
            Assert.That(ledger.GetRecords(MAX_AGE).PredictedHostile,
                Is.EqualTo(expected.GetRecords(MAX_AGE).PredictedHostile).Within(0.1f));
            Assert.That(ledger.GetRecords(MAX_AGE).PredictedOwn,
                Is.EqualTo(expected.GetRecords(MAX_AGE).PredictedOwn).Within(0.1f));
        }

        // The same battle: 27 of 119 fight starts and restarts saw no hostile value near, so they expected own losses
        // for nothing and every kill after them read as a good trade.
        [Test]
        public void FightRecorder_PredictionWaitsForHostileValue()
        {
            var team = new TeamId(0);
            var ledger = new EnemyTradeLedger();
            var recorder = new EnemyFightRecorder(_ => ledger);

            recorder.Update(0f, true, team, 0.8f, 20000f, 0f, _ => false);
            Assert.That(recorder.IsActive, Is.True);
            Assert.That(ledger.GetRecords(0f).PredictedOwn, Is.Zero);

            recorder.Update(1f, true, team, 0.8f, 20000f, 20000f, _ => false);
            Assert.That(ledger.GetRecords(1f).PredictedOwn, Is.GreaterThan(0f));
            Assert.That(ledger.GetRecords(1f).PredictedHostile, Is.GreaterThan(0f));
        }

        /// <summary>
        /// The correction after 15 minutes in which three groups of one player fight the same hostile fleet without a
        /// pause, first met by its van. Each group loses its share of the own losses; all of them see each hostile die.
        /// </summary>
        private static float CorrectionAfterLongFight(float advantage, float ownLossPerMinute, float hostileLossPerMinute)
        {
            const int GROUPS = 3;
            const int MINUTES = 15;
            const float OWN_VALUE = 20000f;
            const float VAN_VALUE = 2000f;
            const float HOSTILE_VALUE = 60000f;
            var team = new TeamId(0);
            var ledger = new EnemyTradeLedger();
            var destroyed = new HashSet<long>();
            var recorders = new EnemyFightRecorder[GROUPS];
            for (int i = 0; i < GROUPS; i++)
            {
                recorders[i] = new EnemyFightRecorder(_ => ledger);
            }

            for (int minute = 0; minute <= MINUTES; minute++)
            {
                float now = minute * 60f;
                destroyed.Add(minute);
                foreach (EnemyFightRecorder recorder in recorders)
                {
                    recorder.RecordOwnLoss(ownLossPerMinute / GROUPS, now);
                    recorder.Update(now, true, team, advantage, OWN_VALUE, minute == 0 ? VAN_VALUE : HOSTILE_VALUE,
                        destroyed.Contains);
                    recorder.TrackHostile(minute + 1, team, hostileLossPerMinute);
                }
            }

            return ledger.GetCorrection(MINUTES * 60f);
        }

        // W48, W49
        [Test]
        public void LateGame_FleetBelowTheRetreatLineNeitherCapturesNorRaids()
        {
            EnemyAiDifficultyProfile profile = EnemyAiDifficultyProfile.Get(EnemyAiDifficulty.UltraHard);
            EnemyStrategicState late = new EnemyStrategicDecisionModel()
                .Evaluate(Snapshot(profile.RetreatAdvantage * 0.5f, isLateGame: true, hasRaid: true)).State;
            EnemyStrategicState opening = new EnemyStrategicDecisionModel()
                .Evaluate(Snapshot(profile.RetreatAdvantage * 0.5f, isLateGame: false, hasRaid: true)).State;

            Assert.That(late, Is.Not.EqualTo(EnemyStrategicState.CaptureZone).And.Not.EqualTo(EnemyStrategicState.RaidStructures));
            Assert.That(opening, Is.EqualTo(EnemyStrategicState.CaptureZone), "The opening is unchanged.");
            Assert.That(new EnemyStrategicDecisionModel()
                    .Evaluate(Snapshot(profile.RetreatAdvantage, isLateGame: true, hasRaid: true)).State,
                Is.EqualTo(EnemyStrategicState.CaptureZone), "A fleet at the line still captures late.");
        }

        [Test]
        public void StateHold_NonUrgentSwitchWaitsWhileTheStateStillHasItsReason()
        {
            var model = new EnemyStrategicDecisionModel();
            Assert.That(model.Evaluate(Snapshot(1f, hasCapture: false, hasGuardSite: true), now: 0f).State,
                Is.EqualTo(EnemyStrategicState.GuardSite));

            Assert.That(model.Evaluate(Snapshot(1f, hasGuardSite: true), now: 1f).State,
                Is.EqualTo(EnemyStrategicState.GuardSite));
            Assert.That(model.Evaluate(Snapshot(1f, hasGuardSite: true), now: EnemyStrategicDecisionModel.MIN_STATE_SECONDS)
                .State, Is.EqualTo(EnemyStrategicState.CaptureZone));
        }

        [Test]
        public void StateHold_IdleHoldStartsANewTaskAtOnce()
        {
            var model = new EnemyStrategicDecisionModel();
            Assert.That(model.Evaluate(Snapshot(1f, hasCapture: false), now: 0f).State, Is.EqualTo(EnemyStrategicState.Hold));

            Assert.That(model.Evaluate(Snapshot(1f), now: 1f).State, Is.EqualTo(EnemyStrategicState.CaptureZone));
        }

        [Test]
        public void Retreat_StaysLatchedUntilTheGatheringPointIsReached()
        {
            var model = new EnemyStrategicDecisionModel();
            Assert.That(model.Evaluate(Snapshot(1f, localAdvantage: 0.1f, canDisengage: true), now: 0f).State,
                Is.EqualTo(EnemyStrategicState.RetreatValue));

            EnemyStrategicDecision onTheWay = model.Evaluate(Snapshot(1f, reachedRetreatPoint: false),
                now: EnemyStrategicDecisionModel.MIN_STATE_SECONDS * 2f);
            Assert.That(onTheWay.State, Is.EqualTo(EnemyStrategicState.RetreatValue),
                "Losing sight of the hostiles does not turn the group back.");
            Assert.That(onTheWay.CommittedShipCount, Is.EqualTo(OWN_SHIPS));

            Assert.That(model.Evaluate(Snapshot(1f), now: EnemyStrategicDecisionModel.MIN_STATE_SECONDS * 3f).State,
                Is.EqualTo(EnemyStrategicState.CaptureZone));
        }

        [Test]
        public void Retreat_LatchYieldsToStationPressure()
        {
            var model = new EnemyStrategicDecisionModel();
            model.Evaluate(Snapshot(1f, localAdvantage: 0.1f, canDisengage: true), now: 0f);

            Assert.That(model.Evaluate(Snapshot(1f, reachedRetreatPoint: false, stationPressure: true), now: 1f).State,
                Is.EqualTo(EnemyStrategicState.DefendBase));
        }

        // W61
        [Test]
        public void DeathOutsideTheGroupFight_LeavesTheLocalRatingAlone()
        {
            Scene scene = CreateScene();
            scene.AddShip(1, TestPlayers.Enemy, Vector3.zero, 1000f);
            scene.AddShip(2, TestPlayers.Human, Vector3.right * 300f, 200f);
            scene.AddShip(3, TestPlayers.Human, Vector3.right * 3300f, 5000f);
            scene.AddShip(4, TestPlayers.Human, Vector3.right * 3300f, 5000f);
            float baseline = scene.RateGroupFight(1, null);

            float rating = scene.RateGroupFight(1, Vector3.right * 3000f);

            Assert.That(scene.Builder.LocalOriginSource, Is.EqualTo("all"));
            Assert.That(rating, Is.EqualTo(baseline).Within(1e-5f));
        }

        // P1c F-b (battle 145834): a death beyond the engagement radius but inside the fight radius re-rates the fight;
        // before, only deaths within 1000 of the body did.
        [Test]
        public void DeathInsideTheFightRadius_ReRatesAtTheDeathSpot()
        {
            const float FIGHT = EnemyStrategicContextBuilder.FIGHT_RATING_RADIUS;
            const float ENGAGE = EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS;
            Scene scene = CreateScene();
            scene.AddShip(1, TestPlayers.Enemy, Vector3.zero, 1000f);
            scene.AddShip(2, TestPlayers.Human, Vector3.right * 300f, 200f);
            // Outside the fight radius of the body, within the engagement radius of the death spot.
            scene.AddShip(3, TestPlayers.Human, Vector3.right * (FIGHT + 600f), 5000f);
            scene.AddShip(4, TestPlayers.Human, Vector3.right * (FIGHT + 600f), 5000f);
            float baseline = scene.RateGroupFight(1, null);
            Vector3 death = Vector3.right * (FIGHT - 200f);

            float rating = scene.RateGroupFight(1, death);

            Assert.That(death.x, Is.GreaterThan(ENGAGE), "The death lies beyond the engagement radius.");
            Assert.That(scene.Builder.LocalOriginSource, Is.EqualTo("death"));
            Assert.That(rating, Is.LessThan(baseline));
        }

        // P1c F-a (battle 145834): a fleet just outside the engagement radius was not in the first rating (4.96) and
        // the group lost 20 of 22 ships in 30 s.
        [Test]
        public void RunningFight_CountsHostilesWithinTheFightRadius()
        {
            const float RING = (EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS +
                EnemyStrategicContextBuilder.FIGHT_RATING_RADIUS) * 0.5f;
            Scene alone = CreateScene();
            alone.AddShip(1, TestPlayers.Enemy, Vector3.zero, 1000f);
            alone.AddShip(2, TestPlayers.Human, Vector3.right * 300f, 200f);
            Scene backed = CreateScene();
            backed.AddShip(1, TestPlayers.Enemy, Vector3.zero, 1000f);
            backed.AddShip(2, TestPlayers.Human, Vector3.right * 300f, 200f);
            backed.AddShip(3, TestPlayers.Human, Vector3.right * RING, 5000f);
            Scene noFight = CreateScene();
            noFight.AddShip(1, TestPlayers.Enemy, Vector3.zero, 1000f);
            noFight.AddShip(3, TestPlayers.Human, Vector3.right * RING, 5000f);

            Assert.That(backed.RateGroupFight(1, null), Is.LessThan(alone.RateGroupFight(1, null)));
            noFight.RateGroupFight(1, null);
            Assert.That(noFight.Builder.Group.LocalThreatForce.IsEmpty, Is.True,
                "Without a hostile within the engagement radius there is no fight to widen.");
        }

        // P1b (battle 132426): two armadas threatened two assets 3,300 apart; once the 15 s hold ran out the answer
        // re-picked the weaker-rated one every cycle and sent new ships back and forth.
        [Test]
        public void ArmadaAnswer_StaysOnOneArmadaWhileTwoRateAlike()
        {
            const float SPACING = 3000f;
            Scene scene = CreateScene();
            scene.AddStation(10, TestPlayers.Enemy, Vector3.left * SPACING, 1000f);
            scene.AddStation(11, TestPlayers.Enemy, Vector3.right * SPACING, 1000f);
            Vector3 west = Vector3.left * SPACING + Vector3.forward * 600f;
            Vector3 east = Vector3.right * SPACING + Vector3.forward * 600f;
            scene.AddShip(1, TestPlayers.Enemy, Vector3.zero, 1000f);
            StubEntity[] westShips = { scene.AddShip(2, TestPlayers.Human, west, 1000f), scene.AddShip(3, TestPlayers.Human, west, 1000f) };
            StubEntity[] eastShips = { scene.AddShip(4, TestPlayers.Human, east, 1000f), scene.AddShip(5, TestPlayers.Human, east, 1000f) };
            EnemyGroupForces group = scene.Builder.Group;
            group.OwnShips.Add(new StubShip(1, Vector3.zero));
            group.OwnForce.Add(scene.Profile, 1000f, 0f, 1f);
            var clock = new BattleClock(new SkirmishStateModel());
            float? side = null;
            const float CYCLE = 5f;

            for (int cycle = 0; cycle < 12; cycle++)
            {
                float now = cycle * CYCLE;
                // Each cycle the other armada is a little stronger: inside the switch margin.
                float westHull = cycle % 2 == 0 ? 1000f : 950f;
                float eastHull = cycle % 2 == 0 ? 950f : 1000f;
                foreach (StubEntity ship in westShips)
                {
                    scene.Report(ship, west, westHull, now);
                }

                foreach (StubEntity ship in eastShips)
                {
                    scene.Report(ship, east, eastHull, now);
                }

                clock.Restore(now);
                scene.RefreshPicture(now);

                EnemyTeamRequest request = scene.Builder.ArmadaAnswer.Select(null, EnemyStrategicState.Hold, now);

                Assert.That(request, Is.Not.Null, $"Cycle {cycle}: an armada threatens an own station.");
                TacticalMarker marker = request.Marker;
                side ??= Mathf.Sign(marker.Point.x);
                Assert.That(Mathf.Sign(marker.Point.x), Is.EqualTo(side.Value), $"Cycle {cycle} at {now} s.");
            }
        }

        // P1c (battle 145834): the assault target was the defender nearest the moving fleet, re-picked every cycle
        // (26 group retargets in AssaultBase, each re-ordering up to 18 ships).
        [Test]
        public void AssaultTarget_DefenderIsCommittedForMinimumTimeAndMargin()
        {
            Scene scene = CreateScene();
            StubEntity station = scene.AddStation(10, TestPlayers.Human, Vector3.zero, 5000f);
            StubEntity east = scene.AddShip(2, TestPlayers.Human, Vector3.right * 300f, 1000f);
            StubEntity west = scene.AddShip(3, TestPlayers.Human, Vector3.left * 360f, 1000f);
            EnemyTargetFinder targets = scene.Builder.Targets;
            float hold = EnemyTargetCommitment.MIN_TARGET_SECONDS;

            Assert.That(targets.FindAssaultTarget(station, Vector3.right * 3000f, 0f), Is.SameAs(east));
            Assert.That(targets.FindAssaultTarget(station, Vector3.left * 1000f, hold * 0.5f), Is.SameAs(east),
                "Kept for the minimum time.");
            // From x = -4000 the west defender is nearer (3640 vs 4300), but inside the switch margin.
            Assert.That(targets.FindAssaultTarget(station, Vector3.left * 4000f, hold * 2f), Is.SameAs(east),
                "Kept inside the switch margin.");
            Assert.That(targets.FindAssaultTarget(station, Vector3.left * 1000f, hold * 2f), Is.SameAs(west),
                "Replaced past the margin after the hold.");

            ((StubHealth)west.Status).IsDestroyed = true;
            Assert.That(targets.FindAssaultTarget(station, Vector3.left * 1000f, hold * 2f + 1f), Is.SameAs(east),
                "A destroyed defender is replaced at once.");
        }

        // P1c (battle 145834): a losing fight focused the weakest hostile, re-picked every cycle as damage landed.
        [Test]
        public void LastStandTarget_WeakestShipIsCommittedUntilAnotherIsClearlyWeaker()
        {
            Scene scene = CreateScene();
            scene.AddShip(1, TestPlayers.Enemy, Vector3.zero, 1000f);
            StubEntity first = scene.AddShip(2, TestPlayers.Human, Vector3.right * 300f, 500f);
            StubEntity second = scene.AddShip(3, TestPlayers.Human, Vector3.left * 300f, 600f);
            scene.RateGroupFight(1, null);
            EnemyTargetFinder targets = scene.Builder.Targets;
            float hold = EnemyTargetCommitment.MIN_TARGET_SECONDS;

            Assert.That(targets.FindLastStandTarget(Vector3.zero, 0f), Is.SameAs(first));
            ((StubHealth)second.Status).Hull = 450f;
            Assert.That(targets.FindLastStandTarget(Vector3.zero, hold * 2f), Is.SameAs(first),
                "A slightly weaker ship does not take the focus.");
            ((StubHealth)second.Status).Hull = 200f;
            Assert.That(targets.FindLastStandTarget(Vector3.zero, hold * 0.5f + hold * 2f), Is.SameAs(second),
                "A clearly weaker ship takes the focus after the hold.");
        }

        // Spectator battle 20261205_175738: a parked group still listed a ship that had moved on and counted its
        // later death too (71 ships counted twice).
        [Test]
        public void GroupShipDeath_IsCountedOnceForTheTeam()
        {
            Scene scene = CreateScene();
            StubEntity ship = scene.AddShip(1, TestPlayers.Enemy, Vector3.zero, 1000f);
            EnemyStrategicContextBuilder other = scene.Builder.CreateGroupBuilder();
            var shipList = new IShipEntity[] { new StubShip(1, Vector3.zero) };
            int Lost(EnemyStrategicContextBuilder builder, bool holdsShip)
            {
                builder.Group.GroupScoped = true;
                builder.Group.OwnShipIds.Clear();
                if (holdsShip)
                {
                    builder.Group.OwnShipIds.Add(1);
                }

                builder.LocalFight.BuildLocalForces(holdsShip ? shipList : Array.Empty<IShipEntity>(), Vector3.zero, 0f);
                return builder.LocalFight.LostShips.Count;
            }
            scene.RefreshPicture(0f);
            Lost(scene.Builder, true);
            Lost(other, true);

            ((StubHealth)ship.Status).IsDestroyed = true;

            Assert.That(Lost(scene.Builder, false) + Lost(other, false), Is.EqualTo(1));
        }

        // P1c F-c: the rating at the start of a fight stays until the fight ends.
        [Test]
        public void FightStartRating_IsKeptForTheWholeFightAndClearedAfterIt()
        {
            Scene scene = CreateScene();
            scene.AddShip(1, TestPlayers.Enemy, Vector3.zero, 1000f);
            scene.AddShip(2, TestPlayers.Human, Vector3.right * 300f, 200f);
            EnemyLocalFightBuilder fight = scene.Builder.LocalFight;
            scene.RateGroupFight(1, null);

            Assert.That(fight.FightStartRaw, Is.NaN, "No fight noted yet.");
            fight.NoteRating(4f, Vector3.zero, 0f);
            fight.NoteRating(0.5f, Vector3.zero, 5f);
            Assert.That(fight.FightStartRaw, Is.EqualTo(4f));

            scene.Builder.Group.LocalThreatForce.Clear();
            fight.NoteRating(0.5f, Vector3.zero, 10f);
            Assert.That(fight.FightStartRaw, Is.NaN);
        }

        // Battle 20261208_162443: Player3's main force left its assault for a hunt and a hold and re-entered it 41 s
        // later; the re-entry restarted the fight at the live rating, so the losing line fell with it.
        [Test]
        public void AssaultReentry_WithinTheReentryTime_KeepsTheFightStartAndPullsBack()
        {
            float live = LiveAboveTheRetreatLine();
            float start = Math.Max(EnemyStrategicDecisionModel.EVEN_FIGHT,
                live * EnemyStrategicDecisionModel.LOSING_FIGHT_DROP * 2f);
            // Re-entered before the start rating's own age limit (FIGHT_START_MAX_AGE_SECONDS) takes a new start.
            EnemyLocalFightBuilder fight = AssaultThenLeave(start, live, leftAt: 20f);
            float reentry = 20f + EnemyLocalFightBuilder.ASSAULT_REENTRY_SECONDS * 0.5f;
            Assert.That(reentry, Is.LessThan(EnemyLocalFightBuilder.FIGHT_START_MAX_AGE_SECONDS));

            fight.NoteAssault(true, reentry);
            fight.NoteRating(live, Vector3.zero, reentry);

            Assert.That(fight.FightStartRaw, Is.EqualTo(start), "The re-entered assault keeps its fight start.");
            Assert.That(EnemyStrategicDecisionModel.IsLosingFight(live, fight.FightStartRaw), Is.True);
            var model = new EnemyStrategicDecisionModel();
            Assert.That(model.Evaluate(FightSnapshot(live, fight.FightStartRaw), now: reentry).State,
                Is.EqualTo(EnemyStrategicState.RetreatValue));
            Assert.That(model.Bypass, Is.EqualTo(EnemyStateBypass.LosingFight));
        }

        // Battle 20261206_181755: one "fight" ran 1,100 s on a start rating of 2.11, so every later assault that dipped
        // below even counted as lost. An assault entered long after the last one rates from its own start.
        [Test]
        public void AssaultReentry_AfterTheReentryTime_RestartsTheFight()
        {
            float live = LiveAboveTheRetreatLine();
            float start = Math.Max(EnemyStrategicDecisionModel.EVEN_FIGHT,
                live * EnemyStrategicDecisionModel.LOSING_FIGHT_DROP * 2f);
            EnemyLocalFightBuilder fight = AssaultThenLeave(start, live, leftAt: 30f);
            float reentry = 30f + EnemyLocalFightBuilder.ASSAULT_REENTRY_SECONDS * 1.5f;

            Assert.That(fight.NoteAssault(true, reentry), Is.True, "The new assault restarts the fight.");
            fight.NoteRating(live, Vector3.zero, reentry);

            Assert.That(fight.FightStartRaw, Is.EqualTo(live));
            Assert.That(new EnemyStrategicDecisionModel().Evaluate(FightSnapshot(live, fight.FightStartRaw),
                now: reentry).State, Is.Not.EqualTo(EnemyStrategicState.RetreatValue));
        }

        // Battle 20261210_113402: a start rating of 4.52 from 184 s was still read at 860 s, so a fight held just under
        // even for minutes counted as lost. A start at least FIGHT_START_MAX_AGE_SECONDS old is taken again.
        [Test]
        public void FightStartRating_OlderThanItsMaxAge_IsTakenAgainSoASteadyFightUnderEvenIsNotLosing()
        {
            const float EVEN = EnemyStrategicDecisionModel.EVEN_FIGHT;
            const float MAX_AGE = EnemyLocalFightBuilder.FIGHT_START_MAX_AGE_SECONDS;
            float live = EVEN * 0.9f;
            EnemyLocalFightBuilder fight = StartFight();
            fight.NoteRating(EVEN * 4f, Vector3.zero, 0f);
            fight.NoteRating(live, Vector3.zero, MAX_AGE * 0.5f);
            Assert.That(EnemyStrategicDecisionModel.IsLosingFight(live, fight.FightStartRaw), Is.True,
                "Inside the max age the high start still makes the drop a losing fight.");

            fight.NoteRating(live, Vector3.zero, MAX_AGE);

            Assert.That(fight.FightStartRaw, Is.EqualTo(live), "The old start is taken again from the live rating.");
            Assert.That(EnemyStrategicDecisionModel.IsLosingFight(live, fight.FightStartRaw), Is.False);
        }

        [Test]
        public void FightStartRating_HalvedInsideItsMaxAge_IsStillALosingFight()
        {
            const float EVEN = EnemyStrategicDecisionModel.EVEN_FIGHT;
            float start = EVEN * 1.6f;
            float live = start / EnemyStrategicDecisionModel.LOSING_FIGHT_DROP * 0.9f;
            EnemyLocalFightBuilder fight = StartFight();
            fight.NoteRating(start, Vector3.zero, 0f);

            fight.NoteRating(live, Vector3.zero, EnemyLocalFightBuilder.FIGHT_START_MAX_AGE_SECONDS * 0.9f);

            Assert.That(fight.FightStartRaw, Is.EqualTo(start));
            Assert.That(EnemyStrategicDecisionModel.IsLosingFight(live, fight.FightStartRaw), Is.True);
        }

        /// <summary>A group ship with a hostile in its local fight; no rating noted yet.</summary>
        private EnemyLocalFightBuilder StartFight()
        {
            Scene scene = CreateScene();
            scene.AddShip(1, TestPlayers.Enemy, Vector3.zero, 1000f);
            scene.AddShip(2, TestPlayers.Human, Vector3.right * 300f, 200f);
            scene.RateGroupFight(1, null);
            return scene.Builder.LocalFight;
        }

        /// <summary>Between the retreat line and an even fight: only a losing fight pulls the group back.</summary>
        private static float LiveAboveTheRetreatLine() =>
            (EnemyAiDifficultyProfile.Get(EnemyAiDifficulty.UltraHard).RetreatAdvantage +
             EnemyStrategicDecisionModel.EVEN_FIGHT) * 0.5f;

        /// <summary>
        /// A group assaults from 0 s and its fight starts at <paramref name="start"/>; the rating falls to
        /// <paramref name="live"/>, and at <paramref name="leftAt"/> it leaves the assault with the hostiles still there.
        /// </summary>
        private EnemyLocalFightBuilder AssaultThenLeave(float start, float live, float leftAt)
        {
            Scene scene = CreateScene();
            scene.AddShip(1, TestPlayers.Enemy, Vector3.zero, 1000f);
            scene.AddShip(2, TestPlayers.Human, Vector3.right * 300f, 200f);
            EnemyLocalFightBuilder fight = scene.Builder.LocalFight;
            scene.RateGroupFight(1, null);
            Assert.That(fight.NoteAssault(true, 0f), Is.True, "The first assault starts a fight.");
            fight.NoteRating(start, Vector3.zero, 0f);
            fight.NoteRating(live, Vector3.zero, leftAt * 0.5f);
            Assert.That(fight.NoteAssault(false, leftAt), Is.False);
            fight.NoteRating(live, Vector3.zero, leftAt + 1f);
            Assert.That(fight.FightStartRaw, Is.EqualTo(start), "Leaving the assault keeps the running fight.");
            return fight;
        }

        private static EnemyStrategicSnapshot FightSnapshot(float live, float fightStart) =>
            new EnemyStrategicSnapshot(
                BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard, ownShipCount: 6,
                enemyShipCount: 8, ownedCapturableZoneCount: 1, fleetAdvantage: 1f, baseThreatRatio: 0f,
                hasCaptureTarget: false, hasEnemyBaseTarget: true, hasOwnBase: true, localAdvantage: live,
                localRaw: live, hasLocalThreat: true, canDisengage: true, fightStartLocal: fightStart);

        // W62
        [Test]
        public void OwnStationAtTheFight_RaisesTheLocalRating()
        {
            Scene scene = CreateScene();
            scene.AddShip(1, TestPlayers.Enemy, Vector3.zero, 1000f);
            scene.AddShip(2, TestPlayers.Human, Vector3.right * 300f, 1000f);
            float without = scene.RateFight(Vector3.zero);

            scene.AddStation(10, TestPlayers.Enemy, Vector3.left * 300f, 5000f);

            Assert.That(scene.RateFight(Vector3.zero), Is.GreaterThan(without));
        }


        // Battle 20261207_125225: 8 defenders at a level-5 station rated 1.7–2.0× against 38 attackers.
        [Test]
        public void OwnStationDurability_CountsAtMostTheDefendersOwn()
        {
            Scene small = CreateScene();
            small.AddShip(1, TestPlayers.Enemy, Vector3.zero, 1000f);
            small.AddShip(2, TestPlayers.Human, Vector3.right * 300f, 1000f);
            small.AddStation(10, TestPlayers.Enemy, Vector3.left * 300f, 5000f);
            Scene huge = CreateScene();
            huge.AddShip(1, TestPlayers.Enemy, Vector3.zero, 1000f);
            huge.AddShip(2, TestPlayers.Human, Vector3.right * 300f, 1000f);
            huge.AddStation(10, TestPlayers.Enemy, Vector3.left * 300f, 500000f);

            Assert.That(huge.RateFight(Vector3.zero), Is.EqualTo(small.RateFight(Vector3.zero)).Within(1e-4f));
        }

        [Test]
        public void KnownHostileStationAtTheFight_LowersTheLocalRating()
        {
            Scene scene = CreateScene();
            scene.AddShip(1, TestPlayers.Enemy, Vector3.zero, 1000f);
            scene.AddShip(2, TestPlayers.Human, Vector3.right * 300f, 1000f);
            float without = scene.RateFight(Vector3.zero);

            scene.AddStation(10, TestPlayers.Human, Vector3.right * 600f, 5000f);

            Assert.That(scene.RateFight(Vector3.zero), Is.LessThan(without));
        }

        // H2 (battle 20261210_171153): a losing fleet rated a never-seen 4.2M station assaultRaw 24-58. The assault
        // rating counts the standing hostile base whether or not it was ever seen.
        [Test]
        public void AssaultRating_CountsAStandingHostileBaseWhetherOrNotItWasSeen()
        {
            Vector3 basePosition = Vector3.right * 2000f;
            Scene empty = CreateScene(fogEnabled: true);
            Scene scene = CreateScene(fogEnabled: true);
            StubEntity station = scene.AddStation(10, TestPlayers.Human, basePosition, 50000f);
            HostileIntelModel intel = scene.Intel.Get(scene.Roster.Get(TestPlayers.Enemy).Team);
            Assert.That(scene.Vision.IsVisible(TestPlayers.Enemy, basePosition), Is.False, "Under fog.");
            Assert.That(intel.IsStructureKnown(station.Id), Is.False, "Never seen.");
            float RateAssault(Scene rated)
            {
                var own = new ForceComposition();
                own.Add(rated.Profile, 1000f, 0f, 1f);
                rated.RefreshPicture(0f);
                return rated.Builder.Group.RateAssaultAt(own, 1000f, basePosition, false, 0f);
            }

            float without = RateAssault(empty);
            float unseen = RateAssault(scene);
            intel.RememberStructure(station.Id);
            float seen = RateAssault(scene);

            Assert.That(seen, Is.LessThan(without), "The base defends itself.");
            Assert.That(unseen, Is.EqualTo(seen).Within(1e-4f), "Seen or not, the standing base counts the same.");
        }

        // F1 / F4 (battle 20261214_190313): the 3–9 ship main group rated the station 0.1–0.6 while the fleet rated
        // 2.5–4. The main force's assault counts the own ships the assault recalls, wherever they are, and the finished
        // ships waiting to land.
        [Test]
        public void AssaultRating_CountsTheRecalledFleetAndTheHeldShips()
        {
            Vector3 basePosition = Vector3.right * 2000f;
            Scene scene = CreateScene();
            scene.AddStation(10, TestPlayers.Human, basePosition, 50000f);
            scene.AddShip(20, TestPlayers.Enemy, Vector3.left * 30000f, 1000f);
            float Rate(bool withOwnFleet, float heldCredits)
            {
                var own = new ForceComposition();
                own.Add(scene.Profile, 1000f, 0f, 1f);
                scene.RefreshPicture(0f);
                return scene.Builder.Group.RateAssaultAt(own, 1000f, basePosition, withOwnFleet, heldCredits);
            }

            float group = Rate(false, 0f);
            float fleet = Rate(true, 0f);
            Assert.That(scene.Builder.Group.AssaultJoinShips, Is.EqualTo(1), "The far ship joins.");
            Assert.That(fleet, Is.GreaterThan(group), "The recalled ship counts.");
            Assert.That(Rate(false, 5000f), Is.GreaterThan(group), "Held ships count.");
        }

        // H2: the local fight keeps counting only hostile stations it has seen.
        [Test]
        public void LocalRating_IgnoresANeverSeenHostileStation()
        {
            Scene scene = CreateScene(fogEnabled: true);
            scene.AddShip(1, TestPlayers.Enemy, Vector3.zero, 1000f);
            scene.AddShip(2, TestPlayers.Human, Vector3.right * 300f, 1000f);
            float without = scene.RateFight(Vector3.zero);

            scene.AddStation(10, TestPlayers.Human, Vector3.right * 600f, 5000f);

            Assert.That(scene.RateFight(Vector3.zero), Is.EqualTo(without).Within(1e-4f));
        }

        [Test]
        public void SeenHostileStation_IsNoShipSightingAndNoFleetStrength()
        {
            Scene scene = CreateScene();
            scene.AddShip(2, TestPlayers.Human, Vector3.right * 300f, 1000f, report: false);
            StubEntity station = scene.AddStation(10, TestPlayers.Human, Vector3.right * 600f, 5000f);
            station.UnitTypeId = UnitTypeId.Ship(TestUnits.VENATOR);
            station.HasUnitType = true;
            var service = new TeamHostileIntelService(scene.Locator, scene.Vision, scene.Roster, scene.Intel, scene.World);
            service.RegisterPlayer(scene.Roster.Get(TestPlayers.Enemy));

            service.GatherAll(1f);

            HostileIntelModel intel = scene.Intel.Get(scene.Roster.Get(TestPlayers.Enemy).Team);
            Assert.That(intel.Sightings.Count, Is.EqualTo(1), "Only the ship is a sighting.");
            Assert.That(scene.Builder.Targets.CountKnownShips(TestPlayers.Human, 1f), Is.EqualTo(1));
        }

        // W63
        [Test]
        public void ReachRating_CountsOnlyHostilesThatCanArriveInTheWindow()
        {
            Scene scene = CreateScene();
            scene.AddShip(2, TestPlayers.Human, Vector3.right * 1500f, 1000f);
            scene.AddShip(3, TestPlayers.Human, Vector3.right * 20000f, 1000f);
            scene.RefreshPicture(1f);
            ForceComposition hostile = scene.Builder.Group.ReachHostileForce;

            scene.Builder.Group.CollectReach(new ForceComposition(), Vector3.zero, false);
            Assert.That(hostile.UnitCount, Is.EqualTo(1), "The far ship cannot be there in time.");

            scene.Builder.Group.CollectReach(new ForceComposition(), Vector3.zero, true);
            Assert.That(hostile.UnitCount, Is.EqualTo(2));
        }

        private const int OWN_SHIPS = 5;

        private static EnemyStrategicSnapshot Snapshot(float fleetAdvantage, bool isLateGame = false,
            bool hasCapture = true, bool hasGuardSite = false, float localAdvantage = CombatMatchup.MAX_ADVANTAGE,
            bool canDisengage = false, bool reachedRetreatPoint = true, bool stationPressure = false,
            bool hasRaid = false) =>
            new EnemyStrategicSnapshot(BattleVictoryCondition.DestroyOpponentBase, EnemyAiDifficulty.UltraHard,
                ownShipCount: OWN_SHIPS, enemyShipCount: 6, ownedCapturableZoneCount: 1, fleetAdvantage: fleetAdvantage,
                baseThreatRatio: stationPressure ? 1f : 0f, hasCaptureTarget: hasCapture, hasEnemyBaseTarget: true,
                hasOwnBase: true, localAdvantage: localAdvantage,
                hasLocalThreat: localAdvantage < CombatMatchup.MAX_ADVANTAGE, hasRaidTarget: hasRaid,
                hasStationPressure: stationPressure, hasGuardSite: hasGuardSite,
                canDisengage: canDisengage, isLateGame: isLateGame, hasReachedRetreatPoint: reachedRetreatPoint);

        private Scene CreateScene(bool fogEnabled = false)
        {
            PlayerRoster roster = TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard);
            var catalog = new UnitCombatProfileCatalog(null, null, null, null);
            var damage = new float[ForceComposition.ClassSlots];
            damage[(int)ShipClass.Capital] = 100f;
            damage[(int)ShipClass.Structure] = 100f;
            var profile = new UnitCombatProfile(ShipClass.Capital, 1000f,
                0f, damage, damage, new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>(),
                speed: SHIP_SPEED, price: 1000f);
            ((Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog).GetField("_profiles", PRIVATE)
                .GetValue(catalog)).Add(UnitTypeId.Ship(TestUnits.VENATOR), profile);
            return new Scene(roster, catalog, _views, fogEnabled) { Profile = profile };
        }

        private sealed class Scene
        {
            public readonly PlayerRoster Roster;
            public readonly EntityLocator Locator = new EntityLocator();
            public readonly AiWorldSnapshot World;
            public readonly TeamIntelRegistry Intel = new TeamIntelRegistry();
            public readonly VisionService Vision;
            public readonly EnemyStrategicContextBuilder Builder;
            /// <summary>The one ship profile of the scene's catalog.</summary>
            public UnitCombatProfile Profile;
            private readonly List<GameObject> _views;

            public Scene(PlayerRoster roster, UnitCombatProfileCatalog catalog, List<GameObject> views, bool fogEnabled)
            {
                Roster = roster;
                _views = views;
                World = new AiWorldSnapshot(Locator);
                Vision = new VisionService(roster, fogEnabled, () => 0f);
                var zones = new EmptyZones();
                Builder = new EnemyStrategicContextBuilder(null, null, Array.Empty<IEnemyCaptureObjectiveSource>(),
                    Locator, null, roster, new ForceCompositionBuilder(Locator, catalog, World), Intel, Vision,
                    roster.Get(TestPlayers.Enemy), null, null, zones, null, new EnemyStationPressureTracker(), null,
                    World, new TeamAiPictureRegistry(Intel, roster, zones, catalog, World), new EnemyFactionModel(null, null),
                    new PlayerRegistry(), new TestMap());
            }

            public StubEntity AddShip(long id, PlayerId owner, Vector3 position, float hull, bool report = true)
            {
                StubEntity ship = Add(id, owner, position, hull, ShipClass.Capital);
                ship.HasUnitType = true;
                ship.UnitTypeId = UnitTypeId.Ship(TestUnits.VENATOR);
                if (report && owner != TestPlayers.Enemy)
                {
                    Intel.Get(Roster.Get(TestPlayers.Enemy).Team).Report(new HostileSighting(id, ship.UnitTypeId, owner,
                        ToPoint(position), hull, 0f, 1f, 0f));
                }

                return ship;
            }

            /// <summary>A fresh sighting of a hostile ship with <paramref name="hull"/>, seen at <paramref name="now"/>.</summary>
            public void Report(StubEntity ship, Vector3 position, float hull, float now) =>
                Intel.Get(Roster.Get(TestPlayers.Enemy).Team).Report(new HostileSighting(ship.Id, ship.UnitTypeId,
                    ship.Owner, ToPoint(position), hull, 0f, 1f, now));

            public StubEntity AddStation(long id, PlayerId owner, Vector3 position, float hull)
            {
                StubEntity station = Add(id, owner, position, hull, ShipClass.Structure);
                station.IsPlayerBase = true;
                return station;
            }

            /// <summary>The non-group local rating around <paramref name="origin"/>.</summary>
            public float RateFight(Vector3 origin)
            {
                RefreshPicture(0f);
                Builder.LocalFight.BuildLocalForces(Array.Empty<IShipEntity>(), origin, 0f);
                return LocalRating();
            }

            /// <summary>The group's local rating with own ship <paramref name="shipId"/> and a recent group death.</summary>
            public float RateGroupFight(long shipId, Vector3? death)
            {
                RefreshPicture(0f);
                Builder.Group.GroupScoped = true;
                HashSet<long> ids = Builder.Group.OwnShipIds;
                ids.Clear();
                ids.Add(shipId);
                Builder.LocalFight.LastDeathPosition = death ?? Vector3.zero;
                Builder.LocalFight.LastDeathTime = death.HasValue ? 0f : float.NegativeInfinity;
                Vector3 position = ((StubEntity)Locator.GetEntity(shipId)).Transform.position;
                Builder.LocalFight.BuildLocalForces(new IShipEntity[] { new StubShip(shipId, position) }, position, 0f);
                return LocalRating();
            }

            public void RefreshPicture(float now) =>
                ((TeamAiPicture)typeof(EnemyStrategicContextBuilder).GetField("_teamPicture", PRIVATE).GetValue(Builder))
                    .Refresh(now);

            private float LocalRating() =>
                CombatMatchup.Advantage(Builder.Group.LocalOwnForce, Builder.Group.LocalThreatForce);

            private StubEntity Add(long id, PlayerId owner, Vector3 position, float hull, ShipClass shipClass)
            {
                var view = new GameObject("Rated unit " + id);
                _views.Add(view);
                view.transform.position = position;
                var entity = new StubEntity(id, owner, new StubHealth(hull, shipClass, owner), view.transform);
                Locator.AddEntity(entity);
                return entity;
            }

            private static FormationPoint ToPoint(Vector3 position) => new FormationPoint(position.x, position.z);
        }

        private sealed class StubEntity : GameEntity, IEntityTransformFacade, IUnitTypeFacade, IPlayerBaseFacade
        {
            public long Id { get; }
            public IEntityStatus Status { get; }
            public PlayerId Owner { get; }
            public Transform Transform { get; }
            public UnitTypeId UnitTypeId { get; set; }
            public bool HasUnitType { get; set; }
            public bool IsPlayerBase { get; set; }

            public StubEntity(long id, PlayerId owner, IHealthModelObserver health, Transform transform)
            {
                Id = id;
                Owner = owner;
                Status = health;
                Transform = transform;
            }

            public bool TryGetFacade<TFacade>(out TFacade facade) where TFacade : IEntityFacade
            { if (EmpireAtWar.Tests.Editor.TestHealthFacade.TryGet(Status, out facade))
                {
                    return true;
                }

                if (!HasUnitType && typeof(TFacade) == typeof(IUnitTypeFacade) ||
                    !IsPlayerBase && typeof(TFacade) == typeof(IPlayerBaseFacade) || !(this is TFacade self))
                {
                    facade = default;
                    return false;
                }
                facade = self;
                return true;
            }

            public TFacade GetFacade<TFacade>() where TFacade : IEntityFacade =>
                EmpireAtWar.Tests.Editor.TestHealthFacade.TryGet(Status, out TFacade healthFacade) ? healthFacade :
                TryGetFacade(out TFacade facade) ? facade : throw new InvalidOperationException(typeof(TFacade).Name);
        }

        private sealed class StubHealth : IHealthModelObserver
        {
            public event Action OnDestroy { add { } remove { } }
            public event Action OnValueChanged { add { } remove { } }
            public ShipClass ShipClass { get; }
            public IReadOnlyList<IReadOnlyHardPointModel> HardPointModels => Array.Empty<IReadOnlyHardPointModel>();
            public float Hull { get; set; }
            public float HullPercentage => 1f;
            public float Shields => 0f;
            public float ShieldPercentage => 0f;
            public bool IsDestroyed { get; set; }
            public bool IsLostShieldGenerator => false;
            public bool HasUnits => true;
            public bool HasLiveHardPoints => true;
            public bool HasShields => false;
            public PlayerId Owner { get; }

            public StubHealth(float hull, ShipClass shipClass, PlayerId owner)
            {
                Hull = hull;
                ShipClass = shipClass;
                Owner = owner;
            }

            public IHardPointTarget[] GetShipUnits(HardPointType hardPointType) => Array.Empty<IHardPointTarget>();
        }

        private sealed class StubShip : IShipEntity
        {
            public PlayerId Owner => TestPlayers.Enemy;
            public Vector3 WorldPosition { get; }
            public float NavigationRadius => 5f;
            public float NavigationSpeed => SHIP_SPEED;
            public long EntityId { get; }
            public UnitOrderType CurrentOrder => UnitOrderType.None;

            public StubShip(long id, Vector3 position)
            {
                EntityId = id;
                WorldPosition = position;
            }
        }

        private sealed class EmptyZones : IReinforcementZoneSource
        {
            public IReadOnlyList<ReinforcementZone> Zones => Array.Empty<ReinforcementZone>();
            public float SquadronCaptureWeight => 0.5f;
            public (float Friendly, float Hostile) GetTeamStrengths(ReinforcementZone zone, PlayerId owner) =>
                default;
        }
    }
}
