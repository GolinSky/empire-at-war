---
category: Features
status: in-progress
created: 2026-12-01
updated: 2026-12-01
parent: TODOs/Features/Squadron_Roster_Expansion
phase: A6
---
# Coyote Bomber Squadron Import (A6)

## Goal

- Import the Coyote as a light, faster CIS bomber (alternative to Hyena); stop at **ready-for-B**.
- Parent: [[TODOs/Features/Squadron_Roster_Expansion]] — read its § Parallel rules (incl. Blender MCP sharing) first.

## Required reading

- [[AssetPipeline/Guides/ALO_MODEL_IMPORT_GUIDE]] (all; §1 Blender MCP, §7a helpers, hero fighter evidence).
- Blender MCP: `Tools/Blender/README.md`, `Start-Blender.ps1`, `mcp_call.py`; shared live instance, no lock — follow parent § Parallel rules → Blender MCP sharing (own scene, same-call scene switch, `libraries.write`).
- [[Architecture/PROJECT_ORGANIZATION]]; template [[TODOs/Features/NTB630_Import]].

## Source

- `D:/SteamLibrary/steamapps/workshop/content/32470/1976399102/Data/Art/Models/CIS_CoyoteBomber.alo` (778,364 B, Fall of the Republic). SHA-256 `eb834ff854665fc177b401f2ae29e23e1acb6913ee165f84542b58202eb1c719`.
- Textures: `CIS_CoyoteBomber.dds`, `CIS_CoyoteBomber_normal.dds` (1024²), `CIS_CoyoteBomber_lights.dds` (128×16). Hashes: `Tools/Blender/CoyoteBomber/Evidence/SourceHashes.json`; unchanged after import.
- Lore specs unverified → role is a design choice.

## Target values (provisional totals)

- `SquadronType.CoyoteBomber = 109`; Bomber; 6 craft; price 375; level 1.
- DPS 235; hull 1,400 (≈233/craft); shields 0; cruise ≈ 40 / combat ≈ 46 (Hyena 30.2 / 34.3).
- Loadout: `CoyoteLaser` ×1 per craft + `CoyoteTorpedo` ×1 per craft (bomber profile).

## Implementation

- [x] Audit ALO chunks, bones, attachments, textures; record SHA-256 of ALO/DDS. 11 bones, 5 meshes: `Collision` (hidden), `Coyote_LOD2` 2,526 tris (most detailed), `Coyote_LOD1` 1,262, `Coyote_LOD0` 574, `Coyote_Lights` additive 12. No particle chunks.
- [x] Import + inspect. Deviation: used the parent's background-process fallback (owned Blender 3.6.23, `--factory-startup`, scene `CoyoteBomber Source`) instead of the shared MCP instance → zero shared-scene risk. Scripts: `Tools/Blender/CoyoteBomber/Prepare.py`, `Convert.py` (replace `export_coyote.py`).
- [x] Export → blend, FBX, PNGs, icon under `Temp/SquadronImport/CoyoteBomber/Output`; round trip: geometry/UV error 0 (Blender), FBX geometry ≤ 5.1e-7, visible normal ≤ 0.0024 (limit 0.005), bones ≤ 7.8e-7.
- [x] Import art: `Assets/Art/{Models,Materials/Models,Textures/Models}/SeparatistShips/CoyoteBomber/`. Team mask from albedo alpha (CIS stripes, 1.15%). Merged `CoyoteBomberFlightMesh.asset` (LOD2 + lights, 2 submeshes): centered, bow `+Z`, `5.031 × 1.437 × 4.500` (Hyena 2.93 × 5.0).
- [x] Build `CoyoteBomber.prefab`, `CoyoteBomberSquadronView.prefab` (6 members, cloned from Hyena), `CoyoteBomberReinforcementView.prefab` (6 hologram craft), icon `SquadronIcon/Separatist/CoyoteBomberIcon.png` (512² transparent).
- [x] Create `CoyoteBomberSquadronData.asset`; loadout `188 ×6`, `189 ×6` == 12 mounts.
- [x] Strip helpers (none enter prefabs); own paths saved through Unity API; Console: no errors from this import. Team palettes: squadron views have no `UnitRenderStateComponent`, so no owned-colour render applies; mask stays neutral when unowned.
- [x] Fill Registration sheet; set parent row → `ready-for-B`.
- [x] Phase C (coordinator): `WeaponsData` 188/189 tuned to raw DPS 235 (2026-12-01); values in [[TODOs/Features/Squadron_Roster_Expansion - Research]].
- [ ] User acceptance (after B/C): flight, torpedo runs, scale vs Hyena, icon.

## Verification

- `Tools/Blender/CoyoteBomber/Verify.cs` → `Evidence/Readback.json`: 0 problems. Mirrors `SquadronPrefabVisualsTests` (one gun + one torpedo per craft, `fighterIndex`, `WeaponComponent.hardPoints` == mounts, no colliders/trails/selection, no null injectables) and the icon-path contract.
- No `Hyena`/`DroidBomber` dependencies or names, 0 missing scripts, no `Flash` nodes, placement renderers all hologram.
- Previews: `Evidence/PreviewModel.png`, `PreviewCompareHyena.png`, `PreviewFormation.png`.
- No tests, Play Mode or registrations run (A-agent scope).

## Registration sheet (for Phase B)

| Asset | Path | GUID |
|---|---|---|
| View → `CoyoteBomberSquadronView` (`SeparatistUnitViews`) | `Assets/Prefabs/Models/Squadrons/CoyoteBomberSquadronView.prefab` | `f13ae7bab21af9d4f8c30e72ad2b4786` |
| Data → `CoyoteBomberSquadronData` (`Data`) | `Assets/Settings/Data/Squadron/CoyoteBomberSquadronData.asset` | `e558a509e29a52d4faa0af7b7129dca9` |
| Placement → `CoyoteBomberReinforcementView` (`SeparatistUnitViews`) | `Assets/Prefabs/Ui/Reinforcement/CoyoteBomberReinforcementView.prefab` | `d32ed137c8086ea409f89a0f300cef55` |
| Icon (`SharedIcons`, address = path) | `Assets/Art/Textures/Ui/Icons/SquadronIcon/Separatist/CoyoteBomberIcon.png` | `33233fd13b8048f4c8c57d95aa9fe5ff` |
| Visual prefab (not registered) | `Assets/Prefabs/Models/Squadrons/CoyoteBomber.prefab` | `de7b4d0d2b482524db0eb38aace4cd8a` |

- Weapon IDs: `CoyoteLaser = 188` (FighterLaser), `CoyoteTorpedo = 189` (FighterTorpedo). Mount ids `2i` / `2i+1`.
- Radii: navigation 20 (formation spacing 6 + half span 2.52); member span 5.03, length 4.5. No colliders or selection ring (squadron icon selects).
- Placement `BoxCollider` fits 6 craft: center `(-3, 0, -7.2)`, size `35.03 × 2.88 × 18.90`; `height` 11 (Hyena).
- Inherited from Hyena (review in C): `ShipClass` 1, acceleration 18, turn 65, `WarheadDamageMultiplier` 1.2397, range/vision 350, guard 250.
- SFX donor suggestion: Hyena squadron entry. Matchups: none created.
