// Volumetric map dust (phase 1 look prototype, Volumetric_Map_Dust plan): a box over the battle slab whose back
// faces raymarch a tiling 3D noise field lit by the sun. The ray stops at the scene depth, so hulls, rocks and
// planets hide the dust behind them. Output is premultiplied.
Shader "EmpireAtWar/Vfx/Map Dust Volume"
{
    Properties
    {
        _NoiseTex ("Noise (R billows, G filaments)", 3D) = "black" {}
        _DustColor ("Dust Color", Color) = (0.38, 0.46, 0.55, 1)
        [KeywordEnum(Billows, Streamers)] _Look ("Look", Float) = 1
        _Density ("Density (extinction per 100 u)", Range(0, 4)) = 0.9
        _Coverage ("Coverage", Range(0, 1)) = 0.28
        _TileSize ("Noise Tile Width (u)", Float) = 900
        _Stretch ("Streamer Stretch Along Drift", Range(1, 6)) = 5
        _DriftDirection ("Drift Direction (xz)", Vector) = (0.8, 0.6, 0, 0)
        _DriftSpeed ("Drift Speed (u/s)", Float) = 6
        _SlabMin ("Slab Min (xyz)", Vector) = (-6000, -650, -6000, 0)
        _SlabMax ("Slab Max (xyz)", Vector) = (6000, 180, 6000, 0)
        _EdgeMargin ("Edge Fade Width (u)", Float) = 1500
        _Absorption ("Sun Absorption", Range(0, 4)) = 1.2
        _Ambient ("Ambient", Range(0, 1)) = 0.25
        _SunStrength ("Sun Strength", Range(0, 4)) = 1.6
        _Steps ("Ray Steps", Range(8, 48)) = 24
        _MaxDistance ("Max Ray Distance (u)", Float) = 7000
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-60" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend One OneMinusSrcAlpha
            Cull Front
            ZWrite Off
            ZTest Always
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma shader_feature_local _LOOK_BILLOWS _LOOK_STREAMERS
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"

            TEXTURE3D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);
            CBUFFER_START(UnityPerMaterial)
                half4 _DustColor;
                float _Density, _Coverage, _TileSize, _Stretch;
                float4 _DriftDirection;
                float _DriftSpeed;
                float4 _SlabMin, _SlabMax;
                float _EdgeMargin, _Absorption, _Ambient, _SunStrength, _Steps, _MaxDistance;
            CBUFFER_END

            #define SUN_ANISOTROPY 0.45

            struct Attributes { float3 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            float2 DriftAxis() { return normalize(_DriftDirection.xy + float2(1e-4, 0)); }

            float Density(float3 p)
            {
                float slabHeight = _SlabMax.y - _SlabMin.y;
                float h = (p.y - _SlabMin.y) / slabHeight;
                float2 axis = DriftAxis();
                float2 q = p.xz - axis * (_Time.y * _DriftSpeed);
                // Map-scale coverage: dense banks and clear lanes, ~5 tiles across.
                float bank = SAMPLE_TEXTURE3D_LOD(_NoiseTex, sampler_NoiseTex,
                    float3(q.x, 0.5 * slabHeight, q.y) / float3(_TileSize * 4.7, slabHeight, _TileSize * 4.7), 0).r;
                float coverage = smoothstep(1 - _Coverage - 0.25, 1 - _Coverage + 0.25, bank);
                float shape;
            #if defined(_LOOK_STREAMERS)
                // Drift frame: strands run along the drift, bent by a slow billow warp so they are never straight.
                float along = dot(q, axis), across = dot(q, float2(-axis.y, axis.x));
                float warp = SAMPLE_TEXTURE3D_LOD(_NoiseTex, sampler_NoiseTex,
                    float3(along, p.y, across) / float3(_TileSize * 2, slabHeight, _TileSize * 2), 0).r;
                across += (warp - 0.5) * _TileSize * 0.5;
                float3 uvw = float3(along / (_TileSize * _Stretch), h, across / _TileSize);
                float strands = SAMPLE_TEXTURE3D_LOD(_NoiseTex, sampler_NoiseTex, uvw, 0).g;
                float fine = SAMPLE_TEXTURE3D_LOD(_NoiseTex, sampler_NoiseTex, uvw * float3(3, 2, 3) + 0.37, 0).g;
                shape = smoothstep(0.5, 0.92, strands + (fine - 0.5) * 0.25);
            #else
                float3 uvw = float3(q.x / _TileSize, h, q.y / _TileSize);
                float body = SAMPLE_TEXTURE3D_LOD(_NoiseTex, sampler_NoiseTex, uvw, 0).r;
                // Erode the edges with finer billows: wispy borders, solid cores.
                float erosion = SAMPLE_TEXTURE3D_LOD(_NoiseTex, sampler_NoiseTex, uvw * float3(3.1, 2, 3.1) + 0.21, 0).r;
                shape = smoothstep(0.45, 0.85, body - (1 - erosion) * 0.3 * (1 - body));
            #endif
                float heightFade = smoothstep(0, 0.3, h) * (1 - smoothstep(0.6, 1, h));
                float2 edge = min(p.xz - _SlabMin.xz, _SlabMax.xz - p.xz);
                float edgeFade = smoothstep(0, max(_EdgeMargin, 1), min(edge.x, edge.y));
                return shape * coverage * heightFade * edgeFade;
            }

            // Henyey-Greenstein normalized to 1 at 90°: brighter looking toward the sun.
            float SunPhase(float cosAngle)
            {
                const float g = SUN_ANISOTROPY;
                float ratio = (1 + g * g) / (1 + g * g - 2 * g * cosAngle);
                return ratio * sqrt(ratio);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 origin = _WorldSpaceCameraPos;
                float3 toFragment = input.positionWS - origin;
                float3 ray = normalize(toFragment);
                float3 inverse = rcp(sign(ray) * max(abs(ray), 1e-5));
                float3 a = (_SlabMin.xyz - origin) * inverse, b = (_SlabMax.xyz - origin) * inverse;
                float3 nearHit = min(a, b), farHit = max(a, b);
                float first = max(0, max(nearHit.x, max(nearHit.y, nearHit.z)));
                float last = min(farHit.x, min(farHit.y, farHit.z));
                // Stop at the first opaque surface: depth along the view axis → distance along this ray.
                float3 forward = -UNITY_MATRIX_V[2].xyz;
                float rawDepth = SampleSceneDepth(GetNormalizedScreenSpaceUV(input.positionCS));
                float sceneEyeDepth = IsPerspectiveProjection() ? LinearEyeDepth(rawDepth, _ZBufferParams)
                    : LinearDepthToEyeDepth(rawDepth);
                last = min(last, min(sceneEyeDepth / max(dot(ray, forward), 1e-4), _MaxDistance));
                if (first >= last) discard;

                int steps = (int)_Steps;
                float stride = (last - first) / steps;
                float3 toSun = _MainLightPosition.xyz;
                half3 sunColor = _MainLightColor.rgb;
                half3 sunHue = sunColor / max(max(sunColor.r, max(sunColor.g, sunColor.b)), 1e-4);
                float phase = SunPhase(dot(ray, toSun));
                float extinction = _Density * 0.01;
                float jitter = InterleavedGradientNoise(input.positionCS.xy, 0);
                float t = first + stride * jitter;
                float transmittance = 1;
                float3 light = 0;
                [loop]
                for (int i = 0; i < steps; i++)
                {
                    float3 p = origin + ray * t;
                    float density = Density(p);
                    if (density > 0.002)
                    {
                        // Two-tap optical depth toward the sun: self-shadowed cores, bright sun-facing rims.
                        float sunDepth = Density(p + toSun * 60) * 60 + Density(p + toSun * 200) * 140;
                        float sunlight = exp(-sunDepth * extinction * _Absorption * 10);
                        float3 source = _DustColor.rgb * (_Ambient + sunHue * (_SunStrength * sunlight * phase));
                        float opacity = 1 - exp(-density * extinction * stride);
                        light += transmittance * opacity * source;
                        transmittance *= 1 - opacity;
                        if (transmittance < 0.01) break;
                    }
                    t += stride;
                }
                return half4(light, 1 - transmittance);
            }
            ENDHLSL
        }
    }
}
