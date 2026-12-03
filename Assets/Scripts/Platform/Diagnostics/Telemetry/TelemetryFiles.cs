using System;
using System.IO;
using UnityEngine;

namespace EmpireAtWar.Platform.Diagnostics
{
    /// <summary>
    /// Where every telemetry writer puts its files: persistentDataPath/BattleTelemetry/&lt;scene&gt;_&lt;time&gt;&lt;suffix&gt;.
    /// <c>Tools/BattleAudit</c> finds the files by these names.
    /// </summary>
    public static class TelemetryFiles
    {
        private const string FOLDER = "BattleTelemetry";

        public static string Folder => Path.Combine(Application.persistentDataPath, FOLDER);

        /// <summary>File name stem for <paramref name="sceneName"/> at the current local time.</summary>
        public static string Stem(string sceneName) => $"{sceneName}_{DateTime.Now:yyyyMMdd_HHmmss}";

        public static string PathFor(string sceneName, string suffix) => Path.Combine(Folder, Stem(sceneName) + suffix);

        /// <summary>Writes a whole snapshot file, replacing any earlier content.</summary>
        public static void Write(string path, string text)
        {
            if (!DiagnosticsSwitches.WriteBattleLogFiles) return;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text);
        }
    }
}
