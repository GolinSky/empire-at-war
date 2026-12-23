---
type: integration-record
updated: "2026-12-23"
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

- `ShipType.InterceptorIV = 401`, class Frigate, hull `6,000`, shields `2,500` (user 2026-12-23; before `5,000` / `2,000`), speed `45`, price `2,400`, build `22 s` (user 2026-12-23: Underworld units build 10% faster; was `25 s`), population `4` (user 2026-12-23, was `3`), `WeaponDamageMultiplier` `1.5` (was `1`; scales every mount, point defense included).
- Level `2`, max count `3`, turn `45`, bank `39°`, shield regeneration tier `1` → copied from CD-273.
- 4× `MediumQuadTurbolaser` (38.9 damage/s each, range `776`), 2× `MediumDualMissileLauncher` (55.3, range `948.75`), 2× `MediumDualLaser` (19.4, range `517.5`), 2× `PointDefense` (16, range `300`, strikecraft only) → `337` damage/s × `1.5` = `505.5`.
- Radar `975`; CD-273's `855` is shorter than the missile range.
- 13 hardpoints, all health units: 10 weapons, `Engines`, `ShieldGenerator`, `HangarBay`. Added mounts are ids 5–12.
- Point defense: ids 11, 12 at `(±6, 8.3, -20)`, 360°, no art. On the crest of the aft side walls; the deck between them lies 2 units lower → side shots would cross the hull.
- Hangar (user 2026-12-23): Assault Fighter reserve `4`, StarViper reserve `2`, 1 active each; `HangarMaxActive 2`, first launch `4 s`, interval `1 s`. `HangarBay` is id 10 at `(0, -6.5, -4)`; launch point `(0, -15, -2)`. Hangar destroyed → launches stop.
- Visible hull `23.52 × 21.47 × 78.00` units; banked height range `-13.7 .. 15.2`; tier Highest.
- AI fleet jobs: Line, Cheap (peers Centax, MC50, Munificent); Artillery, LastResort (its missile launcher; the faction has no true artillery). CD-273's Screen job needs a ship that targets strikecraft.
- Shield regeneration tiers: `UnderworldShipShieldRegenTiersData`.
- Roles from `ShipRoleRules.Propose`: Balanced, Dps, Carrier, AntiCapital, Ordnance (Fragile before hull `6,000`). `Carrier` → the AI lands it in the back line (`EnemyShipLandingPicker`).

## Decision

- Length `78` units (user 2026-12-23, was `63`). Why: looked too small. Avoid: rerunning `BuildArt` for a resize → it reimports the FBX that carries the AO UV2.
- Buff 2026-12-23: +500 hull, +600 shields, +5 mounts, price unchanged. Why: weakest damage per credit in the game at 133 damage/s.
- New turbolasers use half-size copies of the wing pods; the added launcher and lasers sit on grille hatches the hull already shows. The hull mesh is unchanged.
- Hangar on the flat belly plate between the wing pods. Why: the only wide free underside of a slim hull; no source hangar bone. No art, hull mesh unchanged.
- One FBX from four ALOs. Why: the hull mesh `brokenship` has holes that the three `UV_InterceptorIV_HP00_*` weapon parts fill.
- Shield generator on the aft dorsal block. Why: no source bone.
- Medium instead of the planned heavy turbolasers (user 2026-12-22). Why: `WeaponTaxonomyTests` bans heavy turbolasers on frigates.

## Edge Cases

- `HP_*_Blast` meshes are damage decals → excluded.
- `NV_Girders00` needs alpha clipping; `Ship Lit` has none → URP Lit cutout, not in the wreck or placement preview.
- Source hull alpha = team stripe mask, used directly. Do not invert it as the Remake imports do.
- ALAMO throws `ViewLayer does not contain object` when a second ALO is imported while the first is still in the file → remove the first model's objects before the next import.

## TODO

- [ ] `FullSalvo` lowers total damage while active: launchers 166 → 332 damage/s, guns and point defense 340 → 113, total 505 → 445 (calculated with the `1.5` multiplier, `-12%`; against ships, without point defense, 457 → 429, `-6%`). It trades gun damage for missile damage and reach.
- [x] AO baked 2026-12-23: `InterceptorIV_Hull_AO.png` on UV2 ([[AssetPipeline/Guides/SHIP_AO_BAKE]]).
- [ ] In-game check: firing arcs, engine glow, shields, wreck, placement.

## Files

- `Tools/Blender/InterceptorIV/` — conversion, Unity build, render, `Verify.cs`; README holds the mount table and rebuild order.
- `Assets/Prefabs/Models/Ships/Underworld/View/InterceptorIVShipView.prefab`
- `Assets/Settings/Data/Ship/Underworld/InterceptorIVShipData.asset`
