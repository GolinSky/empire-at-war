using System.IO;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Composition;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace EmpireAtWar.Editor
{
    public static class SpaceHazardVisualBuilder
    {
        private const string MATERIAL_FOLDER = "Assets/Art/Materials/Vfx";
        private const string PREFAB_FOLDER = "Assets/Prefabs/Vfx/SpaceHazards";
        // Vanilla EaW W_NEBULA00.ALO GeoSphere and wraps, converted by Tools/Blender/NebulaHazard/Convert.py.
        private const string MESH_PATH = "Assets/Art/Models/Vfx/NebulaHazard/NebulaHazardSphere.obj";
        private const string TEXTURE_FOLDER = "Assets/Art/Textures/Vfx/NebulaHazard";

        [MenuItem("Tools/Empire At War/Build Space Hazard Visuals")]
        public static void Build()
        {
            Directory.CreateDirectory(PREFAB_FOLDER);
            Directory.CreateDirectory(MATERIAL_FOLDER);
            AssetDatabase.Refresh();
            Material nebula = CloudMaterial("NebulaHazard", false);
            Material ion = CloudMaterial("IonStormHazard", true);
            Material arc = AssetDatabase.LoadAssetAtPath<Material>(MATERIAL_FOLDER + "/SpaceHazardArc.mat");
            if (arc == null)
            {
                arc = new Material(Shader.Find("EmpireAtWar/SpaceHazardArc"));
                AssetDatabase.CreateAsset(arc, MATERIAL_FOLDER + "/SpaceHazardArc.mat");
            }
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(MESH_PATH);
            if (mesh == null)
                throw new FileNotFoundException("Run Tools/Blender/NebulaHazard/Convert.py first.", MESH_PATH);
            HazardCloud cloud = CreateCloud(mesh, nebula, arc);
            HazardEntryCue entry = CreateEntry(arc);
            foreach (string guid in AssetDatabase.FindAssets("t:SpaceHazardData", new[] { "Assets/Settings" }))
            {
                var data = AssetDatabase.LoadAssetAtPath<SpaceHazardData>(AssetDatabase.GUIDToAssetPath(guid));
                var serialized = new SerializedObject(data);
                serialized.FindProperty("<VisualMaterial>k__BackingField").objectReferenceValue = data.HazardType == HazardType.IonStorm ? ion : nebula;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(data);
            }
            const string sceneContext = "Assets/Prefabs/View/LifetimeScopes/SceneContext.prefab";
            GameObject root = PrefabUtility.LoadPrefabContents(sceneContext);
            try
            {
                foreach (BattleMapBuilder view in root.GetComponentsInChildren<BattleMapBuilder>(true))
                {
                    var serialized = new SerializedObject(view);
                    serialized.FindProperty("hazardPrefab").objectReferenceValue = cloud;
                    
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                }
                var effects = root.GetComponentInChildren<HazardEntryCueSpawner>(true);
                if (effects == null) effects = root.AddComponent<HazardEntryCueSpawner>();
                var effectsSerialized = new SerializedObject(effects);
                effectsSerialized.FindProperty("hazardEntryPrefab").objectReferenceValue = entry;
                effectsSerialized.ApplyModifiedPropertiesWithoutUndo();
                var scope = root.GetComponent<BattleScope>();
                var scopeSerialized = new SerializedObject(scope);
                scopeSerialized.FindProperty("hazardEffectsView").objectReferenceValue = effects;
                scopeSerialized.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, sceneContext);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            AssetDatabase.SaveAssets();
        }

        private static Material CloudMaterial(string name, bool ion)
        {
            string path = MATERIAL_FOLDER + "/" + name + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Shader.Find("EmpireAtWar/NebulaHazardSphere");
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            // Keep the asset (and its GUID in the hazard presets); drop the old sheet shader's properties.
            material.shader = shader;
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(
                TEXTURE_FOLDER + (ion ? "/NebulaWrapIon.png" : "/NebulaWrap.png")));
            // Vanilla Nebula.fx values: UVScrollRate 0.001, DistortionScale 25, SFreq 0.002, TFreq 0.05.
            // Tints keep the two types apart at a glance: violet gas versus a cold, faster cyan storm.
            material.SetColor("_Tint", ion ? new Color(0.55f, 0.95f, 1.2f) : new Color(1f, 0.7f, 1.15f));
            material.SetFloat("_Saturation", ion ? 0.35f : 0.75f);
            material.SetFloat("_Intensity", ion ? 1.7f : 2.4f);
            // Lower = the silhouette stays bright closer to the rim, so the zone edge reads at a glance.
            material.SetFloat("_EdgeSoftness", 0.7f);
            material.SetVector("_ScrollRate", ion ? new Vector4(0.004f, 0.003f, 0f, 0f) : new Vector4(0.001f, 0.001f, 0f, 0f));
            material.SetFloat("_Distortion", 25f);
            material.SetFloat("_SpatialFrequency", 0.002f);
            material.SetFloat("_TemporalFrequency", ion ? 0.12f : 0.05f);
            material.renderQueue = -1;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static HazardCloud CreateCloud(Mesh mesh, Material material, Material arcMaterial)
        {
            var root = new GameObject("SpaceHazard");
            try
            {
                var view = root.AddComponent<HazardCloud>();
                var serialized = new SerializedObject(view);
                var sphere = new GameObject("Sphere");
                sphere.transform.SetParent(root.transform, false);
                sphere.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer renderer = sphere.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                serialized.FindProperty("sphere").objectReferenceValue = renderer;
                var arcObject = new GameObject("Arc");
                arcObject.transform.SetParent(root.transform, false);
                serialized.FindProperty("arc").objectReferenceValue = AddLine(arcObject, arcMaterial, 2f);
                serialized.ApplyModifiedPropertiesWithoutUndo();
                string path = PREFAB_FOLDER + "/SpaceHazard.prefab";
                PrefabUtility.SaveAsPrefabAsset(root, path);
                return AssetDatabase.LoadAssetAtPath<HazardCloud>(path);
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static HazardEntryCue CreateEntry(Material material)
        {
            var root = new GameObject("HazardEntryCue");
            try
            {
                var cue = root.AddComponent<HazardEntryCue>();
                var serialized = new SerializedObject(cue);
                serialized.FindProperty("line").objectReferenceValue = AddLine(root, material, 2f);
                serialized.ApplyModifiedPropertiesWithoutUndo();
                string path = PREFAB_FOLDER + "/HazardEntryCue.prefab";
                PrefabUtility.SaveAsPrefabAsset(root, path);
                return AssetDatabase.LoadAssetAtPath<HazardEntryCue>(path);
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static LineRenderer AddLine(GameObject target, Material material, float width)
        {
            LineRenderer line = target.AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.useWorldSpace = false;
            line.widthMultiplier = width;
            line.startColor = new Color(0.65f, 0.9f, 1f);
            line.endColor = line.startColor;
            line.shadowCastingMode = ShadowCastingMode.Off;
            return line;
        }
    }
}
