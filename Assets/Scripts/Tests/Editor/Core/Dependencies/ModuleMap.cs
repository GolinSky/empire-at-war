using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using EmpireAtWar.Ui.Base;
using UnityEngine;
using VContainer.Unity;
using MvcModel = EmpireAtWar.Core.Model;

namespace EmpireAtWar.Tests.Editor
{
    // Type -> target module for every top-level type in Assembly-CSharp. Source: DependencyModules.txt.
    // Resolution per type, first match wins:
    //   1. a `type <Name> = <Module>` line (simple name must be unique, or a full name);
    //   2. a type deriving BaseUi or UiController whose folder maps into Battle/* -> Ui/Hud;
    //   3. the longest `folder <path> = <Module>` prefix of the file that declares the type.
    // Every declared type in every source file is indexed (SourceTypeIndex), so a file holding several types maps
    // each of them. A compiled type with no source declaration and no module is an error, as are map lines that
    // name a missing folder or type.
    internal sealed class ModuleMap
    {
        private const string HUD_MODULE = "Ui/Hud";

        private static readonly Regex LINE = new Regex(@"^(folder|type)\s+(\S+)\s*=\s*(\S+)$");
        private static readonly Regex MODULE = new Regex(@"^(Core|Composition|Tutorial|Game|(Battle|Ui|Platform)/[A-Za-z]+)$");

        private readonly Dictionary<string, ProductionType> _types;

        private ModuleMap(Dictionary<string, ProductionType> types, List<string> errors, List<string> uiOverrides)
        {
            _types = types;
            Errors = errors;
            UiBaseTypeOverrides = uiOverrides;
        }

        public IReadOnlyList<string> Errors { get; }
        public IReadOnlyList<string> UiBaseTypeOverrides { get; }
        public IEnumerable<ProductionType> Types => _types.Values;

        public bool TryGet(string fullName, out ProductionType type)
        {
            return _types.TryGetValue(fullName, out type);
        }

        public static ModuleMap Build(string mapPath, Assembly assembly, SourceTypeIndex sources)
        {
            List<string> errors = new List<string>();
            Dictionary<string, string> folderModules = new Dictionary<string, string>(StringComparer.Ordinal);
            Dictionary<string, string> typeModules = new Dictionary<string, string>(StringComparer.Ordinal);
            ReadMapFile(mapPath, sources, folderModules, typeModules, errors);

            Dictionary<string, ProductionType> types = new Dictionary<string, ProductionType>(StringComparer.Ordinal);
            List<string> uiOverrides = new List<string>();
            foreach (Type type in assembly.GetTypes().Where(candidate => !candidate.IsNested))
            {
                if (IsGenerated(type))
                    continue;
                string fullName = type.FullName;
                if (!sources.TryGet(fullName, out SourceTypeDeclaration declaration))
                {
                    errors.Add($"unmapped type: {fullName} (compiled, but no source file declares it)");
                    continue;
                }

                string module;
                if (!declaration.IsProject)
                    module = ProductionType.EXTERNAL_MODULE;
                else if (!typeModules.TryGetValue(fullName, out module))
                {
                    module = LongestFolderPrefix(declaration.Folder, folderModules);
                    if (module == null)
                    {
                        errors.Add($"unmapped type: {fullName} ({declaration.FilePath}: no folder line covers '{declaration.Folder}')");
                        continue;
                    }
                    if (module.StartsWith("Battle/", StringComparison.Ordinal) && IsUiScreen(type))
                    {
                        uiOverrides.Add($"{fullName}: {module} -> {HUD_MODULE}");
                        module = HUD_MODULE;
                    }
                }

                types.Add(fullName, new ProductionType(fullName, module,
                    typeof(MonoBehaviour).IsAssignableFrom(type),
                    typeof(IInstaller).IsAssignableFrom(type),
                    typeof(MvcModel).IsAssignableFrom(type)));
            }
            uiOverrides.Sort(StringComparer.Ordinal);
            return new ModuleMap(types, errors, uiOverrides);
        }

        private static void ReadMapFile(string mapPath, SourceTypeIndex sources, Dictionary<string, string> folderModules,
            Dictionary<string, string> typeModules, List<string> errors)
        {
            List<SourceTypeDeclaration> projectTypes = sources.ProjectTypes.ToList();
            string[] lines = File.ReadAllLines(mapPath);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = StripComment(lines[i]);
                if (line.Length == 0)
                    continue;
                string location = $"{Path.GetFileName(mapPath)}:{i + 1}";
                Match match = LINE.Match(line);
                if (!match.Success)
                {
                    errors.Add($"{location}: malformed line '{line}'");
                    continue;
                }
                string kind = match.Groups[1].Value;
                string key = match.Groups[2].Value;
                string module = match.Groups[3].Value;
                if (!MODULE.IsMatch(module))
                {
                    errors.Add($"{location}: unknown module '{module}'");
                    continue;
                }

                if (kind == "folder")
                {
                    if (!sources.ProjectFolders.Any(folder => IsUnder(folder, key)))
                        errors.Add($"{location}: no source file under folder '{key}'");
                    else if (folderModules.ContainsKey(key))
                        errors.Add($"{location}: duplicate folder '{key}'");
                    else
                        folderModules.Add(key, module);
                    continue;
                }

                List<SourceTypeDeclaration> matches = projectTypes.Where(candidate => NameMatches(candidate.FullName, key)).ToList();
                if (matches.Count != 1)
                    errors.Add($"{location}: type '{key}' matches {matches.Count} project types" +
                               (matches.Count > 1 ? $" ({string.Join(", ", matches.Select(candidate => candidate.FullName))}); use the full name" : string.Empty));
                else if (typeModules.ContainsKey(matches[0].FullName))
                    errors.Add($"{location}: duplicate type '{key}'");
                else
                    typeModules.Add(matches[0].FullName, module);
            }
        }

        private static string LongestFolderPrefix(string folder, Dictionary<string, string> folderModules)
        {
            string best = null;
            foreach (string prefix in folderModules.Keys)
                if (IsUnder(folder, prefix) && (best == null || prefix.Length > best.Length))
                    best = prefix;
            return best == null ? null : folderModules[best];
        }

        private static bool IsUnder(string folder, string prefix)
        {
            return folder == prefix || folder.StartsWith(prefix + "/", StringComparison.Ordinal);
        }

        private static bool NameMatches(string fullName, string key)
        {
            if (key.Contains('.'))
                return fullName == key;
            int dot = fullName.LastIndexOf('.');
            string simple = dot < 0 ? fullName : fullName.Substring(dot + 1);
            int tick = simple.IndexOf('`');
            return (tick < 0 ? simple : simple.Substring(0, tick)) == key;
        }

        private static bool IsUiScreen(Type type)
        {
            return typeof(BaseUi).IsAssignableFrom(type) || typeof(UiController).IsAssignableFrom(type);
        }

        // Compiler, Burst, Unity source-generator and Mirror weaver output has no source declaration.
        private static bool IsGenerated(Type type)
        {
            string name = type.Name;
            return type.IsDefined(typeof(CompilerGeneratedAttribute), false)
                   || name.StartsWith("<", StringComparison.Ordinal)
                   || name.StartsWith("$", StringComparison.Ordinal)
                   || name.StartsWith("__", StringComparison.Ordinal)
                   || name.StartsWith("UnitySourceGenerated", StringComparison.Ordinal)
                   || type.Namespace == "Mirror";
        }

        private static string StripComment(string line)
        {
            int hash = line.IndexOf('#');
            return (hash < 0 ? line : line.Substring(0, hash)).Trim();
        }
    }
}
