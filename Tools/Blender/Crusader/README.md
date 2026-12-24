# Crusader-class Corvette (Crusader gunship)

- Source: vanilla Forces of Corruption, `UV_CrusaderClassCorvette.alo` (`corruption/Data/models.meg`), two 512 px textures (`textures.meg`), unit and hardpoint XML (`config.meg`).
- Underworld ship `400`. Stats and loadout: plan `TODOs/Features/Underworld_And_Black_Sun_Import`; level and max count copy the Tartan.
- Runtime hull: `UV_CrusaderClassCorvette_LOD1` (1,482 triangles). In this model `LOD1` is the full hull and `LOD0` (1,154) the reduced copy; both together are the 2,636 of the research note. `LOD0`, shadow, collision, `Plane01` and the muzzle flash cards stay in the FBX only.
- Length: 150 m x 0.105 units/m = 15.75 units, the length of the CR90 and Raider. 150 m comes from a fan database, not a canon source; change `LENGTH` in `BuildCrusader.cs`.

## Mapping

| Source bone | Hardpoint | Arc (own side positive) |
|---|---|---|
| `MuzzleA_00`, `_01` (bow) | 2 dual lasers | -180 .. 180 |
| `MuzzleA_02`, `_04`, `_05` / `_07`, `_09`, `_10` | 6 dual lasers | -180 .. 180 |
| `MuzzleA_03`, `_06` / `_08`, `_11` | 4 point defense | -180 .. 180 |
| `p_CrusaderEngines` (moved onto the stern) | engines | |
| dorsal emitter dome | shield generator | |

- Ability: Boost Weapon Power, as the Tartan (user, 2026-12-22). `CrusaderBuilder.SetWeaponPower` writes the ability and places 5 alert lamps with `WeaponPowerBeaconSetup`; `Build` calls it, and it can run alone. The body is named `BankingBody` so the lamps bank with the hull.
- `MuzzleB_00` (vanilla laser defense emitter) is unused.
- Donors: CR90 view (engine, shield generator, no hangar), Tartan data, CR90 engine and explosion sounds. Voices: own vanilla set (`Tools/Audio/UnitDialogue.md` → `Underworld`).

## Art

- Source albedo alpha is a gloss map, not a livery mask. `Stage.py` paints one worn team panel per bow side and per nacelle, inside the engraved panel lines.
- Exhaust slits are painted in the albedo; the 12 triangles are copied into `Crusader_EngineGlow.asset` with the Engine Glow shader so they fade with thrust.
- Window dots (`Crusader_Lights.png`, 0.036% lit texels, `_EmissionColor` 8): 0.0043 average light over 4 angles x 3 zooms, stable across zoom. Below the Tector target 0.010 because the color is at the guide's limit of 8.
- Atlas V coordinates are negative (repeat wrap); use `Mathf.Repeat` when testing UV regions.

## Rebuild

`CRUSADER_WORK` sets the work folder (default `Temp/CrusaderImport`).

1. `python -B Tools/Blender/Crusader/Prepare.py`
2. `python -B Tools/Blender/Crusader/Convert.py` (own background Blender 3.6.23)
3. `python -B Tools/Blender/Crusader/Stage.py`
4. `unity command script run --file Tools/Blender/Crusader/<file> --entry <entry> --json`: `BuildCrusader.cs` `CrusaderBuilder.Build` → `Render.cs` `RenderCrusader.Main` → `BuildCrusader.cs` `CrusaderBuilder.Register` → `Verify.cs` `CrusaderVerify.Run`.
