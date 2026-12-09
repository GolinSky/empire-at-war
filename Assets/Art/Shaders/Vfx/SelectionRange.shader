Shader "EmpireAtWar/Vfx/SelectionRange"
{
    Properties
    {
        _BaseColor ("Range Color", Color) = (0.40, 0.87, 0.70, 0.85)
        [Enum(Repair, 0, Sensor Jamming, 1, Gravity Well, 2)] _RangeSymbol ("Range Symbol", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-100" "RenderPipeline" = "UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        ZTest LEqual
        Cull Off

        Pass
        {
            Name "SelectionRange"
            Tags { "LightMode" = "UniversalForward" }

            // Match the capture zones' hull masking when the plane intersects a ship.
            Stencil
            {
                Ref 4
                ReadMask 4
                WriteMask 0
                Comp NotEqual
            }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 positionXZ : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _RangeSymbol;
            CBUFFER_END

            static const float SYMBOL_RADIUS = 0.865;
            static const float SYMBOL_HALF_WIDTH = 0.043;
            static const float SYMBOL_STROKE = 0.007;

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.positionXZ = input.positionOS.xz;
                return output;
            }

            float SegmentDistanceSquared(float2 samplePosition, float2 start, float2 end)
            {
                float2 segment = end - start;
                float2 offset = samplePosition - start;
                offset -= segment * saturate(dot(offset, segment) / dot(segment, segment));
                return dot(offset, offset);
            }

            float2 SymbolPosition(float2 position)
            {
                if (_RangeSymbol < 1.5)
                {
                    // Four symbols spaced diagonally around the ring.
                    float2 center = (2.0 * step(0, position) - 1.0) * (SYMBOL_RADIUS * 0.707107);
                    return position - center;
                }

                // Fold to the first octant. The local y axis points inward.
                float2 octant = abs(position);
                if (octant.y > octant.x) octant = octant.yx;
                float2 outward = float2(0.923880, 0.382683);
                float2 tangent = float2(-outward.y, outward.x);
                return float2(dot(octant, tangent), SYMBOL_RADIUS - dot(octant, outward));
            }

            float SymbolDistance(float2 position)
            {
                const float width = SYMBOL_HALF_WIDTH;
                float distanceSquared;
                if (_RangeSymbol < 0.5)
                {
                    distanceSquared = min(
                        SegmentDistanceSquared(position, float2(-width, 0), float2(width, 0)),
                        SegmentDistanceSquared(position, float2(0, -width), float2(0, width)));
                }
                else if (_RangeSymbol < 1.5)
                {
                    float2 left = float2(-0.024, 0);
                    float2 peak = float2(-0.011, 0.029);
                    float2 trough = float2(0.012, -0.029);
                    float2 right = float2(0.026, 0);
                    distanceSquared = SegmentDistanceSquared(position, float2(-width, 0), left);
                    distanceSquared = min(distanceSquared, SegmentDistanceSquared(position, left, peak));
                    distanceSquared = min(distanceSquared, SegmentDistanceSquared(position, peak, trough));
                    distanceSquared = min(distanceSquared, SegmentDistanceSquared(position, trough, right));
                    distanceSquared = min(distanceSquared,
                        SegmentDistanceSquared(position, right, float2(width, 0)));
                }
                else
                {
                    position.x = abs(position.x);
                    distanceSquared = min(
                        SegmentDistanceSquared(position, float2(width, -0.032), float2(0, 0)),
                        SegmentDistanceSquared(position, float2(width, -0.001), float2(0, 0.031)));
                }

                return sqrt(distanceSquared);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float radius = length(input.positionXZ);
                float pixelWidth = max(fwidth(radius), 0.001);
                half fade = smoothstep(0.79, 1.0, radius);
                half edge = 1.0 - smoothstep(1.0 - pixelWidth, 1.0, radius);
                half rim = smoothstep(0.986 - pixelWidth, 0.986, radius);
                half baseAlpha = _BaseColor.a * edge * max(fade * 0.26, rim * 0.67);

                float2 positionWidth = fwidth(input.positionXZ);
                float aa = max(max(positionWidth.x, positionWidth.y) * 0.5, 0.001);
                half symbolVisibility = 1.0 - smoothstep(0.014, 0.025, aa);
                [branch] if (abs(radius - SYMBOL_RADIUS) < 0.09 && symbolVisibility > 0)
                {
                    float2 localPosition = SymbolPosition(input.positionXZ);
                    [branch] if (max(abs(localPosition.x), abs(localPosition.y)) < 0.085)
                    {
                        float symbolDistance = SymbolDistance(localPosition);
                        float stroke = max(SYMBOL_STROKE, aa * 0.75);
                        half glyph = 1.0 - smoothstep(stroke - aa, stroke + aa, symbolDistance);
                        half outline = 1.0 - smoothstep(stroke + 0.008 - aa, stroke + 0.008 + aa, symbolDistance);
                        half glyphAlpha = glyph * symbolVisibility * _BaseColor.a;
                        half outlineAlpha = outline * symbolVisibility * 0.72 * (1.0 - glyphAlpha);
                        half ringAlpha = baseAlpha * (1.0 - glyphAlpha - outlineAlpha);
                        half alpha = glyphAlpha + outlineAlpha + ringAlpha;
                        half3 glyphColor = lerp(_BaseColor.rgb, 1.0, 0.42);
                        half3 color = glyphColor * glyphAlpha + half3(0.006, 0.011, 0.02) * outlineAlpha
                            + _BaseColor.rgb * ringAlpha;
                        return half4(color / max(alpha, 0.001), alpha);
                    }
                }

                return half4(_BaseColor.rgb, baseAlpha);
            }
            ENDHLSL
        }
    }
}
