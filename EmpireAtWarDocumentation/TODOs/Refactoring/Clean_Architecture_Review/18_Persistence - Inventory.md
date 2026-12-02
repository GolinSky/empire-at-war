---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 18 Persistence — Inventory

Parent: [[TODOs/Refactoring/Clean_Architecture_Review/18_Persistence]].

- Lines = file length. Consumers = production files outside the folder (Tests/Editor excluded), whole-word grep, 2026-12-02. Not Serena.
- Verdict: K keep, R rename, M move, S split, D delete. Target folders in the parent note `Proposal`.

## Services/Saves (55 files, 3,050 lines)

### Orchestration and IO

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `BattleSaveService` | class | 91 | capture on main thread, write on worker | Networking 1 (`AbandonedPlayerTakeover`), composition | K → `Platform/Saves` |
| `BattleSaveActions` | class, `IDisposable` | 72 | save/quick-load commands + status string | Pause menu, save route, composition | K; status string → typed result (F9) |
| `BattleAutosave` | `ITickable` | 30 | 300 s + post-wave autosave, offline only | modes 2 | K |
| `AutosaveSchedule` | class | 21 | interval rule | `BattleAutosave` | K |
| `SurvivalAutosave` | class | 33 | wave end → autosave request | `SurvivalMode` | K |
| `BattleSaveInput` | class | 61 | F5/F9 input actions | modes 2 | K; input read (plan 12 F11) |
| `BattleRestorer` | class | 27 | sources before units → units → sources after | composition | K |
| `BattleRestoreStep` | class | 46 | pending save → restore, clock, speed, camera; sets `PendingLoadError` | `BattleStartupSequence` | K; behind Flow-owned `IBattleRestore` |
| `BattleRestoreContext` | class | 27 | restored entities by saved id (5 concrete MB dictionaries) | `BattleLossTracker`, `AbandonedPlayerTakeover`, sources | K |
| `UnitSaveService` | class | 163 | capture/restore every ship, squadron, structure; spawn order; order re-issue | Networking 1, composition | K; structure switch shared with network (F7) |
| `PlayerSaveRegistry` | class, `IBattleSaveSource` | 54 | per-player sources across scopes | Networking 1, composition | K |
| `PlayerSaveSource` | abstract | 31 | self-registering player source | 6 subclasses | K |
| `IBattleSaveSource` | interface | 17 | section contributor | 7 (`BattleLossTracker` + 6 composition) | K (6 impls) |
| `IPlayerSaveSource` | interface | 12 | player section contributor | registry | K (2+ impls) |
| `IBattleSaveRepository` | interface | 22 | save/load/delete/list | 2 UI controllers | K (gateway, D5) |
| `JsonBattleSaveRepository` | class | 108 | `Saves/<GameMode>/<slot>.json`, atomic write | `ProjectScope` | K |
| `BattleSaveValidator` | class | 537 | pre-load checks + 4 migrations | `GameController`, `ProjectScope` | S (F4) |
| `HangarStockMigration` | internal static | 63 | v4 → v5 hangar reserves | validator | M → `Migrations/` |
| `BattleClock` | `ITickable` + static `CurrentElapsed` | 38 | battle seconds | **21 files**: EnemyAi 9, TacticalMarkers 3, Networking 3, Analytics 2, BattleVictoryService, CoreGameUi, crash context, composition | M → `Battle/Flow`; drop static (F6) |
| `StructureKind` | enum | 10 | gameplay structure kind | **17 files**: EnemyAi 6, BaseEntity 4, installers 3, Weapon, Ship, BattleService, Networking | M → `Battle/Entities/Structures` (plans 03, 10) |

### Section sources (adapters)

| Type | Lines | Feature read/written | Registered in | Verdict |
|---|---|---|---|---|
| `EconomySaveSource` | 20 | `EconomyModel` | `EconomyModule` | K |
| `HumanProductionSaveSource` | 59 | faction level, research, queue (9 deps) | `EconomyModule` | K |
| `AiProductionSaveSource` | 109 | AI level, research, builds, limits, adoption (12 deps) | `EconomyModule` | K; names `EnemyFactionController`, `EnemyUnitLimitModel` (Platform → EnemyAi, allowed) |
| `ReinforcementSaveSource` | 122 | reserve, capacity, structure limits | `HumanPlayerScope` | K |
| `SuperWeaponSaveSource` | 30 | `SuperWeaponModel` | player scopes 2 | K |
| `AiSuperWeaponSaveSource` | 40 | + `EnemySuperWeaponController` charge | `AiPlayerScope` | K |
| `SuperWeaponCombatSaveSource` | 43 | salvos, stuns | `SuperWeaponsModule` | K; takes over `Restore` bodies (F2) |
| `CaptureSitesSaveSource` | 63 | sites + facility relink | `CaptureSitesModule` | K; relink exists 3× (F7) |
| `ReinforcementZonesSaveSource` | 25 | zones | `MapRegistrations` | K |
| `ControlGroupSaveSource` | 43 | `ControlGroupService` | `SkirmishScope` | K |
| `SurvivalSaveSource` | 38 | `SurvivalModel` + director | `SurvivalMode` | K |
| `BattleVictorySaveSource` | 30 | observed bases | `SkirmishMode` | K |
| (`BattleLossTracker`, BattleService) | 166 | implements `IBattleSaveSource` itself | `SkirmishScope` | adapter → `Platform/Saves/BattleLossSaveSource` (F3) |

### Save data (DTOs)

| Type | Lines | Fields | Behaviour / live refs | Consumers | Verdict |
|---|---|---|---|---|---|
| `BattleSave` | 73 | header, setup, camera, 13 sections | `ToJson`/`FromJson` (format) | 6 (IGameCommand, Game 2, BattleService, Networking 2) | K; format → repository (F8) |
| `BattleSaveHeader` | 45 | version, mode, slotName, time, speed | `IsCompatible`, `FinishHangarMigration` | UI 3 | K |
| `BattleSaveSlot` | 48 | kind + name | name validation | UI, Networking | K |
| `BattleSaveSlotKind` | 9 | enum (explicit) | — | UI | K |
| `CameraPoseSave` | 20 | pose + zoom | — | restore step | K |
| `UnitSave` | 75 | id, owner, type, pose, health, order, abilities, hangar, autopower | fluent `With*` | facades 3, Networking 2 | M → Battle/Entities/Shared |
| `UnitHealthSave` | 31 | fractions | — | 8 (facades 5, Networking 3) | M → Health |
| `UnitOrderSave` | 94 | order fields | **`Apply` issues orders via 8 facades**; `From(UnitOrderModel)` | facades 2 | M → Orders; `Apply` out (F2) |
| `AbilitySlotSave` | 45 | id, state, time | `From(ShipAbilitySlot)`; **`Id` getter maps 17 retired ids** | `UnitSaveService` | M → Abilities; id map → Migrations |
| `HangarSave`, `LaunchedSquadronSave` | 21, 19 | reserves, cooldown, launched ids | — | `HangarComponent`, facade | M → Squadrons/Hangar |
| `StructureSave` | 67 | id, owner, kind, `int type` tagged by kind, pose, health, hangar, construction, yaw | fluent `With*` | facades 2, Networking 2 | M → Structures |
| `PlayerSave` | 58 | money, levels, research, queues, paid squadrons, super weapons | mutable section setters | Networking 1 | K (aggregate) |
| `ResearchSave` | 34 | type, tiers | **`CaptureAll`/`RestoreAll` mutate `FactionResearchModel`** | Networking 1 | M → Economy; methods out |
| `UnitRequestSave` | 57 | kind, key, tier, time | **`ToRequest`/`RestoreRequest` + legacy Quasar rule** | Networking 2 | M → Economy; rule → Migrations |
| `SuperWeaponSave` | 30 | type, state, cooldown, charge | — | Networking 1 | M → Abilities/SuperWeapons |
| `SuperWeaponSalvoSave` | 51 | type, target id, origin, shots | **`Restore` resolves `IEntity`, creates `GameObject`** | — | M; `Restore` out (F2) |
| `SuperWeaponStunSave` | 32 | target id, `CombatStatModifier`, time | **`Restore` resolves `IEntity` + facade** | — | M; `Restore` out (F2) |
| `CaptureSiteSave` | 44 | owner, state, progress, facility | — | Networking 1 | M → Map/CaptureSites |
| `ReinforcementZoneSave` | 32 | owner, capture | — | Networking, `ReinforcementZonesSystem` | M → Map/Zones |
| `ControlGroupSave` | 21 | slot, owner, ids | — | — | M → Orders/ControlGroups |
| `SurvivalSave` | 34 | wave, phase, director queue | — | — | M → Flow/Survival |
| `UnitTypeSave` | 25 | ship/squadron type | `From(UnitTypeId)` | — | M → Battle/Entities/Shared |

## Entities/Saves (8 files, 685 lines)

| Type | Kind | Lines | Purpose | Verdict |
|---|---|---|---|---|
| `SaveBrowserUi` | `BaseUi` | 215 | shared save/load browser view; 3 events + 2 presenter ports | K, M `Ui/Menu/Saves`; one input channel (F10) |
| `SaveBrowserRow` | MB | 70 | row widget | K, M |
| `LoadGameRouteUiController` | `UiController` | 155 | main-menu load browser | K, M; `GameData gameData = null` (F10) |
| `SaveGameRouteUiController` | `UiController` | 210 | battle save browser | K, M; status by string prefix (F9) |
| `ISaveBrowserPresenter`, `ISaveCreationPresenter` | interfaces | 9, 10 | view → presenter ports | K (2 impls / view boundary) |
| `ILoadGameRoute`, `ISaveGameRoute` | `IUiRoute` markers | 8, 8 | route resolution by main menu / pause menu | K |

## Services/Settings (20 files, 1,003 lines)

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `ISettingsService : IService` | interface | 48 | saved + draft settings, apply, immediate setters | 14 files (menu 7, battle/HUD 5, tutorial 2) | K; drop `IService`, drop `Saved` (todo answers) |
| `SettingsService : Service` | class | 267 | load, import legacy prefs, apply, commit | composition | K; drop `Service`; prefs → repository; `is IDisplayOptions` ×4 (F12) |
| `ICameraPreferences` | interface | 11 | camera prefs read side | `CameraInput`, `CameraService` | K (pattern to copy) |
| `ISettingsApplier` | interface | 11 | push section to engine | 5 impls (Audio, Display, Graphics, Input, Analytics) | K |
| `ISettingsRepository` | interface | 10 | load/save | service | K (gateway) |
| `JsonSettingsRepository` | class | 96 | `settings.json` + `.bak`/`.tmp`/`.corrupt` | `ProjectScope` | K |
| `SettingsData` | `[Serializable]` | 71 | 8 sections, schema 1, `ToJson`/`FromJson`, `Clone` via JSON | appliers 5, editors 3 | K; format → repository |
| `DisplaySettingsData`, `GraphicsSettingsData`, `AudioSettingsData`, `CameraSettingsData`, `InputSettingsData`, `GameplaySettingsData`, `PrivacySettingsData`, `LobbySettingsData` | `[Serializable]` | 27–95 | sections with clamping setters, `Matches`, `Sanitize` | per applier / editor | K |
| `SettingsApplyResult`, `SettingsLoadStatus`, `DisplayWindowMode` | enums (explicit) | 10–11 | results; window mode persisted **by name** | menu, appliers | K |
| `GraphicsUpscaler` | enum (**implicit values**, persisted as int) | 11 | upscaler choice | Graphics 3, menu 2 | K; pin values |
| `ControlGroupModifier` | enum (explicit) | 8 | Ctrl/Command | `ControlGroupInput`, editor | K |

## Other persistence types outside scope (followed)

| Type | Folder | Role | Verdict |
|---|---|---|---|
| `BattleSetupSave`, `SkirmishSetupSave`, `SurvivalSetupSave`, `PlayerSlotSave` | `Entities/Game` | setup snapshot (save + `BattleStartMessage`) | M → `Battle/Flow/Definition` (disagrees with plan 04 → `Platform/Saves`) |
| `BattleUnitLoss` | `Entities/Game` | loss row (save, result, rejoin) | K Flow/Outcome (plan 04) |
| `IUnitSaveFacade`, `IStructureSaveFacade`, `IHangarSaveFacade` + impls | BaseEntity / Ship / Squadron / Hangar | capture hooks | K (plan 03); move with their DTO owners |
| `ICaptureSiteSaveState` | CaptureSites | sites read for save + takeover | K; `SitePresenters → Sites` (plan 14) |
| `IHintProgressRepository`, `JsonHintProgressRepository`, `HintProgress` | `Services/Tutorial` | `hint_progress.json` | interface K in Tutorial; repo M → `Platform/Saves` |
| `ReconnectSessionStore` | `Services/Networking/Online` | `reconnect-session.dat` binary | K `Platform/Networking` (plan 17); inject, do not `new` |
