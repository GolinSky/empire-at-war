# Mankvim-814 (FotR) import — A4

- Source: FotR Workshop `1976399102`, `Data/Art/Models/mankvim.alo` (SHA-256 `fa291b34cf307b96a8ff1474ff51374333770316a62066895284429ee35f37c3`); textures `mankvim_cm.dds`, `mankvim_nm.dds`. Originals unchanged.
- Plan and registration sheet: vault `TODOs/Features/Squadron_Import_Mankvim`.

## Run order

1. `uv run --with pillow python Tools/Blender/Mankvim/Prepare.py` → audit, lossless PNGs, team mask, `Temp/SquadronImport/Mankvim/Output/`.
2. `blender.exe --background --factory-startup --python Tools/Blender/Mankvim/Convert.py` (portable 3.6.23) → blend, FBX, icon. Separate process: `blender_worker.convert_piece` clears all objects, so never run it in the shared MCP Blender.
3. `unity command script run --file Tools/Blender/Mankvim/BuildArt.cs --entry MankvimArt.Apply --json` → art, materials, `Mankvim.prefab`.
4. `... --file Tools/Blender/Mankvim/Integrate.cs --entry MankvimIntegration.Apply --json` → view (donor `VultureSquadronView`), placement, data. No registry writes.
5. `... --file Tools/Blender/Mankvim/Inspect.cs --entry MankvimInspect.Run --json` → readback + previews in `Temp/SquadronImport/Mankvim/Previews/`.

## Decisions

- `hull_LOD0` (500 tris) duplicates `hull_LOD1` (758 tris, same bounds); ALAMO shows LOD1 → LOD0 and `coll` stay in FBX, out of prefabs.
- Source bow `-Y`; FBX `-Z` forward → Unity bow `+Z`. Visible length normalized to 4 units (Vulture, TIE Interceptor, Droid Bomber).
- Grey hull → no hue livery. Linear albedo alpha (2.33% stripes) → `Mankvim_Hull_TeamMask.png`.
- One `MankvimLaser` (186) per craft at the `MuzzleA_00/01` midpoint; 10 craft, formation spacing 3.
- Evidence: `Evidence/SourceAudit.json`, `ConversionVerification.json`, `UnityReadback.json`.
