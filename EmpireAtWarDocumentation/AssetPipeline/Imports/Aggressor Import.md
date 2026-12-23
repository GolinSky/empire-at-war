---
type: engineering-reference
created: 2026-12-22
verified: 2026-12-22
system:
  - asset-pipeline
  - ships
acceptance: pending-user
---
# Aggressor Import

## Decision

- Underworld `ShipType.Aggressor = 403`, `ShipClass.Capital`. Plan: [[TODOs/Features/Underworld_And_Black_Sun_Import]].
- Plan values: hull 32,000; shields 12,000; speed 25; price 7,500; build 65 s; population 10.
- Copied from ISD I (not in the plan): level 4, max count 3, turn 10 / acceleration 5, radar 1125, shield tier 3, height tier `Low`.
- `WeaponDamageMultiplier` 1 (ISD I has 1.3; the plan's damage has no multiplier).
- Weapons: 2 `HeavyOctupleTurbolaser` + 2 bow cannons. No hangar, abilities or point defense → **nothing on the ship is built against squadrons**.
- Bow cannons: `IonMegaCannon` → `AggressorIonMegaCannon` (430), `PlasmaMegaCannon` → `AggressorPlasmaMegaCannon` (431). Total 1,175 damage/s with the turbolasers.
- Ion mount `salvoFollower` = plasma mount, empty elsewhere. Both weapons are scoped to unit `Aggressor` → keep the asset name `AggressorShipData`.
- Shield regeneration: `UnderworldShipShieldRegenTiersData`, tier 3.
- Roles `Fragile | Slow`, proposed by `ShipRoleRules` → rerun `AggressorBuilder.Roles` after a weapon change.
- AI job: `UnderworldFleetJobs` row `Anchor` / `Quality` (dearest underworld capital).

## Hardpoints

- Id = `ShipUnits` index. Path under `AggressorShipView/BankingBody/`.
- 0 `TurbolaserLeft`, 1 `TurbolaserRight`, 2 `ShieldGenerator`, 3 `Engines`, 4 `IonMegaCannon`, 5 `PlasmaMegaCannon`.
- Muzzle = hardpoint transform. `IonMegaCannon` (0, 8.07, 67.60), `PlasmaMegaCannon` (0, -10.65, 72.10), root space.
- Cannon arcs -20..20 (source 40°). Turbolasers -135..20 / -20..135: wider than the source 40°, so they also cover their own side.
- `mainBattery` off on all 4 weapons → its muzzle blast scales with shot width and would be huge for the plasma shot.

## Important Values

- Source: FoC `uv_kraytclassdestroyer.alo` + 5 `Model_To_Attach` models; 3,574 triangles, one 512 px texture set.
- Length 147.64 units = 564.6 / 642.5 (vanilla ISD) × 168. Size 61.73 × 35.06 × 147.64. Navigation radius 76. Banked height -18.74..18.76.
- FBX round trip: position error 0.000046 source units, UV 0, normals 0.0000002.
- Lights ≈ 0.0094 per hull pixel, stable across zoom.

## Edge Cases

- The hull ALO alone lacks both bow cannons, the turbolasers and the shield generator → always resolve `Model_To_Attach` in `hardpoints_underworld.xml` for underworld ships.
- Source muzzle bones of the bow cannons sit 3–4 units inside the barrel → moved to the barrel end.
- `FactionDefinition.ships` is a subclass of `DictionaryWrapper` → registration scripts must clear the cached dictionary through base types, or `ShipRoleRoster` misses the new row until a domain reload.
- Vanilla `W_BuildingLights_2` stores lights in alpha → bake alpha into color before import.

## Files

- `Tools/Blender/Aggressor/` — README, rebuild order, `Verify.cs`.
- `Assets/Prefabs/Models/Ships/Underworld/{Models/Aggressor,View/AggressorShipView}.prefab`
- `Assets/Settings/Data/Ship/Underworld/AggressorShipData.asset`

## TODO

- In-game check (user): bow kept on the target, ion → plasma combo, firing arcs, engine glow, shield, wreck, placement.
- EditMode tests not run.
