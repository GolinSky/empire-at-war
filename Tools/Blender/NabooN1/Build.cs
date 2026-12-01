using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Components.AttackComponent;
using EmpireAtWar.Components.FogOfWar;
using EmpireAtWar.Components.Squadrons.Flight;
using EmpireAtWar.Components.Squadrons.Health;
using EmpireAtWar.Components.Squadrons.Icon;
using EmpireAtWar.Components.Weapon;
using EmpireAtWar.Entities.Squadrons.Data;
using EmpireAtWar.Utils;
using EmpireAtWar.ViewComponents.Health;
using EmpireAtWar.ViewComponents.Squadrons;
using EmpireAtWar.Entities.BaseEntity;
using EmpireAtWar.Entities.Reinforcement;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>Builds N-1 visual, squadron view, placement preview, icon import and squadron data from the ARC-170 donor.
/// Re-runnable: every write is absolute. Registration (AssetMapping, Addressables, factions, WeaponsData) is Phase B.
/// Run: unity command script run --file Tools/Blender/NabooN1/Build.cs --entry NabooN1Build.Main</summary>
public static class NabooN1Build
{
    private const string FBX = "Assets/Art/Models/RepublicShips/NabooN1/NabooN1.fbx";
    private const string VISUAL = "Assets/Prefabs/Models/Squadrons/NabooN1.prefab";
    private const string VIEW = "Assets/Prefabs/Models/Squadrons/NabooN1SquadronView.prefab";
    private const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/NabooN1ReinforcementView.prefab";
    private const string DATA = "Assets/Settings/Data/Squadron/NabooN1SquadronData.asset";
    private const string ICON = "Assets/Art/Textures/Ui/Icons/SquadronIcon/Republic/NabooN1Icon.png";
    private const string DONOR_VIEW = "Assets/Prefabs/Models/Squadrons/ARC170SquadronView.prefab";
    private const string DONOR_PREVIEW = "Assets/Prefabs/Ui/Reinforcement/ARC170ReinforcementView.prefab";
    private const string DONOR_DATA = "Assets/Settings/Data/Squadron/ARC170SquadronData.asset";
    private const string DONOR_ICON = "Assets/Art/Textures/Ui/Icons/SquadronIcon/Republic/ARC170Icon.png";
    private const string HOLOGRAM = "Assets/Art/Materials/Vfx/Hologram.mat";

    private const int MEMBER_COUNT = 5;
    private const float TARGET_LENGTH = 4f; // ARC-170 / V-19 / NTB-630 visual length.
    private const float FORMATION_SPACING = 4.5f;
    private const float GUN_HALF_ARC = 15f;
    private const WeaponType LASER = WeaponType.NabooN1Laser;
    private const WeaponType TORPEDO = WeaponType.NabooN1Torpedo;

    public static object Main()
    {
        ImportIcon();
        var visualReport = BuildVisual();
        BuildData();
        var viewReport = BuildView();
        var previewReport = BuildPreview();
        AssetDatabase.SaveAssets();
        return new { visual = visualReport, view = viewReport, preview = previewReport };
    }

    private static void ImportIcon()
    {
        AssetDatabase.ImportAsset(ICON, ImportAssetOptions.ForceSynchronousImport);
        var donor = (TextureImporter)AssetImporter.GetAtPath(DONOR_ICON);
        var target = (TextureImporter)AssetImporter.GetAtPath(ICON);
        var settings = new TextureImporterSettings();
        donor.ReadTextureSettings(settings);
        target.SetTextureSettings(settings);
        target.SetPlatformTextureSettings(donor.GetDefaultPlatformTextureSettings());
        target.SaveAndReimport();
    }

    private static string BuildVisual()
    {
        var root = new GameObject("NabooN1");
        try
        {
            var geometry = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(FBX), root.transform);
            geometry.name = "Geometry";
            foreach (var renderer in geometry.GetComponentsInChildren<Renderer>(true))
            {
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                // Source MeshCollision helper: hidden in the ALO; stripped by UnitHelperMeshStripper.
                renderer.enabled = renderer.name != "collision";
            }

            Bounds bounds = VisibleBounds(geometry);
            float factor = TARGET_LENGTH / bounds.size.z;
            geometry.transform.localScale *= factor;
            bounds = VisibleBounds(geometry);
            geometry.transform.localPosition -= bounds.center;
            bounds = VisibleBounds(geometry);
            PrefabUtility.SaveAsPrefabAsset(root, VISUAL);
            return $"size={bounds.size:F3} center={bounds.center:F4} factor={factor:F4}";
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static void BuildData()
    {
        if (AssetDatabase.LoadAssetAtPath<SquadronData>(DATA) == null)
        {
            AssetDatabase.CopyAsset(DONOR_DATA, DATA);
        }

        var data = new SerializedObject(AssetDatabase.LoadAssetAtPath<SquadronData>(DATA));
        // Provisional per-craft values from the Roster Expansion plan; tuned in Phase C.
        Int(data, "MemberCount", MEMBER_COUNT);
        Float(data, "MemberHull", 270);
        Float(data, "MemberShields", 50);
        Float(data, "CruiseSpeed", 82);
        Float(data, "CombatSpeed", 93);
        Float(data, "FormationSpacing", FORMATION_SPACING);
        Float(data, "NavigationRadius", 18);
        var loadout = data.FindProperty("weaponLoadout");
        loadout.arraySize = 2;
        SetLoadout(loadout.GetArrayElementAtIndex(0), LASER);
        SetLoadout(loadout.GetArrayElementAtIndex(1), TORPEDO);
        data.FindProperty("<Abilities>k__BackingField").arraySize = 0;
        data.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(data.targetObject);
    }

    private static void SetLoadout(SerializedProperty entry, WeaponType type)
    {
        entry.FindPropertyRelative("weaponType").intValue = (int)type;
        entry.FindPropertyRelative("count").intValue = MEMBER_COUNT;
    }

    private static string BuildView()
    {
        var root = PrefabUtility.LoadPrefabContents(DONOR_VIEW);
        root.name = "NabooN1SquadronView";
        try
        {
            var visual = AssetDatabase.LoadAssetAtPath<GameObject>(VISUAL);
            var muzzles = visual.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("Muzzle"))
                .ToDictionary(t => t.name, t => t);
            var all = root.GetComponentsInChildren<FighterHardPoint>(true).OrderBy(f => f.Id).ToList();
            foreach (var extra in all.Skip(MEMBER_COUNT))
            {
                Object.DestroyImmediate(extra.gameObject);
            }

            var fighters = all.Take(MEMBER_COUNT).ToList();
            var weapons = new List<WeaponHardPoint>();
            var injectables = new List<Object>();
            foreach (var fighter in fighters)
            {
                int index = fighter.Id;
                fighter.name = "Fighter" + index;
                var slot = SquadronFormation.GetSlot(index, FORMATION_SPACING);
                fighter.transform.localPosition = new Vector3(slot.X, slot.Y, slot.Z);
                var view = new SerializedObject(fighter);
                var body = (Transform)view.FindProperty("body").objectReferenceValue;
                var gun = (WeaponHardPoint)view.FindProperty("gun").objectReferenceValue;
                var torpedo = (FighterTorpedoHardPoint)view.FindProperty("additionalGuns").GetArrayElementAtIndex(0).objectReferenceValue;
                foreach (Transform child in body.Cast<Transform>().ToArray())
                {
                    if (child != gun.transform && child != torpedo.transform)
                    {
                        Object.DestroyImmediate(child.gameObject); // ARC-170 geometry, starboard muzzle, rear turret.
                    }
                }

                body.localPosition = Vector3.zero;
                body.localRotation = Quaternion.identity;
                body.localScale = Vector3.one;
                var model = (GameObject)PrefabUtility.InstantiatePrefab(visual, body);
                model.transform.SetAsFirstSibling();

                // Twin nose cannons fire as one consolidated laser hardpoint from their midpoint.
                gun.name = "Laser";
                gun.transform.localPosition = (Local(visual, muzzles["MuzzleA_00"]) + Local(visual, muzzles["MuzzleA_01"])) * 0.5f;
                gun.transform.localRotation = Quaternion.identity;
                SetHardPoint(gun, index * 2, LASER);
                torpedo.name = "TorpedoLauncher";
                torpedo.transform.localPosition = Local(visual, muzzles["MuzzleB_00"]);
                torpedo.transform.localRotation = Quaternion.identity;
                SetHardPoint(torpedo, index * 2 + 1, TORPEDO);
                var torpedoData = new SerializedObject(torpedo);
                torpedoData.FindProperty("fighterIndex").intValue = index;
                torpedoData.ApplyModifiedPropertiesWithoutUndo();

                weapons.Add(gun);
                weapons.Add(torpedo);
                injectables.Add(fighter);
                injectables.Add(gun);
                injectables.Add(torpedo);
            }

            FieldList(root.GetComponent<SquadronHealthComponent>(), "fighters", fighters.Cast<Object>().ToArray());
            FieldList(root.GetComponent<SquadronFlightComponent>(), "fighters", fighters.Cast<Object>().ToArray());
            FieldList(root.GetComponentInChildren<WeaponComponent>(true), "hardPoints", weapons.Cast<Object>().ToArray());
            var renderers = root.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.enabled).Cast<Object>().ToArray();
            FieldList(root.GetComponent<FogVisibilityComponent>(), "renderers", renderers);
            var bindings = new SerializedObject(root.GetComponent<EntityBindings>());
            List(bindings.FindProperty("<Injectables>k__BackingField"), injectables.ToArray());
            bindings.ApplyModifiedPropertiesWithoutUndo();
            var icon = new SerializedObject(root.GetComponent<SquadronIconComponent>());
            ((UnityEngine.UI.Image)icon.FindProperty("iconImage").objectReferenceValue).sprite = AssetDatabase.LoadAssetAtPath<Sprite>(ICON);

            PrefabUtility.SaveAsPrefabAsset(root, VIEW);
            return $"fighters={fighters.Count} weapons={weapons.Count} renderers={renderers.Length} injectables={injectables.Count}";
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static string BuildPreview()
    {
        var root = PrefabUtility.LoadPrefabContents(DONOR_PREVIEW);
        root.name = "NabooN1ReinforcementView";
        try
        {
            foreach (Transform child in root.transform.Cast<Transform>().ToArray())
            {
                Object.DestroyImmediate(child.gameObject);
            }

            var hologram = AssetDatabase.LoadAssetAtPath<Material>(HOLOGRAM);
            var visual = AssetDatabase.LoadAssetAtPath<GameObject>(VISUAL);
            for (int i = 0; i < MEMBER_COUNT; i++)
            {
                var member = (GameObject)PrefabUtility.InstantiatePrefab(visual, root.transform);
                member.name = "NabooN1_" + i;
                var slot = SquadronFormation.GetSlot(i, FORMATION_SPACING);
                member.transform.localPosition = new Vector3(slot.X, slot.Y, slot.Z);
                foreach (var renderer in member.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled))
                {
                    renderer.sharedMaterials = Enumerable.Repeat(hologram, renderer.sharedMaterials.Length).ToArray();
                }
            }

            var meshRenderers = root.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.enabled).ToArray();
            FieldList(root.GetComponent<UnitSpawnView>(), "meshRenderers", meshRenderers.Cast<Object>().ToArray());
            Bounds bounds = meshRenderers[0].bounds;
            foreach (var renderer in meshRenderers)
            {
                bounds.Encapsulate(renderer.bounds);
            }

            var collider = root.GetComponent<BoxCollider>();
            collider.center = root.transform.InverseTransformPoint(bounds.center);
            collider.size = bounds.size;
            root.transform.localScale = Vector3.one;
            PrefabUtility.SaveAsPrefabAsset(root, PREVIEW);
            return $"members={MEMBER_COUNT} renderers={meshRenderers.Length} collider={collider.center:F2}/{collider.size:F2}";
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static Vector3 Local(GameObject visual, Transform muzzle) =>
        visual.transform.InverseTransformPoint(muzzle.position);

    private static Bounds VisibleBounds(GameObject root)
    {
        var renderers = root.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled).ToArray();
        Bounds bounds = renderers[0].bounds;
        foreach (var renderer in renderers)
        {
            bounds.Encapsulate(renderer.bounds);
        }

        return bounds;
    }

    private static void SetHardPoint(WeaponHardPoint hardPoint, int id, WeaponType type)
    {
        var data = new SerializedObject(hardPoint);
        data.FindProperty("<Id>k__BackingField").intValue = id;
        data.FindProperty("<WeaponType>k__BackingField").intValue = (int)type;
        data.FindProperty("yAxisRange.<Min>k__BackingField").floatValue = -GUN_HALF_ARC;
        data.FindProperty("yAxisRange.<Max>k__BackingField").floatValue = GUN_HALF_ARC;
        data.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void Float(SerializedObject data, string field, float value) =>
        data.FindProperty("<" + field + ">k__BackingField").floatValue = value;

    private static void Int(SerializedObject data, string field, int value) =>
        data.FindProperty("<" + field + ">k__BackingField").intValue = value;

    private static void List(SerializedProperty list, Object[] values)
    {
        list.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++)
        {
            list.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }
    }

    private static void FieldList(Object target, string name, Object[] values)
    {
        var data = new SerializedObject(target);
        List(data.FindProperty(name), values);
        data.ApplyModifiedPropertiesWithoutUndo();
    }
}
