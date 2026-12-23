# Black Sun Assault Fighter squadron import

- Source: vanilla base game `GameData/Data/models.meg` → `NV_black_sun_fighter.alo`, `textures.meg` → `NV_black_sun_fighter.dds` + `_bump.dds` (Forces of Corruption archives hold no copy). Hashes: `Evidence/SourceHashes.json`, `Provenance.json`.
- `SquadronType.AssaultFighter = 402`, `WeaponType.AssaultFighterLaser = 220`.

## Run order

1. `python Tools/Blender/AssaultFighter/Extract.py`
2. `uv run --with pillow python Tools/Blender/AssaultFighter/Prepare.py`
3. `"%LOCALAPPDATA%/AI-Tools/Blender/blender-3.6.23-windows-x64/blender.exe" --background --factory-startup --python Tools/Blender/AssaultFighter/export_assault_fighter.py`
4. `unity command script run --file Tools/Blender/AssaultFighter/BuildArt.cs --entry AssaultFighterArt.Apply --json`
5. `... BuildSquadron.cs --entry AssaultFighterSquadron.Apply` → view, placement preview, data
6. `... Register.cs --entry AssaultFighterRegister.Apply` → own rows in shared registries
7. `... Verify.cs --entry AssaultFighterVerify.Run` → read-only asserts, renders in `Temp/SquadronImport/AssaultFighter/Previews`

Every step can run again. Steps 5 and 6 write absolute stats: tuned values in the assets are overwritten.

## Mapping

- 6 meshes: `NV_black_sun_fighter` (1,050 triangles) is visible; `SHADOW`, `CollisionBox`, 2 muzzle flashes and `engine particles` stay in the FBX only.
- `MuzzleA_00/01` → one gun per craft at their center. Bow is source `-Y` → Unity `+Z`.
- Albedo alpha is the vanilla team mask (13.6% of texels) → `AssaultFighter_Hull_TeamMask.png`; HSV livery off.
- Size: model 4.02 units (ARC-170 = body scale 1); body scale `11 / 12.71` → 3.48 units. The 11 m length comes from one fan wiki stat block for the Kihraxz (same ship), not confirmed.
- Donors: T-Wing view and preview (5 craft), A-6 data (cheap fighter handling), T-Wing sounds.
