using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.EnemyAi
{
    public static class FleetJobExtensions
    {
        /// <summary>The job is filled by squadrons, not ships.</summary>
        public static bool IsWing(this FleetJob job) => job is FleetJob.BomberStrike or FleetJob.FighterCover;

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
