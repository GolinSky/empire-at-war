---
type: integration-record
created: 2026-12-22
tags:
  - alo
  - unity
  - underworld
  - stealth
system:
  - asset-pipeline
  - units
---
# Vengeance Import

Plan: [[TODOs/Features/Underworld_And_Black_Sun_Import]]. Procedure: [[AssetPipeline/Guides/ALO_MODEL_IMPORT_GUIDE]]. Tooling and rebuild order: `Tools/Blender/Vengeance/README.md`.

## Important Values

- `ShipType.Vengeance = 402`, Underworld, `ShipClass.Cruiser`.
- Hull 14,000, shields 0, speed 45, price 3,500, build 32 s, population 4.
- Level 3, max count 20 → copied from Arquitens.
- Weapons: 2× `HeavyQuadMassDriver`, 2× `DualHeavyTurboLaser` = 398 damage/s before accuracy and armor. Engines hardpoint. 5 health units.
- Ability: `Cloak`. No hangar, no point defense, no self-destruct.
- Size: 31.9 × 49.5 × 44.4 units. Length = ISD I 168 × source ratio 169.7 / 642.5.
- Turn 45°/s, turn acceleration 45, radar 1,095 (Arquitens). Bank 15°, navigation radius 31, tier `Highest`.
- AI: `FleetJob.Line`, grade `Quality` (Arquitens job); `Anchor`, `LastResort` until the capitals unlock. Roles: Balanced, Dps, AntiCapital.
- Sounds: Nebulon-B row of `ShipSfxData` (source unit uses the Nebulon engine loops); voices = faction set.

## Decision

- Hull center 7 units above the flight height. Why: the 49.5-unit keel would cross the Acclamator height band (top 87.3); saved bottom = 87.7.
- Shield shell stays in the prefab although shields are 0. Why: `CloakComponent.shieldRenderer` is mandatory. It never shows: `ShieldVisuals` keeps it off while `HasShields` is false.
- `ShieldRegenMultiplier = 0`. Why: `UnitStrengthMark.From` adds regeneration × 60 s to durability even without shields.

## Edge Cases: first ship with 0 shields

- Health, shield visuals, shield audio, `CombatMatchup`, save/load, simulator → every division is guarded; no code change.
- Health overlay, ship card and group card show an empty shield bar, as TIE squadrons do today. Tooltips hide the row.
- **Open:** automatic Cloak never fires. `AutoPowerSituation` needs `Cornered` = heavy *shield* loss + low hull; `AutoPowerMonitor.Sample` returns `None` at 0 maximum shields. The AI and the player's Auto Power never cloak the Vengeance; the manual button is not affected.
- Guard: `ShipAssetIntegrityTests.ShipsWithoutShields_HaveNoRegenerationAndNoShieldGenerator`.

## TODO

- [ ] Decide what triggers automatic Cloak on a ship without shields.
- [ ] AO bake (`ShipAoBaker`) not done.
- [ ] In-game acceptance: arcs, cloak look, selection ring, height above the flight plane.
