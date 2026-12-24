using System.Collections.Generic;
using System.Globalization;

namespace EmpireAtWar.Battle.Entities
{
    /// <summary>
    /// Key of each unit definition for request ids, telemetry, logs, labels and error messages, which have no unit
    /// catalog. Filled once when the catalog has loaded; request ids and the AI code that compares them must both
    /// read it.
    /// </summary>
    public static class UnitKeys
    {
        private static readonly Dictionary<UnitTypeId, string> _keys = new Dictionary<UnitTypeId, string>();

        public static void Register(UnitTypeId id, string key) => _keys[id] = key;

        public static string Get(ShipType ship) => Get(UnitTypeId.Ship(ship));

        public static string Get(SquadronType squadron) => Get(UnitTypeId.Squadron(squadron));

        /// <summary>The unit's key; the plain id number when no unit has it, because a log row must never stop a battle.</summary>
        public static string Get(UnitTypeId id) =>
            _keys.TryGetValue(id, out string key) ? key : id.Id.ToString(CultureInfo.InvariantCulture);
    }
}
