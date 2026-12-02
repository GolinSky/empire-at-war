using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using Object = UnityEngine.Object;

namespace EmpireAtWar.Tests.Editor
{
    // Rename safety: AssetRegistrations.RegisterShared<T>() loads typeof(T).Name, and many sites load
    // Load<T>(nameof(T)). A renamed data class must keep an Addressables entry under its new name.
    [Category("Core")]
    public sealed class ClassNameDataAssetAddressablesTests
    {
        // RegisterShared<T> itself forwards its generic parameter; it names no asset.
        private const string FORWARDED_GENERIC = "T";
        private static readonly Regex REGISTER_SHARED_CALL = new Regex(@"RegisterShared<(\w+)>\(");
        private static readonly Regex LOAD_BY_CLASS_NAME = new Regex(@"(?:Load|BeginPreload)<(\w+)>\(nameof\(\1\)\)");

        [Test]
        public void EveryDataAssetLoadedByClassName_ResolvesToAnAssetOfThatType()
        {
            Dictionary<string, string> sites = new Dictionary<string, string>();
            foreach (RenameSafetyLookup.SourceMatch site in RenameSafetyLookup.ScanProductionSources(REGISTER_SHARED_CALL)
                         .Concat(RenameSafetyLookup.ScanProductionSources(LOAD_BY_CLASS_NAME)))
            {
                string typeName = site.Match.Groups[1].Value;
                if (typeName != FORWARDED_GENERIC) sites[typeName] = site.Location;
            }
            Assert.That(sites, Is.Not.Empty, "No class-name load sites found; the scan patterns are stale.");

            foreach (KeyValuePair<string, string> site in sites)
            {
                Type dataType = RenameSafetyLookup.FindProductionType(site.Key, typeof(Object), site.Value);
                string path = RenameSafetyLookup.ResolveAssetPath(dataType.Name);
                Object asset = AssetDatabase.LoadAssetAtPath(path, dataType);
                Assert.That(asset, Is.Not.Null, $"{site.Value}: key {dataType.Name} must load a {dataType.Name} ({path}).");
            }
        }
    }
}
