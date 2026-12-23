# StarViper squadron

- Source: vanilla Forces of Corruption `NV_VIRAGO.ALO` (`corruption/Data/models.meg`, 319,822 B), SHA-256 `0be88b8d1af9e01052e094997eb3932ab91ec47dacb030e231401e0df99258ff`. Textures `NV_VIRAGO.DDS` and `NV_VIRAGO_BUMP.DDS` (256²). Archive offsets and hashes: `Evidence/Provenance.json`.
- 4 bones, 2 meshes: hull `NV_virago`, hidden helper `collisionbox` (dropped from the prefabs). No animation or folding-wing skeleton: the static mesh has the wings open. No engine glow mesh.
- Bow `-Y`, up `+Z` in the source; `+Z` forward in Unity (asserted: the guns sit ahead of the center).
- `MuzzleA_00/01` → one `StarViperLaser` per craft at their midpoint.

## Size

- Fighters are scaled by lore length against the ARC-170 (12.71 m = 4.02 units). StarViper 9 m → `2.85` units long.
- Visible size `4.98 × 7.10 × 2.85`. The model already has the 9 × 15 × 21 m proportions; the open wings make it the tallest fighter. The lengths come from community sources, not from Wookieepedia.
- Formation spacing `5.5` (craft are 5 units wide), navigation radius `15`.

## Rebuild order

1. `python Tools/Blender/StarViper/Extract.py` → `Temp/SquadronImport/StarViper/Source`.
2. `python Tools/Blender/StarViper/Prepare.py` → audit, PNG textures.
3. `blender.exe --background --factory-startup --python Tools/Blender/StarViper/export_starviper.py` (portable 3.6.23) → FBX, icon, `Evidence/ConversionVerification.json`.
4. `unity command script run --file Tools/Blender/StarViper/BuildArt.cs --entry StarViperArt.Apply --json`
5. `unity command script run --file Tools/Blender/StarViper/Integrate.cs --entry StarViperIntegration.Apply --json` → view, placement preview, data, registry rows (T-Wing donor). Writes absolute stats: later balance edits are lost on a rerun.
6. `unity command script run --file Tools/Blender/StarViper/Verify.cs --entry StarViperVerify.Run --json` → assertions and `Temp/SquadronImport/StarViper/Previews/`.

- `Inspect.cs` (`StarViperInspect.Peers`) prints the advanced-layer peers' live stats and sizes.

## Team color

- Squadron views have no `UnitRenderStateComponent`, so fighters are not tinted by owner; the marker icon frame carries the team color.
- The source stores a paint mask in the albedo alpha. If fighters get tinting, export that alpha to a texture and assign it to `_TeamMaskMap`.
