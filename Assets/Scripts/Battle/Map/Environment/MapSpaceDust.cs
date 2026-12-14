using UnityEngine;

namespace EmpireAtWar.Battle.Map
{
    /// <summary>Bounds a fixed-budget, shader-animated dust field to the map and its decorative margin.</summary>
    public sealed class MapSpaceDust : MonoBehaviour
    {
        private static readonly int _mapBoundsId = Shader.PropertyToID("_MapBounds");
        private static readonly int _heightRangeId = Shader.PropertyToID("_HeightRange");
        private static readonly int _edgeMarginId = Shader.PropertyToID("_EdgeMargin");
        private static readonly int _dustAccentColorId = Shader.PropertyToID("_DustAccentColor");
        private static readonly int _dustAccentParametersId = Shader.PropertyToID("_DustAccentParameters");
        private static readonly int _slabMinId = Shader.PropertyToID("_SlabMin");
        private static readonly int _slabMaxId = Shader.PropertyToID("_SlabMax");
        private static readonly int _dustColorId = Shader.PropertyToID("_DustColor");
        private static readonly int _densityScaleId = Shader.PropertyToID("_DensityScale");
        // Largest card is a 14 u pebble: the margin covers its diagonal.
        private const float BILLBOARD_MARGIN = 64f;
        // Lowest normalized card altitude: MapSpaceDustMeshBuilder.DEEP_MIN_HEIGHT (deep parallax motes).
        private const float LOWEST_CARD_SEED = -0.85f;
        // The volume fades out over at least this width, so a map without an exterior margin has no hard dust edge.
        private const float MIN_VOLUME_EDGE_FADE = 600f;
        // Haze alpha the volume's density is tuned for (default biome); other biomes scale density by their alpha.
        private const float REFERENCE_HAZE_ALPHA = 0.095f;

        [SerializeField] private MeshRenderer fieldRenderer;
        [SerializeField, Tooltip("Box over the battle slab that raymarches the dust clouds (MapDustVolumeFeature).")]
        private MeshRenderer volumeRenderer;
        [SerializeField, Tooltip("World-space altitude range, including the deepest ship tier and hull margins.")]
        private Vector2 heightRange = new Vector2(-650f, 180f);

        private bool _isVolumeCounted;

        /// <summary>Configured dust volumes; MapDustVolumeFeature renders only while this is above zero.</summary>
        public static int ActiveVolumeCount { get; private set; }

        public void Configure(Vector2 min, Vector2 max, float edgeMargin)
        {
            var properties = new MaterialPropertyBlock();
            fieldRenderer.GetPropertyBlock(properties);
            properties.SetVector(_mapBoundsId, new Vector4(min.x, min.y, max.x, max.y));
            properties.SetVector(_heightRangeId, new Vector4(heightRange.x, heightRange.y, 0f, 0f));
            properties.SetFloat(_edgeMarginId, edgeMargin);
            fieldRenderer.SetPropertyBlock(properties);

            // Vertices are positioned in world space by the shader, independent of the prefab transform.
            // Centered on the altitude range; deep motes sit below it (negative normalized seeds), so the bounds
            // reach down to them.
            float middle = (heightRange.x + heightRange.y) * 0.5f;
            float bottom = heightRange.x + LOWEST_CARD_SEED * (heightRange.y - heightRange.x);
            fieldRenderer.bounds = new Bounds(
                new Vector3((min.x + max.x) * 0.5f, middle, (min.y + max.y) * 0.5f),
                new Vector3(max.x - min.x + edgeMargin * 2f, (middle - bottom) * 2f, max.y - min.y + edgeMargin * 2f)
                + Vector3.one * BILLBOARD_MARGIN);
            fieldRenderer.enabled = true;
            ConfigureVolume(min, max, edgeMargin);
        }

        public void ApplyAtmosphere(PlanetAtmosphere atmosphere)
        {
            var properties = new MaterialPropertyBlock();
            fieldRenderer.GetPropertyBlock(properties);
            properties.SetColor(_dustAccentColorId, atmosphere.DustAccent);
            Vector2 drift = atmosphere.DustAccentDrift;
            properties.SetVector(_dustAccentParametersId,
                new Vector4(atmosphere.DustAccentDensity, atmosphere.DustAccentStretch, drift.x, drift.y));
            fieldRenderer.SetPropertyBlock(properties);

            var volumeProperties = new MaterialPropertyBlock();
            volumeRenderer.GetPropertyBlock(volumeProperties);
            Color haze = atmosphere.DustHaze;
            volumeProperties.SetColor(_dustColorId, new Color(haze.r, haze.g, haze.b, 1f));
            volumeProperties.SetFloat(_densityScaleId, haze.a / REFERENCE_HAZE_ALPHA);
            volumeRenderer.SetPropertyBlock(volumeProperties);
        }

        private void ConfigureVolume(Vector2 min, Vector2 max, float edgeMargin)
        {
            var slabMin = new Vector3(min.x - edgeMargin, heightRange.x, min.y - edgeMargin);
            var slabMax = new Vector3(max.x + edgeMargin, heightRange.y, max.y + edgeMargin);
            var properties = new MaterialPropertyBlock();
            volumeRenderer.GetPropertyBlock(properties);
            properties.SetVector(_slabMinId, slabMin);
            properties.SetVector(_slabMaxId, slabMax);
            properties.SetFloat(_edgeMarginId, Mathf.Max(edgeMargin, MIN_VOLUME_EDGE_FADE));
            volumeRenderer.SetPropertyBlock(properties);

            // The unit cube's back faces only have to cover the slab on screen; the shader clips rays to the slab.
            volumeRenderer.transform.SetPositionAndRotation((slabMin + slabMax) * 0.5f, Quaternion.identity);
            volumeRenderer.transform.localScale = slabMax - slabMin;
            volumeRenderer.enabled = true;
            CountVolume();
        }

        private void CountVolume()
        {
            if (_isVolumeCounted) return;
            _isVolumeCounted = true;
            ActiveVolumeCount++;
        }

        private void OnEnable()
        {
            if (volumeRenderer.enabled) CountVolume();
        }

        private void OnDisable()
        {
            if (!_isVolumeCounted) return;
            _isVolumeCounted = false;
            ActiveVolumeCount--;
        }
    }
}
