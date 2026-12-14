---
category: Features
status: todo
created: 2026-12-14
---
# Volumetric Map Dust

## Goal

- Replace the map dust **clouds** with a real 3D dust volume: depth, parallax, dust-like wispy shape, sun-lit with self-shadowing.
- Keep specks, pebbles, junk and deep motes as they are (`MapSpaceDust` particle kinds 0, 2, 3, 4).
- User (2026-12-14): current clouds "not volumetric, no depth, random shape, not like dust".

## Decision

- Chosen: screen-space raymarch of a thin dust slab through a baked tiling 3D noise texture, at half resolution, composited with depth-aware upsampling. Why: true depth and parallax; ships and planets hide it naturally; sun in-scattering gives god light without a separate smear pass.
- Reuse: raymarch, dither and transmission loop from `NebulaBillowVolume.shader` (R density, G/B precomputed optical depth); phase from `SunScatter.hlsl` `SunPhase`.
- Avoid: more/bigger billboard cards (still flat, current problem); per-card sphere-traced impostors (no shared volume, seams between cards); full-res raymarch (cost).

## Current State (2026-12-14)

- Clouds = 180 `CARD_FOG` billboards in `MapSpaceDust.asset` (36,000 verts total, one draw). Sizes 210–450 u wisps, 570–900 u pockets; `RoundedCloudMask` + `FogMask` 2D noise per card → round random blobs, no parallax.
- `BILLBOARD_MARGIN` 2560 sized for 900 u fog cards → shrinks back once cards are gone.
- Sun lighting today: `SunScatter.hlsl` (vertex tint) + `DustLightShaftsFeature` (High Fidelity renderer, quarter-res smear) → [[Review/Features/Dust_Sun_God_Light]].
- Battle sun: `SceneContext` `BattleAtmosphere.sun`, fixed rotation (30°, 290°); per-biome color/intensity only. Altitude range `heightRange` −650…180 u. Map 9000² + edge margin 1500 (`BattleMapBuilder` → `MapSpaceDust.Configure`).
- Biome tint: `PlanetAtmosphere.DustHaze` → `_WispColor`/`_PocketColor` via `MapSpaceDust.ApplyAtmosphere`.

## Design

- Volume: horizontal slab over map bounds, altitude −650…180 u (830 u), density fades at slab top/bottom and over the 1500 u edge margin.
- Shape: domain-warped FBM with billow + ridged octaves, stretched ~3:1 along one drift direction → streamers and filaments, not blobs. Map-scale low-frequency mask → clear lanes vs dense banks.
- Noise texture: baked once (editor menu, like `MapSpaceDustMeshBuilder`), tiling, ~128×32×128 RG8 (R density, G optical depth toward the fixed sun). One tile ≈ 2400 u horizontal. Slow drift via UV offset in time.
- Lighting per sample: `exp(−sunDepth × absorption)` self-shadow + `SunPhase` forward scatter × sun hue + biome `DustHaze` ambient. Optional: main-light shadow map → ships cut real shadow shafts.
- Render: `MapDustVolumeFeature` (Platform/Graphics/Environment), `BeforeRenderingTransparents` → half-res raymarch (ray clipped to slab and scene depth) → bilateral upsample → blend over camera color. Lasers, engines and UI draw on top.
- Steps by quality: High Fidelity 16, Ultra/Cinematic 24; jitter + temporal-free dither (no TAA dependency).

## Phases

1. Prototype look (no game wiring): bake noise, raymarch shader, offscreen preview renders (battle sun, pitch 50°, distances 550/1000/2000 u, 2 biomes) vs current cards. **Gate: user picks the look.**
2. Renderer feature on the High Fidelity renderer; dust-free regions, map edge fade, biome color, drift. Remove `CARD_FOG` from `MapSpaceDustMeshBuilder` (rebake), shrink `BILLBOARD_MARGIN`.
3. Lighting: self-shadow + phase; decide shadow-map ship shafts (Q2). Retire `DustLightShaftsFeature` if the volume covers the god light (Q3).
4. Low tiers per Q1 (Balanced/Low/Performant renderers).
5. Cost: `render_audit_capture` with/without the volume on Windows (Ultra + High Fidelity); user checks Mac (M2).
6. Tests + docs: `MapSpaceDustTests` (no fog kind, bounds), feature wiring test (renderer has feature + shader), `DependencyDirectionTests`; update [[Rules/BATTLE_PERFORMANCE_GUIDELINES]] `Ambient depth VFX`.

## User Decisions (2026-12-14)

- Q1 Performant/Low/Balanced → cheaper volume: quarter res, ~8 steps (same look on every tier).
- Q2 Ship shadows in the dust → yes, High Fidelity/Ultra/Cinematic only (main-light shadow map).
- Q3 `DustLightShaftsFeature` → remove once the volume lights itself (phase 3).
- Q4 Look → phase 1 renders both directional streamers and soft billowy banks side by side; user picks.

## Phase 1 Progress (2026-12-14)

- Built: `Editor/Rendering/MapDustVolumeTextureBuilder` (menu *Empire At War/Rendering/Rebuild Map Dust Volume Texture*) → `Assets/Art/Textures/Vfx/MapDustVolume.asset` (128×32×128 RG8, 2 MB text asset). R billows = Perlin-Worley, G filaments = ridged Perlin; each channel stretched 1st–99th percentile → 0–1 (raw billows sat in 0.5–0.7 → flat haze).
- `Assets/Art/Shaders/Vfx/MapDustVolume.shader` (prototype): box back faces raymarch the slab, `_LOOK_BILLOWS` / `_LOOK_STREAMERS` keywords, 24 steps, scene-depth clip, 2-tap sun optical depth, HG phase. Not wired into the game.
- Tuned defaults: tile 900 u (2400 u showed one cell per screen → uniform), coverage 0.28, density 0.9 / 100 u, stretch 5, sun 1.6, absorption 1.2, ambient 0.25.
- Preview: offscreen, battle sun from `SceneContext`, camera pitch 50° yaw 150°, distances 550/1000/2000 u, box hull stand-ins. Sheets `Logs/DustCompare/volume_b0_v3.png` (biome 0), `volume_b1_v3.png` (biome 1, desert). Columns: current cards | billows | streamers.
- Known: fine diagonal dither pattern at full res (phase 2 half-res + bilateral upsample should hide it); dust reads denser at 2000 u (longer grazing rays) → may need distance thinning; GPU cost unmeasured (full-res prototype).
- Gate passed 2026-12-14: user picked **C Streamers** (labeled sheets `Logs/DustCompare/labeled_b0_v3.png`, `labeled_b1_v3.png`). Phase 2 drops the billows look (`_LOOK_BILLOWS` keyword); the R channel stays as the warp and coverage source.

## Phase 2 Progress (2026-12-14)

- `MapDustVolume.shader`: streamers only (billows removed), LightMode `MapDustVolume`, steps from global `_MapDustSteps`, screen UV from a clip-space interpolant (valid at reduced resolution), far thinning `_FarThinning` (900 → 2400 u keeps 40%).
- `Platform/Graphics/Environment/MapDustVolumeFeature` + `MapDustVolumePass` (`BeforeRenderingTransparents`): RGBA16F target cleared → renderer list `MapDustVolume` → `Hidden/EmpireAtWar/MapDustVolumeComposite` (depth-aware: point-sample matching-depth texel at hull edges, else 4-tap tent over the low-res texels). Runs only while `MapSpaceDust.ActiveVolumeCount > 0` and the camera has post-processing.
- Renderers: High Fidelity (High Fidelity/Ultra/Cinematic) ÷2, 20 steps; Balanced (Balanced/Low) and Performant ÷4, 8 steps → Q1 (low tiers) covered here.
- `MapSpaceDust`: `volumeRenderer` child `DustVolume` (built-in cube, `MapDustVolume.mat`, shadows off, disabled until `Configure`). Slab = map bounds ± edge margin × `heightRange`; edge fade ≥ 600 u. `ApplyAtmosphere` → `_DustColor` = `DustHaze` rgb, `_DensityScale` = `DustHaze.a / 0.095`.
- Cloud cards removed: `MapSpaceDustMeshBuilder` no fog loop (35,280 verts, card layout reshuffled since the fog loop no longer consumes randoms); `MapSpaceDust.shader` fog code, `_WispColor`/`_PocketColor`/`_DustBiome` and its `DustLightShafts` pass removed; `BILLBOARD_MARGIN` 2560 → 64.
- Verified: compile 0 errors; offscreen render through the real path (prefab → `Configure` → `ApplyAtmosphere` → feature) on High Fidelity and Performant at 550/1000/2000 u (`Logs/DustCompare/phase2_hf_b0_v2.png`, `phase2_timing_q0.png`); hull edges clean.
- Cost (Editor wall-clock with readback, 1920×1080, 30 frames, not a GPU capture): High Fidelity +1.2 ms, Performant +0.2 ms. Over the 1.0 ms target → reduce High Fidelity steps or measure properly in phase 5.
- Known: Performant shows a blocky dither at quarter res; `ActiveVolumeCount` is not decremented in Edit Mode (no `OnDisable` outside Play Mode) → feature may run with an empty list until the next domain reload; Edit Mode only.
- Tests: `MapSpaceDustTests` — no fog cards, volume binding, `Configure` slab, biome tint/density, every quality renderer has the feature; removed `_DustBiome` assert.
  - 2026-12-14 `Map` run 1: 154/156. Real bug: `BILLBOARD_MARGIN` 64 left deep motes (seed y down to −0.85 → −1355 u) outside the field bounds → culling. Fix: bounds stay centered on `heightRange` and extend down to `LOWEST_CARD_SEED` −0.85 (mirrors `MapSpaceDustMeshBuilder.DEEP_MIN_HEIGHT`). Biome tint test compared floats exactly → tolerance 1e-4.
  - Final `Map` run: 156/156 passed (one earlier attempt lost to a domain reload from another session; nothing ran).

## In-Game Feedback Fixes (2026-12-14)

- User screenshots: dust far too opaque, pixel pattern, decor nebula drawn over dust that is in front of it.
- Nebula order: `MatchNebula` volume/impostor (`SkirmishVolumetricNebulaClouds.prefab`, queue Transparent-440, `ZTest Always`) clips only against opaque depth → it painted over the dust composited before transparents. Fix: the upsample moved into the dust box's `UniversalForward` pass at Transparent-430 (after the nebula, before dust cards at -50 and lasers). `MapDustVolumeComposite.shader` deleted; `MapDustVolumePass` publishes `_MapDustVolumeTexture` + `_MapDustVolumeTexelSize` + `_MapDustVolumeWeight` = 1; `MapDustVolumeResetPass` (AfterRenderingTransparents) sets the weight to 0 so skipped cameras discard. URP `DrawObjectsPass` uses `UseAllGlobalTextures(true)` → the RG texture stays alive into the transparent pass.
- Density: material `_Density` 0.9 → 0.35, `_Coverage` 0.28 → 0.22, new `_MaxOpacity` 0.55 (premultiplied rescale) so ships stay readable. Offscreen previews ran much lighter than the game (lower camera pitch, denser biome haze) → tune from in-game screenshots, not previews.
- Pixel pattern: upsample averages four bilinear taps ±1 low-res texel (4×4 box) → the interleaved-gradient jitter cancels.
- Guard: `DustVolume_UpsamplesAfterTheDecorNebulaAndBeforeTheDustCards` (every nebula variant queue < dust volume queue < dust card queue). `MapSpaceDustTests` 13/13; full `Map` run 156/157 before that test's path fix. Concurrent test runs from another session interrupted two attempts.

## Important Values

- Slab 830 u thick × (9000 + 2 × 1500) u wide; half-res target; 16/24 steps; noise tile ≈ 2400 u.
- Budget target (assumption until measured): ≤ 1.0 ms GPU at 1440p half-res on Windows test machine.

## Edge Cases

- Camera inside the slab (cinema mode, low zoom) → ray starts at camera; near fade so the screen is not filled.
- Huge hulls (Executor 1,056 u radius) cross the slab → depth clip; bilateral upsample avoids halos at hull edges.
- Planets/background behind the slab → only dust in front of scene depth accumulates.
- Fog of war: dust stays visible (decor), same as today.
- Minimap/preview cameras: skipped (post-process-less cameras, as `DustLightShaftsFeature`).

## Files

- Existing: `Assets/Art/Shaders/Vfx/MapSpaceDust.shader`, `AmbientCards.hlsl`, `SunScatter.hlsl`, `NebulaBillowVolume.shader`; `Assets/Scripts/Battle/Map/Environment/MapSpaceDust.cs`; `Assets/Scripts/Editor/Rendering/MapSpaceDustMeshBuilder.cs`; `Assets/Scripts/Platform/Graphics/Environment/DustLightShafts*.cs`; `Assets/Settings/Render Pipelines/URP-*-Renderer.asset`.
- New (planned): `Assets/Art/Shaders/Vfx/MapDustVolume.shader`, baked `Assets/Art/Textures/Vfx/MapDustVolume.asset` (Texture3D), editor baker, `MapDustVolumeFeature` + pass.

## TODO

- [x] User answers Q1–Q4 (2026-12-14).
- [x] Phase 1 prototype: streamers + billows preview renders → user picked streamers (2026-12-14).
- [x] Phase 2: feature, prefab wiring, cloud cards removed, low tiers (Q1) — 2026-12-14. User in-game check pending.
- [x] Phase 3 (2026-12-14): ship shadows in dust (High Fidelity renderer `shipShadows` = true → global keyword `_MAP_DUST_SHIP_SHADOWS`; `MainLightRealtimeShadow(TransformWorldToShadowCoord(p))` per lit step; `_SURFACE_TYPE_TRANSPARENT` forces shadow-map sampling under screen-space shadows; pass declares `mainShadowsTexture`). `DustLightShaftsFeature`/`Pass`/`DustLightShafts.shader` deleted, removed from the High Fidelity renderer; asteroid ambience shafts pass, `ShaftScreenPosition`, `SceneEyeDepthAtUV` removed. Bug found: self-shadow term had an extra ×10 → dense dust got ~0 sunlight (flat grey, no shadow response); fixed, material `_SunStrength` 1.6 → 1.3 keeps the approved brightness (+~10%). Shadow sample verified with a debug render (shadow band under a 700 u hull); visible effect is mild because a ray crosses the whole slab. `Map` 157/157.
- [ ] Phase 5: proper GPU capture; trim High Fidelity steps if > 1.0 ms.
- [ ] Phase 6: run `Map` tests (on user request), update `BATTLE_PERFORMANCE_GUIDELINES`.
