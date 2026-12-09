using System.Collections.Generic;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>A job list and fleet templates a test builds by hand; every template count starts at 0.</summary>
    internal sealed class TestFleetJobs : IFleetJobs, IFleetTemplates
    {
        private readonly List<FleetJobEntry> _entries = new List<FleetJobEntry>();
        private readonly Dictionary<(FleetBudgetTier, FleetJob), int> _counts = new Dictionary<(FleetBudgetTier, FleetJob), int>();

        public IReadOnlyList<FleetJobEntry> Entries => _entries;
        public IFleetTemplates Templates => this;
        public float WaveSeconds { get; set; }
        /// <summary>0 by default: the better grades reach only what the spend limit pays (the step-down by money).</summary>
        public float StandardWaitSeconds { get; set; }
        public float StandardWaitSecondsLate { get; set; }
        public int LateStationLevel { get; set; } = int.MaxValue;

        private readonly Dictionary<FleetJob, float> _doctrine = new Dictionary<FleetJob, float>();

        public TestFleetJobs Doctrine(FleetJob job, float weight)
        {
            _doctrine[job] = weight;
            return this;
        }

        public float GetDoctrine(FleetJob job) => _doctrine.TryGetValue(job, out float weight) ? weight : 1f;

        /// <summary>The cloaked scout ship; null for none.</summary>
        public ShipType? StealthScout { get; set; }

        public bool TryGetStealthScout(out ShipType ship)
        {
            ship = StealthScout.GetValueOrDefault();
            return StealthScout.HasValue;
        }

        public TestFleetJobs Add(FleetJob job, FleetJobGrade grade, UnitTypeId unit)
        {
            _entries.Add(new FleetJobEntry(job, grade, unit));
            return this;
        }

        public TestFleetJobs Count(FleetBudgetTier tier, FleetJob job, int count)
        {
            _counts[(tier, job)] = count;
            return this;
        }

        public int GetCount(FleetBudgetTier tier, FleetJob job) =>
            _counts.TryGetValue((tier, job), out int count) ? count : 0;
    }
}
