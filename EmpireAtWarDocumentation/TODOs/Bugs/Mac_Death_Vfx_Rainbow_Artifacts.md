---
category: Bugs
status: blocked
created: 2026-11-29
---
# Mac Death VFX Rainbow Artifacts

## Goal

- Remove rainbow-coloured artifacts seen on Mac on ship explosions or wrecks.
- Windows does not show them.

## Status

- **Blocked:** needs a Mac screenshot. No Mac hardware available to the agent; cause not found by reading source on Windows (2026-11-29).
- No code changed. No tests run.

## Needed From User

1. Screenshot (or short video) of the artifact on Mac.
2. Shape: coloured fringes around the blast / solid coloured blocks or squares / sparkling pixels on the wreck hull.
3. Mac chip: Apple Silicon (M1+) or Intel.
4. Quality preset in game settings (`URP-Low` … `URP-Ultra`).
5. Timing: only at the moment of death (~2.4 s shockwave), or the whole wreck lifetime.

## Suspects

Three effects run when a ship dies. All three read as platform-equal in source; ranked by likelihood.

### 1. Shockwave refraction

- Files: `Assets/Art/Shaders/Vfx/ShockwaveRefraction.shader`, `ShockwaveRefractionPass.cs`, `ShockwaveRefractionFeature.cs`, `ShockwaveView.cs`.
- Only effect that splits R/G/B on purpose: `_Chromatic` 0.1 in `UnitShockwave.mat` → three samples at different offsets.
- Half-res copy of the frame after transparents → `_ShockwaveSceneColor`. HDR fireball pixels sampled per channel → pure red/green/blue blobs, bloom amplifies them.
- Known on Windows: strength 0.3 / chromatic 0.3 → rainbow streaks ([[Rules/BATTLE_PERFORMANCE_GUIDELINES#Death shockwave refraction · 2026-11-25]]).
- Checked, no fault found: UV flip (`_ProjectionParams.x`; D3D and Metal both UV-top), `clip` before `sqrt`, copy writes the whole target, MSAA 1 on all HDR presets.
- Unverified: copy/draw pass behaviour on Apple tile-based GPUs (load/store of colour and depth between the two passes).

### 2. Wreck hull

- Files: `Assets/Art/Shaders/Units/ShipWreck.shader`, `ShipWreckForwardPass.hlsl`, `ShipWreckDeformation.hlsl`, `ShipHullDamage.hlsl`.
- Wreck-only paths: `Cull Off` with flipped back-face normals, HDR `_WreckHeatColor` / `_WreckDissolveEdgeColor`, hull damage at level 1 on every pixel.
- NaN theory: D3D `saturate(NaN)` → 0, Metal may keep NaN → HDR buffer → bloom spreads coloured blocks. No NaN source found: `normalize`, `pow`, `sqrt` inputs all guarded.
- `half` theory: Apple Silicon may run `half` as real 16-bit (not confirmed for this Unity version). No value above 65,504 found in `half` variables.
- Depth theory: DepthOnly/DepthNormals passes repeat the vertex deformation; Metal fast-math could give slightly different positions than the forward pass → speckled holes if depth priming is on. Depth priming setting not checked.

### 3. Explosion particles

- `CinematicExplosion2.mat`, `CinematicSmoke1.mat`, `HardpointExplosionFire.mat`: stock URP particle shader, `_SOFTPARTICLES_ON`, `_FADING_ON`, emission ≈ 12.
- `ParticleLegacyUnlit.shader`: soft particles read `_CameraDepthTexture`.
- Flipbook mipmaps were enabled 2026-11-26 (`Explosion1/2_EmissiveScattering`, `SmokeMask`) → frame bleed at small mips is possible, but not Mac-specific.

## Next Steps

1. Get the screenshot and answers above → pick the suspect.
2. If still unclear: add a temporary cheat/dev toggle that skips the shockwave in `UnitExplosionService.Spawn` → user tests on Mac. Rainbow gone → suspect 1.
3. Suspect 1 → try `_Chromatic` 0 on Mac first; then clamp sampled scene colour before the split.
4. Suspect 2 → sanitize NaN before `UniversalFragmentPBR` output; check depth priming on the three renderers.
5. Verify on Mac (user), then record the fix in `Rules/BATTLE_PERFORMANCE_GUIDELINES`.

## Edge Cases

- `URP-Performant`: HDR off, MSAA 2 → different camera target format; note if the artifact appears only there.
- Shockwave is skipped in fog and above 8 active waves → artifact that persists without a wave points to suspects 2 or 3.
