using System.Collections.Generic;
using System.Globalization;

namespace EmpireAtWar.Battle.Abilities
{
    /// <summary>
    /// Key of each ability for telemetry, logs and error texts, which have no catalog. Filled when a battle registers its
    /// data.
    /// </summary>
    public static class ShipAbilityKeys
    {
        private const string NO_ABILITY = "None";

        private static readonly Dictionary<ShipAbilityId, string> _keys =
            new Dictionary<ShipAbilityId, string> { [default] = NO_ABILITY };

        public static void Register(ShipAbilityCatalog catalog)
        {
            foreach ((ShipAbilityId id, ShipAbilityDefinition definition) in catalog.Abilities)
            {
                _keys[id] = definition.Key;
            }
        }

        /// <summary>The ability's key; the plain id number when no row has it, because a log row must never stop a battle.</summary>
        public static string Get(ShipAbilityId id) =>
            _keys.TryGetValue(id, out string key) ? key : ((int)id).ToString(CultureInfo.InvariantCulture);
    }
}
