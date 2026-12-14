// Separable depth-aware blur of the reduced-resolution map dust (MapDustVolumePass) before the dust box upsamples
// it. Removes the per-pixel ray jitter pattern without bleeding dust across hull and rock edges.
// Pass 0: horizontal. Pass 1: vertical. Input and output are premultiplied.
Shader "Hidden/EmpireAtWar/MapDustVolumeBlur"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        ZWrite Off
        ZTest Always
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

        // Relative depth difference over which a neighbour's weight falls to zero.
        #define DEPTH_FALLOFF 0.05

        float EyeDepth(float2 uv)
        {
            float rawDepth = SampleSceneDepth(uv);
            return IsPerspectiveProjection() ? LinearEyeDepth(rawDepth, _ZBufferParams) : LinearDepthToEyeDepth(rawDepth);
        }

        // 7-tap Gaussian (sigma ~1.5 low-res texels), each neighbour weighted by its depth match.
        half4 Blur(float2 uv, float2 direction)
        {
            const float weights[4] = { 0.266, 0.213, 0.110, 0.044 };
            float centerDepth = EyeDepth(uv);
            half4 sum = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_PointClamp, uv, 0) * weights[0];
            float total = weights[0];
            UNITY_UNROLL
            for (int i = 1; i < 4; i++)
            {
                UNITY_UNROLL
                for (int side = -1; side <= 1; side += 2)
                {
                    float2 tapUV = uv + direction * (i * side) * _BlitTexture_TexelSize.xy;
                    float match = saturate(1 - abs(EyeDepth(tapUV) - centerDepth) / (centerDepth * DEPTH_FALLOFF));
                    float weight = weights[i] * match;
                    sum += SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_PointClamp, tapUV, 0) * weight;
                    total += weight;
                }
            }
            return sum / total;
        }
        ENDHLSL

        Pass
        {
            Name "Horizontal"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragHorizontal
            half4 FragHorizontal(Varyings input) : SV_Target { return Blur(input.texcoord, float2(1, 0)); }
            ENDHLSL
        }

        Pass
        {
            Name "Vertical"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragVertical
            half4 FragVertical(Varyings input) : SV_Target { return Blur(input.texcoord, float2(0, 1)); }
            ENDHLSL
        }
    }
}
