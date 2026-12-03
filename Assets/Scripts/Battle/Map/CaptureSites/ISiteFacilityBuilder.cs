using System;
using UnityEngine;

namespace EmpireAtWar.Battle.Map
{
    /// <summary>Pays for and spawns capture-site facilities for one side.</summary>
    public interface ISiteFacilityBuilder
    {
        bool CanAfford(float price);

        bool TrySpend(float price);

        /// <returns>The facility's entity id.</returns>
        long Build(SiteFacilityType facilityType, Vector3 position, Action onDestroyed,
            Action<float> onConstructionProgress);
    }
}
