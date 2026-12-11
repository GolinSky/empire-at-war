Shader "EmpireAtWar/Vfx/Map Space Dust"
{
    Properties
    {
        _MainTex ("Dust (R), Wisp (G)", 2D) = "white" {}
        _DustColor ("Dust Tint", Color) = (0.62, 0.72, 0.82, 0.55)
        _WispColor ("Wisp Tint", Color) = (0.34, 0.43, 0.52, 0.04)
        _PocketColor ("Dense Fog Pocket Tint", Color) = (0.38, 0.46, 0.55, 0.24)
        _PebbleColor ("Small Rock Tint", Color) = (0.44, 0.41, 0.38, 0.9)
        _JunkColor ("Junk Tint", Color) = (0.48, 0.52, 0.56, 0.85)
        _DeepColor ("Deep Mote Tint", Color) = (0.55, 0.66, 0.82, 0.4)
        [HideInInspector] _DustAccentColor ("Biome Accent Tint", Color) = (0, 0, 0, 0)
        [HideInInspector] _DustAccentParameters ("Density, Stretch, Drift XZ", Vector) = (0, 1, 0, 0)
        [HideInInspector] _DustBiome ("Biome", Float) = -1
        _FieldSpan ("Local Field Width", Float) = 3200
        _DeepSpanScale ("Deep Layer Width Scale", Float) = 1.75
        _MapBounds ("Map XZ Bounds", Vector) = (-4500, -4500, 4500, 4500)
        _EdgeMargin ("Exterior Fade Width", Float) = 1500
        _HeightRange ("Altitude Range", Vector) = (-650, 180, 0, 0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-50" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "AmbientCards.hlsl"
            #define CARD_MAP_ACCENT 5

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                half4 _DustColor;
                half4 _WispColor;
                half4 _PocketColor;
                half4 _PebbleColor;
                half4 _JunkColor;
                half4 _DeepColor;
                half4 _DustAccentColor;
                float4 _DustAccentParameters;
                float _DustBiome;
                float _FieldSpan;
                float _DeepSpanScale;
                float4 _MapBounds;
                float _EdgeMargin;
                float4 _HeightRange;
            CBUFFER_END

            // Each quad stores one normalized world seed (y < 0 = below the altitude range, deep layer);
            // UV1 stores size, kind, rotation and pocket weight (fog) or signed spin (rocks, junk).
            struct Attributes { float3 seed : POSITION; float2 uv : TEXCOORD0; float4 data : TEXCOORD1; half4 color : COLOR; };
            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                float eyeDepth : TEXCOORD1;
                float kind : TEXCOORD2;
                float3 light : TEXCOORD3;
                float2 variation : TEXCOORD4;
            };

            half WispBand(float offset, float width)
            {
                const float WISP_THICKNESS_SCALE = 1.35;
                width *= WISP_THICKNESS_SCALE;
                return 1 - smoothstep(width * 0.18, width, abs(offset));
            }

            half BiomeWispMask(float2 uv, float variation)
            {
                float2 p = uv * 2 - 1;
                p.x *= variation < 0.5 ? -1 : 1;
                float x2 = p.x * p.x;
                half shape;
                // Cases follow PlanetBiome. Only the large fog cards use these envelopes.
                switch ((int)_DustBiome)
                {
                    case 1: // Desert: layered dune arcs.
                        shape = max(WispBand(p.y - x2 * 0.57 + 0.25, 0.26),
                            WispBand(p.y - x2 * 0.72 - 0.24, 0.17) * 0.55);
                        break;
                    case 2: // Urban: broken blocks of exhaust.
                        shape = max(WispBand(max(abs(p.x + 0.34), abs(p.y + 0.20) * 0.86), 0.46),
                            WispBand(max(abs(p.x - 0.33), abs(p.y - 0.26) * 0.93), 0.40) * 0.72);
                        break;
                    case 3: // Ice: a sheared sheet with a thinner facet peeling off it.
                        shape = max(WispBand(p.y - p.x * 0.82, 0.34),
                            WispBand(p.y - p.x * 0.14 - 0.34, 0.14) * smoothstep(-0.45, 0.52, p.x) * 0.72);
                        break;
                    case 4: // Ocean: an S-shaped rolling crest and its wake.
                    {
                        float wave = 0.49 * sin(p.x * 3.4);
                        shape = max(WispBand(p.y - wave, 0.31),
                            WispBand(p.y - wave * 0.77 + 0.41, 0.19) * 0.60);
                        break;
                    }
                    case 5: // Forest: a forked plume.
                        shape = max(WispBand(p.y - 0.85 * max(0, p.x), 0.28),
                            WispBand(p.y + 0.98 * max(0, p.x) + 0.20, 0.21) * 0.62);
                        break;
                    case 6: // Swamp: overlapping pools with ragged edges.
                        shape = max(WispBand(length(p - float2(-0.27, -0.15)), 0.76),
                            WispBand(length((p - float2(0.39, 0.25)) * float2(1.12, 0.86)), 0.60) * 0.82);
                        break;
                    case 7: // Volcanic: a rising plume with a wider head and a curling foot.
                    {
                        float width = lerp(0.13, 0.60, smoothstep(-0.7, 0.62, p.x));
                        shape = WispBand(p.y - 0.23 * sin(3.2 * p.x), width);
                        break;
                    }
                    case 8: // Gas giant: three long bands in parallel flow.
                    {
                        float flow = p.y - 0.24 * sin(p.x * 2.7);
                        shape = max(WispBand(flow, 0.23), max(WispBand(flow - 0.49, 0.15),
                            WispBand(flow + 0.47, 0.19)) * 0.57);
                        break;
                    }
                    case 9: // Barren: thin, offset wisps separated by a gap.
                        shape = max(WispBand(length((p + float2(0.40, 0.19)) * float2(0.86, 2.3)), 0.42),
                            WispBand(length((p - float2(0.33, 0.19)) * float2(0.79, 2.65)), 0.38) * 0.68);
                        break;
                    case 0: // Temperate: soft, curved veils.
                        shape = WispBand(length(float2(p.x * 0.68, p.y - x2 * 0.38)), 0.81);
                        break;
                    default:
                        return FogMask(uv, variation);
                }

                // Reuse the moving fog noise to texture the envelope and break up its edges.
                half noise = FogMask(0.5 + p * 0.27, variation);
                half border = 1 - smoothstep(0.67, 1.0, max(abs(p.x), abs(p.y)));
                return shape * lerp(0.30, 0.96, noise) * border;
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                int kind = (int)round(input.data.y);
                bool isFog = kind == CARD_FOG;
                bool isSolid = kind == CARD_PEBBLE || kind == CARD_JUNK;
                bool isAccent = kind == CARD_SPECK && _DustAccentParameters.x > 0
                    && Hash12(input.seed.xz * 729.13) < _DustAccentParameters.x;
                float span = _FieldSpan * (kind == CARD_DEEP ? _DeepSpanScale : 1);
                float height = lerp(_HeightRange.x, _HeightRange.y, input.seed.y);
                float2 seed = input.seed.xz * span + _Time.y * float2(0.22, -0.13);
                if (isAccent)
                    seed += _Time.y * _DustAccentParameters.zw;
                float3 forward = -UNITY_MATRIX_V[2].xyz;
                // Continuous ray-plane distance at the card's own altitude: deep cards stay under the view.
                float focusDistance = max(0, (height - _WorldSpaceCameraPos.y) * forward.y
                    / max(forward.y * forward.y, 0.01));
                float2 fieldCenter = _WorldSpaceCameraPos.xz + forward.xz * focusDistance;
                // Wrapping changes only distant, fully faded cards. Nearby dust stays anchored while panning.
                float2 offset = (frac((seed - fieldCenter) / span + 0.5) - 0.5) * span;
                float3 center = float3(fieldCenter.x + offset.x, height, fieldCenter.y + offset.y);
                float edgeFade = 1 - smoothstep(span * 0.35, span * 0.48, max(abs(offset.x), abs(offset.y)));
                float2 mapEdge = min(center.xz - _MapBounds.xy, _MapBounds.zw - center.xz);
                edgeFade *= smoothstep(-max(_EdgeMargin, 1), 0, min(mapEdge.x, mapEdge.y));
                float cameraDistance = distance(center, _WorldSpaceCameraPos);
                // Near fade (start, end) and far fade (start, end) per kind.
                float4 fade = isFog ? float4(100, 350, 1e6, 2e6)
                    : isSolid ? float4(30, 140, 1300, 2300)
                    : kind == CARD_DEEP ? float4(200, 600, 3200, 5200)
                    : float4(12, 80, 600, 1000);
                float cameraFade = smoothstep(fade.x, fade.y, cameraDistance)
                    * (1 - smoothstep(fade.z, fade.w, cameraDistance));
                // Every wrapped copy of a card lands in its own map tile: vary it per tile so the field never
                // repeats. Tile values change only at the wrap, where the card is fully faded.
                float2 tile = round((center.xz - seed) / span);
                float4 tileHash = Hash42(tile * 0.618 + input.seed.xz * 113.1);
                // Map-scale density: cloudy regions and clear regions, continuous in world space.
                float region = smoothstep(0.25, 0.8, ValueNoise(center.xz / 2600 + 17.3));
                float size = input.data.x;
                float aspect = 1;
                float tileRotation = 0;
                if (isFog)
                {
                    // Scale only shrinks: MapSpaceDust.BILLBOARD_MARGIN covers the baked 600-unit maximum.
                    cameraFade *= step(0.28, tileHash.x) * lerp(0.45, 1.25, tileHash.z) * lerp(0.1, 1.35, region);
                    size *= lerp(0.5, 1, tileHash.y);
                    aspect = lerp(0.2, 0.65, tileHash.w);
                    tileRotation = tileHash.x * 6.283;
                }
                else if (isSolid)
                {
                    cameraFade *= step(0.3, tileHash.x);
                    size *= lerp(0.7, 1, tileHash.y);
                    size *= kind == CARD_JUNK ? 0.25 : 1;
                    tileRotation = tileHash.z * 6.283;
                }
                else
                {
                    cameraFade *= lerp(0.55, 1.15, region);
                }
                half4 tint = isFog ? lerp(_WispColor, _PocketColor, input.data.w)
                    : kind == CARD_PEBBLE ? _PebbleColor
                    : kind == CARD_JUNK ? _JunkColor
                    : kind == CARD_DEEP ? _DeepColor
                    : _DustColor;
                // Rocks and junk tumble slowly; the spin is stored signed in the pocket slot.
                float rotation = input.data.z + tileRotation + (isSolid ? _Time.y * input.data.w : 0);
                if (isAccent)
                {
                    float stretch = max(1, _DustAccentParameters.y);
                    size *= 1.8 * sqrt(stretch);
                    aspect = rcp(stretch);
                    tint = _DustAccentColor;
                    if (stretch > 2)
                    {
                        float3 drift = float3(_DustAccentParameters.z, 0, _DustAccentParameters.w);
                        float2 screenDrift = float2(dot(drift, UNITY_MATRIX_V[0].xyz), dot(drift, UNITY_MATRIX_V[1].xyz));
                        rotation = atan2(screenDrift.y, screenDrift.x) + 0.35 * (tileHash.w - 0.5);
                    }
                    else
                    {
                        rotation += _Time.y * (tileHash.w - 0.5) * 2;
                    }
                }
                output.color = tint * input.color;
                output.color.a *= edgeFade * cameraFade;
                float s, c;
                sincos(rotation, s, c);
                float2 corner = input.uv * 2 - 1;
                corner.y *= aspect;
                corner = float2(c * corner.x - s * corner.y, s * corner.x + c * corner.y) * size;
                // Collapse cards that cannot change a pixel so they skip rasterization.
                corner *= step(1.0 / 255, output.color.a);
                float3 positionWS = center + UNITY_MATRIX_V[0].xyz * corner.x + UNITY_MATRIX_V[1].xyz * corner.y;
                output.position = TransformWorldToHClip(positionWS);
                // View-axis distance is the eye depth for both perspective and orthographic cameras.
                output.eyeDepth = dot(positionWS - _WorldSpaceCameraPos, forward);
                output.uv = input.uv;
                output.kind = isAccent ? CARD_MAP_ACCENT : kind;
                output.light = CardLight(s, c);
                float variation = frac(input.seed.x * 7.31 + input.seed.z * 3.17 + tileHash.w * 7.7);
                output.variation = float2(variation, GlintPhase(variation));
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                int kind = (int)round(input.kind);
                // Fade through hulls instead of drawing hard intersections as ships cross a wisp.
                half softFade = saturate((SceneEyeDepth(input.position) - input.eyeDepth) / (kind == CARD_FOG ? 35 : 2));
                if (kind == CARD_FOG)
                    return half4(input.color.rgb, input.color.a * BiomeWispMask(input.uv, input.variation.x) * softFade);
                if (kind == CARD_MAP_ACCENT)
                {
                    float2 p = input.uv * 2 - 1;
                    half pulse = 0.65 + 0.35 * sin(_Time.y * 2 + input.variation.x * 31);
                    half glow = (1 - smoothstep(0, 1, length(p))) * 0.55;
                    half core = 1 - smoothstep(0.03, 0.55, abs(p.x) + abs(p.y));
                    return half4(lerp(input.color.rgb, half3(1, 0.94, 0.82), core * 0.55),
                        input.color.a * (glow + core * 0.45) * pulse * softFade);
                }
                half2 masks = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv).rg;
                return CardFragment(kind, input.uv, input.color, input.light, input.variation, masks, softFade);
            }
            ENDHLSL
        }
    }
}
