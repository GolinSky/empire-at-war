using EmpireAtWar.Core;
using UnityEngine;
using UnityEngine.AddressableAssets;
using Utilities.ScriptUtils.EditorSerialization;

namespace EmpireAtWar.Battle.Map
{
    /// <summary>
    /// The prefab of every planet, by reference: a battle loads the one planet of its map, and nothing that reads the
    /// catalog pulls planet art with it.
    /// </summary>
    [CreateAssetMenu(fileName = nameof(PlanetCatalog), menuName = "Data/Planet Catalog")]
    public sealed class PlanetCatalog : Data
    {
        [SerializeField] private DictionaryWrapper<PlanetType, AssetReferenceGameObject> planets;

        /// <summary>The key the asset service loads the planet's prefab with.</summary>
        public string GetPrefabKey(PlanetType planetType) => planets.Dictionary[planetType].AssetGUID;
    }
}
