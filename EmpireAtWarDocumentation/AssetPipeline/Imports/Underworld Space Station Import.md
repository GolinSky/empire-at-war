---
type: integration-record
created: 2026-12-22
updated: 2026-12-23
tags:
  - underworld
  - space-stations
  - alo
  - asset-pipeline
system:
  - asset-pipeline
  - units
---
# Underworld Space Station Import

Plan: [[TODOs/Features/Underworld_And_Black_Sun_Import]]. Guide: [[AssetPipeline/Guides/SPACE_STATION_MODEL_IMPORT_GUIDE]]. Tooling and rebuild: `Tools/Blender/UnderworldSpaceStation/README.md`.

## Decision

- `UB_01`–`UB_05_STATION.ALO` = our levels 1–5. Attached pieces per level: 2 / 2 / 3 / 4 / 7.
- Main Cannon left out: no hardpoint and no model. Why: a visible gun that never fires misleads.
- Meshes built from the audited ALO geometry in background Blender → exact normals and UVs. Avoid: ALAMO (drops normals, welds vertices).
- Weapons: the shared station loadout, same as the other four factions (user, 2026-12-23), point defense included. No mass drivers.
- Vanilla mass driver positions → `StationMediumQuadTurboLaser`; vanilla plasma turrets → `StationHeavyMissileLauncher`.
- Added mounts have no own art, as Republic and CIS. Attached pieces are 25–59 units long, too large to copy.
- Hangar: `AssaultFighter` (cheap layer, price 300) = `TIEFighter` layer and price → reserve 12, active 3.
- No hangar hardpoint: no faction station has one.

## Important Values

- Scale 0.3206 per source unit; level 5 = 245.8 × 358.6 × 299.3 units. Farthest hull corner from the root 237.5.
- `stationRadii` 261 (hull corner + 10%, same value as the Separatist station).
- Level 1: one each of `StationHeavyQuadTurboLaser`, `StationMediumQuadTurboLaser`, `StationHeavyMissileLauncher`, `StationMediumProtonTorpedo`, `StationQuadIonCannon`, `StationPointDefense`, `StationLaser`; × 1 / 2 / 4 / 6 / 8.
- 7 / 14 / 28 / 42 / 56 weapons; damage per level equals the other factions.
- Lights: overlay color 1.1; average 0.0082 light per hull pixel at color 1.

## Edge Cases

- 18 source hardpoints (others: 17) → `BuildStationArmament.cs` takes the first generated id from the mount table.
- `ShipWreckBuilder` puts wrecks into group `View` → `Finish` moves them to `UnderworldUnitViews`.
- First missile mount (id 15) must have embedded art: `BuildStationArmament.cs` copies its art to every added missile mount.

## TODO

- In-game check: size, team color, launch point, wreck, second-station placement.
- AO baked 2026-12-23: `UnderworldSpaceStation_Hull_AO.png`, one map for 5 levels + 7 attachments on UV2 ([[AssetPipeline/Guides/SHIP_AO_BAKE]]).
