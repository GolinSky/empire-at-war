# Clone Z-95 Headhunter (A2) — RaW art

- Source: Republic at War Workshop `1129810972`, `Data/Art/Models/REV_Z95.ALO` (1,821,081 B; the `Space_Model_Name` of `Clone_Z95_Fighter` in `Units_space_republic_clone_z95.xml`). SHA-256 `2ba9a57937d33ae2ff419d24ca95d0fb59e92f67ce68b042de095dccac5842d8`. Original ALO/DDS unchanged (rehashed after conversion).
- Not used: `ReV_z95_clone_fighter.ALO` (GUI model) and `NV_Z95_I3.ALO`.
- Plan: vault `TODOs/Features/Squadron_Import_Z95`; parent `TODOs/Features/Squadron_Roster_Expansion`.

## Run order

1. `python Tools/Blender/CloneZ95/Prepare.py` → audit + lossless PNGs into `Temp/SquadronImport/CloneZ95/Output`.
2. `blender.exe` (portable 3.6.23) `--background --factory-startup --python Tools/Blender/CloneZ95/Convert.py` → blend, FBX, round-trip checks, icon. Separate process: the shared Blender MCP instance is not touched by conversion.
3. `unity command script run --file Tools/Blender/CloneZ95/BuildArt.cs --entry CloneZ95Art.Apply --json` → art folders, materials, icon, geometry-only `CloneZ95.prefab`.
4. `unity command script run --file Tools/Blender/CloneZ95/BuildGameplay.cs --entry CloneZ95Gameplay.Apply --json` → `CloneZ95SquadronView`, `CloneZ95ReinforcementView`, `CloneZ95SquadronData` from the ARC-170 donor. No registry writes.
5. `Verify.cs` (`CloneZ95Verify.Run`) → helper scan, missing script/material checks, owned-palette renders into `Temp/SquadronImport/CloneZ95/Previews`. `Inspect.cs` (`CloneZ95Inspect.Run` / `.Donor`) dumps hierarchy and serialized fields.

## Source facts

- 9 bones (`Root`, `Root`, `MuzzleA_00/01`, `MuzzleB_00/01/02`, `PE_Z95 Right`, `PE_z95 Left`), 10 meshes, 13,738 triangles.
- Visible: `Hull` 2,878 tris (`MeshBumpColorize.fx`, `REP_Z95_Diffuse/Normal.dds`), `Engine Mesh` 96 tris (`MeshAdditive.fx`, `NV_Engines_Purple.dds`). Visible total 2,974 tris/craft → 17,844 per 6-craft squadron.
- Helpers kept in blend/FBX, dropped from prefabs: `Collisionmesh`, 7 × `*Shadowmesh`.
- Bow `-Y`, up `+Z` in source → Unity bow `+Z`. Visible source size 7.85 × 7.20 × 1.16 (wingspan × length × height).
- Muzzles: `MuzzleA_00/01` wingtip lasers (x ±3.83); `MuzzleB_00/01/02` under-nose warheads. No S-foil/wing-state geometry or ALA used; static flight pose only.

## Conversion decisions

- Both `Root` bones carry a 5.96e-8 rotation term (one float32 ulp). `Convert.py` snaps a `Root` matrix to identity only within 1e-6 so the shared worker's identity-Root repair applies; recorded in `Evidence/ConversionVerification.json` → `snappedRootBones`.
- Helper meshes 2–9 use the `helper-normal-representability` exception (shadow-volume normals are not representable in Blender custom normals); the worker refuses it for visible art.
- Source → Blender → FBX: bone head/parent check max error 4.4e-7; topology/UV fidelity passed with the worker's default limits.
- Hull diffuse alpha is 0 everywhere → no team mask. Team colour uses HSV livery on the maroon markings: `_TeamLiveryHue 0.96`, range `0.07`, min saturation `0.2`, strength `1` (markings: median hue 0.96, saturation ≈0.33, ≈6% of texels). Engine glow unchanged. `Evidence/PaletteSheet.png`: unowned, blue, green, white, placement.
- Normal map: DirectX source → Unity green-channel flip (ARC-170/Luke convention).

## Unity result

- `CloneZ95.prefab`: root scale 1, visible member 3.921 × 0.578 × 3.600 (length 3.6, ARC-170 is 4).
- `CloneZ95SquadronView.prefab`: 6 × `FighterHardPoint`; per member `Laser` (`WeaponHardPoint`, `CloneZ95Laser = 182`) at `MuzzleA_00` and `MissileLauncher` (`FighterTorpedoHardPoint`, `CloneZ95Missile = 183`, one warhead per attack run) at `MuzzleB_00`. Hardpoint IDs: laser `2i`, missile `2i+1`. 12 hardpoints, 18 injectables, 12 fog renderers (hull + engine glow).
- Single laser per craft sits on the port wingtip (ARC-170 precedent); `MuzzleA_01`, `MuzzleB_01/02` unused.
- Formation spacing 5; formation radius 15.83; navigation radius 18; selection diameter (×1.15 / 0.828 visible sprite fraction) 43.97.
- `CloneZ95ReinforcementView.prefab`: 6 hologram members, box collider 28.92 × 1.78 × 15.60.
- `CloneZ95SquadronData.asset`: 6 members, hull 267 / shields 25 per craft (1,602 / 150), cruise/combat 68/77, accel 25, turn 100, bank 50; loadout `182 × 6`, `183 × 6`. Provisional; Phase C tunes.
- Helper scan: 0 strippable helpers; 0 missing scripts/materials; no ARC-170 GUIDs left in any Z-95 prefab.
