Shader "Custom/URP_FogOfWar"
{
    Properties
    {
        _MainTex ("Fog Mask Texture", 2D) = "black" {} // Black means no visibility
        _Color ("Fog Color", Color) = (1, 1, 1, 0.02)
        // The reinforcement overlay reads these values from the fog material.
        _GridSize ("Placement Grid Cell Size", Float) = 2.0
        _GridThickness ("Placement Grid Gap", Range(0, 0.5)) = 0.12
    }
    SubShader
    {
        // Transparent queue, ZWrite off because it's an overlay
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        LOD 100

        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS   : POSITION;
                float2 uv           : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS  : SV_POSITION;
                float2 uv           : TEXCOORD0;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _Color;
            CBUFFER_END

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionHCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv * _MainTex_ST.xy + _MainTex_ST.zw;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // Read visibility from mask texture
                // r channel: 1 means fully visible (no fog), 0 means full fog
                half visibility = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).r;

                return half4(_Color.rgb, _Color.a * (1.0 - visibility));
            }
            ENDHLSL
        }
    }
}
