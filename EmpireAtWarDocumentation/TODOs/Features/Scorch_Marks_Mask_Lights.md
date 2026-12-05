---
category: Features
status: in-progress
created: 2026-12-05
system:
  - battle-rendering
  - health
---
# Scorch Marks Mask Lights

## Goal

- Hull scorch marks darken every emissive light under them: a window inside a soot mark goes dark, its neighbour outside stays lit.
- Marks on lights match the hull marks exactly (same cells, same shapes, same damage level).
- Keep SRP Batcher / GPU Resident Drawer grouping; no per-frame CPU; no new textures.

## Facts (verified 2026-12-05)

- Hull damage: `ShipHullDamage.hlsl`, called from `ShipLitForwardPass.hlsl` `CreateSurfaceData` after emission is set. Level (bits 11-15) and seed (bits 16-20) come from the renderer user value written by `UnitRenderStateComponent.SetHullDamage`.
- **Baked hull emission is already masked**: `ApplyHullDamageSoot` does `surface.emission *= 1.0h - soot` (`ShipHullDamage.hlsl:231`; 9 views: Mediator, Acclamator, Arquitens (Republic), Venator, Invisible Hand, Malevolence, Providence, XQ6 platform, XQ6 repair platform). No work there.
- **Overlay light meshes are not masked**: `Ship Light Overlay` is a separate additive renderer and never evaluates marks. 205 renderer slots on 30 views; 197 more legacy additive light slots on 49 views join after the stun plan's P4 conversion.
- Pattern space = renderer object space × renderer scale + seed offset (`GetHullDamagePosition`, `ShipHullDamage.hlsl:46`). Marks line up across two renderers only when both have the same object-to-world matrix.
  - 169 / 205 overlay renderers share an object-to-world matrix with a `Ship Lit` renderer of the same view.
  - 36 do not: Imperator 8, MC80 Independence 5, ISD I 4, Xyston 4, Endurance 3, Titan 3, Chimaera 2, Devastator 2, ISD II 2, Rothana 1, Venator 1 (Resolute `LIGHTS` copied onto Venator I on 2026-12-05), Viscount 1.
  - Counts from the plan's first pass, not re-counted in the review. The 197 legacy slots are unmeasured.
- **The mark grid also depends on the material.** Cell position = pattern position × `_HullDamageParams.y / _HullDamageMarkScale` (`ShipHullDamage.hlsl:239`, `:261`). `_HullDamageMarkScale` is per material (`ShipLitInput.hlsl:60`, "per-ship auto mark scale"): 20+ distinct values, 0.9 → 23.5, across `Ship Lit` materials. The overlay shader has no such property → same matrix alone does not align the marks.
- `_HullDamageOpacityScale` is per material too (`ShipLitInput.hlsl:61`): `1` everywhere except 2 materials at `1.2`.
- Overlay materials: 101, mostly one ship folder each; some are referenced by 2-3 prefabs (Endurance, Titan, QuasarFire, Dauntless).
- The mark search needs the surface normal (`GetNearestHullDamageMarks(cellPosition, normalOS, …)`: marks lie on the surface, the star shape uses the normal's frame) and the pixel footprint (`ddx`/`ddy` of the pattern position, taken before any branch).
- Overlay renderers currently receive the full hull user value (listed in `UnitRenderStateComponent.meshRenderers`), so level + seed are already on them today.
- Rejected: screen-space mask through destination alpha — the camera colour buffer is `m_HDRColorBufferPrecision: 0` (R11G11B10, no alpha) on all 6 URP assets; 64-bit colour doubles colour bandwidth.

## Decisions

- Chosen: the overlay shader evaluates the same marks and multiplies light by `1 - soot`. `Why`: exact match with the hull, no buffers, same data already on the renderer. `Avoid`: a mask texture per ship, `MaterialPropertyBlock`, destination-alpha tricks.
- Chosen: soot only on lights — no burnt-patch normal tilt, no ember rim (embers stay on the hull).
- Chosen (review 2026-12-05): the overlay shader gets `_HullDamageMarkScale` and `_HullDamageOpacityScale`; the setup tool copies both from the paired hull renderer's material. `Why`: the grid spacing is per material; a prefab test keeps the pair equal. `Avoid`: a global or per-renderer scale (breaks batching or needs a property block).
  - An overlay material shared by hulls with different scales → split into one copy per scale.
- Chosen: the 36 mismatched light renderers get baked into their hull renderer's object space (mesh asset copy with transformed vertices + transform equal to the hull renderer). `Why`: pattern space stays "renderer object space" for everything; no per-renderer matrix data needed. `Avoid`: per-material pattern matrices (materials are shared across differently placed meshes).
- Dependency: [[TODOs/Features/Unit_Lights_Stun_Blackout|Unit Lights Stun Blackout]] moves lights to `UnitRenderStateComponent.lightRenderers`; its light user value keeps damage level + seed at bits 11-20 (layout fixed there, 2026-12-05).

## Implementation

### P1 — Shared shader code
- [x] Split the user value decode (`GetHullDamageLevel`, `GetHullDamageSeed`, masks) from `ShipLitInput.hlsl` into a small `UnitUserValue.hlsl` both shaders include.
- [x] `ShipHullDamage.hlsl`: expose `half GetHullDamageSootAmount(float3 positionDamage, float3 normalPattern, half level, float footprint)` = the soot part of `ApplyHullDamage` (nearest two marks, edge fray, far-distance even soot).
  - The caller computes `footprint` from `ddx`/`ddy` before any branch, as `ApplyHullDamage` does today.
  - The function reads `_HullDamageMarkScale` and `_HullDamageOpacityScale` from the including shader's `UnityPerMaterial`.
  - `ApplyHullDamage` calls it; hull look unchanged.
- [ ] Verify the refactor is pixel-identical: preview renders of 3 ships at levels 0 / 15 / 31 before and after.

### P2 — Overlay shader
- [x] `ShipLightOverlay.shader`: add `_HullDamageMarkScale` and `_HullDamageOpacityScale` to `Properties` and `UnityPerMaterial` (defaults `1`).
- [x] Add `NORMAL` to `Attributes`; pass pattern position + pattern normal (`HullDamageWorldToPatternDir`) from the vertex shader, computed before `_ViewPull` so marks don't shift.
- [x] Fragment: footprint first, then `if (level > 0) light *= 1 - soot`. Level is constant per draw → uniform branch; undamaged ships pay nothing.
- [x] Needs the hull damage globals (`_HullDamageParams` …) — already global (`HullDamageService`).

### P3 — Pair lights with their hull
- [x] Editor tool, per overlay renderer: find the `Ship Lit` renderer with the same object-to-world matrix; copy its material's mark scale + opacity scale onto the overlay material. Report (do not guess) when:
  - no hull renderer matches;
  - the hull renderer's slots carry different mark scales;
  - one overlay material would need two different scales → split it;
  - the light mesh has no normals.
- [x] For each renderer with no matching matrix: pick the `Ship Lit` renderer it overlaps (bounds), write a mesh copy with vertices in that renderer's object space under `Assets/Art/Models/<Faction>/<Unit>/Lights/`, reparent the light under the hull renderer with identity local transform.
  - Mesh copies are detached from the source model: a model re-import does not update them. Record each in the unit's import note.
- [x] Re-run the shared-space count: target 0 mismatches. Re-run again after the stun plan's P4 conversion (197 new slots).

### P4 — Verify
- [ ] Preview renders at levels 0 / 10 / 20 / 31: lights go dark exactly inside hull marks (HomeOne, ISD II, Venator I, Imperator, a station).
- [ ] User (needs Play Mode): render audit capture on a 40-ship battle at heavy damage, overlay pass before / after. The mark search runs per light fragment on an additive pass with overdraw.
- [ ] User in-game check.

## Edge Cases

- Light meshes sit slightly off the hull (`_ViewPull` moves them toward the camera): use the unpulled position for the pattern.
- Far away: hull marks blend to even soot; lights use the same far blend so a distant damaged ship dims evenly.
- Repair: marks switch off in reverse order → lights relight in the same order, no extra code.
- Wrecks: overlay lights are not copied to wrecks; nothing to do.
- Turrets with their own lights: turret lights share the turret renderer's object space and the turret material's scales, not the hull's.
- Two-sided light meshes (`_Cull` Off): use the front-face normal on back faces, so the mark frame matches the hull.
- Light normal ≠ hull normal under it (bevels, kitbash) → mark shape shifts slightly; check in the P4 previews.
- Stun blink + soot: multiply both; order does not matter.

## Tests

- Prefab test: every overlay light renderer shares its object-to-world matrix with a `Ship Lit` renderer of the same view, and its material's `_HullDamageMarkScale` + `_HullDamageOpacityScale` equal that renderer's material. Reads the values from the assets; pins no number.
- `UnitRenderStateComponentTests`: light renderers receive the same damage level + seed bits as hull renderers (after the stun plan's P1).
- Shader compile check for both shaders.
- Reviewed, no change expected: `WreckMaterialSyncTests`.
- Categories: `Ships`, `Ui` (`Battle/Entities/Shared/Rendering`), `Health`.

## Files

- `Assets/Art/Shaders/Units/ShipHullDamage.hlsl`, `ShipLitInput.hlsl`, `ShipLitForwardPass.hlsl`, `ShipLightOverlay.shader`, new `UnitUserValue.hlsl`
- `Assets/Scripts/Battle/Entities/Shared/Rendering/UnitRenderStateComponent.cs`
- `HullDamageService` (globals)
- Overlay materials under `Assets/Art/Materials/Models/<Faction>Ships/<Unit>/`

## TODO

- [ ] Order: P1-P2 can ship before the stun plan — lights already receive level + seed through `meshRenderers`. Only the `lightRenderers` test waits for the stun plan's P1.
- [ ] P3 runs once for today's 205 slots and again after the stun plan's P4.

## Review Log

- 2026-12-05: plan reviewed against source, no code changed. Fixed: per-material mark scale + opacity scale added (marks would not line up without them); soot function takes the footprint and reads both scales; pairing tool reports instead of guessing; GPU capture marked as a user step; mismatch count flagged as partial (197 legacy slots unmeasured).
- 2026-12-05: P1-P3 implemented.
  - P1: `UnitUserValue.hlsl` (both layouts, `ION_STUN_RENDERING_LAYER`); `GetHullDamageFootprint`, `SampleHullDamageSoot` (struct, single exit: FXC warns on early struct returns), `GetHullDamageSootAmount`. `ApplyHullDamage` calls them; same math, pixel identity not measured.
  - P2: overlay shader soot, pattern position before `_ViewPull`, missing normals → +Y.
  - P3: `Editor/Rendering/UnitLightsHullPairing` (menus `Report/Pair Unit Lights With Hull`). Overlap search walks up from the light's own branch (station levels each carry a full hull). Applied: 103 lights baked to `<model>/Lights/*_HullSpace.asset`; plain objects moved under the hull (references kept), lights inside nested prefabs got a `_HullSpace` child and the old renderer `enabled = false`. 196 light materials got the hull's scales; Arquitens grid + kitbash lights split into `_Scale1` copies (0.53 vs 2.36). Rerun report: 369 lights, 0 to bake, 0 to split.
  - Most light materials also carry the emissive-maps session's uncommitted edits: only the two scale lines were committed for those files.
  - P4: preview ISD II at level 31: lights inside soot dim, lights outside stay lit. Tests: see below.
  - Fix-ups: Chimaera and Devastator nest the ISD II view → barrel lights were baked twice; duplicates removed, `BakeIntoHullSpace` now reuses an existing `_HullSpace` child. Fog keeps the switched-off originals and adds the copies. `ShipReinforcementPreviewSync.MeasureModel` skips light overlays (MC80 Independence side planes stopped reading as flat once baked into rotated hull space).
  - Tests passed: `UnitLightsHullPairingPrefabTests` 1/1, `ShipReinforcementPreviewSizeTests` 4/4, `WreckMaterialSyncTests` 189/189, categories `Ships`, `Ui`, `Health`.
