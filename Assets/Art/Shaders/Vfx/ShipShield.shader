Shader "EmpireAtWar/Ship Shield"
{
    Properties
    {
        [HDR] _ShieldColor ("Color", Color) = (0.15, 0.65, 1, 0.65)
        _Brightness ("Brightness", Float) = 2
        _FadeDuration ("Fade Duration", Float) = 1.2
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "ShieldImpact"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            #define MAX_IMPACTS 8
            // Ring width, and how far a ring travels in one period, as fractions of the impact radius.
            #define WAVE_WIDTH_RATIO 0.3
            #define WAVE_REACH 1.5
            // A spot hit again keeps glowing and sends out one ring per period; a single hit sends one ring.
            #define RING_PERIOD 0.5
            #define GLOW_STRENGTH 0.6
            #define RING_STRENGTH 0.7
            // Boosted shell (shield-power ability): faint body + bands travelling bow to stern.
            #define BOOST_BASE_ALPHA 0.12
            #define BOOST_BAND_ALPHA 0.5
            #define BOOST_BAND_COUNT 3.0
            #define BOOST_BAND_PERIOD 1.8
            CBUFFER_START(UnityPerMaterial)
                half4 _ShieldColor;
                float _Brightness, _FadeDuration;
            CBUFFER_END
            // xyz: object-space contact point on the shell, w: time the spot appeared.
            float4 _Impacts[MAX_IMPACTS];
            // x: world-unit radius set from the hit's damage, y: time of the spot's latest hit.
            float4 _ImpactParams[MAX_IMPACTS];
            float _DisplacementRatio, _MaxDisplacement;
            int _ImpactCount;
            float _ShieldTime;
            float3 _ShieldAxes;
            // 0..1 fade of the boosted look; origin and length (object space) place the bands on the hull.
            float _BoostLevel;
            float3 _BoostOrigin;
            float _BoostLength;

            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 surfaceOS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
            };

            float EvaluateBoost(Varyings input)
            {
                // World-unit distance from a point past the bow, so bands are curved arcs across the shell.
                float along = length((input.surfaceOS - _BoostOrigin) * _ShieldAxes);
                float spacing = max(1.0, _BoostLength * _ShieldAxes.z) / BOOST_BAND_COUNT;
                float x = frac(along / spacing - _ShieldTime / BOOST_BAND_PERIOD);
                // Bright leading edge, soft trailing tail.
                float band = pow(x, 6.0) * (1.0 - smoothstep(0.9, 1.0, x));
                float shimmer = 0.8 + 0.2 * sin(dot(input.surfaceOS * _ShieldAxes, float3(0.21, 0.17, 0.05)) + _ShieldTime * 3.0);
                float3 viewDir = normalize(GetWorldSpaceViewDir(input.positionWS));
                float rim = 1.0 - saturate(abs(dot(normalize(input.normalWS), viewDir)));
                float body = BOOST_BASE_ALPHA * (0.4 + 0.6 * rim * rim);
                return (body + band * shimmer * BOOST_BAND_ALPHA) * _BoostLevel;
            }

            // Vertex ripple as before the contact-spot change: a signed wave that crosses WAVE_REACH radii over the
            // whole fade duration and dies out with it.
            float RippleWave(float distance, float radius, float age, float duration)
            {
                float phase = (distance - age * radius * WAVE_REACH / duration) / (radius * WAVE_WIDTH_RATIO);
                float envelope = 1.0 - smoothstep(0.0, 1.0, abs(phase));
                float reach = 1.0 - smoothstep(radius, radius * WAVE_REACH, distance);
                float fade = 1.0 - smoothstep(0.0, duration, age);
                return sin(phase * TWO_PI) * envelope * reach * fade;
            }

            // Sum of the waves of the latest released ring and the one before it, so a new ring never cuts off
            // the previous ripple mid-travel.
            float EvaluateRipple(float3 surface, int index)
            {
                float start = _Impacts[index].w;
                float lastHit = _ImpactParams[index].y;
                float sinceStart = max(0.0, _ShieldTime - start);
                float duration = max(0.001, _FadeDuration);
                float fadeIn = smoothstep(0.0, min(0.06, duration * 0.1), sinceStart);
                float radius = max(0.001, _ImpactParams[index].x);
                float distance = length((surface - _Impacts[index].xyz) * _ShieldAxes);
                float released = max(0.0, min(floor(sinceStart / RING_PERIOD), floor((lastHit - start) / RING_PERIOD)));
                float age = sinceStart - released * RING_PERIOD;
                float wave = RippleWave(distance, radius, age, duration);
                if (released >= 1.0) wave += RippleWave(distance, radius, age + RING_PERIOD, duration);
                return wave * fadeIn;
            }

            void EvaluateImpact(float3 surface, int index, out float glow, out float ring)
            {
                float start = _Impacts[index].w;
                float lastHit = _ImpactParams[index].y;
                float sinceStart = max(0.0, _ShieldTime - start);
                float sinceHit = max(0.0, _ShieldTime - lastHit);
                float duration = max(0.001, _FadeDuration);
                float fadeIn = smoothstep(0.0, min(0.06, duration * 0.1), sinceStart);
                // Steady while hits keep landing, fades over the duration after the last one.
                float fade = (1.0 - smoothstep(0.0, duration, sinceHit)) * fadeIn;
                float radius = max(0.001, _ImpactParams[index].x);
                // Straight-line distance in world units; the shell is tight, so it stays close to the surface path.
                float distance = length((surface - _Impacts[index].xyz) * _ShieldAxes);
                glow = (1.0 - smoothstep(0.0, radius, distance)) * fade;
                // Latest ring released at or before the last hit; no new rings once hits stop.
                float released = min(floor(sinceStart / RING_PERIOD), floor((lastHit - start) / RING_PERIOD));
                float age = sinceStart - max(0.0, released) * RING_PERIOD;
                float phase = (distance - age * radius * WAVE_REACH / RING_PERIOD) / (radius * WAVE_WIDTH_RATIO);
                float reach = 1.0 - smoothstep(radius, radius * WAVE_REACH, distance);
                // One soft crest per ring; it starts at RING_STRENGTH and fades out as it travels.
                float crest = saturate(cos(phase * PI));
                crest *= crest * step(abs(phase), 0.5);
                float remaining = 1.0 - saturate(age / RING_PERIOD);
                ring = crest * remaining * remaining * RING_STRENGTH * reach * fadeIn;
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.surfaceOS = input.positionOS;
                float displacement = 0.0;
                for (int i = 0; i < _ImpactCount; i++)
                {
                    displacement += EvaluateRipple(output.surfaceOS, i) * _ImpactParams[i].x * _DisplacementRatio;
                }
                float3 positionWS = TransformObjectToWorld(input.positionOS);
                positionWS += TransformObjectToWorldNormal(input.normalOS) * clamp(displacement, -_MaxDisplacement, _MaxDisplacement);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.positionWS = positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // Soft union for glows and max for rings, so overlapping spots never saturate into a blob.
                float uncovered = 1.0;
                float rings = 0.0;
                float3 surface = input.surfaceOS;
                for (int i = 0; i < _ImpactCount; i++)
                {
                    float glow, ring;
                    EvaluateImpact(surface, i, glow, ring);
                    uncovered *= 1.0 - glow;
                    rings = max(rings, ring);
                }
                float visibility = (1.0 - uncovered) * GLOW_STRENGTH + rings;
                if (_BoostLevel > 0.0) visibility += EvaluateBoost(input);
                return half4(_ShieldColor.rgb * _Brightness, saturate(visibility * _ShieldColor.a));
            }
            ENDHLSL
        }
    }
}
