// Screen-space light shafts from sun-lit dust (DustLightShaftsFeature).
// Pass 0: smear the quarter-resolution dust target toward the sun. Pass 1: add the result over the camera color.
Shader "Hidden/EmpireAtWar/DustLightShafts"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        ZWrite Off
        ZTest Always
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

        #define SHAFT_SAMPLES 32

        // Sun direction (w = 0) in clip space. Its projection is the sun's screen point (possibly off screen or
        // at infinity); behind the camera (w < 0) the shafts point away from the anti-sun point instead.
        float4 _ShaftSunClip;
        // x: shaft length (screen heights), y: per-sample decay, z: intensity, w: target aspect (width / height).
        float4 _ShaftParameters;
        ENDHLSL

        Pass
        {
            Name "Smear"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragSmear

            half4 FragSmear(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord;
                float4 sun = _ShaftSunClip;
                // Screen UV of the sun point is (sun.xy / sun.w) * 0.5 + 0.5. Multiplied through by w, so a sun
                // at infinity (w = 0) gives parallel shafts instead of a division by zero.
                float2 toSun = ((sun.xy + sun.w) * 0.5 - uv * sun.w) * (sun.w < 0 ? -1 : 1);
                float aspect = _ShaftParameters.w;
                float2 toSunScreen = float2(toSun.x * aspect, toSun.y);
                float screenLength = length(toSunScreen);
                // Never smear past the sun itself when it is on screen.
                float reach = sun.w > 0 ? screenLength / max(sun.w, 1e-5) : 1e6;
                float stepLength = min(_ShaftParameters.x, reach) / SHAFT_SAMPLES;
                float2 direction = toSunScreen / max(screenLength, 1e-6);
                float2 stepUV = float2(direction.x / aspect, direction.y) * stepLength;

                // Per-pixel jitter hides the sample banding; the composite's bilinear upscale softens the noise.
                float jitter = InterleavedGradientNoise(input.positionCS.xy, 0);
                float2 sampleUV = uv + stepUV * jitter;
                half3 sum = 0;
                half weight = 1;
                half totalWeight = 0;
                UNITY_UNROLL
                for (int i = 0; i < SHAFT_SAMPLES; i++)
                {
                    sum += SAMPLE_TEXTURE2D_LOD(_BlitTexture, sampler_LinearClamp, sampleUV, 0).rgb * weight;
                    totalWeight += weight;
                    weight *= _ShaftParameters.y;
                    sampleUV += stepUV;
                }
                return half4(sum / totalWeight, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Composite"
            Blend One One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragComposite

            half4 FragComposite(Varyings input) : SV_Target
            {
                half3 shafts = SAMPLE_TEXTURE2D_LOD(_BlitTexture, sampler_LinearClamp, input.texcoord, 0).rgb;
                return half4(shafts * _ShaftParameters.z, 0);
            }
            ENDHLSL
        }
    }
}
