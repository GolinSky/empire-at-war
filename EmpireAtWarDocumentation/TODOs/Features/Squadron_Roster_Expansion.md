---
category: Features
status: in-progress
created: 2026-12-01
updated: 2026-12-01
---
# Squadron Roster Expansion (main plan)

## Goal

- Add 10 squadrons: Rebels B-Wing, E-Wing, U-Wing, T-Wing; Republic Clone Z-95, N-1, A-6; CIS Tri-Fighter, Mankvim, Coyote.
- Run the work in parallel: one coordinator owns this plan, shared code and shared registries; one agent per import plan.
- Excluded: K-Wing, Nantex (not requested); Delta-7 (not a squadron).

## Required reading (every agent)

- [[AssetPipeline/Guides/ALO_MODEL_IMPORT_GUIDE]] — full guide, incl. §1 Blender MCP setup, §7a helper stripping, hero fighter evidence.
- [[AssetPipeline/Guides/ADDRESSABLES_BUNDLE_GUIDE]] — before any registration.
- [[Architecture/PROJECT_ORGANIZATION]] — before creating folders.
- `Tools/Blender/README.md`, `Tools/Blender/Start-Blender.ps1`, `Tools/Blender/mcp_call.py` — Blender MCP launcher and SDK fallback.
- Templates: [[TODOs/Features/ARC170_Import]], [[TODOs/Features/V19Torrent_Import]], [[TODOs/Features/NTB630_Import]], [[AssetPipeline/Imports/ARC-170 Import]].
- Research + live stats: [[TODOs/Features/Squadron_Roster_Expansion - Research]].

## Dependency graph

```
P0 Reserve IDs (coordinator, blocking)
 ├─► A1–A10 model imports (parallel) ──► B Registration (coordinator, serial per squadron) ──► C Tests + tuning ──► D User acceptance
 └─► R Class rebalance (parallel) ───────────────┘ (CIS bays + V-19 price before C)
```

| Phase | Plan | Owner | Depends on | Status |
|---|---|---|---|---|
| P0 | this note § Phase 0 | coordinator | — | IDs and provisional profiles reserved; compiled clean |
| R | [[Review/Bugs/Squadron_Class_Rebalance]] | agent R | P0 | implemented; user battle check pending |
| A1 | [[TODOs/Features/Squadron_Import_A6]] | agent | P0 | ready-for-B |
| A2 | [[TODOs/Features/Squadron_Import_Z95]] | agent | P0 | ready-for-B |
| A3 | [[TODOs/Features/Squadron_Import_N1]] | agent | P0 | ready-for-B |
| A4 | [[TODOs/Features/Squadron_Import_Mankvim]] | agent | P0 | ready-for-B |
| A5 | [[TODOs/Features/Squadron_Import_TriFighter]] | agent | P0 | ready-for-B |
| A6 | [[TODOs/Features/Squadron_Import_Coyote]] | agent | P0 | ready-for-B (WeaponsData 188/189 DPS 154 vs 235 → C) |
| A7 | [[TODOs/Features/Squadron_Import_TWing]] | agent | P0 | ready-for-B (TWingLaser stub DPS 459 vs 305 target → Phase C) |
| A8 | [[TODOs/Features/Squadron_Import_EWing]] | agent | P0 | ready-for-B |
| A9 | [[TODOs/Features/Squadron_Import_BWing]] | agent | P0 | ready-for-B |
| A10 | [[TODOs/Features/Squadron_Import_UWing]] | agent | P0 | ready-for-B |
| B | this note § Phase B | coordinator | each A ready | done 2026-12-01 |
| C | this note § Phase C | coordinator | B, R | done except 4 blocked fixtures; user battle check pending |

- Import agents update their own row Status (`in-progress` / `ready-for-B` / `blocked`) and their own plan only.

## Parallel rules (shared resources)

- **Blender MCP sharing** (`127.0.0.1:9876`, Blender 3.6.23 + ALAMO add-on): all agents use it at the same time; **no lock**. Verified 2026-12-01 in `blender_mcp.py` (add-on, `%APPDATA%/Blender Foundation/Blender/3.6/scripts/addons/`): one thread per client, every command queued and run one at a time on Blender's main thread (`_drain_command_queue`); each `execute_blender_code` runs whole, in a fresh namespace. Agents share one `bpy.data`, so:
  1. Work only in your own scene `<Name> Source` (create it with `bpy.data.scenes.new`). Never touch, rename or delete other scenes or their objects.
  2. Set `bpy.context.window.scene` and run the import/operator in the **same** `execute_blender_code` call; another agent can switch the active scene between calls.
  3. Reach your objects through your scene's collections, never by global name: a second `Root` becomes `Root.001`.
  4. Never call `read_factory_settings`, `read_homefile`, `wm.open_mainfile`, `orphans_purge`, or global add-on/preference changes.
  5. Save your editable blend with `bpy.data.libraries.write(path, {your_scene}, fake_user=True)`, not `wm.save_as_mainfile` (that writes every agent's scenes).
  6. When done, delete only your own scene and its objects.
  - Optional fallback: a separate background process `blender.exe --background --python Tools/Blender/<Name>/export_<name>.py` (Dispatcher/NTB-630 precedent) when an agent wants full isolation.
- Each agent works in its own `Temp/SquadronImport/<Name>/` and `Tools/Blender/<Name>/`.
- **Unity Editor** is shared. Import agents: no C# edits (P0 adds all code); asset writes only in their own folders; `AssetDatabase.Refresh` then reserialize only own paths. Never touch open scenes.
- **Shared registries** (`AssetMappingData.asset`, Addressables groups, `FactionsData`, `WeaponsData.asset`, tooltip/icon/reinforcement/SFX data, carrier bays, AI) → coordinator only, in Phase B.
- No Play Mode; no test runs by import agents (runner is single-use). Commit only on user request; never commit another agent's paths.
- Skip `Pe_`/`Pte_` particle ALOs; pre-check chunks; original ALO/DDS stay unchanged.

## Phase 0 — reserve IDs (coordinator)

- [x] Add `SquadronType` values: Republic `A6 = 11`, `CloneZ95 = 12`, `NabooN1 = 13`; CIS `TriFighter = 107`, `Mankvim = 108`, `CoyoteBomber = 109`; Rebellion `TWing = 304`, `EWing = 305`, `BWing = 306`, `UWing = 307`. Re-read live file first; never renumber.
- [x] Add `WeaponType` values for the loadouts listed in each import plan, as one contiguous block after `180`; write the assigned IDs into each import plan.
- [x] Add `WeaponsData.asset` profile stubs for those IDs (copy nearest donor profile; tune in C).
- [x] Unity recompile passed with zero errors and warnings. Weapon IDs `181–196` are recorded in the import plans. Enums and provisional profiles committed in `ccd55ef4d`.

## Phase B — registration (coordinator, one squadron at a time)

Per squadron, from its plan's **Registration sheet**:

- [x] `AssetMappingData`: `<Name>SquadronView`, `<Name>SquadronData` (placement resolves through `ReinforcementData`).
- [x] Addressables: view + placement → `<Faction>UnitViews`; data → `Data`; icons → `SharedIcons` (address = asset path).
- [x] Faction rosters (`RepublicFaction`, `SeparatistFaction`, `RebellionFaction`): display name, role text, icon, price, build time, level, max count 10, capacity 1.
- [x] `ShipUiData.squadronIconWrapper`, `TooltipIconData.icons`, `ReinforcementData.spawnSquadronWrapper`, `ShipSfxData.squadrons` (donors in Research).
- [x] Enemy AI: reads the faction roster (`EnemyFactionModel.SquadronFactionData`) → new types enter production automatically; `UnitRole` set per squadron.
- [x] Carrier bays unchanged: R kept Belbullab in CIS bays. CIS interceptor matchup icon → Tri-Fighter (`MatchupRules`).
- [x] Registration diff = additions only; Balance inventory loads all 10 with DPS estimates; Console clean.
- [x] A-6 icon moved from `Art/Textures/Models/RepublicShips/A6/` to `Art/Textures/Ui/Icons/SquadronIcon/Republic/` (GUID kept; `SquadronIconPrefabTests` failed on the old folder).
- [x] Restored the 32 U-Wing files that commit `58d06900d` (N-1) deleted from `HEAD`; working files matched `c63d97991` byte for byte.

## Phase C — tests and tuning

- [x] Test review: registry/roster tests are generic over the enum and rosters (`BalanceInventoryTests`, `ShipSfxDataCoverageTests`, `SquadronIconPrefabTests`, `FactionUnitAvailabilityTests`, `EndGameLossCatalogTests`); no edits needed. `WeaponTaxonomyTests` fighter/interceptor pairs stay explicit: new squadrons break the pair rule by design (T-Wing cheaper than X-Wing, Tri-Fighter tougher than Vulture), so no pairs added.
- [x] Weapon tuning: unit-scoped `damageMultiplier` of 181–196 → target raw DPS; B-Wing split 20/45/35 laser/ion/torpedo.
- [x] DuelSim pass; four retunes (A-6, Mankvim, T-Wing, U-Wing) + Z-95/Tri-Fighter hull. Results in Research.
- [x] `UnitRole` for the 10 new squadrons via `ShipRoleRules` bands (rebalance convention); existing squadrons untouched.
- [x] EditMode after final data: `Squadrons` 258/258, `Balance` 74/74, `Combat` 389/389, `Economy` 149/149, `Composition` 40/40. `Audio` 139/139 ran after registration, before tuning (tuning touches no audio data).
- [ ] Not run (Editor in someone else's Play Mode session): `EndGameLossCatalogTests`, `EnemyFactionControllerLifecycleTests`, `EnemyProductionDecisionModelTests`, `ShipSfxDataCoverageTests` (re-run).
- [x] Per-faction battle checks queued → [[TODOs/User_Acceptance_Queue]].

## Important Values (provisional squadron totals)

| Squadron | Faction | Class | Craft | Price | Lvl | DPS | Hull | Shields | Role |
|---|---|---|---|---|---|---|---|---|---|
| A-6 | Republic | Fighter | 8 | 300 | 1 | 195 | 1,300 | 80 | Budget early fighter |
| Clone Z-95 | Republic | Fighter | 6 | 375 | 1 | 245 | 1,600 | 150 | All-rounder, missiles |
| Naboo N-1 | Republic | Fighter | 5 | 425 | 2 | 260 | 1,350 | 250 | Fast escort, light torpedoes |
| Mankvim | CIS | Interceptor | 10 | 325 | 1 | 260 | 800 | 0 | Cheap fast bomber hunter |
| Tri-Fighter | CIS | Interceptor | 8 | 500 | 2 | 340 | 1,200 | 0 | Strongest CIS anti-squadron |
| Coyote | CIS | Bomber | 6 | 375 | 1 | 235 | 1,400 | 0 | Light bomber, faster than Hyena |
| T-Wing | Rebels | Interceptor | 5 | 450 | 1 | 305 | 1,100 | 300 | Cheap A-Wing alternative |
| E-Wing | Rebels | Fighter | 4 | 700 | 3 | 375 | 2,200 | 700 | Elite space superiority |
| B-Wing | Rebels | Bomber | 3 | 750 | 3 | 430 | 2,400 | 750 | Ion shield breaker; `IonShot 9` |
| U-Wing | Rebels | Fighter | 3 | 550 | 2 | 180 | 3,200 | 1,000 | Tank / escort; `Brawler` |

- Republic rule (user): every new Republic squadron weaker than ARC-170 (DPS 286, hull 2,088, price 450).
- Roster after all phases: Rebels F3/I2/B2, Republic F5/I1/B2, CIS F2/I2/B3, Empire F3/I2/B2.
- Craft count final per model scale and [[TODOs/Bugs/Squadron_Count_Stacking_And_FPS]].

- Final tuned values supersede this table → [[TODOs/Features/Squadron_Roster_Expansion - Research#Final values (Phase C, 2026-12-01)]].

## TODO

- Run the 4 blocked fixtures; then move this plan, Research and the 10 import plans to `Review/Features/`.
- User battle acceptance (queue lines).
- Reusable guidance extracted → [[AssetPipeline/Guides/ALO_MODEL_IMPORT_GUIDE]] §6 (squadron registration list, separate-index commit lesson).
