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
    /// Lines the scorch marks on unit lights up with the hull under them (ShipLightOverlay.shader). The mark pattern
    /// lives in renderer object space and its spacing in the material, so every light renderer must:
    ///   * share its object-to-world matrix with a Ship Lit renderer of the same view: lights that do not are baked
    ///     into a mesh copy in the space of the hull renderer they overlap, drawn by a new child of that renderer;
    ///   * carry that hull material's _HullDamageMarkScale and _HullDamageOpacityScale: copied onto the light
    ///     material, split per scale when one light material sits on hulls with different scales.
    /// Problems the tool cannot settle are reported, never guessed. Rerunning is safe.
    /// </summary>
    [EditorToolInfo("Pair unit light overlay renderers with their hull: same object space and the hull's scorch mark scales.")]
    public static class UnitLightsHullPairing
    {
        public const string MARK_SCALE_PROPERTY = "_HullDamageMarkScale";
        public const string OPACITY_SCALE_PROPERTY = "_HullDamageOpacityScale";
        private const string MENU_PATH = "Tools/Empire At War/Rendering/Materials/Pair Unit Lights With Hull";
        private const string REPORT_MENU_PATH = "Tools/Empire At War/Rendering/Materials/Report Unit Light Hull Pairing";
        private const string VIEW_FOLDER = "Assets/Prefabs/Models";
        private const string FOG_RENDERERS_PROPERTY = "renderers";
        private const string LIGHT_MESH_FOLDER = "Lights";
        private const string BAKED_SUFFIX = "_HullSpace";
        private const string SCALE_COPY_SUFFIX = "_Scale";
        private const string SHIP_LIT_SHADER_NAME = "EmpireAtWar/Ship Lit";
        private const float MATRIX_TOLERANCE = 1e-4f;

        private static readonly int MARK_SCALE_ID = Shader.PropertyToID(MARK_SCALE_PROPERTY);
        private static readonly int OPACITY_SCALE_ID = Shader.PropertyToID(OPACITY_SCALE_PROPERTY);

        [MenuItem(REPORT_MENU_PATH)]
        public static void ReportOnly() => Debug.Log(Run(false));

        [MenuItem(MENU_PATH)]
        public static void PairAll() => Debug.Log(Run(true));

        public static bool IsShipLit(Material material) => material != null && material.shader.name == SHIP_LIT_SHADER_NAME;

        /// <summary>The Ship Lit renderer of the view whose object-to-world matrix equals the light's, or null.</summary>
        public static MeshRenderer FindPairedHull(MeshRenderer light, IEnumerable<MeshRenderer> hulls) =>
            hulls.FirstOrDefault(hull => SameMatrix(hull.transform.localToWorldMatrix, light.transform.localToWorldMatrix));

        public static MeshRenderer[] HullRenderers(GameObject root) =>
            root.GetComponentsInChildren<MeshRenderer>(true)
                .Where(renderer => renderer.sharedMaterials.Any(IsShipLit)).ToArray();

        public static string Run(bool apply)
        {
            var report = new StringBuilder($"[UnitLights] Hull pairing ({(apply ? "apply" : "report")})\n");
            // Light material -> the (mark scale, opacity scale) its renderers need, with those renderers.
            var needs = new Dictionary<Material, Dictionary<Vector2, List<(string path, string renderer)>>>();
            int lights = 0, baked = 0, unpaired = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { VIEW_FOLDER }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<UnitRenderStateComponent>() == null)
                    continue;

                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    bool changed = false;
                    MeshRenderer[] hulls = HullRenderers(root);
                    foreach (MeshRenderer listedLight in UnitLightsSetup.LightRenderers(root))
                    {
                        MeshRenderer light = listedLight;
                        // A light replaced by a hull-space copy inside a nested prefab stays switched off.
                        if (!light.enabled)
                            continue;
                        lights++;
                        Mesh mesh = light.GetComponent<MeshFilter>().sharedMesh;
                        if (mesh.normals.Length == 0)
                            report.AppendLine($"  NO NORMALS {path}: {light.name} ({mesh.name})");

                        MeshRenderer hull = FindPairedHull(light, hulls);
                        if (hull == null)
                        {
                            MeshRenderer overlapped = FindOverlappedHull(light, hulls);
                            if (overlapped == null)
                            {
                                unpaired++;
                                report.AppendLine($"  NO HULL {path}: {light.name}");
                                continue;
                            }

                            // Station levels switch whole branches on and off: a light must stay in its own branch.
                            if (light.gameObject.activeInHierarchy != overlapped.gameObject.activeInHierarchy)
                            {
                                unpaired++;
                                report.AppendLine($"  NOT BAKED (active state differs) {path}: {light.name} -> {overlapped.name}");
                                continue;
                            }

                            report.AppendLine($"  {(apply ? "BAKED" : "TO BAKE")} {path}: {light.name} -> {overlapped.name}");
                            baked++;
                            if (apply)
                            {
                                light = BakeIntoHullSpace(light, overlapped);
                                changed = true;
                            }

                            hull = overlapped;
                        }

                        Vector2[] scales = hull.sharedMaterials.Where(IsShipLit)
                            .Select(material => new Vector2(material.GetFloat(MARK_SCALE_ID), material.GetFloat(OPACITY_SCALE_ID)))
                            .Distinct().ToArray();
                        if (scales.Length != 1)
                            report.AppendLine($"  MIXED HULL SCALES {path}: {hull.name} ({string.Join(", ", scales)}), using the first for {light.name}");

                        foreach (Material material in light.sharedMaterials.Where(material => material != null))
                        {
                            if (!needs.TryGetValue(material, out var byScale))
                                needs[material] = byScale = new Dictionary<Vector2, List<(string, string)>>();
                            if (!byScale.TryGetValue(scales[0], out var users))
                                byScale[scales[0]] = users = new List<(string, string)>();
                            users.Add((path, GetPath(light.transform, root.transform)));
                        }
                    }

                    if (apply && changed)
                    {
                        UnitLightsSetup.AssignLightRenderers(root, report);
                        PrefabUtility.SaveAsPrefabAsset(root, path);
                    }
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            int materialsSet = 0, materialsSplit = 0;
            foreach (KeyValuePair<Material, Dictionary<Vector2, List<(string path, string renderer)>>> need in needs)
            {
                Vector2[] scales = need.Value.Keys.ToArray();
                if (scales.Length > 1)
                {
                    materialsSplit++;
                    report.AppendLine($"  {(apply ? "SPLIT" : "TO SPLIT")} {AssetDatabase.GetAssetPath(need.Key)}: {string.Join(", ", scales)}");
                }

                if (!apply)
                    continue;

                if (SetScales(need.Key, scales[0]))
                    materialsSet++;
                for (int i = 1; i < scales.Length; i++)
                {
                    Material copy = GetScaleCopy(need.Key, i);
                    if (SetScales(copy, scales[i]))
                        materialsSet++;
                    foreach (IGrouping<string, (string path, string renderer)> prefab in need.Value[scales[i]].GroupBy(user => user.path))
                        ReplaceMaterial(prefab.Key, prefab.Select(user => user.renderer), need.Key, copy);
                }
            }

            AssetDatabase.SaveAssets();
            report.Insert(0, $"lights={lights} {(apply ? "baked" : "toBake")}={baked} noHull={unpaired} " +
                             $"materials={needs.Count} {(apply ? "set" : "toSet")}={materialsSet} split={materialsSplit}\n");
            return report.ToString();
        }

        private static bool SetScales(Material material, Vector2 scales)
        {
            if (Mathf.Approximately(material.GetFloat(MARK_SCALE_ID), scales.x) &&
                Mathf.Approximately(material.GetFloat(OPACITY_SCALE_ID), scales.y))
                return false;

            material.SetFloat(MARK_SCALE_ID, scales.x);
            material.SetFloat(OPACITY_SCALE_ID, scales.y);
            EditorUtility.SetDirty(material);
            return true;
        }

        private static Material GetScaleCopy(Material source, int index)
        {
            string sourcePath = AssetDatabase.GetAssetPath(source);
            string copyPath = Path.Combine(Path.GetDirectoryName(sourcePath),
                Path.GetFileNameWithoutExtension(sourcePath) + SCALE_COPY_SUFFIX + index + ".mat").Replace('\\', '/');
            Material copy = AssetDatabase.LoadAssetAtPath<Material>(copyPath);
            if (copy != null)
                return copy;

            AssetDatabase.CopyAsset(sourcePath, copyPath);
            return AssetDatabase.LoadAssetAtPath<Material>(copyPath);
        }

        private static void ReplaceMaterial(string prefabPath, IEnumerable<string> rendererPaths, Material from, Material to)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                foreach (string rendererPath in rendererPaths)
                {
                    MeshRenderer renderer = root.transform.Find(rendererPath).GetComponent<MeshRenderer>();
                    renderer.sharedMaterials = renderer.sharedMaterials.Select(material => material == from ? to : material).ToArray();
                }

                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // The Ship Lit renderer whose bounds share the most volume with the light's, searched from the light's own
        // branch outward: station levels each carry a full hull, so a level's lights pair with that level's hull.
        private static MeshRenderer FindOverlappedHull(MeshRenderer light, MeshRenderer[] hulls)
        {
            for (Transform branch = light.transform.parent; branch != null; branch = branch.parent)
            {
                MeshRenderer found = FindMostOverlapping(light, hulls.Where(hull => hull.transform.IsChildOf(branch)));
                if (found != null)
                    return found;
            }

            return null;
        }

        private static MeshRenderer FindMostOverlapping(MeshRenderer light, IEnumerable<MeshRenderer> hulls)
        {
            Bounds lightBounds = light.bounds;
            MeshRenderer best = null;
            float bestVolume = 0f;
            foreach (MeshRenderer hull in hulls)
            {
                Bounds hullBounds = hull.bounds;
                Vector3 min = Vector3.Max(lightBounds.min, hullBounds.min);
                Vector3 max = Vector3.Min(lightBounds.max, hullBounds.max);
                Vector3 size = Vector3.Max(max - min, Vector3.zero);
                // Flat light sheets have no depth: give every axis a floor so a thin overlap still counts.
                float volume = Mathf.Max(size.x, 1e-3f) * Mathf.Max(size.y, 1e-3f) * Mathf.Max(size.z, 1e-3f);
                if (max.x < min.x || max.y < min.y || max.z < min.z || volume <= bestVolume)
                    continue;
                best = hull;
                bestVolume = volume;
            }

            return best;
        }

        // A light mesh copy in the hull renderer's object space, drawn by a new child of the hull renderer with an
        // identity transform. The old light renderer is removed (or switched off inside a nested prefab instance).
        private static MeshRenderer BakeIntoHullSpace(MeshRenderer light, MeshRenderer hull)
        {
            // A nested unit view (Chimaera nests the ISD II view) may already carry the copy baked in its source.
            Transform existing = hull.transform.Find(light.name + BAKED_SUFFIX);
            if (existing != null)
            {
                light.enabled = false;
                return existing.GetComponent<MeshRenderer>();
            }

            Mesh source = light.GetComponent<MeshFilter>().sharedMesh;
            Matrix4x4 toHull = hull.transform.worldToLocalMatrix * light.transform.localToWorldMatrix;
            Matrix4x4 normalToHull = toHull.inverse.transpose;

            Mesh baked = Object.Instantiate(source);
            baked.name = source.name + BAKED_SUFFIX;
            baked.vertices = source.vertices.Select(vertex => toHull.MultiplyPoint3x4(vertex)).ToArray();
            if (source.normals.Length > 0)
                baked.normals = source.normals.Select(normal => normalToHull.MultiplyVector(normal).normalized).ToArray();
            if (source.tangents.Length > 0)
                baked.tangents = source.tangents.Select(tangent =>
                {
                    Vector3 direction = toHull.MultiplyVector(tangent).normalized;
                    return new Vector4(direction.x, direction.y, direction.z, tangent.w);
                }).ToArray();
            baked.RecalculateBounds();
            baked = SaveMesh(baked, AssetDatabase.GetAssetPath(source));

            // A plain light object moves under the hull with an identity transform: every reference to it stays valid.
            if (!PrefabUtility.IsPartOfPrefabInstance(light) && light.transform.childCount == 0)
            {
                light.transform.SetParent(hull.transform, false);
                light.transform.localPosition = Vector3.zero;
                light.transform.localRotation = Quaternion.identity;
                light.transform.localScale = Vector3.one;
                light.GetComponent<MeshFilter>().sharedMesh = baked;
                return light;
            }

            var child = new GameObject(light.name + BAKED_SUFFIX);
            child.layer = light.gameObject.layer;
            child.transform.SetParent(hull.transform, false);
            child.AddComponent<MeshFilter>().sharedMesh = baked;
            MeshRenderer bakedRenderer = child.AddComponent<MeshRenderer>();
            bakedRenderer.sharedMaterials = light.sharedMaterials;
            bakedRenderer.shadowCastingMode = light.shadowCastingMode;
            bakedRenderer.receiveShadows = light.receiveShadows;
            bakedRenderer.lightProbeUsage = light.lightProbeUsage;
            bakedRenderer.reflectionProbeUsage = light.reflectionProbeUsage;
            bakedRenderer.renderingLayerMask = light.renderingLayerMask;
            bakedRenderer.motionVectorGenerationMode = light.motionVectorGenerationMode;
            bakedRenderer.allowOcclusionWhenDynamic = light.allowOcclusionWhenDynamic;
            bakedRenderer.enabled = light.enabled;

            foreach (FogVisibilityComponent fog in light.transform.root.GetComponentsInChildren<FogVisibilityComponent>(true))
            {
                var serializedFog = new SerializedObject(fog);
                SerializedProperty fogRenderers = serializedFog.FindProperty(FOG_RENDERERS_PROPERTY);
                var hidden = new List<Object>();
                for (int i = 0; i < fogRenderers.arraySize; i++)
                    hidden.Add(fogRenderers.GetArrayElementAtIndex(i).objectReferenceValue);
                // The old renderer stays listed too: fog hides every renderer of the unit, drawn or not.
                if (!hidden.Contains(light) || hidden.Contains(bakedRenderer)) continue;
                hidden.Add(bakedRenderer);
                fogRenderers.arraySize = hidden.Count;
                for (int i = 0; i < hidden.Count; i++)
                    fogRenderers.GetArrayElementAtIndex(i).objectReferenceValue = hidden[i];
                serializedFog.ApplyModifiedPropertiesWithoutUndo();
            }

            // Nested prefab objects (or objects with children) stay; the old copy stops drawing.
            light.enabled = false;
            return bakedRenderer;
        }

        private static Mesh SaveMesh(Mesh mesh, string sourceAssetPath)
        {
            string sourceFolder = Path.GetDirectoryName(sourceAssetPath).Replace('\\', '/');
            if (sourceFolder.EndsWith("/" + LIGHT_MESH_FOLDER))
                sourceFolder = sourceFolder.Substring(0, sourceFolder.Length - LIGHT_MESH_FOLDER.Length - 1);
            string folder = sourceFolder + "/" + LIGHT_MESH_FOLDER;
            if (!AssetDatabase.IsValidFolder(folder))
                AssetDatabase.CreateFolder(sourceFolder, LIGHT_MESH_FOLDER);
            string path = $"{folder}/{mesh.name}.asset";

            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }

            EditorUtility.CopySerialized(mesh, existing);
            Object.DestroyImmediate(mesh);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        private static bool SameMatrix(Matrix4x4 a, Matrix4x4 b)
        {
            for (int i = 0; i < 16; i++)
            {
                if (Mathf.Abs(a[i] - b[i]) > MATRIX_TOLERANCE * Mathf.Max(1f, Mathf.Abs(a[i])))
                    return false;
            }

            return true;
        }

        private static string GetPath(Transform transform, Transform root)
        {
            var names = new List<string>();
            for (Transform current = transform; current != root; current = current.parent)
                names.Insert(0, current.name);
            return string.Join("/", names);
        }
    }
}
