using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace EmpireAtWar.Tests.Editor
{
    // Every top-level type declared in the source files of the production assemblies, keyed by CLR full name:
    // Assets/Scripts and Assets/Game minus Tests and Editor folders.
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

        public IEnumerable<SourceTypeDeclaration> ProjectTypes => _byFullName.Values;

        public bool TryGet(string fullName, out SourceTypeDeclaration declaration)
        {
            return _byFullName.TryGetValue(fullName, out declaration);
        }

        public static SourceTypeIndex Build(string assetsPath)
        {
            Dictionary<string, SourceTypeDeclaration> byFullName = new Dictionary<string, SourceTypeDeclaration>();
            HashSet<string> projectFolders = new HashSet<string>();

            foreach (string root in new[] { SCRIPTS_FOLDER, GAME_FOLDER })
            {
                foreach (string file in Directory.EnumerateFiles(Path.Combine(assetsPath, root), "*.cs", SearchOption.AllDirectories))
                {
                    string relativeToAssets = ToForwardSlashes(file.Substring(assetsPath.Length).TrimStart('/', '\\'));
                    if (!IsProductionFile(relativeToAssets))
                        continue;

                    string mapped = root == SCRIPTS_FOLDER ? relativeToAssets.Substring(SCRIPTS_FOLDER.Length + 1) : relativeToAssets;
                    int slash = mapped.LastIndexOf('/');
                    string folder = slash < 0 ? string.Empty : mapped.Substring(0, slash);
                    projectFolders.Add(folder);

                    foreach (string fullName in SourceTypeScanner.ScanTopLevelTypes(File.ReadAllText(file)))
                    {
                        if (!byFullName.ContainsKey(fullName))
                            byFullName.Add(fullName, new SourceTypeDeclaration(fullName, "Assets/" + relativeToAssets, folder));
                    }
                }
            }
            return new SourceTypeIndex(byFullName, projectFolders.OrderBy(path => path, StringComparer.Ordinal).ToList());
        }

        private static bool IsProductionFile(string relativeToAssets)
        {
            return !relativeToAssets.StartsWith(SCRIPTS_FOLDER + "/Tests/", StringComparison.Ordinal)
                   && !relativeToAssets.Split('/').Contains("Editor");
        }

        private static string ToForwardSlashes(string path)
        {
            return path.Replace('\\', '/');
        }
    }
}
