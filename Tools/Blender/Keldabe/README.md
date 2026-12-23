# Keldabe-class Battleship

- Underworld `ShipType.Keldabe = 404`, capital. Source: Forces of Corruption `models.meg` `uv_kedalbebattleship.alo` (spelled that way) plus 8 `_hp_*` attachments, `textures.meg` `uv_kedalbebattleship(_b).dds`, `w_buildinglights_2.dds`. Original rights stay with their owners.
- Assembly: attachments sit on their `Attachment_Bone` (all identity rotation) and are joined with the hull into `Keldabe_Hull` (1,734 triangles, one material). Lights join into `Keldabe_Lights` (130). The hidden source mesh `engine` (four nozzle faces) becomes `Keldabe_EngineGlow_Port/_Starboard` (2 × 64), one per engine hardpoint.
- Left out: `W_blast*` damage overlays, `Collision`, `shadow`, `Plane01`. In `hp_shl_00` the visible mesh is the one named `HP_SHL_00_shadow`; `HP_SHL_00` is the shadow volume.
- Scale: 168 / 643 units per source unit (our Imperial star destroyer length / vanilla `EV_StarDestroyer.ALO` length, both at scale factor 1). Hull 86.2 × 52.0 × 148.5. Final size and centering are baked in the FBX.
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

A socket inside the hull moves out along its pivot direction to the surface.

## Rebuild

From the repository root, `<work>` = any empty folder:

1. `uv run --no-project --with pillow python Tools/Blender/Keldabe/Prepare.py --work <work>`
2. `blender.exe -b --python-exit-code 3 --python Tools/Blender/Keldabe/Convert.py -- <work>` (portable 3.6.23 with the ALAMO add-on; also writes `Mounts.json`)
3. `uv run --no-project --with pillow python Tools/Blender/Keldabe/Stage.py --work <work>`
4. `unity command script run --file Tools/Blender/Keldabe/BuildKeldabe.cs --entry KeldabeBuilder.Build --json`, then `.Register`, then `.SetRoles`. Reruns keep GUIDs and overwrite values tuned in the ship data and roster row.
5. `--file Tools/Blender/Keldabe/Verify.cs --entry KeldabeVerify.Run`; previews: `--file Tools/Blender/Keldabe/Render.cs --entry KeldabeRender.Main --args '["<folder>"]'`
