using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;

namespace EmpireAtWar.Game.Editor.Packaging
{
    /// <summary>
    /// Which project files the package holds: the manifest's roots plus everything they use, except this game's content.
    /// </summary>
    public sealed class PackageContents
    {
        private static readonly Regex ShaderInclude = new Regex("^\\s*#include(?:_with_pragmas)?\\s+\"([^\"]+)\"", RegexOptions.Multiline);
        private static readonly string[] ShaderExtensions = { ".shader", ".hlsl", ".cginc", ".compute" };

        private readonly PackageManifest _manifest;
        private readonly Regex _content;
        private readonly Dictionary<string, List<string>> _dependencies = new Dictionary<string, List<string>>();
        private readonly HashSet<string> _roots = new HashSet<string>();

        /// <summary>Source path of every packaged file, without the <c>.meta</c> files, to its report category.</summary>
        public SortedDictionary<string, string> Files { get; } = new SortedDictionary<string, string>(StringComparer.Ordinal);

        /// <summary>Packages whose assets a packaged file uses.</summary>
        public SortedSet<string> UsedPackages { get; } = new SortedSet<string>(StringComparer.Ordinal);

        /// <summary>Content files inside a root folder; they stay in this project.</summary>
        public List<string> ContentInRoots { get; } = new List<string>();

        public PackageContents(PackageManifest manifest)
        {
            _manifest = manifest;
            _content = ToRegex(manifest.contentFolders);
            AddRoots(manifest.codeRoots, "code");
            AddRoots(manifest.vendorRoots, "vendor code");
            AddRoots(manifest.assetRoots, "root assets");
            AddDependencies();
        }

        /// <summary>
        /// Each root asset with the content it reaches through copied support assets. The walk stops at other roots:
        /// they report their own leaks. The value is the asset that holds the reference.
        /// </summary>
        public SortedDictionary<string, SortedDictionary<string, string>> FindLeaks()
        {
            var leaks = new SortedDictionary<string, SortedDictionary<string, string>>(StringComparer.Ordinal);
            foreach (string root in _roots)
            {
                var found = new SortedDictionary<string, string>(StringComparer.Ordinal);
                var visited = new HashSet<string> { root };
                var pending = new Stack<string>();
                pending.Push(root);
                while (pending.Count > 0)
                {
                    string user = pending.Pop();
                    foreach (string used in _dependencies[user])
                    {
                        if (IsContent(used)) found.TryAdd(used, user);
                        else if (!_roots.Contains(used) && visited.Add(used)) pending.Push(used);
                    }
                }

                if (found.Count > 0) leaks.Add(root, found);
            }

            return leaks;
        }

        private bool IsContent(string path) => _content.IsMatch(path);

        private void AddRoots(string[] roots, string category)
        {
            Regex excluded = ToRegex(_manifest.excluded);
            foreach (string root in roots)
            {
                if (!Directory.Exists(root) && !File.Exists(root)) throw new FileNotFoundException("Package root not found.", root);
                IEnumerable<string> files = Directory.Exists(root)
                    ? Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
                    : new[] { root };
                foreach (string file in files.Select(file => file.Replace('\\', '/')))
                {
                    // Without a .meta it is not an asset (the .meta itself, dot files, folders ending in ~).
                    if (!File.Exists(file + ".meta") || excluded.IsMatch(file)) continue;
                    if (IsContent(file)) ContentInRoots.Add(file);
                    else if (_roots.Add(file)) Files.Add(file, category);
                }
            }
        }

        private void AddDependencies()
        {
            var pending = new Queue<string>(_roots);
            while (pending.Count > 0)
            {
                string user = pending.Dequeue();
                var used = new List<string>();
                _dependencies.Add(user, used);
                foreach (string dependency in AssetDatabase.GetDependencies(user, false).Concat(GetShaderIncludes(user))
                             .Concat(GetVendorScripts(user)))
                {
                    if (dependency.StartsWith("Packages/", StringComparison.Ordinal))
                        UsedPackages.Add(dependency.Split('/')[1]);
                    if (dependency == user || !dependency.StartsWith("Assets/", StringComparison.Ordinal)) continue;

                    used.Add(dependency);
                    if (IsContent(dependency) || Files.ContainsKey(dependency)) continue;
                    Files.Add(dependency, "support: " + string.Join("/", dependency.Split('/').Skip(1).Take(2)));
                    pending.Enqueue(dependency);
                }
            }
        }

        // GetDependencies does not list the include files of a shader.
        private static IEnumerable<string> GetShaderIncludes(string path)
        {
            if (!ShaderExtensions.Contains(Path.GetExtension(path))) yield break;
            string projectFolder = Path.GetFullPath(".").Replace('\\', '/') + "/";
            foreach (Match match in ShaderInclude.Matches(File.ReadAllText(path)))
            {
                string include = match.Groups[1].Value;
                string file = include.StartsWith("Assets/", StringComparison.Ordinal)
                    ? include
                    : Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path), include)).Replace('\\', '/').Replace(projectFolder, "");
                // Built-in includes such as UnityCG.cginc live in the Editor, not next to the shader.
                if (File.Exists(file)) yield return file;
            }
        }

        // A vendor script needs the scripts of the same vendor whose types it names. A type has the name of its file.
        private IEnumerable<string> GetVendorScripts(string path)
        {
            if (_roots.Contains(path) || !path.StartsWith("Assets/ThirdParty/", StringComparison.Ordinal)
                || !path.EndsWith(".cs", StringComparison.Ordinal)) yield break;
            var words = new HashSet<string>(Regex.Matches(File.ReadAllText(path), "\\w+").Select(match => match.Value));
            string vendorFolder = string.Join("/", path.Split('/').Take(3));
            foreach (string script in Directory.EnumerateFiles(vendorFolder, "*.cs", SearchOption.AllDirectories))
                if (words.Contains(Path.GetFileNameWithoutExtension(script))) yield return script.Replace('\\', '/');
        }

        private static Regex ToRegex(string[] paths) => new Regex(
            "^(" + string.Join("|", paths.Select(path => Regex.Escape(path).Replace("\\*", "[^/]*"))) + ")(/|$)");
    }
}
