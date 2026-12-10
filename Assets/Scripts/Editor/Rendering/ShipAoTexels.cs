using System;
using UnityEngine;

namespace EmpireAtWar.Editor.Rendering
{
    /// <summary>One AO texture being baked: per-texel occlusion sums, rasterized in UV2 space.</summary>
    public sealed class ShipAoTexels
    {
        private const float INSIDE_TOLERANCE = 0.001f;

        private readonly int _size;
        private readonly float[] _sum;
        private readonly int[] _count;

        public ShipAoTexels(int size)
        {
            _size = size;
            _sum = new float[size * size];
            _count = new int[size * size];
        }

        /// <summary>Calls <paramref name="visit"/> with each texel whose center lies in the UV triangle, and its barycentric weights.</summary>
        public void Rasterize(Vector2 uvA, Vector2 uvB, Vector2 uvC, Action<int, Vector3> visit)
        {
            Vector2 a = uvA * _size;
            Vector2 b = uvB * _size;
            Vector2 c = uvC * _size;
            Vector2 ab = b - a;
            Vector2 ac = c - a;
            float denominator = ab.x * ac.y - ac.x * ab.y;
            if (Mathf.Abs(denominator) < 1e-12f)
            {
                return;
            }

            int minX = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x))));
            int maxX = Mathf.Min(_size - 1, Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x))));
            int minY = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y))));
            int maxY = Mathf.Min(_size - 1, Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y))));
            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    Vector2 ap = new Vector2(x + 0.5f, y + 0.5f) - a;
                    float weightB = (ap.x * ac.y - ac.x * ap.y) / denominator;
                    float weightC = (ab.x * ap.y - ap.x * ab.y) / denominator;
                    float weightA = 1f - weightB - weightC;
                    if (weightA >= -INSIDE_TOLERANCE && weightB >= -INSIDE_TOLERANCE && weightC >= -INSIDE_TOLERANCE)
                    {
                        visit(y * _size + x, new Vector3(weightA, weightB, weightC));
                    }
                }
            }
        }

        public void Add(int texel, float occlusion)
        {
            _sum[texel] += occlusion;
            _count[texel]++;
        }

        /// <summary>Averages, grows the charts into empty texels (mip and filter bleed), fills the rest white.</summary>
        public byte[] EncodePng(int dilatePasses)
        {
            var values = new float[_sum.Length];
            for (int i = 0; i < values.Length; i++)
            {
                values[i] = _count[i] > 0 ? _sum[i] / _count[i] : -1f;
            }
            for (int pass = 0; pass < dilatePasses; pass++)
            {
                values = Dilate(values);
            }

            var pixels = new Color32[values.Length];
            for (int i = 0; i < values.Length; i++)
            {
                byte value = values[i] < 0f ? (byte)255 : (byte)Mathf.RoundToInt(Mathf.Clamp01(values[i]) * 255f);
                pixels[i] = new Color32(value, value, value, 255);
            }
            var texture = new Texture2D(_size, _size, TextureFormat.RGB24, false, true);
            try
            {
                texture.SetPixels32(pixels);
                return texture.EncodeToPNG();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        private float[] Dilate(float[] source)
        {
            var result = (float[])source.Clone();
            for (int y = 0; y < _size; y++)
            {
                for (int x = 0; x < _size; x++)
                {
                    if (source[y * _size + x] >= 0f)
                    {
                        continue;
                    }
                    float sum = 0f;
                    int count = 0;
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int nx = x + dx;
                            int ny = y + dy;
                            if (nx < 0 || ny < 0 || nx >= _size || ny >= _size || source[ny * _size + nx] < 0f)
                            {
                                continue;
                            }
                            sum += source[ny * _size + nx];
                            count++;
                        }
                    }
                    if (count > 0)
                    {
                        result[y * _size + x] = sum / count;
                    }
                }
            }
            return result;
        }
    }
}
