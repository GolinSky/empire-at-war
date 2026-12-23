# Kandosii-type Dreadnaught

- Underworld `ShipType.Kandosii = 406`, capital. Source: Awakening of the Rebellion 2.11 (Steam Workshop `1397421866`), `Data/ART/MODELS/Mandalorian_Kandosii.ALO` plus `Mandalorian_Kandosii_Turret_01…07.ALO`, textures `Consortium_Kandosii_One/Two/Bismarck(_B).dds`, `Hanger(_B).dds`, `Kandosii_lightmesh.dds`, `lights_grid_orange_desaturated_dense.dds`. Original rights stay with their owners.
- Unit data: `Data/XML/SPACEUNITSCAPITAL.XML` (`T_Kandosii_Dreadnaught`, `U_Kandosii_Dreadnaught`), `HardPoints_Mandalorian.xml`.
- Assembly (`Convert.py`), one mesh per source texture set:
  - `Kandosii_Fore` (6,955 triangles): `Hull`, `Cylinder01–06`, `Antenna_1`, turrets 03–07.
  - `Kandosii_Aft` (4,540): `Rear`. `Kandosii_Turret` (824): turrets 01–02. `Kandosii_Hangar` (500): `Hanger`.
  - `Kandosii_Lights` / `Kandosii_WindowLights` (768 each): additive light meshes.
  - `Kandosii_EngineGlow_Port/_Starboard` (588 each): the 14 discs of `Engine_Glow`, one mesh per engine hardpoint.
- Left out: `Exhaust` (plume shell), `Hanger_Lights`, 16 `LensEffect_*` quads, shadow volumes, the turret shadow meshes, the specular maps.
- Turrets: the hull bones' rest yaw is arbitrary (mirrored bones face opposite ways) → each turret is turned about its own up axis until the barrels point toward the bow.
- `QT_04`/`QT_05` attach the shared `T_Lictor` turret in the mod; the Kandosii's own quad turret (`Turret_06/07`, identical to `05`) takes its place. The four light quad turrets (`HP_T01–04`, shared `T_Quad_Medium`) have no art.
- Scale: baked to `LENGTH` 130 = 165 (our Keldabe) × 746.5 / 944.6 (the mod's Kandosii / Keldabe). Size `33.3 × 58.9 × 130.0`.
- Team color: none. The albedo alpha is 0 everywhere and the hull is grey-brown, so there is no paint mask and no hue livery.
- Albedos are staged unchanged: texture means of 0.19–0.32 include unused dark atlas areas; icon luminance 0.43 against 0.32–0.45 for the faction's other ships.
- Light color 1.62: 0.0087 average light per hull pixel at 1.52 with `Tools/ShipLights/FarNear.cs` (target 0.010), no zoom fade.

| Id | Hardpoint | Weapon | Source sockets | Pivot yaw, half arc |
|---|---|---|---|---|
| 0, 1 | HeavyTurbolaser_Port/Starboard | `DualHeavyTurboLaser` | `BT_01/02`, turret `FP_01 + FP_02` | ∓90°, 105° |
| 2 | QuadTurbolaser_Bow | `MediumQuadTurbolaser` | `QT_01` | 0°, 150° |
| 3, 4 | QuadTurbolaser_KeelStarboard/Port | `MediumQuadTurbolaser` | `QT_02/03` | ±60°, 120° |
| 5, 6 | QuadTurbolaser_DeckPort/Starboard | `MediumQuadTurbolaser` | `QT_04/05` | ∓45°, 120° |
| 7, 8 | LightTurbolaser_BowTop/BowKeel | `LightQuadTurbolaser` | `HP_T01`, `HP_T04` | 0°, 150° |
| 9, 10 | LightTurbolaser_ForePort/Starboard | `LightQuadTurbolaser` | `HP_T02/03` (bow slit) | ∓60°, 120° |
| 11–14 | LaserBattery_Fore/Aft Port/Starboard | `HeavyDualLaser` | `HP_01/02/05/06`, `_FP_01 + _FP_02` | ∓90°, 100° |
| 15, 16 | RocketLauncher_Upper/Lower | `HeavyDualMissileLauncher` | `RL_01`: `MUZZLEA_00 + 02`; `RL_02`: `MUZZLEA_03 + 05` | 0°, 80° |
| 17, 18 | PointDefense_DeckPort/Starboard | `PointDefense` | `HP_03/04` (unused in the mod) | full circle |
| 19, 20 | PointDefense_AftPort/Starboard | `PointDefense` | `MUZZLEA_06/07` (unused in the mod) | full circle |
| 21, 22 | Engine_Starboard, Engine_Port | | `HP_E_BONE`, `HP_E_BONE01` | |
| 23 | HangarBay | | `Hanger_02`, moved up to the deck surface | |

- Arcs are the project's own; the source cones (45–179°) follow the arbitrary bone yaw.
- Main batteries: every turbolaser and both rocket launchers (13). All reach across the bow.
- The four point defense mounts have no source hardpoint: every Underworld capital carries point defense.
- No shield generator: the ship has no shields (source `Shield_Points` 0), like the Vengeance. The shield shell object stays; at 0 shields it never shows.

## Values

- Hull 80,000 (user 2026-12-23; first import value 48,000), shields 0, speed 27, `WeaponDamageMultiplier` 1.7 → 882 × 1.7 = 1,500 damage/s, `HardPointBudgetMultiplier` 1.5.
- Price 6,200, build 50 s, population 8, level 4, max 10.
- Why: in the mod it costs 89% of the Keldabe (12,500 / 14,000) with 22,000 hull and no shields against 24,000 + 12,000.
- Ability: Power to Weapons with five alert lamps (`SetPowerAbility`). The mod's Brace has no counterpart.
- Hangar: one bay, StarViper, reserve 3, one out (the mod: one Fang Fighter squadron out, one in reserve). The bay opens upward on the aft deck; squadrons appear 12 units above hardpoint 23.
- Sounds: the Keldabe's engine, alarm and death row; the Keldabe's voice set (the mod's `Unit_Select_Kandosii` uses the same `KAD` lines).
- AI: Anchor, Standard (below the Keldabe, above the Vengeance by price).
- Adding a fourth capital moved the faction's class medians: Aggressor and Merciless are `Dps, Fragile` instead of `Balanced` (their `Roles` entries were rerun), the Kandosii is `Brawler, Ordnance`.

## Rebuild

From the repository root, `<work>` = any empty folder:

1. `uv run --no-project --with pillow python Tools/Blender/Kandosii/Prepare.py --work <work>`
2. `blender.exe -b --python-exit-code 3 --python Tools/Blender/Kandosii/Convert.py -- <work>` (portable 3.6.23 with the ALAMO add-on; also writes `Mounts.json`)
3. `uv run --no-project --with pillow python Tools/Blender/Kandosii/Stage.py --work <work>`
4. `unity command script run --file Tools/Blender/Kandosii/BuildKandosii.cs --entry KandosiiBuilder.Build --json`, then `.SetPowerAbility`, `.Register`, then `.SetRoles`. Needs the `ShipType.Kandosii` enum line. Reruns keep GUIDs and overwrite values tuned in the ship data and roster row.
5. Voices: set `Kandosii` (ship 406) in `Tools/Audio/UnderworldVoiceManifest.json`, then `UnderworldVoices.Apply` and `.Verify`.
6. `--file Tools/Blender/Kandosii/Verify.cs --entry KandosiiVerify.Run` → 109 checks.

- The first `Build` logs `KeyNotFoundException: 'Kandosii'` from the reinforcement preview postprocessor: the view is saved before `Register` adds its `ReinforcementData` row. `Register` syncs the preview.

## Not done

- No ambient occlusion map (the other Underworld ships have one baked on UV2).
- No specular or glow map on the hull (`MeshBumpSpecGlowColorize` in the mod).
- No turret art for the four light quad turbolasers.
