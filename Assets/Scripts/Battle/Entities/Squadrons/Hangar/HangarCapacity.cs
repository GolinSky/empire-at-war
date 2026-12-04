using System;
using System.Collections.Generic;

namespace EmpireAtWar.Battle.Entities.Squadrons
{
    /// <summary>
    /// The hangar launch cap rule: <see cref="IHangarData.HangarMaxActive"/> &lt; 0 = no ship cap (the bays' active
    /// limits only), 0 = launches nothing, otherwise at most that many squadrons out at once.
    /// </summary>
    public static class HangarCapacity
    {
        /// <summary>True when the hangar launches anything: it has bays and its ship cap is not 0.</summary>
        public static bool Launches(IHangarData data) => data.HangarBays.Count > 0 && data.HangarMaxActive != 0;

        /// <summary>Squadrons out at once at most: the bays' active limits summed, then the ship cap.</summary>
        public static int MaxLaunched(IHangarData data)
        {
            int total = 0;
            foreach (HangarBay bay in data.HangarBays) total += bay.MaxActive;
            return data.HangarMaxActive >= 0 ? Math.Min(total, data.HangarMaxActive) : total;
        }

        /// <summary>
        /// Active limit per bay, in bay order, after the ship cap: bays fill up to <see cref="MaxLaunched"/> first
        /// to last, as the combat rating counts them.
        /// </summary>
        public static IEnumerable<(SquadronType Type, int Count)> LaunchedPerBay(IHangarData data)
        {
            int left = MaxLaunched(data);
            foreach (HangarBay bay in data.HangarBays)
            {
                if (left <= 0) yield break;
                int count = Math.Min(bay.MaxActive, left);
                left -= count;
                yield return (bay.SquadronType, count);
            }
        }
    }
}
