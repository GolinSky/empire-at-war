using System.Collections.Generic;
using System.Globalization;

namespace EmpireAtWar.Battle.Abilities
{
    /// <summary>
    /// Key of each super weapon for request ids, telemetry, logs and labels, which have no catalog. Filled when a
    /// battle registers its data; request ids and the AI code that compares them must both read it.
    /// </summary>
    public static class SuperWeaponKeys
    {
        private static readonly Dictionary<SuperWeaponType, string> _keys = new Dictionary<SuperWeaponType, string>();

        public static void Register(SuperWeaponCatalog catalog)
        {
            foreach (SuperWeaponDefinition superWeapon in catalog.SuperWeapons)
            {
                _keys[superWeapon.SuperWeaponType] = superWeapon.Key;
            }
        }

        /// <summary>The super weapon's key; the plain id number when no row has it, because a log row must never stop a battle.</summary>
        public static string Get(SuperWeaponType type) =>
            _keys.TryGetValue(type, out string key) ? key : ((int)type).ToString(CultureInfo.InvariantCulture);
    }
}
