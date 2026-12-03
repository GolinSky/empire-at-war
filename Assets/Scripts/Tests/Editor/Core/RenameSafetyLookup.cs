using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using EmpireAtWar.Platform.Assets;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    // Shared lookups for the rename-safety fixtures: production load sites read from source, production types by
    // simple name, and the Addressables entry a runtime key resolves to (AssetMappingData first, then the address).
    internal static class RenameSafetyLookup
    {
        private const string MAPPING_PATH = "Assets/Settings/AssetMappingData.asset";
        private const string PRODUCTION_ASSEMBLY = "Assembly-CSharp";

        public static List<SourceMatch> ScanProductionSources(Regex pattern)
        {
            string root = Path.Combine(Application.dataPath, "Scripts");
            string testsFolder = Path.Combine(root, "Tests") + Path.DirectorySeparatorChar;
            List<SourceMatch> matches = new List<SourceMatch>();
            foreach (string file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                if (Path.GetFullPath(file).StartsWith(Path.GetFullPath(testsFolder), StringComparison.OrdinalIgnoreCase))
                    continue;
                string[] lines = File.ReadAllLines(file);
                for (int i = 0; i < lines.Length; i++)
                    foreach (Match match in pattern.Matches(lines[i]))
                        matches.Add(new SourceMatch($"{Path.GetFileName(file)}:{i + 1}", match));
            }
            return matches;
        }

        public static Type FindProductionType(string simpleName, Type baseType, string location)
        {
            Type[] candidates = AppDomain.CurrentDomain.GetAssemblies()
                .Single(assembly => assembly.GetName().Name == PRODUCTION_ASSEMBLY)
                .GetTypes()
                .Where(type => type.Name == simpleName && !type.IsGenericTypeDefinition && baseType.IsAssignableFrom(type))
                .ToArray();
            Assert.That(candidates, Has.Length.EqualTo(1),
                $"{location}: expected one {baseType.Name} named {simpleName}, found [{string.Join(", ", candidates.Select(t => t.FullName))}].");
            return candidates[0];
        }

        public static string ResolveAssetPath(string key)
        {
            AssetMappingData mapping = AssetDatabase.LoadAssetAtPath<AssetMappingData>(MAPPING_PATH);
            Assert.That(mapping, Is.Not.Null, MAPPING_PATH);
            AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;
            string resolved = mapping.GetAssetKey(key);
            AddressableAssetEntry entry = settings.FindAssetEntry(resolved);
            if (entry == null)
            {
                AddressableAssetEntry[] byAddress = settings.groups
                    .Where(group => group != null)
                    .SelectMany(group => group.entries)
                    .Where(candidate => candidate.address == resolved)
                    .ToArray();
                Assert.That(byAddress, Has.Length.EqualTo(1), $"Addressable key {key} ({resolved}) must match one entry.");
                entry = byAddress[0];
            }
            return entry.AssetPath;
        }

        public readonly struct SourceMatch
        {
            public string Location { get; }
            public Match Match { get; }

            public SourceMatch(string location, Match match)
            {
                Location = location;
                Match = match;
            }
        }
    }
}
