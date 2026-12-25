using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Editor;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.Compilation;
using UnityEditor.PackageManager;
using UnityEngine;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace EmpireAtWar.Game.Editor.Packaging
{
    /// <summary>
    /// Builds the reusable RTS package folder from this project. Only reads the project; asset ids stay the same because
    /// every file is copied with its <c>.meta</c>.
    /// </summary>
    public static class PackageBuildCommand
    {
        private const string MANIFEST_PATH = "Tools/RtsCore/package-manifest.json";
        private const string PROJECT_PACKAGES_PATH = "Packages/manifest.json";
        private const string FACTION_CATALOG_PATH = "Assets/Settings/Data/Factions/Shared/FactionCatalog.asset";
        private const string PLANET_CATALOG_PATH = "Assets/Settings/Data/Models/Map/PlanetCatalog.asset";
        private const string DRY_RUN_REPORT_FOLDER = "Logs/RtsCorePackage";
        private const string REPORT_FILE = "build-report.json";
        private const string ASMDEF_EXTENSION = ".asmdef";

        private static readonly string[] TextExtensions =
        {
            ".cs", ".json", ".txt", ".md", ".csv", ".shader", ".hlsl", ".uss", ".uxml", ".asset", ".prefab", ".unity", ".mat"
        };

        // Loose vendor scripts see every assembly in this project; an assembly definition has to name them.
        private static readonly string[] VendorReferences =
        {
            "Unity.RenderPipelines.Core.Runtime", "Unity.RenderPipelines.Universal.Runtime", "Unity.TextMeshPro", "UnityEngine.UI"
        };

        [CliCommand("rts_core_package_build", "Copies the reusable RTS code and its assets into a Unity package folder and reports this game's content that the package still uses.")]
        public static object Build(
            [CliArg("output", "Package folder. Everything in it except .git is replaced.")] string output,
            [CliArg("dry_run", "Only write the report, to Logs/RtsCorePackage.")] bool dryRun = false)
        {
            var manifest = JsonConvert.DeserializeObject<PackageManifest>(File.ReadAllText(MANIFEST_PATH));
            var contents = new PackageContents(manifest);
            SortedDictionary<string, SortedDictionary<string, string>> leaks = contents.FindLeaks();
            SortedDictionary<string, string> vendorAssemblies = CreateVendorAssemblies(contents, out string[] scriptsWithoutAssembly);
            SortedDictionary<string, string> registryPackages = FindPackages(contents, out SortedDictionary<string, string> gitPackages,
                out SortedSet<string> missingAssemblies);
            SortedDictionary<string, SortedSet<string>> contentNames = FindContentNames(manifest, contents);

            var sizes = contents.Files.GroupBy(file => file.Value).OrderBy(group => group.Key, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => new
                {
                    files = group.Count(),
                    megabytes = Math.Round(group.Sum(file => new FileInfo(file.Key).Length) / 1048576.0, 2)
                });
            var leakCounts = leaks.OrderByDescending(leak => leak.Value.Count).ToDictionary(leak => leak.Key, leak => leak.Value.Count);
            var leakedAssets = leaks.SelectMany(leak => leak.Value.Keys).GroupBy(asset => asset)
                .OrderByDescending(group => group.Count()).ToDictionary(group => group.Key, group => group.Count());

            string reportFolder = dryRun ? DRY_RUN_REPORT_FOLDER : output;
            if (dryRun) Directory.CreateDirectory(reportFolder);
            else
            {
                ClearOutput(output, manifest.name);
                CopyFiles(contents.Files.Keys, output);
                foreach (KeyValuePair<string, string> assembly in vendorAssemblies)
                    WriteGenerated(output, assembly.Key, assembly.Value, "AssemblyDefinitionImporter");
                WriteGenerated(output, "package.json", CreatePackageJson(manifest, registryPackages), "PackageManifestImporter");
                WriteGenerated(output, "README.md", CreateReadme(manifest, gitPackages), "TextScriptImporter");
                WriteGenerated(output, "addressables-manifest.json", ToJson(FindAddressables(contents)), "TextScriptImporter");
            }

            WriteGenerated(reportFolder, REPORT_FILE, ToJson(new
            {
                manifest.version,
                sizes,
                leakCounts,
                leakedAssets,
                leaks,
                generatedAssemblies = vendorAssemblies.Keys,
                scriptsWithoutAssembly,
                missingAssemblies,
                registryPackages,
                gitPackages,
                contentNames,
                contentInRoots = contents.ContentInRoots.OrderBy(path => path, StringComparer.Ordinal),
                files = contents.Files.Keys
            }), "TextScriptImporter");

            return new
            {
                manifest.version,
                report = $"{reportFolder}/{REPORT_FILE}",
                files = contents.Files.Count,
                sizes,
                rootsWithLeaks = leaks.Count,
                leakedAssets = leakedAssets.Count,
                generatedAssemblies = vendorAssemblies.Keys,
                scriptsWithoutAssembly,
                missingAssemblies,
                filesWithContentNames = contentNames.Count
            };
        }

        private static string ToOutputPath(string assetPath) => assetPath.Substring("Assets/".Length);

        private static void ClearOutput(string output, string packageName)
        {
            string packageJson = Path.Combine(output, "package.json");
            Directory.CreateDirectory(output);
            string[] entries = Directory.GetFileSystemEntries(output).Where(entry => Path.GetFileName(entry) != ".git").ToArray();
            if (entries.Length > 0 && (!File.Exists(packageJson) || (string)JObject.Parse(File.ReadAllText(packageJson))["name"] != packageName))
                throw new InvalidOperationException($"{output} is not empty and does not hold {packageName}; nothing was changed.");

            // package.json goes last, so a run that stops half-way can be repeated.
            foreach (string entry in entries.OrderBy(entry => entry == packageJson))
            {
                if (Directory.Exists(entry)) Directory.Delete(entry, true);
                else File.Delete(entry);
            }
        }

        private static void CopyFiles(IEnumerable<string> files, string output)
        {
            var folders = new HashSet<string> { "Assets" };
            foreach (string file in files)
            {
                string target = Path.Combine(output, ToOutputPath(file));
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(file, target);
                File.Copy(file + ".meta", target + ".meta");
                for (string folder = GetFolder(file); folders.Add(folder); folder = GetFolder(folder))
                    File.Copy(folder + ".meta", Path.Combine(output, ToOutputPath(folder)) + ".meta");
            }
        }

        private static string GetFolder(string path) => path.Substring(0, path.LastIndexOf('/'));

        // A package gets no Assembly-CSharp: vendor scripts that had no assembly definition here need one there.
        private static SortedDictionary<string, string> CreateVendorAssemblies(PackageContents contents, out string[] scriptsWithoutAssembly)
        {
            var assemblyFolders = new HashSet<string>(contents.Files.Keys
                .Where(file => file.EndsWith(ASMDEF_EXTENSION, StringComparison.Ordinal) || file.EndsWith(".asmref", StringComparison.Ordinal))
                .Select(GetFolder));
            var assemblies = new SortedDictionary<string, string>(StringComparer.Ordinal);
            var uncovered = new List<string>();
            foreach (string script in contents.Files.Keys.Where(file => file.EndsWith(".cs", StringComparison.Ordinal)))
            {
                string folder = GetFolder(script);
                while (folder != "Assets" && !assemblyFolders.Contains(folder)) folder = GetFolder(folder);
                if (folder != "Assets") continue;

                string[] parts = script.Split('/');
                if (parts.Length < 4 || parts[1] != "ThirdParty")
                {
                    uncovered.Add(script);
                    continue;
                }

                string vendorFolder = string.Join("/", parts.Take(3));
                string vendorAssembly = "RtsCore.Vendor." + Regex.Replace(parts[2], "[^A-Za-z0-9]", "");
                int editorIndex = Array.IndexOf(parts, "Editor");
                bool isEditor = editorIndex >= 0;
                string assemblyFolder = isEditor ? string.Join("/", parts.Take(editorIndex + 1)) : vendorFolder;
                string assembly = isEditor
                    ? $"{vendorAssembly}.{Regex.Replace(string.Join(".", parts.Skip(3).Take(editorIndex - 2)), "[^A-Za-z0-9.]", "")}"
                    : vendorAssembly;
                assemblies[$"{ToOutputPath(assemblyFolder)}/{assembly}{ASMDEF_EXTENSION}"] = ToJson(new
                {
                    name = assembly,
                    references = VendorReferences.Concat(isEditor ? new[] { vendorAssembly } : new string[0]),
                    includePlatforms = isEditor ? new[] { "Editor" } : new string[0]
                });
            }

            scriptsWithoutAssembly = uncovered.ToArray();
            return assemblies;
        }

        /// <summary>
        /// Packages the packaged assemblies name in their assembly definition or call in compiled code, and the packages
        /// whose assets are used. Unity installs registry packages from package.json; a game must add git packages itself.
        /// </summary>
        private static SortedDictionary<string, string> FindPackages(PackageContents contents,
            out SortedDictionary<string, string> gitPackages, out SortedSet<string> missingAssemblies)
        {
            var packages = new Dictionary<string, PackageInfo>();
            var modules = new HashSet<string>();
            missingAssemblies = new SortedSet<string>(StringComparer.Ordinal);
            var loadedAssemblies = AppDomain.CurrentDomain.GetAssemblies().GroupBy(assembly => assembly.GetName().Name)
                .ToDictionary(group => group.Key, group => group.First());

            foreach (string path in contents.Files.Keys.Where(file => file.EndsWith(ASMDEF_EXTENSION, StringComparison.Ordinal)))
            {
                JObject definition = JObject.Parse(File.ReadAllText(path));
                foreach (string reference in definition["references"]?.Values<string>() ?? Enumerable.Empty<string>())
                {
                    string referencePath = CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyReference(reference);
                    if (referencePath == null) continue; // An optional reference this project does not install either.
                    if (referencePath.StartsWith("Packages/", StringComparison.Ordinal)) AddPackage(PackageInfo.FindForAssetPath(referencePath));
                    else if (!contents.Files.ContainsKey(referencePath)) missingAssemblies.Add($"{definition["name"]} -> {reference}");
                }

                if (!loadedAssemblies.TryGetValue((string)definition["name"], out System.Reflection.Assembly compiled)) continue;
                foreach (System.Reflection.AssemblyName reference in compiled.GetReferencedAssemblies())
                {
                    if (loadedAssemblies.TryGetValue(reference.Name, out System.Reflection.Assembly used))
                        AddPackage(PackageInfo.FindForAssembly(used));
                    // UnityEngine.NVIDIAModule -> com.unity.modules.nvidia: a new project does not switch every module on.
                    Match module = Regex.Match(reference.Name, "^UnityEngine\\.(\\w+)Module$");
                    if (module.Success) modules.Add("com.unity.modules." + module.Groups[1].Value.ToLowerInvariant());
                }
            }

            foreach (string package in contents.UsedPackages) AddPackage(PackageInfo.FindForAssetPath("Packages/" + package));

            var registryPackages = new SortedDictionary<string, string>(StringComparer.Ordinal);
            gitPackages = new SortedDictionary<string, string>(StringComparer.Ordinal);
            JToken projectPackages = JObject.Parse(File.ReadAllText(PROJECT_PACKAGES_PATH))["dependencies"];
            foreach (PackageInfo package in packages.Values)
            {
                SortedDictionary<string, string> target = package.source == PackageSource.Git ? gitPackages : registryPackages;
                target.Add(package.name, (string)projectPackages[package.name] ?? package.version);
            }

            // Modules that are always on (Core, TextRendering) have no package.
            foreach (string module in modules)
            {
                string version = (string)projectPackages[module];
                if (version != null) registryPackages[module] = version;
            }

            return registryPackages;

            // Null for an assembly that ships with the Editor.
            void AddPackage(PackageInfo package)
            {
                if (package != null) packages[package.name] = package;
            }
        }

        private static IEnumerable<object> FindAddressables(PackageContents contents)
        {
            var entries = new List<AddressableAssetEntry>();
            AddressableAssetSettingsDefaultObject.Settings.GetAllAssets(entries, false);
            return entries.Where(entry => contents.Files.ContainsKey(entry.AssetPath))
                .OrderBy(entry => entry.AssetPath, StringComparer.Ordinal)
                .Select(entry => new
                {
                    path = ToOutputPath(entry.AssetPath),
                    entry.guid,
                    entry.address,
                    group = entry.parentGroup.Name,
                    labels = entry.labels.OrderBy(label => label, StringComparer.Ordinal)
                });
        }

        // Matches whole words of an identifier: "Venator" in "VenatorShipView", not "Empire" in "EmpireAtWar".
        private static SortedDictionary<string, SortedSet<string>> FindContentNames(PackageManifest manifest, PackageContents contents)
        {
            UnitCatalog units = EditorUnitCatalog.Load();
            string[] names = units.Ships.Select(unit => unit.Key).Concat(units.Squadrons.Select(unit => unit.Key))
                .Concat(AssetDatabase.LoadAssetAtPath<FactionCatalog>(FACTION_CATALOG_PATH).Factions.Select(faction => faction.Key))
                .Concat(AssetDatabase.LoadAssetAtPath<PlanetCatalog>(PLANET_CATALOG_PATH).Planets.Select(planet => planet.Key))
                .Distinct().Except(manifest.ignoredContentNames).OrderByDescending(name => name.Length).ToArray();
            var pattern = new Regex($"({string.Join("|", names.Select(Regex.Escape))})(?!AtWar|[a-z])", RegexOptions.Compiled);

            var found = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
            foreach (string file in contents.Files.Keys)
            {
                string text = Path.GetFileName(file);
                if (TextExtensions.Contains(Path.GetExtension(file))) text += "\n" + File.ReadAllText(file);
                var matches = new SortedSet<string>(pattern.Matches(text).Select(match => match.Value), StringComparer.Ordinal);
                if (matches.Count > 0) found.Add(file, matches);
            }

            return found;
        }

        private static string CreatePackageJson(PackageManifest manifest, SortedDictionary<string, string> registryPackages)
        {
            // 6000.4.7f1 -> "6000.4" and "7f1".
            string[] unityVersion = Application.unityVersion.Split('.');
            return ToJson(new
            {
                manifest.name,
                manifest.version,
                manifest.displayName,
                manifest.description,
                unity = $"{unityVersion[0]}.{unityVersion[1]}",
                unityRelease = unityVersion[2],
                author = new { name = manifest.author },
                dependencies = registryPackages
            });
        }

        private static string CreateReadme(PackageManifest manifest, SortedDictionary<string, string> gitPackages) =>
            $@"# {manifest.displayName}

{manifest.description}

Generated by `Tools/RtsCore/Build-Package.ps1` in the source project. Do not edit files here: the next build replaces them.

## Install

1. Use Unity {Application.unityVersion} with the Universal Render Pipeline.
2. Add the git packages below to `dependencies` in the game's `Packages/manifest.json`. A package cannot install git packages by itself.
3. Add this package: `""{manifest.name}"": ""file:<path to this folder>""`, or its git URL with a version tag.
4. Remove Mirror, DOTween and MPUIKit from `Assets` if the project has them: this package brings its own copies.

```json
{string.Join(",\n", gitPackages.Select(package => $"\"{package.Key}\": \"{package.Value}\""))}
```

Unity installs the registry packages listed in `package.json`.

## Files

- `addressables-manifest.json`: the Addressables entries (id, address, group, labels) the game has to create for this package's assets.
- `build-report.json`: contents of this build, and the references to source-game content that are missing here.
".Replace("\r\n", "\n");

        private static string ToJson(object value) => JsonConvert.SerializeObject(value, Formatting.Indented).Replace("\r\n", "\n") + "\n";

        // The id comes from the path, so it stays the same in every build.
        private static void WriteGenerated(string folder, string path, string text, string importer)
        {
            string target = Path.Combine(folder, path);
            File.WriteAllText(target, text);
            using MD5 md5 = MD5.Create();
            string guid = string.Concat(md5.ComputeHash(Encoding.UTF8.GetBytes("RtsCore/" + path)).Select(part => part.ToString("x2")));
            File.WriteAllText(target + ".meta", $"fileFormatVersion: 2\nguid: {guid}\n{importer}:\n  externalObjects: {{}}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n");
        }
    }
}
