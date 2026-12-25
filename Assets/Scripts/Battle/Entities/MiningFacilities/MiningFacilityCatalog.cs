using System.Collections.Generic;
using EmpireAtWar.Battle.Economy;
using UnityEngine;
using EmpireAtWar.Core;
using Utilities.ScriptUtils.EditorSerialization;

namespace EmpireAtWar.Battle.Entities.MiningFacilities
{
    /// <summary>
    /// Every mining facility and the purchase data of those a player buys; factions pick from it. A facility that only
    /// a capture site builds has no purchase row: <see cref="Map.CaptureSiteData"/> holds its price.
    /// </summary>
    [CreateAssetMenu(fileName = nameof(MiningFacilityCatalog), menuName = "Data/Factions/MiningFacilityCatalog")]
    public class MiningFacilityCatalog : Data
    {
        [SerializeField] private List<MiningFacilityDefinition> facilities = new List<MiningFacilityDefinition>();
        [Tooltip("Its view loads before the battle scope builds: its footprint sets how far structures stay apart.")]
        [SerializeField] private MiningFacilityType basicFacility;
        [SerializeField] private DictionaryWrapper<MiningFacilityType, FactionData> entries;

        public IReadOnlyList<MiningFacilityDefinition> Facilities => facilities;

        public MiningFacilityDefinition BasicFacility => GetDefinition(basicFacility);


        public FactionData Get(MiningFacilityType type) => entries.Dictionary[type];

        /// <summary>The purchase row of the facility, or of the one it is <see cref="MiningFacilityDefinition.PurchasedAs"/>.</summary>
        public bool TryGetPurchase(MiningFacilityType type, out FactionData purchase) =>
            entries.Dictionary.TryGetValue(GetDefinition(type).PurchasedAs, out purchase);

        public bool Contains(MiningFacilityType type) => facilities.Exists(facility => facility.FacilityType == type);

        public MiningFacilityDefinition GetDefinition(MiningFacilityType type) =>
            facilities.Find(facility => facility.FacilityType == type)
            ?? throw new KeyNotFoundException($"No mining facility has the id {(int)type}.");
    }
}
