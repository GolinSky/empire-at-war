using System.Linq;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Composition;
using EmpireAtWar.Platform.Assets;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>The planet catalog and its prefabs for Edit Mode tests, read from the asset database.</summary>
    internal static class PlanetTestAssets
    {
        private const string CATALOG_PATH = "Assets/Settings/Data/Models/Map/PlanetCatalog.asset";

        public static PlanetCatalog LoadCatalog() => AssetDatabase.LoadAssetAtPath<PlanetCatalog>(CATALOG_PATH);

        public static PlanetType[] AllTypes() => LoadCatalog().Planets.Select(planet => planet.PlanetType).ToArray();

        public static PlanetScope LoadPrefab(PlanetType type) =>
            LoadPrefabByKey<PlanetScope>(LoadCatalog().Get(type).PrefabKey);

        /// <summary>What the asset service does for a prefab key in a battle.</summary>
        public static TComponent LoadPrefabByKey<TComponent>(string key) where TComponent : Component =>
            AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(key)).GetComponent<TComponent>();

        /// <summary>Loads prefabs by key and nothing else.</summary>
        public sealed class PrefabAssets : IAssetService
        {
            public TSource Load<TSource>(string key) where TSource : Object => throw new System.NotSupportedException();

            public TComponent LoadComponent<TComponent>(string key) where TComponent : Component =>
                LoadPrefabByKey<TComponent>(key);
        }
    }
}
