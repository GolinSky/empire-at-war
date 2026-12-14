Shader "EmpireAtWar/Vfx/Asteroid Field Ambience"
{
    Properties
    {
        _MainTex ("Dust (R), Wisp (G)", 2D) = "white" {}
        _DustColor ("Dust Grain Tint", Color) = (0.6, 0.55, 0.48, 0.5)
        _HazeColor ("Dust Haze Tint", Color) = (0.45, 0.4, 0.34, 0.08)
        _PebbleColor ("Small Rock Tint", Color) = (0.47, 0.43, 0.39, 0.95)
        _SunScatter ("Sun Scatter Strength", Range(0, 1)) = 0.6
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-49" }
            HLSLINCLUDE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "AmbientCards.hlsl"
            #include "SunScatter.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                half4 _DustColor;
                half4 _HazeColor;
                half4 _PebbleColor;
                half _SunScatter;
            CBUFFER_END

            // POSITION: orbit centre (world). TEXCOORD1: size, kind, rotation, spin.
            // TEXCOORD2: offset from the centre (world) and angular speed (rad/s). TEXCOORD3: orbit axis.
            struct Attributes
            {
                float3 center : POSITION;
                float2 uv : TEXCOORD0;
                float4 data : TEXCOORD1;
                float4 orbit : TEXCOORD2;
                float4 axis : TEXCOORD3;
                half4 color : COLOR;
            };
            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                float eyeDepth : TEXCOORD1;
                float kind : TEXCOORD2;
                float3 light : TEXCOORD3;
                float2 variation : TEXCOORD4;
                float4 screenPos : TEXCOORD5;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                int kind = (int)round(input.data.y);
                bool isSolid = kind == CARD_PEBBLE;
                // Rodrigues rotation of the offset around the orbit axis: the swarm swirls with no CPU work.
                float s, c;
                sincos(input.orbit.w * _Time.y, s, c);
                float3 axis = input.axis.xyz;
                float3 offset = input.orbit.xyz;
                offset = offset * c + cross(axis, offset) * s + axis * dot(axis, offset) * (1 - c);
                float3 center = input.center + offset;

                float cameraDistance = distance(center, _WorldSpaceCameraPos);
                float4 fade = kind == CARD_FOG ? float4(150, 500, 1e6, 2e6)
                    : isSolid ? float4(30, 140, 2600, 4200)
                    // Grains last to the far zoom limit (~2000) so the swarm still reads from the RTS view.
                    : float4(15, 90, 1800, 2800);
                float cameraFade = smoothstep(fade.x, fade.y, cameraDistance)
                    * (1 - smoothstep(fade.z, fade.w, cameraDistance));
                half4 tint = kind == CARD_FOG ? _HazeColor : isSolid ? _PebbleColor : _DustColor;
                output.color = tint * input.color;
                output.color.a *= cameraFade;
                // Grains and haze scatter sunlight forward; pebbles are solid and lit in the fragment.
                if (!isSolid)
                    output.color.rgb *= SunScatterTint(normalize(center - _WorldSpaceCameraPos), _SunScatter);

                float rotation = input.data.z + _Time.y * input.data.w;
                sincos(rotation, s, c);
                float2 corner = input.uv * 2 - 1;
                corner = float2(c * corner.x - s * corner.y, s * corner.x + c * corner.y) * input.data.x;
                corner *= step(1.0 / 255, output.color.a);
                float3 positionWS = center + UNITY_MATRIX_V[0].xyz * corner.x + UNITY_MATRIX_V[1].xyz * corner.y;
                output.position = TransformWorldToHClip(positionWS);
                output.screenPos = ShaftScreenPosition(output.position);
                output.eyeDepth = dot(positionWS - _WorldSpaceCameraPos, -UNITY_MATRIX_V[2].xyz);
                output.uv = input.uv;
                output.kind = kind;
                output.light = CardLight(s, c);
                float variation = frac(input.center.x * 0.0173 + input.orbit.x * 0.031 + input.data.z * 0.37);
                output.variation = float2(variation, GlintPhase(variation));
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                int kind = (int)round(input.kind);
                // Haze fades softly into rocks and hulls; grains and pebbles only lose hard intersections.
                half softFade = saturate((SceneEyeDepth(input.position) - input.eyeDepth) / (kind == CARD_FOG ? 40 : 2));
                half2 masks = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv).rg;
                return CardFragment(kind, input.uv, input.color, input.light, input.variation, masks, softFade);
            }

            // Only the haze feeds the light shafts: grains and pebbles are sub-pixel at quarter resolution and shimmer.
            Varyings VertShafts(Attributes input)
            {
                Varyings output = Vert(input);
                if ((int)round(output.kind) != CARD_FOG)
                    output.position = SHAFT_CULLED_POSITION;
                return output;
            }

            half4 FragShafts(Varyings input) : SV_Target
            {
                float2 screenUV = input.screenPos.xy / input.screenPos.w;
                half softFade = saturate((SceneEyeDepthAtUV(screenUV) - input.eyeDepth) / 40);
                half alpha = input.color.a * FogMask(input.uv, input.variation.x) * softFade;
                return half4(input.color.rgb * alpha, 0);
            }
            ENDHLSL

        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off
            ZWrite Off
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
            Cull Off
            ZWrite Off
            ZTest Always
            HLSLPROGRAM
            #pragma vertex VertShafts
            #pragma fragment FragShafts
            ENDHLSL
        }
    }
}
