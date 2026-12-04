using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Battle.Map
{
    public sealed class HazardCloud : MonoBehaviour
    {
        private static readonly int DISTANCE = Shader.PropertyToID("_Distance");
        private static readonly int FLOW_DIRECTION = Shader.PropertyToID("_FlowDirection");
        private static readonly int NOISE_SCALE = Shader.PropertyToID("_NoiseScale");
        private static readonly int LAYER_OPACITY = Shader.PropertyToID("_LayerOpacity");
        private static readonly int NOISE_OFFSET = Shader.PropertyToID("_NoiseOffset");
        private static readonly int INSET = Shader.PropertyToID("_Inset");
        private static readonly int SOFTNESS = Shader.PropertyToID("_Softness");
        private static readonly int FLASH = Shader.PropertyToID("_Flash");
        private static readonly int FLASH_TIMING = Shader.PropertyToID("_FlashTiming");
        private static readonly int NOISE = Shader.PropertyToID("_Noise");
        private static readonly int WARP_NOISE = Shader.PropertyToID("_WarpNoise");
        private static readonly int STRETCH = Shader.PropertyToID("_Stretch");
        private static readonly int SPEED = Shader.PropertyToID("_Speed");
        private static readonly int ARC_MASK = Shader.PropertyToID("_ArcMask");
        // The top sheet keeps the old cloud height; deeper sheets stack below it so ships at the usual
        // tiers stay readable above the gas while the cloud gains depth.
        private const float SHEET_HEIGHT = -60f;
        private const float ION_SHEET_SPACING = 42f;
        private const float SHEET_SPACING = 25f;
        // Deeper sheets shrink and soften so the cloud thins toward its bottom like a volume.
        private const float SHEET_INSET = 14f;
        private const float WISP_REACH = 90f;
        private const float CORE_DEPTH = 40f;
        private const int ARC_POINTS = 20;
        private const int BRANCH_POINTS = 6;
        private const float PREFLASH_DURATION = 0.075f;
        private const float ARC_DURATION = 0.1f;
        private const float AFTERGLOW_DURATION = 0.35f;
        private const float FLASH_DURATION = PREFLASH_DURATION + ARC_DURATION + AFTERGLOW_DURATION;
        private const float NOISE_SIZE_SHARE = 1.4f;
        [SerializeField] private MeshRenderer[] layers;
        [SerializeField] private MeshFilter[] filters;
        [SerializeField] private LineRenderer arc;
        private readonly List<Vector3> _corePoints = new List<Vector3>();
        private MaterialPropertyBlock[] _properties;
        private Mesh _mesh;
        private Texture2D _distance;
        private bool _isIon;
        private LineRenderer[] _branches;
        private float _flashStart = float.NegativeInfinity;
        private float _nextFlash;
        private float _height;
        private int _qualityLevel = -1;

        public void Configure(HazardShape shape, float floor, float ceiling)
        {
            Vector3 center = shape.Bounds.center;
            transform.SetPositionAndRotation(center, Quaternion.identity);
            _isIon = shape.Data.HazardType == HazardType.IonStorm;
            _height = Mathf.Clamp(SHEET_HEIGHT, floor, ceiling);
            ReleaseResources();
            _distance = CreateDistanceTexture(shape);
            _mesh = CreateSheet(shape, center, WISP_REACH);
            Vector3 flow = shape.Spot.Frame.Along;
            Vector4 flowDirection = new Vector4(flow.x, flow.z, 0f, 0f);
            float noiseScale = 1f / Mathf.Max(1f, shape.Spot.Roughness * NOISE_SIZE_SHARE);
            if (_isIon)
            {
                CollectCorePoints(shape);
                ConfigureArcs(shape.Data.VisualMaterial, flowDirection, noiseScale);
            }
            float spacing = _isIon ? ION_SHEET_SPACING : SHEET_SPACING;
            _properties = new MaterialPropertyBlock[layers.Length];
            for (int i = 0; i < layers.Length; i++)
            {
                float height = Mathf.Clamp(_height - i * spacing, floor, ceiling);
                layers[i].transform.localPosition = new Vector3(0f, height - center.y, 0f);
                layers[i].transform.localScale = Vector3.one;
                layers[i].sharedMaterial = shape.Data.VisualMaterial;
                filters[i].sharedMesh = _mesh;
                var properties = new MaterialPropertyBlock();
                properties.SetTexture(DISTANCE, _distance);
                properties.SetVector(FLOW_DIRECTION, flowDirection);
                properties.SetFloat(NOISE_SCALE, noiseScale);
                // The top sheet is the full gameplay outline; the rest add depth without moving the edge.
                properties.SetFloat(NOISE_OFFSET, i * 17.31f);
                properties.SetFloat(INSET, i * SHEET_INSET);
                properties.SetFloat(SOFTNESS, 1f + i * 0.75f);
                properties.SetVector(FLASH, Vector4.zero);
                layers[i].SetPropertyBlock(properties);
                _properties[i] = properties;
            }
            ApplyQuality();
            SetArcsVisible(false);
            _flashStart = float.NegativeInfinity;
            _nextFlash = Time.time + Random.Range(2f, 6f);
        }

        public static Texture2D CreateDistanceTexture(HazardShape shape)
        {
            var texture = new Texture2D(shape.Columns, shape.Rows, TextureFormat.RHalf, false, true)
            {
                name = "Hazard distance",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var halves = new ushort[shape.Columns * shape.Rows];
            for (int row = 0; row < shape.Rows; row++)
                for (int column = 0; column < shape.Columns; column++)
                    halves[row * shape.Columns + column] = Mathf.FloatToHalf(shape.GetDistance(column, row));
            texture.SetPixelData(halves, 0);
            texture.Apply(false, true);
            return texture;
        }

        /// <summary>Only covers cells that can contribute wisps; UVs retain the distance-grid mapping.</summary>
        public static Mesh CreateSheet(HazardShape shape, Vector3 origin, float reach)
        {
            Bounds bounds = shape.Bounds;
            bounds.Expand(new Vector3(reach * 2f, 0f, reach * 2f));
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var triangles = new List<int>();
            for (int row = 0; row < shape.Rows - 1; row++)
                for (int column = 0; column < shape.Columns - 1; column++)
                {
                    // Match RHalf storage: bilinear filtering cannot fall below all four texels.
                    float minimum = Mathf.Min(Mathf.Min(
                        Mathf.HalfToFloat(Mathf.FloatToHalf(shape.GetDistance(column, row))),
                        Mathf.HalfToFloat(Mathf.FloatToHalf(shape.GetDistance(column + 1, row)))), Mathf.Min(
                        Mathf.HalfToFloat(Mathf.FloatToHalf(shape.GetDistance(column, row + 1))),
                        Mathf.HalfToFloat(Mathf.FloatToHalf(shape.GetDistance(column + 1, row + 1)))));
                    if (minimum > reach) continue;
                    Vector3 sample = shape.GetSamplePosition(column, row);
                    float minX = Mathf.Max(sample.x, bounds.min.x);
                    float minZ = Mathf.Max(sample.z, bounds.min.z);
                    float maxX = Mathf.Min(sample.x + shape.CellSize, bounds.max.x);
                    float maxZ = Mathf.Min(sample.z + shape.CellSize, bounds.max.z);
                    if (minX >= maxX || minZ >= maxZ) continue;
                    int first = vertices.Count;
                    vertices.Add(new Vector3(minX - origin.x, 0f, minZ - origin.z));
                    vertices.Add(new Vector3(minX - origin.x, 0f, maxZ - origin.z));
                    vertices.Add(new Vector3(maxX - origin.x, 0f, maxZ - origin.z));
                    vertices.Add(new Vector3(maxX - origin.x, 0f, minZ - origin.z));
                    for (int i = first; i < first + 4; i++)
                    {
                        Vector3 position = vertices[i] + origin;
                        uv.Add(new Vector2(((position.x - shape.GridOrigin.x) / shape.CellSize + 0.5f) / shape.Columns,
                            ((position.z - shape.GridOrigin.z) / shape.CellSize + 0.5f) / shape.Rows));
                    }
                    triangles.Add(first);
                    triangles.Add(first + 1);
                    triangles.Add(first + 2);
                    triangles.Add(first);
                    triangles.Add(first + 2);
                    triangles.Add(first + 3);
                }
            var mesh = new Mesh
            {
                name = "Hazard sheet",
                indexFormat = vertices.Count > ushort.MaxValue
                    ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16
            };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private void CollectCorePoints(HazardShape shape)
        {
            _corePoints.Clear();
            for (int row = 0; row < shape.Rows; row += 3)
                for (int column = 0; column < shape.Columns; column += 3)
                    if (shape.GetDistance(column, row) < -CORE_DEPTH)
                        _corePoints.Add(shape.GetSamplePosition(column, row));
        }

        private void Update()
        {
            if (!_isIon || _corePoints.Count == 0) return;
            float now = Time.time;
            if (now >= _nextFlash)
            {
                _flashStart = now;
                _nextFlash = now + FLASH_DURATION + Random.Range(2f, 6f);
                StartFlash();
            }

            float elapsed = now - _flashStart;
            bool arcVisible = elapsed >= PREFLASH_DURATION && elapsed < PREFLASH_DURATION + ARC_DURATION;
            if (arc.enabled != arcVisible) SetArcsVisible(arcVisible);
        }

        private void LateUpdate()
        {
            if (_properties != null && _qualityLevel != QualitySettings.GetQualityLevel()) ApplyQuality();
        }

        private void ApplyQuality()
        {
            _qualityLevel = QualitySettings.GetQualityLevel();
            int count = Mathf.Min(layers.Length, _qualityLevel <= 1 ? 2 : _qualityLevel == 2 ? 3 : 5);
            float totalOpacity = 0f;
            float activeOpacity = 0f;
            for (int i = 0; i < layers.Length; i++)
            {
                float opacity = Mathf.Lerp(0.6f, 0.3f, i / Mathf.Max(1f, layers.Length - 1f));
                totalOpacity += opacity;
                if (i < count) activeOpacity += opacity;
            }
            for (int i = 0; i < layers.Length; i++)
            {
                layers[i].enabled = i < count;
                float opacity = Mathf.Lerp(0.6f, 0.3f, i / Mathf.Max(1f, layers.Length - 1f));
                _properties[i].SetFloat(LAYER_OPACITY, opacity * totalOpacity / activeOpacity);
                layers[i].SetPropertyBlock(_properties[i]);
            }
        }

        private void ConfigureArcs(Material cloudMaterial, Vector4 flowDirection, float noiseScale)
        {
            if (_branches == null)
            {
                _branches = new LineRenderer[2];
                for (int i = 0; i < _branches.Length; i++)
                {
                    LineRenderer branch = Instantiate(arc, arc.transform.parent);
                    branch.widthMultiplier = arc.widthMultiplier * 0.55f;
                    Color tip = branch.endColor;
                    tip.a = 0f;
                    branch.endColor = tip;
                    _branches[i] = branch;
                }
            }

            var properties = new MaterialPropertyBlock();
            properties.SetTexture(NOISE, cloudMaterial.GetTexture(NOISE));
            properties.SetTexture(WARP_NOISE, cloudMaterial.GetTexture(WARP_NOISE));
            properties.SetVector(FLOW_DIRECTION, flowDirection);
            properties.SetVector(ARC_MASK, new Vector4(noiseScale, cloudMaterial.GetFloat(STRETCH), cloudMaterial.GetFloat(SPEED), 1f));
            arc.SetPropertyBlock(properties);
            foreach (LineRenderer branch in _branches) branch.SetPropertyBlock(properties);
        }

        private void SetArcsVisible(bool visible)
        {
            arc.enabled = visible;
            if (_branches == null) return;
            foreach (LineRenderer branch in _branches) branch.enabled = visible;
        }

        // The arc cuts through one lit pocket of gas.
        private void StartFlash()
        {
            Vector3 start = _corePoints[Random.Range(0, _corePoints.Count)];
            Vector3 end = _corePoints[Random.Range(0, _corePoints.Count)];
            Vector3 span = end - start;
            float length = Random.Range(150f, 320f);
            if (span.sqrMagnitude > length * length) end = start + span.normalized * length;
            Vector3 normal = new Vector3(-(end - start).z, 0f, (end - start).x).normalized;
            arc.positionCount = ARC_POINTS;
            for (int i = 0; i < ARC_POINTS; i++)
            {
                float t = i / (ARC_POINTS - 1f);
                float jitter = i == 0 || i == ARC_POINTS - 1 ? 0f : Random.Range(-1f, 1f) * 22f * Mathf.Sin(t * Mathf.PI);
                Vector3 position = Vector3.Lerp(start, end, t) + normal * jitter - transform.position;
                position.y = layers[1].transform.localPosition.y;
                arc.SetPosition(i, position);
            }
            for (int i = 0; i < _branches.Length; i++)
            {
                float side = i == 0 ? -1f : 1f;
                LineRenderer branch = _branches[i];
                Vector3 root = arc.GetPosition(i == 0 ? 6 : 12);
                Vector3 tip = root + (end - start) * 0.25f + normal * (side * Random.Range(28f, 52f));
                branch.positionCount = BRANCH_POINTS;
                for (int point = 0; point < BRANCH_POINTS; point++)
                {
                    float t = point / (BRANCH_POINTS - 1f);
                    float jitter = Random.Range(-7f, 7f) * Mathf.Sin(t * Mathf.PI);
                    branch.SetPosition(point, Vector3.Lerp(root, tip, t) + normal * jitter);
                }
            }

            Vector3 middle = (start + end) * 0.5f;
            Vector4 flash = new Vector4(middle.x, middle.z, Random.Range(140f, 260f), 1.8f);
            Vector4 timing = new Vector4(_flashStart, PREFLASH_DURATION, PREFLASH_DURATION + ARC_DURATION, FLASH_DURATION);
            for (int i = 0; i < layers.Length; i++)
            {
                _properties[i].SetVector(FLASH, flash);
                _properties[i].SetVector(FLASH_TIMING, timing);
                layers[i].SetPropertyBlock(_properties[i]);
            }
        }

        private void OnDestroy() => ReleaseResources();

        private void ReleaseResources()
        {
            Release(_mesh);
            Release(_distance);
            _mesh = null;
            _distance = null;
        }

        private static void Release(Object resource)
        {
            if (resource == null) return;
            if (Application.isPlaying) Destroy(resource);
            else DestroyImmediate(resource);
        }
    }
}
