---
created: 2026-12-05
updated: 2026-12-09
system:
  - battle-rendering
---
# Unit Light Brightness

Read before adding, fixing or tuning any unit emission: light overlay meshes, hull `_EmissionMap`, light textures.

## Rules

- Reference ship: **Tector** (user's gold standard). Target: average light per hull pixel ≈ **0.010**, measured with `Tools/ShipLights/FarNear.cs` (4 angles × 3 zooms, see Procedure). Never change Tector.
- Light must hold across zoom: close (1.1), mid (3), far (6) within ~±30% of each other. Fading with zoom = alpha-mask fault (below).
- Light meshes use `EmpireAtWar/Ship Light Overlay`; lights baked into a hull use `Ship Lit` `_EmissionMap` × `_EmissionColor`.
- `_BaseColor` (overlay) has no `[HDR]`: stored value is gamma; ×k linear → stored × k^(1/2.2). Ship Lit `_EmissionColor` is `[HDR]` → linear.
- **Thin, sparse lights.** Fine dots and short dotted rows (1–2 texels), grouped in clusters. Large dashes or dense bands blur into a flat constant glow at game zoom (user rejected: Freedom, Remonda, Resurgent v1).
  - Lit texels in a generated hull emissive map: ~0.05% (Resurgent v2 accepted after 0.37% was "too much on whole hull").
  - Style refs: Justice (dotted rows), MC80 Liberty / MonCalCruiser (small grouped dots), Tector (trench + terrace windows).
- **Never overwrite a user-edited albedo** or texture; ask first. Back up every texture before rewriting it (scratchpad `texbackup/`).
- After changing a hull `_EmissionColor`, sync its `_Wreck` material (`WreckMaterialSyncTests`); `SetEmis.cs` does both.
- Shared textures: grep the texture `.meta` GUID across `*.mat` before editing. A changed shared texture changes every ship that uses it → measure each and report (Titan grid → CD273; HomeOne lights → MonCalCruiser, HomeOne, NebulonB).

## Alpha-Mask Zoom Fade

- Cause: light textures storing lights in alpha (`_UseTextureAlpha` 1). Mips average colour and alpha separately → light drops far out (VictoryII 0.009 → 0.0033; Titan 0.0028 → 0.0011; ISD grids kept 10%).
- Detect: texture mode RGBA with mean alpha ≪ 1 (e.g. 0.04–0.2), or `FarNear` falls with distance.
- Fix: `python Tools/ShipLights/premultiply_light_texture.py --backup <dir> <png>` (linear rgb × a, alpha 255), reimport, remeasure, then scale overlay colour to the target.
- Fixed so far: ISD I, ISD II, Imperator, VictoryII, Resurgent, Liberator, Nebula, HomeOne/MonCal family, Titan (+CD273).

## Procedure

1. `ViewMats.cs` + `OverlayTex.cs` → list light materials and textures for `XShipView`.
2. `FarNear.cs` on `["XShipView","TectorShipView"]` at angles (yaw,pitch) 120,12 · 300,10 · 200,35 · 30,−15; distances `[1.1,3,6]`; average the 12 `meanLight` values. Save one angle → `Logs/ShipLights/fn_*.png` and look at it.
3. Fade with zoom → premultiply. Then factor = 0.010 / average → `ScaleView.cs` (overlays, all in view) or a per-material edit; hull emission → `SetEmis.cs`.
4. Remeasure, render, commit only the touched textures/materials. No in-game check by agents; report "not checked in-game".

## Targets per Light Type (2026-12-05)

- Windows, light grids, kitbash lights: material colour × p90 lit texel ≈ **1.5**.
- Hangar lights: **2.0** (clamp ×0.5–×2 per pass).
- Glowing panels / ambient / floor maps (≥ 40% of mesh lit, or named ambient/floor): **1.0**, only ever dimmed.
- Colour clamp 0.5–8. Small meshes (turret strips) inherit the median scale of their ship's lights.
- The 0.010 per-ship average (above) overrides these when they disagree.

## Depth Pull

- `_SurfaceOffset` (world units) = **1.5‰ of the hull radius** of the smallest view using the material; `_ViewPull` = 0.00002 (precision only).
- Why: a share of camera distance (old `_ViewPull` 0.001) grows with zoom → hidden lights appear only zoomed out (Venator 3.6× brighter far).
- Imperator: 3‰. Tector: `_SurfaceOffset` 0.149. Avoid ≥ 12‰: hidden white panels show at the bow.

## Edge Cases

- Legacy imports: Particles/Unlit `_EmissionColor` 3.0 is linear; URP Unlit `_BaseColor` 1.648 is 3.0 gamma-converted → ~1.8× difference.
- Same texture as `_BaseMap` and `_EmissionMap`, white base colour → effective colour = base + emission.
- Scripted `AssetDatabase.SaveAssets` rewrites `_Color` on unrelated URP materials → restore `_Color`-only diffs.
- Lights only on terraces/trench (Titan): top-down view stays dimmer than Tector (0.003 vs 0.005); accepted, flat plates have no light meshes.
- Dark hull + invisible emission (Resurgent): check albedo mean too (lifted to 0.45 mean) and missing maps with `MapAudit.cs`.
- AO maps import with `sRGBTexture: 0`.
- `FarNear` PNGs are linear with no gamma and only 0.02 ambient: every hull looks near-black. Judge hull brightness by albedo mean against Tector (0.56), not by those images.
- Lights painted into the albedo (Munificent window dots, strips): cut them into a black emissive map (saturated bright texels + bright dots on dark, blobs ≤ 300 texels). Never use the albedo itself as `_EmissionMap` → the whole hull glows.
- EaW-imported albedos may carry the window mask in alpha (Captor, Dispatcher: ~0.4–1% texels) → emissive = texel hue × alpha (alpha > 0.3). C9979 alpha is a team mask, not lights; check the alpha image first.
- Legacy `Particles/Unlit` additive light meshes (Lucrehulk M019–M022, M027) barely show and `FarNear` counts them as hull → switch to Ship Light Overlay + premultiply, then `UnitLightsSetup.AssignAll()`. Do **not** run `UnitLightsHullPairing.Run(true)` for one ship: it rebakes `RebellionSpaceStationView` light meshes (1.7k-line diff + new `_HullSpace_HullSpace` asset).
- Generated window rows on white hulls (DHOmni, albedo ~0.75) need the panel mask's upper lum raised to ~0.97, else rows land only on dark greebles.
- CIS status (2026-12-09): fixed Recusant 0.0053, Munificent 0.0092 (albedo lifted too), Lucrehulk 0.0086, Captor 0.0095, Dispatcher 0.0077, DHOmni 0.0058, C9979 0.0050. Still dark hull: Recalcitrant 0.12–0.16, PatrolFrigate 0.17, BulwarkII 0.22, RecusantDreadnought 0.23. No light: Lupus, PatrolFrigate. Peleset disabled (skip).

## Files

- `Tools/ShipLights/` — measurement and fix scripts, README with args.
- `Assets/Art/Shaders/Units/ShipLightOverlay.shader`
