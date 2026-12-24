using System.Collections.Generic;
using System.Globalization;

namespace EmpireAtWar.Battle.Map
{
    /// <summary>
    /// Text id of each planet for analytics, crash reports, logs and error messages, which have no planet catalog.
    /// Filled once at project start; code that holds the catalog reads the definition's key instead.
    /// </summary>
    public static class PlanetKeys
    {
        private static readonly Dictionary<PlanetType, string> _keys = new Dictionary<PlanetType, string>();

        public static void Register(PlanetCatalog catalog)
        {
            foreach (PlanetDefinition planet in catalog.Planets)
            {
                _keys[planet.PlanetType] = planet.Key;
            }
        }

        /// <summary>The planet's key; the plain id number when no planet has it, because a log row must never stop a battle.</summary>
        public static string Get(PlanetType planet) =>
            _keys.TryGetValue(planet, out string key) ? key : ((int)planet).ToString(CultureInfo.InvariantCulture);
    }
}
