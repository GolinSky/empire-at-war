using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Editor.Rendering
{
    /// <summary>
    /// Bakes the tiling 3D noise of the volumetric map dust (<c>MapDustVolume.shader</c>). One tile spans the slab
    /// height vertically, so the texture is flat: 128 × 32 × 128.
    /// R: billows (Perlin-Worley: soft rounded banks). G: filaments (ridged Perlin: thin dust strands).
    /// </summary>
    public static class MapDustVolumeTextureBuilder
    {
        private const string TEXTURE_PATH = "Assets/Art/Textures/Vfx/MapDustVolume.asset";
        private const int SIZE_XZ = 128;
        private const int SIZE_Y = 32;
        // Lattice cells across one tile at the base octave (x, y, z).
        private const int BASE_CELLS_XZ = 4;
        private const int BASE_CELLS_Y = 2;
        private const int SEED = 20261214;

        [MenuItem("Empire At War/Rendering/Rebuild Map Dust Volume Texture")]
        public static void Rebuild()
        {
            int voxels = SIZE_XZ * SIZE_Y * SIZE_XZ;
            var billows = new float[voxels];
            var filaments = new float[voxels];
            Parallel.For(0, SIZE_XZ, z =>
            {
                for (int y = 0; y < SIZE_Y; y++)
                for (int x = 0; x < SIZE_XZ; x++)
                {
                    var p = new Vector3((x + 0.5f) / SIZE_XZ, (y + 0.5f) / SIZE_Y, (z + 0.5f) / SIZE_XZ);
                    int index = (z * SIZE_Y + y) * SIZE_XZ + x;
                    billows[index] = Billow(p);
                    filaments[index] = Filament(p);
                }
            });

            // Raw noise bunches in a narrow band; stretch each channel to the full range so the shader's
            // thresholds carve real gaps.
            Normalize(billows);
            Normalize(filaments);
            var data = new byte[voxels * 2];
            for (int i = 0; i < voxels; i++)
            {
                data[i * 2] = ToByte(billows[i]);
                data[i * 2 + 1] = ToByte(filaments[i]);
            }

            var texture = AssetDatabase.LoadAssetAtPath<Texture3D>(TEXTURE_PATH);
            if (texture == null)
            {
                texture = new Texture3D(SIZE_XZ, SIZE_Y, SIZE_XZ, TextureFormat.RG16, false)
                {
                    wrapMode = TextureWrapMode.Repeat,
                    filterMode = FilterMode.Bilinear,
                };
                texture.SetPixelData(data, 0);
                texture.Apply(false, false);
                AssetDatabase.CreateAsset(texture, TEXTURE_PATH);
            }
            else
            {
                texture.SetPixelData(data, 0);
                texture.Apply(false, false);
                EditorUtility.SetDirty(texture);
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[MapDustVolume] Baked {SIZE_XZ}x{SIZE_Y}x{SIZE_XZ} noise to {TEXTURE_PATH}.");
        }

        // Perlin FBM eroded by inverted Worley: cauliflower banks with soft gaps.
        private static float Billow(Vector3 p)
        {
            float perlin = Fbm(p, 4, 0) * 0.5f + 0.5f;
            float worley = 0f, amplitude = 0.625f;
            for (int octave = 0; octave < 3; octave++)
            {
                worley += (1f - Worley(p, 1 << octave, octave + 11)) * amplitude;
                amplitude *= 0.5f;
            }

            worley /= 0.625f + 0.3125f + 0.15625f;
            return Mathf.Clamp01(Remap(perlin, worley - 1f, 1f, 0f, 1f));
        }

        // Ridged Perlin: bright thin ridges where the noise crosses zero → strands, not blobs.
        private static float Filament(Vector3 p)
        {
            float sum = 0f, amplitude = 0.6f, weight = 1f, total = 0f;
            for (int octave = 0; octave < 4; octave++)
            {
                float ridge = 1f - Mathf.Abs(Perlin(p, 1 << octave, octave + 31));
                ridge *= ridge;
                sum += ridge * amplitude * weight;
                total += amplitude;
                weight = Mathf.Clamp01(ridge * 1.6f);
                amplitude *= 0.5f;
            }

            return Mathf.Clamp01(sum / total);
        }

        private static float Fbm(Vector3 p, int octaves, int seed)
        {
            float sum = 0f, amplitude = 0.5f, total = 0f;
            for (int octave = 0; octave < octaves; octave++)
            {
                sum += Perlin(p, 1 << octave, seed + octave) * amplitude;
                total += amplitude;
                amplitude *= 0.5f;
            }

            return sum / total;
        }

        // Tiling gradient noise in [-1, 1]; period = lattice cells per tile on each axis.
        private static float Perlin(Vector3 p, int frequency, int seed)
        {
            int cellsXZ = BASE_CELLS_XZ * frequency, cellsY = BASE_CELLS_Y * frequency;
            float fx = p.x * cellsXZ, fy = p.y * cellsY, fz = p.z * cellsXZ;
            int x0 = Mathf.FloorToInt(fx), y0 = Mathf.FloorToInt(fy), z0 = Mathf.FloorToInt(fz);
            float tx = fx - x0, ty = fy - y0, tz = fz - z0;
            float result = 0f;
            for (int corner = 0; corner < 8; corner++)
            {
                int dx = corner & 1, dy = (corner >> 1) & 1, dz = corner >> 2;
                Vector3 gradient = Gradient(Wrap(x0 + dx, cellsXZ), Wrap(y0 + dy, cellsY), Wrap(z0 + dz, cellsXZ), seed);
                float dot = gradient.x * (tx - dx) + gradient.y * (ty - dy) + gradient.z * (tz - dz);
                result += dot * Fade(dx == 1 ? tx : 1f - tx) * Fade(dy == 1 ? ty : 1f - ty) * Fade(dz == 1 ? tz : 1f - tz);
            }

            return Mathf.Clamp(result * 1.15f, -1f, 1f);
        }

        // Tiling cellular noise: distance to the nearest feature point (one per cell), 0 at a point, ~1 between.
        private static float Worley(Vector3 p, int frequency, int seed)
        {
            int cellsXZ = BASE_CELLS_XZ * 2 * frequency, cellsY = BASE_CELLS_Y * 2 * frequency;
            var scaled = new Vector3(p.x * cellsXZ, p.y * cellsY, p.z * cellsXZ);
            int cx = Mathf.FloorToInt(scaled.x), cy = Mathf.FloorToInt(scaled.y), cz = Mathf.FloorToInt(scaled.z);
            float nearest = float.MaxValue;
            for (int dz = -1; dz <= 1; dz++)
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int x = cx + dx, y = cy + dy, z = cz + dz;
                Vector3 point = new Vector3(x, y, z) + Jitter(Wrap(x, cellsXZ), Wrap(y, cellsY), Wrap(z, cellsXZ), seed);
                nearest = Mathf.Min(nearest, (point - scaled).sqrMagnitude);
            }

            return Mathf.Clamp01(Mathf.Sqrt(nearest));
        }

        private static Vector3 Gradient(int x, int y, int z, int seed) =>
            (Jitter(x, y, z, seed) * 2f - Vector3.one).normalized;

        private static Vector3 Jitter(int x, int y, int z, int seed) =>
            new Vector3(Hash(x, y, z, seed), Hash(x, y, z, seed + 101), Hash(x, y, z, seed + 211));

        private static float Hash(int x, int y, int z, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 73856093 ^ y * 19349663 ^ z * 83492791 ^ (seed + SEED) * 2654435761);
                h ^= h >> 13;
                h *= 0x5bd1e995;
                h ^= h >> 15;
                return (h & 0xFFFFFF) / (float)0x1000000;
            }
        }

        // Maps the 1st..99th percentile to 0..1.
        private static void Normalize(float[] values)
        {
            var sorted = (float[])values.Clone();
            System.Array.Sort(sorted);
            float low = sorted[sorted.Length / 100], high = sorted[sorted.Length - 1 - sorted.Length / 100];
            for (int i = 0; i < values.Length; i++)
                values[i] = Mathf.Clamp01((values[i] - low) / Mathf.Max(high - low, 1e-5f));
        }

        private static int Wrap(int value, int period) => ((value % period) + period) % period;

        private static float Fade(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);

        private static float Remap(float value, float fromMin, float fromMax, float toMin, float toMax) =>
            toMin + (value - fromMin) / (fromMax - fromMin) * (toMax - toMin);

        private static byte ToByte(float value) => (byte)Mathf.RoundToInt(Mathf.Clamp01(value) * 255f);
    }
}
