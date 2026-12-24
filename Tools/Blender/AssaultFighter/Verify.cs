using System.IO;
using System.Linq;
using System.Collections.Generic;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Editor.Balance;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// unity command script run --file Tools/Blender/AssaultFighter/Verify.cs --entry AssaultFighterVerify.Run --json
// Read back the saved assets, assert the import contract and render geometry-only previews (unowned, blue and red team).
public static class AssaultFighterVerify
{
    private const string OUTPUT = "Temp/SquadronImport/AssaultFighter/Previews/";
    private const string VIEW = "Assets/Prefabs/Models/Squadrons/AssaultFighterSquadronView.prefab";
    private const string DATA = "Assets/Settings/Data/Squadron/AssaultFighterSquadronData.asset";
    private const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/AssaultFighterReinforcementView.prefab";
    private const string ICON = "Assets/Art/Textures/Ui/Icons/SquadronIcon/Underworld/AssaultFighterIcon.png";
    private static readonly Vector4[] PALETTE = new[]{new Color(.15f,.35f,1f,1f),new Color(.2f,.9f,.25f,1f),new Color(1f,.2f,.15f,1f),new Color(1f,.8f,.1f,1f),new Color(.7f,.2f,1f,1f),new Color(.1f,.9f,.9f,1f),new Color(1f,.5f,.1f,1f),new Color(1f,1f,1f,1f)}.Select(c=>(Vector4)c.linear).ToArray();
    public static object Run()
    {
        Directory.CreateDirectory(OUTPUT);
        var data = AssetDatabase.LoadAssetAtPath<SquadronData>(DATA);
        var weapons = AssetDatabase.LoadAssetAtPath<WeaponsData>("Assets/Settings/Data/Models/Weapon/WeaponsData.asset");
        var view = AssetDatabase.LoadAssetAtPath<GameObject>(VIEW);
        var model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Models/Squadrons/AssaultFighter.prefab");
        var placement = AssetDatabase.LoadAssetAtPath<GameObject>(PREVIEW);
        var icon = AssetDatabase.LoadAssetAtPath<Sprite>(ICON);
        var components = BalancePrefabBindings.Components(view).OfType<Component>().ToArray();
        Check(components.All(c => c != null), "no missing scripts");
        var bindings = components.OfType<EntityBindings>().Single();
        var fighters = components.OfType<FighterHardPoint>().OrderBy(f => f.Id).ToArray();
        var guns = components.OfType<WeaponHardPoint>().ToArray();
        Check(fighters.Length == 5 && data.MemberCount == 5 && fighters.Select(f => f.Id).SequenceEqual(Enumerable.Range(0, 5)), "5 members, ids 0-4");
        Check(guns.Length == 5 && guns.All(g => g.WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("AssaultFighterLaser")), "5 AssaultFighterLaser guns");
        Check(fighters.All(f => f.Gun != null && BalancePrefabBindings.Components(f.gameObject).OfType<WeaponHardPoint>().Single() == f.Gun), "each craft owns its gun");
        Check(BalancePrefabBindings.References(bindings.SquadronHealth, "fighters").ToHashSet().SetEquals(fighters), "all craft in health");
        Check(BalancePrefabBindings.References(bindings.SquadronFlight, "fighters").ToHashSet().SetEquals(fighters), "all craft in flight");
        Check(BalancePrefabBindings.References(bindings.Weapons.Single(), "hardPoints").ToHashSet().SetEquals(guns), "all guns registered");
        Check(bindings.Injectables.ToHashSet().SetEquals(fighters.Cast<MonoBehaviour>().Concat(guns)), "injectables = craft + guns");
        Check(data.WeaponLoadout.Single().WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("AssaultFighterLaser") && data.WeaponLoadout.Single().Count == guns.Length, "loadout = mounts");
        Check(data.ShipClass == ShipClass.Fighter && data.Abilities.Count() == 0, "fighter without abilities");
        Check(!components.Any(c => c is Collider || c is TrailRenderer), "no colliders or trails");
        var meshes = components.OfType<MeshRenderer>().ToArray();
        Check(meshes.Length == 5 && meshes.All(r => r.sharedMaterials.All(m => m != null && m.GetTexture("_TeamMaskMap") != null)), "5 hulls with team mask");
        Check(((UnityEngine.UI.Image)new SerializedObject(bindings.SquadronIcon).FindProperty("iconImage").objectReferenceValue).sprite == icon, "own icon");
        var bounds = fighters[0].Body.localRotation == Quaternion.identity ? meshes[0].bounds : default;
        Check(Mathf.Abs(bounds.size.z - 11f / 12.71f * 4.02f) < .01f, "craft length 3.48");
        foreach (string path in new[] { VIEW, PREVIEW, DATA })
            Check(!AssetDatabase.GetDependencies(path, true).Any(p => p.Contains("TWing") || p.Contains("AWing") || p.Contains("/A6")), "no donor dependency: " + path);

        var definition = weapons.GetDefinition(EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("AssaultFighterLaser"));
        Check(definition.Scope == WeaponScope.Unit && definition.Unit == "AssaultFighter" && definition.Faction == KnownFactions.UNDERWORLD, "unit-scoped weapon");
        Check(weapons.Weapons.Count(w => w.WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("AssaultFighterLaser")) == 1 && weapons.GetDefinition(EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyQuadMassDriver")).DisplayName.Contains("Mass Driver"), "one weapon row, id 204 intact");
        var profile = weapons.GetProfile(EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("AssaultFighterLaser"), KnownFactions.UNDERWORLD);
        Check(profile.Color.r > .9f && profile.Color.g < .1f, "red bolt");
        var roster = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Settings/Data/Factions/Underworld/UnderworldFaction.asset")).FindProperty("squadrons.keyValue");
        var unit = Value(roster, (int)KnownSquadrons.ASSAULT_FIGHTER);
        Check(unit.FindPropertyRelative("<Icon>k__BackingField").objectReferenceValue == icon, "roster icon");
        var ui = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Settings/Data/Models/ShipUi/ShipUiData.asset"));
        Check(Value(ui.FindProperty("squadronIconWrapper.keyValue"), 402).objectReferenceValue == icon, "HUD icon");
        var tooltip = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Settings/Data/Tooltip/TooltipIconData.asset")).FindProperty("icons");
        Check(Rows(tooltip).Single(r => r.FindPropertyRelative("key").stringValue == unit.FindPropertyRelative("iconKey").stringValue).FindPropertyRelative("sprite").objectReferenceValue == icon, "tooltip icon");
        var reinforcement = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Settings/Data/Reinforcement/ReinforcementData.asset"));
        Check(Value(reinforcement.FindProperty("spawnSquadronWrapper.keyValue"), 402).FindPropertyRelative("m_AssetGUID").stringValue == AssetDatabase.AssetPathToGUID(PREVIEW), "placement preview");
        var mapping = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Settings/AssetMappingData.asset")).FindProperty("assetMappings.keyValue");
        foreach (string path in new[] { VIEW, DATA })
            Check(Rows(mapping).Single(r => r.FindPropertyRelative("key").stringValue == Path.GetFileNameWithoutExtension(path)).FindPropertyRelative("value.m_AssetGUID").stringValue == AssetDatabase.AssetPathToGUID(path), "mapping " + path);
        var sounds = AssetDatabase.LoadAssetAtPath<EmpireAtWar.Platform.Audio.ShipSfxData>("Assets/Settings/Data/Models/Audio/ShipSfxData.asset").GetUnit(KnownSquadrons.ASSAULT_FIGHTER);
        Check(sounds.Engine.HasClip && sounds.Explosion.HasClip, "sounds");
        var settings = UnityEditor.AddressableAssets.AddressableAssetSettingsDefaultObject.Settings;
        foreach (var (path, address, group) in new[] { (VIEW, "AssaultFighterSquadronView", "UnderworldUnitViews"), (PREVIEW, "AssaultFighterReinforcementView", "UnderworldUnitViews"), (DATA, "AssaultFighterSquadronData", "Data"), (ICON, ICON, "SharedIcons") })
        {
            var entry = settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(path));
            Check(entry != null && entry.address == address && entry.parentGroup.Name == group, "address " + address);
        }

        Render(view, "Formation_Blue", 0); Render(model, "Model_Unowned"); Render(model, "Model_Red", 2); Render(placement, "Placement");
        return new { checks = _checks, total = data.TotalHull + " hull / " + data.TotalShields + " shields", dps = profile.DamagePerSecond * guns.Length,
            profile.Range, size = bounds.size.ToString("F3"), price = unit.FindPropertyRelative("<Price>k__BackingField").boxedValue, output = Path.GetFullPath(OUTPUT) };
    }

    private static int _checks;
    private static void Check(bool passed, string name) { if (!passed) throw new System.InvalidOperationException("FAILED: " + name); _checks++; }
    private static IEnumerable<SerializedProperty> Rows(SerializedProperty array) => Enumerable.Range(0, array.arraySize).Select(i => array.GetArrayElementAtIndex(i));
    private static SerializedProperty Value(SerializedProperty array, int key) => Rows(array).Single(r => r.FindPropertyRelative("key").intValue == key).FindPropertyRelative("value");
    private static void Render(GameObject source,string name,int team=-1)
    {
        var scene=EditorSceneManager.NewPreviewScene();
        var oldAmbient=RenderSettings.ambientLight;var oldMode=RenderSettings.ambientMode;var oldActive=RenderTexture.active;
        var root=new GameObject("Preview");SceneManager.MoveGameObjectToScene(root,scene);
        var cameraObject=new GameObject("Camera");SceneManager.MoveGameObjectToScene(cameraObject,scene);
        var camera=cameraObject.AddComponent<Camera>();camera.scene=scene;camera.enabled=false;camera.orthographic=true;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.035f,.045f,.065f,1);camera.nearClipPlane=.01f;camera.farClipPlane=2000;camera.cullingMask=1<<30;
        var target=RenderTexture.GetTemporary(1200,900,24,RenderTextureFormat.ARGB32);camera.targetTexture=target;
        var texture=new Texture2D(1200,900,TextureFormat.RGBA32,false);var clones=new List<Material>();
        try
        {
            RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.4f,.42f,.47f);
            foreach(var direction in new[]{new Vector3(35,30,0),new Vector3(-20,-130,0)})
            {var go=new GameObject("Light");SceneManager.MoveGameObjectToScene(go,scene);var light=go.AddComponent<Light>();light.type=LightType.Directional;light.intensity=direction.x>0?1.4f:.7f;light.cullingMask=1<<30;go.transform.rotation=Quaternion.Euler(direction);}
            var components=BalancePrefabBindings.Components(source).OfType<Component>().ToArray();
            var renders=new List<MeshRenderer>();
            foreach(var original in components.OfType<MeshRenderer>().Where(r=>r.enabled))
            {
                var go=new GameObject(original.name);go.layer=30;go.transform.SetParent(root.transform,false);go.transform.position=original.transform.position;go.transform.rotation=original.transform.rotation;go.transform.localScale=original.transform.lossyScale;
                go.AddComponent<MeshFilter>().sharedMesh=components.OfType<MeshFilter>().Single(f=>f.transform==original.transform).sharedMesh;
                var renderer=go.AddComponent<MeshRenderer>();
                renderer.sharedMaterials=original.sharedMaterials.Select(m=>{var c=new Material(m);c.SetVectorArray("_TeamColors",PALETTE);clones.Add(c);return c;}).ToArray();
                renderer.SetShaderUserValue((uint)(team+1));renders.Add(renderer);
            }
            var bounds=renders[0].bounds;foreach(var renderer in renders.Skip(1))bounds.Encapsulate(renderer.bounds);
            camera.orthographicSize=Mathf.Max(bounds.size.x,Mathf.Max(bounds.size.y,bounds.size.z))*.65f;
            camera.transform.position=bounds.center+new Vector3(1,1.2f,1.4f)*100;camera.transform.LookAt(bounds.center);
            camera.Render();RenderTexture.active=target;texture.ReadPixels(new Rect(0,0,1200,900),0,0);texture.Apply();File.WriteAllBytes(OUTPUT+name+".png",texture.EncodeToPNG());
        }
        finally
        {RenderTexture.active=oldActive;camera.targetTexture=null;RenderTexture.ReleaseTemporary(target);UnityEngine.Object.DestroyImmediate(texture);foreach(var c in clones)UnityEngine.Object.DestroyImmediate(c);EditorSceneManager.ClosePreviewScene(scene);RenderSettings.ambientLight=oldAmbient;RenderSettings.ambientMode=oldMode;}
    }
}
