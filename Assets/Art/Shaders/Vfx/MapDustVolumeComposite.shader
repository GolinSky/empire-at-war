// Upsamples the reduced-resolution map dust (MapDustVolumeFeature) over the camera color. Bilinear where the four
// nearest low-res texels sit at the pixel's depth; at hull and rock edges it takes the texel whose depth matches,
// so dust behind a hull never bleeds onto it. Input is premultiplied.
Shader "Hidden/EmpireAtWar/MapDustVolumeComposite"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        ZWrite Off
        ZTest Always
        Cull Off

        Pass
        {
            Name "Composite"
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            // Relative depth difference that still counts as the same surface.
            #define DEPTH_TOLERANCE 0.05

            float EyeDepth(float2 uv)
            {
                float rawDepth = SampleSceneDepth(uv);
                return IsPerspectiveProjection() ? LinearEyeDepth(rawDepth, _ZBufferParams)
                    : LinearDepthToEyeDepth(rawDepth);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord;
                float2 lowSize = _BlitTexture_TexelSize.zw;
                float2 lowTexel = _BlitTexture_TexelSize.xy;
                float pixelDepth = EyeDepth(uv);
                float2 baseUV = (floor(uv * lowSize - 0.5) + 0.5) * lowTexel;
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
                if (edge) return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_PointClamp, bestUV, 0);
                // Four bilinear taps half a texel apart = 4x4 tent: hides the per-pixel ray jitter.
                half4 sum = 0;
                UNITY_UNROLL
                for (int j = 0; j < 4; j++)
                    sum += SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp,
                        uv + (offsets[j] - 0.5) * lowTexel, 0);
                return sum * 0.25;
            }
            ENDHLSL
        }
    }
}
