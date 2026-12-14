using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Random = System.Random;

namespace EmpireAtWar.Editor.Rendering
{
    /// <summary>
    /// Rebuilds the baked card mesh of the map dust field in place (asset GUID kept). Cards hold only normalized
    /// seeds; <c>MapSpaceDust.shader</c> places, fades and animates them, so the field stays one draw call.
    /// </summary>
    public static class MapSpaceDustMeshBuilder
    {
        private const string MESH_PATH = "Assets/Art/Models/Vfx/MapSpaceDust.asset";
        private const int SEED = 20261205;

        // Kinds match AmbientCards.hlsl.
        private const float KIND_SPECK = 0f;
        private const float KIND_FOG = 1f;
        private const float KIND_PEBBLE = 2f;
        private const float KIND_JUNK = 3f;
        private const float KIND_DEEP = 4f;

        // About 28% are hidden per map tile by the shader, so ~130 show at once.
        private const int FOG_CARDS = 180;
        private const float POCKET_SHARE = 0.35f;
        // Fog alpha scale: more, fainter cards → smoother haze with the same overall density.
        private const float FOG_ALPHA_SCALE = 0.78f;
        private const int DEEP_MOTES = 1400;
        private const int PEBBLES = 700;
        private const int JUNK_FLAKES = 220;
        private const int SPECKS = 6500;

        // Normalized altitude below 0 places a card under the battle altitude range (parallax depth layer).
        private const float DEEP_MIN_HEIGHT = -0.85f;
        private const float DEEP_MAX_HEIGHT = -0.1f;
        private const float SOLID_MIN_HEIGHT = -0.6f;

        private static readonly Vector2 SPECK_UV_MIN = new Vector2(0.13f, 0.13f);
        private static readonly Vector2 SPECK_UV_MAX = new Vector2(0.88f, 0.88f);

        [MenuItem("Empire At War/Rendering/Rebuild Map Space Dust Mesh")]
        public static void Rebuild()
        {
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(MESH_PATH);
            var cards = new CardWriter();
            var random = new Random(SEED);

            // Draw order inside the single draw: fog, deep layer, solids, then specks on top.
            for (int i = 0; i < FOG_CARDS; i++)
            {
                bool pocket = Next(random) < POCKET_SHARE;
                // 600 max: MapSpaceDust.BILLBOARD_MARGIN must cover the card diagonal. The shader only shrinks it.
                float size = pocket ? Range(random, 380f, 600f) : Range(random, 140f, 300f);
                byte alpha = (byte)(Range(random, 186f, 232f) * FOG_ALPHA_SCALE);
                // Continuous pocket weight: tints blend between thin wisps and dense pockets.
                float pocketWeight = pocket ? Range(random, 0.6f, 1f) : Range(random, 0f, 0.4f);
                // Full UVs: the shader draws a procedural wisp per card instead of the shared texture shape.
                cards.Add(Seed(random, 0f, 1f), size, KIND_FOG, Angle(random), pocketWeight,
                    new Color32(255, 255, 255, alpha), Vector2.zero, Vector2.one);
            }

            for (int i = 0; i < DEEP_MOTES; i++)
            {
                cards.Add(Seed(random, DEEP_MIN_HEIGHT, DEEP_MAX_HEIGHT), Range(random, 6f, 12f), KIND_DEEP,
                    Angle(random), 0f, Gray(random, 255, 255, 120, 220), SPECK_UV_MIN, SPECK_UV_MAX);
            }

            for (int i = 0; i < PEBBLES; i++)
            {
                // Mostly small rocks, a few larger chunks.
                float size = Mathf.Lerp(4f, 14f, Mathf.Pow(Next(random), 2.2f));
                cards.Add(Seed(random, SOLID_MIN_HEIGHT, 1f), size, KIND_PEBBLE, Angle(random), Spin(random, 0.02f, 0.12f),
                    Gray(random, 200, 255, 215, 255), Vector2.zero, Vector2.one);
            }

            for (int i = 0; i < JUNK_FLAKES; i++)
            {
                cards.Add(Seed(random, SOLID_MIN_HEIGHT, 1f), Range(random, 3f, 12f), KIND_JUNK, Angle(random),
                    // One slow turn per 100–400 s: junk drifts, it does not spin.
                    Spin(random, 0.015f, 0.06f), Gray(random, 190, 255, 200, 255), Vector2.zero, Vector2.one);
            }

            for (int i = 0; i < SPECKS; i++)
            {
                cards.Add(Seed(random, 0f, 1f), Range(random, 1.5f, 4.5f), KIND_SPECK, Angle(random), 0f,
                    Gray(random, 255, 255, 140, 255), SPECK_UV_MIN, SPECK_UV_MAX);
            }

            cards.WriteTo(mesh);
            EditorUtility.SetDirty(mesh);
            AssetDatabase.SaveAssets();
            Debug.Log($"[MapSpaceDust] Rebuilt {mesh.vertexCount / 4} cards ({mesh.vertexCount} vertices).");
        }

        private static Vector3 Seed(Random random, float minHeight, float maxHeight) =>
            new Vector3(Next(random), Range(random, minHeight, maxHeight), Next(random));

        private static float Angle(Random random) => Next(random) * Mathf.PI * 2f;

        private static float Spin(Random random, float min, float max) =>
            Range(random, min, max) * (Next(random) < 0.5f ? -1f : 1f);

        private static Color32 Gray(Random random, byte minShade, byte maxShade, byte minAlpha, byte maxAlpha)
        {
            byte shade = (byte)Range(random, minShade, maxShade);
            return new Color32(shade, shade, shade, (byte)Range(random, minAlpha, maxAlpha));
        }

        private static float Range(Random random, float min, float max) => Mathf.Lerp(min, max, Next(random));

        private static float Next(Random random) => (float)random.NextDouble();

        private sealed class CardWriter
        {
            private readonly List<CardVertex> _vertices = new List<CardVertex>();

            public void Add(Vector3 seed, float size, float kind, float rotation, float extra, Color32 color,
                Vector2 uvMin, Vector2 uvMax)
            {
                _vertices.Add(new CardVertex(seed, color, uvMin.x, uvMin.y, size, kind, rotation, extra));
                _vertices.Add(new CardVertex(seed, color, uvMax.x, uvMin.y, size, kind, rotation, extra));
                _vertices.Add(new CardVertex(seed, color, uvMax.x, uvMax.y, size, kind, rotation, extra));
                _vertices.Add(new CardVertex(seed, color, uvMin.x, uvMax.y, size, kind, rotation, extra));
            }

            public void WriteTo(Mesh mesh)
            {
                int vertexCount = _vertices.Count;
                var indices = new ushort[vertexCount / 4 * 6];
                for (int quad = 0, index = 0; index < indices.Length; quad += 4)
                {
                    indices[index++] = (ushort)quad;
                    indices[index++] = (ushort)(quad + 1);
                    indices[index++] = (ushort)(quad + 2);
                    indices[index++] = (ushort)quad;
                    indices[index++] = (ushort)(quad + 2);
                    indices[index++] = (ushort)(quad + 3);
                }

                mesh.Clear();
                mesh.name = "MapSpaceDust";
                // 28-byte vertices: half-precision UVs are enough for normalized corners and card data.
                mesh.SetVertexBufferParams(vertexCount,
                    new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                    new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
                    new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float16, 2),
                    new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float16, 4));
                mesh.SetVertexBufferData(_vertices, 0, 0, vertexCount);
                mesh.SetIndexBufferParams(indices.Length, IndexFormat.UInt16);
                mesh.SetIndexBufferData(indices, 0, 0, indices.Length);
                mesh.subMeshCount = 1;
                // Seeds are normalized; the renderer's bounds come from MapSpaceDust.Configure.
                var bounds = new Bounds(new Vector3(0.5f, 0.5f, 0.5f), Vector3.one * 2f);
                mesh.SetSubMesh(0, new SubMeshDescriptor(0, indices.Length) { bounds = bounds, vertexCount = vertexCount },
                    MeshUpdateFlags.DontRecalculateBounds);
                mesh.bounds = bounds;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private readonly struct CardVertex
        {
            private readonly Vector3 _seed;
            private readonly Color32 _color;
            private readonly ushort _u, _v;
            private readonly ushort _size, _kind, _rotation, _extra;

            public CardVertex(Vector3 seed, Color32 color, float u, float v, float size, float kind, float rotation,
                float extra)
            {
                _seed = seed;
                _color = color;
                _u = Mathf.FloatToHalf(u);
                _v = Mathf.FloatToHalf(v);
                _size = Mathf.FloatToHalf(size);
                _kind = Mathf.FloatToHalf(kind);
                _rotation = Mathf.FloatToHalf(rotation);
                _extra = Mathf.FloatToHalf(extra);
            }
        }
    }
}
