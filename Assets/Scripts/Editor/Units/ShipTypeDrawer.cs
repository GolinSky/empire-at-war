using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Entities;
using UnityEditor;

namespace EmpireAtWar.Editor
{
    [CustomPropertyDrawer(typeof(ShipType))]
    public sealed class ShipTypeDrawer : CatalogIdDrawer
    {
        protected override IEnumerable<(int Id, string Key)> ReadCatalog() =>
            EditorUnitCatalog.Load().Ships.Select(ship => (ship.Id, ship.Key));
    }
}
