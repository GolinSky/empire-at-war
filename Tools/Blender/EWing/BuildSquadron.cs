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

// Builds EWingSquadronView, EWingReinforcementView and EWingSquadronData from the X-Wing donor.
// Registration (AssetMappingData, Addressables, FactionsData, WeaponsData, icons, SFX) is Phase B, not here.
public static class EWingSquadron
{
    private const string STEM = "EWing";
    private const string PREFABS = "Assets/Prefabs/Models/Squadrons/";
    private const string VISUAL = PREFABS + STEM + ".prefab";
    private const string VIEW = PREFABS + STEM + "SquadronView.prefab";
    private const string DATA = "Assets/Settings/Data/Squadron/" + STEM + "SquadronData.asset";
    private const string ICON = "Assets/Art/Textures/Ui/Icons/SquadronIcon/Rebellion/EWingIcon.png";
    private const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/" + STEM + "ReinforcementView.prefab";
    private const int MEMBERS = 4;
    private const float SPACING = 5f;

    public static object Apply()
    {
        var icon = AssetDatabase.LoadAssetAtPath<Sprite>(ICON);
        if (icon == null) throw new InvalidOperationException("Run EWingArt.Apply first.");
        var view = BuildView(icon);
        var preview = BuildPreview();
        BuildData();
        AssetDatabase.SaveAssets();
        return new { view, preview, data = DATA };
    }

    private static object BuildView(Sprite icon)
    {
        var root = PrefabUtility.LoadPrefabContents(PREFABS + "XWingSquadronView.prefab");
        try
        {
            root.name = STEM + "SquadronView";
            var bindings = BalancePrefabBindings.Components(root).OfType<EntityBindings>().Single();
            var fighters = BalancePrefabBindings.References(bindings.SquadronHealth, "fighters").Cast<FighterHardPoint>().ToList();
            foreach (var extra in fighters.Skip(MEMBERS).ToArray()) Object.DestroyImmediate(extra.gameObject);
            fighters = fighters.Take(MEMBERS).ToList();

            // E-Wing has no S-foils.
            Object.DestroyImmediate(bindings.SFoils);
            var bindingData = new SerializedObject(bindings);
            Field(bindingData, "SFoils").objectReferenceValue = null;
            Save(bindingData);

            var guns = new List<WeaponHardPoint>();
            var muzzles = new List<string>();
            for (int i = 0; i < fighters.Count; i++)
            {
                var fighter = fighters[i];
                fighter.name = "Fighter" + i;
                var fighterGuns = BalancePrefabBindings.Components(fighter.gameObject).OfType<WeaponHardPoint>().ToArray();
                var laser = fighterGuns.Single(g => g.WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("XWingLaser"));
                var torpedo = fighterGuns.OfType<FighterTorpedoHardPoint>().Single();
                laser.transform.SetParent(fighter.Body, false);
                torpedo.transform.SetParent(fighter.Body, false);
                Object.DestroyImmediate(fighter.Body.Cast<Transform>().Single(t => t.name == "XWing").gameObject);

                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(VISUAL), fighter.Body);
                var modelTransforms = BalancePrefabBindings.Components(model).OfType<Transform>().ToArray();
                foreach (var t in modelTransforms) t.gameObject.layer = fighter.Body.gameObject.layer;
                var muzzleA = modelTransforms.Single(t => t.name == "MuzzleA_00");
                var muzzleB = modelTransforms.Single(t => t.name == "MuzzleB_00");
                if (fighter.Body.InverseTransformPoint(muzzleA.position).z <= 0f)
                    throw new InvalidOperationException("E-Wing bow must face +Z: laser muzzle is behind the body origin.");
                laser.transform.SetPositionAndRotation(muzzleA.position, fighter.Body.rotation);
                torpedo.transform.SetPositionAndRotation(muzzleB.position, fighter.Body.rotation);
                laser.name = "LaserCannon0";
                torpedo.name = "ProtonTorpedoLauncher";
                SetWeapon(laser, i, EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("EWingLaser"));
                SetWeapon(torpedo, 20 + i, EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("EWingTorpedo"));
                var torpedoData = new SerializedObject(torpedo);
                torpedoData.FindProperty("fighterIndex").intValue = i;
                Save(torpedoData);

                var fighterData = new SerializedObject(fighter);
                fighterData.FindProperty("id").intValue = i;
                fighterData.FindProperty("gun").objectReferenceValue = laser;
                var additional = fighterData.FindProperty("additionalGuns");
                additional.arraySize = 1;
                additional.GetArrayElementAtIndex(0).objectReferenceValue = torpedo;
                Save(fighterData);
                var slot = SquadronFormation.GetSlot(i, SPACING);
                fighter.transform.localPosition = new Vector3(slot.X, slot.Y, slot.Z);
                guns.Add(laser);
                guns.Add(torpedo);
                muzzles.Add(fighter.Body.InverseTransformPoint(muzzleA.position).ToString("F3") + " / " + fighter.Body.InverseTransformPoint(muzzleB.position).ToString("F3"));
            }

            SetList(bindings.SquadronHealth, "fighters", fighters.Cast<Object>().ToArray());
            SetList(bindings.SquadronFlight, "fighters", fighters.Cast<Object>().ToArray());
            SetList(bindings.Weapons.Single(), "hardPoints", guns.Cast<Object>().ToArray());
            SetList(bindings, "<Injectables>k__BackingField", fighters.Cast<Object>().Concat(guns).ToArray());
            var renderers = BalancePrefabBindings.Components(root).OfType<MeshRenderer>().Where(r => r.enabled).ToArray();
            SetList(bindings.FogVisibility.Single(), "renderers", renderers.Cast<Object>().ToArray());
            var iconData = new SerializedObject(bindings.SquadronIcon);
            ((UnityEngine.UI.Image)iconData.FindProperty("iconImage").objectReferenceValue).sprite = icon;
            EditorUtility.SetDirty(iconData.FindProperty("iconImage").objectReferenceValue);
            PrefabUtility.SaveAsPrefabAsset(root, VIEW);
            return new { fighters = fighters.Count, guns = guns.Count, fogRenderers = renderers.Length, muzzles };
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static object BuildPreview()
    {
        var root = PrefabUtility.LoadPrefabContents("Assets/Prefabs/Ui/Reinforcement/XWingReinforcementView.prefab");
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
                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(VISUAL), root.transform);
                var slot = SquadronFormation.GetSlot(i, SPACING);
                model.transform.localPosition = new Vector3(slot.X, slot.Y, slot.Z);
                foreach (var r in BalancePrefabBindings.Components(model).OfType<MeshRenderer>().Where(r => r.enabled))
                {
                    r.sharedMaterials = Enumerable.Repeat(material, r.sharedMaterials.Length).ToArray();
                    renderers.Add(r);
                }
            }
            SetList(spawn, "meshRenderers", renderers.Cast<Object>().ToArray());
            Bounds bounds = renderers[0].bounds;
            foreach (var r in renderers.Skip(1)) bounds.Encapsulate(r.bounds);
            var collider = components.OfType<BoxCollider>().Single();
            collider.center = bounds.center;
            collider.size = bounds.size;
            root.transform.localScale = Vector3.one;
            PrefabUtility.SaveAsPrefabAsset(root, PREVIEW);
            return new { renderers = renderers.Count, bounds = bounds.ToString() };
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void BuildData()
    {
        if (AssetDatabase.LoadAssetAtPath<Object>(DATA) == null)
            AssetDatabase.CopyAsset("Assets/Settings/Data/Squadron/XWingSquadronData.asset", DATA);
        var data = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(DATA));
        data.targetObject.name = STEM + "SquadronData";
        // Provisional A8 values (main plan Important Values); tuned in Phase C.
        foreach (var row in new[] { ("MemberHull", 550f), ("MemberShields", 175f), ("CruiseSpeed", 84f), ("CombatSpeed", 96f) })
            Field(data, row.Item1).floatValue = row.Item2;
        Field(data, "MemberCount").intValue = MEMBERS;
        Field(data, "Abilities").arraySize = 0;
        var loadout = data.FindProperty("weaponLoadout");
        loadout.arraySize = 2;
        var weapons = new[] { EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("EWingLaser"), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("EWingTorpedo") };
        for (int i = 0; i < weapons.Length; i++)
        {
            var row = loadout.GetArrayElementAtIndex(i);
            row.FindPropertyRelative("weaponType").intValue = (int)weapons[i];
            row.FindPropertyRelative("count").intValue = MEMBERS;
        }
        Save(data);
    }

    private static void SetWeapon(WeaponHardPoint gun, int id, WeaponType type)
    {
        var so = new SerializedObject(gun);
        so.FindProperty("<Id>k__BackingField").intValue = id;
        so.FindProperty("<WeaponType>k__BackingField").intValue = (int)type;
        Save(so);
    }

    private static void SetList(Object target, string field, Object[] values)
    {
        var so = new SerializedObject(target);
        var p = so.FindProperty(field);
        p.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        Save(so);
    }

    private static SerializedProperty Field(SerializedObject so, string name) => so.FindProperty("<" + name + ">k__BackingField");
    private static void Save(SerializedObject so) { so.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(so.targetObject); }
}
