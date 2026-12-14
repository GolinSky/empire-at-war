---
category: Features
status: review
acceptance: pending-user
created: 2026-12-14
---
# Dust Sun God Light

## Goal

- Near-field dust reacts to the sun: brighter and sun-tinted when looking toward it ("god light").
- Visible light shafts through dust on High Fidelity / Ultra / Cinematic.

## Decision

- A: shared forward scattering in every near-field dust shader. Why: ~0 cost, consistent look.
- C: URP renderer feature, directional smear toward the sun's screen point (parallel when the sun is off screen). Why: pitched RTS camera rarely sees the sun.
- Avoid: radial screen-space god rays from an on-screen sun point (sun almost never in view, full-screen pass for nothing).

## Implementation

- `Assets/Art/Shaders/Vfx/SunScatter.hlsl`: `SunPhase` = Henyey-Greenstein, g 0.45, normalized to 1 at view-sun cos −0.4 (usual RTS view), max 3; `SunScatterTint` = 1 + sunHue × strength × max(phase − 1, 0) → only brightens.
  - 2026-12-14 bug: first version normalized at 90° and dimmed back-scatter. Battle sun (`SceneContext` `BattleAtmosphere.sun`, rot 30°/290°) shines from above and the camera looks down → map dust 20–40% darker; user saw it as gone. Rule: dust sun lighting never dims.
  - Offscreen render after fix (sun from `SceneContext`, camera pitch 50°, 4 yaws): mean luminance ≥ unlit at every yaw; up to 2.1× lit pixels toward the sun.
- `_SunScatter` per material: map dust 0.6, asteroid haze/grains 0.6, hazard clouds 0.35. Pebbles/junk excluded (solid, already sun-lit).
- Each dust shader adds a `DustLightShafts` LightMode pass (`MapSpaceDust`, `AsteroidFieldAmbience` fog cards only; `NebulaHazardSphere` × `_ShaftWeight` 0.5). Occlusion: manual compare with the scene depth texture (`SceneEyeDepthAtUV`), since the shaft target has no depth.
- `Platform/Graphics/Environment/DustLightShaftsFeature` + `DustLightShaftsPass` (`BeforeRenderingPostProcessing`): quarter-res B10G11R11 dust → 32-tap smear (`Hidden/EmpireAtWar/DustLightShafts` pass 0) → additive composite (pass 1).
- Feature settings on `URP-HighFidelity-Renderer.asset`: intensity 1.2, length 0.35 screen heights, decay 0.96. Renderer is shared by High Fidelity, Ultra, Cinematic only.
- Skipped for cameras without post-processing (minimap), preview and reflection cameras, and when no main light.

- 2026-12-14 tune (user: effect not visible): map dust `_SunScatter` 0.6 → 1 (material); feature intensity 1.2 → 2.5; specks 0.6–1.8 → 1.5–4.5 u, deep motes 4–8 → 6–12 u (`MapSpaceDustMeshBuilder`, mesh rebaked, 36,000 verts). Fog unchanged (600 max = bounds margin).
  - Offscreen before/after (`Logs/DustCompare/before_after.png`, camera 550 u, pitch 50°): mean luminance toward sun 0.0007 → 0.0013, away 0.0009 → 0.0035 (shafts).
- 2026-12-14 user: the field mixes particle kinds; only clouds should grow. Speck/deep sizes reverted (0.6–1.8 / 4–8 u). Fog ×1.5: wisps 140–300 → 210–450 u, pockets 380–600 → 570–900 u; `MapSpaceDust.BILLBOARD_MARGIN` 1720 → 2560 (≥ 2 × 900 × √2). Scatter 1 and shaft intensity 2.5 kept.
  - Offscreen (`Logs/DustCompare/before_after_clouds.png`): mean luminance toward sun 0.0004 → 0.0026, away 0.0009 → 0.0070. Fog overdraw ×2.25 area per card; GPU cost unmeasured.

- 2026-12-14 bug (user screenshots): bright curved sheets with hard edges over the planet near hazard zones. Cause: `NebulaHazardSphere` fed the shafts (smear spread a halo past the GeoSphere silhouette) and its sun scatter brightened the shell. Fix: `NebulaHazardSphere.shader` reverted to its pre-feature version (no scatter, no `DustLightShafts` pass). Offscreen hazard render: shafts on = off. Rule: only soft-edged dust feeds the shafts; never hard-silhouette meshes.

## Verification

- 2026-12-14: C# compile 0 errors; all 4 shaders × 2 passes compile for D3D and Metal (vertex + fragment).
- Offscreen High Fidelity camera render in the Editor: no console errors/warnings. Visual result and GPU cost not checked (no Play Mode).
- Tests reviewed: `MapSpaceDustTests`, `AsteroidFieldAmbienceTests` assert shader names only → unchanged. Tests not run.

## Reusable guidance

- Added to [[Rules/BATTLE_PERFORMANCE_GUIDELINES]] → `Ambient depth VFX`.

## Superseded Parts (2026-12-14)

- `DustLightShaftsFeature`, its pass and `DustLightShafts.shader` deleted; the volumetric dust (phase 3) provides sun shafts and ship shadows → [[TODOs/Features/Volumetric_Map_Dust]]. Fog cards (and their bigger sizes) are gone; `SunScatter.hlsl` remains for map specks and asteroid ambience.
- Acceptance gate 2 (shafts on High+) is void; gate 1 (sun brightening) now applies to the volume + specks.

## Follow-up

- User (2026-12-14): the cloud cards themselves must be rebuilt as a volume → [[TODOs/Features/Volumetric_Map_Dust]]. That plan may retire `DustLightShaftsFeature` (its Q3).

## TODO

- [ ] User acceptance → [[TODOs/User_Acceptance_Queue#Dust Sun God Light]].
- [ ] Tune intensity/length/scatter strengths from in-game feedback.
