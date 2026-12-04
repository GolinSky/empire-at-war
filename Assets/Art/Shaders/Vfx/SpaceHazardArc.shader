Shader "EmpireAtWar/SpaceHazardArc"
{
    Properties
    {
        [NoScaleOffset] _Noise("Cloud noise", 2D) = "gray" {}
        [NoScaleOffset] _WarpNoise("Cloud warp", 2D) = "gray" {}
        _FlowDirection("Cloud flow direction (xz)", Vector) = (1,0,0,0)
        _ArcMask("Cloud mask (scale, stretch, speed, enabled)", Vector) = (0,0,0,0)
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-49" }
        Pass
        {
            Blend SrcAlpha One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; float2 worldXZ : TEXCOORD1; };
            TEXTURE2D(_Noise);
            SAMPLER(sampler_Noise);
            TEXTURE2D(_WarpNoise);
            SAMPLER(sampler_WarpNoise);
            CBUFFER_START(UnityPerMaterial)
                float4 _FlowDirection, _ArcMask;
            CBUFFER_END
            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = input.color;
                output.uv = input.uv;
                output.worldXZ = TransformObjectToWorld(input.positionOS.xyz).xz;
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                if (_ArcMask.w == 0) return input.color;

                // Match the top sheet's noise so dense cloud banks obscure sections of the arc.
                float2 flow = normalize(_FlowDirection.xy);
                float2 local = float2(dot(input.worldXZ, flow), dot(input.worldXZ, float2(-flow.y, flow.x)));
                float2 s = local * _ArcMask.x * float2(_ArcMask.y, 1);
                float t = _Time.y * _ArcMask.z;
                float2 warp = float2(SAMPLE_TEXTURE2D(_WarpNoise, sampler_WarpNoise, (s + float2(t, 0)) / 8).r,
                    SAMPLE_TEXTURE2D(_WarpNoise, sampler_WarpNoise, (s - t * 0.6) / 8).g) - 0.5;
                float2 w = s + warp * 1.8;
                float n = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, (w + float2(t * 0.5, 0)) / 8).r;
                float fine = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, w / 8).g;
                half visibility = lerp(1, 0.07, smoothstep(0.37, 0.67, n + (fine - 0.5) * 0.24));
                half edge = abs(input.uv.y * 2 - 1);
                half core = 1 - smoothstep(0.14, 0.55, edge);
                half3 color = lerp(input.color.rgb, half3(0.92, 0.98, 1.0), core);
                return half4(color, input.color.a * visibility * (1 - smoothstep(0.55, 1, edge)));
            }
            ENDHLSL
        }
    }
}
