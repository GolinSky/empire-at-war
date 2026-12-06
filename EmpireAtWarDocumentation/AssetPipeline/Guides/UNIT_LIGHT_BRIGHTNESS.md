---
created: 2026-12-05
system:
  - battle-rendering
---
# Unit Light Brightness

## Rules

- Light meshes use `EmpireAtWar/Ship Light Overlay`; lights baked into a hull use `Ship Lit` `_EmissionMap` × `_EmissionColor`.
- Brightness metric: material colour × p90 of the lit texels **as sampled on the mesh surface** (area-weighted through UVs, linear colour). Texture-only stats mislead: texture coverage ≠ hull coverage.
- Targets (set 2026-12-05, calibrated on user feedback: ISD OK, Tector at 2.4 too bright, Venator II at 2.2 too bright / 1.2 OK):
  - Windows, light grids, kitbash lights: **1.5**
  - Hangar lights: **2.0** (clamp ×0.5–×2 per pass)
  - Glowing panels / ambient / floor maps (≥ 40% of the mesh lit, or named ambient/floor): **1.0**, only ever dimmed
  - Colour clamp 0.5–8.
- Small meshes (turret light strips) inherit the median scale of their ship's measured lights.
- After changing a hull `_EmissionColor`, sync its `_Wreck` material (`WreckMaterialSyncTests`).
- Depth pull: `_SurfaceOffset` (world units) = **1.5‰ of the hull radius** of the smallest view using the material; `_ViewPull` = 0.00002 (precision only). Set 2026-12-05.
  - Why: a share of camera distance (old `_ViewPull` 0.001) grows with zoom → lights behind hull edges and lights authored under the hull appear only when zoomed out (Venator 3.6× brighter far).
  - Imperator: 3‰ (lights sit 0.7–1.2‰ under the hull). Avoid ≥ 12‰: hidden white panels show at the bow.
- `_BaseColor` has no `[HDR]`: the stored value is gamma; ×k linear → stored × k^(1/2.2). Ship Lit `_EmissionColor` is `[HDR]` → linear.
- Light maps with an alpha mask lose light in distant mips (colour and alpha average separately: ISD grids kept 10%). Bake alpha into colour (linear rgb × a, alpha 1), as Tector's maps are. Done 2026-12-05 for ISD I, ISD II, Imperator.
- Reference ship: **Tector** (user, 2026-12-05). In-render average light per hull pixel ≈ 0.010 (4 angles × 3 zooms); ISD I/II and Imperator match it; Republic hull-emission ships ≈ 0.009.

## Edge Cases

- Legacy imports: Particles/Unlit `_EmissionColor` 3.0 is linear; URP Unlit `_BaseColor` 1.648 is 3.0 gamma-converted → the two paths differed ~1.8× before normalisation.
- Same texture added twice (`_BaseMap` = `_EmissionMap`, white base colour) → effective colour = base + emission.
- Scripted `AssetDatabase.SaveAssets` rewrites `_Color` on unrelated URP materials → restore `_Color`-only diffs.

## Files

- Measurement/normalisation scripts were one-off (session scratchpad); the method above is the source of truth.
- `Assets/Art/Shaders/Units/ShipLightOverlay.shader`
