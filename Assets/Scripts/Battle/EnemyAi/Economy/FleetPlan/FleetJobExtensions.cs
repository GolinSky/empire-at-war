using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.EnemyAi
{
    public static class FleetJobExtensions
    {
        /// <summary>The job is filled by squadrons, not ships.</summary>
        public static bool IsWing(this FleetJob job) => job is FleetJob.BomberStrike or FleetJob.FighterCover;

        /// <summary>
        /// The job's target is the template count itself, never × wave, and it is its own fill limit: a flat limit per
        /// AI (<see cref="FleetJob.Support"/>).
        /// </summary>
        public static bool IsFlat(this FleetJob job) => job == FleetJob.Support;

        /// <summary>
        /// The job is bought beside the wave: not in the tier bill, never holds the wave, and buys only into a real gap
        /// (<see cref="FleetJob.SuperHeavy"/> and the flat jobs).
        /// </summary>
        public static bool IsBesideWave(this FleetJob job) => job == FleetJob.SuperHeavy || job.IsFlat();

        /// <summary>
        /// The unit's first entry with an own grade (not <see cref="FleetJobGrade.LastResort"/>), else its first entry:
        /// the job a multi-job unit is judged and reported by. False when the job list does not name the unit.
        /// </summary>
        public static bool TryGetFirstJob(IReadOnlyList<FleetJobEntry> entries, UnitTypeId unit, out FleetJobEntry first)
        {
            bool found = false;
            first = default;
            for (int i = 0; i < entries.Count; i++)
            {
                if (!entries[i].Unit.Equals(unit))
                {
                    continue;
                }

                if (entries[i].Grade != FleetJobGrade.LastResort)
                {
                    first = entries[i];
                    return true;
                }

                if (!found)
                {
                    first = entries[i];
                    found = true;
                }
            }

            return found;
        }
    }
}
