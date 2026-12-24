using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Editor.Balance;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

// Builds the Assault Fighter squadron view and placement preview (T-Wing donor: 5 craft) and data (A-6 donor: cheap fighter).
// unity command script run --file Tools/Blender/AssaultFighter/BuildSquadron.cs --entry AssaultFighterSquadron.Apply --json
public static class AssaultFighterSquadron
{
    private const string STEM = "AssaultFighter";
    private const string DONOR = "TWing";
    private const string PREFABS = "Assets/Prefabs/Models/Squadrons/";
    private const string DATA = "Assets/Settings/Data/Squadron/";
    private const string ICON = "Assets/Art/Textures/Ui/Icons/SquadronIcon/Underworld/AssaultFighterIcon.png";
    private const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/AssaultFighterReinforcementView.prefab";
    private const int MEMBERS = 5;
    private const float SPACING = 3f;
    private const float MEMBER_RADIUS = 2f;
    /// <summary>Lore length 11 m against the ARC-170's 12.71 m (body scale 1).</summary>
    private const float BODY_SCALE = 11f / 12.71f;
    private const string DATA_DONOR = "A6";

    public static object Apply()
    {
        var portrait = AssetDatabase.LoadAssetAtPath<Sprite>(ICON);
        if (portrait == null) throw new InvalidOperationException("Run BuildArt.cs first.");
        var view = BuildView(portrait);
        BuildPreview();
        float navigation = Mathf.Ceil(FormationRadius());
        string path = DATA + STEM + "SquadronData.asset";
        if (AssetDatabase.LoadAssetAtPath<Object>(path) == null)
            AssetDatabase.CopyAsset(DATA + DATA_DONOR + "SquadronData.asset", path);
        var data = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(path));
        data.targetObject.name = STEM + "SquadronData";
        Field(data, "ShipClass").intValue = (int)ShipClass.Fighter;
        // Cheap-layer values: totals and speed sit inside the A-6 / Clone Z-95 / TIE Fighter / T-Wing range.
        foreach (var row in new[] { ("MemberHull", 290f), ("MemberShields", 60f),
            ("CruiseSpeed", 75f), ("CombatSpeed", 85f), ("FormationSpacing", SPACING), ("NavigationRadius", navigation) })
            Field(data, row.Item1).floatValue = row.Item2;
        Field(data, "MemberCount").intValue = MEMBERS;
        data.FindProperty("roles").intValue = (int)(UnitRole.Balanced | UnitRole.AntiStrikecraft);
        var loadout = data.FindProperty("weaponLoadout");
        loadout.arraySize = 1;
        loadout.GetArrayElementAtIndex(0).FindPropertyRelative("weaponType").intValue = (int)EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("AssaultFighterLaser");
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
            if (fighters.Count != MEMBERS) throw new InvalidOperationException("Donor must have 5 craft, found " + fighters.Count);
            var guns = new List<WeaponHardPoint>();
            for (int i = 0; i < fighters.Count; i++)
            {
                var fighter = fighters[i];
                fighter.name = STEM + i;
                var gun = BalancePrefabBindings.Components(fighter.gameObject).OfType<WeaponHardPoint>().Single();
                fighter.Body.localScale = Vector3.one * BODY_SCALE;
                foreach (Transform child in fighter.Body.Cast<Transform>().ToArray()) Object.DestroyImmediate(child.gameObject);
                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PREFABS + STEM + ".prefab"), fighter.Body);
                var modelTransforms = BalancePrefabBindings.Components(model).OfType<Transform>().ToArray();
                foreach (var t in modelTransforms) t.gameObject.layer = fighter.Body.gameObject.layer;
                var muzzles = modelTransforms.Where(t => t.name.StartsWith("MuzzleA_")).ToArray();
                if (muzzles.Length != 2) throw new InvalidOperationException("Expected 2 muzzles, found " + muzzles.Length);
                // Both nose barrels fire as one gameplay weapon from their centroid.
                gun.name = "Laser";
                gun.transform.SetPositionAndRotation(muzzles.Aggregate(Vector3.zero, (sum, t) => sum + t.position) / muzzles.Length, fighter.Body.rotation);
                var gunData = new SerializedObject(gun);
                Field(gunData, "Id").intValue = i;
                Field(gunData, "WeaponType").intValue = (int)EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("AssaultFighterLaser");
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
            if (fighters[0].Body.InverseTransformPoint(guns[0].transform.position).z <= 0f)
                throw new InvalidOperationException("Bow is not +Z.");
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
                model.transform.localScale = Vector3.one * BODY_SCALE;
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
