---
type: integration-record
updated: 2026-12-22
tags:
  - alo
  - asset-pipeline
system:
  - asset-pipeline
  - units
---
# Interceptor IV Import

Plan: [[TODOs/Features/Underworld_And_Black_Sun_Import]]. Guide: [[AssetPipeline/Guides/ALO_MODEL_IMPORT_GUIDE]].

## Important Values

- `ShipType.InterceptorIV = 401`, class Frigate, hull `4,500`, shields `1,400`, speed `45`, price `2,400`, build `25 s`, population `3`.
- Level `2`, max count `3`, turn `45`, bank `39°`, shield regeneration tier `1` → copied from CD-273.
- 2× `MediumQuadTurbolaser` (main batteries, 38.9 damage/s each, range `776`) + 1× `MediumDualMissileLauncher` (55.3 damage/s, range `948.75`) → `133` damage/s.
- Radar `975`; CD-273's `855` is shorter than the missile range.
- 5 hardpoints, all health units: 3 weapons, `Engines`, `ShieldGenerator`. No hangar.
- Visible hull `18.99 × 17.34 × 63.00` units; banked height range `-11.1 .. 12.3`; tier Highest.
- AI fleet jobs: Line, Cheap (peers Centax, MC50, Munificent); Artillery, LastResort (its missile launcher; the faction has no true artillery). CD-273's Screen job needs a ship that targets strikecraft.
- Shield regeneration tiers: `UnderworldShipShieldRegenTiersData`.
- Roles from `ShipRoleRules.Propose`: Fragile, Ordnance.

## Decision

- Length `600 m × 0.105 = 63` units. Why: the source gives no length in meters; vanilla size ratio to the Nebulon-B is `239 / 209`, and the Nebulon-B is `63` here.
- One FBX from four ALOs. Why: the hull mesh `brokenship` has holes that the three `UV_InterceptorIV_HP00_*` weapon parts fill.
- Shield generator on the aft dorsal block. Why: no source bone.
- Medium instead of the planned heavy turbolasers (user 2026-12-22). Why: `WeaponTaxonomyTests` bans heavy turbolasers on frigates.

## Edge Cases

- `HP_*_Blast` meshes are damage decals → excluded.
- `NV_Girders00` needs alpha clipping; `Ship Lit` has none → URP Lit cutout, not in the wreck or placement preview.
- Source hull alpha = team stripe mask, used directly. Do not invert it as the Remake imports do.
- ALAMO throws `ViewLayer does not contain object` when a second ALO is imported while the first is still in the file → remove the first model's objects before the next import.

## TODO

- [ ] `FullSalvo` barely changes total damage: launcher rate ×2, guns to a third → about `137` instead of `133` damage/s (calculated).
- [x] AO baked 2026-12-23: `InterceptorIV_Hull_AO.png` on UV2 ([[AssetPipeline/Guides/SHIP_AO_BAKE]]).
- [ ] In-game check: firing arcs, engine glow, shields, wreck, placement.

## Files

- `Tools/Blender/InterceptorIV/` — conversion, Unity build, render, `Verify.cs`; README holds the mount table and rebuild order.
- `Assets/Prefabs/Models/Ships/Underworld/View/InterceptorIVShipView.prefab`
- `Assets/Settings/Data/Ship/Underworld/InterceptorIVShipData.asset`
