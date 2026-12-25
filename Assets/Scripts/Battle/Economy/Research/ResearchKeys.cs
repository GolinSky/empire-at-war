using System.Collections.Generic;
using System.Globalization;

namespace EmpireAtWar.Battle.Economy
{
    /// <summary>
    /// Key of each research line for request ids, telemetry, logs and labels, which have no faction data. Filled once
    /// when the faction catalog has loaded; request ids and the AI code that compares them must both read it.
    /// </summary>
    public static class ResearchKeys
    {
        private static readonly Dictionary<ResearchType, string> _keys = new Dictionary<ResearchType, string>();

        public static void Register(FactionDefinition faction)
        {
            foreach (KeyValuePair<ResearchType, ResearchLineData> line in faction.ResearchLines)
            {
                _keys[line.Key] = line.Value.Definition.Key;
            }
        }

        /// <summary>The line's key; the plain id number when no faction has it, because a log row must never stop a battle.</summary>
        public static string Get(ResearchType research) =>
            _keys.TryGetValue(research, out string key) ? key : ((int)research).ToString(CultureInfo.InvariantCulture);
    }
}
