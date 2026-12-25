using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Structures;
using UnityEngine;
using EmpireAtWar.Core;
using Utilities.ScriptUtils.EditorSerialization;

namespace EmpireAtWar.Battle.Map
{
    [CreateAssetMenu(fileName = nameof(CaptureSiteData), menuName = "Data/Capture Site Data")]
    public sealed class CaptureSiteData : Data
    {
        [SerializeField] private DictionaryWrapper<SiteFacilityType, SiteFacilityCost> facilityCosts;
        [SerializeField] private DictionaryWrapper<CaptureSiteKind, SiteFacilityType[]> allowedFacilities;
        [SerializeField] private DictionaryWrapper<CaptureSiteKind, CaptureSiteSettings> siteSettings;

        public CaptureSiteSettings GetSettings(CaptureSiteKind kind) => siteSettings.Dictionary[kind];

        public IReadOnlyList<SiteFacilityType> GetAllowedFacilities(CaptureSiteKind kind) => allowedFacilities.Dictionary[kind];

        public bool CanBuild(CaptureSiteKind kind, SiteFacilityType type)
        {
            foreach (SiteFacilityType allowed in GetAllowedFacilities(kind))
                if (allowed == type) return true;
            return false;
        }

        [field: SerializeField, Min(0.01f)]
        public float CaptureSpeedPerNetShip { get; private set; } = 1f;

        /// <summary>Capture strength of one fighter squadron relative to one ship.</summary>
        [field: SerializeField, Range(0f, 1f)]
        public float SquadronCaptureWeight { get; private set; } = 0.5f;

        public SiteFacilityCost GetCost(SiteFacilityType facilityType)
        {
            return facilityCosts.Dictionary[facilityType];
        }

        /// <summary>The row of the slot that builds this platform.</summary>
        public SiteFacilityCost GetPlatformCost(DefendPlatformType platform) => facilityCosts.Dictionary.Values.First(
            cost => cost.Builds == StructureKind.DefendPlatform && cost.DefendPlatform == platform);

        /// <summary>The row of the slot that builds this mining facility.</summary>
        public SiteFacilityCost GetFacilityCost(MiningFacilityType facility) => facilityCosts.Dictionary.Values.First(
            cost => cost.Builds == StructureKind.MiningFacility && cost.MiningFacility == facility);
    }
}
