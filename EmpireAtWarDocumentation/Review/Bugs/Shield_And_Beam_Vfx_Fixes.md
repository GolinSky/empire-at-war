---
category: Bugs
status: review
acceptance: pending-user
created: 2026-11-29
---
# Shield and Beam VFX Fixes

## Goal
- Shield under heavy fire: calm glow + spaced rings, no stacked-wave blob, lower per-hit cost.
- Sustained laser beam on a shield: rings repeat for the whole beam, plus a contact effect.
- Laser beam far away: no thin white aliased line.
- Tractor beam: wide, soft, semi-transparent field with no white centre line.

## Status
- 2026-11-29: implemented all 4 steps. Tests pass: `Combat` 375/375, `Health` 469/469, `Composition` 40/40, `TractorBeamSettingsTests` 8/8 (new `ShieldImpactBufferTests` 7/7 inside `Combat`). Preview-scene renders checked (`Logs/ShieldBeamPreview/`, gitignored). Only the in-game look is left (user gate).
- No open decisions (D1, D2 decided 2026-11-29).

## Outcome (2026-11-29)
- Shield: `ShieldImpactBuffer` (merge radius `0.75`, 8 slots, no eviction); `Shield` writes the material once per frame in `LateUpdate`, constants set once in the block. Shader: `_ImpactParams` (radius, lastHit), repeating crest-only rings every `0.5 s` up to the last hit, glow soft union `× 0.6`, rings `max`.
- Beam: `IShieldTarget.SustainShieldImpact` → `HealthComponent` (no `ShieldImpacted` → no audio) ← `ImpactEffectPresenter.Sustain` ← `ShotEffect.SustainImpact` ← `BeamShot` every `0.2 s` while holding a live target.
- `BeamVisuals.shieldContactEffect` → new `LaserProjectile/ShieldContact` (copy of `ContactEnergy`, size `1.2`, life `0.18 s`, rate `20`, max `16`) + child `ShieldSparks` (copy of `HullSparks`, rate `25`, max `16`). Shader contact flare at the beam end via `_BeamContact`.
- **Deviation — minimum width in the shader, not a camera in C#.** `BeamVisuals` sends `_BeamStart`/`_BeamEnd`; `HeavyLaserBeam` vertex shader widens to `MIN_BEAM_PIXELS 3` around the beam axis and dims by `sqrt(authored/drawn)`. Why: no camera dependency in pooled/ability beams, works for every camera and previews. Only `LaserProjectile` uses this shader.
  - Gotcha: `UNITY_MATRIX_P[1][1]` is negative when rendering into a texture (D3D flip) → use `abs`. Without it the widening silently never ran.
  - Core coverage uses the authored width: `core *= saturate(coreWidth * widen / fwidth(edge))`.
- Tractor: no `_CoreColor`; envelope `^1.5`, body `0.12 / 0.08`, bands `25` cycles `^3`, `_BodyColor (0.8, 0.85, 1)`; catalog `size.x 3.5`, colour white.
- Dropped: `Shield` dirty flag — the material is rewritten every frame anyway while a spot lives.
- Guidance extracted → [[Rules/BATTLE_PERFORMANCE_GUIDELINES]] (beam min width / projection flip bullet).

## Decisions
- **D1 (decided 2026-11-29, user)** — beam colours stay as they are (weapon beam blue, Superlaser red, Executor own colour). The white-line fix applies to every colour. User description: every beam is a white line with a coloured glow around it → far away only the white line survives. Target: at distance the beam reads as its colour; the white core never shows as a separate thin line. `BeamColorDataTests` and `SuperlaserTargetRuleTests.BeamColor_IsRed` stay unchanged.
- **D2 (decided 2026-11-29, user)** — Tractor beam = white glow only, no white line inside. `_BodyColor` violet-blue `(0.25, 0.16, 1)` → neutral white at low intensity (start `(0.8, 0.85, 1.0)` × body intensity). `ShipAbilityCatalog` profile colour green `(0.2, 0.9, 0.45)` stays ignored by the shader (vertex RGB unused); set it to white too so data matches the look.
- **Chosen: one shield slot = one contact spot.** Hits near a live spot refresh it instead of adding a slot.
  - Why: fixes spam (#1) and repeating beam rings (#2) with one mechanism; slot count stays 8.
  - Avoid: one slot per hit (current), restarting a slot's start time (patch flickers through the 0.06 s fade-in), one new slot per beam pulse (4 of 8 slots per beam).
- **Chosen: tractor beam stays additive (`Blend One One`) at low intensity.** Why: reads semi-transparent, no sorting artifacts. Avoid: alpha blend.

## Cause (verified in source 2026-11-29)

### 1. Shield spam
- `Shield.ShowImpact` → every hit takes a new slot; `MAX_IMPACTS = 8`; a 9th hit evicts the oldest mid-animation → pop.
- `ShipShield.shader` `Frag`: `visibility += (patch + abs(wave)) * fade` → sums all slots; `abs(sin)` draws 2 bands per ring → overlapping hits saturate into a flat blob with crossing rings.
- Cost: `ShowImpact` calls `UpdateMaterial` per hit (10 string-keyed property sets + `SetPropertyBlock` + bounds), and `LateUpdate` calls it again every frame. Constants (`_ShieldColor`, `_Brightness`, `_FadeDuration`, `_DisplacementRatio`) are re-sent each time.

### 2. Beam shows on the shield only at the start
- `BeamShot.UpdateBeam` → `CompleteImpact` once, when growth reaches 1 → `HealthComponent.ShowShieldImpact` once.
- Ripple life = `Shield.fadeDuration` `1.2 s`; ability beams hold for the whole `definition.Duration` (Xyston superlaser `6 s`).
- `BeamShot.hitEffect` plays only on armor (`HasArmorImpact`). `BeamVisuals.contactEffect` plays on any contact but has no shield-specific look.

### 3. Thin white line far away
- `LineRenderer` width is in world units (`profile.Size.x`, weapon beam `1`) → under ~2 px at distance.
- `HeavyLaserBeam.shader`: `aa = max(fwidth(edge), 0.012)`; when `fwidth` ≫ `coreWidth` (`0.13`), `core` ≈ 0.5 across the whole line → HDR white core (`3.5`) beats the body (`2.2`) → white aliased line.

### 4. Tractor beam looks like a laser
- `TractorBeam.shader`: `color += _CoreColor.rgb * (core * 0.65 + contact * 0.18)` → white centre line.
- Width: `ShipAbilityCatalog` tractor `beam.size.x = 0.8`; shader taper `0.061 → 1` along the beam.
- Body: `envelope * (0.24 * wisps + 0.18 * bands)`, `bands` = 90 cycles, power 10 → sharp laser-like streaks.

## Implementation

### Step 0 — guidance
- [x] Re-read `Rules/BATTLE_PERFORMANCE_GUIDELINES` particle/overdraw sections and `Rules/TEST_GUIDELINES` before editing.

### Step 1 — Shield: contact spots, one material update per frame
- [x] New plain class `ShieldImpactBuffer` (`Components/ViewComponents/Health`, no `Time` access; caller passes `now`). `Shield.cs` is 200 lines → logic moves out, not in.
  - Slot: local position, `startTime`, `lastHitTime`, radius.
  - `Add(localPosition, radius, now, axes)`:
    - Live slot within `MERGE_RADIUS_RATIO × radius` (start `0.75`, world units via `axes`) → `lastHitTime = now`, `radius = max`.
    - Else free slot → new slot.
    - Else (8 live, no match) → merge into the nearest slot. No eviction → no pop.
  - `Prune(now, fadeDuration)` → drop slots with `now - lastHitTime ≥ fadeDuration`.
- [x] `ShipShield.shader`:
  - `_ImpactRadii` → `float4 _ImpactParams[8]` = `(radius, lastHitTime, 0, 0)`.
  - Glow: fade-in from `startTime`, fade-out over `_FadeDuration` from `lastHitTime` → steady while hit.
  - Rings repeat per slot: `k = floor((t - start) / RING_PERIOD)`, ring drawn only when `start + k × RING_PERIOD ≤ lastHitTime` → single hit = 1 ring; sustained fire or beam = 1 ring per period.
  - `RING_PERIOD` start `0.5 s`; ring crosses its reach in one period.
  - Combine slots with `max` for rings and soft union (`1 - Π(1 - v)`) for glow → overlaps stop saturating.
  - Ring = crest only (`saturate(sin)`), not `abs(sin)` → 1 band per ring.
- [x] `Shield.cs`:
  - `ShowImpact` only writes the buffer and sets a dirty flag. `LateUpdate` prunes and calls `UpdateMaterial` once per frame.
  - Static `Shader.PropertyToID` ids. Constants sent once (Awake / `SetHull`); per frame only `_Impacts`, `_ImpactParams`, `_ImpactCount`, `_ShieldTime`, `_ShieldAxes`, `_MaxDisplacement`, bounds.
- [x] Verify: new `ShieldImpactBufferTests` pass; shield still renders in a preview-scene capture (single hit, 20 hits on one spot, 20 spread hits).

### Step 2 — Beam keeps hitting the shield
- [x] `IShieldTarget.SustainShieldImpact(position, damage)` → `HealthComponent` → `_shield.ShowImpact`, **without** `ShieldImpacted` (audio must not fire 5×/s; `Ship.cs:152` → `PlayShieldImpact`).
- [x] `ImpactEffectPresenter.Sustain(target, position, damage)` → calls it when `ResolveSurface == Shield`.
- [x] `ShotEffect.SustainImpact(position)` (protected) → presenter, using stored target/damage type/damage.
- [x] `BeamShot.UpdateBeam`: while `_isHitPlaying`, not stopping, target alive → `SustainImpact(end)` every `SHIELD_CONTACT_INTERVAL` (`0.2 s`).
  - Shields drop mid-beam → `ResolveSurface` returns `Armor` → pulses stop; existing `hitEffect` / `hullSparks` take over.
- [x] Contact effect on shields:
  - `BeamVisuals`: new `[SerializeField] ParticleSystem shieldContactEffect`; emits when `hasContact && !armorContact`; tinted and reset with the other effects.
  - `LaserProjectile.prefab`: add `ShieldContact` child (bright flare + short radial sparks along the shell, additive, low particle count); assign the field.
  - `HeavyLaserBeam.shader`: contact bloom near `uv.x = 1` (same form as the tractor `contact` term) → beam end flares where it meets the target.
- [x] Verify: `BeamShot` sustain test with `BoltTestRig` (count sustain calls over a hold); `BeamVisualsTests` updated for the new field.

### Step 3 — Laser beam at distance
- [x] `HeavyLaserBeam.shader`: scale core by coverage, `core *= saturate(coreWidth / fwidth(edge))` → sub-pixel core fades into the body colour instead of turning the line white.
- [x] Core width `0.13` → start `0.2`; body falloff `30` → start `20` (thicker, softer beam).
- [x] Minimum on-screen width: clamp `beam.widthMultiplier` so the beam is ≥ `MIN_BEAM_PIXELS` (start `3 px`): `worldPerPixel = 2 · d · tan(fov/2) / screenHeight`.
  - Needs a camera in `BeamVisuals` / `BeamShot`; none is referenced in `Components/ViewComponents` today → find the existing battle camera service first; no `Camera.main`, no `Find`.
  - Pooled weapon beams and ability beams (`Object.Instantiate`) both need it.
- [x] Verify: preview-scene render at near / mid / far camera distance, 3 beam colours (blue, red, Executor).

### Step 4 — Tractor beam
- [x] `TractorBeam.shader`:
  - Remove the `core` term and `_CoreColor` (property, CBUFFER, `TractorBeam.mat` value).
  - Softer edge: `pow(saturate(1 - edge²), 3)` → exponent ~`1.5`.
  - Lower intensity: `0.24 / 0.18` → start `0.12 / 0.08`.
  - Bands: fewer, wider, slower (`90` cycles / power `10` → ~`25` cycles / power `3`).
  - Contact glow stays, tinted `_BodyColor`.
  - `_BodyColor` → white (D2) in the shader default and `TractorBeam.mat`.
- [x] `ShipAbilityCatalog.asset` tractor `beam.size.x`: `0.8` → start `3.5` (visual width; not a balance value). Edit through `SerializedObject`, then `SaveAssets`.
- [x] Verify: preview-scene render next to a laser beam; tractor reads as a cone of soft light, no centre line.

## Tests
- New `ShieldImpactBufferTests` (`Combat`): near hit merges; far hit adds a slot; 9 distinct hits → 8 slots, none evicted; `Prune` drops expired; repeated hits keep a slot alive past `fadeDuration`.
- New / extended (`Combat`): `BeamShot` sustains shield contact during hold; stops when the target is destroyed or the surface turns to armor; `BeamVisuals` shield contact emits only on shield contact.
- Review: `BeamVisualsTests`, `BoltTestRig` (`IShieldTarget` gains a member), `BoltParticleSimulationTests`, `ShotEffectPoolLifecycleTests`, `ShieldSurfaceClipParityTests`, `ShipSfxBudgetTests`, `TractorBeamSettingsTests`, `BeamColorDataTests`, `RealEntityCompositionTests`.
- Run: `-Category Combat`, `-Category Health`; `-TestName TractorBeamSettingsTests`. New fixtures → `Tools/Jenkins/TEST_INVENTORY.md`.
- No Play Mode runs by the agent → in-game look is a user gate.

## Important Values
| Value | Current | Start value |
|---|---|---|
| Shield slots | `8` | `8` |
| Shield fade | `1.2 s` | `1.2 s` after last hit |
| Ring period | — | `0.5 s` |
| Merge radius | — | `0.75 ×` slot radius |
| Beam shield pulse | once | every `0.2 s` |
| Laser core width | `0.13` | `0.2` |
| Laser min width | — | `3 px` |
| Tractor width (`size.x`) | `0.8` | `3.5` |
| Tractor body intensity | `0.24 / 0.18` | `0.12 / 0.08` |

- All start values are tuning points for the in-game check.

## Edge Cases
- Views are pooled / reused → `Shield.SetActive(false)` and `SetHull` clear the buffer; `BeamVisuals.ResetVisuals` stops the new effect.
- Target moves under a beam → contact point is stored in shield-local space → stays one slot.
- Two beams on one ship, different spots → 2 slots; same spot → 1 slot.
- Shield-piercing damage → `ResolveSurface` returns `Armor` → no shield pulses.
- Tractor beam prefab has no `BeamVisuals` (`visuals: {fileID: 0}`) and no impact target → steps 2–3 do not touch it.
- `Time.time` vs shader time: keep `_ShieldTime` (EditMode previews and tests have no `_Time`).

## Files
- `Assets/Scripts/Components/ViewComponents/Health/Shield.cs`, new `ShieldImpactBuffer.cs`
- `Assets/Art/Shaders/Vfx/ShipShield.shader`, `HeavyLaserBeam.shader`, `TractorBeam.shader`
- `Assets/Art/Materials/Vfx/TractorBeam.mat`
- `Assets/Scripts/Components/Health/Shield/IShieldTarget.cs`, `Assets/Scripts/Components/Health/HealthComponent.cs`
- `Assets/Scripts/Components/Weapon/ImpactEffectPresenter.cs`
- `Assets/Scripts/Components/ViewComponents/Weapon/ShotEffect.cs`, `BeamShot.cs`, `BeamVisuals.cs`
- `Assets/Prefabs/Vfx/Projectiles/LaserProjectile.prefab`
- `Assets/Settings/Data/Models/ShipAbilities/ShipAbilityCatalog.asset`
- `Assets/Scripts/Tests/Editor/Combat/` (new and updated fixtures), `BoltTestRig.cs`

## User acceptance (after implementation)
- Capital ship under fire from 3+ ships: shield shows glow + spaced rings, no blob, no popping.
- Laser beam ability on a shielded ship: rings and contact flare last the whole beam.
- Zoomed-out camera: laser beam has no white thin line or shimmer.
- Tractor beam: wide, soft, see-through white glow with no line inside; clearly not a laser.
