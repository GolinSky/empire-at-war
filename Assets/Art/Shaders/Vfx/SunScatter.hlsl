#ifndef EMPIRE_SUN_SCATTER_INCLUDED
#define EMPIRE_SUN_SCATTER_INCLUDED

// Forward scattering of the main light (the sun) by dust: dust brightens and takes the sun's hue when the view
// looks toward the sun, and dims when the sun is behind the camera. Shared by every near-field dust shader.
// Needs URP Core.hlsl (_MainLightPosition, _MainLightColor).

#define SUN_SCATTER_ANISOTROPY 0.45
#define SUN_SCATTER_MAX 3.0

// Henyey-Greenstein phase normalized to 1 at a 90° view-sun angle, so the side-lit RTS view keeps its old look.
// viewDirWS: normalized camera → point direction.
half SunPhase(float3 viewDirWS)
{
    const float g = SUN_SCATTER_ANISOTROPY;
    float cosAngle = dot(viewDirWS, _MainLightPosition.xyz);
    float ratio = (1 + g * g) / (1 + g * g - 2 * g * cosAngle);
    return min(SUN_SCATTER_MAX, ratio * sqrt(ratio));
}

// Multiplier for dust color. strength 0 = unlit look, 1 = fully sun-driven. Only the sun's hue is used:
// brightness comes from the phase, so light intensity changes never blow the dust out.
half3 SunScatterTint(float3 viewDirWS, half strength)
{
    half3 sun = _MainLightColor.rgb;
    half3 sunHue = sun / max(max(sun.r, max(sun.g, sun.b)), 1e-4);
    return lerp(half3(1, 1, 1), sunHue * SunPhase(viewDirWS), strength);
}

// --- Light shafts (DustLightShaftsFeature) ---
// Dust shaders add a "DustLightShafts" pass that writes sun-lit dust (premultiplied rgb) into a quarter-resolution
// target. That target has no depth buffer, so occlusion compares against the scene depth texture by hand.

// Resolution-independent screen position (xy / w = screen UV), valid in the quarter-resolution shaft target.
float4 ShaftScreenPosition(float4 positionCS)
{
    float4 screenPos = positionCS * 0.5;
    screenPos.xy = float2(screenPos.x, screenPos.y * _ProjectionParams.x) + screenPos.w;
    screenPos.zw = positionCS.zw;
    return screenPos;
}

// Vertices moved here are clipped: the card skips rasterization in the shaft pass.
#define SHAFT_CULLED_POSITION float4(2, 2, 2, 1)

#endif
