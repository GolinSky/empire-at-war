---
category: Features
status: in-progress
created: 2026-12-05
system:
  - battle-rendering
  - abilities
---
# Unit Lights Stun Blackout

## Goal

- Every unit's emissive lights (windows, hangars, kitbash, hull light grids) blink out when the unit is stunned and blink back on when the stun ends.
- Same trigger and same cost model as engine glow: one renderer user value write per state change, GPU animates, no per-frame CPU.
- Lights stay fully on in every other state (idle, moving, attacking, damaged). No idle dimming, unlike engines.

## Facts (verified 2026-12-05)

- Stun = `CombatModifiers.IsIonDisabled` (superweapon stun `SetIonDisabled` + ion pulse `AddIonPulseDisable`). One flag, one `Changed` event.
- Engine glow reference: `ShipEngineGlowSync` → `IShipEngineGlowComponent.SetState(Off | Idle | Thrust)`; `ShipEngineGlowComponent` writes `EngineGlowUserValue.Encode(fromLevel, target, startSeconds)` per renderer; `EngineGlow.shader` fades on the GPU (`_FadeSeconds` 0.6). Ships only (`EntityFeatureBindings.RegisterEngineGlow`, `ShipInstaller`).
  - Clock: `Time.timeSinceLevelLoad` = shader `_Time.y`. 22-bit ticks × 10 ms → 11.6 h wrap, so it needs no settled write.
- Blink reference: `WeaponPowerBeaconComponent` + `AlertBeacon.shader` (on bit + start ticks in user value, blink computed on GPU).
- Stunnable entities: `ShipInstaller`, `SpaceStationInstaller`, `DefendPlatformInstaller`, `MiningFacilityInstaller` all call `RegisterCombatModifiers`, which registers `UnitIonStunSync`. Squadrons have no `CombatModifiers` → out of scope, their lights stay on.
- `UnitIonStunSync.Initialize` applies the current stun at once (`SetIonStunned(IsIonDisabled)`). Entities are built inactive (`EntityScopeSpawner`, per the comment in `ShipEngineGlowComponent`), so that first call arrives before `OnEnable`.
- `UnitRenderStateComponent.meshRenderers` owns the user value of every listed renderer (team 0-7, highlight 8-10, hull damage level 11-15, seed 16-20, outline owner 21-31 — all 32 bits used) and sets `ION_STUN_RENDERING_LAYER` (bit 30) while stunned. It has no `Tick` and no `Release`.
- `ShipLitSetupTool.TeamColoredRenderers` already excludes engine glows and alert lamps so their user value is free. `TeamColorViewPrefabTests` asserts `meshRenderers` == `TeamColoredRenderers(prefab)` on every unit view.
- `ShipLitForwardPass.hlsl:150` computes emission (`_EmissionMap` × `_EmissionColor`, then `ApplyTeamEmission`) for every `Ship Lit` hull, not only the 9 baked-light views.
- Light inventory (unit views; counts from the plan's first pass, not re-counted in the review):
  - 30 views / 205 renderer slots on `EmpireAtWar/Ship Light Overlay` (commit `19fea1c5b`). All 205 are currently listed in `UnitRenderStateComponent.meshRenderers` → they receive the hull user value.
  - 9 views with lights baked into the `Ship Lit` hull (`_EmissionMap`): Mediator, Acclamator (Republic), Arquitens (Republic), Venator, Invisible Hand, Malevolence, Providence, DefendPlatform (XQ6), Xq6RepairPlatform.
  - 49 views / 197 slots still on URP Unlit / Particles-Unlit additive light materials (Allegiance, Gladiator, Imperial Venator, Victory I/II, Xyston, Titan, Resurgent, Liberator, MC30c/50/75, Nebula, Pelta, Procurator, Recusant, Invincible, stations, satellites, mining facilities, …).
- Wrecks: `ShipWreckBuilder.GetSourceRenderers` keeps only `UsesOnlyShipLit` renderers → overlay lights never reach wrecks; baked hull emission does (wreck material copies).

## Decisions

- Chosen: every light renderer uses `Ship Light Overlay`. `Why`: one shader reads the light state; also gets the z-fight pull and mip bias.
- **User decision 2026-12-05: B for the 9 baked-emission views** — `Ship Lit` forward pass reads the ion-stun rendering layer bit (`ION_STUN_RENDERING_LAYER`, bit 30, set by `UnitRenderStateComponent.SetIonStunned`) and sputters emission off with time noise while it is set; snaps back on when cleared. No new meshes, no C#.
  - Scope: the sputter hits all `Ship Lit` emission of a stunned unit (team lights and baked engine emission too), on every unit, not only the 9 views.
  - The layer bit carries no start time → B cannot play a timed blink-out. Ships with both light kinds show sputter (hull) + per-cell blink (overlay).
  - **User decision 2026-12-05: accepted as is.** `Avoid`: a per-material switch limiting B to the 9 views; separate light meshes for the 9 (option A).
- Chosen: overlay light renderers stay owned by `UnitRenderStateComponent`, moved from `meshRenderers` to a new `lightRenderers` list with their own user value. `Why`: [[TODOs/Features/Scorch_Marks_Mask_Lights|Scorch Marks Mask Lights]] needs the hull damage level + seed on light renderers; one writer per renderer; `SetIonStunned` is already the stun entry point. `Avoid`: a separate lights component writing the same renderers; `MaterialPropertyBlock`; per-frame `Update`.
- Chosen (review 2026-12-05): light user value layout. Damage bits sit where the hull has them, so both shaders share one decode.

| Bits | Content |
|---|---|
| 0 | target: `0` = on, `1` = off |
| 1-10 | transition start ticks, low 10 bits |
| 11-15 | hull damage level (same as hull) |
| 16-20 | hull damage seed (same as hull) |
| 21-31 | transition start ticks, high 11 bits |

  - Ticks: 21 bits × 10 ms → wrap after 5.8 h (one replayed blink; longer than any battle).
  - Tick `0` = settled at the target. Transition bits all `0` = lights on, so previews, editor and unwired units render lit. Real transitions clamp the start tick to ≥ 1.
  - No start level, no settled write, no timer. `Why`: the component has no tick; 21-bit ticks do not wrap in a battle. `Avoid`: 17-bit ticks + a `BattleClock` settled write (earlier draft).
  - Clock: `Time.timeSinceLevelLoad` (shader `_Time.y`), as `ShipEngineGlowComponent`. Shader sync, not a gameplay timer.
- Chosen: a stun change mid-blink back-dates the new transition instead of storing a start level.
  - `p` = progress of the running transition → new start = now − (1 − `p`) × new duration.
  - Per-cell hash `h` ∈ [0, 1): blink-out → cell dark when progress > `h`; blink-on → cell lit when progress > 1 − `h`. The lit set is identical on both sides of the reversal.
- Chosen: a stun change while the view is inactive (spawn, pool reuse, save load) writes the settled value (tick `0`). `Why`: no blink replays on load or reuse; no `Release` needed.
- Order rule: the overlay shader must not decode light bits while any overlay renderer is still in `meshRenderers`. Hull value there → team / highlight / outline bits read as target + ticks → lights flicker or go dark. Renderer move (P2) lands before the shader (P3); a view converted in P4 joins `lightRenderers` in the same step.
- Default blink (adjust after user look): 0.8 s blink-out, 0.5 s blink-on; a cell flickers ~12 Hz just before its cut, dark after. Durations = `const` in `ShipLightUserValue`, mirrored as `#define` in the shader (same pattern as the `HULL_DAMAGE_*` shifts).

## Implementation

One commit per phase (Change Safety: P1-P2 change nothing on screen, P3 is the behaviour change, P4 changes the look of 49 views).

### P1 — Codec + component (C#, no visual change)
- [x] `ShipLightUserValue` (mirrors the shader): `Settled(off)`, `Start(off, nowSeconds, fromProgress)` (back-dated), `GetProgress(value, nowSeconds)`. Layout from `Decisions`.
- [x] `UnitRenderStateComponent`: `[SerializeField] MeshRenderer[] lightRenderers`; light value = level + seed bits of `_userValue` | transition bits.
  - Written only when damage bits or transition bits change; highlight changes skip light renderers.
  - Light renderers get no outline or ion-stun rendering layer.
- [x] `SetIonStunned`: view active → `Start` from the current progress; view inactive → `Settled`. `SetHullDamage` rewrites the damage bits, transition untouched. `OnEnable` rewrites light renderers too (GPU Resident Drawer slot reuse).
- [x] Confirm `UnitIonStunSync.Initialize` runs before the view activates on spawn, pool reuse and save restore. If not → add an explicit snap on the first apply after `Construct`.
- [x] No installer change: stunnable entities already register `UnitIonStunSync`.

### P2 — Move the 205 overlay slots (assets, no visual change)
- [x] `UnitLightsSetup` editor tool (pattern: `ShipEngineGlowSetup`): find overlay light renderers per unit view, move them from `meshRenderers` to `lightRenderers`; keep them in `FogVisibilityComponent`.
- [x] `ShipLitSetupTool.TeamColoredRenderers`: also exclude overlay light renderers → `TeamColorViewPrefabTests` then fails on any light left in `meshRenderers`.
- [x] After scripted saves, restore `_Color`-only diffs (Unity resync noise).

### P3 — Shaders (behaviour change)
- [x] `ShipLightOverlay.shader`: decode `unity_RendererUserValue`; cell lit / dark from progress vs per-cell hash. Cell id from `floor(uv * cellsPerUv)` + object position hash, so windows go dark at different times across the ship.
- [x] Keep `_ViewPull`, `_MipBias`, `_UseTextureAlpha`, `_Cull` unchanged.
- [x] Decision B — `ShipLitForwardPass.hlsl`: emission × stun sputter when `GetMeshRenderingLayer() & ION_STUN_RENDERING_LAYER`; sputter = mostly dark, brief per-cell flashes from `_Time` + UV cell hash. Wreck shader unaffected (wrecks are not stunned).

### P4 — Convert the 49 legacy views (assets, look change)
- [ ] Additive light materials → overlay shader, same rules as `19fea1c5b`: skip engine/exhaust/shield/glow; Particles-Unlit → texture = `_EmissionMap`, colour = `_EmissionColor` (+ `_BaseColor` when the base map is the same texture); `_UseTextureAlpha` 0 when `_BaseMap` was empty.
- [x] Run `UnitLightsSetup` on each converted view in the same step (order rule).
- [ ] Restore `_Color`-only diffs after scripted saves.

### P5 — Verify
- [ ] Preview renders (PreviewRenderUtility) with the light value set to on / mid blink-out / off / mid blink-on for 3 ships, 1 station, 1 platform.
- [ ] Preview renders of converted views (P4) before / after.
- [ ] User in-game: ion pulse + superweapon stun on ship, station, platform, mining facility; lights blink out with engines, return on recovery; save/load while stunned (no blink on load); online client view.
- [ ] User look: the 49 converted views (z-pull, mip bias, brightness vs before).

## Edge Cases

- Stun ends mid blink-out → back-dated blink-on; the windows still lit stay lit, the dark ones return.
- Spawn, pool reuse, save load → settled value, no blink.
- 5.8 h after a transition → tick wrap replays one blink. Accepted.
- Cloak / fog: fog hides lights via `FogVisibilityComponent` lists — keep lights there.
- Death → wreck: overlay lights are not copied; baked hull lights stay on the wreck material (decision B changes no mesh).
- Destroyed engine hardpoint does not affect lights.
- Squadrons: never stunned → their light renderers move to `lightRenderers` and stay settled on.
- Hull damage change mid-blink → damage bits rewritten, blink continues.
- Online: clients see stun only if `IsIonDisabled` replicates; engine glow has the same dependency — verify once.

## Tests

- New `ShipLightUserValueTests`: transition bits `0` = settled on; settled off; progress over time; back-dated reversal keeps the lit share; damage bits survive every encode; start tick never `0` for a real transition.
- Extend `UnitRenderStateComponentTests` (`Tests/Editor/Ships`): stun on/off while active starts a transition; while inactive writes settled; hull damage keeps the transition; highlight change does not rewrite light renderers; light renderers get no outline / stun layer.
- New prefab test: every renderer on `Ship Light Overlay` is in `lightRenderers`. (`TeamColorViewPrefabTests` already covers "not in `meshRenderers`" once the tool excludes lights.)
- Reviewed, no change expected: `WreckMaterialSyncTests` (wrecks copy `Ship Lit` renderers only), `ShipEngineGlowPrefabTests`.
- Categories: `Ships`, `Ui` (`Battle/Entities/Shared/Rendering`, `TeamColorViewPrefabTests`). `Composition` (`RealEntityCompositionTests`) once after P2 and once after P4: every unit view prefab changes.

## Files

- `Assets/Art/Shaders/Units/ShipLightOverlay.shader`, `ShipLitForwardPass.hlsl`; reference: `EngineGlow.shader`, `AlertBeacon.shader`
- `Assets/Scripts/Battle/Entities/Shared/Rendering/UnitRenderStateComponent.cs`, `UnitIonStunSync.cs`, new `ShipLightUserValue.cs`
- `Assets/Scripts/Battle/Entities/Ships/EngineGlow/*` (reference)
- `Assets/Scripts/Editor/Ship/ShipEngineGlowSetup.cs` (pattern), `Assets/Scripts/Editor/Rendering/ShipLitSetupTool.cs`, new `UnitLightsSetup`
- `Assets/Scripts/Tests/Editor/Ships/UnitRenderStateComponentTests.cs`, `Assets/Scripts/Tests/Editor/Ui/TeamColorViewPrefabTests.cs`

## TODO

- [x] User decision: B for the 9 baked-emission views (2026-12-05).
- [x] Bit layout coordinated with [[TODOs/Features/Scorch_Marks_Mask_Lights|Scorch Marks Mask Lights]]: damage level + seed stay at bits 11-20 (review 2026-12-05).
- [x] User accepted decision B's scope (2026-12-05): all `Ship Lit` emission sputters; two animations on ships with both light kinds. Judge the look in the first build.
- [ ] Blink timings — tune with the user after the first build.

## Review Log

- 2026-12-05: plan reviewed against source, no code changed. Fixed: P1 layout overlapped damage bits 11-20; settled write + timer replaced by 21-bit ticks and back-dating; inactive-view snap replaces the `Release` reset; phases reordered so the renderer move precedes the shader; stale option A / installer references removed; decision B scope recorded.
- 2026-12-05: P1-P3 implemented, not committed with P4 materials.
  - P1: `ShipLightUserValue` (21-bit ticks, back-dated reversal, tick 0 = settled). `UnitRenderStateComponent.lightRenderers`; lights get damage + seed bits only, no outline / stun layer. Settles when the view is inactive or enabled this frame (save restore calls `SetIonDisabled` right after the rebuild, `SuperWeaponFireService.RestoreStun`).
  - P2: `Editor/Rendering/UnitLightsSetup` (menu `Assign Unit Light Renderers`): 77 views, 369 lights moved; Endurance renderer `3` mixed a hull slot with 2 light slots → light submeshes split into child `3_Lights` (mesh `Assets/Art/Models/RebellionShips/Endurance/Lights/`). `AssignTeamColorRenderers` now also assigns lights. Count includes ~164 lights whose materials the emissive-maps session converted (uncommitted).
  - P3: overlay shader blink (16 UV cells × 6 m hull cells, 12 Hz flicker in the last 15% before a cut); `Ship Lit` forward pass sputters emission on `ION_STUN_RENDERING_LAYER` (2.5 m patches, 7 chances/s, 12% flash). All 4 unit shaders compile without warnings.
  - P4: legacy additive material conversion is in progress in another session (uncommitted). `UnitLightsSetup` already covers those renderers; rerun it after more conversions.
  - P5: preview render ISD II settled on / settled off / level 31: off hides every light; mid-blink not previewable (editor `_Time`). Tests: see below.
  - Tests (2026-12-05, after commit): `ShipLightUserValueTests` 7/7, `UnitRenderStateComponentTests` 23/23, `TeamColorViewPrefabTests` 3/3, `RealEntityCompositionTests` 47/47, categories `Ships` 712, `Ui` 469, `Health` 473 all passed after the fix-ups below.
  - Fix-ups: `StationLevelComponentTests` and `TitanShipTests` expected every renderer in `meshRenderers` → now `meshRenderers` + `lightRenderers` (contract change, not a regression). 26 views had lights missing from `FogVisibilityComponent.renderers` (some never listed: fog leak on hidden enemies) → all light renderers listed.
