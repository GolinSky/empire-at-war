using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Players;
using UnityEditor;

namespace EmpireAtWar.Editor
{
    [CustomPropertyDrawer(typeof(FactionType))]
    public sealed class FactionTypeDrawer : CatalogIdDrawer
    {
        private const string CATALOG_PATH = "Assets/Settings/Data/Factions/Shared/FactionCatalog.asset";

        protected override bool DeclaresId(SerializedProperty property) =>
            property.serializedObject.targetObject is FactionDefinition;

        protected override IEnumerable<(int Id, string Key)> ReadCatalog() =>
            AssetDatabase.LoadAssetAtPath<FactionCatalog>(CATALOG_PATH).Factions
                .Select(faction => ((int)faction.FactionType, faction.Key));
    }
}
