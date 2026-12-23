# IPV-1 Patrol Corvette

- Source: Forces of Corruption / base game `NV_IPV1.ALO` + `NV_IPV1.dds` (256 x 256), read from the installed MEG archives. Archive, member and SHA-256: `Evidence/Provenance.json`.
- Plan: vault `TODOs/Features/Merchant_Space_Dock` → `Pirate Ships`. Guide: vault `AssetPipeline/Guides/ALO_MODEL_IMPORT_GUIDE`.
- `ShipType.IPV1 = 501`. Sold to every faction → views in the generic `View` Addressables group.

## Run

1. `uv run --with pillow python Tools/Blender/IPV1/Prepare.py Temp/BlenderConversion/IPV1`
2. `blender.exe -b --python Tools/Blender/IPV1/Convert.py -- Temp/BlenderConversion/IPV1` (own background Blender 3.6.23; the shared MCP instance is not used)
3. `unity command script run --file Tools/Blender/IPV1/<File>.cs --entry <Class>.Main --timeout 100 --json`:
   `BuildArt` (`BuildIPV1Art`) → `BuildShip` (`BuildIPV1Ship`) → `Render` (`RenderIPV1`) → `Register` (`RegisterIPV1`) → `Verify` (`VerifyIPV1`)

- `BuildShip` copies the donor files again on every run and keeps the GUIDs. It resets hand edits. It moves nothing in other groups.
- `BuildArt` and `BuildShip` keep the AO map and its material values. Changed FBX → bake again after `BuildShip`:
  `unity command script run --file Tools/ShipAo/BakeShipAo.cs --entry ShipAoBake.Run --args '["Assets/Art/Materials/Models/PirateShips/IPV1/IPV1_Hull.mat"]' --timeout 580 --json`
- Then run `PirateShipRosters.Apply` in `Tools/DockShop/PirateShipRosters.cs`: rosters, prices, limits, AI jobs and role flags.

## Conversion

- Hull 610 triangles. Helpers `Shadow`, `Collision`, `Shield`, `EnginesCollision` stay in the FBX and `.blend`; `UnitHelperMeshStripper` removes them from the prefabs.
- The importer drops the vertex normals and smooths every edge → `Convert.py` writes the ALO's own normals back.
- Shadow volume: 1,948 → 490 triangles, because the importer welds its zero-width faces. Nothing uses that mesh.
- FBX round trip: position error 0.0000117 source units, UV 0, normals 0.0000002, bones 0.000001 (`Evidence/ConversionReport.json`).

## Size

- Vanilla model length 141.0 (IPV-1) and 160.2 (Corellian Corvette), both at `Scale_Factor` 0.5. Project Corvette = 15.8 → IPV-1 = 13.9 (CR70 = 13.65).
- Visible hull 6.996 x 2.913 x 13.900, bow +Z, view root scale 1.

## Hardpoints

| Id | Name | Source bone | Arc (° from bow, + starboard) |
|---|---|---|---|
| 0, 1 | `Laser_0`, `Laser_1` (dorsal) | `MuzzleA_00`, `MuzzleA_01` | -74..168, -166..75 |
| 2, 3 | `Laser_2`, `Laser_3` (port) | `MuzzleA_02`, `MuzzleA_03` | -170..23, -171..20 |
| 4, 5 | `Laser_4`, `Laser_5` (starboard) | `MuzzleA_04`, `MuzzleA_05` | -21..171, -18..172 |
| 6 | `Laser_6` (ventral) | `MuzzleA_06` | -180..180 |
| 7 | `EnginesUnit` | `engines` | |
| 8 | `ShieldGenerator` | none: hull surface at z = -4.6 | |

- Arcs: `HardPointArcProbe`, outer edges of the clear spans; gaps of 4–10° inside them are the gun's own cowl.
- `ShieldGenerator` is not in the plan. `CorvetteLoadoutTests` requires one on every corvette, and CR70 has one.
- Three engine plumes, width 0.9, at the three nozzles. The source glow is a particle system → no glow mesh.

## Choices

- Donor for components and every value the plan does not set: CR70 (turn 60, bank 39°, height tier 7, range 750, regeneration, roles). Navigation radius 10.6 = CR70 10.4 x length ratio.
- Sounds and voices: Corellian Corvette entries; CR70 has none.
- No team paint: grey albedo (mean saturation 0.06), source alpha is the gloss map. All eight owner renders are identical. The battle marker and rings show the owner.
- No normal map or emission: the source has none.
- AO: `IPV1_Hull_AO.png`, baked on UV2, strength 0.65, on the live and the wreck hull (vault `AssetPipeline/Guides/SHIP_AO_BAKE`).
