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
- Hull 42,000, shields 26,000, speed 30, price 7,000, build 60 s, population 8. Level 4 and max count 10 from Bulwark II.
- 4 `HeavyOctupleTurbolaser`, 2 `HeavyDualIonCannon`, 2 `HeavyQuadMassDriver`, 4 `DualHeavyTurboLaser`, 4 `PointDefense` → 1,213 × 1.3 = 1,576 damage/s. 1 shield generator, 2 engines: 19 hardpoints.
- New mounts: 2 on the wing deck, 2 on top of the engine fins, point defense 2 on the neck and 2 under the fins. No turret art exists to copy.
- Main batteries: every heavy gun except the stern mass driver.
- Role `Brawler`.
- No abilities or hangar.
- Bank 23.4° (every capital this wide), not the Bulwark II 31.2°.
- AI job: Anchor, Standard.
- Height tier `Low`: banked hull is ±45.5 units → 12.7 below the lowest `LowMid` hull, 9.6 above the highest `Lowest` hull. `LowMid` (Bulwark II) would overlap Assault Frigate Mk II, MC75, DHOmni and Peleset.
- Engine and explosion sounds from MonCalCruiser (vanilla uses Calamari sounds); voice = own vanilla set (`Tools/Audio/UnitDialogue.md` → `Underworld`).

## Edge Cases

- `hp_shl_00.alo`: mesh `HP_SHL_00_shadow` is the visible one, `HP_SHL_00` is the shadow volume → pick by shader, not name.
- FoC `MeshBumpColorize` albedo alpha = team mask, high = team color → do not invert.
- `EditorUtility.CopySerialized` copies the asset name too → set `asset.name` again.

## TODO

- In-game check: arcs, plumes, wreck, team color.
- The role compares with every faction's capitals until the Underworld has 3 → rerun `KeldabeBuilder.SetRoles`.
- AO baked 2026-12-23: `Keldabe_Hull_AO.png` on UV2 ([[AssetPipeline/Guides/SHIP_AO_BAKE]]).
