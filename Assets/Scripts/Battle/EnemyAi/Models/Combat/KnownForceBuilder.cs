using System;
using EmpireAtWar.Battle.Combat;

namespace EmpireAtWar.Battle.EnemyAi
{
    public static class KnownForceBuilder
    {
        /// <summary>
        /// Clears <paramref name="force"/> and fills it with the hostile units the team still remembers, at the strength
        /// they were last seen with. This is how the AI sees hostiles: through intel, not the map. Age makes a sighting's
        /// position uncertain, not the unit weaker: discounting unseen units made the AI attack fleets it had lost sight of.
        /// Destroyed units leave the intel at once, and forgotten sightings drop out here.
        /// </summary>
        public static void BuildKnown(
            this ForceCompositionBuilder builder,
            ForceComposition force,
            HostileIntelModel intel,
            float now,
            Predicate<HostileSighting> include)
        {
            force.Clear();
            foreach (HostileSighting sighting in intel.Sightings)
            {
                float confidence = intel.GetConfidence(sighting, now);
                if (confidence <= 0f || !include(sighting))
                {
                    continue;
                }

                force.Add(builder.GetProfile(sighting.UnitTypeId), sighting.Hull, sighting.Shields, sighting.OffenseScale);
            }
        }
    }
}
