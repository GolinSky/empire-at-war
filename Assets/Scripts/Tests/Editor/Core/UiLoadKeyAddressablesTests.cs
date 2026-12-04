using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using EmpireAtWar.Ui.Base;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    // Rename safety: UiService.CreateUi<T>() loads the prefab keyed by typeof(T).Name, and the preload lists name
    // the same prefabs by string. A renamed UI class must keep a matching Addressables entry and preload key.
    // LoadingUi is not loaded by key: it lives in its scene and is injected (LoadingUiController).
    [Category("Core")]
    public sealed class UiLoadKeyAddressablesTests
    {
        // UiController and UiService forward their own generic parameter; it names no prefab.
        private const string FORWARDED_GENERIC = "TUi";
        private static readonly Regex CREATE_UI_CALL = new Regex(@"CreateUi<(\w+)>\(\)");
        // Prefab preloads by component type: BeginPreloadComponent<T>(nameof(X)); the key must name T.
        private static readonly Regex UI_PRELOAD_CALL = new Regex(@"BeginPreloadComponent<(\w+)>\(nameof\((\w+)\)\)");
        // UiBattlePreload preloads every battle screen; at least this many keys prove the scan still matches.
        private const int MIN_PRELOAD_KEYS = 20;

        [Test]
        public void EveryCreateUiCallSite_ResolvesToAPrefabCarryingThatUi()
        {
            List<RenameSafetyLookup.SourceMatch> sites = RenameSafetyLookup.ScanProductionSources(CREATE_UI_CALL)
                .Where(site => site.Match.Groups[1].Value != FORWARDED_GENERIC)
                .ToList();
            Assert.That(sites, Is.Not.Empty, "No CreateUi<T>() call sites found; the scan pattern is stale.");

            foreach (RenameSafetyLookup.SourceMatch site in sites)
            {
                Type uiType = RenameSafetyLookup.FindProductionType(site.Match.Groups[1].Value, typeof(BaseUi), site.Location);
                AssertPrefabCarries(uiType.Name, uiType, site.Location);
            }
        }

        [Test]
        public void EveryUiPreloadKey_ResolvesToAPrefabCarryingTheNamedComponent()
        {
            Dictionary<string, string> keys = new Dictionary<string, string>();
            foreach (RenameSafetyLookup.SourceMatch site in RenameSafetyLookup.ScanProductionSources(UI_PRELOAD_CALL))
            {
                Assert.That(site.Match.Groups[2].Value, Is.EqualTo(site.Match.Groups[1].Value),
                    $"{site.Location}: the preload key must name the preloaded component.");
                keys[site.Match.Groups[2].Value] = site.Location;
            }
            Assert.That(keys.Count, Is.GreaterThanOrEqualTo(MIN_PRELOAD_KEYS), "Preload call sites were not found.");

            foreach (KeyValuePair<string, string> pair in keys)
            {
                // The key names a class: renaming the class without its Addressables entry leaves a stale preload.
                Type componentType = RenameSafetyLookup.FindProductionType(pair.Key, typeof(MonoBehaviour), pair.Value);
                AssertPrefabCarries(pair.Key, componentType, pair.Value);
            }
        }

        private static void AssertPrefabCarries(string key, Type componentType, string location)
        {
            string path = RenameSafetyLookup.ResolveAssetPath(key);
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.That(prefab, Is.Not.Null, $"{location}: key {key} must load a prefab ({path}).");
            Assert.That(prefab.GetComponent(componentType), Is.Not.Null,
                $"{location}: prefab {path} for key {key} has no {componentType.Name} on its root.");
        }
    }
}
