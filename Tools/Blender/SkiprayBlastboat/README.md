# Skipray Blastboat squadron import

- Source: FoC `corruption/Data/models.meg` → `UV_SKIPRAY.ALO` (sha256 `c683b817…4b0985`); `textures.meg` → `UV_SKIPRAY.DDS`, `UV_SKIPRAY_B.DDS`. Unit XML: `config.meg` → `UNITS_SPACE_UNDERWORLD_SKIPRAY.XML`, `HARDPOINTS_UNDERWORLD.XML`.
- `SquadronType.SkiprayBlastboat = 401`; weapons `SkiprayLaser 411` → `MuzzleA_00`, `SkiprayIonCannon 412` → `MuzzleA_01`, `SkiprayTorpedo 413` → midpoint of `MuzzleB_00/01`.

## Rebuild order

1. `uv run --with pillow python -B Tools/Blender/SkiprayBlastboat/Prepare.py <extraction directory>` — MEG extraction, audit, DDS → PNG, team mask.
2. `"%LOCALAPPDATA%/AI-Tools/Blender/blender-3.6.23-windows-x64/blender.exe" --background --factory-startup --python Tools/Blender/SkiprayBlastboat/export_skipray.py` — blend, FBX, round-trip check, icon.
3. `unity command script run --file Tools/Blender/SkiprayBlastboat/BuildArt.cs --entry SkiprayArt.Apply --json`
4. Same with `Integrate.cs --entry SkiprayIntegration.Build` — view, placement preview, data (B-Wing donor).
5. Same with `Integrate.cs --entry SkiprayIntegration.Register` — weapons, roster, AI job, mappings, icons, SFX, Addressables.
6. Read-only: `Verify.cs --entry SkiprayVerify.Assets` and `SkiprayVerify.Render` → `Temp/SquadronImport/SkiprayBlastboat/Previews`.

Every step is re-runnable. Steps 4 and 5 overwrite later balance edits.

## Decisions

- Mesh: `UV_Skipray_LOD1` (1,576 triangles). `LOD0` (1,400), `Shadow`, `collision` and 4 muzzle flash cards stay in the FBX only.
- Unity adds an `LODGroup` because of the `_LOD0/_LOD1` mesh names; without LOD0 it hides the hull → `BuildArt.cs` removes it.
- Size: 25 m lore length against ARC-170 (12.71 m = 4.02 units) → 7.91 units. Visual prefab 4.02 units, `Body` scale `1.967` (also scales the death explosion).
- Formation spacing 6; craft width 2.53.
- Team color: the source diffuse alpha is an authored mask (15.4% coverage) → `_TeamMaskMap`.
- No ability: `SensorJammingSettings` requires a `SensorArray` hardpoint.
