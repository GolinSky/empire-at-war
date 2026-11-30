// AlertBeacon.shader
// -----------------------------------------------------------------------------
// Red battle-alert lamp (Power to Weapons): a small 3D lamp drawn as a lit impostor.
//
//   * Shape: a red glass dome inside a dark metal bezel. Both are shaded with the main
//     light (Lambert + specular) from normals built per pixel, so the lamp reads as a
//     3D fitting with depth, not a flat dot. A faint additive halo feeds bloom.
//   * Blink: only the glass glows. Each period eases in, holds, then eases out (smoothstep
//     on both ramps); between flashes the unlit dome and bezel stay visible. Every lamp
//     of a ship starts together, so the whole ship blinks in sync.
//   * Each lamp is one MeshRenderer drawing a 1x1 quad. The vertex shader turns it
//     into a view-space billboard around the renderer's origin; its size is the
//     renderer's world scale, never smaller than _MinPixels on screen. It is pulled
//     toward the camera by half that size so the hull under it never clips it.
//   * The CPU writes one value per lamp only when the ability starts or stops
//     (WeaponPowerBeaconComponent). It arrives through MeshRenderer.SetShaderUserValue,
//     so the SRP Batcher and the GPU Resident Drawer keep working. No MaterialPropertyBlock,
//     no material instance, no point light.
//   * Encoding (WeaponPowerBeaconComponent.EncodeUserValue must match):
//       bit 0      : on
//       bits 10-31 : blink start in 10 ms ticks of _Time.y, modulo 2^22
//     User value 0 is "off": the quad collapses to a point and draws nothing, so no
//     lamp fitting is visible while the ability is inactive.
// -----------------------------------------------------------------------------
Shader "EmpireAtWar/Alert Beacon"
{
    Properties
    {
        [HDR] _BaseColor("Glow Color", Color) = (4, 0.06, 0.06, 1)
        _GlassColor("Unlit Glass Color", Color) = (0.25, 0.02, 0.02, 1)
        _BezelColor("Bezel Color", Color) = (0.09, 0.09, 0.1, 1)
        _BlinkSeconds("Blink Period Seconds", Range(0.2, 4.0)) = 1.6
        _RiseFraction("Rise Fraction", Range(0.01, 1.0)) = 0.12
        _HoldFraction("Hold Fraction", Range(0.0, 1.0)) = 0.15
        _FadeFraction("Fade Fraction", Range(0.01, 1.0)) = 0.4
        _LensRadius("Lens Radius", Range(0.05, 1.0)) = 0.38
        _BezelRadius("Bezel Radius", Range(0.05, 1.0)) = 0.6
        _HaloStrength("Halo Strength", Range(0.0, 1.0)) = 0.25
        _MinPixels("Min Size Pixels", Range(0.0, 32.0)) = 6
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "AlertBeacon"
            Tags { "LightMode" = "UniversalForward" }

            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex AlertBeaconVertex
            #pragma fragment AlertBeaconFragment
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            #define ALERT_BEACON_ON 0x1u
            #define ALERT_BEACON_TIME_SHIFT 10
            #define ALERT_BEACON_TIME_MASK 0x3FFFFFu
            #define ALERT_BEACON_TICKS_PER_SECOND 100.0
            #define ALERT_BEACON_AMBIENT 0.12h

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _GlassColor;
                half4 _BezelColor;
                half _BlinkSeconds;
                half _RiseFraction;
                half _HoldFraction;
                half _FadeFraction;
                half _LensRadius;
                half _BezelRadius;
                half _HaloStrength;
                half _MinPixels;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 offset : TEXCOORD0;
                half level : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            half EvaluateBlink(uint userValue)
            {
                uint startTicks = userValue >> ALERT_BEACON_TIME_SHIFT;
                uint nowTicks = (uint)(_Time.y * ALERT_BEACON_TICKS_PER_SECOND) & ALERT_BEACON_TIME_MASK;
                float elapsed = ((nowTicks - startTicks) & ALERT_BEACON_TIME_MASK) / ALERT_BEACON_TICKS_PER_SECOND;
                float phase = frac(elapsed / max(_BlinkSeconds, 0.05h));
                float fadeStart = _RiseFraction + _HoldFraction;
                return smoothstep(0.0, _RiseFraction, phase) *
                    (1.0h - smoothstep(fadeStart, fadeStart + _FadeFraction, phase));
            }

            Varyings AlertBeaconVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                uint userValue = unity_RendererUserValue;
                float3 centerWS = TransformObjectToWorld(float3(0.0, 0.0, 0.0));
                output.positionCS = TransformWorldToHClip(centerWS);
                if ((userValue & ALERT_BEACON_ON) == 0u) return output;

                // World size from the renderer scale, floored so the lamp covers at least _MinPixels on screen.
                float worldSize = length(float3(UNITY_MATRIX_M._m00, UNITY_MATRIX_M._m10, UNITY_MATRIX_M._m20));
                float minWorldSize = _MinPixels * 2.0 * output.positionCS.w / (_ScreenParams.y * abs(UNITY_MATRIX_P._m11));
                worldSize = max(worldSize, minWorldSize);

                // Pull the lamp toward the camera by half its size so the hull it sits on never clips it.
                centerWS += normalize(GetCameraPositionWS() - centerWS) * (worldSize * 0.5);
                float3 positionVS = TransformWorldToView(centerWS);
                positionVS.xy += input.positionOS.xy * worldSize;
                output.positionCS = TransformWViewToHClip(positionVS);
                output.offset = input.positionOS.xy * 2.0;
                output.level = EvaluateBlink(userValue);
                return output;
            }

            half3 Shade(half3 albedo, float3 normalVS, half glossPower, half glossStrength)
            {
                float3 normalWS = normalize(mul((float3x3)UNITY_MATRIX_I_V, normalVS));
                float3 viewWS = normalize(mul((float3x3)UNITY_MATRIX_I_V, float3(0.0, 0.0, 1.0)));
                float3 lightWS = _MainLightPosition.xyz;
                half lambert = saturate(dot(normalWS, lightWS));
                half specular = pow(saturate(dot(normalWS, normalize(lightWS + viewWS))), glossPower) * glossStrength;
                return albedo * (lambert * _MainLightColor.rgb + ALERT_BEACON_AMBIENT) + specular * _MainLightColor.rgb;
            }

            half4 AlertBeaconFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float distance = length(input.offset);
                float2 direction = input.offset / max(distance, 1e-4);
                float edge = fwidth(distance);

                // Red glass dome: hemisphere normal, brighter in the middle while lit.
                float2 lensPoint = input.offset / _LensRadius;
                float3 lensNormal = float3(lensPoint, sqrt(saturate(1.0 - dot(lensPoint, lensPoint))));
                half3 glass = Shade(_GlassColor.rgb, lensNormal, 48.0h, 0.9h)
                    + _BaseColor.rgb * input.level * (0.55h + 0.45h * (half)lensNormal.z);

                // Metal bezel: a rounded ring that tilts outward, so its rim catches the light.
                half ring = saturate((distance - _LensRadius) / max(_BezelRadius - _LensRadius, 1e-3));
                float3 bezelNormal = normalize(float3(direction * (ring * 1.6 - 0.6), 1.0));
                half3 bezel = Shade(_BezelColor.rgb, bezelNormal, 16.0h, 0.35h);

                half inLens = 1.0h - smoothstep(_LensRadius - edge, _LensRadius + edge, distance);
                half coverage = 1.0h - smoothstep(_BezelRadius - edge, _BezelRadius + edge, distance);
                half3 body = lerp(bezel, glass, inLens) * coverage;

                // Faint glow beyond the bezel for bloom; it never hides the fitting.
                half halo = saturate(1.0h - distance);
                half3 glow = _BaseColor.rgb * input.level * halo * halo * halo * _HaloStrength;
                return half4(body + glow, coverage);
            }
            ENDHLSL
        }
    }
}
