using UnityEngine;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

using EmpireAtWar.Components.Ship.Health;

namespace EmpireAtWar.ViewComponents.Health
{
    public sealed class Shield : MonoBehaviour, IShieldView
    {
        // Impact radius in world units grows with the square root of the hit's damage:
        // laser (6) ~2.4, turbolaser (20) ~4.5, heavy turbolaser (50) ~7.1, beam (150) ~12.2.
        private const float RADIUS_PER_SQRT_DAMAGE = 1f;
        private const float MIN_IMPACT_RADIUS = 2f;
        private const float MAX_IMPACT_RADIUS = 16f;
        // Vertex bulge as a fraction of the impact radius.
        private const float DISPLACEMENT_RATIO = 0.08f;
        private static readonly int IMPACTS = Shader.PropertyToID("_Impacts");
        private static readonly int IMPACT_PARAMS = Shader.PropertyToID("_ImpactParams");
        private static readonly int IMPACT_COUNT = Shader.PropertyToID("_ImpactCount");
        private static readonly int SHIELD_TIME = Shader.PropertyToID("_ShieldTime");
        private static readonly int SHIELD_AXES = Shader.PropertyToID("_ShieldAxes");
        private static readonly int SHIELD_COLOR = Shader.PropertyToID("_ShieldColor");
        private static readonly int BRIGHTNESS = Shader.PropertyToID("_Brightness");
        private static readonly int FADE_DURATION = Shader.PropertyToID("_FadeDuration");
        private static readonly int DISPLACEMENT_RATIO_ID = Shader.PropertyToID("_DisplacementRatio");
        private static readonly int MAX_DISPLACEMENT = Shader.PropertyToID("_MaxDisplacement");
        private static readonly int BOOST_LEVEL = Shader.PropertyToID("_BoostLevel");
        private static readonly int BOOST_ORIGIN = Shader.PropertyToID("_BoostOrigin");
        private static readonly int BOOST_LENGTH = Shader.PropertyToID("_BoostLength");
        // Seconds for the boosted shell to fade in or out; eased so it never pops.
        private const float BOOST_FADE_SECONDS = 1f;

        [SerializeField] private MeshRenderer shieldRenderer;
        private readonly ShieldImpactBuffer _impacts = new ShieldImpactBuffer();
        private MaterialPropertyBlock _properties;

        [SerializeField, ColorUsage(true, true)] private Color color = new Color(0.15f, 0.65f, 1f, 0.65f);

        [SerializeField, Min(0f)] private float brightness = 2f;
        [SerializeField, Min(0.01f)] private float fadeDuration = 1.2f;

        [Tooltip("Baked by ShieldHullBaker: local planes of the convex shell around the hull, inside where dot(xyz, p) <= w.")]
        [SerializeField] private Vector4[] hullPlanes;

        private Bounds _meshBounds;
        // Burst-ready copy of hullPlanes. Every tracked shot clips against all planes (1024 per baked hull) each frame.
        private NativeArray<float4x4> _planes;
        private NativeArray<float> _clipEnter;

        private float _boostLevel;

        private bool _active;
        private bool _boosted;

        private void Awake()
        {
            _meshBounds = shieldRenderer.localBounds;
            _planes = PackPlanes(hullPlanes, Allocator.Persistent);
            _clipEnter = new NativeArray<float>(1, Allocator.Persistent);
        }

        private void OnDestroy()
        {
            _planes.Dispose();
            _clipEnter.Dispose();
        }

        public void SetActive(bool active)
        {
            _active = active;
            if (!active)
            {
                // Shields drop to 0 and come back under fire: the boosted shell fades out instead of snapping off.
                // A released shield (boost already cleared) goes dark at once, so a reused view starts clean.
                _impacts.Clear();
                if (!_boosted) _boostLevel = 0f;
                shieldRenderer.enabled = _boostLevel > 0f;
            }
        }

        public void SetHull(MeshFilter meshFilter, Mesh mesh, Vector4[] planes)
        {
            meshFilter.sharedMesh = mesh;
            hullPlanes = planes;
            if (_planes.IsCreated)
            {
                _planes.Dispose();
                _planes = PackPlanes(hullPlanes, Allocator.Persistent);
            }
            _meshBounds = mesh.bounds;
            shieldRenderer.localBounds = _meshBounds;
            _impacts.Clear();
            _boostLevel = 0f;
            shieldRenderer.enabled = false;
        }

        public Vector3 GetSurfacePosition(Vector3 origin, Vector3 target)
        {
            // Clips the shot segment against every shell plane; the segment enters the shell at the latest entry.
            Transform surface = shieldRenderer.transform;
            Vector3 localOrigin = surface.InverseTransformPoint(origin);
            Vector3 direction = surface.InverseTransformPoint(target) - localOrigin;
            float enter = ClipEnter(localOrigin, direction);
            if (enter == ShieldSurfaceClipJob.MISS) return target;
            return surface.TransformPoint(localOrigin + direction * enter);
        }

        private float ClipEnter(Vector3 localOrigin, Vector3 direction)
        {
            if (_planes.IsCreated) return RunClip(_planes, _clipEnter, localOrigin, direction);

            // Editor tools and tests call this on instances that never woke, so they clip against a short-lived copy.
            using NativeArray<float4x4> planes = PackPlanes(hullPlanes, Allocator.TempJob);
            using NativeArray<float> clipEnter = new NativeArray<float>(1, Allocator.TempJob);
            return RunClip(planes, clipEnter, localOrigin, direction);
        }

        private static float RunClip(NativeArray<float4x4> planes, NativeArray<float> clipEnter, Vector3 localOrigin,
            Vector3 direction)
        {
            new ShieldSurfaceClipJob
            {
                Planes = planes,
                Origin = localOrigin,
                Direction = direction,
                Enter = clipEnter
            }.Run();
            return clipEnter[0];
        }

        // Pack once per hull; unused lanes are parallel planes that cannot reject a segment.
        internal static NativeArray<float4x4> PackPlanes(Vector4[] planes, Allocator allocator)
        {
            const int LANES = 4;
            var groups = new NativeArray<float4x4>((planes.Length + LANES - 1) / LANES, allocator);
            for (int groupIndex = 0; groupIndex < groups.Length; groupIndex++)
            {
                var group = new float4x4(float4.zero, float4.zero, float4.zero, new float4(float.PositiveInfinity));
                int count = math.min(LANES, planes.Length - groupIndex * LANES);
                for (int lane = 0; lane < count; lane++)
                {
                    Vector4 plane = planes[groupIndex * LANES + lane];
                    group.c0[lane] = plane.x;
                    group.c1[lane] = plane.y;
                    group.c2[lane] = plane.z;
                    group.c3[lane] = plane.w;
                }
                groups[groupIndex] = group;
            }
            return groups;
        }

        public void ShowImpact(Vector3 position, float damage)
        {
            if (!_active) return;
            Vector3 local = shieldRenderer.transform.InverseTransformPoint(position);
            float radius = Mathf.Clamp(RADIUS_PER_SQRT_DAMAGE * Mathf.Sqrt(damage), MIN_IMPACT_RADIUS,
                MAX_IMPACT_RADIUS);
            _impacts.Add(local, radius, Time.time, GetAxes());
            // The material is written once per frame in LateUpdate, however many hits land.
            shieldRenderer.enabled = true;
        }

        public void SetBoosted(bool boosted) => _boosted = boosted;

        private void LateUpdate()
        {
            _boostLevel = Mathf.MoveTowards(_boostLevel, _boosted && _active ? 1f : 0f,
                Time.deltaTime / BOOST_FADE_SECONDS);
            if (_impacts.Count == 0 && _boostLevel <= 0f)
            {
                shieldRenderer.enabled = false;
                return;
            }
            _impacts.Prune(Time.time, fadeDuration);
            shieldRenderer.enabled = _impacts.Count > 0 || _boostLevel > 0f;
            if (shieldRenderer.enabled) UpdateMaterial();
        }

        private Vector3 GetAxes()
        {
            Vector3 axes = shieldRenderer.transform.lossyScale;
            return new Vector3(Mathf.Abs(axes.x), Mathf.Abs(axes.y), Mathf.Abs(axes.z));
        }

        private void UpdateMaterial()
        {
            if (_properties == null)
            {
                // Constants stay in the block; SetPropertyBlock resends the whole block each frame.
                _properties = new MaterialPropertyBlock();
                _properties.SetColor(SHIELD_COLOR, color);
                _properties.SetFloat(BRIGHTNESS, brightness);
                _properties.SetFloat(FADE_DURATION, fadeDuration);
                _properties.SetFloat(DISPLACEMENT_RATIO_ID, DISPLACEMENT_RATIO);
            }

            Vector3 axes = GetAxes();
            float maxDisplacement = _impacts.MaxRadius * DISPLACEMENT_RATIO;
            _impacts.WriteTo(_properties, IMPACTS, IMPACT_PARAMS, IMPACT_COUNT);
            _properties.SetFloat(SHIELD_TIME, Time.time);
            _properties.SetVector(SHIELD_AXES, axes);
            _properties.SetFloat(MAX_DISPLACEMENT, maxDisplacement);
            _properties.SetFloat(BOOST_LEVEL, Mathf.SmoothStep(0f, 1f, _boostLevel));
            // Bands start just past the bow (local +z) and travel the hull length to the stern.
            _properties.SetVector(BOOST_ORIGIN, _meshBounds.center + Vector3.forward * _meshBounds.extents.z * 1.5f);
            _properties.SetFloat(BOOST_LENGTH, _meshBounds.size.z);
            shieldRenderer.SetPropertyBlock(_properties);
            // GPU displacement needs bounds beyond the undeformed shell.
            shieldRenderer.localBounds = new Bounds(_meshBounds.center, _meshBounds.size + new Vector3(
                2f * maxDisplacement / axes.x,
                2f * maxDisplacement / axes.y,
                2f * maxDisplacement / axes.z));
        }
    }
}
