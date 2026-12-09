---
category: Optimization
status: in-progress
created: 2026-11-23
system:
  - vfx
  - battle-rendering
---
# Cinematic Explosion VFX Optimization

## Goal

- Cut memory and GPU cost of the Mirza Beig "Cinematic Explosions FREE" copies used for hardpoint destruction, hull scorch blasts, unit death and orbital hits.

## As built (2026-11-23)

| Prefab (`Assets/Prefabs/Vfx/Explosions/`) | Source | Owner | Size |
|---|---|---|---|
| `HardPointExplosionVfx` | Explosion 2 + nested `HardPointFireSmoke` | `HardPointExplosionPool` (prewarm 16) | start size 10.5 × hardpoint `destroyedVfxScale` |
| `HardPointFireSmoke` | Smoke 1, looping | nested above | start size 7.5, child scale 1 |
| `HullScorchBlastVfx` | Explosion FREE 1 | `HullScorchBlastPool` (prewarm = `HullBlastLimits.maxActive` 24, never grows), `UnitHullScorchBlasts` — one per hull hit since 2026-11-26 → [[Done/Features/Hull_Hit_Blast_Vfx_Plan]] | start size 7.5 |
| `UnitDeathExplosion` | Explosion 1 | `UnitExplosionService` destruction pool | hull sphere × 1.2 × `sizeMultiplier` 2 |
| `OrbitalHitExplosion` | Explosion 3 | `UnitExplosionService` orbital pool (`UnitExplosionKind.OrbitalHit`); one per salvo, on the last impact (`salvo.IsComplete` in `SuperWeaponFireService.ApplyHit`) | hull sphere × 1.2 × `sizeMultiplier` 1.5 |

| `MuzzleBlastVfx` (2026-11-24) | Explosion FREE 3 | `MuzzleBlastPool` (prewarm 32), `UnitMuzzleBlasts` (ships, stations, platforms; not squadrons) | diameter = `WeaponProfile.Size.x × 6`; **main batteries only**, one per salvo (`WeaponHardPoint.MainBatterySalvoStarted` → `IWeaponFireEvents`); offset 0.25 × diameter along mount `up` + 0.15 × diameter towards the aim point, kept in mount space while it follows; skipped when fog-hidden; streak `MuzzleFlashView` kept. Color = faction-resolved shot color lerped 0.6 to white (lower contrast; user, 2026-11-24) → particle `startColor`; `ExplosionFree3_Flipbook.png` made greyscale (max channel), material emission off, `_BaseColor` 2 (old look was black base + emission 2, which particle color cannot tint) |

- Death/orbital explosions hid behind or inside the hull: one camera-facing billboard at the hull center is depth-tested against the hull (URP `Particles/Unlit` has no ZTest property). Fix: `UnitExplosionService` places it on the camera side of the hull sphere (center + toward camera × min(radius, 0.5 × camera distance)), updated every Tick. Avoid: ZTest Always shader or a RenderObjects layer (draws through ships/planets in front).
- Hardpoint VFX scale per ship: Raider 1, ISD II 2.2, Executor 8.
- Smoke loop: lifetime 4–6 s, 2/s, flipbook frames 24→127 of 128 (first 3 rows = start burst, skipped), random 0–360° rotation, alpha fade-in 0→1 over first 25 %, out after 85 %, World space, 0.4 s start delay.
- Visibility pass (2026-11-30, user: smoke too small/transparent, destroyed engines unreadable): smoke start size 7.5 → 12, rate 2 → 3/s, max particles 1000 → 32, `CinematicSmoke1._BaseColor` 0.3 → 0.45. New child `Flame` in `HardPointFireSmoke`: `HardpointBurnFire.mat` (4×4 `HardpointFire_Flipbook`, unlit), looping, Local space, size 5–7, life 1.2–1.8 s, 4/s, max 12, sorting fudge −20 (draws over smoke). Both in `ExplosionVfx.sustainedEmitters` + `renderers`.
- Flame rework (2026-11-30, user: round blob is ugly, wants flowing/smolder): `Flame` → stretched billboards (length 1.7, velocity 0.12), World space, cone 22° along world +Y (`shape.rotation` −90 X), speed 4–7, size 3.5–5.5 shrinking to 0.15, life 0.7–1.3 s, 14/s, max 24, noise 1.6, random start frame, colour white-yellow → orange → dark red. Smoke → plume: cone 14° along +Y, speed 2.5–4, size 0.4 → 1.25 over life. Preview: `Logs/VfxPreview/flame0.png`. Limit: flow is world +Y, not hull normal (pool sets position only).
- **Loop replaced (2026-11-30, user rejected both versions above):** `HardPointFireSmoke.prefab` deleted; `CinematicSmoke1.mat` + smoke textures now unused. New `HardPointBurnLoop.prefab` = unpacked copy of `Assets/ThirdParty/Vefects/Free Fire VFX URP/Particles/VFX_Fire_01_Big_Smoke.prefab`, nested in `HardPointExplosionVfx` as `BurnLoop`, local scale 2.5.
  - Removed: `Heat Distortion` (needs opaque texture, off), `Light` (no VFX lights), `AudioSource`. Root system: emission + renderer off.
  - Space rules: gravity 0, force off, prewarm off; smoke/ashes velocity-over-lifetime off → sphere shape, outward speed (`Burning Smoke` 0.35–0.8, `Smoke Column` 0.3–0.7, `Ashes` 0.8–1.8); flame drift × 0.4, `Burning Dark` × 0.3.
  - Rates/s: `Flames Secondary` 15, `Flames Big` 10.5, `Ashes` 10, `Burning Dark` 8.25, `Burning Smoke` 7, `Smoke Column` 10; max particles capped per system (was 1000). ≈ 100–115 live particles per burning hardpoint (old loop ≈ 30).
  - Materials copied to `Assets/Art/Materials/Vfx/HardpointBurn/` with `_EmissionIntensity`: Fire_01 33 → 2.5, Fire_02 20 → 2, Ashes 42 → 3, Glow 400 → 8, Dust_02/Smoke_01 0 → 0.6. Why: package values assume bloom + tonemapping; `DefaultVolumeProfile` has tonemapping None, bloom 0 → flames clip to flat yellow, and emission 0 smoke is pure black (invisible against space). `Burning Dark` keeps the package material (black core).
  - Smoke start alpha: `Burning Smoke` 0.2 → 0.7, `Smoke Column` 0.6 → 1, `Burning Dark` 0.6 → 0.75.
  - **Tuning pass 2 (2026-11-30, user: 20 % smaller, less fire, solid black smoke) — supersedes the values above:** `BurnLoop` scale 2.5 → 2. Rates/s: `Flames Secondary` 8, `Flames Big` 6, `Ashes` 6.25, `Burning Dark` 12, smoke unchanged (7, 10). Smoke copies `_EmissionIntensity` 0.6 → 0.06, `_OpacityBoost` 1 → 2; start alpha 1 on all three smoke systems. ≈ 90 live particles. Result: black smoke, flames glow through gaps; near-invisible off the hull silhouette against space (accepted by request).
  - Hull damage blast ×2 (same request): `HullScorchBlastVfx` start size 7.5 → 15. `UnitHullScorchBlasts.OFFSET_RADIUS_PER_SCALE` 5 unchanged (spread now ≈ a third of the blast width).
  - Smoke copies `_DepthFade` 1 → 8: billboards showed hard cut lines where they met the hull.
- **Distance detail (2026-11-30):** `ExplosionVfx.fireEmitters` / `smokeEmitters` + `SetCloseDetail(bool)`; `HardPointExplosionPool.Follow` → close when on-screen diameter ≥ `CLOSE_DETAIL_SCREEN_PIXELS` 60 (blast `StartSize` × scale; untuned, needs an in-game look). Close: fire 100 %, smoke 60 % (`CLOSE_SMOKE_RATE`). Far: fire 35 % (`FAR_FIRE_RATE`), smoke 100 %. Below 4 px still paused. Fire group: `Flames Secondary` (11.25/s), `Flames Big` (8.4/s), `Ashes`, `Sparkles Handler`. Smoke group: `Burning Smoke`, `Smoke Column`, `Burning Dark`.
- **Per hardpoint type (2026-11-30):** `IHardPointExplosionPool.Play(anchor, fog, scale, HardPointType)`; `ExplosionVfx.typeEffects` {type, extras, sizeMultiplier} → `ShowHardPointType` toggles extras, returns size (1 when no entry). `Engines` → `EngineTrail` (Smoke Column copy, life 6–8 s, 6/s, size × 1.3, World space) + size 1.25. `ShieldGenerator` → `ShieldArcs` (blue-white stretched spark bursts, 10–16 every 0.45 s) + size 1. `Weapon` → size 0.8, no extras. Other types → plain loop. Size multiplier also scales the one-shot blast. Extras start inactive inside `HardPointBurnLoop`.
- Previews: `Logs/VfxPreview/types_sheet.png`.
  - `Assets/ThirdParty/Vefects` untracked in git on 2026-11-30 → commit with this change.
- Station fire floated 30–135 units off the hull on levels 2–5 (all 4 factions): `StationLevelComponent.ApplyLevel` moves hardpoints onto level mounts, but `DestroyedVfxAnchor` kept a baked local offset. Fix: anchor local position zero on every hardpoint of the 4 `*SpaceStationView` prefabs; guarded by `StationLevelComponentTests.DestructionVfxAnchor_StaysOnItsMountAtEveryLevel` (fixture 84/84 passed 2026-11-30). Platforms, satellites, mining facilities measured ≤ 2.6 units anchor → mesh (Golan III shield 01 hardpoint 3.6); unchanged. Rebellion station shield generator mount sits 9–11 units off the mesh.
- Destroyed hardpoint burns until the unit dies or the hardpoint is restored. Heal no longer puts it out: `Extinguish` removed from `HardPoint`, `HardPointExplosionPool`, `HealthComponent` (2026-11-30). `HealthModel.OnFullyRepaired` now has no production subscriber.
- **Hull blast variants + fire (2026-12-09, user):** `HullScorchBlastVfx2/3/4` = Explosion FREE 2/3/4 (copies of `HullScorchBlastVfx`, materials `CinematicExplosionFree2/3Color/4`, textures `ExplosionFree2/3Color/4_Flipbook.png`, import = Free1: max 2048, compressed; `3Color` because `ExplosionFree3_Flipbook` is the greyscale muzzle copy). All 4 in `BattleScope.hullScorchBlasts`; `HullScorchBlastPool` keeps one inner pool per variant (prewarm ceil(maxActive / 4) each), plays them in turn, `maxActive` shared.
  - Fire only showed ~0.45 s (flipbook fire = frames 0–42 of 128). **2026-12-10 (user rejected extra `Fire` puff child, removed):** root flipbook frame-over-time retimed instead: linear keys (0, 0) → (0.6, 42/128) → (1, 1); fire to ~1.2 s of the 2 s life, smoke frames play in the last 0.8 s. Preview: `Logs/VfxPreview/hull_blasts_retimed.png`. Same day, user: too slow → start lifetime 2 → 1.1 s on all 4, so fire frames play at the original rate (42 frames in ~0.66 s); blast now ~1.1 s (`HullBlastLimits.unitInterval` 0.6 tooltip still assumes ~2 s).
- **Fighter death (2026-12-10, user):** `FighterExplosionVfx` rebuilt in place (GUID and root ids kept; nested in `ConcussionMissileShot`, `IonShot`, `ProtonTorpedoShot`): children `fireball`/`thickSmoke` + `PPFXRendererLayer` removed; root ParticleSystem + renderer copied from `UnitDeathExplosion` (`CinematicExplosion1`, 10×10 flipbook, 1 particle, 2 s), start size 8 (× root scale 0.5), `playOnAwake` off and scaling Hierarchy kept.
- Removed from copies: Cinemachine impulse, disabled force fields + Animator, all lights (vendor particle lights, death flash light; `UnitExplosionView.flashLight` removed from code). `CinematicExplosionLight.prefab` deleted.

## Applied

| # | Item | Before → after |
|---|---|---|
| 1 | Texture memory | 8192²/4096² (≈ 680 MB in Editor incl. Explosion 1/3) → max 2048, compressed (smoke albedo RGBA32 → DXT5); 8 textures ≈ 49 MB Editor figure. Normal maps deleted (unused after unlit). |
| 2 | Lights | all removed (user request). |
| 3 | Lit → Unlit | `CinematicExplosion1/2/3` → `URP/Particles/Unlit`; base + emission maps kept. Smoke reverted 2026-11-23: unlit smoke read white and flat (user) → `CinematicSmoke1` back to `URP/Particles/Lit` with vendor settings + `Smoke1_Normal_8x16.png` (2048, DXT5). Rule: smoke needs lighting + normal map for depth; emissive fire does not. |
| 5 | Pool sizes | prewarm counts per pool (`SkirmishScope` consts); Editor/Dev log at battle close: `[VfxPools] <prefab> prewarm= peak= grown=` and `[VfxPools] UnitDeathExplosion peak=…; OrbitalHitExplosion peak=…`. Final sizes need one user battle log. |

## Open

| # | Item | Note |
|---|---|---|
| 4 | Overdraw | big transparent billboards stacked on one ship (many burning hardpoints + smoke) → each covered pixel shaded once per layer. Sizes were just increased (user look choice); measure before cutting. |
| — | Distortion | `_DISTORTION_ON` on `CinematicExplosion1/2/3`, `CinematicExplosionFree1`; `m_RequireOpaqueTexture: 0` on all 6 URP assets. URP `Particles.hlsl` `Distortion()`: offset = `normalTS.xy × strength`; no `_NORMALMAP` → `normalTS = (0,0,1)` → zero offset; result = `lerp(sceneColor, base, saturate(alpha − _DistortionBlend))` (`_DistortionBlend` 0). Opaque texture on → no refraction, full-screen copy per frame, and transparent-queue nebula impostor/hazards missing from the copy. Opaque texture off → mixes in the default texture at soft edges. **Done 2026-11-23 (user approved):** `_DistortionEnabled` 0 + `_DISTORTION_ON` off on all four; opaque texture stays off. |
| — | `CinematicSmoke1._NormalMap` | leftover package texture GUID (`730ed5d4…`) in an unused slot; check it is not pulled into builds. |

## TODO

1. User: in-game look (unlit, sizes, smoke loop) + read `[VfxPools]` lines after one heavy battle → set prewarm counts.
3. Overdraw / GPU: `RenderAuditAblationCapture`, heavily damaged fleet, High Fidelity + Performant.
