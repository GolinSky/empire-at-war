Shader "EmpireAtWar/Vfx/Nebula Stars"
{
    Properties
    {
        _Radius ("Sky Distance", Float) = 100000
        _MinPixelRadius ("Minimum Star Radius (px)", Float) = 1.25
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-450" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend One One
            Cull Off
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Radius;
                float _MinPixelRadius;
            CBUFFER_END

            // Baked by StarSphereMeshBuilder. POSITION: unit direction; TEXCOORD1.x: star radius (world units at _Radius).
            struct Attributes { float3 direction : POSITION; float2 uv : TEXCOORD0; float2 data : TEXCOORD1; half4 color : COLOR; };
            struct Varyings { float4 position : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                // Stars sit on a sphere centered on the camera: complete in every direction, no parallax, never at the far plane.
                float3 center = _WorldSpaceCameraPos + normalize(input.direction) * _Radius;
                float pixelsPerUnit = UNITY_MATRIX_P[1][1] * _ScreenParams.y * 0.5 / _Radius;
                float radiusPixels = input.data.x * pixelsPerUnit;
                float drawnPixels = max(radiusPixels, _MinPixelRadius);
                // A star grown to the pixel floor is dimmed instead of brightened, so far zooms do not add glare.
                half energy = radiusPixels / drawnPixels;
                float2 corner = (input.uv * 2 - 1) * (drawnPixels / pixelsPerUnit);
                float3 positionWS = center + UNITY_MATRIX_V[0].xyz * corner.x + UNITY_MATRIX_V[1].xyz * corner.y;
                output.position = TransformWorldToHClip(positionWS);
                output.uv = input.uv * 2 - 1;
                output.color = half4(input.color.rgb * input.color.a * energy, 1);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = abs(input.uv);
                float core = exp(-dot(p,p) * 34);
                float halo = exp(-dot(p,p) * 6) * 0.055;
                float flare = (exp(-p.x * 90 - p.y * 5) + exp(-p.y * 90 - p.x * 5)) * 0.12;
                float edge = saturate((1 - max(p.x,p.y)) * 8);
                return half4(input.color.rgb * (core + halo + flare) * edge * 3, 0);
            }
            ENDHLSL
        }
    }
}
