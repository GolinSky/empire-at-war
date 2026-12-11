using UnityEngine;

namespace EmpireAtWar.Battle.Map
{
    /// <summary>Bounds a fixed-budget, shader-animated dust field to the map and its decorative margin.</summary>
    public sealed class MapSpaceDust : MonoBehaviour
    {
        private static readonly int _mapBoundsId = Shader.PropertyToID("_MapBounds");
        private static readonly int _heightRangeId = Shader.PropertyToID("_HeightRange");
        private static readonly int _edgeMarginId = Shader.PropertyToID("_EdgeMargin");
        private static readonly int _wispColorId = Shader.PropertyToID("_WispColor");
        private static readonly int _pocketColorId = Shader.PropertyToID("_PocketColor");
        private static readonly int _dustAccentColorId = Shader.PropertyToID("_DustAccentColor");
        private static readonly int _dustAccentParametersId = Shader.PropertyToID("_DustAccentParameters");
        private static readonly int _dustBiomeId = Shader.PropertyToID("_DustBiome");
        private const float BILLBOARD_MARGIN = 1720f;

        [SerializeField] private MeshRenderer fieldRenderer;
        [SerializeField, Tooltip("World-space altitude range, including the deepest ship tier and hull margins.")]
        private Vector2 heightRange = new Vector2(-650f, 180f);

        public void Configure(Vector2 min, Vector2 max, float edgeMargin)
        {
            var properties = new MaterialPropertyBlock();
            fieldRenderer.GetPropertyBlock(properties);
            properties.SetVector(_mapBoundsId, new Vector4(min.x, min.y, max.x, max.y));
            properties.SetVector(_heightRangeId, new Vector4(heightRange.x, heightRange.y, 0f, 0f));
            properties.SetFloat(_edgeMarginId, edgeMargin);
            fieldRenderer.SetPropertyBlock(properties);

            // Vertices are positioned in world space by the shader, independent of the prefab transform.
            fieldRenderer.bounds = new Bounds(
                new Vector3((min.x + max.x) * 0.5f, (heightRange.x + heightRange.y) * 0.5f,
                    (min.y + max.y) * 0.5f),
                new Vector3(max.x - min.x + edgeMargin * 2f, heightRange.y - heightRange.x,
                    max.y - min.y + edgeMargin * 2f)
                + Vector3.one * BILLBOARD_MARGIN);
            fieldRenderer.enabled = true;
        }

        public void ApplyAtmosphere(PlanetAtmosphere atmosphere)
        {
            var properties = new MaterialPropertyBlock();
            fieldRenderer.GetPropertyBlock(properties);
            Color haze = atmosphere.DustHaze;
            properties.SetColor(_pocketColorId, haze);
            haze.a *= 0.22f;
            properties.SetColor(_wispColorId, haze);
            properties.SetColor(_dustAccentColorId, atmosphere.DustAccent);
            properties.SetFloat(_dustBiomeId, (int)atmosphere.Biome);
            Vector2 drift = atmosphere.DustAccentDrift;
            properties.SetVector(_dustAccentParametersId,
                new Vector4(atmosphere.DustAccentDensity, atmosphere.DustAccentStretch, drift.x, drift.y));
            fieldRenderer.SetPropertyBlock(properties);
        }
    }
}
