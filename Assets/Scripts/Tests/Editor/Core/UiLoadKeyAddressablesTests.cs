using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using EmpireAtWar.Battle.Flow;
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
        private static readonly Regex UI_PRELOAD_CALL =
            new Regex(@"BeginPreload<GameObject>\((?:nameof\((\w+)\)|""(\w+Ui)"")\)");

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
            Dictionary<string, string> keys = BattleUiKeys().ToDictionary(key => key, _ => "BattleAssetPreload.UI_KEYS");
            foreach (RenameSafetyLookup.SourceMatch site in RenameSafetyLookup.ScanProductionSources(UI_PRELOAD_CALL))
            {
                string key = site.Match.Groups[1].Success ? site.Match.Groups[1].Value : site.Match.Groups[2].Value;
                keys[key] = site.Location;
            }
            Assert.That(keys.Count, Is.GreaterThan(BattleUiKeys().Length), "Preload call sites were not found.");

            foreach (KeyValuePair<string, string> pair in keys)
            {
                // A string key must still name a class: renaming the class without the key leaves a stale preload.
                Type componentType = RenameSafetyLookup.FindProductionType(pair.Key, typeof(MonoBehaviour), pair.Value);
                AssertPrefabCarries(pair.Key, componentType, pair.Value);
            }
        }

        private static string[] BattleUiKeys()
        {
            FieldInfo field = typeof(BattleAssetPreload).GetField("UI_KEYS", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, "BattleAssetPreload.UI_KEYS moved; update this test.");
            return (string[])field.GetValue(null);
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
