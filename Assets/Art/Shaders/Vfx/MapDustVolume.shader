// Volumetric map dust (Volumetric_Map_Dust plan): a box over the battle slab whose back faces raymarch dust
// streamers through a tiling 3D noise field lit by the sun. The ray stops at the scene depth, so hulls, rocks and
// planets hide the dust behind them.
// Pass "MapDustVolume": drawn by MapDustVolumeFeature into a reduced-resolution premultiplied target before
// transparents. Pass "UniversalForward": the same box upsamples that target inside the transparent queue, right
// after the decor nebula (Transparent-440, depth from its own raymarch only), so dust in front of the nebula
// covers it; lasers, engines and fire still draw over the dust.
Shader "EmpireAtWar/Vfx/Map Dust Volume"
{
    Properties
    {
        _NoiseTex ("Noise (R billows: warp + banks, G filaments)", 3D) = "black" {}
        _DustColor ("Dust Color", Color) = (0.38, 0.46, 0.55, 1)
        _Saturation ("Dust Color Saturation", Range(0, 1)) = 0.3
        _Density ("Density (extinction per 100 u)", Range(0, 4)) = 0.35
        _DensityScale ("Biome Density Scale", Float) = 1
        _MaxOpacity ("Max Opacity", Range(0, 1)) = 0.4
        _Coverage ("Coverage", Range(0, 1)) = 0.18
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
        _MaxDistance ("Max Ray Distance (u)", Float) = 7000
        _FarThinning ("Far Thinning (start u, end u, density kept)", Vector) = (900, 2400, 0.4, 0)
        _FineFade ("Fine Octave Fade (start u, end u)", Vector) = (300, 800, 0, 0)
        _Opacity ("Layer Opacity", Range(0, 1)) = 1
        [Toggle] _Composite ("Composite To Screen (one box per camera)", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-430" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _DustColor;
            half _Saturation;
            float _Density, _DensityScale, _MaxOpacity, _Coverage, _TileSize, _Stretch;
            float4 _DriftDirection;
            float _DriftSpeed;
            float4 _SlabMin, _SlabMax;
            float _EdgeMargin, _Absorption, _Ambient, _SunStrength, _MaxDistance;
            float4 _FarThinning;
            float4 _FineFade;
            // Per box (MapSpaceDust): its share of the shared dust target, and whether it draws that target
            // onto the screen. Stacked boxes all raymarch; only one composites, or the dust would show twice.
            float _Opacity, _Composite;
        CBUFFER_END

        struct Attributes { float3 positionOS : POSITION; };
        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            // xy / w = screen UV; resolution-independent, valid in the reduced-resolution target.
            float4 screenPos : TEXCOORD1;
        };

        Varyings Vert(Attributes input)
        {
            Varyings output;
            output.positionWS = TransformObjectToWorld(input.positionOS);
            output.positionCS = TransformWorldToHClip(output.positionWS);
            float4 screenPos = output.positionCS * 0.5;
            screenPos.xy = float2(screenPos.x, screenPos.y * _ProjectionParams.x) + screenPos.w;
            screenPos.zw = output.positionCS.zw;
            output.screenPos = screenPos;
            return output;
        }

        float EyeDepth(float2 screenUV)
        {
            float rawDepth = SampleSceneDepth(screenUV);
            return IsPerspectiveProjection() ? LinearEyeDepth(rawDepth, _ZBufferParams) : LinearDepthToEyeDepth(rawDepth);
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode"="MapDustVolume" }
            Blend One OneMinusSrcAlpha
            Cull Front
            ZWrite Off
            ZTest Always
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            // Ship shadows in the dust: MapDustVolumeFeature enables _MAP_DUST_SHIP_SHADOWS per renderer (High
            // Fidelity+); URP sets the main-light shadow keywords per camera.
            #pragma multi_compile _ _MAP_DUST_SHIP_SHADOWS
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            // Sample the shadow map at each ray point, never the screen-space shadow texture (that holds only
            // the visible surface).
            #define _SURFACE_TYPE_TRANSPARENT 1
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            TEXTURE3D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);
            // Ray steps per quality tier, set by MapDustVolumeFeature.
            float _MapDustSteps;

            #define SUN_ANISOTROPY 0.45

            // fineWeight 0 skips the fine octave (sun probe, distant samples: at 2 u per texel and no mips it
            // aliases into a pixel pattern). Cheap ALU fades and the map-scale bank go first, so empty space costs
            // one texture read.
            float Density(float3 p, float fineWeight)
            {
                float slabHeight = _SlabMax.y - _SlabMin.y;
                float h = (p.y - _SlabMin.y) / slabHeight;
                float heightFade = smoothstep(0, 0.3, h) * (1 - smoothstep(0.6, 1, h));
                float2 edge = min(p.xz - _SlabMin.xz, _SlabMax.xz - p.xz);
                float fades = heightFade * smoothstep(0, max(_EdgeMargin, 1), min(edge.x, edge.y));
                [branch] if (fades <= 0) return 0;
                float2 axis = normalize(_DriftDirection.xy + float2(1e-4, 0));
                float2 q = p.xz - axis * (_Time.y * _DriftSpeed);
                // Map-scale banks and clear lanes, ~5 tiles across.
                float bank = SAMPLE_TEXTURE3D_LOD(_NoiseTex, sampler_NoiseTex,
                    float3(q.x / (_TileSize * 4.7), 0.5, q.y / (_TileSize * 4.7)), 0).r;
                float coverage = smoothstep(1 - _Coverage - 0.25, 1 - _Coverage + 0.25, bank) * fades;
                [branch] if (coverage <= 0.001) return 0;
                // Strands run along the drift, bent by a slow billow warp so they are never straight.
                float along = dot(q, axis), across = dot(q, float2(-axis.y, axis.x));
                float warp = SAMPLE_TEXTURE3D_LOD(_NoiseTex, sampler_NoiseTex,
                    float3(along / (_TileSize * 2), h, across / (_TileSize * 2)), 0).r;
                across += (warp - 0.5) * _TileSize * 0.5;
                float3 uvw = float3(along / (_TileSize * _Stretch), h, across / _TileSize);
                float strands = SAMPLE_TEXTURE3D_LOD(_NoiseTex, sampler_NoiseTex, uvw, 0).g;
                float fine = fineWeight > 0
                    ? SAMPLE_TEXTURE3D_LOD(_NoiseTex, sampler_NoiseTex, uvw * float3(3, 2, 3) + 0.37, 0).g : 0.5;
                return smoothstep(0.5, 0.92, strands + (fine - 0.5) * 0.25 * fineWeight) * coverage;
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
                float3 ray = normalize(input.positionWS - origin);
                float3 inverse = rcp(sign(ray) * max(abs(ray), 1e-5));
                float3 a = (_SlabMin.xyz - origin) * inverse, b = (_SlabMax.xyz - origin) * inverse;
                float3 nearHit = min(a, b), farHit = max(a, b);
                float first = max(0, max(nearHit.x, max(nearHit.y, nearHit.z)));
                float last = min(farHit.x, min(farHit.y, farHit.z));
                // Stop at the first opaque surface: depth along the view axis → distance along this ray.
                float3 forward = -UNITY_MATRIX_V[2].xyz;
                float sceneEyeDepth = EyeDepth(input.screenPos.xy / input.screenPos.w);
                last = min(last, min(sceneEyeDepth / max(dot(ray, forward), 1e-4), _MaxDistance));
                if (first >= last) discard;

                int steps = max((int)_MapDustSteps, 4);
                float stride = (last - first) / steps;
                float3 toSun = _MainLightPosition.xyz;
                half3 sunColor = _MainLightColor.rgb;
                half3 sunHue = sunColor / max(max(sunColor.r, max(sunColor.g, sunColor.b)), 1e-4);
                // Biome haze colors vary a lot per map: keep the dust mostly neutral, same brightness.
                half3 dustColor = lerp(dot(_DustColor.rgb, half3(0.299, 0.587, 0.114)).xxx, _DustColor.rgb, _Saturation);
                float phase = SunPhase(dot(ray, toSun));
                float extinction = _Density * _DensityScale * 0.01;
                float t = first + stride * InterleavedGradientNoise(input.positionCS.xy, 0);
                float transmittance = 1;
                float3 light = 0;
                [loop]
                for (int i = 0; i < steps; i++)
                {
                    float3 p = origin + ray * t;
                    // The fine octave fades out before its texels shrink below a low-res pixel.
                    float density = Density(p, 1 - smoothstep(_FineFade.x, _FineFade.y, t));
                    if (density > 0.002)
                    {
                        // One coarse probe toward the sun: self-shadowed cores, bright sun-facing rims.
                        float sunDepth = Density(p + toSun * 120, 0) * 200;
                        float sunlight = exp(-sunDepth * extinction * _Absorption);
                    #if defined(_MAP_DUST_SHIP_SHADOWS)
                        // Hulls between this point and the sun cut dark shafts through the dust; 1 past the
                        // shadow distance.
                        sunlight *= MainLightRealtimeShadow(TransformWorldToShadowCoord(p));
                    #endif
                        float3 source = dustColor * (_Ambient + sunHue * (_SunStrength * sunlight * phase));
                        // Far dust thins out so a zoomed-out battlefield stays readable.
                        float keep = lerp(1, _FarThinning.z, smoothstep(_FarThinning.x, _FarThinning.y, t));
                        float opacity = 1 - exp(-density * keep * extinction * stride);
                        light += transmittance * opacity * source;
                        transmittance *= 1 - opacity;
                        if (transmittance < 0.01) break;
                    }
                    t += stride;
                }
                // Ships must stay readable through the densest bank: cap coverage, keep the color ratio.
                float alpha = 1 - transmittance;
                float scale = min(1, _MaxOpacity / max(alpha, 1e-4)) * _Opacity;
                return half4(light * scale, alpha * scale);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend One OneMinusSrcAlpha
            Cull Front
            ZWrite Off
            ZTest Always
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragComposite

            // Set by MapDustVolumeFeature: the reduced-resolution dust, its texel size (xy 1/size, zw size), and
            // 1 while it is valid for this camera (0 otherwise, e.g. the minimap camera).
            TEXTURE2D(_MapDustVolumeTexture);
            float4 _MapDustVolumeTexelSize;
            float _MapDustVolumeWeight;

            // Relative depth difference that still counts as the same surface.
            #define DEPTH_TOLERANCE 0.05

            // Bilinear-tent where the low-res texels sit at the pixel's depth; at hull and rock edges the texel whose
            // depth matches, so dust behind a hull never bleeds onto it.
            half4 FragComposite(Varyings input) : SV_Target
            {
                if (_MapDustVolumeWeight < 0.5 || _Composite < 0.5) discard;
                float2 uv = input.screenPos.xy / input.screenPos.w;
                float2 lowTexel = _MapDustVolumeTexelSize.xy;
                float pixelDepth = EyeDepth(uv);
                float2 baseUV = (floor(uv * _MapDustVolumeTexelSize.zw - 0.5) + 0.5) * lowTexel;
                const float2 offsets[4] = { float2(0, 0), float2(1, 0), float2(0, 1), float2(1, 1) };
                float bestDifference = 1e9;
                float2 bestUV = uv;
                bool edge = false;
                UNITY_UNROLL
                for (int i = 0; i < 4; i++)
                {
                    float2 texelUV = baseUV + offsets[i] * lowTexel;
                    float difference = abs(EyeDepth(texelUV) - pixelDepth);
                    edge = edge || difference > pixelDepth * DEPTH_TOLERANCE;
                    if (difference < bestDifference)
                    {
                        bestDifference = difference;
                        bestUV = texelUV;
                    }
                }
                // The low-res target is already blurred (MapDustVolumeBlur): bilinear here, matching texel at edges.
                return edge
                    ? SAMPLE_TEXTURE2D_LOD(_MapDustVolumeTexture, sampler_PointClamp, bestUV, 0)
                    : SAMPLE_TEXTURE2D_LOD(_MapDustVolumeTexture, sampler_LinearClamp, uv, 0);
            }
            ENDHLSL
        }
    }
}
