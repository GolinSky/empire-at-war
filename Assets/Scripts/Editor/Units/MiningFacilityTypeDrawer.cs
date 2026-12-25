using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using UnityEditor;

namespace EmpireAtWar.Editor
{
    [CustomPropertyDrawer(typeof(MiningFacilityType))]
    public sealed class MiningFacilityTypeDrawer : CatalogIdDrawer
    {
        private const string DECLARING_FIELD = "facilityType";

        // A purchase row picks a facility; only a facility row declares one.
        protected override bool DeclaresId(SerializedProperty property) =>
            property.serializedObject.targetObject is MiningFacilityCatalog && property.name == DECLARING_FIELD;

        protected override IEnumerable<(int Id, string Key)> ReadCatalog() => EditorStructureCatalog.LoadFacilities().Facilities
            .Select(facility => ((int)facility.FacilityType, facility.Key));
    }
}
