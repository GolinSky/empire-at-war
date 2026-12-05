using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Vision;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Editor.Rendering
{
    /// <summary>
    /// Moves every "Ship Light Overlay" renderer of a unit view from UnitRenderStateComponent.meshRenderers to
    /// lightRenderers: their user value carries the light blink (ShipLightUserValue) instead of team and highlight.
    /// A renderer mixing hull and light slots gets its light submeshes split into a child renderer first.
    /// Rerunning rebuilds the lists from the current prefabs and materials.
    /// </summary>
    [EditorToolInfo("Move Ship Light Overlay renderers of unit views into UnitRenderStateComponent.lightRenderers.")]
    public static class UnitLightsSetup
    {
        public const string OVERLAY_SHADER_NAME = "EmpireAtWar/Ship Light Overlay";
        public const string LIGHT_RENDERERS_PROPERTY = "lightRenderers";
        private const string MENU_PATH = "Tools/Empire At War/Rendering/Materials/Assign Unit Light Renderers";
        private const string MESH_RENDERERS_PROPERTY = "meshRenderers";
        private const string FOG_RENDERERS_PROPERTY = "renderers";
        private const string VIEW_FOLDER = "Assets/Prefabs/Models";
        private const string LIGHT_MESH_FOLDER = "Lights";
        private const string LIGHT_SUFFIX = "_Lights";

        /// <summary>Every material slot of the renderer is a light overlay.</summary>
        public static bool UsesLightOverlay(Renderer renderer)
        {
            Material[] materials = renderer.sharedMaterials.Where(material => material != null).ToArray();
            return materials.Length > 0 && materials.All(IsLightOverlay);
        }

        public static bool IsLightOverlay(Material material) => material.shader.name == OVERLAY_SHADER_NAME;

        public static MeshRenderer[] LightRenderers(GameObject root) =>
            root.GetComponentsInChildren<MeshRenderer>(true).Where(UsesLightOverlay).ToArray();

        [MenuItem(MENU_PATH)]
        public static void AssignAll()
        {
            var report = new StringBuilder("[UnitLights] Light renderers\n");
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { VIEW_FOLDER }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (asset.GetComponent<UnitRenderStateComponent>() == null) continue;

                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    string line = AssignLightRenderers(root, report);
                    if (line == null) continue;
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    report.AppendLine($"  {path}: {line}");
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            AssetDatabase.SaveAssets();
            Debug.Log(report.ToString());
        }

        /// <summary>
        /// Splits mixed renderers, then lists the light renderers on the root's render state and removes them from
        /// meshRenderers. Returns a summary, or null when nothing changed.
        /// </summary>
        public static string AssignLightRenderers(GameObject root, StringBuilder problems)
        {
            UnitRenderStateComponent renderState = root.GetComponent<UnitRenderStateComponent>();
            int split = 0;
            foreach (MeshRenderer mixed in root.GetComponentsInChildren<MeshRenderer>(true).ToArray())
            {
                if (SplitLightSlots(mixed, problems))
                    split++;
            }

            MeshRenderer[] lights = LightRenderers(root);
            var serializedState = new SerializedObject(renderState);
            SerializedProperty lightList = serializedState.FindProperty(LIGHT_RENDERERS_PROPERTY);
            SerializedProperty meshList = serializedState.FindProperty(MESH_RENDERERS_PROPERTY);
            List<Object> listedLights = Read(lightList);
            List<Object> meshes = Read(meshList);
            List<Object> keptMeshes = meshes.Where(renderer => !lights.Contains(renderer)).ToList();
            if (split == 0 && listedLights.SequenceEqual(lights) && keptMeshes.Count == meshes.Count)
                return null;

            SetArray(lightList, lights);
            SetArray(meshList, keptMeshes);
            serializedState.ApplyModifiedPropertiesWithoutUndo();
            return $"{lights.Length} light renderers, {meshes.Count - keptMeshes.Count} left meshRenderers, {split} split";
        }

        // A renderer holds one user value, so hull and light slots cannot share it. Light submeshes move to a child
        // renderer with the same transform (same hull damage pattern space). Only a hull-first slot order is split.
        private static bool SplitLightSlots(MeshRenderer renderer, StringBuilder problems)
        {
            Material[] slots = renderer.sharedMaterials;
            MeshFilter filter = renderer.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) return false;
            Mesh mesh = filter.sharedMesh;
            int count = Mathf.Min(slots.Length, mesh.subMeshCount);
            int[] lightSlots = Enumerable.Range(0, count).Where(i => slots[i] != null && IsLightOverlay(slots[i])).ToArray();
            if (lightSlots.Length == 0 || lightSlots.Length == count) return false;

            int hullSlots = count - lightSlots.Length;
            if (lightSlots[0] != hullSlots)
            {
                problems.AppendLine($"  NOT SPLIT (light slots not last) {renderer.name} in {renderer.transform.root.name}");
                return false;
            }

            Mesh lightMesh = SaveLightMesh(mesh, lightSlots);
            var child = new GameObject(renderer.name + LIGHT_SUFFIX);
            child.layer = renderer.gameObject.layer;
            child.transform.SetParent(renderer.transform, false);
            child.AddComponent<MeshFilter>().sharedMesh = lightMesh;
            MeshRenderer lightRenderer = child.AddComponent<MeshRenderer>();
            lightRenderer.sharedMaterials = lightSlots.Select(i => slots[i]).ToArray();
            lightRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lightRenderer.receiveShadows = false;
            lightRenderer.lightProbeUsage = renderer.lightProbeUsage;
            lightRenderer.renderingLayerMask = renderer.renderingLayerMask;
            renderer.sharedMaterials = slots.Take(hullSlots).ToArray();

            // Fog hides the split lights with the hull.
            foreach (FogVisibilityComponent fog in renderer.transform.root.GetComponentsInChildren<FogVisibilityComponent>(true))
            {
                var serializedFog = new SerializedObject(fog);
                SerializedProperty fogRenderers = serializedFog.FindProperty(FOG_RENDERERS_PROPERTY);
                List<Object> hidden = Read(fogRenderers);
                if (!hidden.Contains(renderer)) continue;
                hidden.Add(lightRenderer);
                SetArray(fogRenderers, hidden);
                serializedFog.ApplyModifiedPropertiesWithoutUndo();
            }

            return true;
        }

        private static Mesh SaveLightMesh(Mesh source, int[] subMeshes)
        {
            string sourceFolder = Path.GetDirectoryName(AssetDatabase.GetAssetPath(source)).Replace('\\', '/');
            string folder = sourceFolder + "/" + LIGHT_MESH_FOLDER;
            if (!AssetDatabase.IsValidFolder(folder))
                AssetDatabase.CreateFolder(sourceFolder, LIGHT_MESH_FOLDER);
            string path = $"{folder}/{source.name}{LIGHT_SUFFIX}.asset";

            Mesh lightMesh = Object.Instantiate(source);
            lightMesh.name = source.name + LIGHT_SUFFIX;
            lightMesh.subMeshCount = subMeshes.Length;
            for (int i = 0; i < subMeshes.Length; i++)
                lightMesh.SetIndices(source.GetIndices(subMeshes[i]), source.GetTopology(subMeshes[i]), i);
            lightMesh.RecalculateBounds();

            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(lightMesh, path);
                return lightMesh;
            }

            EditorUtility.CopySerialized(lightMesh, existing);
            Object.DestroyImmediate(lightMesh);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        private static List<Object> Read(SerializedProperty array)
        {
            var values = new List<Object>(array.arraySize);
            for (int i = 0; i < array.arraySize; i++)
                values.Add(array.GetArrayElementAtIndex(i).objectReferenceValue);
            return values;
        }

        private static void SetArray(SerializedProperty array, IReadOnlyList<Object> values)
        {
            array.arraySize = values.Count;
            for (int i = 0; i < values.Count; i++)
                array.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }
    }
}
