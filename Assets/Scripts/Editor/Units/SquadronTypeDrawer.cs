using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Entities;
using UnityEditor;

namespace EmpireAtWar.Editor
{
    [CustomPropertyDrawer(typeof(SquadronType))]
    public sealed class SquadronTypeDrawer : CatalogIdDrawer
    {
        protected override IEnumerable<(int Id, string Key)> ReadCatalog() =>
            EditorUnitCatalog.Load().Squadrons.Select(squadron => (squadron.Id, squadron.Key));
    }
}
