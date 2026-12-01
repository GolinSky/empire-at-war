# B-Wing squadron import (A9)

- Source: Remake 4.0 `D:/SteamLibrary/steamapps/workshop/content/32470/1770851727/Data/Art/Models/Rebel_B_Wing.ALO` (sha256 `cb565777…a15856`), textures `Rv_B_Wing.dds`, `Rv_B_Wing_n.dds`, `PE_X-Wing.dds`. Audit passed; FoC fallback unused.
- `SquadronType.BWing = 306`; weapons `BWingLaser 193` → `MuzzleA_00` (foil-tip cannon), `BWingIonCannon 194` → `MuzzleB_00`, `BWingTorpedo 195` → `MuzzleC_00`. Ion Shot `9`.

## Run order

1. `uv run --with pillow python Tools/Blender/BWing/Prepare.py` — source audit, lossless DDS → PNG, Spec/manifest, `Evidence/SourceAudit.json`, `SourceHashes.json`.
2. `"%LOCALAPPDATA%/AI-Tools/Blender/blender-3.6.23-windows-x64/blender.exe" --background --factory-startup --python Tools/Blender/BWing/export_bwing.py` — isolated conversion: blend, FBX, round-trip verification (`Evidence/ConversionVerification.json`), icon, bounds.
3. `unity command script run --file Tools/Blender/BWing/BuildArt.cs --entry BWingArt.Apply --json` — art, materials, `BWing.prefab` (helpers stripped).
4. `unity command script run --file Tools/Blender/BWing/BuildSquadron.cs --entry BWingSquadron.Apply --json` — view, placement preview, data from the Y-Wing bomber donor.
5. Read-only: `Inspect.cs` (`BWingInspect.Saved`), `Render.cs` (`BWingRender.All` → `Temp/SquadronImport/BWing/Previews`).

All steps are re-runnable. Blender MCP was used only for inspection in scene `BWing Source` (deleted afterwards); safe mode blocks `libraries.write`, so the editable blend comes from step 2.

## Decisions

- 12 meshes / 20 bones / 3,054 triangles. Visible: `Hull`, `Wing_L`, `Wing_R`, `Cockpit`, `Engine_00–03` (additive). Helpers `Col_Wing_01/02`, `COL`, `Shield` (`MeshShield.fx`, `None.dds`) stay in FBX/blend, dropped from prefabs.
- Size: vertical main foil = 4.2 units (canon 16.9 m vs Y-Wing 16 m = 4 units). Craft `3.152 × 4.200 × 1.857`, centered, bow `+Z`, cockpit up. Scale `0.52447` on the FBX.
- Formation spacing 5 (donor 4 left ~1 unit between wingtips). Root scale 1.
- Team colour: no alpha mask (coverage 0.0015%). HSV livery on the red roundels: hue `0`, range `0.07`, min saturation `0.4`, strength `1` (red coverage 1.0%, median saturation 0.68).
- Ion cannon uses the laser yaw arc (fixed forward); donor Y-Wing ion is a turret.
