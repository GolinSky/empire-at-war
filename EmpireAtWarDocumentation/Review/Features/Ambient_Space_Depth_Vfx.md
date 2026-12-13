---
category: Features
status: review
acceptance: pending-user
created: 2026-12-05
updated: 2026-12-05
---
# Ambient Space Depth VFX

## Goal

- Show the depth of empty space: smoother dust, small rocks, junk, deep parallax layer.
- Asteroid fields get drifting pebbles, dust haze and tilted rings.
- Firing ships leave dirty dust. All cheap, fixed budgets, no noise for the player.

## Outcome (2026-12-05)

- Code and assets complete; compile clean. Only in-game visual acceptance left → [[TODOs/User_Acceptance_Queue#Ambient Space Depth VFX]].
- Verification (EditMode, standard, explicit off): `MapSpaceDustTests` 7/7, `AsteroidFieldAmbienceTests` 5/5, `UnitFiringHazeTests` 6/6, `SerializedReferenceTests` 2/2, `MapDecorationTests` 8/8, `DependencyDirectionTests` 4/4, `BattleScopeTickOrderSnapshotTests` 3/3, `RealEntityCompositionTests` 47/47.
- Not done: no Play Mode / battle capture (agent rule); no FPS measurement.

## Follow-up 2026-12-05 (user feedback)

- Fog wisps all had one shape (shared 128 px texture, fixed 0.3 aspect) → procedural `FogMask` in `AmbientCards.hlsl`: domain-warped two-octave value noise per card, slowly evolving. Also used by field haze.
- Per map tile (`Hash42` of wrapped tile + card seed): fog 28% hidden, opacity ×0.45–1.25, scale ×0.5–1 (never grows past the 600 bounds limit), aspect 0.2–0.65, rotation; rocks/junk 30% hidden, scale ×0.7–1. Map-scale `ValueNoise` (2600 u) makes cloudy and clear regions.
- Fog cards 150 → 180 (≈130 visible); pocket weight continuous.
- Junk flakes spun up to 0.6 rad/s → 0.015–0.06; dust pebbles 0.02–0.12; field pebbles 0.02–0.12, orbit radius clamp 40. Junk glint now time-based (`GlintPhase`, ~25 s), not tied to spin.
- `MapSpaceDustTests` 7/7, `AsteroidFieldAmbienceTests` 5/5.

## Follow-up 2 · 2026-12-05 (user feedback)

- Fog too opaque → `MapSpaceDust.mat` alpha ÷2.5: `_WispColor.a` 0.04 → 0.016, `_PocketColor.a` 0.24 → 0.095.
- Field decor barely visible. Cause: real volumes are small (radius avg 77–108, min 59), so `r²/900` gave 5–12 pebbles; half the fields are single clusters (extent 68–90) → no haze (needed r ≥ 90), no ring (needed extent ≥ 220); grains faded out at 900–1600 while zoom reaches 1974; pebbles 2.5–9 u ≈ 2–6 px.
- Fix (`AsteroidFieldAmbienceMesh`): density 1/140, ≤ 120 pebbles/volume, grains ×1.2; pebbles 4–14, grains 1.5–3.5; haze r ≥ 50, ≤ 220; rings extent 60–1100, ≤ 32, 0.4 cards/u; rings built first, swarm gets the remaining budget; cap 6000 → 16000 (16-bit indices). Shader grain far fade → 1800/2800. `_HazeColor.a` 0.08 → 0.12.
- Cards (seed 7919): Small 1324 → 5791, Medium 3973 → 15818, Large 4667 → 15572.
- `AsteroidFieldAmbienceTests` 5/5, `MapSpaceDustTests` 7/7.
- Cinema-mode stars ended: `SkirmishVfx.prefab` stars were 2 particle bursts (`StarVfx` 12,740 + `BrightStars` 118) on a flat box 252k × 182k, 100k below the map → none above the horizon; edge at 34° (+Z), 38° (±X), 73° (−Z) below it.
- Fix: `Editor/Rendering/StarSphereMeshBuilder` (menu `Empire At War/Rendering/Rebuild Star Sphere`) bakes `Art/Models/Vfx/StarSphere.asset` (30,000 fine r 80–250 + 300 bright r 450–1000, uniform sphere, 121,200 verts, 32-bit indices) and replaces both emitters with one `StarVfx` MeshRenderer (shadows/probes off, `ForceNoMotion`). `NebulaStars.shader` now billboards each star on a sphere of `_Radius` 100000 centered on the camera (no parallax, inside 200k far clip), min radius `_MinPixelRadius` 1.25 px with energy-preserving dim. One draw, no per-frame CPU (old particles rebuilt billboards every frame).
- `Tools/Nebula/BuildNebula.BuildStars` now calls the builder; README updated. `MatchNebulaTests` star test → `Stars_FillTheWholeSkyAsOneStaticMesh` (every sky octant within ±20%). 3/3 pass.

## Map dust shape and Ice verification · 2026-12-13

- `MapSpaceDust.shader` uses rounded ellipses with soft, offset dense cores for all 10 biomes. Biome scale preserves approximate haze coverage. Authored tint, opacity and particle motion still apply.
- Per-pixel alpha dither (maximum span 0.017) breaks up 8-bit haze contours. The dust still uses the existing mesh and draw.
- Running Hoth skirmish → Ice, 500 u and 850 u camera heights, Cinematic HDR and Performant 8-bit. Dust gradients looked smooth. The lower-left background bands persisted with the dust renderer disabled.
- `MapSpaceDustTests` 8/8. Shader compiled with zero errors. Broader user acceptance gates remain open.

## Implementation

- [x] Map dust mesh rebuilt by `Editor/Rendering/MapSpaceDustMeshBuilder` (GUID kept): 150 fog (was 94, alpha ×0.78), 6500 specks (was 4096), 700 pebbles, 220 junk flakes, 1400 deep motes → 35,880 verts, one draw.
- [x] `MapSpaceDust.shader` kinds via shared `Art/Shaders/Vfx/AmbientCards.hlsl`; procedural pebble/junk shading (no new texture); per-card altitude focus; deep layer span ×1.75.
- [x] `AsteroidFieldAmbienceMesh` + `AsteroidFieldAmbience` (`Battle/Map/Environment`), `AsteroidFieldAmbience.shader/.mat/.prefab`; `BattleMapBuilder.fieldAmbience` configured with `layout.Fields`.
- [x] `SpaceJunk.asset`: bounds 0.7 → 0.95; MED 5–15 → 12–24; SML 5–15 → 22–38; height jitter 15 → 40/70/90. Placed: small maps 9–23 → 53–60, medium 43–52 → 74–97, large 52–73 → 85–99 (Atzerri/Tatooine, seeds 1/5).
- [x] `UnitFiringHaze` (ships, stations, platforms) → `FiringHazeService` (`IFiringHaze`, `IBattleResettable`) → `FiringHazeVfx` (`Prefabs/Vfx/FiringHaze.prefab`, smoke04_sheet 8×8 random frame, 160 particles max). Registered in `HealthRegistrations.RegisterEffectPools`, prefab on `BattleScope.firingHaze`.

## Important Values

- Field cards: ~5,800–15,800 on sample maps, cap 16000, built once at load. Rings for fields with extent 60–1100, ≤ 32 per map.
- Haze: ≥ 2.5 s per unit, ≤ 3 puffs/frame, ≥ 12 px, frustum; diameter `Size.x × 30` clamped 30–180; life 7–10 s; `maxParticleSize` 0.35.
- Fog card max size 600 (renderer billboard margin 1720 must cover the diagonal).

## Tuning Knobs

- Dust/rock/junk tints: `MapSpaceDust.mat` (`_PebbleColor`, `_JunkColor`, `_DeepColor`), `AsteroidFieldAmbience.mat`. Counts: constants in `MapSpaceDustMeshBuilder` → rerun the menu item.
- Haze colour/alpha: `FiringHaze.prefab` start colour; rate: `UnitFiringHaze.MIN_PUFF_INTERVAL`.

## Guidance Extraction

- [[Rules/BATTLE_PERFORMANCE_GUIDELINES#Ambient depth VFX · 2026-12-05]].

## User Gates

- Dust smoother, pebbles/junk/deep motes read as depth, not noise, when panning and zooming.
- Asteroid fields: pebbles, haze and rings look right; rings not distracting.
- Junk props: density and spread on Atzerri/NalHutta/Ryloth/Saleucami/Taris/Tatooine.
- Firing haze: visible around fighting ships, not hiding units; FPS unchanged in a large battle.
- Cinema stars: whole sky filled, no edge; top-down star look unchanged.
