Shader "EmpireAtWar/Ship Light Overlay"
{
    Properties
    {
        [MainTexture] _BaseMap("Light Map", 2D) = "white" {}
        [MainColor] _BaseColor("Light Color", Color) = (1, 1, 1, 1)
        // Fraction of the camera distance the light mesh moves toward the camera.
        // Authored light polygons lie on the hull surface; this keeps them in front without z-fighting.
        _ViewPull("View Pull", Range(0, 0.01)) = 0.001
        // Negative bias keeps thin light lines from fading into black in lower mips.
        _MipBias("Mip Bias", Range(-3, 0)) = -1
        // 0 = additive by RGB only, for light meshes that sample a map whose alpha is not a light mask.
        [ToggleUI] _UseTextureAlpha("Use Texture Alpha", Float) = 1
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 2
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ShipLightOverlay"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha One, One One
            Cull [_Cull]
            ZWrite Off
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex ShipLightOverlayVertex
            #pragma fragment ShipLightOverlayFragment
            #pragma multi_compile_fog
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #if defined(LOD_FADE_CROSSFADE)
                #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
            #endif

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                float _ViewPull;
                float _MipBias;
                half _UseTextureAlpha;
                half _Cull;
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
                float2 uv : TEXCOORD0;
                half fogFactor : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings ShipLightOverlayVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                // Scaling the view-space position toward the eye keeps the screen position
                // and moves depth forward by a share of the distance, at any ship scale.
                float3 positionVS = TransformWorldToView(TransformObjectToWorld(input.positionOS.xyz));
                positionVS *= 1.0 - _ViewPull;
                output.positionCS = TransformWViewToHClip(positionVS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 ShipLightOverlayFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                #if defined(LOD_FADE_CROSSFADE)
                    LODFadeCrossFade(input.positionCS);
                #endif

                half4 texColor = SAMPLE_TEXTURE2D_BIAS(_BaseMap, sampler_BaseMap, input.uv, _MipBias);
                half3 color = texColor.rgb * _BaseColor.rgb;
                half alpha = lerp(1.0h, texColor.a, _UseTextureAlpha) * _BaseColor.a;
                // Additive: fog fades the light toward black, not toward the fog color.
                color = MixFogColor(color, half3(0, 0, 0), input.fogFactor);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}
