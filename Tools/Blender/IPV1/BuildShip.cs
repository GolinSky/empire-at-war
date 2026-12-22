using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Editor;
using EmpireAtWar.Editor.Rendering;
using EmpireAtWar.Editor.Ship;
using EmpireAtWar.Editor.Ship.HardPoints;
using UnityEditor;
using UnityEngine;

/// <summary>Builds the IPV-1 gameplay view, ship data, wreck and placement preview. CR70 is the component and data donor.</summary>
public static class BuildIPV1Ship
{
    const string VISUAL = "Assets/Prefabs/Models/Ships/Pirate/Models/IPV1.prefab";
    const string VIEW = "Assets/Prefabs/Models/Ships/Pirate/View/IPV1ShipView.prefab";
    const string DATA = "Assets/Settings/Data/Ship/Pirate/IPV1ShipData.asset";
    const string WRECK = "Assets/Prefabs/Models/Wrecks/IPV1WreckView.prefab";
    const string WRECK_DATA = "Assets/Settings/Data/Models/Wrecks/Pirate/IPV1WreckData.asset";
    const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/IPV1ReinforcementView.prefab";
    const string DONOR_VIEW = "Assets/Prefabs/Models/Ships/Republic/View/CR70ShipView.prefab";
    const string DONOR_DATA = "Assets/Settings/Data/Ship/Republic/CR70ShipData.asset";
    const string DONOR_WRECK_DATA = "Assets/Settings/Data/Models/Wrecks/Republic/CR70WreckData.asset";
    const string DONOR_PREVIEW = "Assets/Prefabs/Ui/Reinforcement/CR70ReinforcementView.prefab";
    static readonly string[] MUZZLES = { "Bone_04_MuzzleA_00", "Bone_05_MuzzleA_01", "Bone_06_MuzzleA_02", "Bone_07_MuzzleA_03",
        "Bone_08_MuzzleA_04", "Bone_09_MuzzleA_05", "Bone_10_MuzzleA_06" };
    const string ENGINE_BONE = "Bone_11_engines";
    const float NOZZLE_OFFSET = 11.4f * 13.9f / 140.99f; // source engine marker triangle and Pe_IPV1engine: x = +-11.4
    const float PLUME_WIDTH = .9f;
    const float GENERATOR_Z = -4.6f; // no source bone: the raised machinery block ahead of the engines
    const float SELECTION_SPRITE_SHARE = 1038f / 1254f;

    public static string Main()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode required.");
        // Fresh copies of the donor every run, so a rerun never builds on its own output; the .meta GUIDs stay.
        CopyKeepingGuid(DONOR_VIEW, VIEW); CopyKeepingGuid(DONOR_DATA, DATA);
        CopyKeepingGuid(DONOR_WRECK_DATA, WRECK_DATA); CopyKeepingGuid(DONOR_PREVIEW, PREVIEW);
        var log = new List<string>();
        Bounds bounds = BuildView(log);
        ShipEnginePlumeSetup.Apply(VIEW, new[] { -NOZZLE_OFFSET, 0f, NOZZLE_OFFSET }.Select(x =>
            new Vector3(x, _nozzles.y, bounds.min.z)).ToArray(), Enumerable.Repeat(PLUME_WIDTH, 3).ToArray());
        log.Add(ShipEngineGlowSetup.Apply(VIEW));
        log.Add((string)typeof(WeaponPowerBeaconSetup).GetMethod("Apply", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { VIEW }));
        BuildPreview(bounds);
        log.Add(UnitHelperMeshStripper.Strip(new[] { VISUAL, VIEW, PREVIEW }, new string[0]));
        ShipWreckBuilder.Build(VIEW);
        BuildData();
        AssetDatabase.SaveAssets();
        return string.Join("\n", log);
    }

    static Vector3 _nozzles;

    static Bounds BuildView(List<string> log)
    {
        var root = PrefabUtility.LoadPrefabContents(VIEW);
        try
        {
            root.name = "IPV1ShipView";
            float donorScale = root.transform.localScale.x;
            root.transform.localScale = Vector3.one;
            var movement = Component(root, "ShipMoveComponent");
            var health = root.GetComponentInChildren<HealthComponent>(true);
            var shield = root.GetComponentInChildren<Shield>(true);
            var weapons = root.GetComponentInChildren<WeaponComponent>(true);
            var body = (Transform)new SerializedObject(movement).FindProperty("bodyTransform").objectReferenceValue;
            var points = health.ShipUnits.ToArray();
            if (points.Length != 9 || points.OfType<WeaponHardPoint>().Count() != 7) throw new InvalidOperationException("CR70 donor changed: expected 7 weapons, engine, generator.");
            // Keep the donor's components; everything else under the pivot is CR70 geometry.
            var kept = points.Select(p => p.transform).Concat(new[] { shield.transform, weapons.transform }).ToArray();
            foreach (var child in body.Cast<Transform>().Except(kept).ToArray()) UnityEngine.Object.DestroyImmediate(child.gameObject);
            body.name = "BankingBody"; // WeaponPowerBeaconSetup parents lamps to this name, so they bank with the hull
            body.localPosition = Vector3.zero; body.localRotation = Quaternion.identity; body.localScale = Vector3.one;
            foreach (var part in new[] { weapons.transform, Component(root, "AudioShipComponent").transform }) part.localScale *= donorScale;

            var visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(VISUAL), body);
            visual.transform.SetAsFirstSibling();
            var bones = visual.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("Bone_")).ToDictionary(t => t.name);
            var hull = visual.GetComponentsInChildren<MeshRenderer>(true).Single(r => r.enabled);
            var mesh = hull.GetComponent<MeshFilter>().sharedMesh;
            var vertices = mesh.vertices.Select(v => root.transform.InverseTransformPoint(hull.transform.TransformPoint(v))).ToArray();
            var bounds = new Bounds(vertices[0], Vector3.zero);
            foreach (var vertex in vertices) bounds.Encapsulate(vertex);

            _nozzles = bones["Bone_12_PTE_IPV1engine"].position;
            for (int i = 0; i < 7; i++) points[i].transform.position = bones[MUZZLES[i]].position;
            points[7].transform.position = bones[ENGINE_BONE].position;
            points[8].transform.position = new Vector3(0, SurfaceHeight(vertices, mesh.triangles, 0, GENERATOR_Z), GENERATOR_Z);
            foreach (var point in points)
            {
                point.transform.localRotation = Quaternion.identity; point.transform.localScale = Vector3.one;
                var data = new SerializedObject(point);
                var anchor = (Transform)data.FindProperty("destroyedVfxAnchor").objectReferenceValue;
                anchor.localPosition = Vector3.zero; anchor.localScale = Vector3.one;
                data.FindProperty("destroyedVfxScale").floatValue = donorScale;
                data.ApplyModifiedPropertiesWithoutUndo();
            }
            HardPointArcProbe.Reset();
            foreach (var weapon in points.OfType<WeaponHardPoint>())
            {
                var probe = HardPointArcProbe.Probe(weapon);
                log.Add(weapon.name + " " + weapon.transform.position.ToString("F2") + " clear: " +
                    string.Join(" ", Arcs(probe).Select(a => a.Min + ".." + a.Max + (a.Max < a.Min ? " (rear)" : ""))));
                SetArc(weapon, WeaponArc(points.ToList().IndexOf(weapon)));
            }
            HardPointArcProbe.Reset();

            Assign(Component(root, "Ship"), "explosionHullRenderers", hull);
            var line = root.GetComponent<LineRenderer>();
            Assign(Component(root, "FogVisibilityComponent"), "renderers", hull, shield.GetComponent<MeshRenderer>(), line);
            Assign(Component(root, "UnitRenderStateComponent"), "meshRenderers", hull, shield.GetComponent<MeshRenderer>());

            var box = root.GetComponent<BoxCollider>();
            box.center = bounds.center; box.size = bounds.size;
            var selection = new SerializedObject(Component(root, "SelectionComponent"));
            var ringRoot = (Transform)selection.FindProperty("selectionRoot").objectReferenceValue;
            ringRoot.localPosition *= donorScale; ringRoot.localScale *= donorScale;
            float ring = Mathf.Max(bounds.size.x, bounds.size.z) * 1.15f / SELECTION_SPRITE_SHARE / ringRoot.lossyScale.x;
            var image = (SpriteRenderer)selection.FindProperty("selectedRenderer").objectReferenceValue;
            float oldRing = selection.FindProperty("ringSize").vector2Value.x;
            image.transform.localScale = new Vector3(image.transform.localScale.x * ring / oldRing, image.transform.localScale.y * ring / oldRing, 1);
            selection.FindProperty("ringSize").vector2Value = Vector2.one * ring;
            selection.ApplyModifiedPropertiesWithoutUndo();

            ShieldHullBaker.Bake(root.transform, shield);
            PrefabUtility.SaveAsPrefabAsset(root, VIEW);
            return bounds;
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    /// <summary>Firing arcs in degrees from the bow (+ = starboard), from the hull probe (see README).</summary>
    static Vector2 WeaponArc(int weapon) => WEAPON_ARCS[weapon];

    // Outer edges of the clear probe spans; gaps of 4-10 degrees inside them are the gun's own cowl.
    static readonly Vector2[] WEAPON_ARCS = { new Vector2(-74, 168), new Vector2(-166, 75), new Vector2(-170, 23), new Vector2(-171, 20),
        new Vector2(-21, 171), new Vector2(-18, 172), new Vector2(-180, 180) };

    static IEnumerable<YawArc> Arcs(HardPointArcProbeResult result) =>
        (IEnumerable<YawArc>)typeof(HardPointArcProbeResult).GetProperties().Single(p => typeof(IEnumerable<YawArc>).IsAssignableFrom(p.PropertyType)).GetValue(result);

    static void SetArc(WeaponHardPoint weapon, Vector2 arc)
    {
        var data = new SerializedObject(weapon);
        data.FindProperty("yAxisRange.<Min>k__BackingField").floatValue = arc.x;
        data.FindProperty("yAxisRange.<Max>k__BackingField").floatValue = arc.y;
        data.ApplyModifiedPropertiesWithoutUndo();
    }

    static void BuildPreview(Bounds bounds)
    {
        var root = PrefabUtility.LoadPrefabContents(PREVIEW);
        try
        {
            root.name = "IPV1ReinforcementView"; root.transform.localScale = Vector3.one;
            foreach (var child in root.transform.Cast<Transform>().ToArray()) UnityEngine.Object.DestroyImmediate(child.gameObject);
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(VISUAL), root.transform);
            var hologram = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/Vfx/Hologram.mat");
            var hull = visual.GetComponentsInChildren<MeshRenderer>(true).Single(r => r.enabled);
            hull.sharedMaterial = hologram;
            Assign(Component(root, "UnitSpawnView"), "meshRenderers", hull);
            var box = root.GetComponent<BoxCollider>();
            box.center = bounds.center; box.size = bounds.size;
            PrefabUtility.SaveAsPrefabAsset(root, PREVIEW);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    static void BuildData()
    {
        var view = AssetDatabase.LoadAssetAtPath<GameObject>(VIEW);
        var wreck = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(WRECK_DATA));
        wreck.FindProperty("m_Name").stringValue = "IPV1WreckData";
        wreck.FindProperty("prefab.m_AssetGUID").stringValue = AssetDatabase.AssetPathToGUID(WRECK);
        Save(wreck);

        var data = new SerializedObject(AssetDatabase.LoadAssetAtPath<ShipData>(DATA));
        data.FindProperty("m_Name").stringValue = "IPV1ShipData";
        void Set(string name, float value) => data.FindProperty("<" + name + ">k__BackingField").floatValue = value;
        Set("Hull", 1000); Set("Shields", 500); Set("Speed", 50);
        data.FindProperty("<ShipClass>k__BackingField").intValue = (int)EmpireAtWar.Battle.Entities.ShipClass.Corvette;
        var abilities = data.FindProperty("abilities");
        abilities.arraySize = 1; abilities.GetArrayElementAtIndex(0).intValue = (int)EmpireAtWar.Battle.Abilities.ShipAbilityId.BoostWeaponPower;
        data.FindProperty("<Wreck>k__BackingField").objectReferenceValue = wreck.targetObject;
        data.FindProperty("<NavigationRadius>k__BackingField").floatValue = 10.6f; // CR70 10.4 x length ratio 13.9 / 13.65
        var loadout = data.FindProperty("weaponLoadout");
        loadout.arraySize = 1;
        loadout.GetArrayElementAtIndex(0).FindPropertyRelative("weaponType").intValue = (int)WeaponType.Laser;
        loadout.GetArrayElementAtIndex(0).FindPropertyRelative("count").intValue = 7;
        // The project bakers run over every ship; measure only this one with their own code.
        var hull = ShipVisionHullBaker.MeasureHull(view);
        var outline = data.FindProperty("visionHull");
        outline.arraySize = hull.Length;
        for (int i = 0; i < hull.Length; i++) outline.GetArrayElementAtIndex(i).vector2Value = hull[i];
        var arguments = new object[] { view, data.FindProperty("<BodyRotationMaxAngle>k__BackingField").floatValue, null };
        var banked = (Bounds)typeof(ShipHullHeightBaker).GetMethod("MeasureHull", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, arguments);
        var level = (Bounds)arguments[2];
        Set("HullBottom", banked.min.y); Set("HullTop", banked.max.y);
        Set("HullHalfLength", Mathf.Max(Mathf.Abs(level.min.z), Mathf.Abs(level.max.z)));
        Set("HullHalfWidth", Mathf.Max(Mathf.Abs(level.min.x), Mathf.Abs(level.max.x)));
        Save(data);
    }

    static float SurfaceHeight(Vector3[] vertices, int[] triangles, float x, float z)
    {
        float best = float.MinValue;
        for (int i = 0; i < triangles.Length; i += 3)
        {
            Vector3 a = vertices[triangles[i]], b = vertices[triangles[i + 1]], c = vertices[triangles[i + 2]];
            float area = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
            if (Mathf.Abs(area) < 1e-6f) continue;
            float u = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / area, v = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / area;
            if (u < 0 || v < 0 || u + v > 1) continue;
            best = Mathf.Max(best, u * a.y + v * b.y + (1 - u - v) * c.y);
        }
        if (best == float.MinValue) throw new InvalidOperationException("No hull surface at the generator position.");
        return best;
    }

    static void CopyKeepingGuid(string source, string target)
    {
        EnsureFolder(Path.GetDirectoryName(target).Replace('\\', '/'));
        if (!File.Exists(target)) { if (!AssetDatabase.CopyAsset(source, target)) throw new IOException(target); return; }
        File.Copy(source, target, true);
        AssetDatabase.ImportAsset(target, ImportAssetOptions.ForceUpdate);
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    static MonoBehaviour Component(GameObject root, string type) => root.GetComponentsInChildren<MonoBehaviour>(true).Single(c => c.GetType().Name == type);

    static void Assign(MonoBehaviour component, string field, params UnityEngine.Object[] values)
    {
        var data = new SerializedObject(component);
        var array = data.FindProperty(field);
        array.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        data.ApplyModifiedPropertiesWithoutUndo();
    }

    static void Save(SerializedObject data) { data.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(data.targetObject); }
}
