# Underworld space station levels 1-5

- Source: Forces of Corruption `corruption/Data`: `models.meg` `UB_01_STATION.ALO` to `UB_05_STATION.ALO` plus 7 attached pieces, `textures.meg` `UB_station`, `UB_station_bump`, `UB_girder`, `W_BuildingLights_2`, `config.meg` `STARBASES_UNDERWORLD.XML`, `Patch2.meg` `HARDPOINTS_UNDERWORLD.XML`. Original rights stay with their owners.
- Vanilla level N = our level N. Attached pieces per level: 2 / 2 / 3 / 4 / 7 (`Anchors.json`). Most weapon art is part of the hull.
- Left out: the Main Cannon (`UB_03_STATION_HP03_GUN`, level 3+: no hardpoint, no model), `W_blast*` damage overlays, shadow volumes, collision boxes, empty attachment files (`_FB`, `_LC`, `_MD`, …).
- Meshes are built from the audited binary geometry, not through ALAMO: exact normals, UVs and triangles, minus two or three degenerate or doubled faces per hull.
- Scale 0.3206 units per source unit: level 5 is 299.30 units wide, the size of the Rebel, Empire and Republic stations. One origin for every level (the middle of level 1).
- Hull `EmpireAtWar/Ship Lit`, team mask = authored albedo alpha (13.6%), rim strength 0. Girders URP Lit cutout, two-sided. Lights: RGB only, overlay color 1.1.
- Weapons: the shared station loadout of `../SpaceStations/BuildStationArmament.cs`, identical to the other four factions.
- Hardpoint ids: 0 shield generator, 1-17 vanilla weapon positions (`../SpaceStations/Underworld.json`), 18-56 generated mounts without own art. Vanilla mass drivers (13, 14, 17) mount `StationMediumQuadTurboLaser`, vanilla plasma turrets (15, 16) `StationHeavyMissileLauncher`. Id 15 is the embedded plasma turret on purpose: the armament builder copies the art of the first missile mount.

## Rebuild

From the repository root, `<work>` = any empty folder:

1. `uv run --no-project --with pillow python Tools/Blender/UnderworldSpaceStation/Prepare.py --work <work>`
2. `blender.exe -b --python-exit-code 3 --python Tools/Blender/UnderworldSpaceStation/Convert.py -- <work>` (portable 3.6.23; also writes `Anchors.json`)
3. `python Tools/Blender/UnderworldSpaceStation/Stage.py --work <work>`
4. `unity command script run --file Tools/Blender/UnderworldSpaceStation/BuildStation.cs --entry UnderworldStationBuilder.Build --timeout 600 --json`
5. `unity command script run --file Tools/Blender/SpaceStations/BuildStationLevels.cs --args '["Underworld"]' --timeout 600 --json`
6. `./Tools/Blender/SpaceStations/Update-StationArmament.ps1 -Faction Underworld`, then the same with `-Inspect`
7. `BuildStation.cs --entry UnderworldStationBuilder.Finish` (wrecks, second-station preview, icon, registrations), then `.SetRadius --args '[261]'`
8. `unity command script run --file Tools/Blender/UnderworldSpaceStation/Verify.cs --json`; renders: `Render.cs --args '["<folder>"]'`
