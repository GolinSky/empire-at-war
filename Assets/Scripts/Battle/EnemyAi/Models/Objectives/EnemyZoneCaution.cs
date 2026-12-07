using System;
using System.Collections.Generic;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Per-zone memory of one AI player (W47, decision D4): failed captures, retakes and own losses at each zone, and
    /// the zones marked "not now". <see cref="EnemyZoneRules.GetLevel"/> turns them with the zone's situation into a caution level and
    /// <see cref="EnemyZoneRules.SelectPlan"/> picks the capture plan from it. Everything fades after <see cref="MEMORY_SECONDS"/>.
    /// </summary>
    public sealed class EnemyZoneCaution
    {
        /// <summary>Failures and losses older than this no longer count: "within a few minutes".</summary>
        public const float MEMORY_SECONDS = 300f;
        /// <summary>How long a skipped zone stays "not now".</summary>
        public const float SKIP_SECONDS = 180f;
        /// <summary>A zone worth this share of the team income (or the center) is important enough for an ally.</summary>
        public const float IMPORTANT_WORTH_SHARE = 0.25f;

        private readonly Dictionary<string, Record> _records = new Dictionary<string, Record>();

        /// <summary>
        /// Notes the zone's state at <paramref name="now"/>: owned → not owned is a retake; own ships that stood in the
        /// zone while it was not owned and left before it was owned are a failed capture.
        /// </summary>
        public void Observe(string zoneId, bool owned, bool ownShipsPresent, float now)
        {
            Record record = GetRecord(zoneId);
            if (record.Observed && record.Owned && !owned)
            {
                record.Retakes.Add(now);
            }

            if (owned && (!record.Observed || !record.Owned))
            {
                record.OwnedSince = now;
            }

            if (owned)
            {
                record.Attempting = false;
            }
            else if (ownShipsPresent)
            {
                record.Attempting = true;
            }
            else if (record.Attempting)
            {
                record.Attempting = false;
                record.FailedCaptures.Add(now);
            }
            record.Owned = owned;
            record.Observed = true;
        }

        /// <summary>An own unit worth <paramref name="value"/> credits was lost at the zone.</summary>
        public void RecordLoss(string zoneId, float value, float now)
        {
            Record record = GetRecord(zoneId);
            record.Losses = GetLosses(record, now) + value;
            record.LossTime = now;
        }

        /// <summary>Seconds the team has owned the zone without a break; 0 while it does not.</summary>
        public float GetHeldSeconds(string zoneId, float now) =>
            _records.TryGetValue(zoneId, out Record record) && record.Owned ? Math.Max(0f, now - record.OwnedSince) : 0f;

        /// <summary>Failed captures plus retakes within <see cref="MEMORY_SECONDS"/>.</summary>
        public int CountFailures(string zoneId, float now) =>
            _records.TryGetValue(zoneId, out Record record) ? Count(record.FailedCaptures, now) + Count(record.Retakes, now) : 0;

        public int CountRetakes(string zoneId, float now) =>
            _records.TryGetValue(zoneId, out Record record) ? Count(record.Retakes, now) : 0;

        /// <summary>Own value lost at the zone, fading with <see cref="MEMORY_SECONDS"/>.</summary>
        public float GetLosses(string zoneId, float now) =>
            _records.TryGetValue(zoneId, out Record record) ? GetLosses(record, now) : 0f;

        public bool IsSkipped(string zoneId, float now) =>
            _records.TryGetValue(zoneId, out Record record) && now < record.SkipUntil;

        /// <summary>Marks the zone "not now" for <see cref="SKIP_SECONDS"/>.</summary>
        public void Skip(string zoneId, float now) => GetRecord(zoneId).SkipUntil = now + SKIP_SECONDS;

        private Record GetRecord(string zoneId)
        {
            if (!_records.TryGetValue(zoneId, out Record record))
            {
                record = new Record();
                _records.Add(zoneId, record);
            }
            return record;
        }

        private static int Count(List<float> times, float now)
        {
            int kept = 0;
            for (int i = 0; i < times.Count; i++)
            {
                if (now - times[i] <= MEMORY_SECONDS)
                {
                    times[kept++] = times[i];
                }
            }

            times.RemoveRange(kept, times.Count - kept);
            return kept;
        }

        private static float GetLosses(Record record, float now) =>
            record.Losses * (float)Math.Exp(-Math.Max(0f, now - record.LossTime) / MEMORY_SECONDS);

        private sealed class Record
        {
            public readonly List<float> FailedCaptures = new List<float>();
            public readonly List<float> Retakes = new List<float>();
            public bool Observed;
            public bool Owned;
            public bool Attempting;
            public float OwnedSince;
            public float Losses;
            public float LossTime;
            public float SkipUntil = float.NegativeInfinity;
        }
    }
}
