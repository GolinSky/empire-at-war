using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace EmpireAtWar.Editor.Rendering
{
    /// <summary>
    /// Bakes ambient occlusion on UV2 for every material in <see cref="ShipAoScope"/> and overwrites its AO texture
    /// (same path and GUID). Occluders are the unit's Ship Lit renderers, rebuilt as one world-space collider in a
    /// preview scene; rays hit back faces because imported hulls are open, single-sided shells.
    /// Run <see cref="ShipAoUv2LayoutBuilder.Build"/> first so the meshes carry UV2.
    /// </summary>
    public static class ShipAoBaker
    {
        private const int RAY_COUNT = 64;
        private const float RAY_LENGTH_SHARE = 0.08f;    // of the unit's bounds diagonal
        private const float RAY_START_SHARE = 0.0002f;   // offset off the surface, of the bounds diagonal
        private const int RAYS_PER_BATCH = 1 << 20;
        private const int DILATE_PASSES = 16;
        private const int UV2_CHANNEL = 1;

        /// <param name="materialNameFilter">Bakes only materials whose name contains this text; null bakes all.</param>
        public static string Bake(string materialNameFilter = null)
        {
            List<ShipAoScope.Instance> instances = ShipAoScope.Find().Instances
                .Where(instance => materialNameFilter == null || instance.Material.name.Contains(materialNameFilter))
                .ToList();
            var targets = new Dictionary<Material, ShipAoTexels>();
            Vector3[] rayDirections = CosineHemisphere(RAY_COUNT);
            var commands = new NativeArray<RaycastCommand>(RAYS_PER_BATCH, Allocator.Persistent);
            var hits = new NativeArray<RaycastHit>(RAYS_PER_BATCH, Allocator.Persistent);
            try
            {
                foreach (IGrouping<(GameObject, GameObject), ShipAoScope.Instance> context in
                         instances.GroupBy(instance => (instance.Prefab, InactiveBranch(instance.Renderer))))
                {
                    Scene scene = EditorSceneManager.NewPreviewScene();
                    try
                    {
                        float size = BuildOccluders(context.Key.Item1, context.Key.Item2, scene);
                        var rays = new ShipAoRays(scene.GetPhysicsScene(), rayDirections, size * RAY_LENGTH_SHARE,
                            size * RAY_START_SHARE, commands, hits);
                        foreach (ShipAoScope.Instance instance in context)
                        {
                            if (!targets.TryGetValue(instance.Material, out ShipAoTexels texels))
                            {
                                texels = new ShipAoTexels(ShipAoUv2LayoutBuilder.TEXTURE_SIZE);
                                targets.Add(instance.Material, texels);
                            }
                            BakeInstance(instance, rays, texels);
                        }
                    }
                    finally
                    {
                        EditorSceneManager.ClosePreviewScene(scene);
                    }
                }
            }
            finally
            {
                commands.Dispose();
                hits.Dispose();
            }

            foreach ((Material material, ShipAoTexels texels) in targets)
            {
                string path = AssetDatabase.GetAssetPath(material.GetTexture(ShipAoScope.OCCLUSION_MAP_ID));
                File.WriteAllBytes(path, texels.EncodePng(DILATE_PASSES));
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }
            return $"{targets.Count} AO maps baked from {instances.Count} mesh instances";
        }

        // A renderer under a deactivated branch (another station level) is occluded by that branch, not the others.
        private static GameObject InactiveBranch(Renderer renderer)
        {
            GameObject branch = null;
            for (Transform current = renderer.transform; current != null; current = current.parent)
            {
                if (!current.gameObject.activeSelf)
                {
                    branch = current.gameObject;
                }
            }
            return branch;
        }

        private static float BuildOccluders(GameObject prefab, GameObject branch, Scene scene)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            var bounds = new Bounds();
            bool hasBounds = false;
            foreach (Renderer renderer in prefab.GetComponentsInChildren<Renderer>(true))
            {
                GameObject rendererBranch = InactiveBranch(renderer);
                Mesh mesh = ShipAoScope.GetMesh(renderer);
                if (mesh == null || !renderer.enabled || (rendererBranch != null && rendererBranch != branch))
                {
                    continue;
                }

                Matrix4x4 toWorld = renderer.transform.localToWorldMatrix;
                Vector3[] meshVertices = mesh.vertices;
                Material[] materials = renderer.sharedMaterials;
                int start = vertices.Count;
                bool used = false;
                for (int submesh = 0; submesh < materials.Length && submesh < mesh.subMeshCount; submesh++)
                {
                    if (materials[submesh] == null || materials[submesh].shader.name != ShipAoScope.SHIP_LIT_SHADER)
                    {
                        continue;
                    }
                    used = true;
                    foreach (int index in mesh.GetTriangles(submesh))
                    {
                        triangles.Add(start + index);
                    }
                }
                if (!used)
                {
                    continue;
                }
                foreach (Vector3 vertex in meshVertices)
                {
                    Vector3 world = toWorld.MultiplyPoint3x4(vertex);
                    vertices.Add(world);
                    if (hasBounds)
                    {
                        bounds.Encapsulate(world);
                    }
                    else
                    {
                        bounds = new Bounds(world, Vector3.zero);
                        hasBounds = true;
                    }
                }
            }

            var occluder = new Mesh { indexFormat = IndexFormat.UInt32 };
            occluder.SetVertices(vertices);
            occluder.SetTriangles(triangles, 0);
            var collider = new GameObject("AoOccluder").AddComponent<MeshCollider>();
            SceneManager.MoveGameObjectToScene(collider.gameObject, scene);
            collider.sharedMesh = occluder;
            return bounds.size.magnitude;
        }

        private static void BakeInstance(ShipAoScope.Instance instance, ShipAoRays rays, ShipAoTexels texels)
        {
            Mesh mesh = instance.Mesh;
            var uv2 = new List<Vector2>();
            mesh.GetUVs(UV2_CHANNEL, uv2);
            if (uv2.Count != mesh.vertexCount)
            {
                throw new InvalidOperationException($"{mesh.name} has no UV2; run ShipAoUv2LayoutBuilder.Build first");
            }

            Matrix4x4 toWorld = instance.Renderer.transform.localToWorldMatrix;
            Matrix4x4 normalToWorld = toWorld.inverse.transpose;
            Vector3[] vertices = mesh.vertices;
            Vector3[] normals = mesh.normals;
            int[] triangles = mesh.GetTriangles(instance.Submesh);
            rays.Begin(texels);
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int a = triangles[i];
                int b = triangles[i + 1];
                int c = triangles[i + 2];
                texels.Rasterize(uv2[a], uv2[b], uv2[c], (texel, weights) =>
                {
                    Vector3 position = vertices[a] * weights.x + vertices[b] * weights.y + vertices[c] * weights.z;
                    Vector3 normal = normals[a] * weights.x + normals[b] * weights.y + normals[c] * weights.z;
                    rays.Add(texel, toWorld.MultiplyPoint3x4(position), normalToWorld.MultiplyVector(normal).normalized);
                });
            }
            rays.Flush();
        }

        // Hammersley points mapped to a cosine-weighted hemisphere around +Z.
        private static Vector3[] CosineHemisphere(int count)
        {
            var directions = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                uint bits = (uint)i;
                bits = (bits << 16) | (bits >> 16);
                bits = ((bits & 0x55555555u) << 1) | ((bits & 0xAAAAAAAAu) >> 1);
                bits = ((bits & 0x33333333u) << 2) | ((bits & 0xCCCCCCCCu) >> 2);
                bits = ((bits & 0x0F0F0F0Fu) << 4) | ((bits & 0xF0F0F0F0u) >> 4);
                bits = ((bits & 0x00FF00FFu) << 8) | ((bits & 0xFF00FF00u) >> 8);
                float u = (i + 0.5f) / count;
                float v = bits * 2.3283064365386963e-10f;
                float radius = Mathf.Sqrt(u);
                float angle = 2f * Mathf.PI * v;
                directions[i] = new Vector3(radius * Mathf.Cos(angle), radius * Mathf.Sin(angle), Mathf.Sqrt(1f - u));
            }
            return directions;
        }
    }
}
