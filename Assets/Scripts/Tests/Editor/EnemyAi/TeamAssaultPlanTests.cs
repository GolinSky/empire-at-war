using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Players;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>G5 (2026-11-30): team assault roles, flank bearing and the joint final leg.</summary>
    [TestFixture, Category("EnemyAi")]
    public sealed class TeamAssaultPlanTests
    {
        private const long STATION = 42;
        private static readonly PlayerId FIRST = new PlayerId(1);
        private static readonly PlayerId SECOND = new PlayerId(3);
        private static readonly Vector3 STATION_POSITION = Vector3.zero;

        [Test]
        public void AloneTheAiAssaultsStraightIn()
        {
            var team = new TeamAiCooperation();
            Assert.That(team.JoinAssault(FIRST, STATION, STATION_POSITION, new Vector3(0f, 0f, 3000f), null, 0f, out _),
                Is.EqualTo(TeamAssaultRole.None));
        }

        [Test]
        public void TheFirstAiLeadsAndTheSecondFlanksFromTheLeadsBearing()
        {
            var team = new TeamAiCooperation();
            team.JoinAssault(FIRST, STATION, STATION_POSITION, new Vector3(0f, 0f, 3000f), null, 0f, out _);
            TeamAssaultRole second = team.JoinAssault(SECOND, STATION, STATION_POSITION, new Vector3(3000f, 0f, 0f),
                null, 1f, out Vector3 bearing);
            TeamAssaultRole first = team.JoinAssault(FIRST, STATION, STATION_POSITION, new Vector3(0f, 0f, 3000f), null,
                2f, out _);

            Assert.That(first, Is.EqualTo(TeamAssaultRole.Lead));
            Assert.That(second, Is.EqualTo(TeamAssaultRole.Flank));
            Assert.That(Vector3.Distance(bearing, Vector3.forward), Is.LessThan(1e-3f), "The lead's bearing.");
        }

        [Test]
        public void AHumanSiegeLeadsAndEveryAiFlanksIt()
        {
            var team = new TeamAiCooperation();
            TeamAssaultRole role = team.JoinAssault(FIRST, STATION, STATION_POSITION, new Vector3(0f, 0f, 3000f),
                new Vector3(-2000f, 0f, 0f), 0f, out Vector3 bearing);

            Assert.That(role, Is.EqualTo(TeamAssaultRole.Flank));
            Assert.That(Vector3.Distance(bearing, Vector3.left), Is.LessThan(1e-3f));
            Assert.That(team.CanStartFinalLeg(STATION, 1f, false), Is.False,
                "The flank first reaches its staging point.");
            team.ReportStaged(FIRST, STATION, true);
            Assert.That(team.CanStartFinalLeg(STATION, 2f, false), Is.True);
        }

        // Battle 20261210_113402: 117 of 148 AssaultBase samples held at the staging point while the human already
        // fought at the station. A human lead in the fight starts the final leg at once; orders alone still stage.
        [Test]
        public void AHumanLeadInTheFightStartsTheFinalLegAtOnce()
        {
            var team = new TeamAiCooperation();
            team.JoinAssault(FIRST, STATION, STATION_POSITION, new Vector3(0f, 0f, 3000f), new Vector3(-2000f, 0f, 0f),
                0f, out _);

            Assert.That(team.CanStartFinalLeg(STATION, 1f, humanLeadInFight: true), Is.True, "Not staged, still goes in.");
        }

        [Test]
        public void AHumanSiegeKnownByOrdersOnlyStillWaitsForStagingOrTheTimeout()
        {
            var team = new TeamAiCooperation();
            team.JoinAssault(FIRST, STATION, STATION_POSITION, new Vector3(0f, 0f, 3000f), new Vector3(-2000f, 0f, 0f),
                0f, out _);

            Assert.That(team.CanStartFinalLeg(STATION, 1f, humanLeadInFight: false), Is.False);
            Assert.That(team.CanStartFinalLeg(STATION, TeamAiCooperation.ASSAULT_STAGE_TIMEOUT_SECONDS, false), Is.True);
        }

        [Test]
        public void AnAiLedTeamAssaultIgnoresTheHumanFightFact()
        {
            var team = new TeamAiCooperation();
            team.JoinAssault(FIRST, STATION, STATION_POSITION, Vector3.forward * 3000f, null, 0f, out _);
            team.JoinAssault(SECOND, STATION, STATION_POSITION, Vector3.right * 3000f, null, 0f, out _);

            Assert.That(team.CanStartFinalLeg(STATION, 1f, humanLeadInFight: true), Is.False,
                "An AI lead and flank still wait for staging.");
            team.ReportStaged(FIRST, STATION, true);
            team.ReportStaged(SECOND, STATION, true);
            Assert.That(team.CanStartFinalLeg(STATION, 2f, false), Is.True);
        }

        [Test]
        public void TheFinalLegWaitsForBothSidesOrTheTimeout()
        {
            var team = new TeamAiCooperation();
            team.JoinAssault(FIRST, STATION, STATION_POSITION, Vector3.forward * 3000f, null, 0f, out _);
            team.JoinAssault(SECOND, STATION, STATION_POSITION, Vector3.right * 3000f, null, 0f, out _);
            team.ReportStaged(FIRST, STATION, true);
            Assert.That(team.CanStartFinalLeg(STATION, 5f, false), Is.False);
            team.ReportStaged(SECOND, STATION, true);
            Assert.That(team.CanStartFinalLeg(STATION, 6f, false), Is.True);
            team.ReportStaged(SECOND, STATION, false);
            Assert.That(team.CanStartFinalLeg(STATION, 7f, false), Is.True, "Once started the final leg stays started.");

            var slow = new TeamAiCooperation();
            slow.JoinAssault(FIRST, STATION, STATION_POSITION, Vector3.forward * 3000f, null, 0f, out _);
            slow.JoinAssault(SECOND, STATION, STATION_POSITION, Vector3.right * 3000f, null, 0f, out _);
            for (float now = 0f; now < TeamAiCooperation.ASSAULT_STAGE_TIMEOUT_SECONDS; now += 5f)
            {
                slow.JoinAssault(FIRST, STATION, STATION_POSITION, Vector3.forward * 3000f, null, now, out _);
                slow.JoinAssault(SECOND, STATION, STATION_POSITION, Vector3.right * 3000f, null, now, out _);
            }
            Assert.That(slow.CanStartFinalLeg(STATION, TeamAiCooperation.ASSAULT_STAGE_TIMEOUT_SECONDS, false), Is.True);
        }

        // L6 (2026-11-30 battle): the AI assaulted alone from 1245 s; when the human siege began at 1341 s the old start
        // had used up the timeout and nobody staged.
        [Test]
        public void TheStagingClockStartsWhenTheAssaultBecomesATeamAssault()
        {
            var team = new TeamAiCooperation();
            team.JoinAssault(FIRST, STATION, STATION_POSITION, Vector3.forward * 3000f, null, 0f, out _);
            float later = TeamAiCooperation.ASSAULT_STAGE_TIMEOUT_SECONDS * 2f;
            team.JoinAssault(FIRST, STATION, STATION_POSITION, Vector3.forward * 3000f, Vector3.left * 2000f, later, out _);

            Assert.That(team.CanStartFinalLeg(STATION, later + 1f, false), Is.False);
            Assert.That(team.CanStartFinalLeg(STATION, later + TeamAiCooperation.ASSAULT_STAGE_TIMEOUT_SECONDS, false),
                Is.True);
        }

        [Test]
        public void ALeaderThatLeavesHandsTheLeadOn()
        {
            var team = new TeamAiCooperation();
            team.JoinAssault(FIRST, STATION, STATION_POSITION, Vector3.forward * 3000f, null, 0f, out _);
            team.JoinAssault(SECOND, STATION, STATION_POSITION, Vector3.right * 3000f, null, 0f, out _);
            team.LeaveAssault(FIRST);

            Assert.That(team.JoinAssault(SECOND, STATION, STATION_POSITION, Vector3.right * 3000f, null, 1f, out _),
                Is.EqualTo(TeamAssaultRole.None), "Alone again.");
        }
    }
}
