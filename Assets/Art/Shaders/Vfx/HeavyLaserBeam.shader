Shader "EmpireAtWar/Heavy Laser Beam"
{
    Properties
    {
        [HDR] _CoreColor ("Core", Color) = (2.8, 3.2, 3.5, 1)
        [HDR] _BodyColor ("Body", Color) = (0.08, 0.7, 2.2, 1)
        _BeamAge ("Age", Float) = 0
        _BeamFade ("Remaining Energy", Range(0, 1)) = 1
        _BeamLength ("Length", Float) = 1
        _BeamContact ("Contact", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            // The beam never draws thinner than this, so a far beam stays a soft coloured line.
            #define MIN_BEAM_PIXELS 3.0
            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor, _BodyColor;
                float _BeamAge, _BeamFade, _BeamLength, _BeamContact;
            CBUFFER_END
            // World endpoints from BeamVisuals; equal endpoints (no data) leave the width unchanged.
            float3 _BeamStart, _BeamEnd;
            struct Attributes { float3 positionOS : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                // x: authored / drawn width (1 when not widened), y: authored half width in world units.
                float2 widen : TEXCOORD1;
            };

            float WorldPerPixel(float3 positionWS)
            {
                float screenHeight = _ScreenParams.y;
                if (unity_OrthoParams.w > 0.5) return 2.0 * unity_OrthoParams.y / screenHeight;
                float depth = max(0.001, -TransformWorldToView(positionWS).z);
                // Projection Y is flipped when rendering into a texture; only the scale matters here.
                return 2.0 * depth / (abs(UNITY_MATRIX_P[1][1]) * screenHeight);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS);
                float3 axis = _BeamEnd - _BeamStart;
                float t = saturate(dot(positionWS - _BeamStart, axis) / max(dot(axis, axis), 1e-6));
                float3 center = _BeamStart + axis * t;
                float3 offset = positionWS - center;
                float halfWidth = length(offset);
                float minHalfWidth = 0.5 * MIN_BEAM_PIXELS * WorldPerPixel(center);
                float widen = 1.0;
                if (halfWidth > 1e-5 && halfWidth < minHalfWidth)
                {
                    widen = halfWidth / minHalfWidth;
                    positionWS = center + offset / widen;
                }
                output.positionCS = TransformWorldToHClip(positionWS);
                output.uv = input.uv;
                output.color = input.color;
                output.widen = float2(widen, halfWidth);
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                float along = input.uv.x * _BeamLength;
                float flow = along * 1.8 - _BeamAge * 32.0;
                float streak = sin(flow) * sin(flow * 0.43 + 1.7);
                float edge = abs(input.uv.y * 2.0 - 1.0);
                // Disturb only the envelope; the cutting core remains straight.
                float sheathEdge = edge + streak * 0.035;
                float coreWidth = lerp(0.015, 0.2, _BeamFade);
                float pixel = fwidth(edge);
                float aa = max(pixel, 0.012);
                float core = 1.0 - smoothstep(coreWidth - aa, coreWidth + aa, edge);
                // A core thinner than a pixel fades into the body colour instead of turning the line white.
                // Measured on the authored width, so a widened far beam does not keep a wide white core.
                core *= saturate(coreWidth * input.widen.x / max(pixel, 1e-5));
                float body = exp2(-edge * edge * 20.0) * (0.9 + streak * 0.1);
                float halo = pow(saturate(1.0 - sheathEdge), 3.0) * 0.22;
                float pulse = pow(saturate(sin(along * 0.7 - _BeamAge * 24.0)), 24.0);
                float flicker = 0.97 + 0.03 * sin(_BeamAge * 113.0);
                // The sheath collapses before the core, which leaves short fading streaks.
                float fragments = lerp(smoothstep(-0.3, 0.3, sin(flow)), 1.0, smoothstep(0.0, 0.6, _BeamFade));
                half3 color = _CoreColor.rgb * core * _BeamFade * fragments;
                color += _BodyColor.rgb * (body * (0.7 + pulse * 0.3) + halo) * _BeamFade * _BeamFade;
                // Flare at the target end while the beam holds contact, a few beam widths long.
                float fromEnd = (1.0 - input.uv.x) * _BeamLength / max(input.widen.y * 6.0, 1e-3);
                float contact = exp2(-fromEnd * fromEnd - edge * edge * 3.0) * _BeamContact;
                color += (_BodyColor.rgb * 0.8 + _CoreColor.rgb * 0.25) * contact * _BeamFade;
                float ignition = smoothstep(0.10, 0.14, _BeamAge);
                // Widened far beams spread the same energy over more pixels.
                float spread = sqrt(input.widen.x);
                return half4(color * flicker * ignition * spread * input.color.a, 0);
            }
            ENDHLSL
        }
    }
}
