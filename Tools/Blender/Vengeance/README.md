# Vengeance frigate import

- Source: vanilla Forces of Corruption `UV_VENGEANCE.ALO` + gun models `_HP_LFT_TB` (both sides, as in the hardpoint XML), `_HP_LFT_MDC`, `_HP_RGT_MDC`. Game files are only read.
- `ShipType.Vengeance = 402`, faction Underworld. Values: vault `AssetPipeline/Imports/Vengeance Import`.
- Guns are joined into the hull mesh (same atlas): 2,348 triangles, plus 32 light triangles. Excluded: `*_Blast`, muzzle flashes, `alDefault` markers. Shadow, collision and stealth shells stay in the FBX only.
- ALAMO drops vertex normals; `Prepare.py` reads them from the ALO and `Convert.py` restores them.
- Source alpha is the team area itself (two panels), so the mask is **not** inverted.

## Scale

- Length = 168 (our ISD I) x 188.5 x 0.9 (source length x scale) / 642.5 (source Star Destroyer) = **44.36** units; 31.9 wide, 49.5 high.
- Hull center sits 7 units above the flight height and bank is 15 degrees: otherwise the keel crosses the Acclamator's height band (`ShipHeightTierTests`).

## Hardpoints (id = `ShipUnits` index)

| Id | Weapon / system | Source bones | Yaw |
|---|---|---|---|
| 0, 1 | `HeavyQuadMassDriver` port, starboard | midpoint `MuzzleA_00/01`, `MuzzleA_02/03` | -22.5..22.5 |
| 2 | `DualHeavyTurboLaser` port | `MuzzleB_00` | -135..45 |
| 3 | `DualHeavyTurboLaser` starboard | `MuzzleB_01` | -45..135 |
| 4 | Engines | `engine2` (pod nozzle; `HP_E_Bone` floats above the pod) | |

## Rebuild

`<work>` = any scratch folder.

1. `uv run --with pillow python Tools/Blender/Vengeance/Prepare.py <work>`
2. `blender.exe -b --python-exit-code 3 --python Tools/Blender/Vengeance/Convert.py -- <work>` (portable 3.6.23 with the ALAMO add-on)
3. `uv run --with pillow --with numpy python Tools/Blender/Vengeance/Stage.py <work>`
4. `unity command script run --file Tools/Blender/Vengeance/BuildVengeance.cs --entry VengeanceBuilder.<Entry>` with `Art`, `Build`; then `Render.cs` / `RenderVengeance.Main`; then `Register`, `Roles`.
5. `Verify.cs` / `VerifyVengeance.Main`: read-only checks, throws on failure. Previews: `Logs/Vengeance/`.
