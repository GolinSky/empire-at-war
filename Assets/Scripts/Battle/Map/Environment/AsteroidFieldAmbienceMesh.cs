using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using Random = System.Random;

namespace EmpireAtWar.Battle.Map
{
    /// <summary>
    /// Bakes the decorative cards of every asteroid field into one mesh: drifting pebbles and dust grains inside each
    /// volume, a faint dust haze, and tilted pebble rings around compact fields. <c>AsteroidFieldAmbience.shader</c>
    /// orbits, fades and shades the cards, so the whole layer is one draw call with no per-frame CPU work.
    /// </summary>
    public static class AsteroidFieldAmbienceMesh
    {
        // 64,000 vertices: stays inside 16-bit indices.
        public const int MAX_CARDS = 16000;

        // Kinds match AmbientCards.hlsl.
        private const float KIND_GRAIN = 0f;
        private const float KIND_HAZE = 1f;
        private const float KIND_PEBBLE = 2f;

        // Cards per square world unit of volume footprint. Generated volumes are small (radius ~70–110),
        // so this gives ~35–85 pebbles each.
        private const float PEBBLE_DENSITY = 1f / 140f;
        private const float GRAINS_PER_PEBBLE = 1.2f;
        private const int MAX_PEBBLES_PER_VOLUME = 120;
        private const float HAZE_MIN_RADIUS = 50f;
        private const int MAX_HAZE_CARDS = 220;
        // Linear drift speed of the swirl, world units per second.
        private const float MIN_DRIFT_SPEED = 1f;
        private const float MAX_DRIFT_SPEED = 4f;
        private const float MAX_SWARM_TILT = 15f;
        // Near the swarm centre the same drift speed would whirl; clamp the angular speed there.
        private const float MIN_ORBIT_RADIUS = 40f;
        // Tumble, radians per second: one slow turn per ~50–300 s.
        private const float PEBBLE_MIN_SPIN = 0.02f;
        private const float PEBBLE_MAX_SPIN = 0.12f;

        // Single-cluster fields (extent ~70–90) get a ring too; they are about half of all fields.
        private const float RING_MIN_EXTENT = 60f;
        private const float RING_MAX_EXTENT = 1100f;
        private const int MAX_RINGS = 32;
        private const float RING_CARDS_PER_UNIT = 0.4f;
        private const int MIN_RING_CARDS = 60;
        private const int MAX_RING_CARDS = 260;
        private const float RING_PEBBLE_SHARE = 0.55f;
        private const int RING_HAZE_CARDS = 8;
        private const float RING_SPEED = 4f;
        private const float MIN_RING_TILT = 8f;
        private const float MAX_RING_TILT = 20f;

        public static Mesh Create(IReadOnlyList<AsteroidField> fields, int seed)
        {
            var random = new Random(seed);
            var cards = new CardList();
            // Rings first: they are capped, so the swarms get exactly the card budget the rings leave.
            int rings = 0;
            foreach (AsteroidField field in fields)
            {
                if (rings < MAX_RINGS && TryGetRing(field, out Vector3 ringCenter, out float radius))
                {
                    rings++;
                    ringCenter.y = (field.Floor + field.Ceiling) * 0.5f;
                    AddRing(cards, random, ringCenter, radius);
                }
            }

            float pebbleScale = BudgetScale(fields, MAX_CARDS - MAX_HAZE_CARDS - cards.Count);
            int haze = 0;
            foreach (AsteroidField field in fields)
            {
                float midHeight = (field.Floor + field.Ceiling) * 0.5f;
                float halfHeight = (field.Ceiling - field.Floor) * 0.5f;
                foreach (FieldVolume volume in field.Volumes)
                {
                    var center = new Vector3(volume.Center.x, midHeight, volume.Center.z);
                    Vector3 axis = Quaternion.Euler(Range(random, -MAX_SWARM_TILT, MAX_SWARM_TILT), 0f,
                        Range(random, -MAX_SWARM_TILT, MAX_SWARM_TILT)) * Vector3.up;
                    // Round down: rounding up across ~160 volumes would overrun the budget and drop the haze.
                    int pebbles = Mathf.FloorToInt(PebbleCount(volume.Radius) * pebbleScale);
                    for (int i = 0; i < pebbles; i++)
                    {
                        AddSwarmCard(cards, random, center, axis, volume.Radius, halfHeight, KIND_PEBBLE,
                            Mathf.Lerp(4f, 14f, Mathf.Pow(Next(random), 2f)), Spin(random, PEBBLE_MIN_SPIN, PEBBLE_MAX_SPIN),
                            Gray(random, 190, 255, 215, 255));
                    }

                    int grains = Mathf.FloorToInt(pebbles * GRAINS_PER_PEBBLE);
                    for (int i = 0; i < grains; i++)
                    {
                        AddSwarmCard(cards, random, center, axis, volume.Radius, halfHeight, KIND_GRAIN,
                            Range(random, 1.5f, 3.5f), 0f, Gray(random, 255, 255, 120, 230));
                    }

                    if (volume.Radius >= HAZE_MIN_RADIUS && haze < MAX_HAZE_CARDS)
                    {
                        haze++;
                        cards.Add(center, Vector3.zero, axis, Spin(random, 0.004f, 0.012f),
                            volume.Radius * Range(random, 1.4f, 2.2f), KIND_HAZE, Angle(random), 0f,
                            Gray(random, 255, 255, 170, 255), Vector2.zero, Vector2.one);
                    }
                }
            }

            return cards.ToMesh();
        }

        // Scales swarm density down so the swarms fit the budget the rings and haze leave inside MAX_CARDS.
        private static float BudgetScale(IReadOnlyList<AsteroidField> fields, float swarmBudget)
        {
            float wanted = 0f;
            foreach (AsteroidField field in fields)
            foreach (FieldVolume volume in field.Volumes)
                wanted += PebbleCount(volume.Radius) * (1f + GRAINS_PER_PEBBLE);
            return wanted <= swarmBudget ? 1f : swarmBudget / wanted;
        }

        private static float PebbleCount(float radius) =>
            Mathf.Min(MAX_PEBBLES_PER_VOLUME, radius * radius * PEBBLE_DENSITY);

        private static bool TryGetRing(AsteroidField field, out Vector3 center, out float radius)
        {
            center = Vector3.zero;
            float weight = 0f;
            foreach (FieldVolume volume in field.Volumes)
            {
                float area = volume.Radius * volume.Radius;
                center += volume.Center * area;
                weight += area;
            }

            center /= weight;
            float extent = 0f;
            foreach (FieldVolume volume in field.Volumes)
                extent = Mathf.Max(extent, Vector3.Distance(volume.Center, center) + volume.Radius);
            radius = extent * 1.12f + 40f;
            return extent >= RING_MIN_EXTENT && extent <= RING_MAX_EXTENT;
        }

        private static void AddSwarmCard(CardList cards, Random random, Vector3 center, Vector3 axis, float radius,
            float halfHeight, float kind, float size, float spin, Color32 color)
        {
            // Uniform over the footprint disc, slightly past its edge, through the field's full height.
            float distance = radius * Mathf.Sqrt(Range(random, 0.04f, 1.1f));
            float angle = Angle(random);
            Vector3 offset = Quaternion.FromToRotation(Vector3.up, axis)
                * new Vector3(Mathf.Cos(angle) * distance, Range(random, -1f, 1f) * halfHeight * 1.1f,
                    Mathf.Sin(angle) * distance);
            float omega = Range(random, MIN_DRIFT_SPEED, MAX_DRIFT_SPEED) / Mathf.Max(distance, MIN_ORBIT_RADIUS);
            cards.Add(center, offset, axis, omega, size, kind, Angle(random), spin, color, Vector2.zero, Vector2.one);
        }

        private static void AddRing(CardList cards, Random random, Vector3 center, float radius)
        {
            Vector3 axis = Quaternion.AngleAxis(Angle(random) * Mathf.Rad2Deg, Vector3.up)
                * Quaternion.Euler(Range(random, MIN_RING_TILT, MAX_RING_TILT), 0f, 0f) * Vector3.up;
            Quaternion plane = Quaternion.FromToRotation(Vector3.up, axis);
            float omega = RING_SPEED / radius * (Next(random) < 0.5f ? -1f : 1f);
            int count = Mathf.Clamp(Mathf.RoundToInt(radius * RING_CARDS_PER_UNIT), MIN_RING_CARDS, MAX_RING_CARDS);
            for (int i = 0; i < count; i++)
            {
                float angle = Angle(random);
                float distance = radius * Range(random, 0.94f, 1.06f);
                Vector3 offset = plane * new Vector3(Mathf.Cos(angle) * distance,
                    Range(random, -1f, 1f) * radius * 0.015f, Mathf.Sin(angle) * distance);
                bool pebble = Next(random) < RING_PEBBLE_SHARE;
                cards.Add(center, offset, axis, omega,
                    pebble ? Mathf.Lerp(4f, 12f, Mathf.Pow(Next(random), 2f)) : Range(random, 1.5f, 3f),
                    pebble ? KIND_PEBBLE : KIND_GRAIN, Angle(random), pebble ? Spin(random, PEBBLE_MIN_SPIN, PEBBLE_MAX_SPIN) : 0f,
                    pebble ? Gray(random, 190, 255, 215, 255) : Gray(random, 255, 255, 120, 230),
                    Vector2.zero, Vector2.one);
            }

            // A faint dust band along the ring.
            for (int i = 0; i < RING_HAZE_CARDS; i++)
            {
                float angle = (i + Next(random) * 0.5f) / RING_HAZE_CARDS * Mathf.PI * 2f;
                Vector3 offset = plane * new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                cards.Add(center, offset, axis, omega, radius * Range(random, 0.3f, 0.45f), KIND_HAZE, Angle(random),
                    0f, Gray(random, 255, 255, 90, 150), Vector2.zero, Vector2.one);
            }
        }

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

        private sealed class CardList
        {
            private readonly List<CardVertex> _vertices = new List<CardVertex>();
            private Vector3 _min = Vector3.positiveInfinity;
            private Vector3 _max = Vector3.negativeInfinity;

            public int Count => _vertices.Count / 4;

            public void Add(Vector3 center, Vector3 offset, Vector3 axis, float omega, float size, float kind,
                float rotation, float spin, Color32 color, Vector2 uvMin, Vector2 uvMax)
            {
                if (_vertices.Count / 4 >= MAX_CARDS)
                {
                    return;
                }

                var data = new Vector4(size, kind, rotation, spin);
                var orbit = new Vector4(offset.x, offset.y, offset.z, omega);
                _vertices.Add(new CardVertex(center, color, new Vector2(uvMin.x, uvMin.y), data, orbit, axis));
                _vertices.Add(new CardVertex(center, color, new Vector2(uvMax.x, uvMin.y), data, orbit, axis));
                _vertices.Add(new CardVertex(center, color, new Vector2(uvMax.x, uvMax.y), data, orbit, axis));
                _vertices.Add(new CardVertex(center, color, new Vector2(uvMin.x, uvMax.y), data, orbit, axis));
                // The orbit sweeps a sphere of the offset's length; the card reaches its diagonal beyond it.
                float reach = offset.magnitude + size * 1.5f;
                _min = Vector3.Min(_min, center - Vector3.one * reach);
                _max = Vector3.Max(_max, center + Vector3.one * reach);
            }

            public Mesh ToMesh()
            {
                var mesh = new Mesh { name = "AsteroidFieldAmbience" };
                int vertexCount = _vertices.Count;
                if (vertexCount == 0)
                {
                    return mesh;
                }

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

                mesh.SetVertexBufferParams(vertexCount,
                    new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                    new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
                    new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float16, 2),
                    new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float16, 4),
                    new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.Float32, 4),
                    new VertexAttributeDescriptor(VertexAttribute.TexCoord3, VertexAttributeFormat.Float16, 4));
                mesh.SetVertexBufferData(_vertices, 0, 0, vertexCount);
                mesh.SetIndexBufferParams(indices.Length, IndexFormat.UInt16);
                mesh.SetIndexBufferData(indices, 0, 0, indices.Length);
                var bounds = new Bounds();
                bounds.SetMinMax(_min, _max);
                mesh.subMeshCount = 1;
                mesh.SetSubMesh(0, new SubMeshDescriptor(0, indices.Length) { bounds = bounds, vertexCount = vertexCount },
                    MeshUpdateFlags.DontRecalculateBounds);
                mesh.bounds = bounds;
                mesh.UploadMeshData(true);
                return mesh;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private readonly struct CardVertex
        {
            private readonly Vector3 _center;
            private readonly Color32 _color;
            private readonly ushort _u, _v;
            private readonly ushort _size, _kind, _rotation, _spin;
            private readonly Vector4 _orbit;
            private readonly ushort _axisX, _axisY, _axisZ, _axisW;

            public CardVertex(Vector3 center, Color32 color, Vector2 uv, Vector4 data, Vector4 orbit, Vector3 axis)
            {
                _center = center;
                _color = color;
                _u = Mathf.FloatToHalf(uv.x);
                _v = Mathf.FloatToHalf(uv.y);
                _size = Mathf.FloatToHalf(data.x);
                _kind = Mathf.FloatToHalf(data.y);
                _rotation = Mathf.FloatToHalf(data.z);
                _spin = Mathf.FloatToHalf(data.w);
                _orbit = orbit;
                _axisX = Mathf.FloatToHalf(axis.x);
                _axisY = Mathf.FloatToHalf(axis.y);
                _axisZ = Mathf.FloatToHalf(axis.z);
                _axisW = 0;
            }
        }
    }
}
