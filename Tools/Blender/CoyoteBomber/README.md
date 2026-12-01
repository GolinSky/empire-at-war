# Coyote Bomber import (A6)

- Source: Fall of the Republic, Workshop `1976399102`, `Data/Art/Models/CIS_CoyoteBomber.alo` (778,364 B, SHA-256 `eb834ff8…1c719`). Textures `CIS_CoyoteBomber.dds`, `_normal.dds`, `_lights.dds`. Hashes: `Evidence/SourceHashes.json`.
- `SquadronType.CoyoteBomber = 109`; weapons `CoyoteLaser = 188`, `CoyoteTorpedo = 189`.
- Plan: vault `TODOs/Features/Squadron_Import_Coyote`.

## Source audit

- 11 bones (`Root`, `Target_00`, `MuzzleA_00`, `MuzzleB_00/01`, `MuzzleC_00/01`, `MuzzleD_00..03`), 5 meshes, all on `Root`.
- `Collision` (hidden, `alDefault.fx`, 20 tris), `Coyote_LOD2` (2,526 tris, most detailed), `Coyote_LOD1` (1,262), `Coyote_LOD0` (574), `Coyote_Lights` (`MeshAdditive.fx`, 12 tris).
- Game prefabs use `Coyote_LOD2` + `Coyote_Lights` only; LOD1/LOD0/Collision stay in the FBX for fidelity. No helper meshes enter prefabs, so the helper stripper has nothing to remove.
- Albedo alpha = CIS team stripes (1.15% coverage) → `CoyoteBomber_Hull_TeamMask.png`.

## Conversion

1. `uv run --with pillow python Tools/Blender/CoyoteBomber/Prepare.py` → staging in `Temp/SquadronImport/CoyoteBomber/Output`.
2. `blender.exe --background --factory-startup --python Tools/Blender/CoyoteBomber/Convert.py` (portable 3.6.23). Owned background process: the shared Blender MCP instance is not touched.
- Result (`Evidence/ConversionVerification.json`): 5 meshes / 4,394 tris / 11 bones; geometry and UV error 0 in Blender, FBX geometry ≤ 5.1e-7; visible normal error ≤ 0.0024 (limit 0.005); bone error 7.8e-7.

## Unity

- `Build.cs` (`CoyoteBuild.Apply`, or `Art`/`Model`/`View`/`Placement`/`Data` separately) → art, merged flight mesh, prefabs and data. Writes only Coyote assets; no registries.
- `Verify.cs` (`CoyoteVerify.Run`) → read-only contract checks + preview renders in `Temp/SquadronImport/CoyoteBomber/Previews`.
- Flight mesh: 2,538 tris, 2 submeshes (Ship Lit hull, additive URP Unlit lights); bow `+Z` (nose cannon tips), centered, `5.031 × 1.437 × 4.500` (scale 0.947 from source). Hyena is 2.93 × 5.0.
- View cloned from `HyenaBomberSquadronView`: 6 craft, formation spacing 6, one `CoyoteLaser` at `MuzzleC_00` + one `CoyoteTorpedo` at `MuzzleA_00` per craft (ids `2i` / `2i+1`, torpedo `fighterIndex = i`).
- Data cloned from Hyena: hull 233 × 6 = 1,398, shields 0, cruise 40 / combat 46, navigation radius 20; other flight/warhead fields inherited from Hyena (provisional).
