---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 18 Persistence: Saves and Settings — module review

Parent: [[TODOs/Refactoring/Clean_Architecture_Review]]. Analysis only; no source edits, no tests run. Evidence = code read + whole-word grep (2026-12-02); Serena not used.

## Scope

- `Services/Saves` (55 files, 3,050 lines), `Entities/Saves` (8, 685), `Services/Settings` (20, 1,003). Read in full.
- Cross-cutting: every production file touching `File.`, `Directory.`, `persistentDataPath`, `JsonUtility`, `PlayerPrefs`, `StreamWriter`, `FileStream` → **42 files** (Tests/Editor excluded). Table in `Disk writers`.
- Followed outside scope: `GameController`, `GameData`, `BattleStartupSequence`, `SkirmishOrchestrator`, `BattleLossTracker`, `AbandonedPlayerTakeover`, replicated states, `HangarComponent`, save facades, mode registrations, `Tools/BattleAudit/*.py`.

## Inventory

- Full table: [[TODOs/Refactoring/Clean_Architecture_Review/18_Persistence - Inventory]].
- Groups: orchestration + IO 20 types, section adapters 12, save DTOs 22, save UI 8, settings 20.
- 68 production files outside `Services/Saves` name a Saves type. **38 of them name only `BattleClock` (21) or `StructureKind` (17)** — both are gameplay types filed under Saves.

## First-pass leads

| Lead | Verdict | Evidence |
|---|---|---|
| Only repositories know JSON and paths (X1/D5) | **Changed** | Paths: only 3 repositories + `ReconnectSessionStore` for player data, but 11 telemetry writers build `persistentDataPath` paths themselves. Format: `BattleSave.ToJson/FromJson`, `SettingsData.ToJson/FromJson`, `HintProgress` own their JSON; `SettingsService.ImportLegacySettings` reads `PlayerPrefs`; `OnlineMatchService:80` does `new ReconnectSessionStore(Application.persistentDataPath)` |
| Save DTOs built inside components/facades | **Confirmed** | `HangarComponent.Capture:165`, `ShipSaveFacade:40`, `SquadronSaveFacade`, `StructureSaveFacade`; `ResearchSave.CaptureAll` also called by `PlayerEconomyReplicatedState:65`. Decision in `Save data ownership` |
| Saves knows every feature; direction to review (D2) | **Confirmed, both directions** | Saves → Economy, EnemyAi, Map, Abilities, Squadrons, Flow (adapters, allowed). Battle → Saves: 37 Battle files + 1 Core file (list in `Contracts`) |
| `BattleSaveValidator` 538 lines; optional ctor arg in `GameController` | **Confirmed + more** | 537 lines, 11 member groups, 4 migration kinds. Second optional arg: `BattleSaveValidator(IAssetService, MapGenerationSettings mapSettings = null)` → `ValidateMapCounts` returns silently when null (`:162`); only tests pass null (7 calls in `BattleSaveServiceTests`) |
| Setup saves in `Entities/Game` | **Confirmed** | 4 files; target disagrees with plan 04 (see `Proposal`) |
| `StructureKind` is a domain enum in Saves | **Confirmed** | 17 consumers, 16 of them gameplay |
| User todos on `ISettingsService` | **Answered** | `todo answers` |
| `SettingsData`, `SettingsService`, `GraphicsSettingsApplier` use JSON/prefs | **Changed** | `SettingsData` = format beside DTO; `SettingsService` = legacy `PlayerPrefs` import only; `GraphicsSettingsApplier:106–111` uses `JsonUtility.FromJsonOverwrite` to set private URP pipeline fields — not persistence (plan 21) |
| Telemetry = second persistence path | **Confirmed** | 11 writers; 4 write in release builds (`Disk writers`) |

## Save and restore flows

### Triggers

| Trigger | Path | Refusal |
|---|---|---|
| Quicksave F5 | `BattleSaveInput` → `BattleSaveActions.Save(Quicksave)` | `BattleSaveService.GetRefusal`: mode unsaveable, state not Running/Paused, save in flight. **No online check** (possible defect 1) |
| Autosave | `BattleAutosave.Tick`: every 300 s battle time or after a survival wave (`SurvivalAutosave`) → slot `autosave` | offline only (`_session.IsOnline`) |
| Named / overwrite | pause menu → `SaveGameRouteUiController` → `BattleSaveActions.Save(slot)` | pause menu hides button online (`PauseMenuRouteUiController:70`) |
| Quickload F9 | `BattleSaveActions.QuickLoad` → `repository.Load` → `IGameCommand.LoadBattle` | `CanLoad`: no online check |
| Load browser | `LoadGameRouteUiController.LoadSelected` → same | `IsCompatible` |
| Player takeover (online) | `AbandonedPlayerTakeover` → `BattleSaveService.Capture` in memory, filters one player, restores under AI | not written to disk |

### Capture (main thread, one frame)

```
BattleSaveService.Capture(slot)
  header (mode, slot, UtcNow, BattleClock.Elapsed, speed) + BattleSetupSave.From(definition) + camera pose (cinematic return pose wins)
  UnitSaveService.CaptureUnits     each living IEntity with IUnitSaveFacade → UnitSave (+autopower, AbilitySlotSave[], HangarSave)
  UnitSaveService.CaptureStructures each IStructureSaveFacade → StructureSave (+construction, hangar)
  foreach IBattleSaveSource.Capture  (registration order: PlayerSaveRegistry → per-player sources, control groups, sites, zones, victory, losses, survival, super-weapon combat)
SaveAsync: Awaitable.BackgroundThreadAsync → repository.Save (JsonUtility.ToJson + temp file + File.Replace) → MainThreadAsync → IsSaving=false
```

- DTOs are fresh copies (checked: hangar reserves, ids, waypoints use new arrays) → worker-thread serialization does not race live state.

### File structure (`Saves/<GameMode name>/<slot>.json`, JsonUtility, pretty)

```
BattleSave { header{version 5, mode, slotName, savedAtUtcTicks, battleTime, gameSpeed}, setup (BattleSetupSave tagged union),
  camera, units[], structures[], players[] (PlayerSave sections), controlGroups[], captureSites[] (layout order),
  reinforcementZones[] (layout order), observedBases[], playerLosses[], enemyLosses[], superWeaponSalvos[], superWeaponStuns[],
  hasSurvival + survival }
```

### Versioning

- `CURRENT_VERSION = 5`; `IsCompatible` = 5 or 4 (`PRE_HANGAR_REBALANCE_VERSION`). 1–3 are listed as "INCOMPATIBLE", not loadable.
- Only the hangar rebalance bumped the version. Every other migration is **shape-sniffing** without a version: hardpoint counts (5 ships), ability loadouts (14 ship rules + TIE Avenger), 17 retired ability ids in `AbilitySlotSave.Id`, legacy Rebel Quasar, legacy survival mining layout (by site count, in `BattleMapLoader:51–52` and validator `:178`), structure yaw default 0, missing salvo/stun arrays.
- No written bump procedure.

### Load and restore

```
UI / QuickLoad → repository.Load (sync, main thread: exists?, JSON, header+setup present, mode match, IsCompatible)
GameController.LoadBattle: IsCompatible → setup.Rebuild() → MatchRules.Validate → mode match → BattleSaveValidator.Validate (checks, then commits migrations into the save) → GameData.Battle/PendingBattleSave → timeScale 1 → LoadScene(Battle)
SceneService/ProjectScope preload (PendingBattleSave != null) → BattleMapLoader (legacy layout flag from PendingBattleSave) 
BattleStartupSequence.RunAsync: map → shot prewarm → BattleRestoreStep.TryRestore
  PendingBattleSave = null → BattleRestorer.Restore:
     sources.RestoreBeforeUnits (economy, levels, research, queues, zones, victory, losses, survival, control groups cleared; capture-site count check)
     UnitSaveService.Restore: spawn structures → spawn ships/squadrons (saved ids) → construction + structure health + hangars → unit health, autopower, abilities, hangars → site facility ids → orders re-issued (UnitOrderSave.Apply)
     sources.RestoreAfterUnits (adoption into AI/reinforcement limits, site relink, control groups, salvos/stuns, survival attackers)
  → BattleClock.Restore → speed → camera pose
  else (no save): station spawners
```

### Failure handling

| Stage | Behaviour | Fail-fast? |
|---|---|---|
| list | unreadable file → `Debug.LogWarning`, skipped | **hidden from player** (F11) |
| load / validate | exception → status text in browser / pause UI | yes |
| restore | `BattleRestoreStep` sets `PendingLoadError`, rethrows → `SkirmishOrchestrator.RunStartupAsync` logs + `ExitSkirmish` → `MainMenuOrchestrator` opens load browser with the error | yes |
| save | exception → `"Save failed: …"` status; previous file kept (temp + Replace) | yes |

## Save data ownership

C4 check: plain = ids, primitives, enums, Unity value types; no live refs; no behaviour.

| Type | Declared | Capture (creator) | Restore (consumer) | C4 | Owning concept |
|---|---|---|---|---|---|
| `UnitSave` | Saves | `ShipSaveFacade`, `SquadronSaveFacade` (+ `UnitSaveService` adds 3 sections); `HostTickReplicator:204` | `UnitSaveService`, `ReplicaEntitySpawner`, validator, 2 adoption sources | ✓ | Battle/Entities |
| `UnitHealthSave` | Saves | save facades | `RestoreHealth`, `ApplyReplicaHealth`, `NetworkTickService`, `ClientReplicationReceiver` | ✓ | Health |
| `UnitOrderSave` | Saves | `From(UnitOrderModel)` in facades | **`Apply` issues orders via 8 facades** (`:51–87`) | ✗ behaviour | Orders |
| `AbilitySlotSave` | Saves | `From(ShipAbilitySlot)` in `UnitSaveService` | `ShipAbilityService.Restore` | ✗ migration in getter `Id` | Abilities |
| `HangarSave`, `LaunchedSquadronSave` | Saves | `HangarComponent.Capture` | `HangarComponent.Restore`, migration | ✓ | Squadrons/Hangar |
| `StructureSave` | Saves | `StructureSaveFacade` + construction added in `UnitSaveService:58` **and** `HostTickReplicator:212` | `UnitSaveService.Spawn` switch **and** `ReplicaEntitySpawner:63–91` | ✓ (`int type` tagged by kind) | Structures |
| `StructureKind` | Saves | facades | 17 gameplay files | ✓ | Structures |
| `CaptureSiteSave` | Saves | `CaptureSitesSaveSource` **and** `CaptureSitesReplicatedState` (same field list) | `CaptureSite.Restore` (both) | ✓ | Map/Capture |
| `ReinforcementZoneSave` | Saves | zones source **and** replicated state | `ReinforcementZonesSystem.RestoreZones(ReinforcementZoneSave[])` — Battle names Saves | ✓ | Map/Zones |
| `ResearchSave` | Saves | `CaptureAll` from 2 sources + `PlayerEconomyReplicatedState` | **`RestoreAll` completes tiers on the model** | ✗ behaviour | Economy |
| `UnitRequestSave` | Saves | `From(UnitRequest)` 3 sources + 2 replicated states | **`ToRequest`/`RestoreRequest` + legacy Quasar rule** | ✗ behaviour | Economy |
| `SuperWeaponSave` | Saves | 2 sources + `PlayerReserveReplicatedState` | `SuperWeaponModel.Restore` | ✓ | Abilities/SuperWeapons |
| `SuperWeaponSalvoSave` | Saves | `From(salvo)` | **`Restore` resolves `IEntity`, creates `GameObject`** (`:36–49`) | ✗ | SuperWeapons |
| `SuperWeaponStunSave` | Saves | `From(stun)` | **`Restore` resolves `IEntity` + facade** (`:26–30`) | ✗ | SuperWeapons |
| `ControlGroupSave` | Saves | `ControlGroupSaveSource` | same | ✓ | Orders/ControlGroups |
| `SurvivalSave`, `UnitTypeSave` | Saves | `SurvivalSaveSource` | same | ✓ | Flow/Survival |
| `PlayerSave` | Saves | `PlayerSaveRegistry` + 6 player sources | same | ✓ | Persistence (aggregate) |
| `CameraPoseSave` | Saves | `BattleSaveService` | `BattleRestoreStep` | ✓ | Persistence |
| `BattleSave`, `BattleSaveHeader` | Saves | `BattleSaveService` | repository, validator, `GameController`, `BattleMapLoader`, takeover | ✗ format in DTO (`ToJson`) | Persistence |
| `BattleSetupSave` + 3 | Entities/Game | `From(BattleDefinition)`; `OnlineMatchService:566,587` | `Rebuild()`; `OnlineMatchService:837` | ✓ (mapper beside format, plan 04) | Flow/Definition |
| `BattleUnitLoss` | Entities/Game | `BattleLossTracker` | same | ✓ | Flow/Outcome |

- 6 types break C4 by behaviour (agrees with plans 03, 11, 13). No type holds a live reference.
- `BattleRestoreContext` is not save data: an in-battle restore context of 5 concrete MonoBehaviour dictionaries. Fine inside the battle.

### Recommended rule: (a) feature owns its snapshot, Saves owns the file

- **Rule.** Each feature owns its snapshot type (plain `[Serializable]`, no behaviour) and two methods on its own service/facade: `XSave Capture()` and `Restore(XSave)`. `Platform/Saves` owns: `BattleSave` aggregate (one typed field per section), header + version, migrations, validator orchestration, section adapters (`*SaveSource`), repository and file IO.
- **Direction.** Adapters live in `Platform/Saves` and call feature methods (Platform → Battle, allowed). No feature implements `IBattleSaveSource` → Battle never names `Platform/Saves`.
- **Why (a), not (b).** Capture already lives in features for units, structures, hangars; network already reuses 8 save DTOs. Under (b) each new field touches feature getter + feature restore + Saves DTO + Saves mapper + network mapper (5 places). Under (a): feature snapshot + feature `Capture/Restore` (1 folder), + validator only when the field needs a pre-load check.
- **One snapshot for save and network: yes, with limits.** Share the type and `Capture()`; keep separate restore entry points where semantics differ (A4): `RestoreHealth` vs `ApplyReplicaHealth`; client site `FollowHost`/`ReplayHostChange` events; `PlayerEconomyReplicatedState` adds `Reservations` the save omits. Removes 4 copied capture blocks (sites, zones, structure construction, structure restore switch) and the 3rd facility relink in `AbandonedPlayerTakeover:146–161`.
- **Cost.** 17 DTO files move namespace (JSON-safe: no type names in saves); ~45 files change a `using` (68 referencing files minus composition and the moved DTOs' own users); behaviour moves: `UnitOrderSave.Apply` (2 callers), salvo/stun `Restore` (1), `ResearchSave.RestoreAll/CaptureAll` (3), `UnitRequestSave.ToRequest/RestoreRequest` (5 callers; `UnitRequestKey.ToRequest` exists), `AbilitySlotSave.Id` map → migrator; new `Capture/Restore` on `CaptureSitesSystem`, `ReinforcementZonesSystem`, `StructureSaveFacade` (construction included), `BattleLossTracker`.
- **New section** still costs: feature snapshot + adapter + 1 `BattleSave` field + 1 registration. Keep typed fields: `JsonUtility` cannot store a polymorphic section map without double-encoding.

### Common Closure today: what changes when a feature adds state

| Commit | Change | Production files touched (persistence part) |
|---|---|---|
| `603903d33` platform heading in saves | 1 float | `StructureSave`, `StructureSaveFacade`, `UnitSaveService`, `ReplicaEntitySpawner`, `PlayerFactoryLookup`, `DefendPlatformFactory` (6 files, 4 folders) |
| `71e73fb92` control groups | new section | `ControlGroupSave`, `ControlGroupSaveSource`, `BattleSave`, `BattleSaveValidator`, `SkirmishScope` |
| `7a4a63fac` grouped losses | new section | `BattleSave`, `BattleSaveValidator`, `BattleLossTracker`, `IStructureSaveFacade`, `StructureSaveFacade`, `SkirmishScope` |
| `4cea2d2ea` salvo research tier | 1 int | `SuperWeaponSalvoSave`, `SuperWeaponSalvo`, `SuperWeaponFireService` |
| `ccd55ef4d`, `23860106c`, `ca086d4b3`, `d3babaf2c`, `fa7d138ad` | ship/squadron/map **design data** change | `BattleSaveValidator` only (+ tests) |

- 7 of the last 20 commits under `Services/Saves` touched only `BattleSaveValidator` for design-data migrations. Actor: ship/map designer, not persistence.

## BattleSaveValidator (537 lines)

| Group | Lines | Duplicates a rule owned by | Target |
|---|---|---|---|
| Orchestration, catalogs, rosters, id sets, migration commit | 58–124 | — | `BattleSaveValidator` (keep) |
| Control groups (public static, used by `ControlGroupSaveTests`) | 126–136 | `ControlGroupModel.SLOT_COUNT` | keep |
| Losses | 138–158 | `BattleUnitLoss` kinds | `BattleUnitLoss.IsValid()` (Flow) |
| Map counts | 160–189 | **Map generation**: archetype branch `MapLayoutGenerator:61`, site formula, survival legacy count (`BattleMapLoader:51–52`) | Map `MapLayoutRules.ExpectedZoneCount/ExpectedSiteCount` (plan 14) |
| Survival | 191–208 | `IsFielded` = factory rule | keep |
| Sites + zones ownership | 210–230 | — | keep |
| Structures | 232–278 | prefab hardpoint count (`HealthModel.Restore` throws on mismatch), roster eligibility | keep (pre-scene check) |
| Units + 3 inline migrations | 280–347 | `UnitRequestSave.CanRestoreShip` legacy rule; ability slot match repeated in `UnitSaveService.RestoreAbilities:144–160` | checks keep; migrations → migrator |
| Ability migrations (14 ship rules) | 357–413 | ship designer history | `BattleSaveMigrator` |
| Hardpoint/ability/hangar checks | 415–459 | `HangarComponent.Restore:181` | keep |
| Players + requests | 461–519 | **Economy request resolution** (`UnitRequestKey.ToRequest` per kind) | Economy `UnitRequestKey.CanResolve(roster, levels)` |
| Combat + victory | 521–535 | — | keep |

- Also inside Saves: capture-site count checked 3× (`CaptureSitesSaveSource:29`, `:38`, validator `:187`).
- Split (actor): **`BattleSaveMigrator`** (actor: designers changing units/maps) — hardpoint padding table, ability loadouts, retired ability ids, TIE Avenger, Quasar roster, `HangarStockMigration`, survival legacy layout flag (sets a `BattleDefinition`/map spec flag instead of `BattleMapLoader` reading the save). Runs before validation, returns the migrated save. **`BattleSaveValidator`** (actor: persistence) keeps checks only and stops mutating its input. Expected ~250 + ~220 lines.

## Persistence format safety

| Hazard | Where | Effect if changed |
|---|---|---|
| Enum as int, **implicit values** | `UnitOrderType` (`UnitOrderSave.type`), `ShipAbilityState` (`AbilitySlotSave.state`), `SurvivalPhase` (`SurvivalSave.phase`), `GraphicsUpscaler` (settings), `ReconnectTransport` (binary record) | insert/reorder silently changes meaning |
| Enum as int, explicit values | `GameMode`, `GameSpeed`, `ShipType` (81), `SquadronType` (41), `FactionType`, `MiningFacilityType`, `DefendPlatformType`, `ShipAbilityId`, `SuperWeaponType/State`, `ResearchType`, `UnitRequestKind`, `CaptureSiteState`, `SiteFacilityType`, `BattleLossKind`, `MapSize`, `PlanetType`, `EnemyAiDifficulty`, `BattleVictoryCondition`, `PlayerController`, `StructureKind`, `ControlGroupModifier` | safe to move; never renumber |
| Enum **name** as string | `GameMode.ToString()` = save folder (`JsonBattleSaveRepository:88`); `DisplayWindowMode` (documented); `qualityPreset` = quality level name | rename member → saves "disappear" / setting reset |
| Other strings | slot names; input action paths inside `bindingOverridesJson` (`Battle/QuickSave`…); hint ids in `hint_progress.json`; `attackMoveGroupId` | rename action/map → user bindings dropped |
| `[Serializable]` field names | every save/settings DTO incl. `CombatStatModifier` (6 private fields, Combat type persisted via `SuperWeaponStunSave`) | JsonUtility drops unknown names silently → data loss |
| Order/index contracts | sites/zones by layout index; ability slots by order; hardpoints by prefab `ShipUnits` order; hangar bays by order | prefab/data reorder breaks old saves or validation |
| Type names | none: no `[SerializeReference]`, `$type`, assembly names in saves (grep) | class/namespace moves safe |
| Asset addresses from enum names | validator `shipType + "ShipView"`, `squadronType + "SquadronData"`, `StationFaction + "SpaceStationView"` | not persisted; enum rename breaks lookup, not files |

**Safety rule (aligned with plan 17's 6 points; adds 4):**
1. Moving/renaming `[Serializable]` save and settings *types* is safe.
2. Never rename a serialized *field*; if unavoidable, add a migration that reads the old name (whether JsonUtility honours `[FormerlySerializedAs]` is not verified).
3. Persisted enums: append only. Before any enum move, pin explicit values on `UnitOrderType`, `ShipAbilityState`, `SurvivalPhase`, `GraphicsUpscaler`, `ReconnectTransport`.
4. Never rename `GameMode` members, `DisplayWindowMode` members, input action/map names, hint ids, quality level names without a migration.
5. Bump `BattleSaveHeader.CURRENT_VERSION` when a migration cannot be detected from shape; widen `IsCompatible`; key the migration on version in `BattleSaveMigrator`; add one saved-JSON fixture per version to `BattleSaveRepositoryTests`.
6. Telemetry CSV column order and file suffixes are a tool contract (`Tools/BattleAudit`, below).

## Repositories (D5/X1)

| Repository | Path / format | Thread | Atomic write | Corrupt file |
|---|---|---|---|---|
| `JsonBattleSaveRepository` | `Saves/<GameMode>/<slot>.json` (+`.tmp`) | save: worker; load/list/delete: **main, sync**; `List` parses every whole file to read a header | temp + `File.Replace`, no backup | load: `InvalidDataException` (fail fast ✓); list: skipped + warning (✗ hidden) |
| `JsonSettingsRepository` | `settings.json` (+`.bak`, `.tmp`, `.corrupt`) | main, sync | temp + Replace with backup | copy to `.corrupt`, load backup, else `Unreadable` → service runs defaults, keeps file (explicit status ✓) |
| `JsonHintProgressRepository` | `hint_progress.json` (+`.tmp`) | main, sync | temp + Replace | unreadable → fresh progress + warning (✗ silent default; next save overwrites the old file) |
| `ReconnectSessionStore` | `reconnect-session.dat`, binary v1 | main, sync | temp + flush(true) + Replace | invalid → cleared + user message ✓ |

- Format knowledge outside repositories: `BattleSave.ToJson/FromJson`, `SettingsData.ToJson/FromJson` + `Clone` via JSON, `HintProgress.ToJson/FromJson`, `SettingsService` `PlayerPrefs` import. Move all into the repository classes (X1); `SettingsData.Clone` keeps a private copy method.

## Disk writers

Build column from `#if`/`[Conditional]` read: **R** = also release, **D** = Editor + development only.

| File | Writes / reads | Path (`persistentDataPath/…` unless noted) | Format | Builds | Proposed owner |
|---|---|---|---|---|---|
| `Services/Saves/JsonBattleSaveRepository` | battle saves | `Saves/<Mode>/<slot>.json` | JSON | R | `Platform/Saves` |
| `Services/Settings/JsonSettingsRepository` | settings | `settings.json` | JSON | R | `Platform/Settings` |
| `Services/Settings/SettingsService` | reads 2 legacy `PlayerPrefs` keys | registry/prefs | prefs | R | → repository |
| `Services/Tutorial/JsonHintProgressRepository` | hint progress | `hint_progress.json` | JSON | R | `Platform/Saves` (interface stays in Tutorial) |
| `Services/Networking/Online/ReconnectSessionStore` | reconnect record (credential in plain text) | `reconnect-session.dat` | binary | R | `Platform/Networking` (plan 17) |
| `Services/Versioning/BuildInfo` | reads build stamp | `StreamingAssets/build-info.json` | JSON | R (player) | `Platform/Diagnostics` (plan 01) |
| `Services/Enemy/EnemyAiTelemetry` | AI decisions/events, append every 10 s, prunes to 20 files | `BattleTelemetry/<scene>_<time>_ai.csv` | CSV | **R** (compact) | `Platform/Diagnostics/Telemetry` |
| `Services/ShipAbilities/AutoPowerTelemetry` | auto-power outcomes, append every 10 s, **no prune, no IO catch** | `…_autopower.csv` | CSV | **R** ("Every build") | same; gate (plan 11 Q3) |
| `Services/ShipNavigation/ShipTangentFailureSnapshot` | route failure geometry, ring of 4 | `ShipNavigationFailures/tangent-failure-<n>.json` | JSON | **R** | same |
| `Services/Networking/Diagnostics/NetworkStatsFiles` (+ `NetworkStatsCollector` path) | net/pools/links/speed 1 row/s, **no prune**; one `catch (IOException) { }` (`:178`) | `BattleTelemetry/<scene>_<time>_<role>_{net,pools,links,speed}.csv` | CSV | **R** (every online battle) | `Platform/Networking/Diagnostics` (plan 17) via shared writer |
| `Components/Weapon/BattleTelemetry` | shooters/impacts, dreadnought hits | `BattleTelemetry/<scene>_<time>.csv`, `…_dreadnought_hits.csv` | CSV | D | `Platform/Diagnostics/Telemetry` |
| `Entities/Map/BattleMapTelemetry` | layout | `…_map.csv` | CSV | D | same (plan 14 F12) |
| `Services/Enemy/ShipOrderTelemetry` | AI order rows | `…_ai_orders.csv` | CSV | D | same |
| `Services/Squadron/SquadronTelemetry` | squadron rows | `…_squadrons.csv` | CSV | D | same |
| `Services/Analytics/BattleFpsHistory` | fps history | capture dir `fps_history_{editor,player}.csv` | CSV | D | `Platform/Diagnostics/Performance` (plan 01) |
| `Services/Timing/BattlePerformanceCapture`, `…CaptureReport`, `BattleHitchCapture`, `BattleSystemAttribution`, `BattleBuiltinRecorders` | frame capture, hitches, attribution, marker dump | `BattleCaptures/…`, `BattleCaptures/Hitches/hitch_*.{csv,txt,raw}`, `<project>/Logs/BattleAudit/profiler-markers.txt` (Editor) | CSV/TXT | D | same (plan 01) |
| `Services/VContainer/Scopes/ProjectScope` | passes `persistentDataPath` to 3 repositories | — | — | R | composition ✓ |

JSON without disk (format users, not writers): `BattleSave`, `SettingsData`, `HintProgress`, `OnlineMatchService` (setup + lobby JSON), `OnlineSkirmishLobbyUiController`, `OnlineSurvivalLobbyUiController` (lobby snapshot JSON in Ui → plan 17/20), 8 replicated states, `HostTickReplicator`, `NetworkTickService`, `ClientReplicationReceiver`, `ReplicaEntitySpawner`, `BattleRecordSnapshot` (wire, plan 17), `GraphicsSettingsApplier` (URP private fields), `MapSizeSettings`, `EmptyLayoutGenerator` (build `Vector2Range` through JSON).

### One telemetry sink (`Platform/Diagnostics/Telemetry`)

```csharp
public interface ITelemetryCsv            // 2 impls: FileTelemetryCsv, NullTelemetryCsv (C6 ok)
{
    void Append(string row);              // caller formats the row; column order stays with the writer
}
public static class TelemetryFiles        // static: called from deep gameplay code, like Debug.Log
{
    public static ITelemetryCsv Open(string suffix, string header, TelemetryPolicy policy);
}
```

- `TelemetryFiles` alone owns: folder `BattleTelemetry`, `<scene>_<time>_<suffix>.csv` naming, scene-load/quit/play-mode flush hooks, 10 s flush, header-once, IO error latch (stop + one warning), prune count, release policy (`Null` in release unless the policy says `Release`).
- Removes 6 copies of path + flush + scene-hook code (`BattleTelemetry`, `EnemyAiTelemetry`, `ShipOrderTelemetry`, `SquadronTelemetry`, `AutoPowerTelemetry`, `BattleMapTelemetry`); `NetworkStatsFiles` keeps its `StreamWriter`s but takes path + prune from `TelemetryFiles`.
- Battle → `Platform/Diagnostics` static calls stay as a dependency-test exception (same class as logging). Plan 14's observer for map telemetry is compatible.

### External consumers (`Tools/BattleAudit`, read, not run)

| Script | File | Reads |
|---|---|---|
| `group_splits.py` | `*_ai_orders.csv` (`ShipOrderTelemetry`) | **positional** columns 2 kind, 3 player, 4 entity, 10 x, 11 z, 26 reason, 29 shipType; `plan` rows; reason tokens `dest=(x,z)`, `detour=(x,z)`, `group=<id>` |
| `battle_audit.py combat-facing` | `*_ai_orders.csv` | by name: `kind`, `order`, `shipType`, `attackTargetInReach`, `facingDot`, `cloaked`, `ionDisabled` |
| `squadron_summary.py` | `<folder>/editor_telemetry/Loading_*_squadrons.csv` | `kind` (launch/destroyed/sample), `player`, `entityId`, `time`, `unit`, `order` |
| `battle_history.py` | capture `*.csv` + `_summary.txt`; `fps_history_*.csv` | `frame_duration_ms`; `run_id`, `end_running_s`, `started_utc` |
| `battle_attribution.py`, `battle_audit.py csv/hitches` | `BattleCaptures/Hitches/hitch_*.csv`, `fps_history_*.csv`, `*summary.json` | `frame_duration_ms`, `frame`, `is_hitch`, `gc_allocated_bytes`, `worst_observed_utc`, marker columns |

- No tool reads `_ai.csv`, `_autopower.csv`, `_map.csv`, `_net*.csv`, `_dreadnought_hits.csv`, the main shooter CSV (suffix grep of `*.py`).
- `_ai_orders.csv` column order must not change (positional reader).

## Settings

- `ISettingsService` (14 consumers): `Saved`/`Draft` (`SettingsData`), dirty flag, async apply/preview/revert/discard (display needs frames), 3 immediate setters (consent, hints, lobby occupant).
- `SettingsService`: load → missing: import 2 legacy `PlayerPrefs` keys + save; unreadable: defaults, file kept → apply all appliers (display awaited) → draft = clone.
- Appliers (`ISettingsApplier.Apply(SettingsData)`, 5 impls) live with their systems ✓. `SettingsService` special-cases `applier is IDisplayOptions` in 4 methods (S3, checklist 10).
- `SettingsModel` (menu, 151 lines) mirrors the draft for the settings screen; editors (`SettingsDraftEditor`, `SettingsDisplayEditor`, `KeyBindingEditor`) write `Draft` sections through clamping setters.

### Who reads `Saved` / `Draft` (production)

| Reader | Member | Needs |
|---|---|---|
| `MainMenuUiController:62` | `Saved.Privacy.HasAnsweredConsent` | 1 bool |
| `SkirmishRouteUiController:128`, `OnlineSkirmishLobbyUiController:197` | `Saved.Lobby.GetOccupantChoice` | 1 query |
| `PerformanceOverlayUiController:30` | `Saved.Gameplay.ShowFps` | 1 bool |
| `ShipUiController:380,392`, `PlayerAutoPowerService:51` | `Saved.Gameplay.AutoPowerAbilities` | 1 bool |
| `ControlGroupInput:29` | `Saved.Input.ControlGroupModifier` | 1 enum |
| `SettingsHintVisibility:15` | `Saved.Gameplay.ShowHints` | 1 bool |
| `SettingsDraftEditor`, `SettingsDisplayEditor`, `KeyBindingEditor`, `SettingsRouteUiController:68` | `Draft.*` | edit buffer of the settings screen |

## Contracts

| Contract | Owner today | Users | Verdict |
|---|---|---|---|
| `IBattleSaveSource` | Saves | 11 adapters + `BattleLossTracker` | K; only adapters in `Platform/Saves` implement it |
| `IPlayerSaveSource` | Saves | 6 | K |
| `IBattleSaveRepository` | Saves | 2 UI controllers, `BattleSaveService`, `BattleSaveActions` | K |
| `IUnitSaveFacade`, `IStructureSaveFacade`, `IHangarSaveFacade` | BaseEntity / Hangar | Saves, Networking, `BattleLossTracker` | K (plan 03); return feature-owned snapshots |
| `IGameCommand.LoadBattle(BattleSave)` | Core (`BaseSystem`) | 3 callers | → `BattleSaveLoader.Load(save)` in `Platform/Saves`; `IGameFlow` loses `LoadBattle` (F5) |
| `GameData.PendingBattleSave` / `PendingLoadError` | Game | restore step, map loader, analytics, scene preload, menu | → Saves-owned `PendingBattleLoad` + Flow-owned `IBattleRestore { bool HasPendingSave; bool TryRestore(); }` |
| `ISettingsService` | Settings | 14 | K; narrow (todo answers) |
| `ICameraPreferences` | Settings | 2 | K |
| `ISettingsApplier` | Settings | 5 impls | K; make display async uniform (F12) |
| `ISettingsRepository` | Settings | service | K |
| `IHintProgressRepository` | Tutorial | 3 | K (feature-owned gateway ✓ D2) |

### Measurable target: Battle files naming `Services.Saves` types today

| Group | Files | Removed by |
|---|---|---|
| `StructureKind` | `SiegeDamage`, `IStructureKindFacade`, `StructureKindFacade`, `DefendPlatformInstaller`, `MiningFacilityInstaller`, `SpaceStationInstaller`, `ShipThreatSense`, `CombatMatchup`, `EnemyTaskForceSelectionModel`, `ForceComposition`, `EnemyAttackTaskForce`, `EnemyStrategicContextBuilder`, `EnemyZoneObjectiveCollector` (13) | move enum (plans 03, 10) |
| `BattleClock` | 9 `Services/Enemy`, 3 `Services/TacticalMarkers`, `BattleVictoryService`, `EnemyAiTelemetry` (14) | move to `Battle/Flow` |
| Save DTOs | `HangarComponent`, `IHangarSaveFacade`, `IStructureSaveFacade`, `StructureSaveFacade`, `IUnitSaveFacade`, `ShipSaveFacade`, `SquadronSaveFacade`, `ReinforcementZonesSystem` (8) | rule (a) |
| Save flow | `BattleLossTracker`, `BattleStartupSequence`, `GameController`, `GameData` (+ indirect `BattleMapLoader`) (4) | `BattleLossSaveSource`, `IBattleRestore`, `BattleSaveLoader` |
| Core | `BaseSystem/IGameCommand` (1) | F5 |

- Today: **37 Battle files + 1 Core file**. Target: 0. Overlap: `BattleLossTracker` counted once.

## Findings

| # | Rule | File | Evidence | Fix |
|---|---|---|---|---|
| F1 | D1, P4 | `Services/Saves/StructureKind.cs`, `BattleClock.cs` | 38 of 68 outside references are these two gameplay types | move (Proposal) |
| F2 | C4, S1 | `UnitOrderSave:51–87`, `SuperWeaponSalvoSave:36–49`, `SuperWeaponStunSave:26–30`, `ResearchSave:21–31`, `UnitRequestSave:35–55`, `AbilitySlotSave:16–21` | DTOs with behaviour / live resolution / migration | behaviour → feature restore code; migration → `BattleSaveMigrator` |
| F3 | D2 | `BattleLossTracker.cs:92–107` | Flow service implements `IBattleSaveSource`, reads `IStructureSaveFacade` for gameplay (plan 10 F20) | `BattleLossSaveSource` adapter in Saves; tracker exposes `Capture/Restore` |
| F4 | S1, C8, fail-fast | `BattleSaveValidator.cs` | 4 actors (persistence, ship designer, map designer, economy); mutates its input; `mapSettings = null` skips map checks | split migrator/validator; required ctor args |
| F5 | D1 (Core → Platform) | `BaseSystem/IGameCommand.cs`, `GameController.cs:30–44` (`:15`, `:38` optional validator) | load path lives in Game Flow and names `BattleSave`, validator; `saveValidator = null` (plan 04 F4) | `BattleSaveLoader` in `Platform/Saves` |
| F6 | static mutable state, doc mismatch | `BattleClock.CurrentElapsed` | doc says "for log lines"; 29 reads in 5 AI files (`EnemyProductionStrategy` 18, `EnemySiteConstructionController` 4, `EnemyStrategicContextBuilder` 4, `EnemyStructurePlacementService` 2, `EnemyZoneObjectiveCollector` 1); most drive timers, a few are log text | inject `BattleClock`; delete static |
| F7 | A3 duplicated rule | `UnitSaveService:58,106–127` ↔ `HostTickReplicator:212`, `ReplicaEntitySpawner:63–91`; `CaptureSitesSaveSource:22,33–60` ↔ `CaptureSitesReplicatedState:27–48` ↔ `AbandonedPlayerTakeover:146–161`; zones source ↔ zones state | capture/restore copied per consumer | feature `Capture/Restore` (rule a); `StructureSaveFacade.Capture` includes construction (plan 10) |
| F8 | X1/D5 | `BattleSave.cs:68–71`, `SettingsData.cs:35–46`, `HintProgress.cs:25–31`, `SettingsService.cs:50,259` | format/storage outside repositories | into repositories |
| F9 | S3, stringly typed | `SaveGameRouteUiController.OnSaveStatus:175–185` | `StartsWith("Saving ")`, `StartsWith("Saved ")` decide UI flow | `BattleSaveActions` raises `SaveFinished(bool succeeded, string message)` |
| F10 | MVP, fail-fast | `SaveBrowserUi`, `LoadGameRouteUiController.cs:26` | view has 3 events **and** 2 presenter ports; `GameData gameData = null` (test convenience); save route formats labels itself, load route lets the view format | one channel: add `SelectMode`, `LoadSelected`, `DeleteSelected` to `ISaveBrowserPresenter`; required `GameData`/session dep |
| F11 | AGENTS no silent fallback | `JsonBattleSaveRepository.List:72–75`, `JsonHintProgressRepository.Read:57–61` | unreadable save hidden from player; unreadable hint file → fresh progress, overwritten on next save | list unreadable entries as "Unreadable" rows (deletable); hint file: copy to `.corrupt` like settings |
| F12 | S3 (checklist 10) | `SettingsService.cs:125,149,185,252` | `applier is IDisplayOptions` special case | `ISettingsApplier.ApplyAsync(SettingsData)` for all; inject `IDisplayOptions` for preview/capture |
| F13 | dead base types (decided) | `ISettingsService : IService`, `SettingsService : Service` | decided deletions | drop |
| F14 | D5, main-thread IO | `LoadGameRouteUiController.SelectMode`, `SaveGameRouteUiController.RefreshSaves/ConfirmName` | `List` parses every save fully, sync, twice on "save as new" | header read stays sync for now (Open question 4); `ConfirmName` uses cached `_headers` |
| F15 | X1 | 11 telemetry writers | own paths, flush, scene hooks; 4 in release | `TelemetryFiles` sink |
| F16 | X1 (Ui knows wire format) | `OnlineSkirmishLobbyUiController:251,275`, `OnlineSurvivalLobbyUiController:188,203` | `JsonUtility` on lobby snapshots in UI | plan 17/20 |

### SRP + Common Closure on real groups (C8)

| Group | Recent changes (actor) | One change stays in group? | Verdict |
|---|---|---|---|
| Save pipeline (`BattleSaveService`, `UnitSaveService`, restorer, sources, `BattleSave`) | heading yaw, control groups, losses, salvo tier (feature teams) | **No**: feature + Saves + Networking | rule (a) |
| `BattleSaveValidator` | loadouts ×3, hardpoints, squadron ids, satellite pads, control groups, losses | **No**: 4 actors | split (F4) |
| Settings (service + data + repository + appliers) | control-group modifier (`71e73fb92`), upscaler | yes: section + applier + editor change together (A3) | keep |
| Save UI (browser + 2 controllers) | save browser UX | yes, one actor | keep; F9, F10 |
| Telemetry writers | per-feature diagnostics | content yes; IO boilerplate copied 6× | shared sink (F15) |

## Proposal

### Target folders

| Folder | Namespace | Types |
|---|---|---|
| `Platform/Saves` | `EmpireAtWar.Platform.Saves` | `BattleSave`, `BattleSaveHeader`, `BattleSaveSlot`, `BattleSaveSlotKind`, `CameraPoseSave`, `PlayerSave`, `BattleSaveService`, `BattleSaveActions`, `BattleAutosave`, `AutosaveSchedule`, `SurvivalAutosave`, `BattleSaveInput`, `BattleRestorer`, `BattleRestoreStep` (implements `IBattleRestore`), `BattleRestoreContext`, `UnitSaveService`, `PlayerSaveRegistry`, `PlayerSaveSource`, `IBattleSaveSource`, `IPlayerSaveSource`, `IBattleSaveRepository`, `JsonBattleSaveRepository`, `JsonHintProgressRepository`, `BattleSaveValidator`, new `BattleSaveLoader`, new `PendingBattleLoad`, all `*SaveSource` adapters + new `BattleLossSaveSource` |
| `Platform/Saves/Migrations` | same | new `BattleSaveMigrator`, `HangarStockMigration`, ability/hardpoint/Quasar/survival-layout migrations |
| `Platform/Settings` | `EmpireAtWar.Platform.Settings` | all 20 settings files, new `IGameplayPreferences` |
| `Platform/Diagnostics/Telemetry` | `EmpireAtWar.Platform.Diagnostics` | `TelemetryFiles`, `ITelemetryCsv`, 2 impls, the 6 static writers, `ShipTangentFailureSnapshot` writer part |
| `Ui/Menu/Saves` | `EmpireAtWar.Ui.Menu` | 8 `Entities/Saves` files |
| `Battle/Flow` | `EmpireAtWar.Battle.Flow` | `BattleClock`, `IBattleRestore`, `SurvivalSave`, `BattleSetupSave` + 3 (see disagreement) |
| `Battle/Entities/Shared` | — | `UnitSave`, `UnitTypeSave` |
| `Battle/Entities/Structures` | — | `StructureKind`, `StructureSave` |
| `Battle/Health` | — | `UnitHealthSave` |
| `Battle/Orders` | — | `UnitOrderSave` + `UnitOrderRestore` (from `Apply`), `ControlGroupSave` |
| `Battle/Abilities` | — | `AbilitySlotSave`, `SuperWeaponSave`, `SuperWeaponSalvoSave`, `SuperWeaponStunSave` |
| `Battle/Squadrons/Hangar` | — | `HangarSave`, `LaunchedSquadronSave` |
| `Battle/Economy` | — | `ResearchSave`, `UnitRequestSave` |
| `Battle/Map` | — | `CaptureSiteSave`, `ReinforcementZoneSave` |

- Class names: keep the `*Save` suffix (one name per snapshot; renaming costs churn and buys nothing; JSON-safe either way).

### Renames

| Old | New | Why |
|---|---|---|
| `Services.Saves.StructureKind` | `Battle.Entities.Structures.StructureKind` | gameplay enum |
| `GameController.LoadBattle` | `BattleSaveLoader.Load` | load is a persistence use case |
| `ICaptureSiteSaveState.SitePresenters` | `Sites` | plan 14 |
| `SettingsService.ImportLegacySettings` | `JsonSettingsRepository` (on `Missing`) | storage in gateway |

### Interfaces

- Add `IBattleRestore` (Flow-owned, 1 impl, feature boundary ✓). Add `IGameplayPreferences` (Settings boundary ✓). Add `ITelemetryCsv` (2 impls).
- Remove `IGameCommand.LoadBattle` (→ `BattleSaveLoader`). Remove `ISettingsService.Saved`.
- Keep all others (Contracts).

### Dead code

- None found with 0 callers in scope (whole-word grep). `BattleSaveValidator.ValidateControlGroups` is public only for `ControlGroupSaveTests`.

### Order

1. Safety first: pin 5 implicit persisted enums; online refusal (possible defect 1); `AutoPowerTelemetry` gate + IO catch.
2. Pure moves: `StructureKind`, `BattleClock` (+ static removal), Settings/Saves/UI folders.
3. Rule (a) per feature, one at a time with its network state (plans 17, 10, 14 agree).
4. Validator split; `BattleSaveLoader`; `IBattleRestore`.
5. Telemetry sink.

### Tests affected (not run)

- `GameFlow`: `BattleSaveRepositoryTests`, `BattleSaveServiceTests`, `PlayerSaveTests`, `UnitSaveTests`, `ControlGroupSaveTests`, `AutosaveScheduleTests`, `GameControllerTests`, `SkirmishOrchestratorTests`, `BattleVictoryModelTests`, `BattleVictoryServiceTests`.
- `Ui`: `MainMenuUiControllerLifecycleTests`, `SettingsDataTests`, `SettingsDraftEditorTests`, `SettingsServiceTests`, `JsonSettingsRepositoryTests`, `LobbySettingsDataTests`, `FakeSettingsService`.
- Others naming Saves/Settings types: `ShieldAbilityMigrationTests`, `ShipAbilityServiceTests`, `SuperWeaponTests`, `InputLockServiceTests`, `ModalRouteInputTests`, `SelectionInputTests`, `TacticalMarkerRegistryTests`, `UnitOrderServiceTests`, `BattleSimulationTests`, `CaptureSiteTests`, `ReinforcementZonesSystemTests`, `OverkillTargetingTests`, `RealEntityCompositionTests`, `EconomyTuningTests`, 4 EnemyAi fixtures, `AudioSettingsApplierTests`, `ControlGroupInputTests`, `PointerOverUiTests`.
- Telemetry/IO: `ShipTangentFailureSnapshotTests`, `ShipTangentCapturedGeometryTests`, `NetworkDiagnosticsTests`, `ReconnectSessionStoreTests`, `OnlineMatchRecoveryTests`, `ServerBrowserRecoveryTests`, `OnlineBattleLifetimeTests`.
- Categories: `GameFlow`, `Ui`, `Abilities`, `Networking`, `EnemyAi`, `Capture`, `Combat`, `Composition`, `BattleInput`, `Navigation`, `Economy`, `Audio`.

## Risks

- Field renames during DTO moves → silent data loss (safety rule 2). Tests assert JSON round trips; they do not cover old files except the v4 hangar fixture.
- Moving `UnitOrderSave.Apply` changes nothing on the wire but order restore runs in 2 paths (load, takeover).
- `BattleClock` static removal touches 9 AI files that plan 16 splits at the same time → schedule together.
- `_ai_orders.csv` positional reader breaks on any column insert.
- Shared save/network snapshot: a field added for network grows save files (acceptable) and a save-only field crosses the wire (bandwidth: per-tick health is already JSON).

## Open questions

1. Rule (a) (feature owns snapshot, Saves owns file) — accept? It moves 17 DTOs out of `Platform/Saves`.
2. `BattleSetupSave` + 3: `Battle/Flow/Definition` (this plan, rule a) or `Platform/Saves` (plan 04)?
3. Release telemetry: keep `EnemyAiTelemetry` compact + `NetworkStats` CSVs + tangent snapshots in player builds (bug reports), gate `AutoPowerTelemetry` to dev? Add prune to `NetworkStats` and auto-power?
4. Save list cost: accept sync full-file parse per mode open, or write a small header sidecar / read header only? Needs a measurement with real save sizes (not done).
5. Online saves: refuse quicksave/quickload online (possible defect 1), or is online save planned soon?
6. Version policy: bump `CURRENT_VERSION` for every data migration from now on (safety rule 5), or keep shape-sniffing?

## todo answers

- `Services/Settings/ISettingsService.cs:8` — "check if saving operation run async".
  - **No.** `JsonSettingsRepository.Save` runs synchronously on the main thread from `Commit`, `KeepDisplay`, `AnswerUsageDataConsent`, `SetShowHints`, `SetLobbyOccupant`, `Initialize`. `ApplyAsync` is async only because the display applier needs frames.
  - File is a few KB (largest part: `bindingOverridesJson`); temp write + `File.Replace` with backup. A main-thread stall of this size is not measurable in a menu (not profiled).
  - Smallest change: none. Keep sync: the save must finish before `Saved` is promoted ("Save before promoting"). Async would add an in-flight state for no gain. Rename nothing; delete the todo.
- `ISettingsService.cs:17` — `SettingsData Saved { get; } // todo: don't share data - share behaviour`.
  - **Agree.** 9 readers each need one value (table in `Settings`). Smallest change: delete `Saved`; add `IGameplayPreferences { bool AutoPowerAbilities; bool ShowHints; bool ShowFps; ControlGroupModifier ControlGroupModifier; }` implemented by `SettingsService` (same pattern as `ICameraPreferences`); add `bool HasAnsweredUsageConsent` and `int GetLobbyOccupant(int slotIndex, bool online)` to `ISettingsService` (menu-only callers). Battle/HUD code then depends on a 4-member read interface instead of the whole settings document.
- `ISettingsService.cs:18` — `SettingsData Draft { get; } // todo: …`.
  - **Keep `Draft`, narrow who sees it.** The draft is the settings screen's edit buffer; its sections already carry behaviour (clamping setters, `Sanitize`, `Matches`). Only the settings screen (one actor: `SettingsDraftEditor`, `SettingsDisplayEditor`, `KeyBindingEditor`, `SettingsRouteUiController`) reads it. Replacing it with ~25 setter methods on the service adds code without removing coupling. Optional later: split `ISettingsDraft` (draft + apply/revert/discard) from `ISettingsService` so non-menu code cannot see it.
- `Services/Analytics/BattleFpsHistory.cs:74,98`, `DisabledAnalyticsService.cs:5` — answered by plan 01 (`static` helpers correct; Null Object correct). Agree.

## Possible defects

Code read only; nothing reproduced or run.

1. **Online quicksave/quickload not refused.** `SkirmishMode:22` and `SurvivalMode:33` register `BattleSaveInput` for online battles; `BattleSaveService.GetRefusal` (`:83–89`) and `CanLoad` (`:28`) have no online check; `OnlineHostGameCommand.LoadBattle:25` forwards to the offline `GameController`. F5 writes a save of the networked battle (client: replica state); F9 loads an offline battle out of an online session. Only the pause menu hides saving online (`PauseMenuRouteUiController:70`). Not verified whether the input lock or action map blocks F5/F9 online.
2. **`AutoPowerTelemetry` in release:** no IO error handling in `Flush` (`:118–125`) → an `IOException` (disk full, file locked) propagates into the auto-power caller; no file pruning → one CSV per battle forever in `BattleTelemetry/`.
3. **Header slot name vs file name.** `Load`/`Delete` build the path from `header.slotName`, not the listed file. A copied/renamed save file shows the original's name; deleting the copy's row deletes the original file. Needs a manual file copy to trigger.
4. **One bad header hides all saves of a mode.** A header `slotName` that fails `BattleSaveSlot.Named` (path chars, trailing dot) throws `ArgumentException` while the view builds rows (`SaveBrowserUi.SetLoadSaves` → `save.Slot`) → `SelectMode` catch replaces the list with "Cannot read saves".
5. **`NetworkStatsFiles`** writes 4 CSVs per online battle in release, never pruned; `:178` swallows an `IOException` silently.
6. **Hint progress overwrite:** an unreadable `hint_progress.json` is replaced on the next hint completion (no `.corrupt` copy) → completed hints return.

## Not verified

- Serena reference counts (all counts are whole-word grep; may include comments in rare cases).
- Whether `JsonUtility` honours `[FormerlySerializedAs]` (affects safety rule 2).
- Real save file sizes and `List` cost; settings save stall.
- Whether F5/F9 reach the handlers in online battles (input locks, action maps).
- `GraphicsSettingsApplier` `FromJsonOverwrite` on the URP asset in the Editor — whether it dirties/persists the asset (plan 21).
- Mirror message ids vs type moves (plan 17).
- No UML diagram produced (needs the Unity Editor; procedure step 8).
