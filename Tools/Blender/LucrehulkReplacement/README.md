# Lucrehulk model replacement

- Separatist ship `Lucrehulk`; replaced in place on 2026-12-05. Ship identity, `LucrehulkShipData` balance, weapons, abilities, bays, registrations and all prefab/data GUIDs stay.
- Why: the old OBJ (`cis_cap_fedcoreship`) carried three 256 px albedos tiled up to 17× across the hull → blurry; DXT1 added 3–5/255 RMSE on top.
- Source: Awakening of the Rebellion, Workshop `1397421866`, `Data/ART/MODELS/Consortium_Lucrehulk.ALO` (unit `T_Lucrehulk_Battleship`, `SPACEUNITSSUPERS.XML`; hardpoints `Hardpoints_BlackSun_Space.xml` `HP_Lucrehulk_*`).
- `F:/CodexArtifacts/aotr-defense-1397421866/.../Neutral_CIS_Lucrehulk_Coreship.alo` is only the core sphere (5.4k triangles) → not used.

## Source assembly

| Part | Source | Mounts |
| --- | --- | --- |
| Hull | `Consortium_Lucrehulk.ALO` (39 meshes, 197 bones) | — |
| Quad turret ×18 | `Consortium_Lucrehulk_Quad_Turret_01..18.ALO` (byte-identical → one FBX) | `QTL_05,06,09,10,19,20,23,24,33,34,25,26,29,30,11,12,15,16` |
| Venator turret ×16 | `UV_Venator_Turret1..16.alo` (byte-identical → one FBX) | `QTL_21,22,27,28,31,32,03,04,01,02,07,08,13,14,17,18` |

- Albedo decision: the hull binds Black Sun albedos (`bs_Lucrehulk_*`, yellow). `Prepare.py` swaps them for `Consortium_Lucrehulk_*` (same UV layout, CIS blue + Separatist emblem). Normals stay as bound. `SourceBaseTexture` records the original.
- Additive `Small Hanger Lights` keeps its source `BS_Lucrehulk_Core_Ship` texture (lights panel is identical in both sets).

## Tool order

1. `python Tools/Blender/LucrehulkReplacement/Prepare.py` → `Temp/LucrehulkImport/SourceAudit.json`, lossless PNGs.
2. `python Tools/Blender/LucrehulkReplacement/Convert.py` → FBX per variant (Blender 3.6.23, shared `export_isd_i.py`). Hull tolerance 0.005 source units.
3. `python Tools/Blender/LucrehulkReplacement/Stage.py` → FBXs/PNGs into the existing Lucrehulk folders, `<Variant>Materials.json`. Effect-only stems get only `_Additive.png`; quad-turret textures reuse the identical hull engine-section atlas.
4. `unity command script run --file Tools/Blender/LucrehulkReplacement/BuildLucrehulk.cs --entry LucrehulkBuilder.Art --json` → importers, materials, `Models/Lucrehulk.prefab`.
5. `... --entry LucrehulkBuilder.View --json` → view, data extents, wreck, pick hull, placement. Afterwards move `LucrehulkWreckView` back to `SeparatistUnitViews` (`ShipWreckBuilder` moves every wreck entry to `View`).
6. `unity command script run --file Tools/DesktopAssetCompression/DesktopCompressionLucrehulk.cs --entry DesktopCompressionLucrehulk.Main --args '[0,20]' --timeout 900 --json`.
7. `Render.cs` (`["visual"]` / `["all"]`, also writes the 512 px icon) and `Verify.cs`.

## Results

| Value | Old | New |
| --- | --- | --- |
| Visible hull (x × y × z) | 294.4 × 92.7 × 332.8 | 288.9 × 111.8 × 332.8 (length kept) |
| Albedo | 3 × 256 px | 4 × 2048 px hull + 2048 px turret atlases |
| Hull renderers | 1 | 122 opaque + 42 effect (34 turrets) |
| `HullBottom / HullTop` | −61.92 / 80.45 | −71.56 / 55.88 |
| `NavigationRadius` | 229.74 | 174 |
| Pick hull | old points | 96 points |

- FBX round trip: hull geometry error 0.00018, bone error 0.00015 source units; turrets ~3e-6.
- Hardpoints: same 23 ids/types/weapons/arcs/bindings. Weapons → unique nearest source socket (34 turret mounts + `LC_01..16`); moves 21–53 units, mirror-symmetric. Shield generator → `HP_S_BONE01`; engines → `HP_E_BONE02` (old one sat at the bow); hangar units → `Plane01` / `Plane02`; launch point between the planes.
- Engine glow discs and trails → three source nozzles (lens planes, z −166.9 visual space).
- Team colour: hue livery on the CIS blue (hue 0.619, range 0.05, min saturation 0.4) for `Large_Hull_Parts` (19.5 % coverage) and `Core_Ship` (4.5 %). Turrets and engine section stay neutral. The old ship had no team colour.
- Compression: 15/17 textures pass the desktop gates (albedos/normals DXT5, three additive BC7). `Lucrehulk_BS_Lucrehulk_Core_Ship_Additive` (2048) and `LucrehulkVenatorTurret_Venatorlightingmap_Additive` failed the 8/255 alpha gate → uncompressed. Their blend is One/One, so alpha is unused; a follow-up could relax this.
