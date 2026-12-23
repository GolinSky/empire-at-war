using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Core;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Buys the AI fleet by jobs (anchor, carriers, line, artillery, screen, bombers, fighters) instead of round-robin
    /// over every unlocked type. The wave budget (money + income × <see cref="IFleetTemplates.WaveSeconds"/>) picks the
    /// richest template whose bill it pays. The template is a direction, not a rule (user 2026-12-01): each pick takes
    /// the best score of need × counter weight × faction doctrine × hull strength, with the best grade that is
    /// unlocked, payable and fits; a full ship job stays buyable at a low need below the job fill limit. A complete template starts the next wave. Nothing is stored between evaluations
    /// except the last result: a wiped fleet is a Poor fleet again as soon as its budget says so (D5, D8).
    /// One ship may hold own grades in several jobs and counts in each (Gladiator: carrier and artillery); the slots it
    /// saves go to Anchor, else Line, and full carrier and artillery jobs buy extras only once Anchor and Line are
    /// filled a lot (user 2026-12-07).
    /// </summary>
    public sealed class EnemyFleetPlanModel : Model
    {
        /// <summary>
        /// Need of a ship job that is full or has no count in the tier, shrinking as it overfills; 0 from
        /// <see cref="JOB_FILL_LIMIT"/> on. It keeps the fleet mixed and lets a Poor fleet buy a capital it can pay for
        /// (2026-12-01 22:00: no ISD in 721 Poor decisions).
        /// </summary>
        public const float FULL_JOB_NEED = 0.25f;

        /// <summary>Hull factor of every wing; a ship's is √(price ÷ dearest payable ship), at most 1.</summary>
        public const float WING_HULL_FACTOR = 0.7f;
        /// <summary>Value-per-credit share inside which two job entries tie and the fewer-owned one is taken.</summary>
        public const float VALUE_TIE_SHARE = 0.1f;
        /// <summary>
        /// Anchor and Line count as filled a lot at this share of their target; until both are, a full carrier or
        /// artillery job buys no extra ship (user 2026-12-07: firepower first, then carriers and artillery).
        /// </summary>
        public const float FIREPOWER_FILLED_SHARE = 1.5f;
        /// <summary>
        /// A ship job that holds this share of its target buys no more ships: the plan's own pick gives it no need, and
        /// picks outside the plan (counter, balance, fitting, capital and surplus) skip it; a job with target 0 takes one
        /// ship (user 2026-12-08, D4). Exempt: a critical station's defenders, wings and heroes.
        /// </summary>
        public const float JOB_FILL_LIMIT = 1.5f;
        /// <summary><c>heroWaiting</c> reason: the missing hero costs more than the spend limit and the grade reach.</summary>
        public const string HERO_WAITING_PRICE = "price";
        /// <summary><c>heroWaiting</c> reason: the missing hero is in reach but cannot be queued now.</summary>
        public const string HERO_WAITING_ORDER = "order";

        private static readonly FleetJob[] _jobs = (FleetJob[])Enum.GetValues(typeof(FleetJob));
        private static readonly FleetJobGrade[] _grades = (FleetJobGrade[])Enum.GetValues(typeof(FleetJobGrade));

        private readonly IFleetTemplates _templates;
        private readonly FleetJobEntry[] _entries;
        /// <summary>Units with an entry that is not <see cref="FleetJobGrade.LastResort"/>: their own job.</summary>
        private readonly HashSet<UnitTypeId> _hasOwnJob = new HashSet<UnitTypeId>();
        private readonly int[] _filled = new int[_jobs.Length];
        private readonly float[] _doctrine = new float[_jobs.Length];
        private readonly FleetJobEntry[] _jobEntries = new FleetJobEntry[_jobs.Length];
        private readonly float[] _jobNeeds = new float[_jobs.Length];
        /// <summary>Per job in the last selection: its hero-first entry's index in the entry list, -1 for none.</summary>
        private readonly int[] _jobHeroOrder = new int[_jobs.Length];
        /// <summary>Per unit with own grades in two or more ship jobs: those jobs (user 2026-12-07: one ship, several jobs).</summary>
        private readonly Dictionary<UnitTypeId, List<FleetJob>> _sharedJobs = new Dictionary<UnitTypeId, List<FleetJob>>();
        /// <summary>Template slots the owned multi-job ships fill beyond one each; the firepower job buys them.</summary>
        private int _sharedSlots;
        /// <summary>Anchor while an Anchor ship is offered; else Line.</summary>
        private FleetJob _sharedSlotJob = FleetJob.Anchor;
        private bool _firepowerFilled;
        /// <summary>Anchor and CapitalCarrier stand at their targets: the SuperHeavy job counts.</summary>
        private bool _superHeavyOpen;
        /// <summary>Super-heavy types that can still be bought (offered now).</summary>
        private int _superHeavyRoom;
        /// <summary>The unit status of the last <see cref="Evaluate"/>: live, read by <see cref="IsCheapGradeWaiting"/>.</summary>
        private IFleetUnitStatus _units;
        /// <summary>The first ship job the last selection passed over for a busy better entry (telemetry).</summary>
        private bool _hasBusyPassed;
        private FleetJob _busyPassedJob;
        private UnitTypeId _busyPassedCheap;
        private UnitTypeId _busyPassedBetter;
        /// <summary>The first missing hero the last selection could not pick: out of reach or busy (telemetry).</summary>
        private bool _hasHeroWaiting;
        private FleetJob _heroWaitingJob;
        private UnitTypeId _heroWaitingUnit;
        private string _heroWaitingReason;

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
            foreach (FleetJob job in _jobs)
            {
                _doctrine[(int)job] = jobs.GetDoctrine(job);
            }

            _entries = new FleetJobEntry[jobs.Entries.Count];
            var ownShipJobs = new Dictionary<UnitTypeId, List<FleetJob>>();
            for (int i = 0; i < _entries.Length; i++)
            {
                _entries[i] = jobs.Entries[i];
                if (_entries[i].Grade == FleetJobGrade.LastResort)
                {
                    continue;
                }

                _hasOwnJob.Add(_entries[i].Unit);
                if (_entries[i].Job.IsWing())
                {
                    continue;
                }

                if (!ownShipJobs.TryGetValue(_entries[i].Unit, out List<FleetJob> unitJobs))
                {
                    ownShipJobs.Add(_entries[i].Unit, unitJobs = new List<FleetJob>());
                }

                unitJobs.Add(_entries[i].Job);
            }
            foreach (KeyValuePair<UnitTypeId, List<FleetJob>> unit in ownShipJobs)
            {
                if (unit.Value.Count > 1)
                {
                    _sharedJobs.Add(unit.Key, unit.Value);
                }
            }
        }

        public float WaveSeconds => _templates.WaveSeconds;

        /// <summary>The job's target after <see cref="Evaluate"/>, shared slots on Anchor (or Line) included.</summary>
        public int GetTarget(FleetJob job) => GetTarget(job, _sharedSlotJob);

        /// <summary>
        /// Template count × wave, plus the <see cref="_sharedSlots"/> on <paramref name="sharedSlotJob"/>;
        /// <see cref="FleetJob.SuperHeavy"/> follows <see cref="GetSuperHeavyTarget"/>; a flat job is the count itself.
        /// </summary>
        private int GetTarget(FleetJob job, FleetJob sharedSlotJob) =>
            job == FleetJob.SuperHeavy ? GetSuperHeavyTarget()
            : job.IsFlat() ? _templates.GetCount(Tier, job)
            : _templates.GetCount(Tier, job) * Wave + (job == sharedSlotJob ? _sharedSlots : 0);

        /// <summary>
        /// Count × wave from wave 1 once the Anchor and CapitalCarrier jobs stand at their targets (user 2026-12-08:
        /// dreadnoughts break stations; until then 0, so the first anchors get the money). Capped at what can still be
        /// bought, owned plus one per offered super-heavy type (each is bought once: <c>MaxCount</c> 1), so a count no
        /// unit can fill never stays an open job.
        /// </summary>
        private int GetSuperHeavyTarget() =>
            _superHeavyOpen
                ? Math.Min(_templates.GetCount(Tier, FleetJob.SuperHeavy) * Wave,
                    _filled[(int)FleetJob.SuperHeavy] + _superHeavyRoom)
                : 0;

        public int GetFilled(FleetJob job) => _filled[(int)job];

        public int GetDeficit(FleetJob job) => Math.Max(0, GetTarget(job) - GetFilled(job));

        /// <summary>
        /// After <see cref="Evaluate"/>: every ship job the unit holds an own grade in (its last-resort jobs when it has
        /// none) is at its fill limit (<see cref="IsAtFillLimit"/>), owned counted as the plan counts them. One open job
        /// keeps the unit buyable: a full Support job does not block a Dauntless bought for Line. The out values name the
        /// first full job, for the row. Units the job list does not name and wing jobs are never full.
        /// </summary>
        public bool IsFallbackJobFull(UnitTypeId unit, out FleetJob job, out int filled, out int target)
        {
            job = default;
            filled = 0;
            target = 0;
            if (!FleetJobExtensions.TryGetFirstJob(_entries, unit, out FleetJobEntry first) || first.Job.IsWing())
            {
                return false;
            }

            // A unit with an own job is judged by its own jobs only; one with none by its last-resort jobs.
            bool ownJobsOnly = first.Grade != FleetJobGrade.LastResort;
            bool full = false;
            foreach (FleetJobEntry entry in _entries)
            {
                if (!entry.Unit.Equals(unit) || entry.Job.IsWing() ||
                    ownJobsOnly && entry.Grade == FleetJobGrade.LastResort)
                {
                    continue;
                }

                int jobFilled = GetFilled(entry.Job);
                int jobTarget = GetTarget(entry.Job);
                if (!IsAtFillLimit(entry.Job, jobFilled, jobTarget))
                {
                    return false;
                }

                if (!full)
                {
                    job = entry.Job;
                    filled = jobFilled;
                    target = jobTarget;
                    full = true;
                }
            }

            return full;
        }

        /// <summary>
        /// After <see cref="Evaluate"/>, for picks outside the plan: <paramref name="unit"/>'s best own grade (wing and
        /// last-resort entries aside) among the jobs that still take ships (a better own grade in a job at its fill
        /// limit does not count) is Cheap, and every job it holds one in has a Quality or Standard entry that can be
        /// queued now, fits <paramref name="freeCapacity"/> and costs at most <paramref name="gradeReach"/>
        /// (<see cref="GetGradeReach"/>), or, with <paramref name="betterGradeWaits"/> (no station pressure), has such an
        /// entry that is busy right now (<see cref="TryGetBusyBetterEntry"/>): the same rule as the plan's own step-down.
        /// The out values name the first such job and its better unit. Units the job list does not name are never waiting.
        /// </summary>
        public bool IsCheapGradeWaiting(UnitTypeId unit, float gradeReach, int freeCapacity, bool betterGradeWaits,
            out FleetJob job, out UnitTypeId better)
        {
            job = default;
            better = default;
            bool waiting = false;
            foreach (FleetJobEntry entry in _entries)
            {
                if (!entry.Unit.Equals(unit) || entry.Job.IsWing() || entry.Grade == FleetJobGrade.LastResort)
                {
                    continue;
                }

                // A better own grade keeps the unit buyable only in a job that still takes ships: battle
                // 20261209_223547, Republic minute 8.1, the fallback bought a HeavyDreadnought (Anchor Cheap) beside a
                // Tector in reach because its Support Quality entry counted, with Support at 5 of 1.
                if (entry.Grade != FleetJobGrade.Cheap)
                {
                    if (IsAtFillLimit(entry.Job, GetFilled(entry.Job), GetTarget(entry.Job)))
                    {
                        continue;
                    }

                    return false;
                }

                // A job with no better entry in reach keeps the unit buyable. The bank pays nothing here (negative
                // infinity), so only the better grades can be found, against the reach. Run H: a better entry in reach
                // that is busy right now holds the Cheap unit too, except under station pressure.
                UnitTypeId betterUnit;
                if (TryGetBestEntry(entry.Job, Tier, _units, float.NegativeInfinity, gradeReach, freeCapacity, true,
                        out FleetJobEntry betterEntry))
                {
                    betterUnit = betterEntry.Unit;
                }
                else if (!betterGradeWaits || !TryGetBusyBetterEntry(entry.Job, _units, float.NegativeInfinity,
                             gradeReach, out betterUnit))
                {
                    return false;
                }

                if (!waiting)
                {
                    job = entry.Job;
                    better = betterUnit;
                    waiting = true;
                }
            }

            return waiting;
        }

        /// <summary>
        /// After <see cref="Evaluate"/>, Run H: a queued order of <paramref name="unit"/> is outdated when the unit holds
        /// no Quality or Standard own grade in a ship job that still takes ships (below its fill limit), and holds a Cheap
        /// or last-resort entry in a ship job. The out values name that job (a Cheap entry before a last-resort one) and
        /// the grade. Units the job list does not name are never outdated.
        /// </summary>
        public bool IsOutdatedOrder(UnitTypeId unit, out FleetJob job, out FleetJobGrade grade)
        {
            job = default;
            grade = default;
            bool found = false;
            foreach (FleetJobEntry entry in _entries)
            {
                if (!entry.Unit.Equals(unit) || entry.Job.IsWing())
                {
                    continue;
                }

                if (IsBetterThanCheap(entry.Job, entry.Grade))
                {
                    if (!IsAtFillLimit(entry.Job, GetFilled(entry.Job), GetTarget(entry.Job)))
                    {
                        return false;
                    }

                    continue;
                }

                if (!found || grade == FleetJobGrade.LastResort && entry.Grade == FleetJobGrade.Cheap)
                {
                    job = entry.Job;
                    grade = entry.Grade;
                    found = true;
                }
            }

            return found;
        }

        /// <summary>
        /// Run H: the best Quality, else Standard, entry of ship job <paramref name="job"/> that is offered, that
        /// <paramref name="canQueue"/> accepts and costs at most <paramref name="priceLimit"/>; among several, the best
        /// value per credit, then the fewest owned (as the step-down picks).
        /// </summary>
        public bool TryGetUpgradeEntry(FleetJob job, IFleetUnitStatus units, Predicate<UnitTypeId> canQueue,
            float priceLimit, out UnitTypeId better)
        {
            better = default;
            foreach (FleetJobGrade grade in _grades)
            {
                if (!IsBetterThanCheap(job, grade))
                {
                    continue;
                }

                bool found = false;
                int bestOwned = int.MaxValue;
                float bestValue = 0f;
                foreach (FleetJobEntry entry in _entries)
                {
                    // Hero ships have one owner, the plan's hero-first pick: never bought in place of a cancelled order.
                    if (entry.Job != job || entry.Grade != grade || !units.IsOffered(entry.Unit) ||
                        units.IsHero(entry.Unit) || units.GetPrice(entry.Unit) > priceLimit || !canQueue(entry.Unit))
                    {
                        continue;
                    }

                    int owned = units.GetOwned(entry.Unit);
                    float value = units.GetCombatValue(entry.Unit) / Math.Max(1f, units.GetPrice(entry.Unit));
                    if (found && !IsBetterEntry(value, owned, bestValue, bestOwned))
                    {
                        continue;
                    }

                    better = entry.Unit;
                    bestOwned = owned;
                    bestValue = value;
                    found = true;
                }

                if (found)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The job holds at least <see cref="JOB_FILL_LIMIT"/> × its target (at least one ship for target 0); a flat job
        /// (<see cref="FleetJobExtensions.IsFlat"/>) its target itself: no ship of it is bought, by the plan or outside it.
        /// </summary>
        private static bool IsAtFillLimit(FleetJob job, int filled, int target) =>
            job.IsFlat() ? filled >= target : filled >= Math.Max(1f, target * JOB_FILL_LIMIT);

        /// <summary>Wings the current wave wants: bomber and fighter jobs together.</summary>
        public int WingTarget => GetTarget(FleetJob.BomberStrike) + GetTarget(FleetJob.FighterCover);

        public float GetBudget(float money, float incomePerSecond) => money + incomePerSecond * WaveSeconds;

        /// <summary>
        /// What a ship job's better grades may cost (D3, user 2026-12-09): money + income × the wait for a better grade,
        /// <see cref="IFleetTemplates.StandardWaitSecondsLate"/> from <see cref="IFleetTemplates.LateStationLevel"/> on,
        /// else <see cref="IFleetTemplates.StandardWaitSeconds"/>. A Cheap entry is taken only when no Quality or
        /// Standard entry of its job is within it.
        /// </summary>
        public float GetGradeReach(float money, float incomePerSecond, int stationLevel) =>
            money + incomePerSecond * (stationLevel >= _templates.LateStationLevel
                ? _templates.StandardWaitSecondsLate : _templates.StandardWaitSeconds);

        /// <summary>
        /// The Cheap entry <paramref name="pick"/>'s job would step down to with only <paramref name="spendLimit"/>
        /// (no grade reach): the unit a Quality or Standard pick above the spend limit is waited for instead of. False
        /// when the spend limit alone reaches a better grade or nothing.
        /// </summary>
        public bool TryGetSkippedCheap(FleetPlanPick pick, IFleetUnitStatus units, float spendLimit, int freeCapacity,
            out UnitTypeId cheap)
        {
            cheap = default;
            if (!TryGetBestEntry(pick.Job, Tier, units, spendLimit, spendLimit,
                    pick.FitsCapacity ? freeCapacity : int.MaxValue, true, out FleetJobEntry entry) ||
                entry.Grade != FleetJobGrade.Cheap)
            {
                return false;
            }

            cheap = entry.Unit;
            return true;
        }

        /// <summary>
        /// Telemetry (<c>fleetPlan</c> row <c>betterBlocked</c>): the best Quality or Standard entry of a ship job that is
        /// offered and priced within the larger of <paramref name="spendLimit"/> and <paramref name="gradeReach"/>,
        /// whether or not it can be queued now or fits: the unit a Cheap or last-resort pick of the job was taken
        /// instead of. False for wing jobs and when there is none.
        /// </summary>
        public bool TryGetPassedBetterEntry(FleetJob job, IFleetUnitStatus units, float spendLimit, float gradeReach,
            out UnitTypeId better)
        {
            better = default;
            if (job.IsWing() ||
                !TryGetBestEntry(job, Tier, units, spendLimit, gradeReach, int.MaxValue, false,
                    out FleetJobEntry entry) || !IsBetterThanCheap(job, entry.Grade))
            {
                return false;
            }

            better = entry.Unit;
            return true;
        }

        /// <summary>
        /// The richest tier whose bill at the best offered grades fits <paramref name="budget"/> and buys something;
        /// else Poor.
        /// </summary>
        public FleetBudgetTier SelectTier(float budget, IFleetUnitStatus units)
        {
            for (FleetBudgetTier tier = FleetBudgetTier.Rich; tier > FleetBudgetTier.Poor; tier--)
            {
                float bill = GetBill(tier, units);
                if (bill > 0f && bill <= budget)
                {
                    return tier;
                }
            }
            return FleetBudgetTier.Poor;
        }

        /// <summary>
        /// One wave of <paramref name="tier"/> in its cheapest form: count × price of each job's cheapest offered
        /// entry. The tier says how many units the budget carries; the grade of each unit follows the money at the pick.
        /// Priced at the best grade, a level 5 Empire wave cost 67k (Titan 25k, Xyston 20k) and the AI fell to Poor
        /// exactly when its best ships unlocked (2026-12-01 22:00). Jobs beside the wave
        /// (<see cref="FleetJobExtensions.IsBesideWave"/>) and jobs with nothing offered add nothing.
        /// </summary>
        public float GetBill(FleetBudgetTier tier, IFleetUnitStatus units)
        {
            float bill = 0f;
            foreach (FleetJob job in _jobs)
            {
                int count = _templates.GetCount(tier, job);
                if (job.IsBesideWave() || count == 0)
                {
                    continue;
                }

                bool lastResortOpen = IsLastResortOpen(job, tier, units);
                float cheapest = float.PositiveInfinity;
                foreach (FleetJobEntry entry in _entries)
                {
                    if (entry.Job == job && (entry.Grade != FleetJobGrade.LastResort || lastResortOpen) &&
                        units.IsOffered(entry.Unit))
                    {
                        cheapest = Math.Min(cheapest, units.GetPrice(entry.Unit));
                    }
                }

                if (!float.IsPositiveInfinity(cheapest))
                {
                    bill += count * cheapest;
                }
            }
            return bill;
        }

        /// <summary>
        /// Picks the tier from the budget, counts every job and the wave. Call before reading targets. Every job with
        /// an offered unit holds the wave (jobs beside the wave excepted), also while its units cannot be queued right
        /// now: a busy job that dropped out let the other jobs run waves ahead (2026-12-01 battle: 10 screens wanted
        /// with 1 of 5 anchors).
        /// </summary>
        public void Evaluate(float money, float incomePerSecond, IFleetUnitStatus units)
        {
            _units = units;
            Budget = GetBudget(money, incomePerSecond);
            Tier = SelectTier(Budget, units);
            int wave = int.MaxValue;
            bool hasWaveJobs = false;
            foreach (FleetJob job in _jobs)
            {
                _filled[(int)job] = CountFilled(job, Tier, units);
                int count = _templates.GetCount(Tier, job);
                if (job.IsBesideWave() || count == 0 ||
                    !TryGetBestEntry(job, Tier, units, float.PositiveInfinity, float.PositiveInfinity, int.MaxValue,
                        false, out _))
                {
                    continue;
                }

                hasWaveJobs = true;
                wave = Math.Min(wave, _filled[(int)job] / count + 1);
            }
            Wave = hasWaveJobs ? wave : 1;
            // Run J: a missing hero (offered, not owned) keeps the plan on also when no template job is open (tier
            // count 0 for its job), so the plan does not switch off with the hero unbought.
            HasOpenJobs = hasWaveJobs || HasMissingHero(units);
            _sharedSlots = CountSharedSlots(units);
            _sharedSlotJob = IsOffered(FleetJob.Anchor, units) ? FleetJob.Anchor : FleetJob.Line;
            _firepowerFilled = IsFilledALot(FleetJob.Anchor, units) && IsFilledALot(FleetJob.Line, units);
            _superHeavyRoom = CountOfferedUnits(FleetJob.SuperHeavy, units);
            _superHeavyOpen = IsTargetReached(FleetJob.Anchor, units) &&
                              IsTargetReached(FleetJob.CapitalCarrier, units);
        }

        /// <summary>An entry of the job list is a missing hero (<see cref="IsMissingHero"/>).</summary>
        private bool HasMissingHero(IFleetUnitStatus units)
        {
            foreach (FleetJobEntry entry in _entries)
            {
                if (IsMissingHero(entry, units))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The job stands at its target, or nothing of it is offered (a locked job must not hold it for ever).</summary>
        private bool IsTargetReached(FleetJob job, IFleetUnitStatus units) =>
            GetFilled(job) >= GetTarget(job) || !IsOffered(job, units);

        /// <summary>Distinct units of the job's entries (last resort only while open) that may be bought now.</summary>
        private int CountOfferedUnits(FleetJob job, IFleetUnitStatus units)
        {
            bool lastResortOpen = IsLastResortOpen(job, Tier, units);
            int count = 0;
            for (int i = 0; i < _entries.Length; i++)
            {
                if (!IsOfferedEntry(i, job, lastResortOpen, units))
                {
                    continue;
                }

                bool counted = false;
                for (int earlier = 0; earlier < i && !counted; earlier++)
                {
                    counted = _entries[earlier].Unit.Equals(_entries[i].Unit) &&
                              IsOfferedEntry(earlier, job, lastResortOpen, units);
                }

                if (!counted)
                {
                    count++;
                }
            }
            return count;
        }

        private bool IsOfferedEntry(int index, FleetJob job, bool lastResortOpen, IFleetUnitStatus units) =>
            _entries[index].Job == job && (_entries[index].Grade != FleetJobGrade.LastResort || lastResortOpen) &&
            units.IsOffered(_entries[index].Unit);

        /// <summary>
        /// Each owned ship counts in every job it holds an own grade in; one with N such jobs of the tier fills N − 1
        /// slots another ship would have filled. Those slots go to a firepower job, so the fleet does not shrink. A flat
        /// job's entry saves no slot: a Dauntless's Support entry adds no Anchor or Line slot.
        /// </summary>
        private int CountSharedSlots(IFleetUnitStatus units)
        {
            int slots = 0;
            foreach (KeyValuePair<UnitTypeId, List<FleetJob>> unit in _sharedJobs)
            {
                int owned = units.GetOwned(unit.Key);
                if (owned == 0)
                {
                    continue;
                }

                int jobsInTier = 0;
                foreach (FleetJob job in unit.Value)
                {
                    if (!job.IsFlat() && _templates.GetCount(Tier, job) > 0)
                    {
                        jobsInTier++;
                    }
                }

                if (jobsInTier > 1)
                {
                    slots += owned * (jobsInTier - 1);
                }
            }
            return slots;
        }

        private bool IsOffered(FleetJob job, IFleetUnitStatus units) =>
            TryGetBestEntry(job, Tier, units, float.PositiveInfinity, float.PositiveInfinity, int.MaxValue, false,
                out _);

        /// <summary>
        /// At least <see cref="FIREPOWER_FILLED_SHARE"/> of the target, or nothing of the job is offered (a locked
        /// Anchor must not hold carriers and artillery back for ever).
        /// </summary>
        private bool IsFilledALot(FleetJob job, IFleetUnitStatus units) =>
            GetFilled(job) >= (int)Math.Ceiling(GetTarget(job) * FIREPOWER_FILLED_SHARE) || !IsOffered(job, units);

        /// <summary>
        /// The next unit after <see cref="Evaluate"/>: the largest deficit share × <paramref name="jobWeights"/> whose
        /// job has an entry payable within <paramref name="spendLimit"/> that fits <paramref name="freeCapacity"/>; a
        /// ship job's Quality and Standard entries also within <paramref name="gradeReach"/> (Cheap only when none is).
        /// A <see cref="FleetJob.SuperHeavy"/> entry needs to fit only after the loss of the largest own ship (it is
        /// saved for meanwhile). With nothing that fits, the same choice ignoring free capacity, marked as not fitting:
        /// the unit cap rules decide.
        /// </summary>
        /// <param name="jobWeights">Per <see cref="FleetJob"/> index; 1 is neutral.</param>
        /// <param name="betterGradeWaits">
        /// A ship job does not step down to Cheap or last resort while a better entry in reach only lacks room (fitting
        /// pass, <see cref="IsBetterGradeWaitingForRoom"/>) or is busy right now (<see cref="TryGetBusyBetterEntry"/>):
        /// the job is passed over. False under station pressure, where a better ship that cannot be bought now is not
        /// waited for.
        /// </param>
        public bool TrySelect(IFleetUnitStatus units, float spendLimit, float gradeReach, int freeCapacity,
            int largestOwnCapacity, IReadOnlyList<float> jobWeights, bool allowShips, bool allowWings,
            bool betterGradeWaits, out FleetPlanPick pick)
        {
            _hasBusyPassed = false;
            _hasHeroWaiting = false;
            return TrySelect(units, spendLimit, gradeReach, freeCapacity, largestOwnCapacity, jobWeights, allowShips,
                       allowWings, freeCapacity, betterGradeWaits, out pick) ||
                   TrySelect(units, spendLimit, gradeReach, freeCapacity, largestOwnCapacity, jobWeights, allowShips,
                       allowWings, int.MaxValue, betterGradeWaits, out pick);
        }

        /// <summary>
        /// <see cref="TrySelect(IFleetUnitStatus, float, float, int, int, IReadOnlyList{float}, bool, bool, out FleetPlanPick)"/>
        /// against the targets of the next wave, for a fleet whose money piles up while nothing of the current wave can
        /// be queued (2026-12-01 20:00 battle: 52k held with three open ship jobs, all build lines busy). The wave
        /// itself does not change.
        /// </summary>
        public bool TrySelectNextWave(IFleetUnitStatus units, float spendLimit, float gradeReach, int freeCapacity,
            int largestOwnCapacity, IReadOnlyList<float> jobWeights, bool allowShips, bool allowWings,
            bool betterGradeWaits, out FleetPlanPick pick)
        {
            Wave++;
            bool found = TrySelect(units, spendLimit, gradeReach, freeCapacity, largestOwnCapacity, jobWeights,
                allowShips, allowWings, betterGradeWaits, out pick);
            Wave--;
            return found;
        }

        private bool TrySelect(IFleetUnitStatus units, float spendLimit, float gradeReach, int freeCapacity,
            int largestOwnCapacity, IReadOnlyList<float> jobWeights, bool allowShips, bool allowWings, int capacityLimit,
            bool betterGradeWaits, out FleetPlanPick pick)
        {
            pick = default;
            // Each job's best entry first: the hull factor compares a ship with the dearest ship payable now, so one
            // strong hull beats two weak ones at an equal need (user 2026-12-01: 1 ISD II over 2 Victory I).
            float dearestShip = 0f;
            // Run J: a hero that only lacks room holds the whole fitting pass, so the any-capacity pass picks and keeps it.
            bool heroWaitsForRoom = false;
            // Shared slots go to Anchor, or to Line while no Anchor ship is payable and can be queued now.
            FleetJob sharedSlotJob = _sharedSlotJob == FleetJob.Anchor && _sharedSlots > 0 &&
                                     !TryGetBestEntry(FleetJob.Anchor, Tier, units, spendLimit, gradeReach,
                                         capacityLimit, true, out _)
                ? FleetJob.Line : _sharedSlotJob;
            foreach (FleetJob job in _jobs)
            {
                int index = (int)job;
                _jobNeeds[index] = 0f;
                _jobHeroOrder[index] = -1;
                if (!IsAllowed(job, allowShips, allowWings))
                {
                    continue;
                }

                float weight = jobWeights[index] * _doctrine[index];
                float need = GetNeed(job, sharedSlotJob) * weight;
                // A super-heavy unit that does not fit is saved for only once nothing else fits either.
                int limit = job == FleetJob.SuperHeavy && capacityLimit == int.MaxValue
                    ? freeCapacity + largestOwnCapacity : capacityLimit;
                // Hero first (user 2026-12-09, P2): a missing hero in reach that can be queued is the job's pick before
                // any other entry, and its job has at least a real gap of one (also at its target or fill limit and at
                // tier count 0). Away from station pressure a hero that only lacks room holds the job in the fitting
                // pass: the any-capacity pass picks it and it is kept until room frees.
                bool heroFirst = TryGetHeroEntry(job, units, spendLimit, gradeReach, out FleetJobEntry entry,
                    out int heroOrder);
                if (heroFirst && units.GetCapacity(entry.Unit) > limit)
                {
                    if (betterGradeWaits)
                    {
                        heroWaitsForRoom = true;
                        continue;
                    }

                    heroFirst = false;
                }

                if (heroFirst)
                {
                    need = Math.Max(need, GetHeroGapNeed(job, sharedSlotJob) * weight);
                    _jobHeroOrder[index] = heroOrder;
                }
                else if (need <= 0f ||
                         !TryGetBestEntry(job, Tier, units, spendLimit, gradeReach, limit, true, out entry) ||
                         betterGradeWaits && IsBetterGradeWaitingForRoom(job, entry, units, spendLimit, gradeReach,
                             limit))
                {
                    continue;
                }

                if (!heroFirst && betterGradeWaits && !IsBetterThanCheap(job, entry.Grade) &&
                    TryGetBusyBetterEntry(job, units, spendLimit, gradeReach, out UnitTypeId busy))
                {
                    NoteBusyPassed(job, entry.Unit, busy);
                    continue;
                }

                _jobNeeds[index] = need;
                _jobEntries[index] = entry;
                if (!job.IsWing())
                {
                    dearestShip = Math.Max(dearestShip, units.GetPrice(entry.Unit));
                }
            }

            if (heroWaitsForRoom)
            {
                return false;
            }

            // Run J (user 2026-12-09, "heroes must be bought if possible"): a hero-first job wins the job comparison;
            // between two of them the earlier hero entry wins. Other jobs compare by score.
            bool found = false;
            float bestScore = 0f;
            int bestHeroOrder = -1;
            foreach (FleetJob job in _jobs)
            {
                int index = (int)job;
                if (_jobNeeds[index] <= 0f)
                {
                    continue;
                }

                FleetJobEntry entry = _jobEntries[index];
                float hull = job.IsWing()
                    ? WING_HULL_FACTOR : (float)Math.Sqrt(units.GetPrice(entry.Unit) / dearestShip);
                float score = _jobNeeds[index] * hull;
                int heroOrder = _jobHeroOrder[index];
                if (found)
                {
                    bool beatsBest = bestHeroOrder >= 0
                        ? heroOrder >= 0 && heroOrder < bestHeroOrder
                        : heroOrder >= 0 || score > bestScore;
                    if (!beatsBest)
                    {
                        continue;
                    }
                }

                pick = new FleetPlanPick(job, entry.Grade, entry.Unit, units.GetCapacity(entry.Unit) <= freeCapacity);
                bestScore = score;
                bestHeroOrder = heroOrder;
                found = true;
            }
            return found;
        }

        /// <summary>
        /// Hero first (user 2026-12-09, P2): <paramref name="unit"/> is a hero ship of ship job <paramref name="job"/>
        /// that the fleet still lacks: a hero in its faction data, offered (unlocked, the minimum fleet stands, able to
        /// land) and not owned (alive, queued or waiting in the reserve). While it lacks one, the job is open for it.
        /// </summary>
        private static bool IsMissingHero(FleetJobEntry entry, IFleetUnitStatus units) =>
            !entry.Job.IsWing() && units.IsHero(entry.Unit) && units.IsOffered(entry.Unit) &&
            units.GetOwned(entry.Unit) == 0;

        /// <summary>
        /// After <see cref="Evaluate"/>: the job still takes <paramref name="unit"/> as a plan pick: it has a deficit, or
        /// <paramref name="unit"/> is its missing hero (<see cref="IsMissingHero"/>), which holds a kept hero pick in a
        /// job at its target.
        /// </summary>
        public bool IsOpenFor(FleetJob job, UnitTypeId unit)
        {
            if (GetDeficit(job) > 0)
            {
                return true;
            }

            foreach (FleetJobEntry entry in _entries)
            {
                if (entry.Job == job && entry.Unit.Equals(unit) && IsMissingHero(entry, _units))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The job's first missing hero (<see cref="IsMissingHero"/>) in entry order that costs at most the larger of
        /// <paramref name="spendLimit"/> and <paramref name="gradeReach"/> and can be queued now. Two heroes of one job
        /// are bought one after the other: once the first is owned the second is the job's missing hero. A hero out of
        /// reach or busy does not hold the job (its normal entries are bought; a busy hero still counts as a busy better
        /// entry); the first one is noted for the <c>heroWaiting</c> row.
        /// </summary>
        private bool TryGetHeroEntry(FleetJob job, IFleetUnitStatus units, float spendLimit, float gradeReach,
            out FleetJobEntry hero, out int heroOrder)
        {
            hero = default;
            heroOrder = -1;
            float priceLimit = Math.Max(spendLimit, gradeReach);
            for (int i = 0; i < _entries.Length; i++)
            {
                FleetJobEntry entry = _entries[i];
                if (entry.Job != job || !IsMissingHero(entry, units))
                {
                    continue;
                }

                if (units.GetPrice(entry.Unit) > priceLimit)
                {
                    NoteHeroWaiting(job, entry.Unit, HERO_WAITING_PRICE);
                    continue;
                }

                if (!units.CanOrder(entry.Unit))
                {
                    NoteHeroWaiting(job, entry.Unit, HERO_WAITING_ORDER);
                    continue;
                }

                hero = entry;
                heroOrder = i;
                return true;
            }

            return false;
        }

        /// <summary>
        /// The need of a job whose missing hero is picked: a real gap of one, target raised to owned + 1 when the job
        /// stands at or over it (or the tier gives it no count), so a full job does not hide its hero.
        /// </summary>
        private float GetHeroGapNeed(FleetJob job, FleetJob sharedSlotJob)
        {
            int filled = GetFilled(job);
            int target = Math.Max(GetTarget(job, sharedSlotJob), filled + 1);
            return (target - filled) / (float)target;
        }

        private void NoteHeroWaiting(FleetJob job, UnitTypeId unit, string reason)
        {
            if (_hasHeroWaiting)
            {
                return;
            }

            _hasHeroWaiting = true;
            _heroWaitingJob = job;
            _heroWaitingUnit = unit;
            _heroWaitingReason = reason;
        }

        /// <summary>
        /// After <see cref="TrySelect(IFleetUnitStatus, float, float, int, int, IReadOnlyList{float}, bool, bool, bool, out FleetPlanPick)"/>:
        /// the first missing hero it could not pick (<c>heroWaiting</c> row): its job, the unit and
        /// <see cref="HERO_WAITING_PRICE"/> or <see cref="HERO_WAITING_ORDER"/>.
        /// </summary>
        public bool TryGetHeroWaiting(out FleetJob job, out UnitTypeId unit, out string reason)
        {
            job = _heroWaitingJob;
            unit = _heroWaitingUnit;
            reason = _heroWaitingReason;
            return _hasHeroWaiting;
        }

        /// <summary>
        /// Run H (D3, user 2026-12-09): a Quality or Standard entry of the ship job that is offered (unlocked, below its
        /// purchase limit, able to land), priced within the larger of <paramref name="spendLimit"/> and
        /// <paramref name="gradeReach"/>, and busy right now: it cannot be queued (<see cref="IFleetUnitStatus.CanOrder"/>
        /// false: its build line has a waiting build, its queue limit is reached or every production pipeline is in use).
        /// While one exists the job's Cheap and last-resort entries are not bought. Battle 20261209_223547: 18 of 21 Cheap
        /// buys had such a better ship; the extra hulls waited in the reserve (field cap, not production, is the limit).
        /// </summary>
        private bool TryGetBusyBetterEntry(FleetJob job, IFleetUnitStatus units, float spendLimit, float gradeReach,
            out UnitTypeId better)
        {
            better = default;
            float priceLimit = Math.Max(spendLimit, gradeReach);
            foreach (FleetJobEntry entry in _entries)
            {
                if (entry.Job != job || !IsBetterThanCheap(job, entry.Grade) || !units.IsOffered(entry.Unit) ||
                    units.CanOrder(entry.Unit) || units.GetPrice(entry.Unit) > priceLimit)
                {
                    continue;
                }

                better = entry.Unit;
                return true;
            }

            return false;
        }

        /// <summary>Keeps the first job of this selection passed over for a busy better entry, for telemetry.</summary>
        private void NoteBusyPassed(FleetJob job, UnitTypeId cheap, UnitTypeId better)
        {
            if (_hasBusyPassed)
            {
                return;
            }

            _hasBusyPassed = true;
            _busyPassedJob = job;
            _busyPassedCheap = cheap;
            _busyPassedBetter = better;
        }

        /// <summary>
        /// After <see cref="TrySelect(IFleetUnitStatus, float, float, int, int, IReadOnlyList{float}, bool, bool, bool, out FleetPlanPick)"/>:
        /// the first ship job it passed over because a better entry was busy (<c>busyBetterSkipped</c> row): the job,
        /// the Cheap or last-resort unit not bought and the busy better unit.
        /// </summary>
        public bool TryGetBusyPassedJob(out FleetJob job, out UnitTypeId cheap, out UnitTypeId better)
        {
            job = _busyPassedJob;
            cheap = _busyPassedCheap;
            better = _busyPassedBetter;
            return _hasBusyPassed;
        }

        /// <summary>
        /// D3 in the fitting pass (battle 20261209_223547, Republic minute 30.7: a 3-capacity Pelta (Line Cheap) was
        /// bought at 3 free capacity while the 4-capacity Arquitens (Line Quality, 3,500) was in reach): a ship job's Cheap
        /// or last-resort <paramref name="entry"/> found within <paramref name="capacityLimit"/> while a Quality or Standard
        /// entry of the job can be ordered within the grade reach but needs more room. The job is passed over; with
        /// nothing else picked, the any-capacity pass picks the better entry, which is kept until room frees.
        /// </summary>
        private bool IsBetterGradeWaitingForRoom(FleetJob job, FleetJobEntry entry, IFleetUnitStatus units,
            float spendLimit, float gradeReach, int capacityLimit) =>
            capacityLimit != int.MaxValue && !job.IsWing() && !IsBetterThanCheap(job, entry.Grade) &&
            TryGetBestEntry(job, Tier, units, spendLimit, gradeReach, int.MaxValue, true, out FleetJobEntry roomless) &&
            IsBetterThanCheap(job, roomless.Grade);

        /// <summary>
        /// The open share of the job's target. A full ship job, or one the tier gives no count, keeps
        /// <see cref="FULL_JOB_NEED"/>, shrinking as it overfills, until it reaches <see cref="JOB_FILL_LIMIT"/> (battle
        /// 20261208_141800: Anchor picked at 21 owned of 3 wanted). Wings, screens and jobs beside the wave
        /// (super-heavy, support) are bought only into a real gap; carriers and artillery only once Anchor and Line are
        /// filled a lot.
        /// </summary>
        private float GetNeed(FleetJob job, FleetJob sharedSlotJob)
        {
            int target = GetTarget(job, sharedSlotJob);
            int filled = GetFilled(job);
            if (filled < target)
            {
                return (target - filled) / (float)target;
            }

            if (job.IsWing() || job == FleetJob.Screen || job.IsBesideWave())
            {
                return 0f;
            }

            if (IsCarrierOrArtillery(job) && !_firepowerFilled)
            {
                return 0f;
            }

            if (IsAtFillLimit(job, filled, target))
            {
                return 0f;
            }

            int floor = Math.Max(target, 1);
            return FULL_JOB_NEED * floor / Math.Max(filled, floor);
        }

        private static bool IsCarrierOrArtillery(FleetJob job) =>
            job == FleetJob.CapitalCarrier || job == FleetJob.LightCarrier || job == FleetJob.Artillery;

        /// <summary>
        /// Raises every job <paramref name="unit"/> holds an own grade in (not last resort) to at least
        /// <paramref name="weight"/>; <paramref name="jobWeights"/> is indexed by <see cref="FleetJob"/>.
        /// </summary>
        public void RaiseJobWeight(UnitTypeId unit, float weight, float[] jobWeights)
        {
            foreach (FleetJobEntry entry in _entries)
            {
                if (entry.Grade != FleetJobGrade.LastResort && entry.Unit.Equals(unit))
                {
                    jobWeights[(int)entry.Job] = Math.Max(jobWeights[(int)entry.Job], weight);
                }
            }
        }

        private static bool IsAllowed(FleetJob job, bool allowShips, bool allowWings) =>
            job.IsWing() ? allowWings : allowShips;

        /// <summary>
        /// Step-down: the first grade from Quality with an entry within the price and capacity limits that can be queued
        /// now (<paramref name="orderableNow"/>) or is offered at all; among several, the one owned least. <see cref="FleetJobGrade.LastResort"/> only when <see cref="IsLastResortOpen"/>.
        /// A ship job's Quality and Standard entries are priced against the larger of <paramref name="spendLimit"/> and
        /// <paramref name="gradeReach"/> (<see cref="GetGradeReach"/>); Cheap and last-resort entries against
        /// <paramref name="spendLimit"/>, so Cheap is taken only when no better entry is within the reach.
        /// </summary>
        private bool TryGetBestEntry(FleetJob job, FleetBudgetTier tier, IFleetUnitStatus units, float spendLimit,
            float gradeReach, int capacityLimit, bool orderableNow, out FleetJobEntry best)
        {
            best = default;
            bool lastResortOpen = IsLastResortOpen(job, tier, units);
            foreach (FleetJobGrade grade in _grades)
            {
                if (grade == FleetJobGrade.LastResort && !lastResortOpen)
                {
                    return false;
                }
                // Battle 20261208_162443: under station pressure only the bank counted, and the AI bought a 2,000 Cheap
                // ship every few seconds at 676/s income. A ship job's better grades are priced against the grade reach
                // too; Cheap is reached only once none of them is within it.
                float priceLimit = IsBetterThanCheap(job, grade) ? Math.Max(spendLimit, gradeReach) : spendLimit;
                // User battle 2026-12-06 12:57: the Rebel AI took the fewest-owned entry (CD273 at 0.25 value per credit,
                // MC50 0.68) beside MC80 Justice (1.22). The best value per credit wins; fewest owned breaks a tie
                // within VALUE_TIE_SHARE.
                bool found = false;
                int bestOwned = int.MaxValue;
                float bestValue = 0f;
                foreach (FleetJobEntry entry in _entries)
                {
                    if (entry.Job != job || entry.Grade != grade ||
                        !(orderableNow ? units.CanOrder(entry.Unit) : units.IsOffered(entry.Unit)) ||
                        units.GetPrice(entry.Unit) > priceLimit || units.GetCapacity(entry.Unit) > capacityLimit)
                    {
                        continue;
                    }

                    int owned = units.GetOwned(entry.Unit);
                    float value = units.GetCombatValue(entry.Unit) / Math.Max(1f, units.GetPrice(entry.Unit));
                    if (found && !IsBetterEntry(value, owned, bestValue, bestOwned))
                    {
                        continue;
                    }

                    best = entry;
                    bestOwned = owned;
                    bestValue = value;
                    found = true;
                }
                if (found)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>A Quality or Standard entry of a ship job: priced against the grade reach (wings keep the spend limit).</summary>
        private static bool IsBetterThanCheap(FleetJob job, FleetJobGrade grade) =>
            !job.IsWing() && grade is (FleetJobGrade.Quality or FleetJobGrade.Standard);

        /// <summary>
        /// A job entry beats the best so far by more than <see cref="VALUE_TIE_SHARE"/> of value per credit; inside
        /// that share the one owned fewer times wins (the old variety rule).
        /// </summary>
        public static bool IsBetterEntry(float value, int owned, float bestValue, int bestOwned)
        {
            if (value > bestValue * (1f + VALUE_TIE_SHARE))
            {
                return true;
            }

            if (value * (1f + VALUE_TIE_SHARE) < bestValue)
            {
                return false;
            }

            return owned < bestOwned;
        }

        /// <summary>A Poor fleet, or a job with no unlocked entry of its own grades (D6), takes its last-resort units.</summary>
        private bool IsLastResortOpen(FleetJob job, FleetBudgetTier tier, IFleetUnitStatus units) =>
            tier == FleetBudgetTier.Poor || !HasUnlockedUnit(job, false, units);

        /// <summary>After <see cref="Evaluate"/>: a ship job <see cref="IsFilledOnlyByDock"/>, whatever the tier wants of it.</summary>
        public bool HasJobOnlyTheDockFills()
        {
            foreach (FleetJob job in _jobs)
            {
                if (!job.IsWing() && IsFilledOnlyByDock(job))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// After <see cref="Evaluate"/>: the job has no unlocked regular ship, and one of its regular ships is locked only
        /// by the missing Merchant Space Dock.
        /// </summary>
        public bool IsFilledOnlyByDock(FleetJob job)
        {
            if (HasUnlockedUnit(job, false))
            {
                return false;
            }

            foreach (FleetJobEntry entry in _entries)
            {
                if (entry.Job == job && entry.Grade != FleetJobGrade.LastResort && _units.IsLockedByDock(entry.Unit))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// After <see cref="Evaluate"/>: the job list names an unlocked unit for the job, among its last-resort entries
        /// (<paramref name="lastResort"/>) or its regular ones (Quality, Standard, Cheap).
        /// </summary>
        public bool HasUnlockedUnit(FleetJob job, bool lastResort) => HasUnlockedUnit(job, lastResort, _units);

        private bool HasUnlockedUnit(FleetJob job, bool lastResort, IFleetUnitStatus units)
        {
            foreach (FleetJobEntry entry in _entries)
            {
                if (entry.Job == job && (entry.Grade == FleetJobGrade.LastResort) == lastResort &&
                    units.IsUnlocked(entry.Unit))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Owned units of the job's entries. A last-resort unit counts here only while last resort is open, unless it
        /// has no job of its own; it always counts for its own jobs too, every one of them. Wing jobs add the hangar
        /// wings (D4).
        /// </summary>
        private int CountFilled(FleetJob job, FleetBudgetTier tier, IFleetUnitStatus units)
        {
            bool lastResortOpen = IsLastResortOpen(job, tier, units);
            int filled = job.IsWing() ? units.GetHangarWings(job) : 0;
            foreach (FleetJobEntry entry in _entries)
            {
                if (entry.Job == job && (entry.Grade != FleetJobGrade.LastResort || lastResortOpen ||
                                         !_hasOwnJob.Contains(entry.Unit)))
                {
                    filled += units.GetOwned(entry.Unit);
                }
            }

            return filled;
        }
    }
}
