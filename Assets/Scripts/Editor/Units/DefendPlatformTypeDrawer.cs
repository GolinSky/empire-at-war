using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using UnityEditor;

namespace EmpireAtWar.Editor
{
    [CustomPropertyDrawer(typeof(DefendPlatformType))]
    public sealed class DefendPlatformTypeDrawer : CatalogIdDrawer
    {
        private const string DECLARING_FIELD = "platformType";

        // A purchase row picks a platform; only a platform row declares one.
        protected override bool DeclaresId(SerializedProperty property) =>
            property.serializedObject.targetObject is DefendPlatformCatalog && property.name == DECLARING_FIELD;

        protected override IEnumerable<(int Id, string Key)> ReadCatalog() => EditorStructureCatalog.LoadPlatforms().Platforms
            .Select(platform => ((int)platform.PlatformType, platform.Key));
    }
}
