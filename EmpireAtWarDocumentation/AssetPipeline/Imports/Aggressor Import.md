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
- Plan values: hull 32,000; shields 12,000; speed 25; price 9,000 (user 2026-12-25, was 7,500: it beat every tested CIS ship at equal credits in the simulator); build 58 s (user 2026-12-23: Underworld units build 10% faster; was 65); population 10.
- Ion and plasma mega cannon health ×2 (user 2026-12-24): 3,812 → 7,624 each. `healthWeight` 2 on both, `HardPointBudgetMultiplier` 1.5 × 19 / 17 → the other 14 hardpoints keep their health.
- Copied from ISD I (not in the plan): level 4, max count 3, turn 10 / acceleration 5, radar 1125, shield tier 3, height tier `Low`.
- `WeaponDamageMultiplier` 1 (ISD I has 1.3; the plan's damage has no multiplier).
- Artillery capital (user, 2026-12-23): hits hard, fragile, holds at missile range. `usesArtilleryStandoff` on, ability `FullSalvo` (`ShipAbilityCatalogTests` requires it on every standoff ship).
- Weapons: 2 `HeavyOctupleTurbolaser`, 2 bow cannons, 4 `HeavyDualMissileLauncher`, 6 `PointDefense` (user, 2026-12-23: 4 → 6). 1,739 damage/s (was 1,707). No hangar.
- Full Salvo (20 s): launchers fire twice as fast, all other guns at a third of the rate, bow cannons included.
- Bow cannons: `IonMegaCannon` → `AggressorIonMegaCannon` (430), `PlasmaMegaCannon` → `AggressorPlasmaMegaCannon` (431). Range 1,072.5 = Heavy Dual Missile Launcher; damage and 30 s reload unchanged.
- Ion mount `salvoFollower` = plasma mount, empty elsewhere. Both weapons are scoped to the Underworld faction: the Merciless mounts them too.
- Shield regeneration: `UnderworldShipShieldRegenTiersData`, tier 3.
- Roles `Balanced | AntiStrikecraft | Artillery`: 6 point defense > 4 launchers, so `MissileSpecialist` is gone; label only, the ship was already back row and capitals never pick squadrons (since the [[AssetPipeline/Imports/Merciless Import|Merciless]] the class median is Underworld-only), proposed by `ShipRoleRules` → rerun `AggressorBuilder.Roles` after a weapon change.
- AI job: `UnderworldFleetJobs` row `Artillery` / `Quality`.

## Hardpoints

- Id = `ShipUnits` index. Path under `AggressorShipView/BankingBody/`.
- 0 `TurbolaserLeft`, 1 `TurbolaserRight`, 2 `ShieldGenerator`, 3 `Engines`, 4 `IonMegaCannon`, 5 `PlasmaMegaCannon`, 6–7 `MissileLauncherForward*`, 8–9 `MissileLauncherAft*`, 10–11 `PointDefenseBow*`, 12–13 `PointDefenseWing*`, 14–15 `PointDefenseAft*` (belly of the lower engine boom, (±4.27, -20.59, -52.15)).
- Muzzle = hardpoint transform. `IonMegaCannon` (0, 9.56, 80.13), `PlasmaMegaCannon` (0, -12.62, 85.46), root space.
- Cannon arcs -20..20 (source 40°). Turbolasers -135..20 / -20..135: wider than the source 40°, so they also cover their own side.
- `mainBattery` off on all weapons → its muzzle blast scales with shot width and would be huge for the plasma shot.

## Important Values

- Source: FoC `uv_kraytclassdestroyer.alo` + 5 `Model_To_Attach` models; 3,574 triangles, one 512 px texture set.
- Length 175 units (user: similar to an Imperial-class Star Destroyer; ISD I 168, Tector 180). Size 73.17 × 41.56 × 175. Navigation radius 90. Banked height -22.22..22.23.
- FBX round trip: position error 0.000046 source units, UV 0, normals 0.0000002.
- Lights ≈ 0.0094 per hull pixel, stable across zoom.

## Edge Cases

- Artillery hold distance uses launchers (and main batteries, none here) → at ~1,050 units the turbolasers (range 877.5) are out of reach.
- Saves made before Full Salvo: `BattleSaveValidator` adds a ready slot; new hardpoints load at full health.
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
