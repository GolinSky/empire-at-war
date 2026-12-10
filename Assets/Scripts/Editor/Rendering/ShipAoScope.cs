using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Editor.Rendering
{
    /// <summary>
    /// The live unit materials whose AO is baked on UV2 (Ship Lit, AO map assigned, _OcclusionUV = 1) and the first
    /// prefab renderer that draws each (material, mesh, submesh). Wreck prefabs reuse the live meshes and are skipped.
    /// </summary>
    public sealed class ShipAoScope
    {
        public const string SHIP_LIT_SHADER = "EmpireAtWar/Ship Lit";
        public static readonly int OCCLUSION_MAP_ID = Shader.PropertyToID("_OcclusionMap");
        public static readonly int OCCLUSION_UV_ID = Shader.PropertyToID("_OcclusionUV");

        private const string MODEL_PREFABS_FOLDER = "Assets/Prefabs/Models";
        private const string WRECKS_FOLDER = "/Wrecks/";

        public readonly List<Instance> Instances = new List<Instance>();

        private ShipAoScope()
        {
        }

        public static ShipAoScope Find()
        {
            var scope = new ShipAoScope();
            var seen = new HashSet<(Material, Mesh, int)>();
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { MODEL_PREFABS_FOLDER }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.Contains(WRECKS_FOLDER))
                {
                    continue;
                }

                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                foreach (Renderer renderer in prefab.GetComponentsInChildren<Renderer>(true))
                {
                    Mesh mesh = GetMesh(renderer);
                    if (mesh == null)
                    {
                        continue;
                    }

                    Material[] materials = renderer.sharedMaterials;
                    for (int submesh = 0; submesh < materials.Length && submesh < mesh.subMeshCount; submesh++)
                    {
                        Material material = materials[submesh];
                        if (IsBakedOnUv2(material) && seen.Add((material, mesh, submesh)))
                        {
                            scope.Instances.Add(new Instance(material, mesh, submesh, renderer, prefab));
                        }
                    }
                }
            }
            return scope;
        }

        public static bool IsBakedOnUv2(Material material)
        {
            return material != null && material.shader.name == SHIP_LIT_SHADER &&
                   material.GetTexture(OCCLUSION_MAP_ID) != null && material.GetFloat(OCCLUSION_UV_ID) > 0.5f;
        }

        public static Mesh GetMesh(Renderer renderer)
        {
            if (renderer is SkinnedMeshRenderer skinned)
            {
                return skinned.sharedMesh;
            }
            // Prefab-asset lookup in an editor tool; runtime code binds explicitly.
            return renderer is MeshRenderer && renderer.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
        }

        public sealed class Instance
        {
            public readonly Material Material;
            public readonly Mesh Mesh;
            public readonly int Submesh;
            public readonly Renderer Renderer;
            public readonly GameObject Prefab;

            public Instance(Material material, Mesh mesh, int submesh, Renderer renderer, GameObject prefab)
            {
                Material = material;
                Mesh = mesh;
                Submesh = submesh;
                Renderer = renderer;
                Prefab = prefab;
            }
        }
    }
}
