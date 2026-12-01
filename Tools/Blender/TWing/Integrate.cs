using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Components.AttackComponent;
using EmpireAtWar.Components.Squadrons.Flight;
using EmpireAtWar.Editor.Balance;
using EmpireAtWar.Entities.BaseEntity;
using EmpireAtWar.ViewComponents.Health;
using EmpireAtWar.ViewComponents.Squadrons;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

// Builds T-Wing gameplay view, placement preview and data from the A-Wing donor.
// Writes only T-Wing-owned assets; registries are the coordinator's Phase B.
// unity command script run --file Tools/Blender/TWing/Integrate.cs --entry TWingIntegration.Apply --json
public static class TWingIntegration
{
    private const string STEM = "TWing";
    private const string DONOR = "AWing";
    private const string PREFABS = "Assets/Prefabs/Models/Squadrons/";
    private const string DATA = "Assets/Settings/Data/Squadron/";
    private const string ICON = "Assets/Art/Textures/Ui/Icons/SquadronIcon/Rebellion/TWingIcon.png";
    private const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/TWingReinforcementView.prefab";
    private const int MEMBERS = 5;
    private const float SPACING = 3f;
    private const float MEMBER_RADIUS = 2f;

    public static object Apply()
    {
        var portrait = AssetDatabase.LoadAssetAtPath<Sprite>(ICON);
        if (portrait == null) throw new InvalidOperationException("Run BuildArt.cs first.");
        var view = BuildView(portrait);
        BuildPreview();
        float navigation = Mathf.Ceil(FormationRadius());
        string path = DATA + STEM + "SquadronData.asset";
        if (AssetDatabase.LoadAssetAtPath<Object>(path) == null)
            AssetDatabase.CopyAsset(DATA + DONOR + "SquadronData.asset", path);
        var data = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(path));
        data.targetObject.name = STEM + "SquadronData";
        Field(data, "ShipClass").intValue = 7; // Interceptor
        // Provisional plan values (Phase C tunes): hull 1,100 / shields 300 total, speed A-Wing -5%.
        // Shield regen keeps A-Wing's regen-to-shield ratio (0.66 / 129). Handling stays A-Wing's.
        foreach (var row in new[] { ("MemberHull", 220f), ("MemberShields", 60f), ("ShieldRegenerateValue", 0.31f),
            ("CruiseSpeed", 82f), ("CombatSpeed", 93f), ("FormationSpacing", SPACING), ("NavigationRadius", navigation) })
            Field(data, row.Item1).floatValue = row.Item2;
        Field(data, "MemberCount").intValue = MEMBERS;
        var loadout = data.FindProperty("weaponLoadout");
        loadout.arraySize = 1;
        loadout.GetArrayElementAtIndex(0).FindPropertyRelative("weaponType").intValue = (int)WeaponType.TWingLaser;
        loadout.GetArrayElementAtIndex(0).FindPropertyRelative("count").intValue = MEMBERS;
        Save(data);
        AssetDatabase.SaveAssets();
        return new { view, navigation, data = path, preview = PREVIEW };
    }

    private static object BuildView(Sprite portrait)
    {
        var root = PrefabUtility.LoadPrefabContents(PREFABS + DONOR + "SquadronView.prefab");
        try
        {
            root.name = STEM + "SquadronView";
            var bindings = BalancePrefabBindings.Components(root).OfType<EntityBindings>().Single();
            var fighters = BalancePrefabBindings.References(bindings.SquadronHealth, "fighters").Cast<FighterHardPoint>().ToList();
            // A-Wing has 4 craft; clone the last one up to 5 (re-runs find 5 already).
            while (fighters.Count < MEMBERS)
            {
                var clone = Object.Instantiate(fighters[fighters.Count - 1].gameObject, fighters[0].transform.parent);
                clone.transform.SetSiblingIndex(fighters[fighters.Count - 1].transform.GetSiblingIndex() + 1);
                fighters.Add(clone.GetComponent<FighterHardPoint>());
            }
            foreach (var extra in fighters.Skip(MEMBERS).ToArray()) Object.DestroyImmediate(extra.gameObject);
            fighters = fighters.Take(MEMBERS).ToList();
            var guns = new List<WeaponHardPoint>();
            for (int i = 0; i < fighters.Count; i++)
            {
                var fighter = fighters[i];
                fighter.name = STEM + i;
                var gun = BalancePrefabBindings.Components(fighter.gameObject).OfType<WeaponHardPoint>().Single();
                // Drop the A-Wing model and the donor's unreferenced spare Gun2-4; T-Wing fires one gun per craft.
                foreach (Transform child in fighter.Body.Cast<Transform>().ToArray()) Object.DestroyImmediate(child.gameObject);
                foreach (Transform child in fighter.transform.Cast<Transform>().ToArray())
                    if (child != gun.transform && child != fighter.Body) Object.DestroyImmediate(child.gameObject);
                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PREFABS + STEM + ".prefab"), fighter.Body);
                var modelTransforms = BalancePrefabBindings.Components(model).OfType<Transform>().ToArray();
                foreach (var t in modelTransforms) t.gameObject.layer = fighter.Body.gameObject.layer;
                var muzzles = modelTransforms.Where(t => t.name.StartsWith("MuzzleA_")).ToArray();
                if (muzzles.Length != 3) throw new InvalidOperationException("Expected 3 T-Wing muzzles, found " + muzzles.Length);
                // Three nose/wing barrels fire as one gameplay weapon from their centroid.
                gun.name = "Laser";
                gun.transform.SetPositionAndRotation(muzzles.Aggregate(Vector3.zero, (sum, t) => sum + t.position) / muzzles.Length, fighter.Body.rotation);
                var gunData = new SerializedObject(gun);
                Field(gunData, "Id").intValue = i;
                Field(gunData, "WeaponType").intValue = (int)WeaponType.TWingLaser;
                Save(gunData);
                var fighterData = new SerializedObject(fighter);
                fighterData.FindProperty("id").intValue = i;
                fighterData.FindProperty("gun").objectReferenceValue = gun;
                fighterData.FindProperty("additionalGuns").arraySize = 0;
                Save(fighterData);
                var slot = SquadronFormation.GetSlot(i, SPACING);
                fighter.transform.localPosition = new Vector3(slot.X, slot.Y, slot.Z);
                guns.Add(gun);
            }
            SetList(bindings.SquadronHealth, "fighters", fighters.Cast<Object>().ToArray());
            SetList(bindings.SquadronFlight, "fighters", fighters.Cast<Object>().ToArray());
            SetList(bindings.Weapons.Single(), "hardPoints", guns.Cast<Object>().ToArray());
            SetList(bindings, "<Injectables>k__BackingField", fighters.Cast<Object>().Concat(guns).ToArray());
            var all = BalancePrefabBindings.Components(root).OfType<Component>().ToArray();
            SetList(bindings.FogVisibility.Single(), "renderers", all.OfType<Renderer>().Where(r => r is MeshRenderer || r is TrailRenderer).Cast<Object>().ToArray());
            var icon = new SerializedObject(bindings.SquadronIcon);
            ((UnityEngine.UI.Image)icon.FindProperty("iconImage").objectReferenceValue).sprite = portrait;
            var missing = MissingReferences(root);
            if (missing.Length > 0) throw new InvalidOperationException("Missing references: " + string.Join("; ", missing));
            // T-Wing guns sit mid-wing (z ≈ -0.2); the three engine bones mark the stern instead.
            var engineZ = BalancePrefabBindings.Components(fighters[0].gameObject).OfType<Transform>()
                .Where(t => t.name.StartsWith("pe_twing")).Select(t => fighters[0].Body.InverseTransformPoint(t.position).z).Max();
            if (engineZ >= 0f) throw new InvalidOperationException("Bow is not +Z: engine z " + engineZ);
            PrefabUtility.SaveAsPrefabAsset(root, PREFABS + root.name + ".prefab");
            return new { fighters = fighters.Count, guns = guns.Count, gunLocal = guns[0].transform.localPosition.ToString("F3"),
                renderers = all.OfType<MeshRenderer>().Count(), injectables = fighters.Count + guns.Count };
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void BuildPreview()
    {
        var root = PrefabUtility.LoadPrefabContents("Assets/Prefabs/Ui/Reinforcement/" + DONOR + "ReinforcementView.prefab");
        try
        {
            root.name = STEM + "ReinforcementView";
            foreach (Transform child in root.transform.Cast<Transform>().ToArray()) Object.DestroyImmediate(child.gameObject);
            var components = BalancePrefabBindings.Components(root).OfType<Component>().ToArray();
            var spawn = components.Single(c => c.GetType().Name == "UnitSpawnView");
            var material = (Material)new SerializedObject(spawn).FindProperty("hologramMaterial").objectReferenceValue;
            var renderers = new List<MeshRenderer>();
            for (int i = 0; i < MEMBERS; i++)
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PREFABS + STEM + ".prefab"), root.transform);
                var slot = SquadronFormation.GetSlot(i, SPACING);
                model.transform.localPosition = new Vector3(slot.X, slot.Y, slot.Z);
                foreach (var r in BalancePrefabBindings.Components(model).OfType<MeshRenderer>())
                { r.sharedMaterials = Enumerable.Repeat(material, r.sharedMaterials.Length).ToArray(); renderers.Add(r); }
            }
            SetList(spawn, "meshRenderers", renderers.Cast<Object>().ToArray());
            Bounds bounds = renderers[0].bounds; foreach (var r in renderers.Skip(1)) bounds.Encapsulate(r.bounds);
            var collider = components.OfType<BoxCollider>().Single(); collider.center = bounds.center; collider.size = bounds.size;
            var missing = MissingReferences(root);
            if (missing.Length > 0) throw new InvalidOperationException("Preview missing references: " + string.Join("; ", missing));
            PrefabUtility.SaveAsPrefabAsset(root, PREVIEW);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static float FormationRadius()
    {
        var slots = Enumerable.Range(0, MEMBERS).Select(i => SquadronFormation.GetSlot(i, SPACING)).Select(s => new Vector2(s.X, s.Z)).ToArray();
        var centroid = slots.Aggregate(Vector2.zero, (sum, s) => sum + s) / MEMBERS;
        return slots.Max(s => (s - centroid).magnitude) + MEMBER_RADIUS;
    }

    private static string[] MissingReferences(GameObject root)
    {
        var missing = new List<string>();
        foreach (var component in BalancePrefabBindings.Components(root).OfType<Component>())
        {
            if (component == null) { missing.Add("missing script"); continue; }
            var so = new SerializedObject(component);
            var it = so.GetIterator();
            while (it.Next(true))
                if (it.propertyType == SerializedPropertyType.ObjectReference && it.objectReferenceValue == null && it.objectReferenceInstanceIDValue != 0)
                    missing.Add(component.name + "." + component.GetType().Name + "." + it.propertyPath);
        }
        return missing.ToArray();
    }

    private static void SetList(Object target, string field, Object[] values)
    {
        var so = new SerializedObject(target); var p = so.FindProperty(field); p.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i]; Save(so);
    }
    private static SerializedProperty Field(SerializedObject so, string name) => so.FindProperty("<" + name + ">k__BackingField");
    private static void Save(SerializedObject so) { so.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(so.targetObject); }
}
