using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using NUnit.Framework;

namespace EmpireAtWar.Tests.Editor
{
    [Category("EnemyAi")]
    public sealed class EnemyZoneAssignmentTests
    {
        private const int RESERVE = EnemyZoneAllocator.RESERVE;

        [Test]
        public void RecallUnlessHeldUnderAttack_KeepsOnlyShipsSentToAHeldZoneUnderAttack()
        {
            var zones = new List<EnemyZoneObjective> { Zone("attacked", held: true, defenders: 1), Zone("open") };
            EnemyZoneAssignment assignment = Assignment(current: new[] { RESERVE, RESERVE, RESERVE },
                target: new[] { 0, 1, RESERVE });

            assignment.RecallUnlessHeldUnderAttack(zones);

            Assert.That(assignment.Target, Is.EqualTo(new[] { 0, RESERVE, RESERVE }));
        }

        [Test]
        public void HoldMoves_WithoutSiegeRaidNoShipChangesItsZone()
        {
            var zones = new List<EnemyZoneObjective> { Zone("empty"), Zone("kept") };
            EnemyZoneAssignment assignment = Assignment(current: new[] { RESERVE, 1 }, target: new[] { 0, 1 });

            assignment.HoldMoves(zones, siegeRaid: false);

            Assert.That(assignment.Target, Is.EqualTo(new[] { RESERVE, 1 }), "A ship already at its zone stays there.");
        }

        [Test]
        public void HoldMoves_SiegeRaidGoesOnlyToAZoneWithoutArmedHostilesAndWithFewShips()
        {
            int tooMany = EnemyZoneAssignment.SIEGE_RAID_MAX_SHIPS + 1;
            var zones = new List<EnemyZoneObjective> { Zone("empty"), Zone("defended", defenders: 1), Zone("crowded") };
            var current = new List<int> { RESERVE, RESERVE };
            var target = new List<int> { 0, 1 };
            for (int i = 0; i < tooMany; i++)
            {
                current.Add(RESERVE);
                target.Add(2);
            }
            EnemyZoneAssignment assignment = Assignment(current.ToArray(), target.ToArray());

            assignment.HoldMoves(zones, siegeRaid: true);

            Assert.That(assignment.Target[0], Is.EqualTo(0), "An empty zone takes a raid.");
            Assert.That(assignment.Target[1], Is.EqualTo(RESERVE), "A defended zone takes none.");
            int raiders = 0;
            for (int i = 2; i < assignment.Target.Count; i++)
            {
                if (assignment.Target[i] == 2)
                {
                    raiders++;
                }
            }
            Assert.That(raiders, Is.InRange(1, EnemyZoneAssignment.SIEGE_RAID_MAX_SHIPS),
                "A raid takes at most its ship limit.");
        }

        [Test]
        public void RecallAll_SendsEveryShipToTheReserve()
        {
            EnemyZoneAssignment assignment = Assignment(current: new[] { 0, RESERVE }, target: new[] { 0, 1 });

            assignment.RecallAll();

            Assert.That(assignment.Target, Is.All.EqualTo(RESERVE));
        }

        private static EnemyZoneAssignment Assignment(int[] current, int[] target)
        {
            var assignment = new EnemyZoneAssignment();
            assignment.Current.AddRange(current);
            assignment.Target.AddRange(target);
            return assignment;
        }

        private static EnemyZoneObjective Zone(string id, bool held = false, int defenders = 0)
        {
            var zone = new EnemyZoneObjective();
            zone.Reset(id, false, false, 500f, 30f, 0, null, isHeld: held);
            float[] rates = new float[ForceComposition.ClassSlots];
            for (int i = 0; i < rates.Length; i++)
            {
                rates[i] = 50f;
            }

            var profile = new UnitCombatProfile(ShipClass.Frigate, 1000f, 0f, rates, rates,
                new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>());
            for (int i = 0; i < defenders; i++)
            {
                zone.Defenders.AddNew(profile, false);
            }

            return zone;
        }
    }
}
