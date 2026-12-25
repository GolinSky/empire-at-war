---
type: integration-record
created: 2026-12-22
updated: 2026-12-23
tags:
  - underworld
  - ship
  - alo
  - asset-pipeline
system:
  - asset-pipeline
  - units
---
# Keldabe Import

Plan: [[TODOs/Features/Underworld_And_Black_Sun_Import]]. Tooling, socket mapping, rebuild: `Tools/Blender/Keldabe/README.md`.

## Decision

- `ShipType.Keldabe = 404`, capital, vanilla FoC `UV_KedalbeBattleship.alo` + 8 hardpoint attachments.
- Scale 168 / 643 per source unit: our Imperial star destroyer length ÷ vanilla `EV_StarDestroyer.ALO` length → converted 86.2 × 52.0 × 148.5. User 2026-12-23: too small → 95.8 × 57.8 × 165.0, scaled on the model transform (mesh, UV2 and AO map unchanged).
- Shield-leech dish → shield generator. Shield leech is not built.
- Hull and attachments joined → 1 hull renderer, 1 light renderer in the same object space (scorch marks line up).
- Hidden source mesh `engine` → two glow meshes, one per engine hardpoint.
- Arcs wider than vanilla (100–180° → 200–270°), as the Bulwark II mounts.

## Important Values

- User buff 2026-12-23 (close to ISD I): hull 32,000 → 42,000, shields 15,000 → 26,000, price 6,800 → 7,000, damage multiplier 1 → 1.3, +4 `DualHeavyTurboLaser`, +4 `PointDefense`.
- Second user buff 2026-12-23: hull 42,000 → 46,000, shields 26,000 → 28,000, squadrons; price unchanged.
- Third user buff 2026-12-24 (user asked for a buff and a higher price without numbers): hull 46,000 → 48,000, shields 28,000 → 36,000, damage multiplier 1.3 → 1.8, price 7,000 → 8,500. Why: lore puts it about a third above the Aggressor (1,739 damage/s) and dearer; priced at the ISD II's value per credit. Role Brawler → Balanced.
- Price and population raised 2026-12-25 (user): price 8,500 → 11,000, population 8 → 12. Why: Underworld beat CIS in a player-build match, and in the simulator the Keldabe beat every tested CIS ship at equal credits and equal population. Stats unchanged.
- Hull 48,000, shields 36,000, speed 30, price 11,000, build 54 s (user 2026-12-23: Underworld units build 10% faster; was 60), population 12. Level 4 and max count 10 from Bulwark II.
- 4 `HeavyOctupleTurbolaser`, 2 `HeavyDualIonCannon`, 2 `HeavyQuadMassDriver`, 4 `DualHeavyTurboLaser`, 8 `PointDefense` → 1,277 × 1.8 = 2,298 damage/s. 1 shield generator, 2 engines, 1 hangar: 24 hardpoints.
- User 2026-12-23: point defense 4 → 8 (base damage 1,213 → 1,277). Ids 20–23, after the hangar: 2 under the bow keel (∓3, −29.2, 62), 2 on the stern wing decks (∓41, −1.6, −38).
- Hangar, bays as on the ISD I: Assault Fighter reserve 5, StarViper 3, Skipray Blastboat 4, 1 active each; `HangarMaxActive` 3, first launch 4 s, interval 1 s. `HangarBay` is id 19 on the sloped front face of the ventral keel (x 0, z 17); launch point 12 units below. Hangar destroyed → launches stop.
- First buff's mounts: 2 on the wing deck, 2 on top of the engine fins, point defense 2 on the neck and 2 under the fins. No turret art exists to copy.
- Main batteries: every heavy gun except the stern mass driver.
- Roles `Brawler`, `Fast`, `Carrier`; medians are the faction's own since the Merciless made it 3 capitals. `Carrier` → the AI lands it in the back line, as the ISD I.
- Abilities (user 2026-12-23): Power to Shields, Power to Weapons, in that slot order. `KeldabeBuilder.SetPowerAbilities` renames the body to `BankingBody` and places five alert lamps (`WeaponPowerBeaconSetup`). Saves without slots gain both (`BattleSaveValidator.MigrateShipAbilities`).
- Bank 23.4° (every capital this wide), not the Bulwark II 31.2°.
- AI job: Anchor, Quality.
- Height tier `Low`: banked hull is ±45.5 units → 12.7 below the lowest `LowMid` hull, 9.6 above the highest `Lowest` hull. `LowMid` (Bulwark II) would overlap Assault Frigate Mk II, MC75, DHOmni and Peleset.
- Engine and explosion sounds from MonCalCruiser (vanilla uses Calamari sounds); voice = own vanilla set (`Tools/Audio/UnitDialogue.md` → `Underworld`).

## Edge Cases

- `hp_shl_00.alo`: mesh `HP_SHL_00_shadow` is the visible one, `HP_SHL_00` is the shadow volume → pick by shader, not name.
- FoC `MeshBumpColorize` albedo alpha = team mask, high = team color → do not invert.
- `EditorUtility.CopySerialized` copies the asset name too → set `asset.name` again.

## TODO

- In-game check: arcs, plumes, wreck, team color.
- A changed Underworld capital moves the medians → rerun `KeldabeBuilder.SetRoles`.
- AO baked 2026-12-23: `Keldabe_Hull_AO.png` on UV2 ([[AssetPipeline/Guides/SHIP_AO_BAKE]]).
