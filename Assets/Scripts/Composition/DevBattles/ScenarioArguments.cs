#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;

namespace EmpireAtWar.Composition
{
    /// <summary>The command line of a scripted battle: <c>--eaw-scenario &lt;json path&gt; --eaw-out &lt;folder&gt;</c>.</summary>
    public sealed class ScenarioArguments
    {
        public const string SCENARIO_ARGUMENT = "--eaw-scenario";
        public const string OUT_ARGUMENT = "--eaw-out";

        private ScenarioArguments(string scenarioPath, string outFolder)
        {
            ScenarioPath = scenarioPath;
            OutFolder = outFolder;
        }

        public string ScenarioPath { get; }
        public string OutFolder { get; }

        /// <summary>False without <see cref="SCENARIO_ARGUMENT"/>; a scenario without its values is an error.</summary>
        public static bool TryParse(string[] commandLine, out ScenarioArguments arguments)
        {
            arguments = null;
            if (Array.IndexOf(commandLine, SCENARIO_ARGUMENT) < 0) return false;
            arguments = new ScenarioArguments(ValueOf(commandLine, SCENARIO_ARGUMENT), ValueOf(commandLine, OUT_ARGUMENT));
            return true;
        }

        private static string ValueOf(string[] commandLine, string name)
        {
            int index = Array.IndexOf(commandLine, name);
            if (index < 0 || index + 1 >= commandLine.Length)
            {
                throw new ArgumentException($"A scripted battle needs {name} <value>.");
            }

            return commandLine[index + 1];
        }
    }
}
#endif
