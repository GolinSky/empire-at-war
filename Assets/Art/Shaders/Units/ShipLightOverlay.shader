Shader "EmpireAtWar/Ship Light Overlay"
{
    // Additive unit lights (windows, hangars, light grids) drawn over the hull.
    // The renderer user value (UnitRenderStateComponent.lightRenderers, layout in UnitUserValue.hlsl) carries
    //   * the light blink: cells blink out while the unit is ion stunned and back on when it recovers;
    //   * the hull damage level and seed: lights go dark under the same scorch marks as the hull below them.
    // A user value of 0 (previews, editor, units without a render state) draws the lights fully on.
    Properties
    {
        [MainTexture] _BaseMap("Light Map", 2D) = "white" {}
        [MainColor] _BaseColor("Light Color", Color) = (1, 1, 1, 1)
        // World units the light mesh moves toward the camera. Authored light polygons lie on or just under
        // the hull surface; a fixed distance (about 1.5 per mille of the ship's size) keeps them in front at
        // every zoom. A share of the camera distance instead reveals lights behind hull edges when zoomed out.
        _SurfaceOffset("Surface Offset", Float) = 0.5
        // Extra share of the camera distance, only against depth precision loss far away.
        _ViewPull("View Pull", Range(0, 0.001)) = 0.00002
        // Negative bias keeps thin light lines from fading into black in lower mips.
        _MipBias("Mip Bias", Range(-3, 0)) = -1
        // 0 = additive by RGB only, for light meshes that sample a map whose alpha is not a light mask.
        [ToggleUI] _UseTextureAlpha("Use Texture Alpha", Float) = 1
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 2
        // Copied from the hull material under the lights (UnitLightsHullPairing), so the scorch marks line up.
        _HullDamageMarkScale("Hull Damage Mark Scale", Float) = 1
        _HullDamageOpacityScale("Hull Damage Opacity Scale", Float) = 1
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceData.hlsl"
            #if defined(LOD_FADE_CROSSFADE)
                #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
            #endif

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                float _SurfaceOffset;
                float _ViewPull;
                float _MipBias;
                half _UseTextureAlpha;
                half _Cull;
                half _HullDamageMarkScale;
                half _HullDamageOpacityScale;
            CBUFFER_END

            #include "UnitUserValue.hlsl"
            #include "ShipHullDamage.hlsl"

            // Blink cells: windows of one light map cell and one patch of hull switch together.
            #define LIGHT_CELLS_PER_UV 16.0
            #define LIGHT_CELL_SIZE 6.0          // world units
            #define LIGHT_FLICKER_SHARE 0.15     // of the blink-out, a cell flickers this long before it cuts
            #define LIGHT_FLICKER_RATE 12.0      // flickers per second

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half fogFactor : TEXCOORD1;
                float3 positionDamage : TEXCOORD2;   // hull damage pattern space, before the view pull
                float3 normalPattern : TEXCOORD3;
                nointerpolation uint userValue : TEXCOORD4;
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
                // and moves depth forward by _SurfaceOffset world units at any zoom.
                float3 positionVS = TransformWorldToView(TransformObjectToWorld(input.positionOS.xyz));
                positionVS *= 1.0 - saturate(_SurfaceOffset / max(length(positionVS), 1e-4) + _ViewPull);
                output.positionCS = TransformWViewToHClip(positionVS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.fogFactor = ComputeFogFactor(output.positionCS.z);

                // The authored normal on both faces, so two-sided lights use the hull's mark frame.
                float3 normalOS = dot(input.normalOS, input.normalOS) > 1e-8 ? input.normalOS : float3(0, 1, 0);
                output.positionDamage = GetHullDamagePosition(input.positionOS.xyz);
                output.normalPattern = HullDamageWorldToPatternDir(TransformObjectToWorldNormal(normalOS));
                output.userValue = unity_RendererUserValue;
                return output;
            }

            // 1 = lit, 0 = dark: the blink of this cell. hash: the cell's random number, 0..1.
            half GetLightBlink(uint userValue, float hash)
            {
                bool off = (userValue & LIGHT_OFF_FLAG) != 0u;
                uint startTicks = ((userValue >> LIGHT_LOW_TICKS_SHIFT) & LIGHT_LOW_TICKS_MASK)
                    | ((userValue >> LIGHT_HIGH_TICKS_SHIFT) << LIGHT_LOW_TICKS_BITS);
                if (startTicks == 0u)
                    return off ? 0.0h : 1.0h;

                uint nowTicks = (uint)(_Time.y * LIGHT_TICKS_PER_SECOND) & LIGHT_TICK_MASK;
                float elapsed = (float)((nowTicks - startTicks) & LIGHT_TICK_MASK) / LIGHT_TICKS_PER_SECOND;
                float progress = saturate(elapsed / (off ? LIGHT_BLINK_OUT_SECONDS : LIGHT_BLINK_ON_SECONDS));
                // Blink-on: a cell comes back once progress passes 1 - hash, so a reversal mid-blink
                // (back-dated in ShipLightUserValue) keeps exactly the cells that are lit.
                if (!off)
                    return progress > 1.0 - hash ? 1.0h : 0.0h;

                // Blink-out: dark once progress passes hash; flickers just before the cut.
                if (progress > hash)
                    return 0.0h;
                if (progress > hash - LIGHT_FLICKER_SHARE)
                    return frac(_Time.y * LIGHT_FLICKER_RATE + hash * 7.31) < 0.5 ? 1.0h : 0.2h;
                return 1.0h;
            }

            half4 ShipLightOverlayFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                #if defined(LOD_FADE_CROSSFADE)
                    LODFadeCrossFade(input.positionCS);
                #endif

                // Derivatives first: they are only valid outside the branches.
                float footprint = GetHullDamageFootprint(input.positionDamage);

                half4 texColor = SAMPLE_TEXTURE2D_BIAS(_BaseMap, sampler_BaseMap, input.uv, _MipBias);
                half3 color = texColor.rgb * _BaseColor.rgb;
                half alpha = lerp(1.0h, texColor.a, _UseTextureAlpha) * _BaseColor.a;

                int2 uvCell = (int2)floor(input.uv * LIGHT_CELLS_PER_UV);
                int3 lightCell = (int3)floor(input.positionDamage / LIGHT_CELL_SIZE) + int3(uvCell * int2(131, 197), 0);
                float hash = (float)HullDamageActivationHash(lightCell) * HULL_DAMAGE_UINT_TO_UNIT;
                color *= GetLightBlink(input.userValue, hash);

                // Same marks as the hull under the light; level is constant per draw, so undamaged units skip it.
                half level = (half)(((input.userValue >> HULL_DAMAGE_LEVEL_SHIFT) & HULL_DAMAGE_LEVEL_MASK)
                    / HULL_DAMAGE_MAX_LEVEL);
                UNITY_BRANCH
                if (level > 0.0h)
                {
                    color *= 1.0h - GetHullDamageSootAmount(input.positionDamage, normalize(input.normalPattern),
                        level, footprint);
                }

                // Additive: fog fades the light toward black, not toward the fog color.
                color = MixFogColor(color, half3(0, 0, 0), input.fogFactor);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}
