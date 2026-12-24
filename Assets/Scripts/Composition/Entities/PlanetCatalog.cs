using EmpireAtWar.Battle.Map;
using EmpireAtWar.Core;
using UnityEngine;
using Utilities.ScriptUtils.EditorSerialization;

namespace EmpireAtWar.Composition
{
    /// <summary>
    /// The prefab of every planet. Only the battle scope references this asset, so the menu and the project start
    /// load no planet art.
    /// </summary>
    [CreateAssetMenu(fileName = nameof(PlanetCatalog), menuName = "Data/Planet Catalog")]
    public sealed class PlanetCatalog : Data
    {
        [SerializeField] private DictionaryWrapper<PlanetType, PlanetScope> planets;

        public PlanetScope GetPrefab(PlanetType planetType) => planets.Dictionary[planetType];
    }
}
