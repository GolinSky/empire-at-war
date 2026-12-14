#ifndef EMPIRE_AMBIENT_CARDS_INCLUDED
#define EMPIRE_AMBIENT_CARDS_INCLUDED

// Card kinds shared by the map dust field and the asteroid field ambience.
#define CARD_SPECK 0
#define CARD_FOG 1
#define CARD_PEBBLE 2
#define CARD_JUNK 3
#define CARD_DEEP 4

float Hash12(float2 p)
{
    float3 p3 = frac(float3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.x + p3.y) * p3.z);
}

float4 Hash42(float2 p)
{
    float4 p4 = frac(float4(p.xyxy) * float4(0.1031, 0.1030, 0.0973, 0.1099));
    p4 += dot(p4, p4.wzxy + 33.33);
    return frac((p4.xxyz + p4.yzzw) * p4.zywx);
}

float ValueNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = p - i;
    float2 u = f * f * (3 - 2 * f);
    float a = Hash12(i);
    float b = Hash12(i + float2(1, 0));
    float c = Hash12(i + float2(0, 1));
    float d = Hash12(i + float2(1, 1));
    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}

// Unique, slowly evolving wisp per card: domain-warped two-octave value noise inside a soft falloff.
half FogMask(float2 uv, float variation)
{
    float2 p = uv * 2 - 1;
    float seed = variation * 97.0;
    float drift = _Time.y * 0.015;
    float2 warp = float2(ValueNoise(p * 1.6 + seed + drift), ValueNoise(p * 1.6 + seed + float2(5.2, 1.3) - drift)) - 0.5;
    float2 q = p + warp * 0.9;
    float noise = ValueNoise(q * 2.4 + seed * 0.37) * 0.6 + ValueNoise(q * 5.3 - seed * 0.53 + drift) * 0.4;
    float density = saturate(1 - length(q)) * noise * 1.7;
    // Never reaches the quad border, whatever the warp did.
    half border = 1 - smoothstep(0.7, 1.0, length(p));
    return smoothstep(0.05, 0.85, density) * border;
}

// Glints follow time, not spin speed, so slowly tumbling junk still catches the sun now and then.
float GlintPhase(float variation)
{
    return _Time.y * 0.25 + variation * 40;
}

// Light direction in the card's own rotated frame (xy) plus its view-facing part (z),
// so the fragment shades the procedural silhouette without per-pixel matrix work.
float3 CardLight(float sinRotation, float cosRotation)
{
    float3 lightView = mul((float3x3)UNITY_MATRIX_V, _MainLightPosition.xyz);
    return float3(cosRotation * lightView.x + sinRotation * lightView.y,
        -sinRotation * lightView.x + cosRotation * lightView.y, lightView.z);
}

// Small tumbling rock: lumpy outline, sphere-like normal, wrapped sun light. Returns rgb + coverage.
half4 PebbleColor(float2 uv, float variation, float3 light, half3 tint)
{
    float2 p = uv * 2 - 1;
    float radius = length(p);
    float angle = atan2(p.y, p.x);
    float edge = 0.74 + 0.11 * sin(3 * angle + variation * 6.28) + 0.06 * sin(5 * angle + variation * 17.0);
    half coverage = 1 - smoothstep(edge - 0.14, edge, radius);
    float3 normal = float3(p / max(edge, 0.01), 0);
    normal.z = sqrt(saturate(1 - dot(normal.xy, normal.xy)));
    half lit = saturate(dot(normal, light) * 0.6 + 0.4);
    // Pitted surface: cheap value-noise-like modulation keeps rocks from reading as flat discs.
    half pits = 0.85 + 0.15 * sin(p.x * 9 + variation * 31) * sin(p.y * 7 - variation * 23);
    return half4(tint * (0.25 + 0.95 * lit) * pits, coverage);
}

// Bent hull plate: chipped rectangle, flat shade with a brief sun glint every ~25 s (glintPhase from GlintPhase).
half4 JunkColor(float2 uv, float variation, float glintPhase, half3 tint)
{
    float2 p = uv * 2 - 1;
    float plate = max(abs(p.x) / 0.9, abs(p.y + 0.15 * p.x * p.x) / 0.42);
    // One clipped corner per card makes the silhouette irregular.
    float chip = (p.x * (variation > 0.5 ? 1 : -1) + p.y) / 1.05;
    half coverage = (1 - smoothstep(0.82, 1.0, plate)) * (1 - smoothstep(0.82, 1.0, chip));
    half glint = pow(saturate(sin(glintPhase)), 24);
    half ribs = 0.85 + 0.15 * step(0.5, frac(p.x * 3 + variation));
    return half4(tint * ribs * (0.55 + 2.2 * glint), coverage);
}

float SceneEyeDepthAtUV(float2 screenUV)
{
    float rawDepth = SampleSceneDepth(screenUV);
    return IsPerspectiveProjection() ? LinearEyeDepth(rawDepth, _ZBufferParams) : LinearDepthToEyeDepth(rawDepth);
}

float SceneEyeDepth(float4 positionCS)
{
    return SceneEyeDepthAtUV(GetNormalizedScreenSpaceUV(positionCS));
}

// masks: dust (R) and wisp (G) texture channels; softFade: 0..1 fade against scene depth.
half4 CardFragment(int kind, float2 uv, half4 color, float3 light, float2 variation, half2 masks, half softFade)
{
    half4 result = half4(color.rgb, color.a * (kind == CARD_FOG ? FogMask(uv, variation.x) : masks.r));
    if (kind == CARD_PEBBLE)
    {
        result = PebbleColor(uv, variation.x, light, color.rgb);
        result.a *= color.a;
    }
    else if (kind == CARD_JUNK)
    {
        result = JunkColor(uv, variation.x, variation.y, color.rgb);
        result.a *= color.a;
    }
    result.a *= softFade;
    return result;
}

#endif
