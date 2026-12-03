---
category: Features
status: review
acceptance: pending-user
created: 2026-11-30
updated: 2026-12-03
---
# Seismic Charge — Travelling Wave + Cinematic Visuals

## Goal

- Damage lands when the wave front reaches each unit, not in one frame at detonation.
- Blast reuses the ship-death distortion (`ShockwaveView`) and a blue copy of the flat XZ fire ring.
- Fuse gets a visible build-up: pulse → ignition → collapse → flash.

## Outcome (2026-11-30)

- Implemented; code complete. Only user acceptance left → gates in [[TODOs/User_Acceptance_Queue]].
- 2026-12-03: moved the 3D refraction into the fuse. The sphere expands to `18%` of the ability radius in `0.20 s`, holds for `0.40 s`, and collapses in `0.15 s`. Detonation disables refraction and releases the planar XZ ring. The existing ability radius, wave curve, and audio cue still drive the blast. Unity compiled and `HarmonicBombTests` passed `10/10`, including the renderer handoff, wave radius at damage arrival, and pooled reset. Battle-camera acceptance pending.
- Updated reusable descriptions in [[GameDesign/Abilities_And_Superweapons#Seismic Charge (Harmonic Bomb ID 54)]] and [[Rules/BATTLE_PERFORMANCE_GUIDELINES#Death shockwave refraction · 2026-11-25]].
- 2026-12-01 (user): radius `420 → 336` (−20%); stronger ease-out on wave and damage: `ShockwaveView.easePower` (default `2` = ship-death curve unchanged), `SeismicShockwave` variant `easePower 3`, `endRadius 1.05` so the damage edge falls in the slow part. Front reaches `336` at `1.074 s`; `73%` of the radius in the first half of that time; speed ≈ `912 u/s` at start → `87 u/s` at the edge (below the fastest fighter's `101 u/s` → fighters fleeing right at the edge can escape). Visual end `352.8`. `HarmonicBombTests` 9/9, `Combat` 393/393. Lines below describe the earlier power-2 / `1.2 ×` setup.
- Radius doubled `210 → 420` (user, 2026-11-30; `ShipAbilityCatalog.asset` + description). Wave curve scales with the radius → travel time unchanged; values below for `210` double in distance and speed.
- Front reaches the radius at `0.991 s` after detonation (read from the saved prefab); wave visual ends at `1.7 s`, at `1.2 ×` radius (`504` for `420`).
- Front speed at the edge ≈ `0.56 × radius` per s (`236 u/s` at `420`); fastest fighter `CombatSpeed` ≈ `101 u/s` → a fighter can escape only by already being near the edge and flying out. `HarmonicBombTests` 9/9 after the change.
- Verification (EditMode, standard, explicit off): `HarmonicBombTests` 9/9, `SerializedReferenceTests` 2/2, `Composition` 40/40, `Combat` 384/384.
- Not done: preview-scene renders (folded into the user visual gate). No agent Play Mode.

## Decision

- Scope (user, 2026-11-30): visuals + travelling damage. Audio skipped → existing detonation clip stays, played at detonation.
- Keep `ShipAbilityId.HarmonicBomb` (`54`), radius, damage values, `1.5 s` fuse, `18.5 s` recovery. Balance untouched.
- Wave radius has one source: `ShockwaveView`. `HarmonicBombService` reads it through the view prefab already held by `HarmonicBombSettings.ViewPrefab`.
  - Why: damage front and visible ring cannot drift apart.
  - Avoid: a second duration/curve copy in `HarmonicBombSettings`.
- Reference timings (2.3 s to detonation) compressed into the 1.5 s fuse. Why: tooltip and cooldown already promise 1.5 s.
- Variant uses `endRadius = 1.2` (not `1`): the passed radius is the blast radius; the visual overshoots to `252` so the wave is still visible at the damage edge.
- Previous work → [[Done/Features/Harmonic_Bomb_Ability]].

## Implementation

### 1. Wave radius API

- [x] `ShockwaveView`: `RadiusAt(age, hullRadius)`, `AgeAt(radius, hullRadius)`, `Duration`; `Apply()` uses `RadiusAt`.
- [x] `ShockwaveView.SetVisible(bool)` → `forceRenderingOff` on `sphere` and `fireRing`. Verified: `ShockwaveRefractionPass` draws a renderer list from `cullResults` → forced-off renderers are culled out.
- [x] `ShockwaveView` property block now created lazily in `Play` (Awake does not run for EditMode-instantiated inactive children).
- [x] `HarmonicBombView`: `[SerializeField] ShockwaveView shockwave`; `WaveRadiusAt`, `WaveTravelTime`, `WaveDuration` delegate to it.
- [x] Unit death shockwave behaviour unchanged (`UnitShockwave.prefab` untouched; same radius math).

### 2. Travelling damage (`HarmonicBombService`)

- [x] `Bomb` gains `WaveAge` (`< 0` = fuse), `PreviousFront`, pooled `HashSet<(long EntityId, int MemberId, int Generation)> Hit`. Generation in the key → a replacement member can be hit once.
- [x] Fuse expiry → `_effects.Detonate`; leftover tick time counts toward the wave; bomb stays until front ≥ `Radius` or wave age ≥ `WaveDuration`.
- [x] Band test `(PreviousFront, front]`, `front = min(WaveRadiusAt, Radius)`; ships use centre distance − footprint, clamped ≥ 0.
- [x] Snapshot-then-apply kept; `PreviousFront` and `Hit` update before damage → a throwing callback never replays hits.
- [x] `Clear()` / `SimulationResetService` drop bombs mid-wave. Save/load: wave not persisted.
- [x] `HasEnoughTargets` unchanged.

### 3. Visual assets

- [x] `Assets/Art/Materials/Vfx/Explosions/SeismicShockwaveRing.mat` (copy of `UnitShockwaveFireRing.mat`): hot `(3.6, 5.6, 6.2)`, fire `(0.79, 2.63, 3)` = `#43DFFF × 3`, smoke `(0, 0.08, 0.22)`.
- [x] `Assets/Prefabs/Vfx/Explosions/SeismicShockwave.prefab`: variant of `UnitShockwave.prefab`; ring material swapped; `duration 1.7`, `startRadius 0.05`, `endRadius 1.2`.
- [x] Refraction reuses `UnitShockwave.mat`.
- [x] Variant nested in `HarmonicBomb.prefab`; `SecondaryRing` child and field removed.
- [x] Thin cyan `shockwaveRing` = leading edge; radius from `WaveRadiusAt`, fades after the front passes `Radius`.

### 4. Timeline (`HarmonicBombView`)

| Time | Stage | Visual |
|---|---|---|
| `0–1.0 s` | Deployment | core scale `4`, intensity pulse `1.5–3` (`pulsePeriod 0.5 s`) |
| `1.0–1.4 s` | Ignition | core scale `4 → 8`, intensity `2 → 10` |
| `1.4–1.5 s` | Collapse | core shrinks to `0.4` |
| `1.5 s` | Detonation | white flash `0.15 s` + existing clip |
| `1.5–2.5 s` | Propagation | distortion sphere + blue ring + cyan edge reach `210` |
| `2.5–3.2 s` | Dissipation | wave overshoots to `252` and fades |

- [x] `ShowMarker(position, fuse)` ← `HarmonicBombEffects.Drop(position, fuse, prefab)` ← `definition.Duration`.
- [x] View lifetime = `ShockwaveView.Duration`; `VisibilityRadius` follows the current front.

### 5. Visibility and frame-copy cost

- [x] `HarmonicBombEffects` takes `UnityEngine.Camera` (`SkirmishScope` → `cameraService.SceneCamera`); per tick `SetOnScreen(visible && blasting && frustum test on shockwave.Bounds)`.
- [x] Fog-hidden bomb → `SetVisible(false)` on core, edge ring and shockwave.
- [x] Pool release / `ShowMarker` hide → `ShockwaveView.OnDisable` clears on-screen.

### 6. Text and docs

- [x] `ShipAbilityCatalog.asset` description: shockwave spreads over about 1 s, hits each enemy once as it arrives.
- [x] Updated [[GameDesign/Abilities_And_Superweapons#Seismic Charge (Harmonic Bomb ID 54)]].

## Important Values

- Front reaches `210` at `0.991 s`; wave `1.7 s`; visual end radius `252`; start radius `10.5`.
- Damage stops at `Radius`; the overshoot deals none.
- Bombs are not counted in `UnitExplosionService.MAX_ACTIVE_SHOCKWAVES` (8).

## Edge Cases

- Fighter leaves the radius before the front arrives → not hit (tested).
- Fighter enters behind the front → not hit (band test).
- Fighter crossed twice by the slowing front → hit once (`Hit` set; tested with 0.01 s steps).
- Squadron member replaced mid-wave → generation recheck skips the stale slot; the new member can be hit once.
- Ship whose hull overlaps the bomb at detonation → hit on the first wave tick.
- Caster dies during fuse or wave → bomb continues (battle-owned).
- Two overlapping bombs → independent `Hit` sets; both damage (tested).
- Unit dies from an earlier hit of the same wave → skipped by the `IsDestroyed` recheck.

## Tests

- Category `Abilities`; fixture `HarmonicBombTests` (9 tests).
- [x] Existing 3 blast tests advance through the wave; pinned `720f` → `settings.Damage * settings.FighterDamageMultiplier`.
- [x] New: edge target not hit at detonation, hit after the front arrives.
- [x] New: each target hit once across many small `Advance` steps.
- [x] New: target that leaves the radius before the front → no hit.
- [x] New: ship hit when the front reaches its footprint, not its centre.
- [x] New: `Clear()` mid-wave → no later hits.
- [x] `CreateService` fixture passes a test camera.
- [x] Reviewed: no other test references `ShockwaveView`, `HarmonicBombView`, `HarmonicBombEffects` or the old description. `SerializedReferenceTests` and `Composition` run (scope registration changed, contrary to the original plan note).

## Files

- `Assets/Scripts/Services/ShipAbilities/Abilities/HarmonicBomb/HarmonicBombService.cs`, `HarmonicBombEffects.cs`
- `Assets/Scripts/Components/ViewComponents/Weapon/HarmonicBombView.cs`
- `Assets/Scripts/Components/ViewComponents/Health/ShockwaveView.cs`
- `Assets/Scripts/Services/VContainer/Scopes/SkirmishScope.cs`
- `Assets/Prefabs/Vfx/Projectiles/HarmonicBomb.prefab`, `Assets/Prefabs/Vfx/Explosions/SeismicShockwave.prefab`
- `Assets/Art/Materials/Vfx/Explosions/SeismicShockwaveRing.mat`
- `Assets/Settings/Data/Models/ShipAbilities/ShipAbilityCatalog.asset`
- `Assets/Scripts/Tests/Editor/Abilities/HarmonicBombTests.cs`

## Guidance Extraction

- [[Rules/BATTLE_PERFORMANCE_GUIDELINES#Death shockwave refraction · 2026-11-25]] → added the seismic reuse bullet (on-screen gating, not in the 8-wave cap).
- Design rules → [[GameDesign/Abilities_And_Superweapons#Seismic Charge (Harmonic Bomb ID 54)]].

## User Gates

- Wave timing feels fair vs fighters.
- Distortion reads as a flat blast from the battle camera; blue ring colour; fuse build-up readable.
- Previous [[Done/Features/Harmonic_Bomb_Ability]] visual/listening gates replaced by these.
