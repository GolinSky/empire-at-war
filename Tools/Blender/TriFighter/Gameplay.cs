// One-time Tri-Fighter gameplay build: visual prefab, 8-craft squadron view, squadron data, placement preview.
// Writes only TriFighter-owned paths. Re-runnable: every asset is rebuilt from its donor (absolute edits).
// unity command script eval --file Tools/Blender/TriFighter/Gameplay.cs --auto-import true --timeout 300
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Components.AttackComponent;
using EmpireAtWar.Components.Weapon;
using EmpireAtWar.Components.Squadrons.Flight;
using EmpireAtWar.ViewComponents.Health;
using EmpireAtWar.ViewComponents.Squadrons;
using EmpireAtWar.Entities.Squadrons;
using EmpireAtWar.Entities.Squadrons.Data;
using EmpireAtWar.Entities.Units;
using EmpireAtWar.Utils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

const string FBX = "Assets/Art/Models/SeparatistShips/TriFighter/TriFighter.fbx";
const string VISUAL = "Assets/Prefabs/Models/Squadrons/TriFighter.prefab";
const string VIEW = "Assets/Prefabs/Models/Squadrons/TriFighterSquadronView.prefab";
const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/TriFighterReinforcementView.prefab";
const string DATA = "Assets/Settings/Data/Squadron/TriFighterSquadronData.asset";
const string ICON = "Assets/Art/Textures/Ui/Icons/SquadronIcon/Separatist/TriFighterIcon.png";
const string VISIBLE_HULL = "objObject02_LOD2";
const string NOSE_MUZZLE = "MuzzleA_00";
const float LENGTH = 4f;          // project convention: every fighter visual is 4 units long
const int MEMBERS = 8;
const float SPACING = 3f;         // Vulture / Mankvim spacing; visual width ~2.4

void List(SerializedProperty list, IReadOnlyList<Object> values)
{
    list.arraySize = values.Count;
    for (int i = 0; i < values.Count; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
}
void FieldList(Object target, string name, IReadOnlyList<Object> values)
{
    var data = new SerializedObject(target); List(data.FindProperty(name), values); data.ApplyModifiedPropertiesWithoutUndo();
}
Bounds LocalBounds(Transform space, IEnumerable<MeshFilter> filters)
{
    Bounds result = default; bool first = true;
    foreach (var filter in filters)
    {
        var b = filter.sharedMesh.bounds;
        for (int i = 0; i < 8; i++)
        {
            var p = space.InverseTransformPoint(filter.transform.TransformPoint(
                b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
            if (first) { result = new Bounds(p, Vector3.zero); first = false; } else result.Encapsulate(p);
        }
    }
    return result;
}

// 1. Visual prefab: geometry only, centered, bow +Z, length 4. Only LOD2 renders; helpers disabled then stripped.
var scene = EditorSceneManager.NewPreviewScene();
var visualRoot = new GameObject("TriFighter");
SceneManager.MoveGameObjectToScene(visualRoot, scene);
Bounds visualBounds;
Vector3 noseLocal;
try
{
    var geometry = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(FBX), visualRoot.transform);
    geometry.name = "Geometry";
    geometry.transform.localRotation = Quaternion.Euler(270f, 0f, 0f);   // source nose -Y, up +Z → Unity +Z, +Y
    geometry.transform.localScale = Vector3.one;
    geometry.transform.localPosition = Vector3.zero;
    // The importer builds a LODGroup from the _LOD0/1/2 names with the 448-tri LOD0 as its close level;
    // that would cull the real hull (LOD2, 2,998 tris) up close. Remove it (removed-component override).
    foreach (var group in geometry.GetComponentsInChildren<LODGroup>(true)) Object.DestroyImmediate(group);
    var hull = geometry.GetComponentsInChildren<MeshFilter>(true).Single(f => f.name == VISIBLE_HULL);
    var raw = LocalBounds(visualRoot.transform, new[] { hull });
    float scale = LENGTH / raw.size.z;
    geometry.transform.localScale = Vector3.one * scale;
    geometry.transform.localPosition = -raw.center * scale;
    foreach (var renderer in geometry.GetComponentsInChildren<MeshRenderer>(true))
    {
        renderer.enabled = renderer.name == VISIBLE_HULL;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
    }
    visualBounds = LocalBounds(visualRoot.transform, new[] { hull });
    noseLocal = visualRoot.transform.InverseTransformPoint(geometry.GetComponentsInChildren<Transform>(true).First(t => t.name == NOSE_MUZZLE).position);
    PrefabUtility.SaveAsPrefabAsset(visualRoot, VISUAL);
}
finally { Object.DestroyImmediate(visualRoot); EditorSceneManager.ClosePreviewScene(scene); }
var visual = AssetDatabase.LoadAssetAtPath<GameObject>(VISUAL);

// 2. Squadron data from the TIE Interceptor flight profile (interceptor class), plan A5 provisional values.
const string DATA_DONOR = "Assets/Settings/Data/Squadron/TIEInterceptorSquadronData.asset";
if (!AssetDatabase.LoadAssetAtPath<SquadronData>(DATA)) AssetDatabase.CopyAsset(DATA_DONOR, DATA);
var squadronData = AssetDatabase.LoadAssetAtPath<SquadronData>(DATA);
EditorUtility.CopySerialized(AssetDatabase.LoadAssetAtPath<SquadronData>(DATA_DONOR), squadronData);   // keeps GUID
squadronData.name = "TriFighterSquadronData";
var so = new SerializedObject(squadronData);
void F(string field, float value) => so.FindProperty("<" + field + ">k__BackingField").floatValue = value;
F("CruiseSpeed", 85f); F("CombatSpeed", 96f);
F("MemberHull", 150f); F("MemberShields", 0f);
F("FormationSpacing", SPACING); F("NavigationRadius", 15f);
so.FindProperty("<ShipClass>k__BackingField").intValue = (int)ShipClass.Interceptor;
so.FindProperty("<MemberCount>k__BackingField").intValue = MEMBERS;
so.FindProperty("<Abilities>k__BackingField").arraySize = 0;
var loadout = so.FindProperty("weaponLoadout");
loadout.arraySize = 1;
loadout.GetArrayElementAtIndex(0).FindPropertyRelative("weaponType").intValue = (int)WeaponType.TriFighterLaser;
loadout.GetArrayElementAtIndex(0).FindPropertyRelative("count").intValue = MEMBERS;
so.FindProperty("roles").intValue = (int)(UnitRole.AntiStrikecraft | UnitRole.Dps);
so.ApplyModifiedPropertiesWithoutUndo();
EditorUtility.SetDirty(squadronData);

// 3. Squadron view from VultureSquadronView: 8 members, one TriFighterLaser per craft at the nose cannon.
var root = PrefabUtility.LoadPrefabContents("Assets/Prefabs/Models/Squadrons/VultureSquadronView.prefab");
var guns = new List<WeaponHardPoint>();
var fighters = new List<FighterHardPoint>();
var hullRenderers = new List<Renderer>();
try
{
    root.name = "TriFighterSquadronView";
    var all = root.GetComponentsInChildren<FighterHardPoint>(true).OrderBy(f => f.Id).ToList();
    foreach (var extra in all.Skip(MEMBERS)) Object.DestroyImmediate(extra.gameObject);
    foreach (var fighter in all.Take(MEMBERS))
    {
        fighter.name = "Fighter" + fighter.Id;
        fighter.transform.localPosition = SquadronFormation.GetSlot(fighter.Id, SPACING).ToUnity();
        var fighterData = new SerializedObject(fighter);
        var body = (Transform)fighterData.FindProperty("body").objectReferenceValue;
        var gun = (WeaponHardPoint)fighterData.FindProperty("gun").objectReferenceValue;
        foreach (Transform child in body.Cast<Transform>().ToArray())
            if (child != gun.transform) Object.DestroyImmediate(child.gameObject);
        var model = (GameObject)PrefabUtility.InstantiatePrefab(visual, body);
        model.transform.SetAsFirstSibling();
        gun.name = "Laser0";
        gun.transform.localPosition = noseLocal;
        var gunData = new SerializedObject(gun);
        gunData.FindProperty("<WeaponType>k__BackingField").intValue = (int)WeaponType.TriFighterLaser;
        gunData.FindProperty("<Id>k__BackingField").intValue = fighter.Id;
        gunData.ApplyModifiedPropertiesWithoutUndo();
        fighterData.FindProperty("additionalGuns").arraySize = 0;
        fighterData.ApplyModifiedPropertiesWithoutUndo();
        fighters.Add(fighter); guns.Add(gun);
        hullRenderers.Add(model.GetComponentsInChildren<MeshRenderer>(true).Single(r => r.enabled));
    }
    FieldList(root.GetComponent<EmpireAtWar.Components.Squadrons.Flight.SquadronFlightComponent>(), "fighters", fighters);
    FieldList(root.GetComponent<EmpireAtWar.Components.Squadrons.Health.SquadronHealthComponent>(), "fighters", fighters);
    FieldList(root.GetComponentInChildren<WeaponComponent>(true), "hardPoints", guns);
    FieldList(root.GetComponent<EmpireAtWar.Components.FogOfWar.FogVisibilityComponent>(), "renderers", hullRenderers);
    var bindings = root.GetComponent<EmpireAtWar.Entities.BaseEntity.EntityBindings>();
    FieldList(bindings, "<Injectables>k__BackingField", fighters.SelectMany(f => new Object[] { f, guns[fighters.IndexOf(f)] }).ToList());
    var icon = new SerializedObject(root.GetComponent<EmpireAtWar.Components.Squadrons.Icon.SquadronIconComponent>());
    ((UnityEngine.UI.Image)icon.FindProperty("iconImage").objectReferenceValue).sprite = AssetDatabase.LoadAssetAtPath<Sprite>(ICON);
    PrefabUtility.SaveAsPrefabAsset(root, VIEW);
}
finally { PrefabUtility.UnloadPrefabContents(root); }

// 4. Placement preview from VultureReinforcementView: all 8 craft in hologram material, trigger fitted to them.
var preview = PrefabUtility.LoadPrefabContents("Assets/Prefabs/Ui/Reinforcement/VultureReinforcementView.prefab");
Bounds previewBounds;
try
{
    preview.name = "TriFighterReinforcementView";
    foreach (Transform child in preview.transform.Cast<Transform>().ToArray()) Object.DestroyImmediate(child.gameObject);
    var hologram = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/Vfx/Hologram.mat");
    for (int i = 0; i < MEMBERS; i++)
    {
        var model = (GameObject)PrefabUtility.InstantiatePrefab(visual, preview.transform);
        model.name = "Fighter" + i;
        model.transform.localPosition = SquadronFormation.GetSlot(i, SPACING).ToUnity();
        foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.enabled))
            renderer.sharedMaterials = Enumerable.Repeat(hologram, renderer.sharedMaterials.Length).ToArray();
    }
    var shown = preview.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.enabled).ToArray();
    FieldList(preview.GetComponent<EmpireAtWar.Entities.Reinforcement.UnitSpawnView>(), "meshRenderers", shown);
    previewBounds = LocalBounds(preview.transform, shown.Select(r => r.GetComponent<MeshFilter>()));
    var box = preview.GetComponent<BoxCollider>();
    box.center = previewBounds.center; box.size = previewBounds.size;
    preview.transform.localScale = Vector3.one;
    PrefabUtility.SaveAsPrefabAsset(preview, PREVIEW);
}
finally { PrefabUtility.UnloadPrefabContents(preview); }

AssetDatabase.SaveAssets();
return $"visual size={visualBounds.size:F3} center={visualBounds.center:F3} nose={noseLocal:F3}\npreview bounds={previewBounds}";
