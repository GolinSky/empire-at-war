using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace EmpireAtWar.Battle.Map
{
    [Serializable]
    public sealed class PlanetAtmosphere
    {
        [field: SerializeField] public PlanetBiome Biome { get; private set; }

        [field: Header("Sun")]
        [field: SerializeField] public Color SunColor { get; private set; } = Color.white;
        [field: SerializeField, Min(0f)] public float SunIntensity { get; private set; } = 1f;

        [field: Header("Ambient (Trilight)")]
        [field: SerializeField] public Color AmbientSky { get; private set; } = Color.gray;
        [field: SerializeField] public Color AmbientEquator { get; private set; } = Color.gray;
        [field: SerializeField] public Color AmbientGround { get; private set; } = Color.gray;

        [field: Header("Post-processing")]
        [field: SerializeField, Tooltip("Sparse profile blended over the base battle profile.")]
        public VolumeProfile Grade { get; private set; }

        [field: Header("Space Dust")]
        [field: SerializeField] public Color DustHaze { get; private set; } = new Color(0.38f, 0.46f, 0.55f, 0.095f);
        [field: SerializeField] public Color DustAccent { get; private set; } = Color.clear;
        [field: SerializeField, Range(0f, 1f)] public float DustAccentDensity { get; private set; }
        [field: SerializeField, Min(1f)] public float DustAccentStretch { get; private set; } = 1f;
        [field: SerializeField, Tooltip("World XZ speed of accent particles in units per second.")]
        public Vector2 DustAccentDrift { get; private set; }
    }
}
