using System.Collections.Generic;

namespace EmpireAtWar.Tests.Editor
{
    // One forbidden edge, outermost type -> outermost type, with every rule it breaks.
    internal sealed class DependencyViolation
    {
        public DependencyViolation(string from, string to, string fromModule, string toModule, IReadOnlyList<string> rules)
        {
            From = from;
            To = to;
            FromModule = fromModule;
            ToModule = toModule;
            Rules = rules;
        }

        public string From { get; }
        public string To { get; }
        public string FromModule { get; }
        public string ToModule { get; }
        public IReadOnlyList<string> Rules { get; }

        public string Key => From + " -> " + To;

        public string ToExceptionLine()
        {
            return $"{Key}  # {string.Join(",", Rules)}; {FromModule} -> {ToModule}";
        }
    }
}
