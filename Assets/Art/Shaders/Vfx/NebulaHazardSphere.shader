// Port of vanilla EaW Nebula.fx (W_NEBULA00.ALO): an additive GeoSphere with a scrolling wrap texture
// and a slow positional wobble (UVScrollRate / DistortionScale / SFreq / TFreq). Black texels add nothing.
Shader "EmpireAtWar/NebulaHazardSphere"
{
    Properties
    {
        _BaseMap("Wrap", 2D) = "black" {}
        _Tint("Tint", Color) = (1,1,1,1)
        _Intensity("Intensity", Range(0, 4)) = 0.8
        _Saturation("Saturation", Range(0, 1.5)) = 1
        _ScrollRate("UV scroll rate (xy per second)", Vector) = (0.001,0.001,0,0)
        _Distortion("Wobble distance (world units)", Float) = 25
        _SpatialFrequency("Wobble spatial frequency", Float) = 0.002
        _TemporalFrequency("Wobble temporal frequency (Hz)", Float) = 0.05
        _EdgeSoftness("Silhouette fade power", Range(0.1, 4)) = 1.2
        _Flash("Flash (x, z, radius, strength)", Vector) = (0,0,1,0)
        _FlashTiming("Flash timing", Vector) = (0,0,0,0)
        _SunScatter("Sun scatter strength", Range(0, 1)) = 0.35
        _ShaftWeight("Light shaft contribution", Range(0, 1)) = 0.5
    }
    SubShader
    {
        // Below the fog-of-war plane (Transparent), like every other map hazard.
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-50" "IgnoreProjector"="True" }
            HLSLINCLUDE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "SunScatter.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _Tint;
                half _Intensity, _Saturation, _EdgeSoftness;
                float4 _ScrollRate;
                float _Distortion, _SpatialFrequency, _TemporalFrequency;
                float4 _Flash, _FlashTiming;
                half _SunScatter, _ShaftWeight;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float4 screenPos : TEXCOORD3;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 centerWS = TransformObjectToWorld(float3(0, 0, 0));
                // Radial, position-only offset: coincident vertices of the unwelded GeoSphere move together.
                float3 radial = SafeNormalize(positionWS - centerWS);
                float phase = dot(positionWS, float3(1, 0.7, 1.3)) * _SpatialFrequency + _Time.y * _TemporalFrequency * TWO_PI;
                positionWS += radial * sin(phase) * _Distortion;
                output.positionWS = positionWS;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.screenPos = ShaftScreenPosition(output.positionCS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 scroll = _ScrollRate.xy * _Time.y;
                half3 main = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv + scroll).rgb;
                half3 drift = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv * 1.7 + float2(0.37, 0.11) - scroll * 0.6).rgb;
                half3 col = main * (0.55 + drift * 0.9);
                half luminance = dot(col, half3(0.299, 0.587, 0.114));
                col = lerp(luminance.xxx, col, _Saturation) * _Tint.rgb;

                // Faces seen edge-on fade out, so the round silhouette stays soft from the tilted camera.
                float3 view = SafeNormalize(GetWorldSpaceViewDir(input.positionWS));
                half edge = pow(saturate(abs(dot(SafeNormalize(input.normalWS), view))), _EdgeSoftness);

                half flash = 0;
                float elapsed = _Time.y - _FlashTiming.x;
                if (_Flash.w > 0 && elapsed >= 0 && elapsed < _FlashTiming.w)
                {
                    float2 toFlash = input.positionWS.xz - _Flash.xy;
                    float envelope = elapsed < _FlashTiming.y
                        ? 0.42 * smoothstep(0, _FlashTiming.y, elapsed)
                        : elapsed < _FlashTiming.z
                            ? 1
                            : 0.65 * (1 - smoothstep(_FlashTiming.z, _FlashTiming.w, elapsed));
                    flash = _Flash.w * envelope * exp(-dot(toFlash, toFlash) / (_Flash.z * _Flash.z)) * saturate(luminance * 3);
                }
                // The cloud scatters sunlight forward; the storm flash is its own light and stays untinted.
                col *= SunScatterTint(-view, _SunScatter);
                col = (col * _Intensity + half3(0.32, 0.75, 0.95) * flash) * edge;
                return half4(col, 0);
            }

            // The shaft target has no depth buffer: hide cloud behind hulls and rocks against the scene depth.
            half4 FragShafts(Varyings input) : SV_Target
            {
                float2 screenUV = input.screenPos.xy / input.screenPos.w;
                float eyeDepth = dot(input.positionWS - _WorldSpaceCameraPos, -UNITY_MATRIX_V[2].xyz);
                float rawDepth = SampleSceneDepth(screenUV);
                float sceneDepth = IsPerspectiveProjection() ? LinearEyeDepth(rawDepth, _ZBufferParams)
                    : LinearDepthToEyeDepth(rawDepth);
                return Frag(input) * (_ShaftWeight * step(eyeDepth, sceneDepth));
            }
            ENDHLSL

        Pass
        {
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            ENDHLSL
        }
        Pass
        {
            // Drawn only by DustLightShaftsFeature into its quarter-resolution, depth-less target.
            Tags { "LightMode"="DustLightShafts" }
            Blend One One
            ZWrite Off
            ZTest Always
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragShafts
            ENDHLSL
        }
    }
}
