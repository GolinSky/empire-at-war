using System.IO;
using System.Linq;
using System.Collections.Generic;
using EmpireAtWar.Components.AttackComponent;
using EmpireAtWar.Editor.Balance;
using EmpireAtWar.Entities.Squadrons.Data;
using EmpireAtWar.ViewComponents.Squadrons;
using EmpireAtWar.ViewComponents.Health;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// unity command script run --file Tools/Blender/TWing/Inspect.cs --entry TWingInspect.Run --json
// Read back saved TWing assets and render geometry-only previews (unowned, blue, green team).
public static class TWingInspect
{
    private const string OUTPUT = "Temp/SquadronImport/TWing/Previews/";
    private static readonly Vector4[] PALETTE = new[]{new Color(.15f,.35f,1f,1f),new Color(.2f,.9f,.25f,1f),new Color(1f,.2f,.15f,1f),new Color(1f,.8f,.1f,1f),new Color(.7f,.2f,1f,1f),new Color(.1f,.9f,.9f,1f),new Color(1f,.5f,.1f,1f),new Color(1f,1f,1f,1f)}.Select(c=>(Vector4)c.linear).ToArray();
    public static object Run()
    {
        Directory.CreateDirectory(OUTPUT);
        var data=AssetDatabase.LoadAssetAtPath<SquadronData>("Assets/Settings/Data/Squadron/TWingSquadronData.asset");
        var weapons=AssetDatabase.LoadAssetAtPath<WeaponsData>("Assets/Settings/Data/Models/Weapon/WeaponsData.asset");
        var view=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Models/Squadrons/TWingSquadronView.prefab");
        var model=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Models/Squadrons/TWing.prefab");
        var placement=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Ui/Reinforcement/TWingReinforcementView.prefab");
        var components=BalancePrefabBindings.Components(view).OfType<Component>().ToArray();
        var fighters=components.OfType<FighterHardPoint>().OrderBy(f=>f.Id).ToArray();
        var bindings=components.OfType<EmpireAtWar.Entities.BaseEntity.EntityBindings>().Single();
        Render(view,"Formation_Blue",0);
        Render(model,"Model_Unowned");Render(model,"Model_Blue",0);Render(model,"Model_Green",1);
        Render(placement,"Placement");
        var modelRenderers=BalancePrefabBindings.Components(model).OfType<MeshRenderer>().ToArray();
        var b=modelRenderers[0].bounds;foreach(var r in modelRenderers.Skip(1))b.Encapsulate(r.bounds);
        var result=new{data.MemberCount,data.TotalHull,data.TotalShields,data.CruiseSpeed,data.CombatSpeed,data.ShipClass,data.NavigationRadius,
            loadout=data.WeaponLoadout.Select(w=>w.WeaponType+" x"+w.Count).ToArray(),
            dps=data.WeaponLoadout.Sum(w=>weapons.GetProfile(w.WeaponType).DamagePerSecond*w.Count),
            bindings=new{health=BalancePrefabBindings.References(bindings.SquadronHealth,"fighters").Count,flight=BalancePrefabBindings.References(bindings.SquadronFlight,"fighters").Count,guns=BalancePrefabBindings.References(bindings.Weapons.Single(),"hardPoints").Count,injectables=bindings.Injectables.Length,fog=BalancePrefabBindings.References(bindings.FogVisibility.Single(),"renderers").Count},
            fighters=fighters.Select(f=>new{f.Id,f.name,guns=BalancePrefabBindings.Components(f.gameObject).OfType<WeaponHardPoint>().Select(w=>new{w.Id,type=w.WeaponType.ToString()}).ToArray()}).ToArray(),
            modelSize=b.size.ToString("F3"),modelCenter=b.center.ToString("F3"),
            meshes=components.OfType<MeshRenderer>().Count(),missingMaterials=components.OfType<MeshRenderer>().Sum(r=>r.sharedMaterials.Count(m=>m==null)),
            donorRefs=AssetDatabase.GetDependencies(AssetDatabase.GetAssetPath(view),true).Where(p=>p.Contains("AWing")).ToArray(),
            placementDonorRefs=AssetDatabase.GetDependencies(AssetDatabase.GetAssetPath(placement),true).Where(p=>p.Contains("AWing")).ToArray(),
            output=Path.GetFullPath(OUTPUT)};
        File.WriteAllText(OUTPUT+"Readback.json",Newtonsoft.Json.JsonConvert.SerializeObject(result,Newtonsoft.Json.Formatting.Indented));
        return result;
    }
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
