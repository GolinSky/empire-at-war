using System.Collections.Generic;
using EmpireAtWar.Battle.Economy;
using UnityEngine;
using EmpireAtWar.Core;
using Utilities.ScriptUtils.EditorSerialization;

namespace EmpireAtWar.Battle.Entities.DefendPlatforms
{
    /// <summary>
    /// Every defend platform and the purchase data of those a player buys; factions pick from it. A platform that only
    /// a capture site builds has no purchase row: <see cref="Map.CaptureSiteData"/> holds its price.
    /// </summary>
    [CreateAssetMenu(fileName = nameof(DefendPlatformCatalog), menuName = "Data/Factions/DefendPlatformCatalog")]
    public class DefendPlatformCatalog : Data
    {
        [SerializeField] private List<DefendPlatformDefinition> platforms = new List<DefendPlatformDefinition>();
        [Tooltip("Its view loads before the battle scope builds: its footprint sets how far structures stay apart.")]
        [SerializeField] private DefendPlatformType basicPlatform;
        [SerializeField] private DictionaryWrapper<DefendPlatformType, FactionData> entries;

        public IReadOnlyList<DefendPlatformDefinition> Platforms => platforms;

        public DefendPlatformDefinition BasicPlatform => GetDefinition(basicPlatform);


        public IReadOnlyDictionary<DefendPlatformType, FactionData> Entries => entries.Dictionary;

        public FactionData Get(DefendPlatformType type) => entries.Dictionary[type];

        public bool TryGetPurchase(DefendPlatformType type, out FactionData purchase) =>
            entries.Dictionary.TryGetValue(type, out purchase);

        public bool Contains(DefendPlatformType type) => platforms.Exists(platform => platform.PlatformType == type);

        public DefendPlatformDefinition GetDefinition(DefendPlatformType type) =>
            platforms.Find(platform => platform.PlatformType == type)
            ?? throw new KeyNotFoundException($"No defend platform has the id {(int)type}.");
    }
}
