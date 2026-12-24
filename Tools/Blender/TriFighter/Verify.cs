// Read-only verification of saved Tri-Fighter assets. Throws on any failed contract; returns a summary.
// unity command script eval --file Tools/Blender/TriFighter/Verify.cs --auto-import true
using System.Linq;
using System.Text;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities.Squadrons;
using UnityEditor;
using UnityEngine;

const string VISUAL = "Assets/Prefabs/Models/Squadrons/TriFighter.prefab";
const string VIEW = "Assets/Prefabs/Models/Squadrons/TriFighterSquadronView.prefab";
const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/TriFighterReinforcementView.prefab";
const string DATA = "Assets/Settings/Data/Squadron/TriFighterSquadronData.asset";
var text = new StringBuilder();
void Check(bool ok, string what) { if (!ok) throw new System.Exception("FAILED: " + what); text.AppendLine("ok  " + what); }
int Count(Object target, string name) => new SerializedObject(target).FindProperty(name).arraySize;
Object[] Items(Object target, string name)
{
    var p = new SerializedObject(target).FindProperty(name);
    return Enumerable.Range(0, p.arraySize).Select(i => p.GetArrayElementAtIndex(i).objectReferenceValue).ToArray();
}
bool NoMissing(GameObject go) => go.GetComponentsInChildren<Component>(true).All(c => c != null);

var visual = AssetDatabase.LoadAssetAtPath<GameObject>(VISUAL);
var shown = visual.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.enabled).ToArray();
Check(shown.Length == 1 && shown[0].name == "objObject02_LOD2", "visual: only LOD2 renders");
Check(visual.GetComponentsInChildren<LODGroup>(true).Length == 0, "visual: no LODGroup");
Check(visual.GetComponentsInChildren<MeshFilter>(true).All(f => f.name.StartsWith("Muzzle") || f.name == "objObject02_LOD2"), "visual: helpers stripped (muzzle transforms kept)");
Check(shown[0].sharedMaterial.name == "TriFighter_Hull" && shown[0].shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.Off, "visual: hull material, no shadows");
Check(visual.transform.localScale == Vector3.one && NoMissing(visual), "visual: root scale 1, no missing scripts");

var data = AssetDatabase.LoadAssetAtPath<SquadronData>(DATA);
var view = AssetDatabase.LoadAssetAtPath<GameObject>(VIEW);
var fighters = view.GetComponentsInChildren<FighterHardPoint>(true);
var guns = view.GetComponentsInChildren<WeaponHardPoint>(true);
Check(fighters.Length == data.MemberCount && data.MemberCount == 8, "view: 8 members == data.MemberCount");
Check(fighters.Select(f => f.Id).OrderBy(i => i).SequenceEqual(Enumerable.Range(0, 8)), "view: fighter ids 0..7");
Check(guns.Length == 8 && guns.All(g => g.WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("TriFighterLaser")), "view: 8 TriFighterLaser hardpoints");
Check(guns.Select(g => g.Id).Distinct().Count() == 8, "view: unique gun ids");
var loadout = new SerializedObject(data).FindProperty("weaponLoadout");
Check(loadout.arraySize == 1 && loadout.GetArrayElementAtIndex(0).FindPropertyRelative("weaponType").intValue == (int)EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("TriFighterLaser")
    && loadout.GetArrayElementAtIndex(0).FindPropertyRelative("count").intValue == guns.Length, "data: loadout count == mounts (8)");
var root = view.GetComponents<MonoBehaviour>();
Check(Items(view.GetComponent<EmpireAtWar.Battle.Entities.Squadrons.SquadronFlightComponent>(), "fighters").SequenceEqual(fighters.OrderBy(f => f.Id)), "view: flight fighters list");
Check(Items(view.GetComponent<EmpireAtWar.Battle.Entities.Squadrons.SquadronHealthComponent>(), "fighters").SequenceEqual(fighters.OrderBy(f => f.Id)), "view: health fighters list");
Check(Items(view.GetComponentInChildren<WeaponComponent>(true), "hardPoints").Length == 8 && Items(view.GetComponentInChildren<WeaponComponent>(true), "hardPoints").All(g => g != null), "view: weapon hardPoints 8");
var fog = Items(view.GetComponent<EmpireAtWar.Battle.Vision.FogVisibilityComponent>(), "renderers");
Check(fog.Length == 8 && fog.All(r => r != null && ((Renderer)r).enabled && r.name == "objObject02_LOD2"), "view: fog renderers = 8 hulls");
Check(Items(view.GetComponent<EmpireAtWar.Battle.Entities.EntityBindings>(), "<Injectables>k__BackingField").Length == 16
    && Items(view.GetComponent<EmpireAtWar.Battle.Entities.EntityBindings>(), "<Injectables>k__BackingField").All(o => o != null), "view: 16 injectables (fighter + gun)");
var icon = (UnityEngine.UI.Image)new SerializedObject(view.GetComponent<EmpireAtWar.Battle.Entities.Squadrons.SquadronIconComponent>()).FindProperty("iconImage").objectReferenceValue;
Check(icon.sprite != null && icon.sprite.name == "TriFighterIcon", "view: world icon sprite TriFighterIcon");
Check(NoMissing(view), "view: no missing scripts");
foreach (var fighter in fighters)
{
    var gun = guns.Single(g => g.Id == fighter.Id);
    Check(gun.transform.localPosition.z > 1.5f, "view: Fighter" + fighter.Id + " gun at nose (+Z)");
}

var preview = AssetDatabase.LoadAssetAtPath<GameObject>(PREVIEW);
var holo = preview.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.enabled).ToArray();
var listed = Items(preview.GetComponent<EmpireAtWar.Battle.Economy.UnitSpawnView>(), "meshRenderers");
Check(holo.Length == 8 && holo.All(r => r.sharedMaterials.All(m => m.name == "Hologram")), "preview: 8 hologram hulls");
Check(listed.Length == 8 && listed.All(r => holo.Contains(r)), "preview: UnitSpawnView meshRenderers == shown");
Check(NoMissing(preview) && preview.transform.localScale == Vector3.one, "preview: root identity scale, no missing scripts");

var deps = new[] { VISUAL, VIEW, PREVIEW, DATA }.SelectMany(p => AssetDatabase.GetDependencies(p, true)).Distinct().ToArray();
Check(!deps.Any(d => d.Contains("Vulture") || d.Contains("TIEInterceptor")), "no donor (Vulture/TIE Interceptor) dependencies");
text.AppendLine("data: class=" + data.ShipClass + " hull=" + data.MemberHull + " shields=" + data.MemberShields + " cruise/combat=" + data.CruiseSpeed + "/" + data.CombatSpeed
    + " spacing=" + data.FormationSpacing + " nav=" + data.NavigationRadius + " roles=" + data.Roles);
foreach (var p in new[] { VISUAL, VIEW, PREVIEW, DATA, "Assets/Art/Textures/Ui/Icons/SquadronIcon/Separatist/TriFighterIcon.png" })
    text.AppendLine(p + " guid=" + AssetDatabase.AssetPathToGUID(p));
return text.ToString();
