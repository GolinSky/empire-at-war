using System;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("EnemyAi")]
    public sealed class TeamAiCooperationTests
    {
        private static readonly PlayerId LOW = new PlayerId(1);
        private static readonly PlayerId HIGH = new PlayerId(3);
        private static readonly PlayerId FOCUS = new PlayerId(0);
        private static readonly PlayerId OTHER_FOCUS = new PlayerId(2);

        [Test]
        public void Reservation_AllyClaimBlocksUnheldObjective()
        {
            var cooperation = new TeamAiCooperation();
            cooperation.PublishReservations(HIGH, new[] { "zone:0" });

            Assert.That(cooperation.IsReservedByAlly(LOW, "zone:0"), Is.True);
            Assert.That(cooperation.IsReservedByAlly(LOW, "zone:1"), Is.False);
            Assert.That(cooperation.IsReservedByAlly(HIGH, "zone:0"), Is.False, "Own reservations never block self.");
        }

        [Test]
        public void Reservation_SimultaneousClaimResolvesToLowerPlayerOnly()
        {
            var cooperation = new TeamAiCooperation();
            cooperation.PublishReservations(LOW, new[] { "zone:0" });
            cooperation.AddReservations(HIGH, new[] { "zone:0" });

            Assert.That(cooperation.IsReservedByAlly(LOW, "zone:0"), Is.False);
            Assert.That(cooperation.IsReservedByAlly(HIGH, "zone:0"), Is.True);
        }

        [Test]
        public void Reservation_PublishReplacesAndRemovePlayerReleases()
        {
            var cooperation = new TeamAiCooperation();
            cooperation.PublishReservations(HIGH, new[] { "zone:0" });
            cooperation.PublishReservations(HIGH, new[] { "site:2" });

            Assert.That(cooperation.IsReservedByAlly(LOW, "zone:0"), Is.False);
            Assert.That(cooperation.IsReservedByAlly(LOW, "site:2"), Is.True);
            cooperation.RemovePlayer(HIGH);
            Assert.That(cooperation.IsReservedByAlly(LOW, "site:2"), Is.False);
        }

        [Test]
        public void Strike_AddsOnlyFreshAvailableAlliesWithSameFocus()
        {
            var cooperation = new TeamAiCooperation();
            cooperation.PublishStrike(HIGH, Force(1), FOCUS, Vector3.zero, true, 0f);
            cooperation.PublishStrike(new PlayerId(4), Force(1), OTHER_FOCUS, Vector3.zero, true, 0f);
            cooperation.PublishStrike(new PlayerId(5), Force(1), FOCUS, Vector3.zero, false, 0f);
            cooperation.PublishStrike(LOW, Force(1), FOCUS, Vector3.zero, true, 0f);

            ForceComposition combined = Force(1);
            cooperation.AddAlliedStrikeStrength(combined, LOW, FOCUS, Vector3.zero, 1f);
            Assert.That(combined.UnitCount, Is.EqualTo(2), "Only the available ally on the same focus joins; self is not added twice.");

            ForceComposition stale = Force(1);
            cooperation.AddAlliedStrikeStrength(stale, LOW, FOCUS, Vector3.zero, TeamAiCooperation.STALE_SECONDS + 1f);
            Assert.That(stale.UnitCount, Is.EqualTo(1), "Stale published forces are ignored.");
        }

        // P2 (audit C6): an ally's force counted everywhere, however far away it stood.
        [Test]
        public void Strike_AllyCountsOnlyWhereItArrivesWithinTheReachWindow()
        {
            const float SPEED = 30f;
            float reach = SPEED * EnemyFleetRating.REACH_WINDOW_SECONDS;
            var cooperation = new TeamAiCooperation();
            cooperation.PublishStrike(HIGH, Force(1), FOCUS, Vector3.zero, true, 0f, SPEED);

            ForceComposition near = Force(1);
            cooperation.AddAlliedStrikeStrength(near, LOW, FOCUS, Vector3.right * (reach * 0.5f), 1f);
            ForceComposition far = Force(1);
            cooperation.AddAlliedStrikeStrength(far, LOW, FOCUS, Vector3.right * (reach * 3f), 1f);
            ForceComposition farArmada = Force(1);
            cooperation.AddAvailableAlliedStrength(farArmada, LOW, Vector3.right * (reach * 3f), 1f);

            Assert.That(near.UnitCount, Is.EqualTo(2));
            Assert.That(far.UnitCount, Is.EqualTo(1), "A force that cannot arrive in time is no help there.");
            Assert.That(farArmada.UnitCount, Is.EqualTo(1));
        }

        private const float MIN_ADVANTAGE = 0.8f;

        [Test]
        public void Defense_EveryAvailableAllyAnswersAndTheRequesterDoesNot()
        {
            var cooperation = new TeamAiCooperation();
            var requester = new PlayerId(0);
            cooperation.PublishStrike(requester, Force(1), FOCUS, Vector3.zero, false, 0f);
            cooperation.PublishStrike(LOW, Force(1), FOCUS, new Vector3(500f, 0f, 0f), true, 0f);
            cooperation.PublishStrike(HIGH, Force(1), FOCUS, new Vector3(100f, 0f, 0f), true, 0f);
            cooperation.RequestDefense(requester, Vector3.zero, 0f);

            Assert.That(cooperation.TryGetDefenseAssignment(HIGH, 1f, MIN_ADVANTAGE, out PlayerId answered,
                out Vector3 station), Is.True);
            Assert.That(answered, Is.EqualTo(requester));
            Assert.That(station, Is.EqualTo(Vector3.zero));
            Assert.That(cooperation.TryGetDefenseAssignment(LOW, 1f, MIN_ADVANTAGE, out _, out _), Is.True,
                "Not only the nearest ally answers.");
            Assert.That(cooperation.TryGetDefenseAssignment(requester, 1f, MIN_ADVANTAGE, out _, out _), Is.False);
            Assert.That(cooperation.HasDefenseRequest(1f), Is.True);

            cooperation.ClearDefense(requester);
            Assert.That(cooperation.TryGetDefenseAssignment(HIGH, 1f, MIN_ADVANTAGE, out _, out _), Is.False);
            Assert.That(cooperation.HasDefenseRequest(1f), Is.False);
        }

        [Test]
        public void Defense_StaleRequestOrUnavailableResponderIsIgnored()
        {
            var cooperation = new TeamAiCooperation();
            var requester = new PlayerId(0);
            cooperation.PublishStrike(HIGH, Force(1), FOCUS, Vector3.zero, true, 0f);
            cooperation.RequestDefense(requester, Vector3.zero, 0f);
            Assert.That(cooperation.TryGetDefenseAssignment(HIGH, TeamAiCooperation.STALE_SECONDS + 1f, MIN_ADVANTAGE,
                out _, out _), Is.False);
            Assert.That(cooperation.HasDefenseRequest(TeamAiCooperation.STALE_SECONDS + 1f), Is.False);

            cooperation.RequestDefense(requester, Vector3.zero, 20f);
            cooperation.PublishStrike(HIGH, Force(1), FOCUS, Vector3.zero, false, 20f);
            Assert.That(cooperation.TryGetDefenseAssignment(HIGH, 20f, MIN_ADVANTAGE, out _, out _), Is.False);
        }

        [Test]
        public void Defense_AnsweredOnlyWhenTheAlliesTogetherWithTheStationBeatTheAttackers()
        {
            var cooperation = new TeamAiCooperation();
            var requester = new PlayerId(0);
            cooperation.PublishStrike(LOW, Force(1), FOCUS, Vector3.zero, true, 0f);
            cooperation.PublishStrike(HIGH, Force(1), FOCUS, Vector3.zero, true, 0f);
            cooperation.RequestDefense(requester, Vector3.zero, 0f, attackers: Force(3), defenders: Force(1));

            Assert.That(cooperation.TryGetDefenseAssignment(LOW, 1f, MIN_ADVANTAGE, out _, out _), Is.True,
                "Two weak fleets and the station together beat the attackers: both go.");
            Assert.That(cooperation.TryGetDefenseAssignment(HIGH, 1f, MIN_ADVANTAGE, out _, out _), Is.True);

            cooperation.PublishStrike(HIGH, Force(1), FOCUS, Vector3.zero, false, 1f);
            Assert.That(cooperation.TryGetDefenseAssignment(LOW, 1f, MIN_ADVANTAGE, out _, out _), Is.False,
                "Alone the remaining fleet would lose: it does not go.");
        }

        // 2026-11-29 F3: an answer already under way holds until the request ends, even when the odds turn.
        [Test]
        public void Defense_AnAnswerUnderWayHoldsWhileTheRequestIsFresh()
        {
            var cooperation = new TeamAiCooperation();
            var requester = new PlayerId(0);
            cooperation.PublishStrike(LOW, Force(1), FOCUS, Vector3.zero, true, 0f);
            cooperation.RequestDefense(requester, Vector3.zero, 0f, attackers: Force(6), defenders: Force(1));

            Assert.That(cooperation.TryGetDefenseAssignment(LOW, 1f, MIN_ADVANTAGE, out _, out _), Is.False,
                "A lost cause is not taken up.");
            Assert.That(cooperation.TryGetDefenseAssignment(LOW, 1f, MIN_ADVANTAGE, out PlayerId answered, out _,
                answering: requester), Is.True, "An answer under way is not dropped.");
            Assert.That(answered, Is.EqualTo(requester));

            cooperation.ClearDefense(requester);
            Assert.That(cooperation.TryGetDefenseAssignment(LOW, 1f, MIN_ADVANTAGE, out _, out _,
                answering: requester), Is.False, "The answer ends with the request.");
            cooperation.RequestDefense(requester, Vector3.zero, 2f);
            cooperation.PublishStrike(LOW, Force(1), FOCUS, Vector3.zero, false, 2f);
            Assert.That(cooperation.TryGetDefenseAssignment(LOW, 2f, MIN_ADVANTAGE, out _, out _,
                answering: requester), Is.False, "Own station pressure ends it.");
        }

        // User 2026-12-04: a lost cause and a responder pressed at home still get a last-resort answer.
        [Test]
        public void Defense_LastResortAnswersALostCauseAndAPressedResponder()
        {
            var cooperation = new TeamAiCooperation();
            var requester = new PlayerId(0);
            cooperation.PublishStrike(LOW, Force(1), FOCUS, Vector3.zero, false, 0f);
            cooperation.RequestDefense(requester, Vector3.right, 0f, attackers: Force(6), defenders: Force(1));

            Assert.That(cooperation.TryGetDefenseAssignment(LOW, 1f, MIN_ADVANTAGE, out _, out _), Is.False);
            Assert.That(cooperation.TryGetLastResortDefense(LOW, 1f, out PlayerId answered, out Vector3 station), Is.True);
            Assert.That(answered, Is.EqualTo(requester));
            Assert.That(station, Is.EqualTo(Vector3.right));
            Assert.That(cooperation.TryGetLastResortDefense(requester, 1f, out _, out _), Is.False,
                "The requester does not answer itself.");
            Assert.That(cooperation.TryGetLastResortDefense(HIGH, 1f, out _, out _), Is.False,
                "A player with no main force has nothing to send.");
            Assert.That(cooperation.TryGetLastResortDefense(LOW, TeamAiCooperation.STALE_SECONDS + 1f, out _, out _),
                Is.False, "A stale request is not answered.");
        }

        [Test]
        public void Defense_ThreatAtTheAlliedStationIsComparedWithTheRespondersOwnFight()
        {
            var cooperation = new TeamAiCooperation();
            var requester = new PlayerId(0);
            var unseen = new PlayerId(4);
            cooperation.RequestDefense(requester, Vector3.zero, 0f, attackers: Force(3));
            cooperation.RequestDefense(unseen, Vector3.zero, 0f);

            Assert.That(cooperation.IsDefenseThreatAtLeast(requester, Force(1), 0f), Is.True,
                "The allied station faces the larger force: the responder leaves its own fight.");
            Assert.That(cooperation.IsDefenseThreatAtLeast(requester, Force(6), 0f), Is.False,
                "The responder's own fight is the larger one: it stays.");
            Assert.That(cooperation.IsDefenseThreatAtLeast(requester, new ForceComposition(), 0f), Is.True);
            Assert.That(cooperation.IsDefenseThreatAtLeast(unseen, Force(6), 0f), Is.True,
                "Unknown attackers count as the larger threat.");
            Assert.That(cooperation.IsDefenseThreatAtLeast(LOW, Force(1), 0f), Is.False, "No request, no threat.");
        }

        [Test]
        public void ArmadaStrength_AddsEveryAvailableAllyWhateverItsFocus()
        {
            var cooperation = new TeamAiCooperation();
            cooperation.PublishStrike(HIGH, Force(1), FOCUS, Vector3.zero, true, 0f);
            cooperation.PublishStrike(new PlayerId(4), Force(1), OTHER_FOCUS, Vector3.zero, true, 0f);
            cooperation.PublishStrike(new PlayerId(5), Force(1), FOCUS, Vector3.zero, false, 0f);
            cooperation.PublishStrike(LOW, Force(1), FOCUS, Vector3.zero, true, 0f);

            ForceComposition combined = Force(1);
            cooperation.AddAvailableAlliedStrength(combined, LOW, Vector3.zero, 1f);

            Assert.That(combined.UnitCount, Is.EqualTo(3), "Both available allies join; the unavailable one and self do not.");
        }

        // W47 AllyCombined: an idle ally's main force gathers at the staging point, then hits the zone once the requester
        // commits; the requester never answers itself.
        [Test]
        public void ZoneStrike_IdleAllyGoesToTheStagingPointThenTheZone()
        {
            var cooperation = new TeamAiCooperation();
            Vector3 center = Vector3.right * 3000f;
            Vector3 staging = Vector3.right * 2500f;
            cooperation.PublishStrike(HIGH, Force(2), FOCUS, Vector3.zero, true, 0f);
            cooperation.PublishStrike(LOW, Force(1), FOCUS, Vector3.zero, true, 0f);
            cooperation.RequestZoneStrike(LOW, "zone:1", center, staging, Force(3), committed: false, now: 0f);

            Assert.That(cooperation.TryGetZoneStrikeAssignment(HIGH, 1f, out PlayerId requester, out Vector3 point), Is.True);
            Assert.That(requester, Is.EqualTo(LOW));
            Assert.That(point, Is.EqualTo(staging));
            Assert.That(cooperation.TryGetZoneStrikeAssignment(LOW, 1f, out _, out _), Is.False,
                "The requester does not answer its own request.");

            cooperation.RequestZoneStrike(LOW, "zone:1", center, staging, Force(3), committed: true, now: 2f);
            cooperation.TryGetZoneStrikeAssignment(HIGH, 2f, out _, out point);
            Assert.That(point, Is.EqualTo(center), "Both attack together once the requester commits.");
        }

        [Test]
        public void ZoneStrike_AllyUnderStationPressureIgnoresIt()
        {
            var cooperation = new TeamAiCooperation();
            // The main force of a player under station pressure is published as unavailable.
            cooperation.PublishStrike(HIGH, Force(2), FOCUS, Vector3.zero, false, 0f);
            cooperation.RequestZoneStrike(LOW, "zone:1", Vector3.zero, Vector3.one, Force(1), false, 0f);

            Assert.That(cooperation.TryGetZoneStrikeAssignment(HIGH, 1f, out _, out _), Is.False);
        }

        [Test]
        public void ZoneStrike_ExpiresIsClearedAndAnsweredOneAtATime()
        {
            var cooperation = new TeamAiCooperation();
            var third = new PlayerId(4);
            cooperation.RequestZoneStrike(LOW, "zone:1", Vector3.zero, Vector3.one, Force(1), false, 0f);
            cooperation.RequestZoneStrike(third, "zone:2", Vector3.zero, Vector3.forward, Force(1), false, 5f);
            float late = TeamAiCooperation.ZONE_STRIKE_SECONDS - 1f;
            cooperation.PublishStrike(HIGH, Force(2), FOCUS, Vector3.zero, true, late);

            // Repeating the request for the same zone does not extend it.
            cooperation.RequestZoneStrike(LOW, "zone:1", Vector3.zero, Vector3.one, Force(1), false, late);
            Assert.That(cooperation.TryGetZoneStrikeAssignment(HIGH, late, out PlayerId requester, out _), Is.True);
            Assert.That(requester, Is.EqualTo(LOW), "The oldest request is answered, and only one.");

            float expired = TeamAiCooperation.ZONE_STRIKE_SECONDS + 1f;
            cooperation.PublishStrike(HIGH, Force(2), FOCUS, Vector3.zero, true, expired);
            Assert.That(cooperation.TryGetZoneStrikeAssignment(HIGH, expired, out requester, out _), Is.True);
            Assert.That(requester, Is.EqualTo(third), "An expired request ends; the next one is answered.");

            cooperation.ClearZoneStrike(third);
            Assert.That(cooperation.TryGetZoneStrikeAssignment(HIGH, expired, out _, out _), Is.False,
                "A request for an owned or abandoned zone is cleared.");
        }

        // P2 2026-12-05: an AI that does not see the human siege reset the lead, final leg and staging clock every cycle.
        [Test]
        public void Assault_HumanSiegeStaysTheLeadWhileAnyFreshAllyReportsIt()
        {
            var cooperation = new TeamAiCooperation();
            const long STATION = 7L;
            var human = new Vector3(0f, 0f, 1000f);
            float now = 0f;
            for (; now < TeamAiCooperation.ASSAULT_STAGE_TIMEOUT_SECONDS; now += 1f)
            {
                Assert.That(cooperation.JoinAssault(LOW, STATION, Vector3.zero, Vector3.right * 1000f, human, now, out _),
                    Is.EqualTo(TeamAssaultRole.Flank));
                Assert.That(cooperation.JoinAssault(HIGH, STATION, Vector3.zero, Vector3.left * 1000f, null, now + 0.5f,
                    out Vector3 bearing), Is.EqualTo(TeamAssaultRole.Flank), "An ally that does not see the siege flanks it too.");
                Assert.That(bearing, Is.EqualTo(Vector3.forward), "The bearing stays on the human lead.");
            }

            Assert.That(cooperation.CanStartFinalLeg(STATION, now, false), Is.True,
                "The staging clock runs from the start of the team assault; the ally without the siege did not restart it.");

            float reportedAt = now - 1f;
            Assert.That(cooperation.JoinAssault(LOW, STATION, Vector3.zero, Vector3.right * 1000f, null, reportedAt + 5f, out _),
                Is.EqualTo(TeamAssaultRole.Flank), "The siege report holds for STALE_SECONDS.");
            float lapsed = reportedAt + TeamAiCooperation.STALE_SECONDS + 1f;
            cooperation.JoinAssault(HIGH, STATION, Vector3.zero, Vector3.left * 1000f, null, reportedAt + 6f, out _);
            Assert.That(cooperation.JoinAssault(LOW, STATION, Vector3.zero, Vector3.right * 1000f, null, lapsed, out _),
                Is.EqualTo(TeamAssaultRole.Lead), "Once no fresh report remains, the AIs lead the assault themselves.");
        }

        [Test]
        public void Defense_AStaleRequestIsNoThreat()
        {
            var cooperation = new TeamAiCooperation();
            var requester = new PlayerId(0);
            cooperation.RequestDefense(requester, Vector3.zero, 0f, attackers: Force(3));

            Assert.That(cooperation.IsDefenseThreatAtLeast(requester, Force(1), TeamAiCooperation.STALE_SECONDS), Is.True);
            Assert.That(cooperation.IsDefenseThreatAtLeast(requester, Force(1), TeamAiCooperation.STALE_SECONDS + 1f),
                Is.False, "A lapsed request no longer pulls a responder out of its own fight.");
        }

        // P2: two requests → the station whose attackers most outmatch its defenders first; a tie → lower player index.
        [Test]
        public void Defense_TheMostUrgentRequestIsAnsweredFirst()
        {
            var cooperation = new TeamAiCooperation();
            var calm = new PlayerId(0);
            var overrun = new PlayerId(4);
            cooperation.PublishStrike(LOW, Force(4), FOCUS, Vector3.zero, true, 0f);
            cooperation.PublishStrike(HIGH, Force(4), FOCUS, Vector3.zero, true, 0f);
            cooperation.RequestDefense(calm, Vector3.zero, 0f, attackers: Force(1), defenders: Force(3));
            cooperation.RequestDefense(overrun, Vector3.right, 0f, attackers: Force(3));

            Assert.That(cooperation.TryGetDefenseAssignment(LOW, 1f, MIN_ADVANTAGE, out PlayerId answered, out Vector3 station),
                Is.True);
            Assert.That(answered, Is.EqualTo(overrun), "The station without defenders is answered first.");
            Assert.That(station, Is.EqualTo(Vector3.right));
            Assert.That(cooperation.TryGetLastResortDefense(LOW, 1f, out answered, out _), Is.True);
            Assert.That(answered, Is.EqualTo(overrun), "The last resort picks the most urgent request too.");

            var tied = new TeamAiCooperation();
            var later = new PlayerId(4);
            var lower = new PlayerId(2);
            tied.PublishStrike(LOW, Force(4), FOCUS, Vector3.zero, true, 0f);
            tied.RequestDefense(later, Vector3.right, 0f, attackers: Force(2));
            tied.RequestDefense(lower, Vector3.left, 0f, attackers: Force(2));

            Assert.That(tied.TryGetDefenseAssignment(LOW, 1f, MIN_ADVANTAGE, out answered, out _), Is.True);
            Assert.That(answered, Is.EqualTo(lower), "Equal urgency → the lower player index.");
            Assert.That(tied.TryGetLastResortDefense(LOW, 1f, out answered, out _), Is.True);
            Assert.That(answered, Is.EqualTo(lower));
        }

        [Test]
        public void PictureRegistry_SimulationResetDropsEveryTeamPicture()
        {
            PlayerRoster roster = TestPlayers.CreateTeamGame();
            PlayerSlot enemy = roster.Get(TestPlayers.Enemy);
            var registry = new TeamAiPictureRegistry(new TeamIntelRegistry(), roster, null, null, null);
            TeamAiPicture before = registry.GetOrCreate(enemy);
            before.Cooperation.RequestDefense(enemy.Id, Vector3.zero, 0f);

            var resettable = (object)registry as IBattleResettable;
            Assert.That(resettable, Is.Not.Null, "The simulation reset reaches the registry.");
            resettable.ResetForSimulation();

            Assert.That(registry.TryGet(enemy.Team, out _), Is.False);
            TeamAiPicture after = registry.GetOrCreate(enemy);
            Assert.That(after, Is.Not.SameAs(before));
            Assert.That(after.Cooperation.HasDefenseRequest(0f), Is.False, "No request survives into the next simulation.");
        }

        private static ForceComposition Force(int units)
        {
            var damage = new float[ForceComposition.ClassSlots];
            damage[(int)ShipClass.Capital] = 10f;
            var profile = new UnitCombatProfile(ShipClass.Capital, 100f, 0f, damage, damage, damage,
                Array.Empty<UnitCombatProfile>());
            var force = new ForceComposition();
            for (int i = 0; i < units; i++)
            {
                force.Add(profile, 100f, 0f, 1f);
            }

            return force;
        }
    }
}
