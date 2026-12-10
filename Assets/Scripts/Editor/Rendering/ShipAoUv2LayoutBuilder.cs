using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Editor.Rendering
{
    /// <summary>
    /// Writes <see cref="ShipAoUv2Layout"/> for every mesh in <see cref="ShipAoScope"/> and reimports their models.
    /// Materials that share a mesh share one layout; their meshes are packed as squares sized by surface area.
    /// Run: <c>unity command script eval --code "return EmpireAtWar.Editor.Rendering.ShipAoUv2LayoutBuilder.Build();"</c>
    /// </summary>
    public static class ShipAoUv2LayoutBuilder
    {
        public const int TEXTURE_SIZE = 512;

        private const float CHART_MARGIN_TEXELS = 4f;
        private const float MAX_PACK_MARGIN = 0.05f;
        private const float RECT_GAP_TEXELS = 2f;
        private const int PACK_SEARCH_STEPS = 30;
        private const float MIN_AREA_SHARE = 0.002f;
        private const string MESH_ASSET_EXTENSION = ".asset";

        public static string Build()
        {
            ShipAoScope scope = ShipAoScope.Find();
            var layout = new ShipAoUv2Layout();
            List<List<ShipAoScope.Instance>> groups = GroupBySharedMesh(scope.Instances);
            foreach (List<ShipAoScope.Instance> group in groups)
            {
                Dictionary<Mesh, float> areas = group
                    .GroupBy(instance => instance.Mesh)
                    .ToDictionary(meshes => meshes.Key, meshes => WorldArea(meshes.First()));
                foreach ((Mesh mesh, Rect rect) in Pack(areas))
                {
                    AddPlacement(layout, mesh, rect);
                }
            }

            var models = new HashSet<string>(ShipAoUv2Layout.Load().models.Select(model => model.path).Where(IsModel));
            models.UnionWith(layout.models.Select(model => model.path).Where(IsModel));
            layout.Save();
            AssetDatabase.ImportAsset(ShipAoUv2Layout.PATH, ImportAssetOptions.ForceUpdate);
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (string path in models)
                {
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
            int meshAssets = UnwrapMeshAssets(layout);

            int meshCount = layout.models.Sum(model => model.meshes.Count);
            return $"{groups.Count} layout groups, {meshCount} meshes, {models.Count} models reimported, {meshAssets} mesh assets unwrapped";
        }

        private static List<List<ShipAoScope.Instance>> GroupBySharedMesh(List<ShipAoScope.Instance> instances)
        {
            var groups = new List<List<ShipAoScope.Instance>>();
            var groupOfMaterial = new Dictionary<Material, List<ShipAoScope.Instance>>();
            var groupOfMesh = new Dictionary<Mesh, List<ShipAoScope.Instance>>();
            foreach (ShipAoScope.Instance instance in instances)
            {
                groupOfMaterial.TryGetValue(instance.Material, out List<ShipAoScope.Instance> byMaterial);
                groupOfMesh.TryGetValue(instance.Mesh, out List<ShipAoScope.Instance> byMesh);
                List<ShipAoScope.Instance> target = byMaterial ?? byMesh;
                if (target == null)
                {
                    target = new List<ShipAoScope.Instance>();
                    groups.Add(target);
                }
                if (byMaterial != null && byMesh != null && byMaterial != byMesh)
                {
                    target.AddRange(byMesh);
                    groups.Remove(byMesh);
                }
                target.Add(instance);
                foreach (ShipAoScope.Instance member in target)
                {
                    groupOfMaterial[member.Material] = target;
                    groupOfMesh[member.Mesh] = target;
                }
            }
            return groups;
        }

        private static float WorldArea(ShipAoScope.Instance instance)
        {
            Matrix4x4 toWorld = instance.Renderer.transform.localToWorldMatrix;
            Vector3[] vertices = instance.Mesh.vertices;
            int[] triangles = instance.Mesh.triangles;
            float area = 0f;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3 a = toWorld.MultiplyPoint3x4(vertices[triangles[i]]);
                Vector3 b = toWorld.MultiplyPoint3x4(vertices[triangles[i + 1]]);
                Vector3 c = toWorld.MultiplyPoint3x4(vertices[triangles[i + 2]]);
                area += Vector3.Cross(b - a, c - a).magnitude * 0.5f;
            }
            return area;
        }

        // Shelf packing of squares with side ~ sqrt(area), scaled up as far as the unit square allows.
        private static List<(Mesh, Rect)> Pack(Dictionary<Mesh, float> areas)
        {
            if (areas.Count == 1)
            {
                return new List<(Mesh, Rect)> { (areas.Keys.First(), new Rect(0f, 0f, 1f, 1f)) };
            }

            // A floor keeps slivers (antennas, barrels) from collapsing to no texels.
            float minArea = areas.Values.Max() * MIN_AREA_SHARE;
            List<KeyValuePair<Mesh, float>> sorted = areas
                .Select(pair => new KeyValuePair<Mesh, float>(pair.Key, Mathf.Max(pair.Value, minArea)))
                .OrderByDescending(pair => pair.Value).ToList();
            float gap = RECT_GAP_TEXELS / TEXTURE_SIZE;
            float low = 0f;
            float high = 1f / Mathf.Sqrt(sorted[0].Value);
            List<(Mesh, Rect)> best = null;
            for (int step = 0; step < PACK_SEARCH_STEPS; step++)
            {
                float scale = (low + high) * 0.5f;
                List<(Mesh, Rect)> packed = TryShelfPack(sorted, scale, gap);
                if (packed != null)
                {
                    best = packed;
                    low = scale;
                }
                else
                {
                    high = scale;
                }
            }
            return best ?? throw new InvalidOperationException($"Could not pack {areas.Count} meshes");
        }

        private static List<(Mesh, Rect)> TryShelfPack(List<KeyValuePair<Mesh, float>> sorted, float scale, float gap)
        {
            var result = new List<(Mesh, Rect)>(sorted.Count);
            float x = 0f;
            float y = 0f;
            float shelfHeight = 0f;
            foreach (KeyValuePair<Mesh, float> pair in sorted)
            {
                float side = Mathf.Sqrt(pair.Value) * scale;
                if (x + side > 1f)
                {
                    x = 0f;
                    y += shelfHeight + gap;
                    shelfHeight = 0f;
                }
                if (side > 1f || y + side > 1f)
                {
                    return null;
                }
                result.Add((pair.Key, new Rect(x, y, side, side)));
                x += side + gap;
                shelfHeight = Mathf.Max(shelfHeight, side);
            }
            return result;
        }

        private static void AddPlacement(ShipAoUv2Layout layout, Mesh mesh, Rect rect)
        {
            string path = AssetDatabase.GetAssetPath(mesh);
            if (!IsModel(path) && !path.EndsWith(MESH_ASSET_EXTENSION, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"{mesh.name} is neither in a model file nor a mesh asset ({path})");
            }

            ShipAoUv2Layout.Model model = layout.Find(path);
            if (model == null)
            {
                model = new ShipAoUv2Layout.Model { path = path };
                layout.models.Add(model);
            }
            if (model.Find(mesh.name) != null)
            {
                throw new InvalidOperationException($"{path} has two AO meshes named {mesh.name}; the layout keys meshes by name");
            }

            float packMargin = Mathf.Min(MAX_PACK_MARGIN, CHART_MARGIN_TEXELS / (rect.width * TEXTURE_SIZE));
            model.meshes.Add(new ShipAoUv2Layout.MeshPlacement { mesh = mesh.name, rect = rect, packMargin = packMargin });
        }

        private static bool IsModel(string path)
        {
            return AssetImporter.GetAtPath(path) is ModelImporter;
        }

        // Mesh assets have no import step, so their UV2 is written into the asset itself.
        private static int UnwrapMeshAssets(ShipAoUv2Layout layout)
        {
            int count = 0;
            foreach (ShipAoUv2Layout.Model model in layout.models.Where(model => !IsModel(model.path)))
            {
                foreach (Mesh mesh in AssetDatabase.LoadAllAssetsAtPath(model.path).OfType<Mesh>())
                {
                    ShipAoUv2Layout.MeshPlacement placement = model.Find(mesh.name);
                    if (placement == null)
                    {
                        continue;
                    }
                    ShipAoUv2Postprocessor.Unwrap(mesh, placement, model.path);
                    EditorUtility.SetDirty(mesh);
                    count++;
                }
            }
            AssetDatabase.SaveAssets();
            return count;
        }
    }
}
