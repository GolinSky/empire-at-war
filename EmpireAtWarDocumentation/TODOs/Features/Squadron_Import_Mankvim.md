---
category: Features
status: in-progress
created: 2026-12-01
updated: 2026-12-01
parent: TODOs/Features/Squadron_Roster_Expansion
phase: A4
---
# Mankvim Squadron Import (A4)

## Goal

- Import the Mankvim-814 as a cheap, fast CIS interceptor (bomber hunter); stop at **ready-for-B**.
- Parent: [[TODOs/Features/Squadron_Roster_Expansion]] — read its § Parallel rules (incl. Blender MCP sharing) first.

## Required reading

- [[AssetPipeline/Guides/ALO_MODEL_IMPORT_GUIDE]] (all; §1 Blender MCP, §7a helpers, hero fighter evidence).
- Blender MCP: `Tools/Blender/README.md`, `Start-Blender.ps1`, `mcp_call.py`; shared live instance, no lock — follow parent § Parallel rules → Blender MCP sharing (own scene, same-call scene switch, `libraries.write`).
- [[Architecture/PROJECT_ORGANIZATION]]; template [[TODOs/Features/V19Torrent_Import]].

## Source

- `D:/SteamLibrary/steamapps/workshop/content/32470/1976399102/Data/Art/Models/mankvim.alo` (261,760 B, Fall of the Republic).
- Textures: resolve from ALO material chunks in `…/1976399102/Data/Art/Textures/`.

## Target values (provisional totals)

- `SquadronType.Mankvim = 108`; Interceptor; 10 craft; price 325; level 1.
- DPS 260; hull 800 (80/craft); shields 0; speed ≈ TIE Interceptor (90 / 101).
- Loadout: `MankvimLaser` ×1 per craft (interceptor bolt profile).

## Implementation

- [x] Audit ALO chunks, bones, attachments, textures; record SHA-256 of ALO/DDS. → `Tools/Blender/Mankvim/Evidence/SourceAudit.json`.
- [x] Import into own scene `Mankvim Source` through Blender MCP and inspect (scene deleted after). Exporter = `Tools/Blender/Mankvim/Prepare.py` + `Convert.py` (Luke pattern) instead of `export_mankvim.py`.
- [x] Export in a background Blender 3.6.23 `--factory-startup` process → blend, FBX, PNGs, icon under `Temp/SquadronImport/Mankvim/Output/`; round trip verified (`Evidence/ConversionVerification.json`).
- [x] Import art: `Assets/Art/{Models,Materials/Models,Textures/Models}/SeparatistShips/Mankvim/`; team mask; centered, length 4 (= Vulture / TIE Interceptor / Droid Bomber), bow `+Z`.
- [x] Build `Mankvim.prefab`, `MankvimSquadronView.prefab` (10 members, donor `VultureSquadronView`), `MankvimReinforcementView.prefab`, `MankvimIcon.png`.
- [x] Create `MankvimSquadronData.asset`; loadout `MankvimLaser ×10` == 10 mounts.
- [x] Helpers excluded at build (no strippable helpers in prefabs); team colors rendered; assets saved through Unity API; no new Console errors.
- [x] Fill Registration sheet; set parent row → `ready-for-B`.

## Verification (2026-12-01)

- Source `mankvim.alo` SHA-256 `fa291b34…f37c3`; `mankvim_cm.dds` `43852637…14df31`, `mankvim_nm.dds` `818ae15a…9cfcd3` (512²). Originals unchanged.
- 3 bones (`Root`, `MuzzleA_00/01`), 4 meshes: `engine` (additive), `coll` (helper), `hull_LOD0` (500 tris, hidden), `hull_LOD1` (758 tris, visible). ALAMO shows LOD1; LOD0 is a same-bounds duplicate → kept in FBX, out of prefabs.
- FBX round trip: geometry ≤5.3e-7, UV 0 px, normals ≤1.6e-4.
- Unity readback (`Tools/Blender/Mankvim/Evidence/UnityReadback.json`): health/flight/guns 10/10/10, injectables 20, fog renderers 20, missing materials 0, no Vulture dependencies in view or placement. Member visible size 2.341 × 1.220 × 4.000, centered.
- Team colour: grey hull (mean sat 0.05) → no hue livery; linear albedo-alpha stripes (2.33%) → `Mankvim_Hull_TeamMask.png`, `_TeamMaskStrength 1`. Unowned/blue/green renders inspected: only stripes recolor.
- No tests or Play Mode run (import-agent rule). Generic squadron prefab fixtures (`SquadronPrefabVisualsTests`, `SquadronIconPrefabTests`, `TeamColorViewPrefabTests`) will now include Mankvim.

## Registration sheet (for Phase B)

| Asset | Path | GUID |
|---|---|---|
| View | `Assets/Prefabs/Models/Squadrons/MankvimSquadronView.prefab` | `5e536debdcd25f144b64fa60af0dd38b` |
| Data | `Assets/Settings/Data/Squadron/MankvimSquadronData.asset` | `a505fd1e32529dd49872793af7a3549d` |
| Placement | `Assets/Prefabs/Ui/Reinforcement/MankvimReinforcementView.prefab` | `bb6d55145923a784891617eb06958308` |
| Icon (sprite) | `Assets/Art/Textures/Ui/Icons/SquadronIcon/Separatist/MankvimIcon.png` | `8e1800692ceae994ba2a03fb9824547e` |
| Geometry | `Assets/Prefabs/Models/Squadrons/Mankvim.prefab` | `e9584c085ab38804796b21110b6bc13b` |

- Addresses: `MankvimSquadronView` + `MankvimReinforcementView` → `SeparatistUnitViews`; `MankvimSquadronData` → `Data`; icon → `SharedIcons`.
- Weapon IDs: `MankvimLaser = 186`, one gun per craft at the `MuzzleA_00/01` midpoint (twin nose barrels = one gameplay weapon), gun IDs 0–9.
- **Weapon stub DPS:** current `WeaponsData` 186 profile gives 570 raw DPS for 10 guns vs target 260 → tune in Phase C.
- Data (provisional): Interceptor (`ShipClass 7`), 10 × 80 hull, 0 shields, cruise/combat 90/101, accel 30, turn 120, bank 60, spacing 3, roles Fragile|Fast|AntiStrikecraft (536 — recompute with roster tool).
- Radii: navigation radius 17 (formation radius + 2); no fighter hit collider (Vulture pattern); selection list empty as in donor.
- Roster (from Target values): price 325, level 1. Audio: no Mankvim SFX; reuse Vulture squadron entry.
- Tooling: `Tools/Blender/Mankvim/{Prepare.py,Convert.py,BuildArt.cs,Integrate.cs,Inspect.cs}`; Integrate writes no registries.

## Edge Cases

- Candidate for the CIS carrier interceptor slot once Belbullab becomes a fighter ([[Review/Bugs/Squadron_Class_Rebalance]]); coordinator decides in Phase B.
