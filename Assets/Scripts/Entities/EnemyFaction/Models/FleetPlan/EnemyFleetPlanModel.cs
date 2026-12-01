using System;
using System.Collections.Generic;
using EmpireAtWar.Entities.Units;
using EmpireAtWar.Mvc;

namespace EmpireAtWar.Entities.EnemyFaction.Models.FleetPlan
{
    /// <summary>
    /// Buys the AI fleet by jobs (anchor, carriers, line, artillery, screen, bombers, fighters) instead of round-robin
    /// over every unlocked type. The wave budget (money + income × <see cref="IFleetTemplates.WaveSeconds"/>) picks the
    /// richest template whose bill it pays; each pick fills the largest weighted job deficit with the best grade that is
    /// unlocked, payable and fits. A complete template starts the next wave. Nothing is stored between evaluations
    /// except the last result: a wiped fleet is a Poor fleet again as soon as its budget says so (D5, D8).
    /// </summary>
    public sealed class EnemyFleetPlanModel : Model
    {
        /// <summary>
        /// Fixed weight of the <see cref="FleetJob.Screen"/> job. Ship lasers and point defense stop few bombers
        /// (2026-12-01 battle: 44 Diamonds killed 12 wings), so the job is filled last and never raised.
        /// </summary>
        public const float SCREEN_JOB_WEIGHT = 0.5f;

        private static readonly FleetJob[] _jobs = (FleetJob[])Enum.GetValues(typeof(FleetJob));
        private static readonly FleetJobGrade[] _grades = (FleetJobGrade[])Enum.GetValues(typeof(FleetJobGrade));

        private readonly IFleetTemplates _templates;
        private readonly FleetJobEntry[] _entries;
        /// <summary>Units with an entry that is not <see cref="FleetJobGrade.LastResort"/>: their own job.</summary>
        private readonly HashSet<UnitTypeId> _hasOwnJob = new HashSet<UnitTypeId>();
        private readonly int[] _filled = new int[_jobs.Length];

        public static int JobCount => _jobs.Length;

        public FleetBudgetTier Tier { get; private set; }
        /// <summary>1 + complete copies of the template the fleet owns.</summary>
        public int Wave { get; private set; } = 1;
        public float Budget { get; private set; }
        /// <summary>A job of the current template has an offered unit; false → production keeps its old choice path.</summary>
        public bool HasOpenJobs { get; private set; }

        public EnemyFleetPlanModel(IFleetJobs jobs)
        {
            _templates = jobs.Templates;
            _entries = new FleetJobEntry[jobs.Entries.Count];
            for (int i = 0; i < _entries.Length; i++)
            {
                _entries[i] = jobs.Entries[i];
                if (_entries[i].Grade != FleetJobGrade.LastResort) _hasOwnJob.Add(_entries[i].Unit);
            }
        }

        public float WaveSeconds => _templates.WaveSeconds;

        /// <summary>Template count × wave; the <see cref="FleetJob.SuperHeavy"/> job joins once one full wave stands.</summary>
        public int GetTarget(FleetJob job) =>
            _templates.GetCount(Tier, job) * (job == FleetJob.SuperHeavy ? Wave - 1 : Wave);

        public int GetFilled(FleetJob job) => _filled[(int)job];

        public int GetDeficit(FleetJob job) => Math.Max(0, GetTarget(job) - GetFilled(job));

        /// <summary>Wings the current wave wants: bomber and fighter jobs together.</summary>
        public int WingTarget => GetTarget(FleetJob.BomberStrike) + GetTarget(FleetJob.FighterCover);

        public float GetBudget(float money, float incomePerSecond) => money + incomePerSecond * WaveSeconds;

        /// <summary>
        /// The richest tier whose bill at the best offered grades fits <paramref name="budget"/> and buys something;
        /// else Poor.
        /// </summary>
        public FleetBudgetTier SelectTier(float budget, IFleetUnitStatus units)
        {
            for (FleetBudgetTier tier = FleetBudgetTier.Rich; tier > FleetBudgetTier.Poor; tier--)
            {
                float bill = GetBill(tier, units);
                if (bill > 0f && bill <= budget) return tier;
            }
            return FleetBudgetTier.Poor;
        }

        /// <summary>
        /// One wave of <paramref name="tier"/>: count × price of each job's best offered entry. The optional
        /// <see cref="FleetJob.SuperHeavy"/> job and jobs with nothing offered add nothing.
        /// </summary>
        public float GetBill(FleetBudgetTier tier, IFleetUnitStatus units)
        {
            float bill = 0f;
            foreach (FleetJob job in _jobs)
            {
                int count = _templates.GetCount(tier, job);
                if (job == FleetJob.SuperHeavy || count == 0 ||
                    !TryGetBestEntry(job, tier, units, float.PositiveInfinity, int.MaxValue, false, out FleetJobEntry entry))
                    continue;
                bill += count * units.GetPrice(entry.Unit);
            }
            return bill;
        }

        /// <summary>
        /// Picks the tier from the budget, counts every job and the wave. Call before reading targets. Every job with
        /// an offered unit holds the wave, also while its units cannot be queued right now: a busy job that dropped out
        /// let the other jobs run waves ahead (2026-12-01 battle: 10 screens wanted with 1 of 5 anchors).
        /// </summary>
        public void Evaluate(float money, float incomePerSecond, IFleetUnitStatus units)
        {
            Budget = GetBudget(money, incomePerSecond);
            Tier = SelectTier(Budget, units);
            int wave = int.MaxValue;
            HasOpenJobs = false;
            foreach (FleetJob job in _jobs)
            {
                _filled[(int)job] = CountFilled(job, Tier, units);
                int count = _templates.GetCount(Tier, job);
                if (job == FleetJob.SuperHeavy || count == 0 ||
                    !TryGetBestEntry(job, Tier, units, float.PositiveInfinity, int.MaxValue, false, out _))
                    continue;
                HasOpenJobs = true;
                wave = Math.Min(wave, _filled[(int)job] / count + 1);
            }
            Wave = HasOpenJobs ? wave : 1;
        }

        /// <summary>
        /// The next unit after <see cref="Evaluate"/>: the largest deficit share × <paramref name="jobWeights"/> whose
        /// job has an entry payable within <paramref name="spendLimit"/> that fits <paramref name="freeCapacity"/>.
        /// A <see cref="FleetJob.SuperHeavy"/> entry needs to fit only after the loss of the largest own ship (it is
        /// saved for meanwhile). With nothing that fits, the same choice ignoring free capacity, marked as not fitting:
        /// the unit cap rules decide.
        /// </summary>
        /// <param name="jobWeights">Per <see cref="FleetJob"/> index; 1 is neutral.</param>
        public bool TrySelect(IFleetUnitStatus units, float spendLimit, int freeCapacity, int largestOwnCapacity,
            IReadOnlyList<float> jobWeights, bool allowShips, bool allowWings, out FleetPlanPick pick)
        {
            return TrySelect(units, spendLimit, freeCapacity, largestOwnCapacity, jobWeights, allowShips, allowWings,
                       freeCapacity, out pick) ||
                   TrySelect(units, spendLimit, freeCapacity, largestOwnCapacity, jobWeights, allowShips, allowWings,
                       int.MaxValue, out pick);
        }

        /// <summary>
        /// <see cref="TrySelect(IFleetUnitStatus, float, int, int, IReadOnlyList{float}, bool, bool, out FleetPlanPick)"/>
        /// against the targets of the next wave, for a fleet whose money piles up while nothing of the current wave can
        /// be queued (2026-12-01 20:00 battle: 52k held with three open ship jobs, all build lines busy). The wave
        /// itself does not change.
        /// </summary>
        public bool TrySelectNextWave(IFleetUnitStatus units, float spendLimit, int freeCapacity, int largestOwnCapacity,
            IReadOnlyList<float> jobWeights, bool allowShips, bool allowWings, out FleetPlanPick pick)
        {
            Wave++;
            bool found = TrySelect(units, spendLimit, freeCapacity, largestOwnCapacity, jobWeights, allowShips,
                allowWings, out pick);
            Wave--;
            return found;
        }

        private bool TrySelect(IFleetUnitStatus units, float spendLimit, int freeCapacity, int largestOwnCapacity,
            IReadOnlyList<float> jobWeights, bool allowShips, bool allowWings, int capacityLimit, out FleetPlanPick pick)
        {
            pick = default;
            bool found = false;
            float bestScore = 0f;
            foreach (FleetJob job in _jobs)
            {
                if (!IsAllowed(job, allowShips, allowWings)) continue;
                int deficit = GetDeficit(job);
                if (deficit == 0) continue;
                float score = deficit / (float)GetTarget(job) * jobWeights[(int)job];
                int limit = job == FleetJob.SuperHeavy ? freeCapacity + largestOwnCapacity : capacityLimit;
                if (found && score <= bestScore ||
                    !TryGetBestEntry(job, Tier, units, spendLimit, limit, true, out FleetJobEntry entry)) continue;
                pick = new FleetPlanPick(job, entry.Grade, entry.Unit, units.GetCapacity(entry.Unit) <= freeCapacity);
                bestScore = score;
                found = true;
            }
            return found;
        }

        /// <summary>
        /// Raises every job <paramref name="unit"/> holds an own grade in (not last resort) to at least
        /// <paramref name="weight"/>; <paramref name="jobWeights"/> is indexed by <see cref="FleetJob"/>.
        /// </summary>
        public void RaiseJobWeight(UnitTypeId unit, float weight, float[] jobWeights)
        {
            foreach (FleetJobEntry entry in _entries)
                if (entry.Grade != FleetJobGrade.LastResort && entry.Unit.Equals(unit))
                    jobWeights[(int)entry.Job] = Math.Max(jobWeights[(int)entry.Job], weight);
        }

        /// <summary>
        /// Bombers are answered with fighters and interceptors, not screen ships: a counter weight raised on
        /// <see cref="FleetJob.Screen"/> moves to <see cref="FleetJob.FighterCover"/> and Screen drops to
        /// <see cref="SCREEN_JOB_WEIGHT"/>. Call after the last <see cref="RaiseJobWeight"/>.
        /// </summary>
        public static void PreferFightersOverScreen(float[] jobWeights)
        {
            jobWeights[(int)FleetJob.FighterCover] =
                Math.Max(jobWeights[(int)FleetJob.FighterCover], jobWeights[(int)FleetJob.Screen]);
            jobWeights[(int)FleetJob.Screen] = SCREEN_JOB_WEIGHT;
        }

        private static bool IsAllowed(FleetJob job, bool allowShips, bool allowWings) =>
            job.IsWing() ? allowWings : allowShips;

        /// <summary>
        /// Step-down: the first grade from Quality with an entry within the price and capacity limits that can be queued
        /// now (<paramref name="orderableNow"/>) or is offered at all; among several, the one owned least. <see cref="FleetJobGrade.LastResort"/> only when <see cref="IsLastResortOpen"/>.
        /// </summary>
        private bool TryGetBestEntry(FleetJob job, FleetBudgetTier tier, IFleetUnitStatus units, float spendLimit,
            int capacityLimit, bool orderableNow, out FleetJobEntry best)
        {
            best = default;
            bool lastResortOpen = IsLastResortOpen(job, tier, units);
            foreach (FleetJobGrade grade in _grades)
            {
                if (grade == FleetJobGrade.LastResort && !lastResortOpen) return false;
                bool found = false;
                int bestOwned = int.MaxValue;
                foreach (FleetJobEntry entry in _entries)
                {
                    if (entry.Job != job || entry.Grade != grade ||
                        !(orderableNow ? units.CanOrder(entry.Unit) : units.IsOffered(entry.Unit)) ||
                        units.GetPrice(entry.Unit) > spendLimit || units.GetCapacity(entry.Unit) > capacityLimit)
                        continue;
                    int owned = units.GetOwned(entry.Unit);
                    if (found && owned >= bestOwned) continue;
                    best = entry;
                    bestOwned = owned;
                    found = true;
                }
                if (found) return true;
            }
            return false;
        }

        /// <summary>A Poor fleet, or a job with no unlocked entry of its own grades (D6), takes its last-resort units.</summary>
        private bool IsLastResortOpen(FleetJob job, FleetBudgetTier tier, IFleetUnitStatus units)
        {
            if (tier == FleetBudgetTier.Poor) return true;
            foreach (FleetJobEntry entry in _entries)
                if (entry.Job == job && entry.Grade != FleetJobGrade.LastResort && units.IsUnlocked(entry.Unit))
                    return false;
            return true;
        }

        /// <summary>
        /// Owned units of the job's entries. A last-resort unit counts here only while last resort is open, unless it
        /// has no job of its own; it always counts for its own job too. Wing jobs add the hangar wings (D4).
        /// </summary>
        private int CountFilled(FleetJob job, FleetBudgetTier tier, IFleetUnitStatus units)
        {
            bool lastResortOpen = IsLastResortOpen(job, tier, units);
            int filled = job.IsWing() ? units.GetHangarWings(job) : 0;
            foreach (FleetJobEntry entry in _entries)
                if (entry.Job == job && (entry.Grade != FleetJobGrade.LastResort || lastResortOpen ||
                                         !_hasOwnJob.Contains(entry.Unit)))
                    filled += units.GetOwned(entry.Unit);
            return filled;
        }
    }
}
