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

// unity command script run --file Tools/Blender/BWing/BuildSquadron.cs --entry BWingSquadron.Apply --json
// Builds BWingSquadronView, BWingReinforcementView and BWingSquadronData from the Y-Wing bomber donor
// (Rebel bomber, 3 craft, laser + ion + torpedo, Ion Shot). Re-runnable: always rebuilds from the donor.
// Registration (AssetMappingData, Addressables, FactionsData, WeaponsData, icons, SFX) is Phase B, not here.
public static class BWingSquadron
{
    private const string STEM = "BWing";
    private const string DONOR = "YWingBomber";
    private const string PREFABS = "Assets/Prefabs/Models/Squadrons/";
    private const string VISUAL = PREFABS + STEM + ".prefab";
    private const string VIEW = PREFABS + STEM + "SquadronView.prefab";
    private const string DATA = "Assets/Settings/Data/Squadron/" + STEM + "SquadronData.asset";
    private const string ICON = "Assets/Art/Textures/Ui/Icons/SquadronIcon/Rebellion/BWingIcon.png";
    private const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/" + STEM + "ReinforcementView.prefab";
    private const int MEMBERS = 3;
    // B-Wing is 3.15 wide with wings deployed; donor spacing 4 left ~1 unit between wingtips.
    private const float SPACING = 5f;
    // Gun order per craft: main foil laser, cockpit-pod ion cannon, cockpit torpedo launcher.
    private static readonly WeaponType[] WEAPONS = { EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("BWingLaser"), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("BWingIonCannon"), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("BWingTorpedo") };
    private static readonly string[] MUZZLES = { "MuzzleA_00", "MuzzleB_00", "MuzzleC_00" };
    private static readonly string[] NAMES = { "LaserCannon0", "IonCannon1", "ProtonTorpedo2" };

    public static object Apply()
    {
        var icon = AssetDatabase.LoadAssetAtPath<Sprite>(ICON);
        if (icon == null) throw new InvalidOperationException("Run BWingArt.Apply first.");
        var view = BuildView(icon);
        var preview = BuildPreview();
        BuildData();
        AssetDatabase.SaveAssets();
        return new { view, preview, data = DATA };
    }

    private static object BuildView(Sprite icon)
    {
        var root = PrefabUtility.LoadPrefabContents(PREFABS + DONOR + "SquadronView.prefab");
        try
        {
            root.name = STEM + "SquadronView";
            var bindings = BalancePrefabBindings.Components(root).OfType<EntityBindings>().Single();
            var fighters = BalancePrefabBindings.References(bindings.SquadronHealth, "fighters").Cast<FighterHardPoint>().ToList();
            if (fighters.Count != MEMBERS) throw new InvalidOperationException("Donor member count changed: " + fighters.Count);
            if (bindings.SFoils != null) throw new InvalidOperationException("Donor unexpectedly has S-foils.");

            var guns = new List<WeaponHardPoint>();
            var muzzles = new List<string>();
            for (int i = 0; i < fighters.Count; i++)
            {
                var fighter = fighters[i];
                fighter.name = "Fighter" + i;
                var donorGuns = BalancePrefabBindings.Components(fighter.gameObject).OfType<WeaponHardPoint>().ToArray();
                var laser = donorGuns.Single(g => g.WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("YWingBomberDualLaser"));
                var ion = donorGuns.Single(g => g.WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("YWingBomberIonCannon"));
                var torpedo = donorGuns.Single(g => g.WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("YWingBomberProtonTorpedo"));
                var fighterGuns = new[] { laser, ion, torpedo };
                // Drop the donor model and leftover empty mounts; keep only the three bound guns.
                foreach (Transform child in fighter.Body.Cast<Transform>().ToArray())
                    if (!fighterGuns.Any(g => g.transform == child)) Object.DestroyImmediate(child.gameObject);
                fighter.Body.localRotation = Quaternion.identity;
                fighter.Body.localScale = Vector3.one;

                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(VISUAL), fighter.Body);
                var modelTransforms = BalancePrefabBindings.Components(model).OfType<Transform>().ToArray();
                foreach (var t in modelTransforms) t.gameObject.layer = fighter.Body.gameObject.layer;
                var muzzleRows = new List<string>();
                for (int k = 0; k < WEAPONS.Length; k++)
                {
                    var muzzle = modelTransforms.Single(t => t.name == MUZZLES[k]);
                    var local = fighter.Body.InverseTransformPoint(muzzle.position);
                    if (local.z <= 0f) throw new InvalidOperationException("B-Wing bow must face +Z: " + MUZZLES[k] + " is behind the body origin.");
                    fighterGuns[k].transform.SetPositionAndRotation(muzzle.position, fighter.Body.rotation);
                    fighterGuns[k].name = NAMES[k];
                    SetWeapon(fighterGuns[k], i * WEAPONS.Length + k, WEAPONS[k]);
                    muzzleRows.Add(MUZZLES[k] + local.ToString("F3"));
                }
                // B-Wing ion cannons are fixed forward (Y-Wing's is a turret): use the laser's yaw arc.
                CopyArc(laser, ion);

                var fighterData = new SerializedObject(fighter);
                fighterData.FindProperty("id").intValue = i;
                fighterData.FindProperty("gun").objectReferenceValue = laser;
                var additional = fighterData.FindProperty("additionalGuns");
                additional.arraySize = 2;
                additional.GetArrayElementAtIndex(0).objectReferenceValue = ion;
                additional.GetArrayElementAtIndex(1).objectReferenceValue = torpedo;
                Save(fighterData);
                var slot = SquadronFormation.GetSlot(i, SPACING);
                fighter.transform.localPosition = new Vector3(slot.X, slot.Y, slot.Z);
                guns.AddRange(fighterGuns);
                muzzles.Add(string.Join(" / ", muzzleRows));
            }

            SetList(bindings.SquadronHealth, "fighters", fighters.Cast<Object>().ToArray());
            SetList(bindings.SquadronFlight, "fighters", fighters.Cast<Object>().ToArray());
            SetList(bindings.Weapons.Single(), "hardPoints", guns.Cast<Object>().ToArray());
            SetList(bindings, "<Injectables>k__BackingField", fighters.Cast<Object>().Concat(guns).ToArray());
            var renderers = BalancePrefabBindings.Components(root).OfType<MeshRenderer>().Where(r => r.enabled).ToArray();
            SetList(bindings.FogVisibility.Single(), "renderers", renderers.Cast<Object>().ToArray());
            var iconData = new SerializedObject(bindings.SquadronIcon);
            var iconImage = (UnityEngine.UI.Image)iconData.FindProperty("iconImage").objectReferenceValue;
            iconImage.sprite = icon;
            EditorUtility.SetDirty(iconImage);
            root.transform.localScale = Vector3.one;
            PrefabUtility.SaveAsPrefabAsset(root, VIEW);
            return new { fighters = fighters.Count, guns = guns.Count, fogRenderers = renderers.Length, muzzles };
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static object BuildPreview()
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
            return new { renderers = renderers.Count, bounds = bounds.ToString("F3") };
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void BuildData()
    {
        if (AssetDatabase.LoadAssetAtPath<Object>(DATA) == null)
            AssetDatabase.CopyAsset("Assets/Settings/Data/Squadron/" + DONOR + "SquadronData.asset", DATA);
        var data = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(DATA));
        data.targetObject.name = STEM + "SquadronData";
        // Provisional A9 values (main plan Important Values: hull 2,400 / shields 750 over 3 craft); tuned in Phase C.
        // Speed stays at the donor Y-Wing bomber's cruise/combat speed, as the plan specifies.
        Field(data, "MemberHull").floatValue = 800f;
        Field(data, "MemberShields").floatValue = 250f;
        Field(data, "FormationSpacing").floatValue = SPACING;
        Field(data, "MemberCount").intValue = MEMBERS;
        var abilities = Field(data, "Abilities");
        abilities.arraySize = 1;
        abilities.GetArrayElementAtIndex(0).intValue = 9; // Ability key "IonShot" (existing ability, no new code)
        var loadout = data.FindProperty("weaponLoadout");
        loadout.arraySize = WEAPONS.Length;
        for (int i = 0; i < WEAPONS.Length; i++)
        {
            var row = loadout.GetArrayElementAtIndex(i);
            row.FindPropertyRelative("weaponType").intValue = (int)WEAPONS[i];
            row.FindPropertyRelative("count").intValue = MEMBERS;
        }
        Save(data);
    }

    private static void CopyArc(WeaponHardPoint from, WeaponHardPoint to)
    {
        var source = new SerializedObject(from);
        var target = new SerializedObject(to);
        foreach (string field in new[] { "yAxisRange.<Min>k__BackingField", "yAxisRange.<Max>k__BackingField" })
            target.FindProperty(field).floatValue = source.FindProperty(field).floatValue;
        Save(target);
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
