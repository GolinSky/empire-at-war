#ifndef EMPIRE_SUN_SCATTER_INCLUDED
#define EMPIRE_SUN_SCATTER_INCLUDED

// Forward scattering of the main light (the sun) by dust: dust brightens toward the sun's hue when the view
// looks toward the sun. It never dims: the battle sun shines from above and the RTS camera looks down, so most
// views face away from the sun, and the faint map dust vanished when back-scatter darkened it.
// Shared by every near-field dust shader. Needs URP Core.hlsl (_MainLightPosition, _MainLightColor).

#define SUN_SCATTER_ANISOTROPY 0.45
// View-sun cosine of the usual RTS view (camera pitched down, sun 30° above the plane): phase 1 here.
#define SUN_SCATTER_REFERENCE_COS -0.4
#define SUN_SCATTER_MAX 3.0

// Henyey-Greenstein phase relative to the usual RTS view. viewDirWS: normalized camera → point direction.
half SunPhase(float3 viewDirWS)
{
    const float g = SUN_SCATTER_ANISOTROPY;
    float cosAngle = dot(viewDirWS, _MainLightPosition.xyz);
    float ratio = (1 + g * g - 2 * g * SUN_SCATTER_REFERENCE_COS) / (1 + g * g - 2 * g * cosAngle);
    return min(SUN_SCATTER_MAX, ratio * sqrt(ratio));
}

// Multiplier for dust color: 1 (unchanged) away from the sun, plus sun-hued light toward it. strength 0 = off.
// Only the sun's hue is used, so light intensity changes never blow the dust out.
half3 SunScatterTint(float3 viewDirWS, half strength)
{
    half3 sun = _MainLightColor.rgb;
    half3 sunHue = sun / max(max(sun.r, max(sun.g, sun.b)), 1e-4);
    return 1 + sunHue * (strength * max(SunPhase(viewDirWS) - 1, 0));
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
