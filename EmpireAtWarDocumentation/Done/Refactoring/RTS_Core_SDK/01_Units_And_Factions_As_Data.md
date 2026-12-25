---
category: Refactoring
status: done
created: 2026-12-24
updated: 2026-12-25
tags:
  - sdk
  - data
  - factions
  - units
acceptance: passed
completed: 2026-12-25
---
# 01 Units And Factions As Data

Parent → [[TODOs/Refactoring/RTS_Core_SDK]]. Owner plan → [[TODOs/Refactoring/Faction_Scalability]] (Phases 2–5). Inventories (2026-12-24, static reading, nothing run):

- [[Done/Refactoring/RTS_Core_SDK/01_Units_And_Factions_As_Data - Inventory Units]]
- [[Done/Refactoring/RTS_Core_SDK/01_Units_And_Factions_As_Data - Inventory Factions]]

## Goal

- New faction, ship, squadron = assets only. Result: `ShipType`, `SquadronType`, `FactionType` have no members left (typed numbers); the types stay.
- Old saves, online play and Addressables keep working: every definition keeps its old enum int as id and old enum name as key.

## State (2026-12-25, done)

- **Done 2026-12-25.** The user played the current project and confirmed: "i checked - it worked". Acceptance passed; queue lines removed.

- Code complete (N1–N8), tests run. Only user checks left → [[TODOs/User_Acceptance_Queue#RTS Core SDK]] (4 lines). No uncommitted code from this plan.
- Scope = the short route N1–N8. Optional follow-ups and the two user questions moved to [[TODOs/Refactoring/RTS_Core_SDK#Follow-ups from plans 01–03 (optional)]].
- Reusable guidance: `AGENTS.md` → Change Safety (new unit = definition asset in `UnitCatalog`, `2ed18d2e2`); [[Rules/TEST_GUIDELINES]] (one global `[SetUpFixture]`).
- Committed on `main`, each with a clean compile:

| Step | Commit | What |
|---|---|---|
| U1 | `8d0b939f8` | 142 unit definitions, `UnitCatalog`, sync tool, parity test |
| U2a-i | `eb044d0ca` | unit data, view, icon, preview load through the catalog |
| U2b | `db51fdfdb` | `HangarBaySave`, `TutorialUnitEntry` (save shape apart from asset shape) |
| F1 | `04f555dd5` | `FactionId`, faction `key` / `displayName`, catalog lookups |
| U2c-1 | `0bb776f98` | rosters, dock ships, AI fleet jobs, tutorial rows reference definitions |
| U3a | `6971d1be7` | unit ids as plain numbers in `UnitSave` / `UnitTypeSave`; validator uses the catalog |
| F2 | `1e3d633d2` | faction names and dropdowns from the catalog |
| F3 + F4 | `4881faadb` | tutorial opponent and menu sound as data; faction text output uses `Key` |
| N1 | `cfaaa3683` | unit request ids, labels, logs, scenario files use `Key` |
| N2 + N4 | `7d3713088` | enum members in game, editor and `Tools` code → constants; editor text from the catalogs |
| N3 + N5 + N6 | `18c527177` | test literals → `TestUnits` / `TestFactions`; enum members and `UnitDefinitionSync` deleted; Inspector pickers |
| N7 | `782a7d16f` | old registries deleted; `UnitCatalog` is the only unit source |
| N8 | `4ac6ee4e9` | test run; one shared Edit Mode set-up, two test fixes |

- Tests: all 19 categories ran 2026-12-24 after N7 → 7,032 / 7,037 pass; 5 `Health` failures are older prefab issues (Progress → N8). **Not run:** `MapGeneration`, `MapExhaustive`, `NavigationExhaustive`, `MusicReplacement`, `EditorPlayMode`.
- Not played by anyone yet → [[TODOs/User_Acceptance_Queue#RTS Core SDK]].
- The enums `ShipType`, `SquadronType`, `FactionType` have no members: they are typed numbers. A new unit or faction = definition asset + catalog row, no enum entry and no other registry row.

## Steps: short route N1–N8 (done)

Shorter route than the type swap in the step lists below. Standard pattern = dedicated id struct; this keeps the enum types as typed numbers instead (non-standard, chosen for cost: ~200 pass-through files and all remaining assets stay untouched). Rename to `ShipId` / `SquadronId` / `FactionId`-style names later = one Serena rename each.

- [x] N1 (done 2026-12-24, see Progress) Unit names → keys. `UnitRequest.Id` for ship/squadron requests from `definition.Key`; AI string comparisons use the same key; `UnitLogKeys` table (copy of `FactionLogKeys`) behind `UnitTypeId.ToString()` for logs and telemetry; `EndGameLossCatalog.RetiredUnitName` and cheat labels from `Key`; `ScenarioFile.ParseEnum<ShipType>` → `UnitCatalog.TryGetByKey`. Sites: Inventory Units → section C (~20 files).
- [x] N2 (done 2026-12-24, see Progress) Member literals in game code → constants. Units: 82 `ShipType` + 2 `SquadronType` uses in 7 files (`HangarStockMigration` 47, `BattleSaveValidator` 32, `ShipRequestRestore`, `AutoPowerCombatSnapshot` → data reference, `EndGameLossCatalog`, the sync tool). Factions: 31 uses in 10 files (Inventory Factions → section E). One game-only constants file per enum (`(ShipType)205` style `const`), named for old saves.
- [x] N3 (done 2026-12-24, see Progress) Member literals in tests → `TestUnits.X` / `TestFactions.X` constants (`const` so `[TestCase]` still compiles): ~878 unit + 358 faction uses, one scripted rename per enum through Serena `replace_in_files`. Five test files carry another session's uncommitted edits (`CorvetteLoadoutTests`, `ForwardMainBatteryTests`, `TartanTests`, `ShipPursuitTests`, `UnitBoltColorTests`): commit those first or edit on top.
- [x] N4 (done 2026-12-24, see Progress) Editor + `Tools/**/*.cs` literals and `Enum.GetValues` users (13 + 12 editor files, 22 tool scripts; tool scripts are not checked by a Unity compile).
- [x] N5 (done 2026-12-24, see Progress) Delete the enum members. Fix what the compiler reports: `switch` on members (4 files), `Enum.IsDefined` leftovers, sorted lists.
- [x] N6 (done 2026-12-24, see Progress) Catalog-backed Inspector pickers for the three number types (`PropertyDrawer`), so fields that still store the number (`HangarBay.squadronType` in 54 `ShipData`, `ShipSfxData` maps, faction-keyed tables) show a unit or faction list. Without it Unity draws an empty enum dropdown.
- [x] N7 (done 2026-12-24, see Progress) Delete the temporary pieces (`UnitDefinitionSync` already deleted with N5): old registries (`ShipsData`, `ShipUiData` maps, `ReinforcementData` unit maps, `ShipAssets`, `SquadronAssets`), `UnitCatalogParityTests` parts that read them.
- [x] N8 (done 2026-12-24, see Progress) One test run (user-approved for the end of plan 01): all categories touched.
- User checks (one skirmish per faction, an old save, one online match, the Inspector picker) → [[TODOs/User_Acceptance_Queue#RTS Core SDK]].
- Not in this plan (optional, master plan follow-ups): U2c-2 hangar bays as definition references, U2c-3 `ShipSfxData`, F7 fold faction tables into the definition, F8 tooltip icon slots, type rename.

Why the pace was slow (measured 2026-12-24): agent steps took 2–17 min each (20–145 tool calls); fixed cost per agent = cold read of `AGENTS.md` + 4–5 notes, one-symbol-at-a-time edits, 3–6 recompiles at 20–40 s, before/after data dumps. For the next run: one inventory section per brief instead of whole notes, one recompile per step, dumps only where assets change.

## Works with the loading plan (checked 2026-12-24, by reading)

Other plan → [[TODOs/Optimization/Loading_Speed_And_Prewarm_Plan]]. No design conflict. Four things to coordinate:

- **Order.** That plan measures a Player baseline, then compares builds lever by lever. Plan 01 changes what loads (catalog lookups, `Model` bundle contents; N7 removes `ShipsData` / `ShipUiData` entries). A plan 01 commit between their baseline and a lever build pollutes the comparison → finish N1–N8 before their Step 1 baseline, or freeze plan 01 while they measure.
- **Same files, uncommitted there.** Their Step 0 holds uncommitted edits in `Composition/DevBattles/{ScenarioArguments,ScenarioBattleLauncher,ScenarioRegistrations}.cs` + new `LoadingTour*` files. N1 changes scenario name parsing (`ScenarioFile`, `ScenarioSpawner`) in the same folder → run N1 after they commit, or leave the scenario part of N1 to them.
- **Preload keys.** Their trap T3: a preload by address while the load uses the GUID misses the cache. U2a-i moved every unit data / view / preview load **and** preload to the definition GUID → consistent. Their lever A must take unit keys from `UnitCatalog` definitions, never rebuild `<Name>ShipView` addresses.
- **Types.** Their lever A preload key and setup controllers pass `FactionType`. The short route (N1–N8) keeps the type → no churn for them. The full type swap would change those signatures mid-flight.

Checked, no problem:

- `UnitCatalog` loads at project start (`ProjectAssetBootstrap`). Its 142 icons were already loaded at start through `FactionCatalog` → `FactionData.Icon` (direct sprites), so launch → menu gains ~4 retired-unit icons and 143 small assets.
- Bundle duplication target 0: catalog, faction definitions, unit definitions, fleet jobs and `TutorialScript` are all in the pack-together `Model` group → one copy. `InterfaceSfxData` uses a text key, not a definition reference → no copy in scene data.
- To do with their lever C ownership guard: the Chimaera and Devastator icons are not explicit `SharedIcons` entries (140 of 142 are); after N7 they are owned only through `UnitCatalog` → add the two entries.
- Planets: their P1/P2 introduce a `PlanetCatalog`; plan 03 needs the same thing → build it once, see [[Done/Refactoring/RTS_Core_SDK/03_Planets_As_Data]].

## Decision

- Data identity = definition asset (`ShipDefinition`, `SquadronDefinition`, `FactionDefinition`). Runtime identity = id value type: `UnitTypeId` (category + int), `FactionId` (new, `Battle/Players`, encoded like `PlayerId` so `default` = none).
- `Model` subclasses, saves, messages hold ids, never ScriptableObjects (R7; plain data leaves the battle).
- Runtime dictionaries key by id, never by asset reference. Why: a definition referenced from a scene and from a bundle can be two objects in a build.
- `UnitTypeId.ToString()` → `Ship:205`. Request ids, logs, scenario files use `definition.Key`. Avoid: a key string inside the struct (ids rebuilt from saves would print differently).
- Definitions hold `AssetReference` to data, view, preview; icon is a direct `Sprite` (as `ShipUiData` today). Audio clips never sit on a definition (catalog loads at project start).
- Roster rows stay `definition → FactionData` per faction (price, level, limit).
- Strangler: each step compiles and plays the same. Temporary implicit enum ↔ id bridges during type swaps; removed with the enums.

## Stable id rules

- Unit ids: reserve removed ship ids 3, 4, 6, 18, 206. Id 0 is a real unit (Venator, Delta7) → null definition = none, never id 0. Ship and squadron ids overlap → always carry the category.
- Unit keys unique across ships **and** squadrons (production queues compare the string only).
- Faction ids ≥ 0 (`NO_ALLY` = -1). A missing save field still loads as id 0 (Republic), as today.
- Ids are serialized fields; never derived from list order or asset name.

## Steps: units

- [x] U1 Definitions + `UnitCatalog` + sync tool + parity test (additive). 142 definitions, 1 catalog. Commit `8d0b939f8` (2026-12-24): compile 0 errors, second sync run = 0 changes, test written and not run.
- [x] U2a-i Lookups → catalog: data, view, icon, preview read from the definition; `UnitCatalog` addressable (group `Model`) and registered in `MainMenuScope` + `BattleScope`. Commit `eb044d0ca` (2026-12-24, 41 files): compile 0 errors; tests updated, not run; **not yet played**.
- [x] U2a-ii (done 2026-12-24 as N7) Delete `ShipsData`, `ShipUiData` maps, `ReinforcementData` unit maps, `ShipAssets`, `SquadronAssets` (+ their Addressables and mapping entries); new source for the sync tool; ~18 fixtures that assert the old registries (incl. `TartanTests`, held by another session); `Tools/Blender/*/Register.cs`, `PreviewControlGroups`, `DockShopUiBuilder`, `ApplyIdentityRebalance`.
- [x] U2b Split save DTOs from asset data: `HangarBaySave` (int, same field names) for `HangarSave.bays`; `TutorialUnitEntry` (authoring) apart from runtime `SurvivalWaveEntry`. 2026-12-24: compile 0 errors; hangar, unit and structure JSON identical to before; 24 tutorial rows unchanged; `HangarSaveFormatTests` written, not run.
  - U2c: `HangarBaySave.ToBay()` (called by `HangarBayFit.Fit`) casts int → enum; it needs the catalog once `HangarBay` holds a definition.
- [x] U2c-1 (done 2026-12-24, `0bb776f98`: rosters, dock ships, fleet jobs, tutorial rows; hangar bays, station bays and SFX maps → master plan follow-ups) Asset fields → definition references: rosters (106 + 45), `dockShips` (26), fleet jobs (163), hangar bays (155 in 54 `ShipData`), station bays (5), tutorial rows (24), SFX maps (147). Before/after dump must match; list order kept (AI picks and waves depend on it). Needs a clean tree for `ShipData`.
- [x] U3a (done 2026-12-24, `6971d1be7`; request ids moved to U3b) Ids in saves, network, requests: DTO fields `int` with the same names; `Enum.IsDefined` → catalog; `UnitRequest.Id` = key. JSON stays byte-compatible (fixture save from before the change).
- Replaced by N1–N6 (the types stay as typed numbers): U3b Enum types → `UnitTypeId` in code, by folder: Economy → EnemyAi → Entities → Ui/Tutorial/Cheats. 135 prod, 13 editor, 104 test files. First add `TestUnits` named ids (878 test literals change by rename).
- [x] U4 (done as N2, N4, N5, N7: members deleted, types kept) Delete enums; game-only constants for the save-migration tables (`HangarStockMigration`, `BattleSaveValidator`, `ShipRequestRestore`); `AutoPowerCombatSnapshot` reference hull → data; tools (`fleet_report.py`, scenario JSON, AloImport recipes, `ShipIconGenerator`).

## Steps: factions

- [x] F1 `FactionId` (`Battle/Players`, `default` = `None`), definition `key` / `displayName` / `Id`, catalog `Get/TryGet(FactionId)`, `TryGetByKey`; 5 assets gained 2 lines each; `FactionCatalogIdentityTests` (`Core`). 2026-12-24. Catalog index lookup left for F2.
- [x] F2 (done 2026-12-24, `1e3d633d2`) Names and dropdowns read the catalog (~20 files). Dropdown index = enum int in 4 menu files → index by catalog order explicitly.
- [x] F3 (done 2026-12-24, `4881faadb`) Tutorial opponent and menu selection clip → definition (6 C#, 6 assets).
- [x] F4 (done 2026-12-24, `4881faadb`) Station addresses, telemetry, analytics, logs use `key` (16). **Before F5** (a missed `ToString()` would print a number; `fleet_report.py` then finds no jobs, no error).
- Replaced by N2–N5 (the type stays as a typed number): F5 Type swap in four parts (16 + 36 + 16 + 21 files). 61 more prod files use `slot.Faction` without naming the type (34 in `EnemyAi`).
- [x] F6 (done as N3–N5: members deleted, type kept) Tests (63–66 files, 358 literals; `[TestCase]` needs int constants), editor (8–12), `Tools/**/*.cs` (22, not checked by a normal recompile); delete the enum.
- Not in this plan (master plan follow-ups): F7 Fold faction-keyed tables into the definition, one per commit, audio last: `stationIcons`, `secondStationWrapper`, `levelWrecks`, `hangarBays`, `stationRadii`, `battleMusicData`, `voices`, `factionAnnouncers`, `factionColors`, `factionDamageScales`, `MatchupRules` icons; plus `FleetJobsData.faction`, `TutorialFactionUnits.faction`.
- Not in this plan (master plan follow-ups; the named menu sound fields went in F3): F8 Count assumptions: `TooltipMatchupRow` (4 icon slots), `MenuFactionSfxService` switch, `InterfaceSfxData` named fields.

## Corrections to older notes

- Ships **are** shared between factions: `Tector` (Republic, Empire); `InterceptorFrigate`, `IPV1`, `MandalorianKeldabe` (all 5). `CheatPresenter` no longer throws on duplicates. No squadron is shared today.
- No roster lists `Peleset`, `Recalcitrant`, `CorellianBattlecruiser`, `SquadronType.Delta7`; they keep definitions for old saves.
- `FactionType` literals in prod: 31 in 10 files (not 27 / 11).

## Open (user)

- Both questions moved to [[TODOs/Refactoring/RTS_Core_SDK#Open questions (user)]] (6: `WeaponDefinition.faction` / `scope`; 7: `zoneOwner` telemetry). Neither blocks acceptance.

## Edge Cases

- `HangarBay` is asset data **and** the save/network payload → U2b before U2c, or saves get instance ids with no compile error.
- Overloads that differ only by enum type (`ConstructUnitRequest` incl. an `int level` overload, `CanSpawnUnit`, `GetSpawnPrefabKey`, `GetUnit`, `AddGroup`, `Configure`) → signatures take `UnitTypeId`, never `int`.
- Installers register the enum value by type (`ShipInstaller`, `SquadronInstaller`); a missed registration fails at spawn → `RealEntityCompositionTests`.
- Three UI lists sort by the int → `UnitTypeId` compares category, then id.
- `CancelPurchaseCommand.RequestId` sends the key string; lobby sends faction ints → the type swaps need no protocol bump; a changed key scheme or a new faction does.
- Units load by Addressables GUID → every group that holds unit data, views or previews must keep "Include GUIDs in Catalog" on (all 19 groups have it, 2026-12-24). A new game's groups need the same (plan 07 setup).
- Other sessions add ships while this runs → a new ship needs its `ShipDefinition` (unused `id`, `key`, icon, data, view, preview) added to `UnitCatalog` by hand; the sync tool is gone. `AloRegistrationWriter` and `ShipIconGenerator` update an existing definition and stop with a message when it is missing.
- Other sessions hold uncommitted `ShipData`, ship prefab and Ships-test edits (2026-12-24) → U2c and U3b wait for a clean tree for those files.

## Verification

- Per step: `unity recompile --json` 0 errors; tests only on user request.
- Dumps identical before/after each asset migration (script diff).
- Final (changed with the short route): `ShipType`, `SquadronType`, `FactionType` stay as typed numbers with no members. Throwaway faction with one ship and one squadron by assets only → buildable, spawns, AI uses it: not done here → [[TODOs/Refactoring/RTS_Core_SDK/10_Proof_Project]].
- User: one skirmish per faction; load a save from before the change; one online match.

## Progress

- 2026-12-24: inventories written.
- 2026-12-24: U1 done, commit `8d0b939f8` (301 files: 299 new, `UnitTypeId.cs` + `TEST_INVENTORY.md` edited). New: `UnitDefinition`, `ShipDefinition`, `SquadronDefinition`, `UnitCatalog`, `Editor/Units/UnitDefinitionSync`, `Tests/Editor/Core/UnitCatalogParityTests`, `Assets/Settings/Data/Units/UnitCatalog.asset`, `<Name>ShipDefinition.asset` / `<Name>SquadronDefinition.asset` beside each data asset. `UnitTypeId` gained `Id`, `FromShipId`, `FromSquadronId`. `VenatorII` uses the Resolute icon and preview (as in the old registries). No `displayName` field (no reader yet).
- 2026-12-24: U2a split in two commits: (i) runtime reads data, view, icon, preview through the catalog, old registries kept; (ii) delete the old registries.
- 2026-12-24: U2a-i done, commit `eb044d0ca`.
  - `UnitCatalog` gained `GetShip(ShipType)`, `GetSquadron(SquadronType)` (throw naming the id) and implements `IShipIconProvider`.
  - Changed load/preload sites: `ShipFactory`, `SquadronFactory`, `SquadronPool`, `ReinforcementPlacementFactory`, `BattleAssetPreload`, `ShotPoolPrewarmer`, `UnitCombatProfileCatalog`, `FactionRoster`, `ShipSpawnClearance`, `ShipSpawnReachability`, `BattleSaveValidator`, `ScoutUnits`, `UnitSheetCatalog`, `ProductionUiController`, `SimulationSetupUiController`.
  - Keys: every load and preload uses the definition GUID (`Data`, `View`, `ReinforcementPreview`). Checked by script: all 426 keys and 142 icons equal what the old path resolved to; `AssetMappingData` remaps none of them.
  - Removed: `ShipsData` and `ShipUiData` registrations and preloads; `BattleAssetPreload.PreloadShipViewBeforeRunning` literal → `ShipDefinition.PreloadView`.
  - `ReinforcementData.GetPreviewKeys` → `GetStructurePreviewKeys`; a rostered unit without a definition now throws (was skipped).
  - Import hooks: `AloRegistrationWriter`, `ShipIconGenerator` call `UnitDefinitionSync.Sync()`. The sync reads copies of the registries (they cache their lookup, so a sync right after an import saw stale rows).
  - Verified by main agent: all 19 Addressables groups have `m_IncludeGUIDInCatalog: 1` → GUID keys resolve in player builds.
  - Open: `Tools/Blender/*/Register.cs` write the registries without a sync → run `Tools/Units/Sync Unit Definitions From Enums` after such an import. ALO import journal does not roll back definition assets.
  - Pending user: one skirmish (ships and squadrons spawn, icons, placement previews, hangar launches), one battle-simulation setup screen, load one save.
- 2026-12-24: U2b done, commit `db51fdfdb`: `HangarBaySave` for `HangarSave.bays`, `TutorialUnitEntry` for tutorial rows; JSON byte-identical (script), 24 tutorial rows unchanged. For U2c: `HangarBaySave.ToBay()` casts int → enum and will need the catalog once `HangarBay` holds a definition.
- 2026-12-24: F1 done, commit `04f555dd5`.
- 2026-12-24: U2c-1 done, commit `0bb776f98` (59 files; assets: 5 factions, 5 fleet jobs, `TutorialScript`).
  - New fields: `FactionDefinition.shipRoster` / `squadronRoster` (`UnitRosterRow<TDefinition>`: `unit`, `data`), `merchantShips`; `FleetJobsData.Row.shipDefinition` / `squadronDefinition`, `stealthScoutShip` (`hasStealthScout` dropped: empty = none); `TutorialUnitEntry.unit`. `FactionDataWrapper`, `SquadronFactionDataWrapper` deleted.
  - Check: accessor dump before == after (374 lines); counts 106 / 45 / 26 / 163 (131 ship, 32 squadron) / 1 / 24; second re-save = no change.
  - Tools updated: `AloRegistrationWriter`, `BalanceUnitAdapter`, `ShipIconGenerator`, `Tools/DockShop/*`, `ApplyIdentityRebalance`, `ApplyUnderworldVoices`, `registry_plan.py`, `fleet_report.py` (+ fixtures).
  - Open: `TartanTests.SavedRegistrations_…` (held by another session) still reads `ships.keyValue` → fails when run; fix = read `FactionDefinition.Ships[ShipType.Tartan]`. 110 finished one-off `Tools/Blender/*` scripts still use the old property paths (a rerun hits a null property).
  - Tests updated, not run: `Economy`, `EnemyAi`, `Ships`, `Abilities`, `Audio` fixtures touched.
- 2026-12-24: U3a done, commit `6971d1be7`: `UnitSave` / `UnitTypeSave` unit fields are `int` (same names); `BattleSaveValidator` unit checks use `UnitCatalog`; JSON identical. No other save, message or command field held the unit enums (reflection scan). `UnitRequest.Id` strings and AI `.ToString()` sites move with U3b.
- 2026-12-24: F2 done, commit `1e3d633d2` (32 files): names from `DisplayName`; dropdowns from `FactionCatalog.Factions` order (`Contains`, `IndexOf`, `At`, `GetDisplayNames`); `FactionDisplayNames`, `SurvivalFactionOptions` deleted; online client sends the faction id, host ignores an unknown one in `ApplyMemberEdit` (`SkirmishModel` no longer checks). Left: `BattleSaveValidator` lines ~135, ~241 `Enum.IsDefined(FactionType)` → F4; 10 log/telemetry/analytics `ToString()` sites → F4.
- 2026-12-24: F3 + F4 done, commit `4881faadb` (47 files). F4: 24 text sites use `definition.Key` (station address, telemetry, analytics, crash, AI logs, scenario parse) through `Battle/Players/FactionLogKeys` (filled by `ProjectAssetBootstrap`); validator uses `FactionCatalog.Contains`; output capture identical. F3: `FactionDefinition.tutorialOpponent`; selection sound = `InterfaceSfxData.factionSelections` rows (`factionKey`, `clip`) + `defaultFactionSelection` (clips stay in the audio asset: a clip on the definition would load at project start; a definition reference in scene-held audio data would be copied in builds); `empireSelected` / `rebellionSelected` / `underworldSelected` removed. Stale: `TODOs/Features/Underworld_And_Black_Sun_Import.md` line ~195 still names `underworldSelected` (held by another session).
- 2026-12-24: N1 done, commit `cfaaa3683` (40 files), compile 0 errors, tests updated and not run.
  - One table `Battle/Entities/Shared/UnitKeys` (not `UnitLogKeys`: it also gives `UnitRequest.Id`, and the AI compares those ids, so both sides must read one source). Filled by `ProjectAssetBootstrap`, in Edit Mode tests by `Tests/Editor/Support/UnitKeysSetUp`. Unknown id → plain number, as the enum printed.
  - `ScenarioSpawner` finds ships with `UnitCatalog.TryGetByKey`.
  - Checked by script: 96 + 46 definition keys and ids == enum names and numbers; a compiler-based scan of the Editor and Player code finds no other name-based text.
  - Left for N4: editor code that uses names (`AloRegistrationWriter`, `AloSquadronCatalogVerifier`, `BalanceUnitAdapter`, `BalanceStructureAdapter`, `ShipReinforcementPreviewPostprocessor`, `ShipReinforcementPreviewSync`, `SquadronViewPrefabBuilder`). `UnitKeys` is empty in the Editor outside Play Mode → read `UnitCatalog` there.
  - Order trap: `UnitDefinitionSync`, `ShipAssets.GetViewKey`, `SquadronAssets` and the enum-against-definition checks in `UnitCatalogParityTests` need the enum names → they stop working at N5, before N7 deletes them.
- 2026-12-24: N2 + N4 done, commit `7d3713088` (94 files), compile 0 errors, tests not run and not edited.
  - Constants: `KnownShips` (93), `KnownSquadrons` (36) in `Battle/Entities/Shared`, `KnownFactions` (5) in `Battle/Players`; same namespaces as the enums; only members that code names. Example: `ShipType.VenatorII` → `KnownShips.VENATOR_II`.
  - Editor code reads `EditorUnitCatalog.Load()` (new, `Editor/Units`) and `FactionDefinition.Key`; the balance window's squadron field lists the catalog (`BalanceField.CatalogNames`).
  - Checked: compiler-based scan finds 0 named members outside enum files, constants files and tests; editor dump (balance fields, simulator factions, role roster, preview paths; 26,464 lines) identical before and after; 134 constants == catalog keys.
  - `Tools/**/*.cs`: each script that names an enum compiled alone with Roslyn against the project code: no new error. 11 old errors in 6 scripts stay: `InspectPlacement`, `BuildResurgent`, `Wavecrest/Verify`, `BuildXyston`, `YWingBomberVerify`, `SetupCrowdedBattle`.
  - `AutoPowerCombatSnapshot` uses a constant (`KnownShips.CORELLIAN_CORVETTE`), not a data reference.
  - Still needs enum names, breaks at N5: `UnitDefinitionSync`, `ShipAssets.GetViewKey`, `SquadronAssets` (delete in N7). Prints a number after N5: two `FactionCatalog` error messages, report lines in 6 finished `Tools` scripts.
- 2026-12-24: N3 + N5 + N6 done, commit `18c527177` (155 files), compile 0 errors (Editor, tests, player code), tests updated and **not run**.
  - Tests: 1,247 literals → `TestUnits.X` / `TestFactions.X` (`Tests/Editor/Support`, `const`). `FactionLogKeysSetUp` fills faction keys for Edit Mode tests, like `UnitKeysSetUp`.
  - `UnitCatalogParityTests`, `FactionCatalogIdentityTests`: the frozen list (`ReleasedUnits`: 96 ships, 46 squadrons; 5 factions) must be **contained** in the catalog, no longer equal to it → a new unit does not break them, a changed or lost id/key does.
  - `UnitDefinitionSync` deleted. ALO import writes and journals the unit's definition; import and icon update stop when the definition is missing. Finished `Tools/Blender/*/Register.cs` scripts still write only the old registries.
  - Picker: `Editor/Units/CatalogIdDrawer` + `ShipTypeDrawer`, `SquadronTypeDrawer`, `FactionTypeDrawer`. Checked by script: all 969 stored numbers in `Assets/Settings` get the right drawer and resolve to a key; a pick changes only its field; drawing dirties nothing. Not looked at on screen. `FactionDefinition.factionType` stays a number field (a new faction needs a number no catalog row has).
  - Test categories touched: `Abilities`, `Audio`, `Balance`, `BattleInput`, `Capture`, `Combat`, `Composition`, `Core`, `Economy`, `EnemyAi`, `GameFlow`, `Health`, `Map`, `Navigation`, `Networking`, `Ships`, `Simulation`, `Squadrons`, `Ui`; explicit: `MapGeneration`, `MapExhaustive`, `NavigationExhaustive`, `EditorPlayMode`, `MusicReplacement`.
  - Test case names now show numbers (`Foo(205)`); so do report lines in 6 finished `Tools` scripts.
  - Left for N7: `ShipsData`, `ShipUiData` maps, `ReinforcementData` unit maps, `ShipAssets`, `SquadronAssets`; the registry rows written by `AloRegistrationWriter` and `ShipIconGenerator`; the registry checks in `UnitCatalogParityTests`.
  - `AGENTS.md` → `Change Safety` no longer names the deleted sync tool (commit `2ed18d2e2`).
- 2026-12-24: N7 done, commit `782a7d16f` (54 files, −2,415 / +131 lines).
  - Deleted: `ShipsData`, `ShipUiData` (class, asset, Addressables entry, `AssetMappingData` row), `ShipAssets`, `SquadronAssets`, the two unit maps in `ReinforcementData` (structure previews stay). `VIEW_SUFFIX` → `EditorUnitCatalog.SHIP_VIEW_SUFFIX`.
  - Checked before deletion: 380 registry rows (96 data, 142 icons, 142 previews) == definitions; no runtime reader.
  - ALO import contract keeps `factionGuid`, `assetMappingGuid`, `tooltipGuid`; recipes, schema and Python plan updated; 34 Python tests pass. `DockShopUiBuilder`, `ApplyIdentityRebalance`, `PreviewControlGroups` read `UnitCatalog`.
  - Tests: 18 `Ships` / `Squadrons` / `Economy` fixtures read definitions, same assertions; `UnitCatalogParityTests` checks that each definition names a data asset, view, preview and icon of the right type.
  - Compiled: Editor and player code (release + development assemblies).
  - Left: ~110 finished `Tools/Blender/*` scripts still name the old registries (a rerun fails).
- 2026-12-24: N8 test run, EditMode, explicit off, one category per pass, on the working tree (it held the loading session's uncommitted edits). Fixes in `4ac6ee4e9`.
  - Final results, passed / total: `Abilities` 347/347, `Audio` 141/141, `Balance` 79/79, `BattleInput` 515/515, `Capture` 155/155, `Combat` 469/469, `Composition` 53/53, `Core` 244/244, `Economy` 190/190, `EnemyAi` 1363/1364 then the failed fixture `FleetJobsDataTests` 19/19 after its fix, `GameFlow` 314/314, `Health` 544/549, `Map` 189/189, `Navigation` 600/600, `Networking` 142/142, `Ships` 815/815, `Simulation` 78/78, `Squadrons` 288/288, `Ui` 505/505.
  - Cause of 56 first-run failures (`Core` 2, `Ships` 23, `Squadrons` 4, `GameFlow` 27): N1 and N3 added a second and third global `[SetUpFixture]`; the runner executes only one → `UnitKeys` empty, `SceneLeakGuard` off since N1. Now one class, `Tests/Editor/Support/EditModeTestSetUp`. Never add another `[SetUpFixture]` to the global namespace.
  - `FleetJobsDataTests.EveryRow_…`: `Has.Count` on an array (written in U2c-1, never run) → `.Count`. `UnitCatalogParityTests.UnitKeys_…`: compared string objects; the catalog can reload during a run → compares text.
  - Not from this plan (its commits touch no prefab), open: `HardPointDestructionVfxPrefabTests.ModelPrefabs_EnabledDestructionEffectsHaveDedicatedAnchors` (`IPV1ShipView` `Laser_0` 0.867, expected 1–8); `HealthOverlayAnchorTests.ShipSelectionRing_InitializationFitsHullWithoutMovingHealthAnchor` for `Aggressor`, `Crusader`, `Kandosii`, `Merciless`. Prefabs imported 2026-12-22 / 23.
- User 2026-12-24: commit on compile only; one test run when plan 01 is done.
- Proposed to user 2026-12-24 (awaiting answer): keep the three enum types, delete their members (typed numbers), move member literals to constants (`TestUnits`, game-only legacy ids), add catalog-backed Inspector pickers; skip the 220-file type swap, U2c-2 and F7 for now.
- Tests not run since U2c-1 (`0bb776f98`): U2c-1, U3a, F2, F3, F4. Suggested: `Core`, `GameFlow`, `Economy`, `EnemyAi`, `Ships`, `Ui`, `Audio`, `Capture`, `BattleInput`, `Abilities`, `Networking`, `Composition`.
- Remaining U2c: U2c-2 `HangarBay` (54 `ShipData` + `SpaceStationData`; waits for other sessions' `ShipData` edits), U2c-3 `ShipSfxData` maps (asset hangs on the battle scene → load by address first, or its definition references are copied into scene data with their icons).
- 2026-12-24 test run (user request), EditMode, explicit off, on U1 + U2a-i + U2b + F1: `Composition` 53/53 (150 s), `Core` 214/214, `GameFlow` 299/299. Covers `RealEntityCompositionTests`, `DependencyDirectionTests`, `UnitCatalogParityTests`, `FactionCatalogIdentityTests`, `HangarSaveFormatTests`. Not run: `Ships`, `Squadrons`, `Economy`, `EnemyAi`, `Ui`, `Navigation`, `Networking`.
