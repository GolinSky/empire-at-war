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
using EmpireAtWar.Core;
using NUnit.Framework;
using UnityEngine;
using GameEntity = EmpireAtWar.Battle.Entities.IEntity;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>
    /// Characterization of the main force's team answers before the team request planner split (plan
    /// Enemy_AI_Layers_And_Group_States, step 3): ally-defense idle release, armada hold / repoint / grace and switch,
    /// human push hold, flank staging. Inputs are built here; no tuned asset values.
    /// </summary>
    [Category("EnemyAi")]
    public sealed class EnemyTeamAnswerTests
    {
        private const BindingFlags PRIVATE = BindingFlags.Instance | BindingFlags.NonPublic;
        private const float SHIP_SPEED = 30f;

        private readonly List<GameObject> _views = new List<GameObject>();
        private BattleClock _clock;

        [SetUp]
        public void SetUp() => _clock = new BattleClock(new SkirmishStateModel());

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject view in _views)
            {
                UnityEngine.Object.DestroyImmediate(view);
            }

            _views.Clear();
            _clock.Restore(0f);
        }

        // S5 / P2: an ally-defense answer with no attacker and no local hostile is released after the idle time; the
        // released regular answer stays off for the release time while the last-resort answer still holds.
        [Test]
        public void AllyDefense_IdleAnswerIsReleasedWhileTheLastResortStillHolds()
        {
            Scene scene = CreateScene(TestPlayers.CreateTeamGame(), TestPlayers.Enemy);
            Vector3 station = Vector3.right * 2000f;
            TeamAiCooperation cooperation = scene.Picture.Cooperation;
            const float IDLE = EnemyStrategicContextBuilder.ALLY_DEFENSE_IDLE_SECONDS;
            const float RELEASE = EnemyStrategicContextBuilder.ALLY_DEFENSE_RELEASE_SECONDS;
            TacticalMarker Answer(float now)
            {
                _clock.Restore(now);
                var force = new ForceComposition();
                force.Add(scene.Profile, 1000f, 0f, 1f);
                cooperation.PublishStrike(TestPlayers.Enemy, force, TestPlayers.Human, Vector3.zero, true, now);
                cooperation.RequestDefense(TestPlayers.SecondEnemy, station, now);
                return scene.SelectAllyDefense(out _);
            }

            TacticalMarker first = Answer(0f);
            Assert.That(first, Is.Not.Null, "A free main force answers the allied request.");
            Assert.That(first.Type, Is.EqualTo(TacticalMarkerType.Defend));
            Assert.That(first.Sender, Is.EqualTo(TestPlayers.SecondEnemy));
            Assert.That(Answer(IDLE - 1f), Is.SameAs(first), "Idle, but not for the idle time yet.");
            Assert.That(Answer(IDLE), Is.Null, "Idle for the idle time: the regular answer is released.");
            Assert.That(Answer(IDLE + 1f), Is.Not.Null, "Inside the release time the last-resort answer still holds.");
            Assert.That(Answer(IDLE + RELEASE - 1f), Is.Not.Null, "A last-resort answer is never released.");
            Assert.That(Answer(IDLE + RELEASE + 1f), Is.Null,
                "After the release time the regular answer returns with the idle time counted under the last resort: " +
                "released again at once (current behaviour).");
        }

        // W37: an intercept stands for the response hold before it may turn into a defend at the asset.
        [Test]
        public void ArmadaAnswer_InterceptIsHeldForTheResponseHoldThenTurnsToDefend()
        {
            Scene scene = CreateScene(TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard), TestPlayers.Enemy);
            ArmadaSetup armada = scene.AddArmadaAtStation(Vector3.left * 3000f);

            TacticalMarker first = scene.RespondToArmada(armada, armada.Position, 1000f, 0f);
            Assert.That(first, Is.Not.Null);
            Assert.That(first.Type, Is.EqualTo(TacticalMarkerType.Attack), "A much stronger group intercepts.");

            TacticalMarker held = scene.RespondToArmada(armada, armada.Position, 1e7f, 10f);
            Assert.That(held.Type, Is.EqualTo(TacticalMarkerType.Attack), "Outmatched inside the 15 s hold: still an intercept.");

            TacticalMarker turned = scene.RespondToArmada(armada, armada.Position, 1e7f, 16f);
            Assert.That(turned, Is.Not.Null);
            Assert.That(turned.Type, Is.EqualTo(TacticalMarkerType.Defend), "Past the hold the answer turns to the asset.");
        }

        // Each new intercept point re-orders every ship: the point follows the armada only past one weapon range (500).
        [Test]
        public void ArmadaAnswer_InterceptPointFollowsTheArmadaOnlyPastTheRepointDistance()
        {
            Scene scene = CreateScene(TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard), TestPlayers.Enemy);
            ArmadaSetup armada = scene.AddArmadaAtStation(Vector3.left * 3000f);

            TacticalMarker first = scene.RespondToArmada(armada, armada.Position, 1000f, 0f);
            Assert.That(first.Type, Is.EqualTo(TacticalMarkerType.Attack));

            TacticalMarker near = scene.RespondToArmada(armada, armada.Position + Vector3.right * 400f, 1000f, 1f);
            Assert.That(near.Point, Is.EqualTo(first.Point), "Moved less than the repoint distance: same point.");

            Vector3 farPosition = armada.Position + Vector3.right * 700f;
            TacticalMarker far = scene.RespondToArmada(armada, farPosition, 1000f, 2f);
            Assert.That(far.Point, Is.Not.EqualTo(first.Point), "Moved past the repoint distance: a new point.");
            Assert.That(EnemyZoneGeometry.PlanarDistance(far.Point, farPosition),
                Is.LessThan(EnemyZoneGeometry.PlanarDistance(far.Point, armada.Position)));
        }

        // N4: an answered armada that stops threatening keeps its answer for the loss grace (6 s), then the answer ends.
        [Test]
        public void ArmadaAnswer_LostArmadaKeepsItsAnswerOnlyForTheLossGrace()
        {
            Scene scene = CreateScene(TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard), TestPlayers.Enemy);
            ArmadaSetup armada = scene.AddArmadaAtStation(Vector3.left * 3000f);
            Vector3 gone = armada.Position + Vector3.right * 20000f;

            TacticalMarker first = scene.RespondToArmada(armada, armada.Position, 1000f, 0f);
            Assert.That(first, Is.Not.Null);

            Assert.That(scene.RespondToArmada(armada, gone, 1000f, 3f), Is.SameAs(first), "Inside the grace.");
            Assert.That(scene.RespondToArmada(armada, gone, 1000f, 7f), Is.Null, "Past the grace the answer ends.");
        }

        // P1b: the armada answered changes through EnemyTargetCommitment: not before the minimum time, then only for a
        // clearly more urgent armada.
        [Test]
        public void ArmadaAnswer_SwitchesToAClearlyMoreUrgentArmadaOnlyAfterTheMinimumTime()
        {
            const float SPACING = 3000f;
            Scene scene = CreateScene(TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard), TestPlayers.Enemy);
            scene.AddStation(10, TestPlayers.Enemy, Vector3.left * SPACING, 1000f);
            scene.AddStation(11, TestPlayers.Enemy, Vector3.right * SPACING, 1000f);
            Vector3 west = Vector3.left * SPACING + Vector3.forward * 600f;
            Vector3 east = Vector3.right * SPACING + Vector3.forward * 600f;
            StubEntity[] westShips = { scene.AddShip(2, TestPlayers.Human, west, 1000f), scene.AddShip(3, TestPlayers.Human, west, 1000f) };
            StubEntity[] eastShips = { scene.AddShip(4, TestPlayers.Human, east, 100f), scene.AddShip(5, TestPlayers.Human, east, 100f) };
            scene.AddOwnShip(1, Vector3.zero, 1000f);
            float hold = EnemyTargetCommitment.MIN_TARGET_SECONDS;
            TacticalMarker Respond(float eastHull, float now)
            {
                foreach (StubEntity ship in westShips)
                {
                    scene.Report(ship, west, 1000f, now);
                }

                foreach (StubEntity ship in eastShips)
                {
                    scene.Report(ship, east, eastHull, now);
                }

                _clock.Restore(now);
                scene.Picture.Refresh(now);
                return scene.SelectArmada(EnemyStrategicState.Hold);
            }

            Assert.That(Mathf.Sign(Respond(100f, 0f).Point.x), Is.EqualTo(-1f), "The stronger west armada is answered.");
            Assert.That(Mathf.Sign(Respond(1e5f, hold * 0.5f).Point.x), Is.EqualTo(-1f),
                "A clearly more urgent armada waits for the minimum time.");
            Assert.That(Mathf.Sign(Respond(1e5f, hold * 2f).Point.x), Is.EqualTo(1f),
                "After the minimum time the clearly more urgent armada is answered.");
        }

        // G4, battle 20261210_134157: intercepts into a hostile base rated the ships alone (mobile 1.36–5.41) while the
        // fight there rated 0.42–0.60. The intercept rating counts the hostile station beside the armada.
        [TestCase(false, TestName = "ArmadaAnswer_NearbyArmadaInOpenSpaceIsIntercepted")]
        [TestCase(true, TestName = "ArmadaAnswer_NearbyArmadaBesideAHostileStationIsNotIntercepted")]
        public void ArmadaAnswer_InterceptRatingCountsTheHostileBaseBesideTheArmada(bool besideHostileStation)
        {
            Scene scene = CreateScene(TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard), TestPlayers.Enemy);
            Vector3 position = Vector3.left * 3000f;
            var armada = new ArmadaSetup(position, new[]
            {
                scene.AddShip(2, TestPlayers.Human, position, 1000f), scene.AddShip(3, TestPlayers.Human, position, 1000f)
            });
            // The ships alone are beaten by far; no own station: the armada threatens no asset.
            scene.AddOwnShip(1, position + Vector3.right * 200f, 100000f);
            if (besideHostileStation)
            {
                scene.AddStation(40, TestPlayers.Human, position + Vector3.back * 300f, 1e9f);
            }

            TacticalMarker answer = scene.RespondToArmada(armada, position, 1000f, 0f);

            if (besideHostileStation)
            {
                Assert.That(answer, Is.Null, "The hostile station fights the intercept too: no answer.");
                return;
            }

            Assert.That(answer, Is.Not.Null);
            Assert.That(answer.Type, Is.EqualTo(TacticalMarkerType.Attack), "Ships alone, beaten by far: intercept.");
        }

        // H3 (battles 20261210_165856, _171153): 9-10 of 12-14 intercept points lay 1,002-1,488 from a hostile station,
        // outside the fixed 1,000 scan but inside its guns. A station counts when its reach covers the armada.
        [TestCase(true, TestName = "ArmadaAnswer_ArmadaInsideAFarStationsReachIsNotIntercepted")]
        [TestCase(false, TestName = "ArmadaAnswer_ArmadaOutsideAFarStationsReachIsIntercepted")]
        public void ArmadaAnswer_InterceptRatingCountsAStationWhoseGunsReachTheArmada(bool insideReach)
        {
            Scene scene = CreateScene(TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard), TestPlayers.Enemy);
            Vector3 position = Vector3.left * 3000f;
            var armada = new ArmadaSetup(position, new[]
            {
                scene.AddShip(2, TestPlayers.Human, position, 1000f), scene.AddShip(3, TestPlayers.Human, position, 1000f)
            });
            scene.AddOwnShip(1, position + Vector3.right * 200f, 100000f);
            const float RADIUS = EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS;
            float distance = RADIUS * 1.1f;
            StubEntity station = scene.AddStation(40, TestPlayers.Human, position + Vector3.back * distance, 1e9f);
            station.HasCombat = true;
            station.WeaponRange = insideReach ? distance * 1.2f : RADIUS * 0.5f;

            TacticalMarker answer = scene.RespondToArmada(armada, position, 1000f, 0f);

            if (insideReach)
            {
                Assert.That(answer, Is.Null, "The station's guns reach the intercept: no answer.");
                return;
            }

            Assert.That(answer, Is.Not.Null);
            Assert.That(answer.Type, Is.EqualTo(TacticalMarkerType.Attack), "Out of the station's reach: intercept.");
        }

        // User 2026-12-07: the AI joins its human ally's fight and keeps the push for the push hold (20 s) even when
        // the rating dips; past the hold an outmatched push ends.
        [Test]
        public void HumanPush_IsKeptForThePushHoldThenEndsWhenOutmatched()
        {
            Scene scene = CreateScene(TestPlayers.CreateTeamGame(), TestPlayers.Ally);
            Vector3 hostilePosition = Vector3.right * 100f;
            StubEntity hostile = scene.AddShip(20, TestPlayers.Enemy, hostilePosition, 100f);
            for (int i = 0; i < 3; i++)
            {
                StubEntity human = scene.AddShip(30 + i, TestPlayers.Human, Vector3.forward * (50f * i), 1000f);
                human.HasCombat = true;
                human.Target = hostile;
                human.WeaponRange = 500f;
            }

            scene.AddOwnShip(1, Vector3.left * 200f, 1000f);
            TacticalMarker Push(float hostileHull, float now, out GameEntity target)
            {
                scene.Report(hostile, hostilePosition, hostileHull, now);
                _clock.Restore(now);
                scene.Picture.Refresh(now);
                return scene.SelectHumanPush(EnemyStrategicState.Hold, out target);
            }

            TacticalMarker first = Push(100f, 0f, out GameEntity pushTarget);
            Assert.That(first, Is.Not.Null, "Three human ships fight a weaker hostile: the AI joins.");
            Assert.That(first.Type, Is.EqualTo(TacticalMarkerType.Attack));
            Assert.That(first.Sender, Is.EqualTo(TestPlayers.Human));
            Assert.That(pushTarget, Is.SameAs(hostile));

            Assert.That(Push(1e7f, 10f, out _), Is.SameAs(first), "Outmatched inside the hold: the push stays.");
            Assert.That(Push(1e7f, 21f, out _), Is.Null, "Outmatched past the hold: the push ends.");
        }

        // Battle 20261210_113402: the ally AI ended and retook the push 26 times, as fast as 0.5 s apart. After a push
        // ends, the same fight is not joined again inside the rejoin hold, and is joined again after it.
        [Test]
        public void HumanPush_EndedPushIsNotRetakenInsideTheRejoinHold()
        {
            Scene scene = CreateScene(TestPlayers.CreateTeamGame(), TestPlayers.Ally);
            Vector3 hostilePosition = Vector3.right * 100f;
            StubEntity hostile = scene.AddShip(20, TestPlayers.Enemy, hostilePosition, 100f);
            for (int i = 0; i < 3; i++)
            {
                StubEntity human = scene.AddShip(30 + i, TestPlayers.Human, Vector3.forward * (50f * i), 1000f);
                human.HasCombat = true;
                human.Target = hostile;
                human.WeaponRange = 500f;
            }

            scene.AddOwnShip(1, Vector3.left * 200f, 1000f);
            TacticalMarker Push(float hostileHull, float now)
            {
                scene.Report(hostile, hostilePosition, hostileHull, now);
                _clock.Restore(now);
                scene.Picture.Refresh(now);
                return scene.SelectHumanPush(EnemyStrategicState.Hold, out _);
            }

            const float REJOIN = EnemyHumanPushAnswer.HUMAN_PUSH_REJOIN_SECONDS;
            Assert.That(Push(100f, 0f), Is.Not.Null, "The AI joins the human's fight.");
            float ended = 30f;
            Assert.That(Push(1e7f, ended), Is.Null, "Outmatched past the push hold: the push ends.");

            Assert.That(Push(100f, ended + REJOIN * 0.5f), Is.Null, "The same winning fight inside the rejoin hold.");
            Assert.That(Push(100f, ended + REJOIN + 1f), Is.Not.Null, "After the rejoin hold the push is taken again.");
        }

        // Battle 20261207_125225: the flank stages opposite the lead unless that lies outward of the station; then the
        // sides are tried, +90° first.
        [Test]
        public void FlankStaging_OppositeTheLeadWhenThatPointFacesTheCenter()
        {
            Scene scene = CreateScene(TestPlayers.CreateTeamGame(), TestPlayers.Enemy, centerZone: Vector3.zero);
            Vector3 stationPosition = Vector3.right * 2000f;
            StubEntity station = scene.AddStation(50, TestPlayers.Human, stationPosition, 5000f);
            // The lead approaches from the outer side: opposite it lies toward the center.
            scene.Picture.Cooperation.JoinAssault(TestPlayers.SecondEnemy, station.Id, stationPosition,
                Vector3.right * 4000f, null, 0f, out Vector3 bearing);

            Vector3 staging = scene.StageFlank(station, Vector3.left * 3000f, 0f);

            float standOff = EnemyZoneGeometry.PlanarDistance(staging, stationPosition);
            Assert.That(standOff, Is.GreaterThan(0f));
            AssertPlanar(staging, stationPosition - bearing * standOff, "Opposite the lead.");
        }

        [Test]
        public void FlankStaging_OutwardOppositePointFallsBackToThePlusNinetyDegreeSide()
        {
            Scene scene = CreateScene(TestPlayers.CreateTeamGame(), TestPlayers.Enemy, centerZone: Vector3.zero);
            Vector3 stationPosition = Vector3.right * 2000f;
            StubEntity station = scene.AddStation(50, TestPlayers.Human, stationPosition, 5000f);
            // The lead approaches from the center side: opposite it lies outward of the station.
            scene.Picture.Cooperation.JoinAssault(TestPlayers.SecondEnemy, station.Id, stationPosition, Vector3.zero,
                null, 0f, out Vector3 bearing);

            Vector3 staging = scene.StageFlank(station, Vector3.left * 3000f, 0f);

            float standOff = EnemyZoneGeometry.PlanarDistance(staging, stationPosition);
            Assert.That(standOff, Is.GreaterThan(0f));
            AssertPlanar(staging, stationPosition + Quaternion.AngleAxis(90f, Vector3.up) * -bearing * standOff,
                "The +90° side is tried before -90°.");
        }

        // G3, battle 20261210_134157: a flank staging point lay 160+ outside the map; it passed the center test. The
        // map here is ±3000 with the center zone near its north edge: opposite the lead (north) and +90° (east) lie
        // outside, -90° (west) inside.
        [Test]
        public void FlankStaging_OppositePointOutsideTheMapFallsToTheNextCandidateInside()
        {
            const float HALF_SIZE = 3000f;
            Vector3 center = new Vector3(0f, 0f, 1500f);
            Scene scene = CreateScene(TestPlayers.CreateTeamGame(), TestPlayers.Enemy, centerZone: center,
                mapHalfSize: HALF_SIZE);
            Vector3 stationPosition = new Vector3(1500f, 0f, 1500f);
            StubEntity station = AddArmedStation(scene, stationPosition);
            scene.Picture.Cooperation.JoinAssault(TestPlayers.SecondEnemy, station.Id, stationPosition,
                new Vector3(1500f, 0f, 0f), null, 0f, out Vector3 bearing);

            Vector3 staging = scene.StageFlank(station, Vector3.left * 2000f, 0f);

            float standOff = EnemyZoneGeometry.PlanarDistance(staging, stationPosition);
            Vector3 opposite = stationPosition - bearing * standOff;
            Assert.That(EnemyZoneGeometry.PlanarDistance(opposite, center),
                Is.LessThanOrEqualTo(EnemyZoneGeometry.PlanarDistance(stationPosition, center) + standOff * 0.5f),
                "Setup: the opposite point passes the center test.");
            Assert.That(Mathf.Abs(opposite.z), Is.GreaterThan(HALF_SIZE - EnemyTeamAssaultStaging.MAP_EDGE_MARGIN),
                "Setup: the opposite point lies outside the map margin.");
            AssertPlanar(staging, stationPosition + Quaternion.AngleAxis(-90f, Vector3.up) * -bearing * standOff,
                "The first candidate inside the map: -90°.");
            AssertInsideMap(staging, HALF_SIZE);
        }

        [Test]
        public void LeadStaging_IsClampedInsideTheMap()
        {
            const float HALF_SIZE = 3000f;
            Scene scene = CreateScene(TestPlayers.CreateTeamGame(), TestPlayers.Enemy, mapHalfSize: HALF_SIZE);
            Vector3 stationPosition = new Vector3(1500f, 0f, 1000f);
            StubEntity station = AddArmedStation(scene, stationPosition);
            // The lead approaches from the north edge, outside the stand-off: its own staging point lies outside the map.
            Vector3 fleet = new Vector3(1500f, 0f, 2600f);
            Assert.That(scene.Stage(station, fleet, 0f), Is.Null, "Alone: no team assault, no staging.");
            scene.Picture.Cooperation.JoinAssault(TestPlayers.SecondEnemy, station.Id, stationPosition,
                Vector3.left * 2000f, null, 0f, out _);

            Vector3? staging = scene.Stage(station, fleet, 1f);

            Assert.That(staging.HasValue, Is.True, "The lead holds at its staging point.");
            AssertInsideMap(staging.Value, HALF_SIZE);
            Assert.That(staging.Value.x, Is.EqualTo(stationPosition.x).Within(0.5f), "On the lead's own bearing.");
            Assert.That(staging.Value.z, Is.GreaterThan(stationPosition.z));
        }

        // G2 / L6, battle 20261210_134157: both fleets were sent back to staging while they fired on the station. A force
        // inside the stand-off gets no staging point while its partner is still on the way, and counts as staged.
        [Test]
        public void TeamAssault_ForceInsideTheStandOffGetsNoStagingPoint()
        {
            Scene scene = CreateScene(TestPlayers.CreateTeamGame(), TestPlayers.Enemy, centerZone: Vector3.zero);
            Vector3 stationPosition = Vector3.right * 2000f;
            StubEntity station = AddArmedStation(scene, stationPosition);
            scene.Picture.Cooperation.JoinAssault(TestPlayers.SecondEnemy, station.Id, stationPosition,
                Vector3.right * 6000f, null, 0f, out _);

            EnemyStrategicContext context = scene.RunTeamAssault(station, stationPosition + Vector3.forward * 300f, 0f);

            Assert.That(context.AssaultStaging.HasValue, Is.False, "In the fight: never pulled back out to stage.");
            Assert.That(context.AssaultGate, Does.Contain("staged=True;finalLeg=False"),
                "The partner is still on its way: the final leg has not started.");
            Assert.That(context.AssaultGate, Does.Contain("inStandOff=True"));
        }

        /// <summary>A hostile station with 1000 weapon reach: stand-off 1400 (reach + the 400 stage margin).</summary>
        private static StubEntity AddArmedStation(Scene scene, Vector3 position)
        {
            StubEntity station = scene.AddStation(50, TestPlayers.Human, position, 5000f);
            station.HasCombat = true;
            station.WeaponRange = 1000f;
            return station;
        }

        private static void AssertInsideMap(Vector3 point, float halfSize)
        {
            float limit = halfSize - EnemyTeamAssaultStaging.MAP_EDGE_MARGIN + 0.5f;
            Assert.That(Mathf.Abs(point.x), Is.LessThanOrEqualTo(limit), "Inside the map margin (x).");
            Assert.That(Mathf.Abs(point.z), Is.LessThanOrEqualTo(limit), "Inside the map margin (z).");
        }

        // Step 5: an intercept is dropped while the group loses the fight it stands in; ally defense never is.
        [Test]
        public void LostFight_DefersOnlyAnInterceptAndNeverAllyDefense()
        {
            Scene scene = CreateScene(TestPlayers.CreateTeamGame(), TestPlayers.Enemy);
            EnemyTeamAnswer push = scene.Builder.HumanPush;
            EnemyTeamAnswer allyDefense = scene.Builder.AllyDefense;
            TacticalMarker intercept = Marker(TacticalMarkerType.Attack, scene.Owner.Team);
            TacticalMarker defend = Marker(TacticalMarkerType.Defend, scene.Owner.Team);
            const float LOST_LINE = EnemyStrategicDecisionModel.CAPTURE_PULL_BACK_ADVANTAGE;
            EnemyStrategicSnapshot lost = FightSnapshot(LOST_LINE * 0.5f);
            EnemyStrategicSnapshot won = FightSnapshot(LOST_LINE * 2f);

            Assert.That(push.DefersForLostFight(new EnemyTeamRequest(push, intercept, "push", null), lost), Is.True);
            Assert.That(push.DefersForLostFight(new EnemyTeamRequest(push, intercept, "push", null), won), Is.False);
            Assert.That(push.DefersForLostFight(new EnemyTeamRequest(push, defend, "push", null), lost), Is.False,
                "Only an intercept.");
            Assert.That(allyDefense.DefersForLostFight(new EnemyTeamRequest(allyDefense, intercept, "ally", null), lost),
                Is.False, "An allied station is never left for a lost fight.");
        }

        // Step 5: an allied retreat marker passes every deferral and turns the group to a retreat; other markers hold.
        // Neither is a team answer, so the allocator still moves the group's ships.
        [Test]
        public void AlliedMarker_RetreatIsNeverDeferredAndRetreatsTheGroup()
        {
            // The rules read only the request; selection needs the marker source, not used here.
            var answer = new EnemyAlliedMarkerAnswer(null, null, null, null);
            var retreat = new EnemyTeamRequest(answer, Marker(TacticalMarkerType.Retreat, default), null, null);
            var attack = new EnemyTeamRequest(answer, Marker(TacticalMarkerType.Attack, default), null, null);

            Assert.That(answer.IsTeamAnswer, Is.False);
            Assert.That(answer.CanDefer(retreat), Is.False);
            Assert.That(answer.CanDefer(attack), Is.True);
            EnemyStrategicDecision retreatDecision = answer.Decide(retreat, 3);
            Assert.That(retreatDecision.State, Is.EqualTo(EnemyStrategicState.RetreatValue));
            Assert.That(retreatDecision.Reason, Is.EqualTo("Accepted allied Retreat request."));
            Assert.That(retreatDecision.CommittedShipCount, Is.EqualTo(3));
            Assert.That(answer.Decide(attack, 3).State, Is.EqualTo(EnemyStrategicState.Hold));
            Assert.That(answer.Kind(attack), Is.EqualTo(EnemyTeamAnswerKind.Intercept));
            Assert.That(answer.Kind(retreat), Is.EqualTo(EnemyTeamAnswerKind.Hold));
        }

        private static TacticalMarker Marker(TacticalMarkerType type, TeamId team) =>
            new TacticalMarker(-1L, type, TestPlayers.SecondEnemy, team, Vector3.zero, -1, 0f, 10f);

        private static EnemyStrategicSnapshot FightSnapshot(float localRaw) =>
            new EnemyStrategicSnapshot(BattleVictoryCondition.DestroyEnemyFleet, EnemyAiDifficulty.UltraHard, 1, 1, 0,
                1f, 0f, false, false, true, hasLocalThreat: true, localRaw: localRaw);

        [Test]
        public void AnswerHold_HoldsFromItsStartAndGracesFromTheLastSighting()
        {
            var hold = new EnemyAnswerHold();
            Assert.That(hold.IsHeld(0f, 10f), Is.False, "Never started: no hold.");
            Assert.That(hold.InGrace(0f, 5f), Is.False, "Never seen: no grace.");

            hold.Start(100f);
            hold.See(104f);
            Assert.That(hold.IsHeld(109f, 10f), Is.True);
            Assert.That(hold.IsHeld(110f, 10f), Is.False);
            Assert.That(hold.InGrace(108f, 5f), Is.True);
            Assert.That(hold.InGrace(109f, 5f), Is.False);

            hold.Stop();
            Assert.That(hold.IsHeld(101f, 10f), Is.False, "Stopped: the next answer starts a new hold.");
            Assert.That(hold.InGrace(108f, 5f), Is.True, "Stopping keeps the last sighting.");
        }

        private static void AssertPlanar(Vector3 actual, Vector3 expected, string message)
        {
            Assert.That(actual.x, Is.EqualTo(expected.x).Within(0.5f), message);
            Assert.That(actual.z, Is.EqualTo(expected.z).Within(0.5f), message);
        }

        private Scene CreateScene(PlayerRoster roster, PlayerId owner, Vector3? centerZone = null,
            float mapHalfSize = TestMap.WIDE_HALF_SIZE)
        {
            var catalog = new UnitCombatProfileCatalog(null, null, null, null);
            var damage = new float[ForceComposition.ClassSlots];
            damage[(int)ShipClass.Capital] = 100f;
            damage[(int)ShipClass.Structure] = 100f;
            var profile = new UnitCombatProfile(ShipClass.Capital, 1000f,
                0f, damage, damage, new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>(),
                speed: SHIP_SPEED, price: 1000f);
            // Test data only: the catalog has no public way to take a profile without the shipped data assets.
            ((Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog).GetField("_profiles", PRIVATE)
                .GetValue(catalog)).Add(UnitTypeId.Ship(TestUnits.VENATOR), profile);
            var zones = new ZoneSource();
            if (centerZone.HasValue)
            {
                zones.Items.Add(new ReinforcementZone(new ZoneView(centerZone.Value), TestPlayers.CreateLocalPlayer(roster),
                    new ReinforcementZoneModel(roster, PlayerId.None, 10f, 1f, true), isMain: true));
            }

            return new Scene(roster, owner, catalog, zones, new TestMap(mapHalfSize), _views, _clock) { Profile = profile };
        }

        private readonly struct ArmadaSetup
        {
            public readonly Vector3 Position;
            public readonly StubEntity[] Ships;

            public ArmadaSetup(Vector3 position, StubEntity[] ships)
            {
                Position = position;
                Ships = ships;
            }
        }

        private sealed class Scene
        {
            public readonly PlayerRoster Roster;
            public readonly PlayerSlot Owner;
            public readonly EntityLocator Locator = new EntityLocator();
            public readonly AiWorldSnapshot World;
            public readonly TeamIntelRegistry Intel = new TeamIntelRegistry();
            public readonly VisionService Vision;
            public readonly EnemyStrategicContextBuilder Builder;
            public readonly TeamAiPicture Picture;
            /// <summary>The one ship profile of the scene's catalog.</summary>
            public UnitCombatProfile Profile;
            private readonly List<GameObject> _views;
            private readonly BattleClock _clock;

            public Scene(PlayerRoster roster, PlayerId owner, UnitCombatProfileCatalog catalog, ZoneSource zones,
                TestMap map, List<GameObject> views, BattleClock clock)
            {
                Roster = roster;
                Owner = roster.Get(owner);
                _views = views;
                _clock = clock;
                World = new AiWorldSnapshot(Locator);
                Vision = new VisionService(roster, false, () => 0f);
                var pictures = new TeamAiPictureRegistry(Intel, roster, zones, catalog, World);
                Builder = new EnemyStrategicContextBuilder(null, null, Array.Empty<IEnemyCaptureObjectiveSource>(),
                    Locator, null, roster, new ForceCompositionBuilder(Locator, catalog, World), Intel, Vision,
                    Owner, null, null, zones, null, new EnemyStationPressureTracker(), null,
                    World, pictures, new EnemyFactionModel(null, null), new PlayerRegistry(), map);
                Picture = pictures.GetOrCreate(Owner);
            }

            public TacticalMarker SelectAllyDefense(out GameEntity attacker) =>
                MarkerOf(Builder.AllyDefense.Select(null, EnemyStrategicState.Hold, BattleClock.CurrentElapsed), out attacker);

            // The main force's answers read no context; only the allied marker answer does.
            public TacticalMarker SelectArmada(EnemyStrategicState planned) =>
                MarkerOf(Builder.ArmadaAnswer.Select(null, planned, BattleClock.CurrentElapsed), out _);

            public TacticalMarker SelectHumanPush(EnemyStrategicState planned, out GameEntity target) =>
                MarkerOf(Builder.HumanPush.Select(null, planned, BattleClock.CurrentElapsed), out target);

            private static TacticalMarker MarkerOf(EnemyTeamRequest request, out GameEntity target)
            {
                target = request == null ? null : request.Target;
                return request == null ? null : request.Marker;
            }

            /// <summary>Runs the team assault for an AI force at <paramref name="fleet"/> and returns its staging point.</summary>
            public Vector3 StageFlank(StubEntity station, Vector3 fleet, float now)
            {
                Vector3? staging = Stage(station, fleet, now);
                Assert.That(staging.HasValue, Is.True, "The flank holds at a staging point.");
                return staging.Value;
            }

            /// <summary>The team assault's staging point for an AI force at <paramref name="fleet"/>; null without one.</summary>
            public Vector3? Stage(StubEntity station, Vector3 fleet, float now) =>
                RunTeamAssault(station, fleet, now).AssaultStaging;

            /// <summary>Runs the team assault for an AI force at <paramref name="fleet"/>; returns its context.</summary>
            public EnemyStrategicContext RunTeamAssault(StubEntity station, Vector3 fleet, float now)
            {
                var ships = new IShipEntity[] { new StubShip(1, Owner.Id, fleet) };
                var context = new EnemyStrategicContext(ships, null, station, null, default, default, null, null);
                Builder.TeamAssault.Update(context, now);
                return context;
            }

            /// <summary>Own station at <paramref name="station"/>, two hostile ships 600 in front of it, a strong own group beside them.</summary>
            public ArmadaSetup AddArmadaAtStation(Vector3 station)
            {
                AddStation(10, Owner.Id, station, 1000f);
                Vector3 position = station + Vector3.forward * 600f;
                StubEntity[] ships =
                {
                    AddShip(2, TestPlayers.Human, position, 1000f), AddShip(3, TestPlayers.Human, position, 1000f)
                };
                AddOwnShip(1, position + Vector3.right * 200f, 100000f);
                return new ArmadaSetup(position, ships);
            }

            /// <summary>Reports the armada at <paramref name="position"/> with <paramref name="hull"/> per ship and answers it.</summary>
            public TacticalMarker RespondToArmada(ArmadaSetup armada, Vector3 position, float hull, float now)
            {
                foreach (StubEntity ship in armada.Ships)
                {
                    ship.Transform.position = position;
                    Report(ship, position, hull, now);
                }

                _clock.Restore(now);
                Picture.Refresh(now);
                return SelectArmada(EnemyStrategicState.Hold);
            }

            public void AddOwnShip(long id, Vector3 position, float hull)
            {
                AddShip(id, Owner.Id, position, hull);
                Builder.Group.OwnShips.Add(new StubShip(id, Owner.Id, position));
                Builder.Group.OwnForce.Add(Profile, hull, 0f, 1f);
            }

            public StubEntity AddShip(long id, PlayerId owner, Vector3 position, float hull)
            {
                StubEntity ship = Add(id, owner, position, hull, ShipClass.Capital);
                ship.HasUnitType = true;
                ship.UnitTypeId = UnitTypeId.Ship(TestUnits.VENATOR);
                return ship;
            }

            /// <summary>A fresh sighting of <paramref name="ship"/> for the owner's team, seen at <paramref name="now"/>.</summary>
            public void Report(StubEntity ship, Vector3 position, float hull, float now) =>
                Intel.Get(Owner.Team).Report(new HostileSighting(ship.Id, ship.UnitTypeId, ship.Owner,
                    new FormationPoint(position.x, position.z), hull, 0f, 1f, now));

            public StubEntity AddStation(long id, PlayerId owner, Vector3 position, float hull)
            {
                StubEntity station = Add(id, owner, position, hull, ShipClass.Structure);
                station.IsPlayerBase = true;
                return station;
            }

            private StubEntity Add(long id, PlayerId owner, Vector3 position, float hull, ShipClass shipClass)
            {
                var view = new GameObject("Team answer unit " + id);
                _views.Add(view);
                view.transform.position = position;
                var entity = new StubEntity(id, owner, new StubHealth(hull, shipClass, owner), view.transform);
                Locator.AddEntity(entity);
                return entity;
            }
        }

        private sealed class StubEntity : GameEntity, IEntityTransformFacade, IUnitTypeFacade, IPlayerBaseFacade,
            IUnitCombatObserverFacade
        {
            public long Id { get; }
            public IEntityStatus Status { get; }
            public PlayerId Owner { get; }
            public Transform Transform { get; }
            public UnitTypeId UnitTypeId { get; set; }
            public bool HasUnitType { get; set; }
            public bool IsPlayerBase { get; set; }
            public bool HasCombat { get; set; }
            public float WeaponRange { get; set; }
            public float RadarRange => WeaponRange;
            public GameEntity Target { get; set; }

            public StubEntity(long id, PlayerId owner, IHealthModelObserver health, Transform transform)
            {
                Id = id;
                Owner = owner;
                Status = health;
                Transform = transform;
            }

            public bool IsAttacking(GameEntity target) => Target == target;

            public bool TryGetFacade<TFacade>(out TFacade facade) where TFacade : IEntityFacade
            {
                if (TestHealthFacade.TryGet(Status, out facade))
                {
                    return true;
                }

                if (!HasUnitType && typeof(TFacade) == typeof(IUnitTypeFacade) ||
                    !IsPlayerBase && typeof(TFacade) == typeof(IPlayerBaseFacade) ||
                    !HasCombat && typeof(TFacade) == typeof(IUnitCombatObserverFacade) || !(this is TFacade self))
                {
                    facade = default;
                    return false;
                }

                facade = self;
                return true;
            }

            public TFacade GetFacade<TFacade>() where TFacade : IEntityFacade =>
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
            public PlayerId Owner { get; }
            public Vector3 WorldPosition { get; }
            public float NavigationRadius => 5f;
            public float NavigationSpeed => SHIP_SPEED;
            public long EntityId { get; }
            public UnitOrderType CurrentOrder => UnitOrderType.None;

            public StubShip(long id, PlayerId owner, Vector3 position)
            {
                EntityId = id;
                Owner = owner;
                WorldPosition = position;
            }
        }

        private sealed class ZoneSource : IReinforcementZoneSource
        {
            public List<ReinforcementZone> Items { get; } = new List<ReinforcementZone>();
            public IReadOnlyList<ReinforcementZone> Zones => Items;
            public float SquadronCaptureWeight => 0.5f;
            public (float Friendly, float Hostile) GetTeamStrengths(ReinforcementZone zone, PlayerId owner) => default;
        }

        private sealed class ZoneView : IReinforcementZoneComponent
        {
            public Vector3 Center { get; }
            public float Radius => 10f;
            public PlayerId StartingOwner => PlayerId.None;
            public bool IsCapturable => true;
            public float CaptureDuration => 10f;

            public ZoneView(Vector3 center)
            {
                Center = center;
            }

            public void SetVisibility(bool isVisible, bool showCaptureUi) { }

            public void Render(OwnerRelation owner, OwnerRelation capturer, float captureProgress, bool isContested,
                OwnerRelation contestingFirst = OwnerRelation.Neutral, OwnerRelation contestingSecond = OwnerRelation.Neutral) { }
        }
    }
}
