using System;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Structures;
using UnityEngine;

namespace EmpireAtWar.Battle.Map
{
    /// <summary>What a capture site builds for one facility slot, with its price and card text.</summary>
    [Serializable]
    public sealed class SiteFacilityCost
    {
        [field: SerializeField] public Sprite Icon { get; private set; }
        [field: SerializeField] public string Role { get; private set; }
        [field: SerializeField] public string Name { get; private set; }
        [field: SerializeField, Min(0f)] public float Price { get; private set; }
        [field: SerializeField, Min(0.1f)] public float BuildTime { get; private set; }
        [field: Tooltip("MiningFacility or DefendPlatform; the matching field below names which one.")]
        [field: SerializeField] public StructureKind Builds { get; private set; } = StructureKind.DefendPlatform;
        [field: SerializeField] public MiningFacilityType MiningFacility { get; private set; }
        [field: SerializeField] public DefendPlatformType DefendPlatform { get; private set; }
    }
}
