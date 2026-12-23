# Keldabe-class Battleship

- Underworld `ShipType.Keldabe = 404`, capital. Source: Forces of Corruption `models.meg` `uv_kedalbebattleship.alo` (spelled that way) plus 8 `_hp_*` attachments, `textures.meg` `uv_kedalbebattleship(_b).dds`, `w_buildinglights_2.dds`. Original rights stay with their owners.
- Assembly: attachments sit on their `Attachment_Bone` (all identity rotation) and are joined with the hull into `Keldabe_Hull` (1,734 triangles, one material). Lights join into `Keldabe_Lights` (130). The hidden source mesh `engine` (four nozzle faces) becomes `Keldabe_EngineGlow_Port/_Starboard` (2 × 64), one per engine hardpoint.
- Left out: `W_blast*` damage overlays, `Collision`, `shadow`, `Plane01`. In `hp_shl_00` the visible mesh is the one named `HP_SHL_00_shadow`; `HP_SHL_00` is the shadow volume.
- Scale: 168 / 643 units per source unit (our Imperial star destroyer length / vanilla `EV_StarDestroyer.ALO` length, both at scale factor 1). The FBX holds 86.2 × 52.0 × 148.5, centered. `BuildKeldabe.cs` scales the visual's model transform to `LENGTH` 165 → 95.8 × 57.8 × 165.0; the mesh stays untouched because its AO map is baked on UV2.
- Team color: the authored alpha of the `MeshBumpColorize` albedo, not inverted.
- Light color 1.52: average 0.0102 light per hull pixel with `Tools/ShipLights/FarNear.cs` (target 0.010).

| Id | Hardpoint | Weapon | Source sockets | Pivot yaw, half arc |
|---|---|---|---|---|
| 0, 1 | Turbolaser_Fore* | `HeavyOctupleTurbolaser` | `FP_TB_LFT/RGT_00 + 01` | ∓35°, 100° |
| 2, 3 | Turbolaser_Aft* | `HeavyOctupleTurbolaser` | `FP_TB_LFT/RGT_02 + 03` | ∓90°, 105° |
| 4, 5 | IonCannon_* | `HeavyDualIonCannon` | `FP_ION_LFT/RGT_00 + 01` | ∓90°, 105° |
| 6 | MassDriver_Bow | `HeavyQuadMassDriver` | `FP_MDB_FRNT_00 + 01` | 0°, 135° |
| 7 | MassDriver_Stern | `HeavyQuadMassDriver` | `FP_MDB_BCK_00 + 01` | 180°, 135° |
| 8 | ShieldGenerator | | `HP_SHL_00_Bone` (vanilla shield leech) | |
| 9, 10 | Engine_Starboard, Engine_Port | | `HP_E_00_Bone`, `HP_E_01_Bone` | |
| 11, 12 | DualTurbolaser_Fore* | `DualHeavyTurboLaser` | none: wing deck (∓14, 3.5, −10) | ∓72.5°, 87.5° |
| 13, 14 | DualTurbolaser_Fin* | `DualHeavyTurboLaser` | none: top of the engine fins (∓28, 16.7, −54) | ∓72.5°, 87.5° |
| 15, 16 | PointDefense_Neck* | `PointDefense` | none: top of the neck (∓4.5, 19.2, 52) | full circle |
| 17, 18 | PointDefense_Keel* | `PointDefense` | none: bottom of the engine fins (∓28, −25.1, −54) | full circle |
| 19 | HangarBay | | none: sloped front face of the ventral keel, x 0, z 17 | |
| 20, 21 | PointDefense_Chin* | `PointDefense` | none: bottom face of the bow keel (∓3, −29.2, 62); the flat part ends at x ±4 | full circle |
| 22, 23 | PointDefense_Wing* | `PointDefense` | none: outer deck of the stern wings (∓41, −1.6, −38) | full circle |

Ids 11–23 were added 2026-12-23, after the systems, because damage is routed by index; 20–23 come after the hangar, which keeps id 19. They have no turret art: the vanilla attachments are hull sections, not turrets. Positions are ship units at `LENGTH`. Main batteries = every heavy gun that can fire forward (all except the stern mass driver).

A socket inside the hull moves out along its pivot direction to the surface.

## Hangar

- Three bays as on the ISD I: Assault Fighter (reserve 5), StarViper (3), Skipray Blastboat (4), one squadron out per bay, `HangarMaxActive` 3.
- All bays share hardpoint 19. The `HangarComponent` is the Bulwark II's; its launch point moves 12 units below the hardpoint.

## Rebuild

From the repository root, `<work>` = any empty folder:

1. `uv run --no-project --with pillow python Tools/Blender/Keldabe/Prepare.py --work <work>`
2. `blender.exe -b --python-exit-code 3 --python Tools/Blender/Keldabe/Convert.py -- <work>` (portable 3.6.23 with the ALAMO add-on; also writes `Mounts.json`)
3. `uv run --no-project --with pillow python Tools/Blender/Keldabe/Stage.py --work <work>`
4. `unity command script run --file Tools/Blender/Keldabe/BuildKeldabe.cs --entry KeldabeBuilder.Build --json`, then `.SetPowerAbilities` (both power abilities and the alert lamps), `.Register`, then `.SetRoles`. Reruns keep GUIDs and overwrite values tuned in the ship data and roster row. `.Build` also re-renders the icon a little brighter: put the committed `KeldabeIcon.png` back when the hull did not change.
5. `--file Tools/Blender/Keldabe/Verify.cs --entry KeldabeVerify.Run`; previews: `--file Tools/Blender/Keldabe/Render.cs --entry KeldabeRender.Main --args '["<folder>"]'`
