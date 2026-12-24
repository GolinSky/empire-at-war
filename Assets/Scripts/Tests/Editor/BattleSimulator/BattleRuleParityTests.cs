using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Editor.BattleSimulator;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>Battle rules outside the health models that the simulator has to follow on its own.</summary>
    [Category("Simulation")]
    public sealed class BattleRuleParityTests
    {
        private const float BLAST_DAMAGE = 50f;
        private const float BLAST_RADIUS = 45f;

        private DamageMatrixData _matrix;

        [SetUp]
        public void SetUp()
        {
            _matrix = ScriptableObject.CreateInstance<DamageMatrixData>();
            JsonUtility.FromJsonOverwrite(@"{""damageTypes"":[
                {""damageType"":2,""damage"":{""capital"":1,""fighter"":1},""accuracy"":{""capital"":1,""fighter"":1},""vsShield"":1}],
                ""factionDamageScales"":[{""faction"":2,""damageType"":2,""multiplier"":0.5}]}", _matrix);
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_matrix);

        [TestCase(TestFactions.REBELLION, 5f)]
        [TestCase(TestFactions.EMPIRE, 10f)]
        public void FactionDamageScale_AppliesToTheShootersFaction(FactionType faction, float expectedDamage)
        {
            SimUnitDefinition shooter = BattleSimulationTests.Unit("A", 100, 10);
            shooter.Faction = faction;

            BattleResult result = Run(Setup(0f), shooter, BattleSimulationTests.Unit("B", 100, 0));

            Assert.That(result.Units[1].HullDamage, Is.EqualTo(expectedDamage));
        }

        [Test]
        public void AttackRunMount_FiresAtShipsOnly()
        {
            SimUnitDefinition bomber = Bomber(reload: 1f);

            Assert.That(Run(Setup(0f), bomber, Fighter("B")).Units[0].Shots, Is.Zero);
            Assert.That(Run(Setup(0f), bomber, BattleSimulationTests.Unit("B", 1000, 0)).Units[0].Shots, Is.EqualTo(1));
        }

        [Test]
        public void AttackRunMount_FiresOncePerRunWhenItReloadsFaster()
        {
            SimUnitDefinition bomber = Bomber(reload: 1f);
            float run = bomber.AttackRuns.GetSeconds(0f);
            Assert.That(run, Is.GreaterThan(1f));

            BattleResult result = Run(Setup(run * 1.5f), bomber, BattleSimulationTests.Unit("B", 1000, 0));

            Assert.That(result.Units[0].Shots, Is.EqualTo(2));
        }

        [Test]
        public void AttackRunMount_KeepsAReloadLongerThanTheRun()
        {
            float run = Bomber(reload: 1f).AttackRuns.GetSeconds(0f);

            BattleResult result = Run(Setup(run * 3f), Bomber(reload: run * 2f), BattleSimulationTests.Unit("B", 1000, 0));

            Assert.That(result.Units[0].Shots, Is.EqualTo(2));
        }

        [Test]
        public void AttackRuns_TakeLongerAroundABiggerTarget()
        {
            SimAttackRuns runs = Bomber(reload: 1f).AttackRuns;

            Assert.That(runs.GetSeconds(80f), Is.GreaterThan(runs.GetSeconds(10f)));
        }

        [Test]
        public void PreferredTarget_ComesBeforeAWeakerOtherTarget()
        {
            SimUnitDefinition shooter = BattleSimulationTests.Unit("A", 100, 0);
            shooter.Mounts.Add(new SimMountDefinition { Profile = Profile(family: TestWeaponFamilies.LASER, preferred: TargetPreference.Strikecraft) });

            BattleResult result = Run(Setup(0f), shooter, BattleSimulationTests.Unit("B", 5, 0), Fighter("C"));

            Assert.That(result.Units[1].HullDamage, Is.Zero);
            Assert.That(result.Units[2].HullDamage, Is.EqualTo(10f));
        }

        [Test]
        public void FightWithStrikecraft_IsNeverFartherThanTheWeaponReaches()
        {
            BattleSetup setup = Setup(1.5f);
            setup.Distance = 1000f;
            SimUnitDefinition shooter = BattleSimulationTests.Unit("A", 100, 0);
            // Range 10 at speed 10: the shot lands after one second instead of a hundred.
            shooter.Mounts.Add(new SimMountDefinition { Profile = Profile(family: TestWeaponFamilies.LASER, reload: 30f) });

            Assert.That(Run(setup, shooter, Fighter("B")).Units[1].HullDamage, Is.EqualTo(10f));
            Assert.That(Run(setup, shooter, BattleSimulationTests.Unit("B", 100, 0)).Units[1].HullDamage, Is.Zero,
                "Ships hold the setup distance.");
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void StaggeredOpening_FiresEveryLoadedWeaponWithinTheOpeningSpread(int seed)
        {
            BattleSetup setup = Setup(WeaponComponent.OPENING_SPREAD + 0.05f);
            setup.AlphaStrike = false;
            setup.Seed = seed;
            SimUnitDefinition shooter = BattleSimulationTests.Unit("A", 100, 0);
            shooter.Mounts.Add(new SimMountDefinition { Profile = Profile(reload: 100f) });

            Assert.That(Run(setup, shooter, BattleSimulationTests.Unit("B", 100, 0)).Units[0].Shots, Is.EqualTo(1));
        }

        [TestCase(0.9f, 1)]
        [TestCase(1f, 2)]
        [TestCase(3.9f, 2)]
        [TestCase(4f, 3)]
        [TestCase(5f, 4)]
        public void PairedMounts_FollowerFiresRightAfterTheLeader(float timeLimit, int expectedShots)
        {
            BattleResult result = Run(Setup(timeLimit), Pair(reload: 4f), BattleSimulationTests.Unit("B", 1000, 0));

            Assert.That(result.Units[0].Shots, Is.EqualTo(expectedShots));
        }

        [Test]
        public void PairedMounts_FollowerTakesAnotherTargetWhenTheLeaderKilledTheFirst()
        {
            BattleResult result = Run(Setup(1f), Pair(reload: 4f), BattleSimulationTests.Unit("B", 10, 0),
                BattleSimulationTests.Unit("C", 100, 0));

            Assert.That(result.Units[1].DestroyedAt, Is.Zero);
            Assert.That(result.Units[2].HullDamage, Is.EqualTo(10f));
        }

        [Test]
        public void PairedMounts_DestroyedPartnerFreesTheOther()
        {
            SimUnitDefinition pair = Pair(reload: 4f);
            var unit = new SimUnit(pair, new BattleFleetEntry { UnitId = pair.Id }, 0, 0, _matrix, new System.Random(1), true);
            SimMount leader = unit.Mounts[0];
            SimMount follower = unit.Mounts[1];
            Assert.That(leader.CanStartSalvo(0), Is.True);
            Assert.That(follower.CanStartSalvo(0), Is.False);

            leader.HardPoint.ApplyDamage(leader.HardPoint.Health);

            Assert.That(follower.CanStartSalvo(0), Is.True);
        }

        [Test]
        public void Blast_HitsTheTargetsNeighborsInTheRowButNotTheTargetOrSquadrons()
        {
            SimUnitDefinition shooter = BattleSimulationTests.Unit("A", 100, 0);
            shooter.Mounts.Add(new SimMountDefinition { Profile = Profile(blast: true) });

            BattleResult result = Run(Setup(0f), shooter, Ship("B", 100), Ship("C", 200), Ship("D", 300), Fighter("E"));

            Assert.That(result.Units[1].HullDamage, Is.EqualTo(10f), "target");
            Assert.That(result.Units[2].HullDamage, Is.EqualTo(BLAST_DAMAGE), "neighbor");
            Assert.That(result.Units[3].HullDamage, Is.Zero, "out of the blast radius");
            Assert.That(result.Units[4].HullDamage, Is.Zero, "squadron");
        }

        private static SimUnitDefinition Ship(string id, float hull)
        {
            SimUnitDefinition ship = BattleSimulationTests.Unit(id, hull, 0);
            ship.NavigationRadius = 20f;
            return ship;
        }

        private static SimUnitDefinition Fighter(string id)
        {
            SimUnitDefinition fighter = BattleSimulationTests.Unit(id, 100, 0);
            fighter.IsSquadron = true;
            fighter.MemberHull = 100f;
            fighter.ShipClass = ShipClass.Fighter;
            return fighter;
        }

        private static SimUnitDefinition Bomber(float reload)
        {
            SimUnitDefinition bomber = BattleSimulationTests.Unit("A", 100, 0);
            bomber.Mounts.Add(new SimMountDefinition { OncePerAttackRun = true,
                Profile = Profile(family: TestWeaponFamilies.FIGHTER_TORPEDO, reload: reload) });
            SquadronData flight = ScriptableObject.CreateInstance<SquadronData>();
            bomber.AttackRuns = new SimAttackRuns(flight);
            Object.DestroyImmediate(flight);
            return bomber;
        }

        private static SimUnitDefinition Pair(float reload)
        {
            SimUnitDefinition unit = BattleSimulationTests.Unit("A", 100, 0);
            unit.HardPoints.Add(new SimHardPointDefinition { Name = "Follower", Type = HardPointType.Weapon });
            var follower = new SimMountDefinition { HardPointId = 1, Profile = Profile(reload: reload) };
            unit.Mounts.Add(new SimMountDefinition { HardPointId = 0, Profile = Profile(reload: reload), SalvoFollower = follower });
            unit.Mounts.Add(follower);
            return unit;
        }

        private static WeaponProfile Profile(WeaponFamily family = TestWeaponFamilies.TURBOLASER, float reload = 1f,
            TargetPreference preferred = TargetPreference.Any, bool blast = false) =>
            new WeaponProfile(TestWeapons.TURBOLASER, "Test", family, TestDamageTypes.TURBOLASER, 10f, 1, 0f, reload, 10f, false, false,
                null, 10f, Color.white, Vector3.one, false, false, default, default, 0f, preferred,
                blastDamage: blast ? BLAST_DAMAGE : 0f, blastRadius: BLAST_RADIUS,
                traits: TestWeaponFamilies.GetTraits(family));

        private static BattleSetup Setup(float timeLimit) =>
            // The time limit must be positive; one step completes after the shots of time zero landed.
            new BattleSetup { AlphaStrike = true, Distance = 0f, TimeLimit = Mathf.Max(timeLimit, 0.01f) };

        private BattleResult Run(BattleSetup setup, SimUnitDefinition shooter, params SimUnitDefinition[] targets)
        {
            setup.SideA = new List<BattleFleetEntry> { new BattleFleetEntry { UnitId = shooter.Id } };
            setup.SideB = targets.Select(target => new BattleFleetEntry { UnitId = target.Id }).ToList();
            var definitions = targets.Append(shooter).ToDictionary(unit => unit.Id);
            var simulation = new BattleSimulation(setup, definitions, _matrix, setup.Seed);
            while (!simulation.IsComplete) simulation.Step();
            return simulation.Result;
        }
    }
}
