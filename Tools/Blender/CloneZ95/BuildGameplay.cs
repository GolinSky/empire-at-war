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

// unity command script run --file Tools/Blender/CloneZ95/BuildGameplay.cs --entry CloneZ95Gameplay.Apply --json
// Builds CloneZ95SquadronView, CloneZ95ReinforcementView and CloneZ95SquadronData from the ARC-170 donor.
// Writes only CloneZ95 assets: no registries, Addressables, WeaponsData or faction data (Phase B owns those).
public static class CloneZ95Gameplay
{
    private const string STEM = "CloneZ95";
    private const string PREFABS = "Assets/Prefabs/Models/Squadrons/";
    private const string DONOR_VIEW = PREFABS + "ARC170SquadronView.prefab";
    private const string DONOR_DATA = "Assets/Settings/Data/Squadron/ARC170SquadronData.asset";
    private const string DONOR_PREVIEW = "Assets/Prefabs/Ui/Reinforcement/ARC170ReinforcementView.prefab";
    private const string VIEW = PREFABS + STEM + "SquadronView.prefab";
    private const string MODEL = PREFABS + STEM + ".prefab";
    private const string DATA = "Assets/Settings/Data/Squadron/" + STEM + "SquadronData.asset";
    private const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/" + STEM + "ReinforcementView.prefab";
    private const string ICON = "Assets/Art/Textures/Ui/Icons/SquadronIcon/Republic/CloneZ95Icon.png";
    private const string LASER_MUZZLE = "MuzzleA_00";
    private const string MISSILE_MUZZLE = "MuzzleB_00";
    private const int MEMBER_COUNT = 6;
    private const float FORMATION_SPACING = 5f;
    private const float SELECTION_VISIBLE_FRACTION = 1038f / 1254f;

    public static object Apply()
    {
        var portrait = AssetDatabase.LoadAssetAtPath<Sprite>(ICON);
        if (portrait == null) throw new InvalidOperationException("Run BuildArt.cs first: " + ICON);
        var view = BuildView(portrait);
        var preview = BuildPreview();
        var data = BuildData(view.navigationRadius);
        AssetDatabase.SaveAssets();
        return new { view = view.report, preview, data };
    }

    private static (object report, float navigationRadius) BuildView(Sprite portrait)
    {
        var root = PrefabUtility.LoadPrefabContents(DONOR_VIEW);
        try
        {
            root.name = STEM + "SquadronView";
            var bindings = BalancePrefabBindings.Components(root).OfType<EntityBindings>().Single();
            var donorFighters = BalancePrefabBindings.References(bindings.SquadronHealth, "fighters").Cast<FighterHardPoint>().ToList();
            foreach (var extra in donorFighters.Skip(MEMBER_COUNT)) Object.DestroyImmediate(extra.gameObject);
            var fighters = donorFighters.Take(MEMBER_COUNT).ToList();
            var guns = new List<WeaponHardPoint>();
            float memberRadius = 0f;
            for (int i = 0; i < fighters.Count; i++)
            {
                var fighter = fighters[i];
                fighter.name = "Fighter" + i;
                var laser = BalancePrefabBindings.Components(fighter.gameObject).OfType<WeaponHardPoint>().Single(g => !(g is FighterTorpedoHardPoint));
                var missile = BalancePrefabBindings.Components(fighter.gameObject).OfType<FighterTorpedoHardPoint>().Single();
                // Remove the ARC-170 model and its leftover component-free mounts (starboard/rear laser empties).
                foreach (Transform child in fighter.Body.Cast<Transform>().ToArray())
                    if (child != laser.transform && child != missile.transform)
                        Object.DestroyImmediate(child.gameObject);
                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(MODEL), fighter.Body);
                var modelTransforms = BalancePrefabBindings.Components(model).OfType<Transform>().ToArray();
                foreach (var t in modelTransforms) t.gameObject.layer = fighter.Body.gameObject.layer;
                laser.name = "Laser";
                missile.name = "MissileLauncher";
                laser.transform.SetPositionAndRotation(modelTransforms.Single(t => t.name == LASER_MUZZLE).position, fighter.Body.rotation);
                missile.transform.SetPositionAndRotation(modelTransforms.Single(t => t.name == MISSILE_MUZZLE).position, fighter.Body.rotation);
                SetGun(laser, EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("CloneZ95Laser"), i * 2);
                SetGun(missile, EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("CloneZ95Missile"), i * 2 + 1);
                var missileData = new SerializedObject(missile);
                missileData.FindProperty("fighterIndex").intValue = i;
                Save(missileData);
                var fighterData = new SerializedObject(fighter);
                fighterData.FindProperty("id").intValue = i;
                fighterData.FindProperty("gun").objectReferenceValue = laser;
                var additional = fighterData.FindProperty("additionalGuns");
                additional.arraySize = 1;
                additional.GetArrayElementAtIndex(0).objectReferenceValue = missile;
                Save(fighterData);
                var slot = Slot(i, FORMATION_SPACING);
                fighter.transform.localPosition = slot;
                var renderers = BalancePrefabBindings.Components(model).OfType<MeshRenderer>().ToArray();
                Bounds bounds = renderers[0].bounds;
                foreach (var r in renderers.Skip(1)) bounds.Encapsulate(r.bounds);
                memberRadius = Mathf.Max(memberRadius, Mathf.Max(bounds.extents.x, bounds.extents.z));
                guns.Add(laser);
                guns.Add(missile);
            }
            SetList(bindings.SquadronHealth, "fighters", fighters.Cast<Object>().ToArray());
            SetList(bindings.SquadronFlight, "fighters", fighters.Cast<Object>().ToArray());
            SetList(bindings.Weapons.Single(), "hardPoints", guns.Cast<Object>().ToArray());
            SetList(bindings, "<Injectables>k__BackingField", fighters.SelectMany(f => new Object[] { f }
                .Concat(guns.Where(g => g.transform.IsChildOf(f.transform)))).ToArray());
            var meshRenderers = fighters.SelectMany(f => BalancePrefabBindings.Components(f.gameObject).OfType<MeshRenderer>()).ToArray();
            SetList(bindings.FogVisibility.Single(), "renderers", meshRenderers.Cast<Object>().ToArray());
            var icon = new SerializedObject(bindings.SquadronIcon);
            var iconImage = (UnityEngine.UI.Image)icon.FindProperty("iconImage").objectReferenceValue;
            iconImage.sprite = portrait;
            EditorUtility.SetDirty(iconImage);

            Vector3 centroid = Vector3.zero;
            for (int i = 0; i < MEMBER_COUNT; i++) centroid += Slot(i, FORMATION_SPACING) / MEMBER_COUNT;
            float formationRadius = 0f;
            for (int i = 0; i < MEMBER_COUNT; i++)
            {
                var s = Slot(i, FORMATION_SPACING) - centroid;
                formationRadius = Mathf.Max(formationRadius, new Vector2(s.x, s.z).magnitude + memberRadius);
            }
            PrefabUtility.SaveAsPrefabAsset(root, VIEW);
            float navigation = Mathf.Ceil(formationRadius + 2f);
            return (new
            {
                prefab = VIEW, members = fighters.Count, guns = guns.Count, fogRenderers = meshRenderers.Length,
                memberRadius, formationRadius,
                navigationRadius = navigation,
                selectionDiameter = formationRadius * 2f * 1.15f / SELECTION_VISIBLE_FRACTION
            }, navigation);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static object BuildPreview()
    {
        var root = PrefabUtility.LoadPrefabContents(DONOR_PREVIEW);
        try
        {
            root.name = STEM + "ReinforcementView";
            var components = BalancePrefabBindings.Components(root).OfType<Component>().ToArray();
            var spawn = components.Single(c => c.GetType().Name == "UnitSpawnView");
            var material = (Material)new SerializedObject(spawn).FindProperty("hologramMaterial").objectReferenceValue;
            foreach (Transform child in root.transform.Cast<Transform>().ToArray()) Object.DestroyImmediate(child.gameObject);
            var renderers = new List<MeshRenderer>();
            for (int i = 0; i < MEMBER_COUNT; i++)
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(MODEL), root.transform);
                model.transform.localPosition = Slot(i, FORMATION_SPACING);
                foreach (var r in BalancePrefabBindings.Components(model).OfType<MeshRenderer>())
                {
                    r.sharedMaterials = Enumerable.Repeat(material, r.sharedMaterials.Length).ToArray();
                    renderers.Add(r);
                }
            }
            SetList(spawn, "meshRenderers", renderers.Cast<Object>().ToArray());
            Bounds bounds = renderers[0].bounds;
            foreach (var r in renderers.Skip(1)) bounds.Encapsulate(r.bounds);
            var collider = components.OfType<BoxCollider>().Single();
            collider.center = root.transform.InverseTransformPoint(bounds.center);
            collider.size = bounds.size;
            PrefabUtility.SaveAsPrefabAsset(root, PREVIEW);
            return new { prefab = PREVIEW, renderers = renderers.Count, colliderSize = bounds.size.ToString("F3") };
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static object BuildData(float navigationRadius)
    {
        if (AssetDatabase.LoadAssetAtPath<ScriptableObject>(DATA) == null) AssetDatabase.CopyAsset(DONOR_DATA, DATA);
        var data = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(DATA));
        data.targetObject.name = STEM + "SquadronData";
        // Provisional plan targets: 6 craft, hull 1,600 / shields 150 total; speed between ARC-170 (62/70) and V-19 (73.84/84.24).
        foreach (var row in new[] { ("MemberHull", 267f), ("MemberShields", 25f), ("CruiseSpeed", 68f), ("CombatSpeed", 77f),
                     ("Acceleration", 25f), ("TurnRate", 100f), ("MaxBankAngle", 50f), ("FormationSpacing", FORMATION_SPACING),
                     ("NavigationRadius", navigationRadius) })
            Field(data, row.Item1).floatValue = row.Item2;
        Field(data, "MemberCount").intValue = MEMBER_COUNT;
        var loadout = data.FindProperty("weaponLoadout");
        loadout.arraySize = 2;
        var weapons = new[] { EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("CloneZ95Laser"), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("CloneZ95Missile") };
        for (int i = 0; i < weapons.Length; i++)
        {
            loadout.GetArrayElementAtIndex(i).FindPropertyRelative("weaponType").intValue = (int)weapons[i];
            loadout.GetArrayElementAtIndex(i).FindPropertyRelative("count").intValue = MEMBER_COUNT;
        }
        Save(data);
        return new { asset = DATA, members = MEMBER_COUNT, hull = 267 * MEMBER_COUNT, shields = 25 * MEMBER_COUNT, navigationRadius };
    }

    private static Vector3 Slot(int index, float spacing)
    {
        var slot = SquadronFormation.GetSlot(index, spacing);
        return new Vector3(slot.X, slot.Y, slot.Z);
    }

    private static void SetGun(WeaponHardPoint gun, WeaponType type, int id)
    {
        var so = new SerializedObject(gun);
        so.FindProperty("<WeaponType>k__BackingField").intValue = (int)type;
        so.FindProperty("<Id>k__BackingField").intValue = id;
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
