using System.Collections.Generic;
using System.Globalization;

namespace EmpireAtWar.Battle.Players
{
    /// <summary>
    /// Text id of each faction for telemetry, analytics, crash reports, logs and error messages, which have no
    /// faction catalog. Filled once when the catalog has loaded; code that holds the catalog reads the definition's
    /// key instead.
    /// </summary>
    public static class FactionLogKeys
    {
        private static readonly Dictionary<int, string> _keys = new Dictionary<int, string>();

        public static void Register(FactionId id, string key) => _keys[id.Value] = key;

        /// <summary>The faction's key; the plain id number when no faction has it, because a log row must never stop a battle.</summary>
        public static string Get(FactionType faction) =>
            _keys.TryGetValue((int)faction, out string key)
                ? key
                : ((int)faction).ToString(CultureInfo.InvariantCulture);
    }
}
