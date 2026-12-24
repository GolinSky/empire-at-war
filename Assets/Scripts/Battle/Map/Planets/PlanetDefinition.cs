using EmpireAtWar.Core;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace EmpireAtWar.Battle.Map
{
    /// <summary>
    /// One planet: how its maps are generated and which prefab stands in the battle. A new planet is one of these in
    /// the <see cref="PlanetCatalog"/>. The prefab is a reference, so nothing that reads the catalog pulls planet art.
    /// </summary>
    [CreateAssetMenu(fileName = nameof(PlanetDefinition), menuName = "Data/Planet Definition")]
    public sealed class PlanetDefinition : Data
    {
        [SerializeField, Tooltip("Number in saves and lobby data. Unique over planets, never changed.")]
        private PlanetType planetType;
        [SerializeField, Tooltip("Text id for scenario files, telemetry and logs. Unique over planets, never changed.")]
        private string key;
        [SerializeField, Tooltip("Name the player reads.")] private string displayName;
        [SerializeField] private AssetReferenceGameObject prefab;

        [Header("Map Generation")]
        [SerializeField] private MapArchetype archetype;
        [SerializeField] private PlanetBiome biome;
        [SerializeField] private PlanetDecorationSet decorations;
        [SerializeField, Tooltip("Shapes the planet's own layout pattern. Another value changes every map of the planet.")]
        private int seed;
        [SerializeField, Min(0)] private int additionalRelayPairs;
        [SerializeField, Min(0)] private int additionalHazardPairs;

        public PlanetType PlanetType => planetType;
        public string Key => key;
        public string DisplayName => displayName;
        /// <summary>The key the asset service loads the planet's prefab with.</summary>
        public string PrefabKey => prefab.AssetGUID;
        public MapArchetype Archetype => archetype;
        public PlanetBiome Biome => biome;
        public PlanetDecorationSet Decorations => decorations;
        public int Seed => seed;
        public int AdditionalRelayPairs => additionalRelayPairs;
        public int AdditionalHazardPairs => additionalHazardPairs;
    }
}
