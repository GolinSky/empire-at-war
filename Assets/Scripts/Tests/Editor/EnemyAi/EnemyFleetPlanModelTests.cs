using System.Linq;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using NUnit.Framework;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>
    /// The fleet plan on hand-built jobs and templates: fill order, grade step-down, last-resort dual counting, waves,
    /// tiers and the super-heavy rule. Prices and counts are the test's own, not shipped data.
    /// </summary>
    [Category("EnemyAi")]
    public sealed class EnemyFleetPlanModelTests
    {
        private const int ROOM = 1000;

        private static readonly UnitTypeId Arquitens = UnitTypeId.Ship(ShipType.Arquitens);
        private static readonly UnitTypeId Pelta = UnitTypeId.Ship(ShipType.Pelta);
        private static readonly UnitTypeId Victory = UnitTypeId.Ship(ShipType.Victory);
        private static readonly UnitTypeId Carrack = UnitTypeId.Ship(ShipType.Carrack);
        private static readonly UnitTypeId Mandator = UnitTypeId.Ship(ShipType.Mandator);
        private static readonly UnitTypeId YWing = UnitTypeId.Squadron(EmpireAtWar.Battle.Entities.SquadronType.YWing);

        private static float[] NeutralWeights() =>
            Enumerable.Repeat(1f, EnemyFleetPlanModel.JobCount).ToArray();

        private static TestFleetUnits Units() => new TestFleetUnits()
            .Unit(Pelta, 1800f, 3, 2)
            .Unit(Arquitens, 3500f, 4, 3)
            .Unit(Victory, 4200f, 5, 4)
            .Unit(Carrack, 1600f, 4, 2)
            .Unit(Mandator, 40000f, 35, 5)
            .Unit(YWing, 550f, 1, 2);

        private static bool Select(EnemyFleetPlanModel plan, TestFleetUnits units, out FleetPlanPick pick,
            float spend = float.PositiveInfinity, int free = ROOM, int largestOwn = 0, float[] weights = null,
            float reach = 0f, bool waitForRoom = true) =>
            plan.TrySelect(units, spend, reach, free, largestOwn, weights ?? NeutralWeights(), true, true, waitForRoom,
                out pick);

        [Test]
        public void LargestDeficitShare_IsFilledFirst()
        {
            var jobs = new TestFleetJobs()
                .Add(FleetJob.Line, FleetJobGrade.Cheap, Pelta)
                .Add(FleetJob.Screen, FleetJobGrade.Quality, Carrack)
                .Count(FleetBudgetTier.Poor, FleetJob.Line, 2)
                .Count(FleetBudgetTier.Poor, FleetJob.Screen, 1);
            TestFleetUnits units = Units().Own(Pelta, 1);
            var plan = new EnemyFleetPlanModel(jobs);

            plan.Evaluate(0f, 0f, units);

            Assert.That(Select(plan, units, out FleetPlanPick pick), Is.True);
            Assert.That(pick.Job, Is.EqualTo(FleetJob.Screen), "Line is half full, Screen empty.");
            Assert.That(pick.Unit, Is.EqualTo(Carrack));
        }

        [TestCase(2, 100000f, ShipType.Pelta)]
        [TestCase(3, 2000f, ShipType.Pelta)]
        [TestCase(3, 5000f, ShipType.Arquitens)]
        public void Grade_StepsDownByLevelAndMoney(int level, float spend, ShipType expected)
        {
            var jobs = new TestFleetJobs()
                .Add(FleetJob.Line, FleetJobGrade.Quality, Arquitens)
                .Add(FleetJob.Line, FleetJobGrade.Cheap, Pelta)
                .Count(FleetBudgetTier.Poor, FleetJob.Line, 1);
            TestFleetUnits units = Units();
            units.Level = level;
            var plan = new EnemyFleetPlanModel(jobs);

            plan.Evaluate(0f, 0f, units);

            Assert.That(Select(plan, units, out FleetPlanPick pick, spend), Is.True);
            Assert.That(pick.Unit, Is.EqualTo(UnitTypeId.Ship(expected)));
        }

        [Test]
        public void LastResortUnit_CountsForItsOwnJobAndTheCoveredJob_InAPoorFleet()
        {
            var jobs = new TestFleetJobs()
                .Add(FleetJob.Line, FleetJobGrade.Quality, Arquitens)
                .Add(FleetJob.Artillery, FleetJobGrade.Quality, Victory)
                .Add(FleetJob.Artillery, FleetJobGrade.LastResort, Arquitens)
                .Count(FleetBudgetTier.Poor, FleetJob.Line, 1)
                .Count(FleetBudgetTier.Poor, FleetJob.Artillery, 1);
            TestFleetUnits units = Units().Own(Arquitens, 1);
            var plan = new EnemyFleetPlanModel(jobs);

            plan.Evaluate(0f, 0f, units);

            Assert.That(plan.Tier, Is.EqualTo(FleetBudgetTier.Poor));
            Assert.That(plan.GetFilled(FleetJob.Line), Is.EqualTo(1));
            Assert.That(plan.GetFilled(FleetJob.Artillery), Is.EqualTo(1));
            Assert.That(plan.Wave, Is.EqualTo(2), "One ship completed both jobs of the wave.");
        }

        // D6: a richer fleet uses last-resort units only while the job has no unlocked entry of its own.
        [TestCase(4, ShipType.Victory, 0)]
        [TestCase(3, ShipType.Arquitens, 1)]
        public void RichFleet_UsesLastResortOnlyWithoutAnUnlockedOwnEntry(int level, ShipType expected,
            int ownedArquitensCounted)
        {
            var jobs = new TestFleetJobs()
                .Add(FleetJob.Line, FleetJobGrade.Quality, Arquitens)
                .Add(FleetJob.Artillery, FleetJobGrade.Quality, Victory)
                .Add(FleetJob.Artillery, FleetJobGrade.LastResort, Arquitens)
                .Count(FleetBudgetTier.Rich, FleetJob.Artillery, 2);
            TestFleetUnits units = Units().Own(Arquitens, 1);
            units.Level = level;
            var plan = new EnemyFleetPlanModel(jobs);

            plan.Evaluate(1000000f, 0f, units);

            Assert.That(plan.Tier, Is.EqualTo(FleetBudgetTier.Rich));
            Assert.That(plan.GetFilled(FleetJob.Artillery), Is.EqualTo(ownedArquitensCounted));
            Assert.That(Select(plan, units, out FleetPlanPick pick), Is.True);
            Assert.That(pick.Unit, Is.EqualTo(UnitTypeId.Ship(expected)));
        }

        // The jobWithoutRegularShip row: regular entries and stand-ins are told apart by unlock, not by purchase limit.
        [TestCase(1, false, false)]
        [TestCase(3, false, true)]
        [TestCase(4, true, true)]
        public void HasUnlockedUnit_SeparatesRegularShipsFromStandIns(int level, bool regular, bool standIn)
        {
            var jobs = new TestFleetJobs()
                .Add(FleetJob.Artillery, FleetJobGrade.Quality, Victory)
                .Add(FleetJob.Artillery, FleetJobGrade.LastResort, Arquitens);
            var plan = new EnemyFleetPlanModel(jobs);
            TestFleetUnits units = Units().Block(Victory);
            units.Level = level;

            plan.Evaluate(0f, 0f, units);

            Assert.That(plan.HasUnlockedUnit(FleetJob.Artillery, false), Is.EqualTo(regular));
            Assert.That(plan.HasUnlockedUnit(FleetJob.Artillery, true), Is.EqualTo(standIn));
        }

        // The dock is needed for a job only while its level is reached and no regular ship of the station fills it.
        [TestCase(3, false, false, TestName = "DockNeed_LevelNotReached_IsNone")]
        [TestCase(4, false, true, TestName = "DockNeed_OnlyTheDockSellsARegularShip")]
        [TestCase(4, true, false, TestName = "DockNeed_StationSellsARegularShipToo_IsNone")]
        public void IsFilledOnlyByDock_NeedsAReachedDockShipAndNoRegularOne(int level, bool stationShip, bool expected)
        {
            var jobs = new TestFleetJobs()
                .Add(FleetJob.Artillery, FleetJobGrade.Quality, Victory)
                .Add(FleetJob.Artillery, FleetJobGrade.LastResort, Arquitens);
            if (stationShip)
            {
                jobs.Add(FleetJob.Artillery, FleetJobGrade.Cheap, Pelta);
            }

            var plan = new EnemyFleetPlanModel(jobs);
            TestFleetUnits units = Units().DockOnly(Victory);
            units.Level = level;

            plan.Evaluate(0f, 0f, units);

            Assert.That(plan.IsFilledOnlyByDock(FleetJob.Artillery), Is.EqualTo(expected));
            Assert.That(plan.HasJobOnlyTheDockFills(), Is.EqualTo(expected));
        }

        [Test]
        public void CompleteTemplate_StartsTheNextWave()
        {
            var jobs = new TestFleetJobs()
                .Add(FleetJob.Line, FleetJobGrade.Cheap, Pelta)
                .Add(FleetJob.Screen, FleetJobGrade.Quality, Carrack)
                .Count(FleetBudgetTier.Poor, FleetJob.Line, 1)
                .Count(FleetBudgetTier.Poor, FleetJob.Screen, 1);
            TestFleetUnits units = Units().Own(Pelta, 1).Own(Carrack, 1);
            var plan = new EnemyFleetPlanModel(jobs);

            plan.Evaluate(0f, 0f, units);

            Assert.That(plan.Wave, Is.EqualTo(2));
            Assert.That(plan.GetTarget(FleetJob.Line), Is.EqualTo(2));
            Assert.That(Select(plan, units, out _), Is.True);
        }

        [TestCase(2000f, 0f, FleetBudgetTier.Poor)]
        [TestCase(3600f, 0f, FleetBudgetTier.Medium)]
        [TestCase(1000f, 10f, FleetBudgetTier.Medium)]
        [TestCase(8000f, 0f, FleetBudgetTier.Rich)]
        public void Budget_PicksTheRichestTemplateItPays(float money, float incomePerSecond, FleetBudgetTier expected)
        {
            var jobs = new TestFleetJobs { WaveSeconds = 300f }
                .Add(FleetJob.Line, FleetJobGrade.Cheap, Pelta)
                .Count(FleetBudgetTier.Poor, FleetJob.Line, 1)
                .Count(FleetBudgetTier.Medium, FleetJob.Line, 2)
                .Count(FleetBudgetTier.Rich, FleetJob.Line, 4);
            var plan = new EnemyFleetPlanModel(jobs);

            plan.Evaluate(money, incomePerSecond, Units());

            Assert.That(plan.Tier, Is.EqualTo(expected));
        }

        [Test]
        public void Bill_PricesEachJobAtItsCheapestOfferedEntry()
        {
            var jobs = new TestFleetJobs()
                .Add(FleetJob.Line, FleetJobGrade.Quality, Arquitens)
                .Add(FleetJob.Line, FleetJobGrade.Cheap, Pelta)
                .Count(FleetBudgetTier.Rich, FleetJob.Line, 2);
            TestFleetUnits units = Units();
            var plan = new EnemyFleetPlanModel(jobs);

            float bill = plan.GetBill(FleetBudgetTier.Rich, units);

            Assert.That(bill, Is.EqualTo(2 * units.GetPrice(Pelta)), "The dear grade must not push the fleet a tier down.");
        }

        [TestCase(0, 0, false)]
        [TestCase(1, 0, false)]
        [TestCase(1, 40, true)]
        public void SuperHeavy_IsBoughtOnlyWhenItFitsAfterOneLoss(int ownedLine, int free, bool expected)
        {
            var jobs = new TestFleetJobs()
                .Add(FleetJob.Line, FleetJobGrade.Cheap, Pelta)
                .Add(FleetJob.SuperHeavy, FleetJobGrade.Quality, Mandator)
                .Count(FleetBudgetTier.Rich, FleetJob.Line, 1)
                .Count(FleetBudgetTier.Rich, FleetJob.SuperHeavy, 1);
            TestFleetUnits units = Units().Own(Pelta, ownedLine);
            var plan = new EnemyFleetPlanModel(jobs);

            plan.Evaluate(1000000f, 0f, units);
            bool found = Select(plan, units, out FleetPlanPick pick, free: free, largestOwn: 3);

            Assert.That(found && pick.Job == FleetJob.SuperHeavy, Is.EqualTo(expected));
        }

        // User 2026-12-08 (D1): the AIs stayed in wave 1 for 40 of 47 minutes and never bought a dreadnought. The job
        // counts from wave 1, once the Anchor and CapitalCarrier jobs stand at their targets.
        [Test]
        public void SuperHeavy_CountsInWaveOne_OnceAnchorAndCapitalCarrierAreFilled()
        {
            const int superHeavyCount = 1;
            var jobs = new TestFleetJobs()
                .Add(FleetJob.Anchor, FleetJobGrade.Quality, Victory)
                .Add(FleetJob.CapitalCarrier, FleetJobGrade.Quality, Arquitens)
                .Add(FleetJob.Line, FleetJobGrade.Cheap, Pelta)
                .Add(FleetJob.SuperHeavy, FleetJobGrade.Quality, Mandator)
                .Count(FleetBudgetTier.Rich, FleetJob.Anchor, 1)
                .Count(FleetBudgetTier.Rich, FleetJob.CapitalCarrier, 1)
                .Count(FleetBudgetTier.Rich, FleetJob.Line, 1)
                .Count(FleetBudgetTier.Rich, FleetJob.SuperHeavy, superHeavyCount);

            var empty = new EnemyFleetPlanModel(jobs);
            empty.Evaluate(1000000f, 0f, Units());
            Assert.That(empty.GetTarget(FleetJob.SuperHeavy), Is.Zero, "The first anchors get the money first.");
            Assert.That(Select(empty, Units(), out FleetPlanPick firstPick), Is.True);
            Assert.That(firstPick.Job, Is.Not.EqualTo(FleetJob.SuperHeavy));

            TestFleetUnits anchored = Units().Own(Victory, 1).Own(Arquitens, 1);
            var plan = new EnemyFleetPlanModel(jobs);
            plan.Evaluate(1000000f, 0f, anchored);

            Assert.That(plan.Wave, Is.EqualTo(1), "Line is still open.");
            Assert.That(plan.GetTarget(FleetJob.SuperHeavy), Is.EqualTo(superHeavyCount * plan.Wave));
            Assert.That(Select(plan, anchored, out FleetPlanPick pick), Is.True);
            Assert.That(pick.Job, Is.EqualTo(FleetJob.SuperHeavy));
        }

        // A dreadnought is bought once per type: a SuperHeavy count above what can still be bought holds no wave, opens no
        // gap and is never picked (Empire: count 2, one Executor).
        [TestCase(false)]
        [TestCase(true)]
        public void UnfillableSuperHeavy_HoldsNoWaveAndOpensNoGap(bool ownedAndAtLimit)
        {
            const int superHeavyCount = 2;
            var jobs = new TestFleetJobs()
                .Add(FleetJob.Line, FleetJobGrade.Cheap, Pelta)
                .Add(FleetJob.SuperHeavy, FleetJobGrade.Quality, Mandator)
                .Count(FleetBudgetTier.Rich, FleetJob.Line, 1)
                .Count(FleetBudgetTier.Rich, FleetJob.SuperHeavy, superHeavyCount);
            TestFleetUnits units = Units().Own(Pelta, 1);
            if (ownedAndAtLimit)
            {
                units.Own(Mandator, 1).Block(Mandator);
            }
            var plan = new EnemyFleetPlanModel(jobs);

            plan.Evaluate(1000000f, 0f, units);

            Assert.That(plan.Wave, Is.EqualTo(2), "The full Line job starts wave 2; SuperHeavy holds nothing.");
            Assert.That(plan.GetTarget(FleetJob.SuperHeavy), Is.LessThan(superHeavyCount * plan.Wave));
            // One type: either it can still be bought once, or the one owned is at its limit.
            Assert.That(plan.GetTarget(FleetJob.SuperHeavy), Is.EqualTo(1),
                "Owned plus one per type that can still be bought.");
            if (ownedAndAtLimit)
            {
                Assert.That(plan.GetDeficit(FleetJob.SuperHeavy), Is.Zero);
                Assert.That(Select(plan, units, out FleetPlanPick pick), Is.True);
                Assert.That(pick.Job, Is.Not.EqualTo(FleetJob.SuperHeavy));
            }
        }

        [Test]
        public void HangarWings_CountTowardTheirJob()
        {
            var jobs = new TestFleetJobs()
                .Add(FleetJob.BomberStrike, FleetJobGrade.Quality, YWing)
                .Count(FleetBudgetTier.Poor, FleetJob.BomberStrike, 3);
            TestFleetUnits units = Units().Own(YWing, 1).HangarWings(FleetJob.BomberStrike, 2);
            var plan = new EnemyFleetPlanModel(jobs);

            plan.Evaluate(0f, 0f, units);

            Assert.That(plan.GetFilled(FleetJob.BomberStrike), Is.EqualTo(3));
            Assert.That(plan.WingTarget, Is.EqualTo(6), "A full bomber job starts the next wave.");
        }

        [Test]
        public void JobWeight_BreaksAnEqualDeficit()
        {
            var jobs = new TestFleetJobs()
                .Add(FleetJob.Line, FleetJobGrade.Cheap, Pelta)
                .Add(FleetJob.Screen, FleetJobGrade.Quality, Carrack)
                .Count(FleetBudgetTier.Poor, FleetJob.Line, 1)
                .Count(FleetBudgetTier.Poor, FleetJob.Screen, 1);
            TestFleetUnits units = Units();
            var plan = new EnemyFleetPlanModel(jobs);
            plan.Evaluate(0f, 0f, units);
            float[] weights = NeutralWeights();
            plan.RaiseJobWeight(Carrack, 2f, weights);

            Assert.That(Select(plan, units, out FleetPlanPick neutral), Is.True);
            Assert.That(Select(plan, units, out FleetPlanPick weighted, weights: weights), Is.True);
            Assert.That(neutral.Job, Is.EqualTo(FleetJob.Line));
            Assert.That(weighted.Job, Is.EqualTo(FleetJob.Screen));
        }

        [Test]
        public void ScreenCounterWeight_MovesToFighterCover()
        {
            var plan = new EnemyFleetPlanModel(new TestFleetJobs()
                .Add(FleetJob.Screen, FleetJobGrade.Quality, Carrack));
            float[] weights = NeutralWeights();
            plan.RaiseJobWeight(Carrack, 2f, weights);

            EnemyFleetJobWeights.PreferFightersOverScreen(weights);

            Assert.That(weights[(int)FleetJob.FighterCover], Is.EqualTo(2f));
            Assert.That(weights[(int)FleetJob.Screen], Is.EqualTo(EnemyFleetJobWeights.SCREEN_JOB_WEIGHT));
            Assert.That(EnemyFleetJobWeights.SCREEN_JOB_WEIGHT, Is.LessThan(1f), "Screen is filled after every other job.");
        }

        [Test]
        public void NothingFits_TheChoiceIsMarkedForTheCapRules()
        {
            var jobs = new TestFleetJobs()
                .Add(FleetJob.Line, FleetJobGrade.Cheap, Pelta)
                .Count(FleetBudgetTier.Poor, FleetJob.Line, 1);
            TestFleetUnits units = Units();
            var plan = new EnemyFleetPlanModel(jobs);
            plan.Evaluate(0f, 0f, units);

            Assert.That(Select(plan, units, out FleetPlanPick pick, free: 0), Is.True);
            Assert.That(pick.FitsCapacity, Is.False);
        }

        [Test]
        public void BlockedAndLockedJobs_DoNotHoldTheWave()
        {
            var jobs = new TestFleetJobs()
                .Add(FleetJob.Line, FleetJobGrade.Cheap, Pelta)
                .Add(FleetJob.Anchor, FleetJobGrade.Quality, Mandator)
                .Add(FleetJob.Screen, FleetJobGrade.Quality, Carrack)
                .Count(FleetBudgetTier.Poor, FleetJob.Line, 1)
                .Count(FleetBudgetTier.Poor, FleetJob.Anchor, 1)
                .Count(FleetBudgetTier.Poor, FleetJob.Screen, 1);
            TestFleetUnits units = Units().Own(Pelta, 1).Block(Carrack);
            units.Level = 2;
            var plan = new EnemyFleetPlanModel(jobs);

            plan.Evaluate(0f, 0f, units);

            Assert.That(plan.HasOpenJobs, Is.True);
            Assert.That(plan.Wave, Is.EqualTo(2), "Anchor is locked and Screen at its limit: Line alone sets the wave.");
        }

        [Test]
        public void BusyJob_HoldsTheWave()
        {
            var jobs = new TestFleetJobs()
                .Add(FleetJob.Line, FleetJobGrade.Cheap, Pelta)
                .Add(FleetJob.Screen, FleetJobGrade.Quality, Carrack)
                .Count(FleetBudgetTier.Poor, FleetJob.Line, 1)
                .Count(FleetBudgetTier.Poor, FleetJob.Screen, 1);
            TestFleetUnits units = Units().Own(Pelta, 1).Busy(Carrack);
            var plan = new EnemyFleetPlanModel(jobs);

            plan.Evaluate(0f, 0f, units);

            Assert.That(plan.HasOpenJobs, Is.True);
            Assert.That(plan.Wave, Is.EqualTo(1), "Screen is empty and only busy: no second wave of Line yet.");
            Assert.That(plan.GetDeficit(FleetJob.Line), Is.Zero);
            Assert.That(Select(plan, units, out FleetPlanPick pick), Is.True, "A full ship job stays buyable.");
            Assert.That(pick.Unit, Is.EqualTo(Pelta));
        }

        [Test]
        public void StrongerHull_WinsAnEqualNeed()
        {
            var jobs = new TestFleetJobs()
                .Add(FleetJob.Line, FleetJobGrade.Cheap, Pelta)
                .Add(FleetJob.Artillery, FleetJobGrade.Quality, Victory)
                .Count(FleetBudgetTier.Poor, FleetJob.Line, 1)
                .Count(FleetBudgetTier.Poor, FleetJob.Artillery, 1);
            TestFleetUnits units = Units();
            var plan = new EnemyFleetPlanModel(jobs);
            plan.Evaluate(0f, 0f, units);

            Assert.That(units.GetPrice(Victory), Is.GreaterThan(units.GetPrice(Pelta)));
            Assert.That(Select(plan, units, out FleetPlanPick strong), Is.True);
            Assert.That(strong.Unit, Is.EqualTo(Victory), "Both jobs are empty: the stronger hull goes first.");
            Assert.That(Select(plan, units, out FleetPlanPick payable, units.GetPrice(Pelta)), Is.True);
            Assert.That(payable.Unit, Is.EqualTo(Pelta), "Only the weaker hull is payable.");
        }

        [Test]
        public void Doctrine_RaisesAJobsNeed()
        {
            var jobs = new TestFleetJobs()
                .Add(FleetJob.Line, FleetJobGrade.Cheap, Pelta)
                .Add(FleetJob.BomberStrike, FleetJobGrade.Quality, YWing)
                .Count(FleetBudgetTier.Poor, FleetJob.Line, 1)
                .Count(FleetBudgetTier.Poor, FleetJob.BomberStrike, 1);
            TestFleetUnits units = Units();
            var neutral = new EnemyFleetPlanModel(jobs);
            neutral.Evaluate(0f, 0f, units);
            Assert.That(Select(neutral, units, out FleetPlanPick ship), Is.True);

            var bomberFaction = new EnemyFleetPlanModel(jobs.Doctrine(FleetJob.BomberStrike, 2f));
            bomberFaction.Evaluate(0f, 0f, units);
            Assert.That(Select(bomberFaction, units, out FleetPlanPick wing), Is.True);

            Assert.That(ship.Job, Is.EqualTo(FleetJob.Line));
            Assert.That(wing.Job, Is.EqualTo(FleetJob.BomberStrike));
        }

        [Test]
        public void JobWithoutACountInTheTier_IsBoughtOnceTheOthersAreNearlyFull()
        {
            var jobs = new TestFleetJobs()
                .Add(FleetJob.Line, FleetJobGrade.Cheap, Pelta)
                .Add(FleetJob.Anchor, FleetJobGrade.Quality, Victory)
                .Count(FleetBudgetTier.Poor, FleetJob.Line, 1);
            TestFleetUnits empty = Units();
            TestFleetUnits nearlyFull = Units().Own(Pelta, 2);
            var plan = new EnemyFleetPlanModel(jobs);

            plan.Evaluate(0f, 0f, empty);
            Assert.That(Select(plan, empty, out FleetPlanPick first), Is.True);
            plan.Evaluate(0f, 0f, nearlyFull);
            Assert.That(Select(plan, nearlyFull, out FleetPlanPick later), Is.True);

            Assert.That(first.Job, Is.EqualTo(FleetJob.Line), "The template job comes first.");
            Assert.That(later.Job, Is.EqualTo(FleetJob.Anchor), "A Poor fleet may buy a capital it can pay for.");
        }

        [Test]
        public void NextWave_BuysAheadOfABusyJob_WithoutMovingTheWave()
        {
            var jobs = new TestFleetJobs()
                .Add(FleetJob.Line, FleetJobGrade.Cheap, Pelta)
                .Add(FleetJob.Screen, FleetJobGrade.Quality, Carrack)
                .Count(FleetBudgetTier.Poor, FleetJob.Line, 1)
                .Count(FleetBudgetTier.Poor, FleetJob.Screen, 1);
            TestFleetUnits units = Units().Own(Pelta, 1).Busy(Carrack);
            var plan = new EnemyFleetPlanModel(jobs);
            plan.Evaluate(0f, 0f, units);

            bool found = plan.TrySelectNextWave(units, float.PositiveInfinity, 0f, ROOM, 0, NeutralWeights(), true, true,
                true, out FleetPlanPick pick);

            Assert.That(found, Is.True);
            Assert.That(pick.Unit, Is.EqualTo(Pelta), "Line is the only job that can be queued.");
            Assert.That(plan.Wave, Is.EqualTo(1));
        }

        private static TestFleetJobs SharedShipJobs() => new TestFleetJobs()
            .Add(FleetJob.CapitalCarrier, FleetJobGrade.Standard, Victory)
            .Add(FleetJob.Artillery, FleetJobGrade.Standard, Victory)
            .Add(FleetJob.Anchor, FleetJobGrade.Quality, Mandator)
            .Add(FleetJob.Line, FleetJobGrade.Cheap, Pelta)
            .Count(FleetBudgetTier.Poor, FleetJob.CapitalCarrier, 1)
            .Count(FleetBudgetTier.Poor, FleetJob.Artillery, 1)
            .Count(FleetBudgetTier.Poor, FleetJob.Anchor, 1)
            .Count(FleetBudgetTier.Poor, FleetJob.Line, 1)
            .Add(FleetJob.Screen, FleetJobGrade.Quality, Carrack)
            .Count(FleetBudgetTier.Poor, FleetJob.Screen, 1);

        [Test]
        public void SharedShip_FillsEachOfItsJobs_AndItsSavedSlotGoesToAnchor()
        {
            TestFleetUnits units = Units().Own(Victory, 1).Own(Pelta, 1);
            var plan = new EnemyFleetPlanModel(SharedShipJobs());
            plan.Evaluate(0f, 0f, units);

            Assert.That(plan.GetFilled(FleetJob.CapitalCarrier), Is.EqualTo(1));
            Assert.That(plan.GetFilled(FleetJob.Artillery), Is.EqualTo(1), "One ship fills both of its jobs.");
            Assert.That(plan.GetTarget(FleetJob.Anchor), Is.EqualTo(2), "The slot it saved goes to Anchor.");
            Assert.That(Select(plan, units, out FleetPlanPick pick), Is.True);
            Assert.That(pick.Unit, Is.EqualTo(Mandator));
        }

        [Test]
        public void SharedSlot_GoesToLine_WhileNoAnchorCanBeQueued()
        {
            // The empty, busy screen job holds the wave at 1, so the full jobs stay full.
            TestFleetUnits units = Units().Own(Victory, 1).Own(Pelta, 1).Own(Mandator, 1).Busy(Mandator).Busy(Carrack);
            var plan = new EnemyFleetPlanModel(SharedShipJobs());
            plan.Evaluate(0f, 0f, units);

            Assert.That(Select(plan, units, out FleetPlanPick pick), Is.True);
            Assert.That(pick.Job, Is.EqualTo(FleetJob.Line), "Anchor is busy: Line takes the saved slot.");
            Assert.That(pick.Unit, Is.EqualTo(Pelta));
        }

        [TestCase(2, ShipType.Pelta)]
        [TestCase(3, ShipType.Victory)]
        public void FullCarrierJob_BuysExtrasOnlyOnceLineIsFilledALot(int ownedLine, ShipType expected)
        {
            var jobs = new TestFleetJobs()
                .Add(FleetJob.CapitalCarrier, FleetJobGrade.Standard, Victory)
                .Add(FleetJob.Line, FleetJobGrade.Cheap, Pelta)
                .Count(FleetBudgetTier.Poor, FleetJob.CapitalCarrier, 1)
                .Count(FleetBudgetTier.Poor, FleetJob.Line, 2)
                .Add(FleetJob.Screen, FleetJobGrade.Quality, Carrack)
                .Count(FleetBudgetTier.Poor, FleetJob.Screen, 1);
            // The empty, busy screen job holds the wave at 1, so the full jobs stay full.
            TestFleetUnits units = Units().Own(Victory, 1).Own(Pelta, ownedLine).Busy(Carrack);
            var plan = new EnemyFleetPlanModel(jobs);
            plan.Evaluate(0f, 0f, units);

            Assert.That(ownedLine, Is.GreaterThanOrEqualTo(plan.GetTarget(FleetJob.Line)), "Both jobs are full.");
            Assert.That(Select(plan, units, out FleetPlanPick pick), Is.True);
            Assert.That(pick.Unit, Is.EqualTo(UnitTypeId.Ship(expected)),
                $"Line {ownedLine}/2 against {EnemyFleetPlanModel.FIREPOWER_FILLED_SHARE}x: firepower first.");
        }

        // D4 (user 2026-12-08, battle 20261208_141800: Anchor picked at 21 owned of 3 wanted): a full ship job keeps its
        // small need below JOB_FILL_LIMIT × target and gets none at the limit; the next wave's targets open it again.
        [TestCase(1, true, TestName = "FullJob_BelowTheFillLimit_KeepsItsSmallNeed")]
        [TestCase(2, false, TestName = "FullJob_AtTheFillLimit_IsNotPickedByThePlan")]
        public void FullJob_IsPickedOnlyBelowTheFillLimit(int owned, bool expected)
        {
            var jobs = new TestFleetJobs()
                .Add(FleetJob.Line, FleetJobGrade.Cheap, Pelta)
                .Add(FleetJob.Anchor, FleetJobGrade.Quality, Victory)
                .Add(FleetJob.Screen, FleetJobGrade.Quality, Carrack)
                .Count(FleetBudgetTier.Poor, FleetJob.Line, 1)
                .Count(FleetBudgetTier.Poor, FleetJob.Anchor, 1)
                .Count(FleetBudgetTier.Poor, FleetJob.Screen, 1);
            // The empty, busy screen job holds the wave at 1, so Line and Anchor stay at target 1.
            TestFleetUnits units = Units().Own(Pelta, owned).Own(Victory, owned).Busy(Carrack);
            var plan = new EnemyFleetPlanModel(jobs);
            plan.Evaluate(0f, 0f, units);

            Assert.That(plan.Wave, Is.EqualTo(1));
            Assert.That(owned, Is.GreaterThanOrEqualTo(plan.GetTarget(FleetJob.Line)), "Both ship jobs are full.");
            Assert.That(Select(plan, units, out FleetPlanPick pick), Is.EqualTo(expected), pick.Unit.ToString());
            Assert.That(plan.TrySelectNextWave(units, float.PositiveInfinity, 0f, ROOM, 0, NeutralWeights(), true, true,
                true, out _), Is.True, "The next wave's targets reopen the jobs.");
        }

        private static float[] WeightsWithout(FleetJob job)
        {
            float[] weights = NeutralWeights();
            weights[(int)job] = 0f;
            return weights;
        }

        // Support job (plan Step 2): a flat count per AI. Its target is the template count at any wave, it adds nothing
        // to the tier bill and holds no wave; a real gap is still bought.
        [Test]
        public void SupportJob_IsAFlatCount_OutsideTheBillAndTheWave()
        {
            var jobs = new TestFleetJobs()
                .Add(FleetJob.Line, FleetJobGrade.Cheap, Pelta)
                .Add(FleetJob.Support, FleetJobGrade.Quality, Arquitens)
                .Count(FleetBudgetTier.Poor, FleetJob.Line, 1)
                .Count(FleetBudgetTier.Poor, FleetJob.Support, 1);
            TestFleetUnits units = Units().Own(Pelta, 2);
            var plan = new EnemyFleetPlanModel(jobs);

            plan.Evaluate(0f, 0f, units);

            Assert.That(plan.Wave, Is.EqualTo(3), "The empty Support job holds no wave.");
            Assert.That(plan.GetTarget(FleetJob.Support), Is.EqualTo(1), "Never × wave.");
            Assert.That(plan.GetBill(FleetBudgetTier.Poor, units), Is.EqualTo(units.GetPrice(Pelta)),
                "Support is not in the bill.");
            Assert.That(Select(plan, units, out FleetPlanPick pick), Is.True);
            Assert.That(pick.Job, Is.EqualTo(FleetJob.Support), "Its real gap is bought.");
        }

        // A flat job's fill limit is its target (no JOB_FILL_LIMIT overfill): at 1 of 1 the plan gives it no need and
        // the fallback treats its ship as full, while a normal job at 1 of 1 keeps its small need.
        [Test]
        public void FullSupportJob_IsAtItsLimit_WhereANormalJobIsNot()
        {
            var jobs = new TestFleetJobs()
                .Add(FleetJob.Line, FleetJobGrade.Cheap, Pelta)
                .Add(FleetJob.Support, FleetJobGrade.Quality, Arquitens)
                .Count(FleetBudgetTier.Poor, FleetJob.Line, 1)
                .Count(FleetBudgetTier.Poor, FleetJob.Support, 1);
            // The empty, busy screen job holds the wave at 1, so Line stays at target 1.
            TestFleetUnits units = Units().Own(Arquitens, 1).Own(Pelta, 1).Busy(Carrack);
            var plan = new EnemyFleetPlanModel(jobs
                .Add(FleetJob.Screen, FleetJobGrade.Quality, Carrack)
                .Count(FleetBudgetTier.Poor, FleetJob.Screen, 1));

            plan.Evaluate(0f, 0f, units);

            Assert.That(plan.GetTarget(FleetJob.Support), Is.EqualTo(plan.GetFilled(FleetJob.Support)));
            Assert.That(plan.GetTarget(FleetJob.Line), Is.EqualTo(plan.GetFilled(FleetJob.Line)));
            Assert.That(plan.IsFallbackJobFull(Arquitens, out FleetJob job, out _, out _), Is.True);
            Assert.That(job, Is.EqualTo(FleetJob.Support));
            Assert.That(plan.IsFallbackJobFull(Pelta, out _, out _, out _), Is.False, "Line is below 1.5 × target.");
            Assert.That(Select(plan, units, out _, weights: WeightsWithout(FleetJob.Line)), Is.False,
                "A full Support job gets no extra ship.");
        }

        // A ship with Support and Line (Dauntless) counts in both. A full Support job does not block it for its open
        // Line job; it is over the limit only when both are full. Its Support entry saves no Anchor slot.
        [TestCase(1, false)]
        [TestCase(3, true)]
        public void TwoJobShip_IsFullOnlyWhenBothJobsAre_AndSupportSavesNoAnchorSlot(int owned, bool expectedFull)
        {
            var jobs = new TestFleetJobs()
                .Add(FleetJob.Support, FleetJobGrade.Quality, Victory)
                .Add(FleetJob.Line, FleetJobGrade.Standard, Victory)
                .Add(FleetJob.Anchor, FleetJobGrade.Quality, Mandator)
                .Count(FleetBudgetTier.Poor, FleetJob.Support, 1)
                .Count(FleetBudgetTier.Poor, FleetJob.Line, 2)
                .Count(FleetBudgetTier.Poor, FleetJob.Anchor, 1);
            // The empty Anchor job holds the wave at 1.
            TestFleetUnits units = Units().Own(Victory, owned);
            var plan = new EnemyFleetPlanModel(jobs);

            plan.Evaluate(0f, 0f, units);

            Assert.That(plan.Wave, Is.EqualTo(1));
            Assert.That(plan.GetFilled(FleetJob.Support), Is.EqualTo(owned), "One ship counts in both of its jobs.");
            Assert.That(plan.GetFilled(FleetJob.Line), Is.EqualTo(owned));
            Assert.That(plan.GetTarget(FleetJob.Anchor), Is.EqualTo(1), "The Support entry adds no Anchor slot.");
            Assert.That(plan.IsFallbackJobFull(Victory, out _, out _, out _), Is.EqualTo(expectedFull));
            if (!expectedFull)
            {
                Assert.That(Select(plan, units, out FleetPlanPick pick, weights: WeightsWithout(FleetJob.Anchor)),
                    Is.True);
                Assert.That(pick.Job, Is.EqualTo(FleetJob.Line));
                Assert.That(pick.Unit, Is.EqualTo(Victory));
            }
        }

        // A Poor fleet's Support count is 0: a Support-only ship (Interdictor) is never picked by the plan, and the
        // fallback treats it as full at 0 of 0.
        [Test]
        public void SupportOnlyShip_AtPoorCountZero_IsNeitherPickedNorBuyableOutsideThePlan()
        {
            var jobs = new TestFleetJobs()
                .Add(FleetJob.Line, FleetJobGrade.Cheap, Pelta)
                .Add(FleetJob.Support, FleetJobGrade.Quality, Arquitens)
                .Count(FleetBudgetTier.Poor, FleetJob.Line, 1);
            TestFleetUnits units = Units();
            var plan = new EnemyFleetPlanModel(jobs);

            plan.Evaluate(0f, 0f, units);

            Assert.That(plan.Tier, Is.EqualTo(FleetBudgetTier.Poor));
            Assert.That(plan.GetTarget(FleetJob.Support), Is.Zero);
            Assert.That(plan.IsFallbackJobFull(Arquitens, out _, out _, out _), Is.True);
            Assert.That(Select(plan, units, out _, weights: WeightsWithout(FleetJob.Line)), Is.False);
        }

        // Plan Step 3 (battle 20261208_162443: 2,000 Cheap ships bought at 676/s income): the grade follows money +
        // income. A Standard ship within the grade reach is picked although the spend limit pays only the Cheap one;
        // out of reach (low income) the Cheap one is picked.
        [TestCase(100f, ShipType.Arquitens, TestName = "Grade_StandardWithinReachAboveTheSpendLimit_IsPicked")]
        [TestCase(10f, ShipType.Pelta, TestName = "Grade_StandardOutOfReach_TakesTheCheapShip")]
        public void Grade_FollowsMoneyAndIncome(float incomePerSecond, ShipType expected)
        {
            const float MONEY = 2000f;
            var jobs = new TestFleetJobs { StandardWaitSeconds = 30f }
                .Add(FleetJob.Line, FleetJobGrade.Standard, Arquitens)
                .Add(FleetJob.Line, FleetJobGrade.Cheap, Pelta)
                .Count(FleetBudgetTier.Poor, FleetJob.Line, 1);
            TestFleetUnits units = Units();
            var plan = new EnemyFleetPlanModel(jobs);
            plan.Evaluate(0f, 0f, units);
            float reach = plan.GetGradeReach(MONEY, incomePerSecond, units.Level);
            Assume.That(units.GetPrice(Pelta), Is.LessThanOrEqualTo(MONEY));
            Assume.That(units.GetPrice(Arquitens), Is.GreaterThan(MONEY));

            Assert.That(Select(plan, units, out FleetPlanPick pick, MONEY, reach: reach), Is.True);
            Assert.That(pick.Unit, Is.EqualTo(UnitTypeId.Ship(expected)), $"reach {reach}");
            if (expected == ShipType.Arquitens)
            {
                Assert.That(plan.TryGetSkippedCheap(pick, units, MONEY, ROOM, out UnitTypeId cheap), Is.True,
                    "The money alone steps down to Cheap.");
                Assert.That(cheap, Is.EqualTo(Pelta));
            }
        }

        // From the late station level the wait for a better grade is the late one.
        [TestCase(3, ShipType.Pelta)]
        [TestCase(4, ShipType.Arquitens)]
        public void GradeReach_UsesTheLateWait_FromTheLateStationLevel(int stationLevel, ShipType expected)
        {
            const float MONEY = 2000f;
            const float INCOME = 50f;
            var jobs = new TestFleetJobs { StandardWaitSeconds = 10f, StandardWaitSecondsLate = 40f, LateStationLevel = 4 }
                .Add(FleetJob.Line, FleetJobGrade.Standard, Arquitens)
                .Add(FleetJob.Line, FleetJobGrade.Cheap, Pelta)
                .Count(FleetBudgetTier.Poor, FleetJob.Line, 1);
            TestFleetUnits units = Units();
            var plan = new EnemyFleetPlanModel(jobs);
            plan.Evaluate(0f, 0f, units);
            float wait = stationLevel >= jobs.LateStationLevel ? jobs.StandardWaitSecondsLate : jobs.StandardWaitSeconds;
            float reach = plan.GetGradeReach(MONEY, INCOME, stationLevel);

            Assert.That(reach, Is.EqualTo(MONEY + INCOME * wait));
            Assert.That(Select(plan, units, out FleetPlanPick pick, MONEY, reach: reach), Is.True);
            Assert.That(pick.Unit, Is.EqualTo(UnitTypeId.Ship(expected)), $"reach {reach}");
        }

        // Wing jobs keep the old step-down by the spend limit: the grade reach is for ships.
        [Test]
        public void Grade_WingJob_IgnoresTheGradeReach()
        {
            UnitTypeId tie = UnitTypeId.Squadron(EmpireAtWar.Battle.Entities.SquadronType.TIEFighter);
            var jobs = new TestFleetJobs { StandardWaitSeconds = 30f }
                .Add(FleetJob.FighterCover, FleetJobGrade.Standard, YWing)
                .Add(FleetJob.FighterCover, FleetJobGrade.Cheap, tie)
                .Count(FleetBudgetTier.Poor, FleetJob.FighterCover, 1);
            TestFleetUnits units = Units().Unit(tie, 300f);
            var plan = new EnemyFleetPlanModel(jobs);
            plan.Evaluate(0f, 0f, units);

            Assert.That(Select(plan, units, out FleetPlanPick pick, 400f, reach: plan.GetGradeReach(400f, 100f, 5)),
                Is.True);
            Assert.That(pick.Unit, Is.EqualTo(tie));
        }

        // A job with no Quality or Standard entry (Separatist Artillery: Lupus) keeps buying its Cheap ship.
        [Test]
        public void Grade_JobWithOnlyACheapEntry_KeepsBuyingIt()
        {
            var jobs = new TestFleetJobs { StandardWaitSeconds = 30f }
                .Add(FleetJob.Line, FleetJobGrade.Cheap, Pelta)
                .Count(FleetBudgetTier.Poor, FleetJob.Line, 1);
            TestFleetUnits units = Units();
            var plan = new EnemyFleetPlanModel(jobs);
            plan.Evaluate(0f, 0f, units);

            Assert.That(Select(plan, units, out FleetPlanPick pick, 2000f, reach: 1000000f), Is.True);
            Assert.That(pick.Unit, Is.EqualTo(Pelta));
        }

        // A better entry that is not offered (locked by level, or at its purchase limit) does not hold the Cheap ship
        // back; neither does a busy one out of reach.
        [TestCase("locked", TestName = "Grade_BetterEntryLockedByLevel_TakesTheCheapShip")]
        [TestCase("purchaseLimit", TestName = "Grade_BetterEntryAtItsPurchaseLimit_TakesTheCheapShip")]
        [TestCase("busyOutOfReach", TestName = "Grade_BusyBetterEntryOutOfReach_TakesTheCheapShip")]
        public void Grade_BetterEntryNotOffered_TakesTheCheapShip(string block)
        {
            var jobs = new TestFleetJobs { StandardWaitSeconds = 30f }
                .Add(FleetJob.Line, FleetJobGrade.Standard, Arquitens)
                .Add(FleetJob.Line, FleetJobGrade.Cheap, Pelta)
                .Count(FleetBudgetTier.Poor, FleetJob.Line, 1);
            TestFleetUnits units = Units();
            float reach = 1000000f;
            switch (block)
            {
                case "locked":
                    units.Level = 2;
                    break;
                case "purchaseLimit":
                    units.Block(Arquitens);
                    break;
                default:
                    units.Busy(Arquitens);
                    reach = 0f;
                    break;
            }

            var plan = new EnemyFleetPlanModel(jobs);
            plan.Evaluate(0f, 0f, units);

            Assert.That(Select(plan, units, out FleetPlanPick pick, 2000f, reach: reach), Is.True);
            Assert.That(pick.Unit, Is.EqualTo(Pelta));
            Assert.That(plan.TryGetBusyPassedJob(out _, out _, out _), Is.False);
        }

        // Run H (D3, user 2026-12-09): a Quality or Standard entry in reach that cannot be queued right now (waiting
        // build, queue limit, no free pipeline: CanOrder false) holds the Cheap and last-resort entries of its job; the
        // job is passed over and another job may be picked. Battle 20261209_223547: 18 of 21 Cheap buys had one.
        [TestCase(FleetJobGrade.Cheap, TestName = "Grade_BetterEntryBusyInReach_PassesTheJobOverForCheap")]
        [TestCase(FleetJobGrade.LastResort, TestName = "Grade_BetterEntryBusyInReach_PassesTheJobOverForLastResort")]
        public void Grade_BetterEntryBusyInReach_PassesTheJobOver(FleetJobGrade lowGrade)
        {
            var jobs = new TestFleetJobs { StandardWaitSeconds = 30f }
                .Add(FleetJob.Line, FleetJobGrade.Standard, Arquitens)
                .Add(FleetJob.Line, lowGrade, Pelta)
                .Count(FleetBudgetTier.Poor, FleetJob.Line, 1);
            TestFleetUnits units = Units().Busy(Arquitens);
            var plan = new EnemyFleetPlanModel(jobs);
            plan.Evaluate(0f, 0f, units);

            Assert.That(Select(plan, units, out _, 2000f, reach: 1000000f), Is.False, "Nothing else to buy: the plan waits.");
            Assert.That(plan.TryGetBusyPassedJob(out FleetJob job, out UnitTypeId cheap, out UnitTypeId better), Is.True);
            Assert.That(job, Is.EqualTo(FleetJob.Line));
            Assert.That(cheap, Is.EqualTo(Pelta));
            Assert.That(better, Is.EqualTo(Arquitens));
        }

        [Test]
        public void Grade_BetterEntryBusyInReach_AnotherJobIsPicked()
        {
            var jobs = new TestFleetJobs { StandardWaitSeconds = 30f }
                .Add(FleetJob.Line, FleetJobGrade.Standard, Arquitens)
                .Add(FleetJob.Line, FleetJobGrade.Cheap, Pelta)
                .Add(FleetJob.Screen, FleetJobGrade.Quality, Carrack)
                .Count(FleetBudgetTier.Poor, FleetJob.Line, 2)
                .Count(FleetBudgetTier.Poor, FleetJob.Screen, 1);
            TestFleetUnits units = Units().Busy(Arquitens);
            var plan = new EnemyFleetPlanModel(jobs);
            plan.Evaluate(0f, 0f, units);

            Assert.That(Select(plan, units, out FleetPlanPick pick, 2000f, reach: 1000000f), Is.True);
            Assert.That(pick.Unit, Is.EqualTo(Carrack));
        }

        // Under station pressure (betterGradeWaits false) a busy better ship is not waited for: the Cheap ship is bought.
        [Test]
        public void Grade_BetterEntryBusyInReach_StationPressure_TakesTheCheapShip()
        {
            var jobs = new TestFleetJobs { StandardWaitSeconds = 30f }
                .Add(FleetJob.Line, FleetJobGrade.Standard, Arquitens)
                .Add(FleetJob.Line, FleetJobGrade.Cheap, Pelta)
                .Count(FleetBudgetTier.Poor, FleetJob.Line, 1);
            TestFleetUnits units = Units().Busy(Arquitens);
            var plan = new EnemyFleetPlanModel(jobs);
            plan.Evaluate(0f, 0f, units);

            Assert.That(Select(plan, units, out FleetPlanPick pick, 2000f, reach: 1000000f, waitForRoom: false),
                Is.True);
            Assert.That(pick.Unit, Is.EqualTo(Pelta));
        }

        // The fallback and counter path asks the same rule (IsCheapGradeWaiting); station pressure is exempt there too.
        [TestCase(true, true)]
        [TestCase(false, false)]
        public void CheapGradeWaiting_BusyBetterEntryInReach_HoldsTheCheapShip(bool betterGradeWaits, bool expected)
        {
            var jobs = new TestFleetJobs { StandardWaitSeconds = 30f }
                .Add(FleetJob.Line, FleetJobGrade.Standard, Arquitens)
                .Add(FleetJob.Line, FleetJobGrade.Cheap, Pelta)
                .Count(FleetBudgetTier.Poor, FleetJob.Line, 1);
            TestFleetUnits units = Units().Busy(Arquitens);
            var plan = new EnemyFleetPlanModel(jobs);
            plan.Evaluate(0f, 0f, units);

            Assert.That(plan.IsCheapGradeWaiting(Pelta, 1000000f, ROOM, betterGradeWaits, out FleetJob job,
                out UnitTypeId better), Is.EqualTo(expected));
            if (expected)
            {
                Assert.That(job, Is.EqualTo(FleetJob.Line));
                Assert.That(better, Is.EqualTo(Arquitens));
            }
        }

        // Telemetry (fleetPlan betterBlocked): the better entry a Cheap pick was taken instead of is named while it is
        // offered and in reach, also when it cannot be queued now; out of reach or locked there is none.
        [TestCase(true, 5, 100f, true, TestName = "PassedBetterEntry_BusyInReach_IsNamed")]
        [TestCase(false, 5, 10f, false, TestName = "PassedBetterEntry_OutOfReach_IsNone")]
        [TestCase(false, 2, 100f, false, TestName = "PassedBetterEntry_Locked_IsNone")]
        public void PassedBetterEntry_NamesTheBetterUnitACheapPickWasTakenInsteadOf(bool busy, int level,
            float incomePerSecond, bool expected)
        {
            const float MONEY = 2000f;
            var jobs = new TestFleetJobs { StandardWaitSeconds = 30f }
                .Add(FleetJob.Line, FleetJobGrade.Standard, Arquitens)
                .Add(FleetJob.Line, FleetJobGrade.Cheap, Pelta)
                .Count(FleetBudgetTier.Poor, FleetJob.Line, 1);
            TestFleetUnits units = Units();
            units.Level = level;
            if (busy)
            {
                units.Busy(Arquitens);
            }

            var plan = new EnemyFleetPlanModel(jobs);
            plan.Evaluate(0f, 0f, units);
            float reach = plan.GetGradeReach(MONEY, incomePerSecond, units.Level);
            // Under station pressure (no waiting for a better grade): only there is a Cheap pick taken beside a busy
            // better entry in reach (Run H).
            Assume.That(Select(plan, units, out FleetPlanPick pick, MONEY, reach: reach, waitForRoom: false), Is.True);
            Assume.That(pick.Unit, Is.EqualTo(Pelta));

            bool named = plan.TryGetPassedBetterEntry(pick.Job, units, MONEY, reach, out UnitTypeId better);

            Assert.That(named, Is.EqualTo(expected));
            if (expected)
            {
                Assert.That(better, Is.EqualTo(Arquitens));
            }
        }

        // Picks outside the plan ask the same rule: a unit whose best own grade is Cheap waits while every job it holds
        // has a better entry in reach. One job without one (here Artillery) keeps it buyable; so does a better own grade.
        [TestCase(false, false, true, TestName = "CheapGradeWaiting_BetterEntryInReach_Waits")]
        [TestCase(true, false, false, TestName = "CheapGradeWaiting_OneJobWithoutABetterEntry_DoesNotWait")]
        [TestCase(false, true, false, TestName = "CheapGradeWaiting_UnitWithABetterOwnGrade_DoesNotWait")]
        public void CheapGradeWaiting_FollowsTheUnitsJobs(bool secondCheapJob, bool standardElsewhere, bool expected)
        {
            var jobs = new TestFleetJobs { StandardWaitSeconds = 30f }
                .Add(FleetJob.Line, FleetJobGrade.Standard, Arquitens)
                .Add(FleetJob.Line, FleetJobGrade.Cheap, Pelta)
                .Count(FleetBudgetTier.Poor, FleetJob.Line, 1);
            if (secondCheapJob)
            {
                jobs.Add(FleetJob.Artillery, FleetJobGrade.Cheap, Pelta);
            }

            if (standardElsewhere)
            {
                jobs.Add(FleetJob.Screen, FleetJobGrade.Standard, Pelta);
            }

            TestFleetUnits units = Units();
            var plan = new EnemyFleetPlanModel(jobs);
            plan.Evaluate(0f, 0f, units);

            bool waiting = plan.IsCheapGradeWaiting(Pelta, plan.GetGradeReach(2000f, 100f, units.Level), ROOM, true,
                out FleetJob job, out UnitTypeId better);

            Assert.That(waiting, Is.EqualTo(expected));
            if (expected)
            {
                Assert.That(job, Is.EqualTo(FleetJob.Line));
                Assert.That(better, Is.EqualTo(Arquitens));
            }

            Assert.That(plan.IsCheapGradeWaiting(Pelta, plan.GetGradeReach(2000f, 10f, units.Level), ROOM, true, out _,
                    out _),
                Is.False, "Out of reach the Cheap ship stays buyable.");
        }

        // Battle 20261209_223547, Republic minute 8.1: a HeavyDreadnought (Anchor Cheap, Support Quality) was bought by
        // the fallback beside a Tector in reach, with Support at 5 of 1. A better own grade in a full job does not keep
        // the unit buyable; one in a job that still takes ships does.
        [TestCase(1, true, TestName = "CheapGradeWaiting_BetterOwnGradeInAFullJob_Waits")]
        [TestCase(2, false, TestName = "CheapGradeWaiting_BetterOwnGradeInAnOpenJob_DoesNotWait")]
        public void CheapGradeWaiting_IgnoresABetterOwnGradeInAFullJob(int supportCount, bool expected)
        {
            var jobs = new TestFleetJobs { StandardWaitSeconds = 30f }
                .Add(FleetJob.Line, FleetJobGrade.Standard, Arquitens)
                .Add(FleetJob.Line, FleetJobGrade.Cheap, Pelta)
                .Add(FleetJob.Support, FleetJobGrade.Quality, Pelta)
                .Count(FleetBudgetTier.Poor, FleetJob.Line, 2)
                .Count(FleetBudgetTier.Poor, FleetJob.Support, supportCount);
            TestFleetUnits units = Units().Own(Pelta, 1);
            var plan = new EnemyFleetPlanModel(jobs);
            plan.Evaluate(0f, 0f, units);
            Assume.That(plan.GetFilled(FleetJob.Support), Is.EqualTo(1));

            bool waiting = plan.IsCheapGradeWaiting(Pelta, plan.GetGradeReach(2000f, 100f, units.Level), ROOM, true,
                out FleetJob job, out UnitTypeId better);

            Assert.That(waiting, Is.EqualTo(expected));
            if (expected)
            {
                Assert.That(job, Is.EqualTo(FleetJob.Line));
                Assert.That(better, Is.EqualTo(Arquitens));
            }
        }

        // D3 (battle 20261209_223547, Republic minute 30.7: a 3-capacity Pelta bought at 3 free capacity while the
        // 4-capacity Arquitens was in reach). A Cheap ship that fits does not beat a better ship of its job that is in
        // reach and only lacks room: the job is passed over, so another job that fits is picked; with none, the better
        // ship is the pick, marked as not fitting (kept until room frees). Under station pressure the Cheap ship is taken.
        [TestCase(true, false, 0, false, TestName = "Grade_BetterEntryOnlyLacksRoom_IsPickedAndWaitsForRoom")]
        [TestCase(true, true, 2, true, TestName = "Grade_BetterEntryOnlyLacksRoom_AnotherJobThatFitsIsPicked")]
        [TestCase(false, false, 1, true, TestName = "Grade_BetterEntryOnlyLacksRoom_UnderPressureTakesTheCheapShip")]
        public void Grade_BetterEntryOnlyLacksRoom_IsNotSteppedDownFrom(bool waitForRoom, bool fittingWingJob,
            int expectedIndex, bool expectedFits)
        {
            UnitTypeId[] expectedUnits = { Arquitens, Pelta, YWing };
            var jobs = new TestFleetJobs { StandardWaitSeconds = 30f }
                .Add(FleetJob.Line, FleetJobGrade.Standard, Arquitens)
                .Add(FleetJob.Line, FleetJobGrade.Cheap, Pelta)
                .Count(FleetBudgetTier.Poor, FleetJob.Line, 1);
            if (fittingWingJob)
            {
                jobs.Add(FleetJob.FighterCover, FleetJobGrade.Quality, YWing)
                    .Count(FleetBudgetTier.Poor, FleetJob.FighterCover, 1);
            }

            TestFleetUnits units = Units();
            var plan = new EnemyFleetPlanModel(jobs);
            plan.Evaluate(0f, 0f, units);
            int free = units.GetCapacity(Pelta);
            Assume.That(units.GetCapacity(Arquitens), Is.GreaterThan(free));
            Assume.That(units.GetCapacity(YWing), Is.LessThanOrEqualTo(free));

            Assert.That(Select(plan, units, out FleetPlanPick pick, 2000f, free, reach: 1000000f,
                waitForRoom: waitForRoom), Is.True);
            Assert.That(pick.Unit, Is.EqualTo(expectedUnits[expectedIndex]));
            Assert.That(pick.FitsCapacity, Is.EqualTo(expectedFits));
        }

        private static readonly UnitTypeId Isd = UnitTypeId.Ship(ShipType.ISDII);
        private static readonly UnitTypeId Devastator = UnitTypeId.Ship(ShipType.Devastator);
        private static readonly UnitTypeId Chimaera = UnitTypeId.Ship(ShipType.Chimaera);

        /// <summary>
        /// CapitalCarrier: a Quality ship and two Quality heroes; Line: a Cheap ship, count 2 so one owned Pelta keeps
        /// the wave at 1. Counts are the test's own.
        /// </summary>
        private static TestFleetJobs HeroJobs(int carrierCount) => new TestFleetJobs()
            .Add(FleetJob.CapitalCarrier, FleetJobGrade.Quality, Isd)
            .Add(FleetJob.CapitalCarrier, FleetJobGrade.Quality, Devastator)
            .Add(FleetJob.CapitalCarrier, FleetJobGrade.Quality, Chimaera)
            .Add(FleetJob.Line, FleetJobGrade.Cheap, Pelta)
            .Count(FleetBudgetTier.Poor, FleetJob.CapitalCarrier, carrierCount)
            .Count(FleetBudgetTier.Poor, FleetJob.Line, 2);

        private static TestFleetUnits HeroUnits() => Units()
            .Unit(Isd, 8000f, 10, 4)
            .Unit(Devastator, 12000f, 12, 4)
            .Unit(Chimaera, 12000f, 12, 4)
            .Hero(Devastator)
            .Hero(Chimaera);

        // Hero first (user 2026-12-09): a missing hero in reach is its job's pick before any other entry of any grade.
        [Test]
        public void HeroFirst_PicksTheHeroBeforeAQualityEntryOfItsJob()
        {
            TestFleetUnits units = HeroUnits();
            var plan = new EnemyFleetPlanModel(HeroJobs(1));
            plan.Evaluate(0f, 0f, units);

            Assert.That(Select(plan, units, out FleetPlanPick pick), Is.True);
            Assert.That(pick.Unit, Is.EqualTo(Devastator));
            Assert.That(pick.Job, Is.EqualTo(FleetJob.CapitalCarrier));
            Assert.That(plan.TryGetHeroWaiting(out _, out _, out _), Is.False);
        }

        // "Bought if possible": the missing hero opens its job at its target, at its fill limit and at tier count 0.
        [TestCase(1, 1, TestName = "HeroFirst_JobAtItsTarget_StillBuysTheHero")]
        [TestCase(2, 1, TestName = "HeroFirst_JobAtItsFillLimit_StillBuysTheHero")]
        [TestCase(0, 0, TestName = "HeroFirst_JobWithoutATierCount_StillBuysTheHero")]
        public void HeroFirst_AFullJobDoesNotHideItsHero(int ownedCarriers, int carrierCount)
        {
            TestFleetUnits units = HeroUnits().Own(Isd, ownedCarriers).Own(Pelta, 1);
            var plan = new EnemyFleetPlanModel(HeroJobs(carrierCount));
            plan.Evaluate(0f, 0f, units);

            Assert.That(Select(plan, units, out FleetPlanPick pick), Is.True);
            Assert.That(pick.Unit, Is.EqualTo(Devastator));
            Assert.That(plan.IsOpenFor(FleetJob.CapitalCarrier, Devastator), Is.True,
                "A kept hero pick stays open in a job at its target.");
            Assert.That(plan.IsOpenFor(FleetJob.CapitalCarrier, Isd), Is.EqualTo(ownedCarriers < carrierCount));
        }

        // Two heroes in one job: both are wanted, one after the other; the job is not satisfied after the first.
        [Test]
        public void HeroFirst_SecondHeroIsWanted_AfterTheFirstIsOwned()
        {
            TestFleetUnits units = HeroUnits().Own(Devastator, 1).Own(Pelta, 1);
            var plan = new EnemyFleetPlanModel(HeroJobs(1));
            plan.Evaluate(0f, 0f, units);

            Assert.That(Select(plan, units, out FleetPlanPick pick), Is.True);
            Assert.That(pick.Unit, Is.EqualTo(Chimaera));
            Assert.That(plan.IsOpenFor(FleetJob.CapitalCarrier, Devastator), Is.False, "The owned hero is not missing.");

            units.Own(Chimaera, 1);
            plan.Evaluate(0f, 0f, units);

            Assert.That(plan.IsOpenFor(FleetJob.CapitalCarrier, Chimaera), Is.False);
            Assert.That(Select(plan, units, out FleetPlanPick next) && next.Job == FleetJob.CapitalCarrier, Is.False,
                "With both heroes owned the carrier job stands at its fill limit and buys no extra ship.");
        }

        // A hero priced above the spend limit and the grade reach does not hold its job: its normal entry is bought.
        [Test]
        public void HeroFirst_HeroOutOfReach_BuysTheJobsNormalEntry_AndReportsIt()
        {
            TestFleetUnits units = HeroUnits();
            var plan = new EnemyFleetPlanModel(HeroJobs(1));
            plan.Evaluate(0f, 0f, units);

            Assert.That(Select(plan, units, out FleetPlanPick pick, 9000f), Is.True);
            Assert.That(pick.Unit, Is.EqualTo(Isd));
            Assert.That(plan.TryGetHeroWaiting(out FleetJob job, out UnitTypeId hero, out string reason), Is.True);
            Assert.That(job, Is.EqualTo(FleetJob.CapitalCarrier));
            Assert.That(hero, Is.EqualTo(Devastator));
            Assert.That(reason, Is.EqualTo(EnemyFleetPlanModel.HERO_WAITING_PRICE));
        }

        // A hero that is owned (alive or queued) is not ordered again; one that cannot be queued now does not hold the job.
        [TestCase(true, TestName = "HeroFirst_OwnedHeroes_AreNotOrderedAgain")]
        [TestCase(false, TestName = "HeroFirst_BusyHeroes_DoNotHoldTheJob")]
        public void HeroFirst_HeroNotOrderable_BuysTheJobsNormalEntry(bool owned)
        {
            // Line at its target: the open carrier job wins the pick.
            TestFleetUnits units = HeroUnits().Own(Pelta, 2);
            if (owned)
            {
                units.Own(Devastator, 1).Own(Chimaera, 1);
            }
            else
            {
                units.Busy(Devastator).Busy(Chimaera);
            }

            var plan = new EnemyFleetPlanModel(HeroJobs(3));
            plan.Evaluate(0f, 0f, units);

            Assert.That(Select(plan, units, out FleetPlanPick pick), Is.True);
            Assert.That(pick.Unit, Is.EqualTo(Isd));
            Assert.That(plan.TryGetHeroWaiting(out _, out _, out string reason), Is.EqualTo(!owned));
            if (!owned)
            {
                Assert.That(reason, Is.EqualTo(EnemyFleetPlanModel.HERO_WAITING_ORDER));
            }
        }

        // A hero that lacks only room holds its job away from station pressure (picked unfitting and kept); under
        // pressure the fitting entry is taken.
        [TestCase(true, ShipType.Devastator, false)]
        [TestCase(false, ShipType.ISDII, true)]
        public void HeroFirst_HeroLackingRoom_IsWaitedForAwayFromPressure(bool waitForRoom, ShipType expected,
            bool fits)
        {
            // Line at its fill limit: no other job fits the fitting pass.
            TestFleetUnits units = HeroUnits().Own(Pelta, 3);
            var plan = new EnemyFleetPlanModel(HeroJobs(1));
            plan.Evaluate(0f, 0f, units);

            Assert.That(Select(plan, units, out FleetPlanPick pick, free: 11, waitForRoom: waitForRoom), Is.True);
            Assert.That(pick.Unit, Is.EqualTo(UnitTypeId.Ship(expected)));
            Assert.That(pick.FitsCapacity, Is.EqualTo(fits));
        }

        // One owner: a cancelled Cheap order is never replaced by a hero ship (the plan's hero-first pick buys it).
        [Test]
        public void UpgradeEntry_IsNeverAHero()
        {
            var jobs = new TestFleetJobs()
                .Add(FleetJob.CapitalCarrier, FleetJobGrade.Quality, Devastator)
                .Add(FleetJob.CapitalCarrier, FleetJobGrade.Quality, Isd)
                .Count(FleetBudgetTier.Poor, FleetJob.CapitalCarrier, 1);
            TestFleetUnits units = HeroUnits();
            var plan = new EnemyFleetPlanModel(jobs);
            plan.Evaluate(0f, 0f, units);

            Assert.That(plan.TryGetUpgradeEntry(FleetJob.CapitalCarrier, units, _ => true, float.PositiveInfinity,
                out UnitTypeId better), Is.True);
            Assert.That(better, Is.EqualTo(Isd));
        }

        private static readonly UnitTypeId HomeOne = UnitTypeId.Ship(ShipType.HomeOne);

        // Run J ("bought if possible"): a missing hero in reach wins the job comparison, also against a job whose
        // need × weight scores far higher.
        [Test]
        public void HeroFirst_HeroJob_WinsAgainstAJobWithAHigherScore()
        {
            TestFleetUnits units = HeroUnits();
            var plan = new EnemyFleetPlanModel(HeroJobs(1).Count(FleetBudgetTier.Poor, FleetJob.Line, 6));
            plan.Evaluate(0f, 0f, units);
            float[] weights = NeutralWeights();
            weights[(int)FleetJob.Line] = 20f;
            weights[(int)FleetJob.CapitalCarrier] = 0.05f;

            Assert.That(Select(plan, units, out FleetPlanPick pick, weights: weights), Is.True);
            Assert.That(pick.Unit, Is.EqualTo(Devastator));
        }

        // Two jobs with a missing hero: the earlier hero entry wins, whatever the scores.
        [Test]
        public void HeroFirst_TwoJobsWithAHero_TheEarlierEntryWins()
        {
            var jobs = new TestFleetJobs()
                .Add(FleetJob.Anchor, FleetJobGrade.Quality, HomeOne)
                .Add(FleetJob.CapitalCarrier, FleetJobGrade.Quality, Devastator)
                .Count(FleetBudgetTier.Poor, FleetJob.Anchor, 1)
                .Count(FleetBudgetTier.Poor, FleetJob.CapitalCarrier, 4);
            TestFleetUnits units = HeroUnits().Unit(HomeOne, 12000f, 12, 4).Hero(HomeOne);
            var plan = new EnemyFleetPlanModel(jobs);
            plan.Evaluate(0f, 0f, units);
            float[] weights = NeutralWeights();
            weights[(int)FleetJob.CapitalCarrier] = 20f;

            Assert.That(Select(plan, units, out FleetPlanPick pick, weights: weights), Is.True);
            Assert.That(pick.Unit, Is.EqualTo(HomeOne));
        }

        // A hero that lacks only room holds the whole fitting pass away from station pressure: no other job's fitting
        // ship is bought into the room the hero waits for.
        [Test]
        public void HeroFirst_HeroLackingRoom_HoldsOtherJobsAwayFromPressure()
        {
            TestFleetUnits units = HeroUnits();
            var plan = new EnemyFleetPlanModel(HeroJobs(1).Count(FleetBudgetTier.Poor, FleetJob.Line, 6));
            plan.Evaluate(0f, 0f, units);
            Assume.That(units.GetCapacity(Devastator), Is.GreaterThan(11));
            Assume.That(units.GetCapacity(Pelta), Is.LessThanOrEqualTo(11));

            Assert.That(Select(plan, units, out FleetPlanPick pick, free: 11), Is.True);
            Assert.That(pick.Unit, Is.EqualTo(Devastator));
            Assert.That(pick.FitsCapacity, Is.False);
        }

        // Run J: a missing hero keeps the plan on although no template job is open (its job has tier count 0).
        [Test]
        public void HasOpenJobs_MissingHero_KeepsThePlanOn_UntilOwned()
        {
            var jobs = new TestFleetJobs()
                .Add(FleetJob.CapitalCarrier, FleetJobGrade.Quality, Devastator)
                .Count(FleetBudgetTier.Poor, FleetJob.CapitalCarrier, 0);
            TestFleetUnits units = HeroUnits();
            var plan = new EnemyFleetPlanModel(jobs);
            plan.Evaluate(0f, 0f, units);

            Assert.That(plan.HasOpenJobs, Is.True);
            Assert.That(plan.Wave, Is.EqualTo(1));
            Assert.That(Select(plan, units, out FleetPlanPick pick), Is.True);
            Assert.That(pick.Unit, Is.EqualTo(Devastator));

            units.Own(Devastator, 1);
            plan.Evaluate(0f, 0f, units);

            Assert.That(plan.HasOpenJobs, Is.False);
        }
    }
}
