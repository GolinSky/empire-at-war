using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace EmpireAtWar.Tests.Editor
{
    // Every top-level type declared in the source files that compile into Assembly-CSharp, keyed by CLR full name.
    // Project code = Assets/Scripts and Assets/Game minus Tests and Editor folders. Third-party code = other Assets folders without an
    // .asmdef and outside Plugins, Standard Assets and Editor folders (Unity's predefined-assembly rules).
    internal sealed class SourceTypeIndex
    {
        private const string SCRIPTS_FOLDER = "Scripts";
        private const string GAME_FOLDER = "Game";

        private readonly Dictionary<string, SourceTypeDeclaration> _byFullName;

        private SourceTypeIndex(Dictionary<string, SourceTypeDeclaration> byFullName, List<string> projectFolders)
        {
            _byFullName = byFullName;
            ProjectFolders = projectFolders;
        }

        public IReadOnlyList<string> ProjectFolders { get; }

        public IEnumerable<SourceTypeDeclaration> ProjectTypes => _byFullName.Values.Where(declaration => declaration.IsProject);

        public bool TryGet(string fullName, out SourceTypeDeclaration declaration)
        {
            return _byFullName.TryGetValue(fullName, out declaration);
        }

        public static SourceTypeIndex Build(string assetsPath)
        {
            Dictionary<string, SourceTypeDeclaration> byFullName = new Dictionary<string, SourceTypeDeclaration>();
            HashSet<string> projectFolders = new HashSet<string>();
            Dictionary<string, bool> asmdefFolders = new Dictionary<string, bool>();

            foreach (string file in Directory.EnumerateFiles(assetsPath, "*.cs", SearchOption.AllDirectories))
            {
                string relativeToAssets = ToForwardSlashes(file.Substring(assetsPath.Length).TrimStart('/', '\\'));
                if (!CompilesIntoAssemblyCSharp(assetsPath, relativeToAssets, asmdefFolders))
                    continue;

                if (relativeToAssets.StartsWith(SCRIPTS_FOLDER + "/Tests/", StringComparison.Ordinal))
                    continue;
                bool isScripts = relativeToAssets.StartsWith(SCRIPTS_FOLDER + "/", StringComparison.Ordinal);
                bool isProject = isScripts || relativeToAssets.StartsWith(GAME_FOLDER + "/", StringComparison.Ordinal);
                string folder = string.Empty;
                if (isProject)
                {
                    string mapped = isScripts ? relativeToAssets.Substring(SCRIPTS_FOLDER.Length + 1) : relativeToAssets;
                    int slash = mapped.LastIndexOf('/');
                    folder = slash < 0 ? string.Empty : mapped.Substring(0, slash);
                    projectFolders.Add(folder);
                }

                foreach (string fullName in SourceTypeScanner.ScanTopLevelTypes(File.ReadAllText(file)))
                {
                    if (!byFullName.ContainsKey(fullName))
                        byFullName.Add(fullName, new SourceTypeDeclaration(fullName, "Assets/" + relativeToAssets, folder, isProject));
                }
            }
            return new SourceTypeIndex(byFullName, projectFolders.OrderBy(path => path, StringComparer.Ordinal).ToList());
        }

        private static bool CompilesIntoAssemblyCSharp(string assetsPath, string relativeToAssets, Dictionary<string, bool> asmdefFolders)
        {
            string[] segments = relativeToAssets.Split('/');
            if (segments[0] == "Plugins" || segments[0] == "Standard Assets")
                return false;
            for (int i = 0; i < segments.Length - 1; i++)
                if (segments[i] == "Editor")
                    return false;

            string directory = assetsPath;
            for (int i = 0; i < segments.Length - 1; i++)
            {
                directory = Path.Combine(directory, segments[i]);
                if (!asmdefFolders.TryGetValue(directory, out bool hasAsmdef))
                {
                    hasAsmdef = Directory.EnumerateFiles(directory, "*.asmdef").Any() || Directory.EnumerateFiles(directory, "*.asmref").Any();
                    asmdefFolders.Add(directory, hasAsmdef);
                }
                if (hasAsmdef)
                    return false;
            }
            return true;
        }

        private static string ToForwardSlashes(string path)
        {
            return path.Replace('\\', '/');
        }
    }
}
