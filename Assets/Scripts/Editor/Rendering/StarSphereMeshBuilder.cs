using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Random = System.Random;

namespace EmpireAtWar.Editor.Rendering
{
    /// <summary>
    /// Bakes the background stars into one static mesh on a full sphere and puts it in <c>SkirmishVfx.prefab</c>
    /// in place of the particle emitters. <c>NebulaStars.shader</c> centers the sphere on the camera and billboards
    /// each star, so the sky is complete from any angle (cinema shots included) with no per-frame CPU work.
    /// </summary>
    public static class StarSphereMeshBuilder
    {
        public const string PREFAB_PATH = "Assets/Prefabs/Vfx/Nebula/SkirmishVfx.prefab";
        public const string MESH_PATH = "Assets/Art/Models/Vfx/StarSphere.asset";
        public const string STARS_OBJECT = "StarVfx";
        private const string BRIGHT_STARS_OBJECT = "BrightStars";
        private const string MATERIAL_PATH = "Assets/Art/Materials/Vfx/Nebula/StarMaterial.mat";
        private const int SEED = 7201;

        // The old slab held ~2,800 stars per steradian straight below the camera; ~2,400/sr here, over the whole sphere.
        private const int FINE_STARS = 30000;
        private const int BRIGHT_STARS = 300;
        // Radii in world units at the shader's sky distance (old particle diameters 160–500 and 900–2000, halved).
        private const float FINE_MIN_RADIUS = 80f;
        private const float FINE_MAX_RADIUS = 250f;
        private const float BRIGHT_MIN_RADIUS = 450f;
        private const float BRIGHT_MAX_RADIUS = 1000f;
        // The sphere follows the camera, so its bounds must never leave the frustum.
        private const float CULL_EXTENT = 1e7f;

        private static readonly Color BLUE_STAR = new Color(0.65f, 0.78f, 1f);
        private static readonly Color WARM_STAR = new Color(1f, 0.94f, 0.84f);

        [MenuItem("Empire At War/Rendering/Rebuild Star Sphere")]
        public static void Rebuild()
        {
            Mesh mesh = BuildMesh();
            Wire(mesh);
            Debug.Log($"[StarSphere] Baked {mesh.vertexCount / 4} stars ({mesh.vertexCount} vertices).");
        }

        private static Mesh BuildMesh()
        {
            var random = new Random(SEED);
            var vertices = new List<StarVertex>((FINE_STARS + BRIGHT_STARS) * 4);
            for (int i = 0; i < FINE_STARS; i++)
                AddStar(vertices, random, FINE_MIN_RADIUS, FINE_MAX_RADIUS);
            for (int i = 0; i < BRIGHT_STARS; i++)
                AddStar(vertices, random, BRIGHT_MIN_RADIUS, BRIGHT_MAX_RADIUS);

            var indices = new int[vertices.Count / 4 * 6];
            for (int quad = 0, index = 0; index < indices.Length; quad += 4)
            {
                indices[index++] = quad;
                indices[index++] = quad + 1;
                indices[index++] = quad + 2;
                indices[index++] = quad;
                indices[index++] = quad + 2;
                indices[index++] = quad + 3;
            }

            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(MESH_PATH);
            if (mesh == null)
            {
                mesh = new Mesh();
                AssetDatabase.CreateAsset(mesh, MESH_PATH);
            }

            mesh.Clear();
            mesh.name = "StarSphere";
            mesh.SetVertexBufferParams(vertices.Count,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float16, 2),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float16, 2));
            mesh.SetVertexBufferData(vertices, 0, 0, vertices.Count);
            mesh.SetIndexBufferParams(indices.Length, IndexFormat.UInt32);
            mesh.SetIndexBufferData(indices, 0, 0, indices.Length);
            var bounds = new Bounds(Vector3.zero, Vector3.one * CULL_EXTENT);
            mesh.subMeshCount = 1;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, indices.Length) { bounds = bounds, vertexCount = vertices.Count },
                MeshUpdateFlags.DontRecalculateBounds);
            mesh.bounds = bounds;
            EditorUtility.SetDirty(mesh);
            AssetDatabase.SaveAssets();
            return mesh;
        }

        private static void AddStar(List<StarVertex> vertices, Random random, float minRadius, float maxRadius)
        {
            // Uniform direction on the sphere.
            float z = Range(random, -1f, 1f);
            float angle = Range(random, 0f, Mathf.PI * 2f);
            float ring = Mathf.Sqrt(1f - z * z);
            var direction = new Vector3(ring * Mathf.Cos(angle), z, ring * Mathf.Sin(angle));
            Color32 color = Color.Lerp(BLUE_STAR, WARM_STAR, Range(random, 0f, 1f));
            float radius = Range(random, minRadius, maxRadius);
            vertices.Add(new StarVertex(direction, color, 0f, 0f, radius));
            vertices.Add(new StarVertex(direction, color, 1f, 0f, radius));
            vertices.Add(new StarVertex(direction, color, 1f, 1f, radius));
            vertices.Add(new StarVertex(direction, color, 0f, 1f, radius));
        }

        private static void Wire(Mesh mesh)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(PREFAB_PATH);
            try
            {
                // Replace the old particle emitters (flat slab below the map) with the baked sphere.
                foreach (string name in new[] { STARS_OBJECT, BRIGHT_STARS_OBJECT })
                {
                    Transform old = root.transform.Find(name);
                    if (old != null)
                        Object.DestroyImmediate(old.gameObject);
                }

                var stars = new GameObject(STARS_OBJECT) { layer = 11 };
                stars.transform.SetParent(root.transform, false);
                stars.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = stars.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(MATERIAL_PATH);
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                renderer.allowOcclusionWhenDynamic = false;
                PrefabUtility.SaveAsPrefabAsset(root, PREFAB_PATH);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static float Range(Random random, float min, float max) =>
            Mathf.Lerp(min, max, (float)random.NextDouble());

        [StructLayout(LayoutKind.Sequential)]
        private readonly struct StarVertex
        {
            private readonly Vector3 _direction;
            private readonly Color32 _color;
            private readonly ushort _u, _v;
            private readonly ushort _radius, _unused;

            public StarVertex(Vector3 direction, Color32 color, float u, float v, float radius)
            {
                _direction = direction;
                _color = color;
                _u = Mathf.FloatToHalf(u);
                _v = Mathf.FloatToHalf(v);
                _radius = Mathf.FloatToHalf(radius);
                _unused = 0;
            }
        }
    }
}
