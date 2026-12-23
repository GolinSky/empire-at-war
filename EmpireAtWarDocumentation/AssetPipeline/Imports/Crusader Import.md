---
type: import
updated: 2026-12-22
tags:
  - blender
  - unity
  - alo
  - underworld
---
# Crusader Import

- Plan: [[TODOs/Features/Underworld_And_Black_Sun_Import]]. Pipeline: [[AssetPipeline/Guides/ALO_MODEL_IMPORT_GUIDE]].

## Implementation

- Source: Forces of Corruption `models.meg` → `UV_CrusaderClassCorvette.alo`; `textures.meg` → 2 × 512 px.
- `UV_CrusaderClassCorvette_LOD1` = full hull, 1,482 triangles → used. `_LOD0` = reduced copy, 1,154 → FBX only.
- `ShipType.Crusader = 400`, Underworld level 1, max count 20 (both from Tartan).
- 12 weapon bones `MuzzleA_00..11` → 8 `DualLaser` + 4 `PointDefense` (`03`, `06`, `08`, `11`, arc ±180°). Engine at the stern, shield generator on the dorsal dome → 14 hardpoints, all health units.
- Donors: CR90 view, engine and explosion sounds; Tartan data. Voices = own vanilla set (`Tools/Audio/UnitDialogue.md` → `Underworld`).
- Ability: `BoostWeaponPower` (5), same as the Tartan (user, 2026-12-22) → 5 alert lamps under `BankingBody`, bound in `EntityBindings.WeaponPowerBeacons`. `CrusaderBuilder.SetWeaponPower`.
- AI: `UnderworldFleetJobs` → Screen, Quality.

## Important Values

- Corvette, hull 1,400, shields 1,000, speed 50, price 1,600, build 20 s (user 2026-12-23: Underworld units build 10% faster; was 22), population 3, range 517.5 (Tartan).
- 179 damage/s. Roles from `ShipRoleRules`: Balanced, Dps, AntiStrikecraft, AntiCapital.
- Size 7.18 × 5.40 × 15.75 units = 150 m × 0.105. The 150 m is a fan-database figure.
- Conversion error: geometry 0.00003, bones 0.000016 source units.

## Edge Cases

- `Default.fx` / `alDefault.fx` helper meshes are not in the ALAMO shader list → export them as `MeshCollision.fx`.
- Albedo alpha is gloss, not a team mask → derived panel mask, strength 0.9.
- Atlas V is negative (−1..0) → wrap before testing UV regions.
- Exhaust is painted in the albedo → its 12 triangles copied into an Engine Glow mesh.
- Window light average 0.0043 (target 0.010), stable across zoom.

## Verification

- `Tools/Blender/Crusader/Verify.cs` passed 2026-12-22. EditMode tests and in-game look not run.
- AO baked 2026-12-23: `Crusader_Hull_AO.png` on UV2 ([[AssetPipeline/Guides/SHIP_AO_BAKE]]); bake again after a changed FBX.

## Files

- `Tools/Blender/Crusader/` (README, rebuild order).
