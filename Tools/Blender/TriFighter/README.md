# Droid Tri-Fighter import (A5)

- Source: FotR `1976399102/Data/Art/Models/CIS_Trifighter.alo` + `Textures/CIS_Trifighter.dds` (512², alpha all 255). Hashes: `Evidence/SourceHashes.json`; unchanged after import.
- Plan: vault `TODOs/Features/Squadron_Import_TriFighter`; parent `TODOs/Features/Squadron_Roster_Expansion`.

## Source facts

- 9 bones, 8 meshes, 1 texture, no normal map.
- `objObject02_LOD2` = 2,998 tris (visible hull). `LOD1` 1,498 / `LOD0` 448 are lower-detail copies: higher LOD number = more detail in this model.
- `MuzzleA_00` nose cannon; `MuzzleA_01..03` arm tips (alDefault.fx, 14 tris each). `Collision` helper.
- Source nose −Y, up +Z, length 5.4 units.

## Run order

1. `uv run --with pillow python Tools/Blender/TriFighter/Prepare.py` → audit + lossless PNG in `Temp/SquadronImport/TriFighter/Output`.
2. `blender.exe --background --factory-startup --python Tools/Blender/TriFighter/Convert.py` (portable 3.6.23) → blend, FBX, round-trip report, icon, bounds.
   - Background, not shared MCP: ALAMO `removeShadowDoubles` resolves `Collision` by global object name and fails when another agent's scene already owns one.
3. Copy FBX → `Assets/Art/Models/SeparatistShips/TriFighter/TriFighter.fbx`, albedo → `Assets/Art/Textures/Models/SeparatistShips/TriFighter/TriFighter_Hull_Albedo.png`, icon → `Assets/Art/Textures/Ui/Icons/SquadronIcon/Separatist/TriFighterIcon.png`.
4. `unity command script eval --file Tools/Blender/TriFighter/Art.cs --auto-import true --timeout 300` → Vulture importer settings, materials, remaps.
5. `unity command script eval --file Tools/Blender/TriFighter/Gameplay.cs --timeout 300` → visual, view, data, placement (re-runnable; keeps GUIDs).
6. `UnitHelperMeshStripper.Strip(<the three TriFighter prefabs>, [])` → removes Collision, LOD0, LOD1.
7. `Verify.cs` (read-only) → `Evidence/UnityReadback.txt`. `Inspect.cs` / `InspectFbx.cs` are read-only dumps.

## Decisions

- Round-trip limits: visible normal error ≤ 0.01 (measured 0.0085 ≈ 0.49° on LOD2; Mankvim used 0.005). Hidden LOD1/LOD0 contain duplicate triangles with opposite winding (4 / 56 tris) that FBX import merges; those position groups are excluded on both sides. LOD2 has no exclusions.
- Unity's FBX importer creates a `LODGroup` from `_LOD0/1/2` names with the 448-tri LOD0 as close level → removed in `TriFighter.prefab` (removed-component override).
- Visual normalized to project fighter length 4: `2.434 × 2.131 × 4.000`, centered, bow +Z, top arm +Y. Geometry rotation `(270,0,0)` like Vulture.
- One `TriFighterLaser (187)` per craft at the nose cannon `(0, −0.32, 1.76)`; arm muzzles kept as transforms only.
- No team livery: project squadron hulls use the plain hull shader; ownership shows on the icon frame.
- Data donor: TIE Interceptor flight profile; plan values 8 craft, hull 150/craft, shields 0, 85/96, spacing 3, nav radius 15, roles `AntiStrikecraft | Dps` (provisional).
