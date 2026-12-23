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
- Hull 22,100 (user, 2026-12-23: +30%; before 17,000, import 14,000), shields 0, speed 45, price 4,800 (user, 2026-12-23; before 4,000, import 3,500), build 29 s (user 2026-12-23: Underworld units build 10% faster; was 32), population 4.
- Level 3, max count 20 → copied from Arquitens.
- Weapons: 2× `HeavyQuadMassDriver`, 2× `DualHeavyTurboLaser`, 4× `MediumQuadTurbolaser` = 554 damage/s × `WeaponDamageMultiplier` 1.7 (user, 2026-12-23: 900–1,000) = **941 damage/s** before accuracy and armor, at most 57 shots per minute. Per shot: mass driver 2,450, heavy turbolaser 747, medium turbolaser 529 (4 guns, 398 damage/s, 27 shots until 2026-12-23). Engines hardpoint. 9 health units; engines keep index 4.
- Added mounts: 2 on the empty dorsal turret rings, 2 on the outer faces of the gun pods; no turret art. Bearing: 8 guns within 15° of the bow, 5 at 45°, 3 abeam, 0 dead astern.
- `mainBattery` on the mass drivers only → muzzle blast (3.6 units, other turbolasers 6) and firing haze; the ship keeps its target within 15° of the bow while a mass driver reaches it.
- Ability: `Cloak`. No hangar, no point defense, no self-destruct.
- Size: 31.9 × 49.5 × 44.4 units. Length = ISD I 168 × source ratio 169.7 / 642.5.
- Turn 45°/s, turn acceleration 45, radar 1,095 (Arquitens). Bank 15°, navigation radius 31, tier `Highest`.
- AI: `FleetJob.Line`, grade `Quality` (Arquitens job); `Anchor`, `LastResort` until the capitals unlock. Roles: Balanced, Dps, AntiCapital (Brawler at price 4,000; durability per credit fell to 4.6 at 4,800).
- Sounds: Nebulon-B row of `ShipSfxData` (source unit uses the Nebulon engine loops); voices = own vanilla set (`Tools/Audio/UnitDialogue.md` → `Underworld`).

## Decision

- Hull center 7 units above the flight height. Why: the 49.5-unit keel would cross the Acclamator height band (top 87.3); saved bottom = 87.7.
- Shield shell stays in the prefab although shields are 0. Why: `CloakComponent.shieldRenderer` is mandatory. It never shows: `ShieldVisuals` keeps it off while `HasShields` is false.
- `ShieldRegenMultiplier = 0`. Why: `UnitStrengthMark.From` adds regeneration × 60 s to durability even without shields.

## Edge Cases: first ship with 0 shields

- Health, shield visuals, shield audio, `CombatMatchup`, save/load, simulator → every division is guarded; no code change.
- Health overlay, ship card and group card show an empty shield bar, as TIE squadrons do today. Tooltips hide the row.
- Automatic Cloak (fixed 2026-12-23, `475cf02ef`): at 0 maximum shields Auto Power samples hull loss in place of shield loss → cornered when hull < 35% and hull was lost in the last 3 s, hostile in radar. Ships with shields keep the old rule.
- Guard: `ShipAssetIntegrityTests.ShipsWithoutShields_HaveNoRegenerationAndNoShieldGenerator`.

## TODO

- [x] Automatic Cloak on a ship without shields: hull loss (user decision 2026-12-23).
- [x] AO baked 2026-12-23: `Vengeance_Hull_AO.png` on UV2 ([[AssetPipeline/Guides/SHIP_AO_BAKE]]).
- [ ] In-game acceptance: arcs, cloak look, selection ring, height above the flight plane.
