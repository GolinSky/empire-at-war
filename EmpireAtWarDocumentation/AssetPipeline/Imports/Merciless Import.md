---
type: engineering-reference
created: 2026-12-23
verified: 2026-12-23
system:
  - asset-pipeline
  - ships
acceptance: pending-user
---
# Merciless Import

## Decision

- Underworld hero ship `ShipType.Merciless = 405`, `ShipClass.Capital`: Tyber Zann's Aggressor. Plan: [[TODOs/Features/Underworld_And_Black_Sun_Import]].
- Hull 45,000; shields 18,000; `WeaponDamageMultiplier` 1.3; price 11,000 (user 2026-12-25; 9,000 on 2026-12-24, raised back because the weaker Aggressor now costs 9,000); mega-cannon health ×2 as on the Aggressor (10,721 each); build 63 s (user 2026-12-23: Underworld units build 10% faster; was 70); population 10; level 3 (user 2026-12-23, was 4); max count 1; `isHero` 1.
- Speed, turn rate, radar 1,125, shield regeneration, height tier `Low`, artillery standoff, weapons and arcs = Aggressor → [[AssetPipeline/Imports/Aggressor Import]].
- Reuses the Aggressor's FBX, normal map, light texture and AO map. Own albedo, team mask, materials, prefabs, data.
  - Why: the source hull has the same triangles and UVs as the Aggressor; only the paint differs.
  - Avoid: a second FBX with the same mesh and a second AO bake.
- Abilities `FullSalvo` + `Cloak`. Avoid `PowerToMainBatteries` → no mount has `mainBattery`, so the mega-cannons gain nothing.
- Weapons 430 and 431: scope Unit `Aggressor` → Faction `Underworld`. Stats unchanged.
- Voice: Tyber Zann's space lines, 15 select / 14 move / 14 attack.
- AI job: `UnderworldFleetJobs` row `Artillery` / `Quality`.

## Important Values

- Length 210 = 1.2 × 175 (source `Scale_Factor`). Size 87.80 × 49.87 × 210. Navigation radius 108. Banked height -26.66..26.68.
- 16 hardpoints: Aggressor ids and order, positions × 1.2. 6 `PointDefense` (4 → 6, 2026-12-23).
- Guns 1,739 damage/s × 1.3 = 2,261 (was 2,219).
- Roles `Balanced | AntiStrikecraft | Artillery`.

## Edge Cases

- Third Underworld capital ship → `ShipRoleRoster.ClassMates` compares only Underworld capitals (`MIN_CLASS_MATES` 3), no longer all factions. Aggressor lost `Dps`, `Fragile`, `Slow`, `AntiCapital`. Rerun the role step of all three after a stat change.
- Xyston superlaser: 40,000 against capitals since 2026-12-23 (was 80,000); hull + shields 63,000 → the Merciless survives one beam. No code spares heroes; they survive on hit points.
- Change to the Aggressor → rerun `MercilessBuilder` `.Art`, `.Build`, `.Register`, `.Roles`, then `Verify.cs`.

## Files

- `Tools/Blender/Merciless/` — README, rebuild order, `Verify.cs`.
- `Assets/Prefabs/Models/Ships/Underworld/{Models/Merciless,View/MercilessShipView}.prefab`
- `Assets/Settings/Data/Ship/Underworld/MercilessShipData.asset`

## TODO

- In-game check (user): cloak on and off, ion → plasma combo, dark hull readability, voice, placement, wreck.
- EditMode tests not run.
