using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Map;
using UnityEditor;

namespace EmpireAtWar.Editor
{
    [CustomPropertyDrawer(typeof(PlanetType))]
    public sealed class PlanetTypeDrawer : CatalogIdDrawer
    {
        private const string CATALOG_PATH = "Assets/Settings/Data/Models/Map/PlanetCatalog.asset";

        protected override bool DeclaresId(SerializedProperty property) =>
            property.serializedObject.targetObject is PlanetDefinition;

        protected override IEnumerable<(int Id, string Key)> ReadCatalog() =>
            AssetDatabase.LoadAssetAtPath<PlanetCatalog>(CATALOG_PATH).Planets
                .Select(planet => ((int)planet.PlanetType, planet.Key));
    }
}
