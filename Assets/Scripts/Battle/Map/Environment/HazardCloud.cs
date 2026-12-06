using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Battle.Map
{
    public sealed class HazardCloud : MonoBehaviour
    {
        private static readonly int FLASH = Shader.PropertyToID("_Flash");
        private static readonly int FLASH_TIMING = Shader.PropertyToID("_FlashTiming");
        // Ships fly around this height; small spheres centre on it, large ones are clamped into the ship band.
        private const float SHIP_PLANE_HEIGHT = -60f;
        // NebulaHazardSphere.obj spans [-1, 1] on X/Z and ±MESH_HALF_HEIGHT on Y (vanilla GeoSphere flattening).
        private const float MESH_HALF_HEIGHT = 0.68f;
        // Flatter than the source sphere (vanilla's largest nebula is ~0.27 tall), so the tilted camera sees
        // the rim close to the planar gameplay edge instead of a tall dome shifted off it.
        private const float FLATTEN = 0.5f;
        // The silhouette fades out, so the sphere is drawn slightly wider for its visible rim to meet the gameplay edge.
        private const float EDGE_SCALE = 1.08f;
        private const float CORE_DEPTH = 40f;
        private const int ARC_POINTS = 20;
        private const int BRANCH_POINTS = 6;
        private const float PREFLASH_DURATION = 0.075f;
        private const float ARC_DURATION = 0.1f;
        private const float AFTERGLOW_DURATION = 0.35f;
        private const float FLASH_DURATION = PREFLASH_DURATION + ARC_DURATION + AFTERGLOW_DURATION;
        [SerializeField] private MeshRenderer sphere;
        [SerializeField] private LineRenderer arc;
        private readonly List<Vector3> _corePoints = new List<Vector3>();
        private MaterialPropertyBlock _properties;
        private bool _isIon;
        private LineRenderer[] _branches;
        private float _flashStart = float.NegativeInfinity;
        private float _nextFlash;
        private float _arcHeight;

        public void Configure(HazardShape shape, float floor, float ceiling)
        {
            Bounds reach = shape.Spot.GetReach();
            float radius = Mathf.Max(reach.extents.x, reach.extents.z);
            float halfHeight = Mathf.Min(radius * MESH_HALF_HEIGHT * FLATTEN, (ceiling - floor) * 0.5f);
            float height = Mathf.Clamp(SHIP_PLANE_HEIGHT, floor + halfHeight, ceiling - halfHeight);
            Vector3 center = shape.Spot.Center;
            transform.SetPositionAndRotation(new Vector3(center.x, height, center.z), Quaternion.identity);
            sphere.transform.localPosition = Vector3.zero;
            sphere.transform.localRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            sphere.transform.localScale = new Vector3(radius * EDGE_SCALE, halfHeight / MESH_HALF_HEIGHT,
                radius * EDGE_SCALE);
            sphere.sharedMaterial = shape.Data.VisualMaterial;
            _properties = new MaterialPropertyBlock();
            _properties.SetVector(FLASH, Vector4.zero);
            sphere.SetPropertyBlock(_properties);
            _isIon = shape.Data.HazardType == HazardType.IonStorm;
            _arcHeight = Mathf.Clamp(SHIP_PLANE_HEIGHT, floor, ceiling) - height;
            if (_isIon)
            {
                CollectCorePoints(shape);
                CreateBranches();
            }
            SetArcsVisible(false);
            _flashStart = float.NegativeInfinity;
            _nextFlash = Time.time + Random.Range(2f, 6f);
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

        private void CreateBranches()
        {
            if (_branches != null) return;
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
                position.y = _arcHeight;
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
            _properties.SetVector(FLASH, new Vector4(middle.x, middle.z, Random.Range(140f, 260f), 1.8f));
            _properties.SetVector(FLASH_TIMING,
                new Vector4(_flashStart, PREFLASH_DURATION, PREFLASH_DURATION + ARC_DURATION, FLASH_DURATION));
            sphere.SetPropertyBlock(_properties);
        }
    }
}
