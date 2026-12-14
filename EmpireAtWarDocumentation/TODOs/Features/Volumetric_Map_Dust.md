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
- [x] Phase 5 (2026-12-14): GPU capture in Edit Mode (no Play Mode per user rule). Method: offscreen 1920×1080 camera rendered from `EditorApplication.update` (renders between Editor ticks return no GPU data), `Recorder.Get("Map Dust Volume").gpuElapsedNanoseconds`, median of 40 frames × 2 runs, 6 hull stand-ins, soft shadows. Only the pass's own marker reports GPU time in Edit Mode (`Inl_*` read 0); quarter res × 8 steps is below the recorder floor (reads 0).
  - Before optimizing (High Fidelity ÷2): 20 steps 1.45 ms at 1000 u, 1.50 at 550 u, 1.76 at 2000 u; 12 steps 1.09 ms. Upsample in transparents +0.07 ms.
  - Optimized `Density(p, detail)`: ALU fades first, then the bank (1 fetch) → early out; one coarse sun probe at 120 u × 200 without the fine octave (was 2 full probes). Lit step 12 → 7 fetches. 20 steps 0.57 ms (1000 u), 0.62 ms (2000 u); 14 steps 0.41 ms. Look unchanged (~10% dimmer = approved brightness).
  - High Fidelity steps 20 → 16: 0.38 ms at 1080p → ~0.68 ms + ~0.12 ms upsample ≈ 0.8 ms at 1440p (target ≤ 1.0 ms). Quarter res: 20 steps 0.16 ms; 8 steps (Balanced/Performant) below the floor (< ~0.1 ms) + 0.06 ms upsample.
  - Not measured: Mac/M2, real battle frame with ships and nebula (needs Play Mode). `Map` 157/157.
  - Correction (same day, repeated runs): the 0.38 ms reading for 16 steps was an outlier (below the 14-step reading; GPU clock state). Stable re-measurements: ÷2 16 steps 0.64–0.67 ms, ÷2 12 steps 0.50 ms, ÷3 16 steps 0.31 ms, ÷3 20 steps 0.37 ms. Take ≥ 2 runs per setting and compare only within one session.
- [x] In-game fix (2026-12-14, Ocean screenshot: "less transparent, pixeled/tiled"):
  - Fine noise octave fades out over `_FineFade` 300 → 800 u (2 u texels, no mips → aliasing grid).
  - `Hidden/EmpireAtWar/MapDustVolumeBlur`: separable 7-tap Gaussian at the dust resolution, neighbours weighted by scene-depth match (falloff 5%) → removes the ray-jitter pattern; upsample back to plain bilinear (matching texel at edges). Feature field `blurShader` on all 3 renderers. Blur 0.05–0.08 ms.
  - Material `_MaxOpacity` 0.55 → 0.4, `_Coverage` 0.22 → 0.18.
  - High Fidelity → ÷3, 20 steps (the blur hides the coarser grid): 0.37 + 0.05 blur + ~0.06 upsample ≈ 0.48 ms at 1080p, ~0.85 ms at 1440p. Balanced/Performant ÷4, 8 steps: 0.15 + 0.05 ms.
  - Offscreen Ocean crop before/after: `Logs/DustCompare/ocean_compare_div3.png`. `Map` 157/157.
- [x] Neutral colors (2026-12-14, user: biome colors vary too much): `_Saturation` 0.3 on `MapDustVolume.mat` → dust color = lerp(luma(`DustHaze`), `DustHaze`, 0.3); brightness unchanged. Sheet `Logs/DustCompare/biome_saturation_labeled.png` (7 biomes before/after). Shader-only change; tests not run.
- [ ] Phase 6: run `Map` tests (on user request), update `BATTLE_PERFORMANCE_GUIDELINES`.
