using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Health;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Read-only checks of the saved Lucrehulk replacement: no reference to the old OBJ art, no null entries in the
/// rebuilt bindings, every hardpoint bound and targetable, helpers absent, preview/wreck geometry from the new hull.
/// Run: unity command script run --file Tools/Blender/LucrehulkReplacement/Verify.cs --entry VerifyLucrehulk.Main --json
/// </summary>
public static class VerifyLucrehulk
{
    private const string VIEW = "Assets/Prefabs/Models/Ships/Separatist/View/LucrehulkShipView.prefab";
    private const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/LucrehulkReinforcementView.prefab";
    private const string WRECK = "Assets/Prefabs/Models/Wrecks/LucrehulkWreckView.prefab";
    private const string VISUAL = "Assets/Prefabs/Models/Ships/Separatist/Models/Lucrehulk.prefab";
    private static readonly string[] OLD_ART =
    {
        "Assets/Art/Models/SeparatistShips/Lucrehulk/Lucrehulk.obj",
        "Assets/Art/Materials/Models/SeparatistShips/Lucrehulk/Lucrehulk_Slot019.mat",
        "Assets/Art/Materials/Models/SeparatistShips/Lucrehulk/Lucrehulk_Slot020.mat",
        "Assets/Art/Materials/Models/SeparatistShips/Lucrehulk/Lucrehulk_Slot021.mat",
        "Assets/Art/Materials/Models/SeparatistShips/Lucrehulk/Lucrehulk_Slot022.mat",
    };

    public static string Main()
    {
        var problems = new List<string>();
        var facts = new List<string>();
        var oldGuids = new HashSet<string>(OLD_ART.Select(AssetDatabase.AssetPathToGUID).Where(g => !string.IsNullOrEmpty(g)));
        foreach (string path in new[] { VIEW, PREVIEW, WRECK, VISUAL })
        {
            string[] dependencies = AssetDatabase.GetDependencies(path, true);
            foreach (string dependency in dependencies.Where(d => oldGuids.Contains(AssetDatabase.AssetPathToGUID(d))))
                problems.Add($"{path} still depends on old art {dependency}");
            foreach (string dependency in dependencies.Where(d => d.Contains("Lucrehulk_Set0") || d.Contains("Lucrehulk_Slot02")))
                problems.Add($"{path} still depends on old texture {dependency}");
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            foreach (Transform t in prefab.GetComponentsInChildren<Transform>(true))
                if (t.GetComponents<Component>().Any(c => c == null)) problems.Add($"{path}: missing script on {t.name}");
            foreach (MeshRenderer renderer in prefab.GetComponentsInChildren<MeshRenderer>(true))
                if (renderer.sharedMaterials.Any(m => m == null)) problems.Add($"{path}: null material on {renderer.name}");
        }

        GameObject view = AssetDatabase.LoadAssetAtPath<GameObject>(VIEW);
        foreach (var (type, field) in new[] { ("Ship", "explosionHullRenderers"), ("UnitRenderStateComponent", "meshRenderers"),
                     ("FogVisibilityComponent", "renderers"), ("ShipMoveComponent", "enginePlumes"), ("HealthComponent", "<ShipUnits>k__BackingField"),
                     ("EntityBindings", "<Injectables>k__BackingField"), ("WeaponComponent", "hardPoints") })
        {
            MonoBehaviour component = view.GetComponentsInChildren<MonoBehaviour>(true).Single(c => c.GetType().Name == type);
            SerializedProperty array = new SerializedObject(component).FindProperty(field);
            if (array == null) { problems.Add($"{type}.{field} not found"); continue; }
            int nulls = Enumerable.Range(0, array.arraySize).Count(i => array.GetArrayElementAtIndex(i).objectReferenceValue == null);
            facts.Add($"{type}.{field}={array.arraySize}");
            if (nulls > 0) problems.Add($"{type}.{field} has {nulls} null entries");
        }
        var move = new SerializedObject(view.GetComponentsInChildren<MonoBehaviour>(true).Single(c => c.GetType().Name == "ShipMoveComponent"));
        var body = (Transform)move.FindProperty("bodyTransform").objectReferenceValue;
        facts.Add("body=" + body.name);
        HardPoint[] points = view.GetComponentsInChildren<HardPoint>(true);
        var health = view.GetComponentsInChildren<MonoBehaviour>(true).Single(c => c.GetType().Name == "HealthComponent");
        var units = new SerializedObject(health).FindProperty("<ShipUnits>k__BackingField");
        var bound = new HashSet<Object>(Enumerable.Range(0, units.arraySize).Select(i => units.GetArrayElementAtIndex(i).objectReferenceValue));
        foreach (HardPoint point in points.Where(p => !bound.Contains(p))) problems.Add("Hardpoint not in ShipUnits: " + point.name);
        facts.Add($"hardpoints={points.Length} weapons={points.OfType<WeaponHardPoint>().Count()} ids={string.Join(",", points.Select(p => p.Id).OrderBy(i => i))}");
        if (points.Select(p => p.Id).Distinct().Count() != points.Length) problems.Add("Duplicate hardpoint ids");

        Bounds Measure(GameObject root) => root.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.enabled)
            .Select(r => r.bounds).Aggregate((a, b) => { a.Encapsulate(b); return a; });
        facts.Add("view hull " + Measure(body.gameObject).size.ToString("F1"));
        facts.Add("preview " + Measure(AssetDatabase.LoadAssetAtPath<GameObject>(PREVIEW)).size.ToString("F1"));
        facts.Add("wreck " + Measure(AssetDatabase.LoadAssetAtPath<GameObject>(WRECK)).size.ToString("F1"));
        string[] helperNames = view.GetComponentsInChildren<MeshRenderer>(true).Select(r => r.name)
            .Where(n => n.IndexOf("Shadow", StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
        if (helperNames.Length > 0) problems.Add("Helper meshes in view: " + string.Join(",", helperNames));
        return (problems.Count == 0 ? "PASS" : "FAIL\n" + string.Join("\n", problems)) + "\n" + string.Join("\n", facts);
    }
}
