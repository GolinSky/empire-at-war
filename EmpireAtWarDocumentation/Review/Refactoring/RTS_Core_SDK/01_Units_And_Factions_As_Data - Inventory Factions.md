---
category: Refactoring
status: todo
created: 2026-12-24
tags:
  - sdk
  - factions
  - data
  - inventory
---
# 01 Units And Factions As Data - Inventory Factions

Plan → [[Review/Refactoring/RTS_Core_SDK/01_Units_And_Factions_As_Data]]. Owner → [[TODOs/Refactoring/Faction_Scalability]] Phase 3.
Source state: `main` at `9f0e1b0d6` + uncommitted work, 2026-12-24. Read-only: nothing compiled, no tests run. Paths are relative to `Assets/Scripts/` unless they start with `Assets/` or `Tools/`.

## Totals (confirmed)

| Scope | Files with the word | Files Serena reports | Tokens | Member literals |
|---|---|---|---|---|
| Production | 98 | 89 | 301 | 31 in 10 files (1 is a comment) |
| `Editor` | 12 | 8 | 24 | 2 in 1 file |
| `Tests` | 66 | 63 | 470 | 358 |
| **Total** | **176** | **160** | **795** | **391** |

- Serena lists 718 referencing symbols (275 production, 12 editor, 431 tests). It groups by symbol; do not compare with tokens.
- Mismatch 176 vs 160, all explained; Serena reports no file that grep misses:
  - `Battle/Players/FactionType.cs` = declaration.
  - `Platform/Networking/Online/OnlineMatchService.cs:26` = comment.
  - 14 files use only the *property* `FactionType` of `FactionRoster` / `FactionDefinition` / `ProductionModel`:
    - Production (7): `UnitRequestKey`, `EnemyFactionModel`, `FactionAnnouncer`, `AiProductionSaveSource`, `ReinforcementSaveSource`, `ProductionUi`, `ProductionUiController`.
    - Editor (4): `AloRegistrationWriter`, `BalanceGlobalAdapter`, `BalanceUnitAdapter`, `ShipRoleProposal`.
    - Tests (3): `PlayerFactionProductionTests`, `CarrierDeploymentTests`, `ShipRoleValidationTests`.
- **61 more production files use the value without the word** (`slot.Faction`, `StationFaction`, …): 34 in `Battle/EnemyAi`, 27 elsewhere (list under `Implicit users`). A search for `FactionType` misses them.
- The plan notes say 27 literals in 11 files; this count is 31 in 10. Use this one.
- Enum: `Republic=0, Separatist=1, Rebellion=2, Empire=3, Underworld=4`. Enum order = `FactionCatalog.factions` order today.

| Class | Production files | Note |
|---|---|---|
| A serialized | 14 | plus 2 save DTOs counted in B |
| B persisted / sent / logged | 14 | plus 3 `int` DTOs without the enum; `EnemyAiTelemetry` and the 2 analytics DTOs only carry it and are also listed in G |
| C name-based | 8 | + 5 files that interpolate `_owner.Faction` |
| D enum API / casts | 15 | |
| E literals | 10 | |
| F switch | 2 | `TutorialPreset`, `MenuFactionSfxService` |
| G pass-through only | 53 | |

A–F overlap: 44 distinct files outside G + 53 G + the declaration = 98.

## A. Serialized fields

`DictionaryWrapper<TKey,TValue>` comes from package `com.script-utils.editor-serialization`. YAML: `<field>: keyValue: - key: <int> / value: …`. Its dictionary is built lazily on first read.

| Field (class) | Asset under `Assets/Settings/` | Entries | YAML value |
|---|---|---|---|
| `factionType` (`FactionDefinition`) | `Data/Factions/<F>/<F>Faction.asset` × 5 | 1 each | int |
| `stationIcons` (`StationLevelData`) | `Data/Factions/Shared/StationLevelData.asset` | 5 | `sprite` ref + `key` string |
| `secondStationWrapper` (`ReinforcementData`) | `Data/Reinforcement/ReinforcementData.asset` | 5 | `AssetReferenceGameObject` |
| `levelWrecks` (`SpaceStationData`) | `Data/Models/SpaceStation/SpaceStationData.asset` | 5 | `levels[5]` of `UnitWreckData` |
| `hangarBays` (`SpaceStationData`) | same | 5 | `squadronType`, `reserve`, `maxActive` |
| `stationRadii` (`MapGenerationSettings`) | `Data/Models/Map/MapGenerationSettings.asset` | 5 | float |
| `battleMusicData` (`MusicAudioData`, type `MusicData`) | `Data/Models/Audio/MusicAudioData.asset` | 5 | list of `AssetReferenceT<AudioClip>`, 562 lines |
| `voices` (`ShipSfxData`) | `Data/Models/Audio/ShipSfxData.asset` | 5 | `ShipVoiceSet`, direct clip refs, 295 lines |
| `factionAnnouncers` (`InterfaceSfxData`) | `Data/Models/Audio/InterfaceSfxData.asset` | 5 | `FactionAnnouncerSet`, direct clip refs, 227 lines |
| `factionColors[].faction` (`FactionBoltColor` in `WeaponsData`) | `Data/Models/Weapon/WeaponsData.asset` | 5 | list row: `faction` int, `color` |
| `weapons[].faction` (`WeaponDefinition`) | same | 153 | int, meaningful only for `scope: 1` = 8 rows |
| `factionDamageScales[].faction` (`FactionDamageScale` in `DamageMatrixData`) | `Data/Models/Weapon/DamageMatrixData.asset` | 1 | `faction: 2, damageType: 4, multiplier: 0.6` |
| `faction` (`FleetJobsData`) | `Data/AI/FleetJobs/<F>FleetJobs.asset` × 5 | 1 each | int; duplicates the owner's `factionType` |
| `groups[].icons[].faction` (`MatchupIcon` in `MatchupRules`) | `Data/Units/MatchupRules.asset` | 53 (11/11/11/11/9) | `faction`, `iconKey` |
| `faction` (`TutorialFactionUnits`) | `Data/Tutorial/Guided/TutorialScript.asset` | 20 (5 each for 0–3, none for 4) | int + units |

- `InterfaceSfxData.empireSelected / rebellionSelected / underworldSelected`: faction names as field names, not enum-typed.
- Not faction-keyed: `ShipShieldRegenTiersData` (referenced by each `ShipData.shieldRegenTiers`; one asset per faction is a file convention only).
- `playerFaction`, `enemyFaction` in `SurvivalUi.prefab` and `factions` in the simulation screen are dropdown refs, not enum values.
- New versus the plan's table list: `WeaponDefinition.faction`, `FleetJobsData.faction`, `TutorialFactionUnits.faction`.
- `WeaponDefinition.Faction` and `Scope` have **no runtime reader**. Only tests (`WeaponTaxonomyTests`, `TitanShipTests`) and `Tools/Blender` scripts read them.

## B. Persisted, sent, logged

| Site | Form | Field |
|---|---|---|
| `Battle/Flow/PlayerSlotSave` | `JsonUtility` → int | `faction` |
| `Battle/Flow/SurvivalSetupSave` | int | `playerFaction`, `allyFaction` (+ `hasAlly`), `enemyFaction`, `coopHumanFactions` |
| `Battle/Entities/Structures/StructureSave` | int in the shared field `type` | `StationFaction => (FactionType)type` |
| `Battle/Flow/BattleUnitLoss` | int in the shared field `typeId` | `StationFaction` |
| `Ui/Menu/Skirmish/SkirmishLobbySeating` ↔ `Platform/Networking/Online/SkirmishLobbySlotSnapshot.faction` | int, JSON in the lobby `SetupJson` | host → clients |
| `Ui/Menu/Survival/SurvivalModel` ↔ `SurvivalLobbySnapshot` | int; ally `NO_ALLY = -1` | host → clients |
| `Platform/Networking/Online/Messages/LobbySlotEditMessage.Faction` | Mirror int | client → host |
| `Platform/Analytics/UgsAnalyticsService` | **name** | `player_faction`, sorted opponent list |
| `Platform/Diagnostics/UnityCrashContext` | **name** | crash metadata `player_faction` |
| `Battle/Flow/AiTelemetryLog`, `Battle/EnemyAi/Diagnostics/EnemyAiTelemetry` | **name** | `_ai.csv` column 3 |
| `Platform/Diagnostics/Telemetry/BattleTelemetry` | **name** | battle CSV `faction`, `targetFaction`; `_fire.csv` |

- `MatchStartedData` / `MatchCompletedData` only carry the enum to `UgsAnalyticsService`.
- Save format: `BattleSaveHeader.CURRENT_VERSION = 6`. `BattleSetupSave` JSON is both the save setup and `BattleStartMessage.SetupJson`.
- No "last chosen faction" setting exists: no faction field in `Platform/Settings`.
- No `ReplicatedState` sends a faction. Stations replicate through `EntitySpawnMessage.Payload` = `StructureSave` JSON.

## C. Name-based use

- `SpaceStationAssets.GetViewKey(faction)` = `faction + "SpaceStationView"`. Callers: `SpaceStationFactory:46`, `BattleAssetPreload:43`, `AiPlayerScope:55`, `BattleSaveValidator:243`. A copy of the rule: `Editor/Balance/BalanceStructureAdapter:26`.
- `FactionDisplayNames.GetDisplayName`: `Separatist` → `"Confederation"`, else `ToString()`. 9 files call it or `GetAll`:
  - Names: `CheatPresenter`, `CheatView`, `ProductionUiController`, `EndGameLossCatalog`, `BattleOpponentLabels`, `PlayerDisplayNames`.
  - `GetAll()` for dropdowns: `SkirmishUi:84`, `SurvivalUi:56`, `SimulationSetupUi:39`.
- `Composition/DevBattles/ScenarioBattleLauncher:119`: `ScenarioFile.ParseEnum<FactionType>(player.faction)`; JSON files hold names.
- Interpolated in logs (type never named): `EnemyProductionStrategy:618`, `EnemyScoutPurchase:66`, `EnemyUnitCommander:548`, `EnemySuperWeaponController:159,203`, `BattleMapTelemetry:57`.
- `Tools/BattleAudit/fleet_report.py` joins the `_ai.csv` faction name with `<Faction>FleetJobs.asset` (`m_Name` prefix). Numbers in the CSV → jobs read as "none", no error.

## D. Enum API, casts, counts

- `Enum.GetValues`: `FactionDisplayNames.GetAll`, `SurvivalFactionOptions.FactionAt/IndexOf`, `SimulationSetupUiController.FACTIONS`.
- `Enum.IsDefined`: `SkirmishModel.TryEditMemberSlot:148`, `BattleSaveValidator:135` (losses), `:241` (stations).
- **Dropdown index = enum int** (no lookup):
  - `SkirmishSlotRowView:117` `SetValueWithoutNotify((int)slot.Faction)`
  - `SkirmishRouteUiController:137-138`, `TutorialRouteUiController:80`, `OnlineSkirmishLobbyUiController:210-213`
- Index through a lookup (safe with gaps once `GetValues` is replaced): survival and simulation screens. `OnlineSurvivalLobbyUiController` uses `SurvivalFactionOptions`.
- Casts to int for ids: `SpaceStationInstaller:53,55` (`typeId`, `type`), `EntityTooltipContent:86`.
- `default` meaning Republic: `MusicService:77` (main menu, unused there), `AiTelemetryLog.RecordZoneOwner` (every `zoneOwner` row is written as `Republic`).
- No array is indexed by the enum int. No fixed array is sized by the enum in code.

## E. Literal members

| File | Count | What it does |
|---|---|---|
| `Battle/Flow/TutorialPreset` | 10 | opponent pairing `Opponent()`; throws for an unknown faction |
| `Ui/Menu/Skirmish/SkirmishModel` | 8 | default rows alternate Republic / Separatist |
| `Battle/Flow/SkirmishPreset` | 2 | `Default()` battle |
| `Battle/Flow/SimulationDraft` | 2 | default sides |
| `Ui/Menu/Survival/SurvivalModel` | 2 | default player / enemy |
| `Platform/Audio/MenuFactionSfxService` | 2 | selection clip; default branch = Rebellion clip |
| `Battle/Economy/Saves/ShipRequestRestore` | 2 | migration: Rebellion + `QuasarFire` restores from the Empire roster |
| `Battle/Economy/Factions/FactionDisplayNames` | 1 | "Confederation" |
| `Ui/Menu/Tutorial/TutorialSetupModel` | 1 | `const DEFAULT_FACTION`; a struct id cannot be `const` |
| `Platform/Networking/Online/OnlineMatchService` | 1 | comment |

## F. Switch

- `TutorialPreset.Opponent`, `MenuFactionSfxService.PlaySelection`. No other pattern match on the enum.

## G. Pass-through only (53 files)

- `Battle/Combat` (6): `WeaponComponent`, `DamageMatrixData`, `WeaponsData`, `UnitCombatProfileCatalog`, `UnitCombatProfileFactory`, `ShotPoolPrewarmer`
- `Battle/Economy` (6): `FactionCatalog`, `FactionRoster`, `IProductionModelObserver`, `ProductionModel`, `UnitRequestKey`, `SecondStationReinforcementPlacement`
- `Battle/EnemyAi` (2): `EnemyAiTelemetry`, `EnemyFactionModel`
- `Battle/Entities` (8): `ShipFactory`, `ShipInstaller`, `SpaceStation`, `SpaceStationFactory`, `StationFootprintFacade`, `StationHangarData`, `SquadronFactory`, `SquadronInstaller`
- `Battle/Flow` (7): `BattleOutcomeService`, `BattleResult`, `SimulationSetup`, `SurvivalPreset`, `SurvivalSettings`, `SurvivalWaveComposer`, `BattleAssetPreload`
- `Battle/Map` (1): `MapStation`. `Battle/Players` (2): `PlayerFactoryLookup`, `PlayerSlot`
- `Entities/Cheats/Ui` (3): `CheatPresenter`, `CheatView`, `ICheatView`
- `Platform` (10): `MatchAnalyticsTracker`, `MatchCompletedData`, `MatchStartedData`, `FactionAnnouncer`, `IMenuFactionSfxService`, `MusicAudioData`, `ICrashContext`, `OnlineLineup`, `AiProductionSaveSource`, `ReinforcementSaveSource`
- `Tutorial` (1): `TutorialEnemyGroup`
- `Ui` (7): `UnitMatchupResolver`, `UnitSheet`, `UnitSheetCatalog`, `ProductionUi`, `ProductionUiController`, `SkirmishSlotSetup`, `SurvivalRouteUiController`

### Implicit users (27 outside `Battle/EnemyAi`)

- `Battle`: `EconomyService`, `ReinforcementPlacementFactory`, `AudioDialogShipComponent`, `StationSpawner`, `SquadronPool`, `SurvivalWaveDirector`, `BattleMapLoader`, `BattleMapTelemetry`, `StationPlacer`, `SurvivalLayoutGenerator`, `AuthorityCommandSink`
- `Composition`: `ScenarioSpawner`, `AiPlayerScope`, `HumanPlayerScope`
- `Platform`: `BattleCrashContextTracker`, `AbandonedPlayerTakeover`, `ReplicaEntitySpawner`, `UnitSaveService`
- `Tutorial`: `TutorialDirector`
- `Ui`: `UnitTooltipContent`, `EndGameLossCatalog`, `StationMiniMapMarks`, `BattleOpponentLabels`, `PlayerDisplayNames`, `ShipUiController`, `SkirmishSlotRowView`, `SurvivalUi`
- `Battle/EnemyAi` (34): nearly all pass `_owner.Faction` to `EnemyAiTelemetry` → compile unchanged when both ends change type.

## H. Editor tools (12 files)

| File | Use |
|---|---|
| `Balance/BalanceGlobalAdapter`, `BalanceUnitAdapter`, `BalanceStructureAdapter` | row ids `<Faction>/ships/…` built from the name; `(FactionType)` cast of hangar keys |
| `Balance/BalanceDpsEstimator`, `BalanceSquadronView` | `Enum.TryParse` / `Enum.Parse` from the name |
| `BattleSimulator/SimUnitDefinition`, `SimUnitFactory` | field + `Enum.Parse` |
| `Ship/ShipRoleEntry`, `ShipRoleRoster`, `ShipRoleProposal` | key per faction |
| `AloImport/AloRegistrationWriter` | compares `FactionType.ToString()` with recipe `identity.faction` |
| `MapArchetypePreviewBuilder` | 2 literals |

- `ShipIconGenerator` never names the enum; 86 lines hold faction folder names in strings.
- `BattleSimulator/BattleSimulation:142` calls `GetFactionDamageMultiplier` with `SimUnitDefinition.Faction`.

## I. Tests (66 files, 358 literals)

| Folder | Files | Literals | Folder | Files | Literals |
|---|---|---|---|---|---|
| GameFlow | 12 | 97 | Ui | 6 | 17 |
| EnemyAi | 5 | 69 | Abilities | 1 | 11 |
| Map | 8 | 41 | Combat | 4 | 10 |
| Core | 5 | 39 | Simulation | 2 | 10 |
| Audio | 3 | 32 | Squadrons | 5 | 7 |
| Support | 1 | 6 | Health | 1 | 5 |
| Capture | 1 | 4 | Economy | 3 | 3 |
| Navigation | 1 | 2 | Ships | 4 | 2 |
| BattleSimulator | 2 | 2 | Networking | 1 | 1 |
| Balance | 1 | 0 | | | |

- 15 heaviest (tokens): `EnemyProductionDecisionModelTests` 63, `BattleSaveServiceTests` 50, `BattleAssetPreloaderTests` 25, `MenuFactionAudioTests` 21, `CheatPresenterTests` 21, `FactionAnnouncementTests` 20, `FleetJobsDataTests` 19, `MapLayoutGeneratorTests` 15, `SurvivalCoopTests` 15, `WeaponTaxonomyTests` 14, `RealEntityCompositionTests` 13, `StationLevelComponentTests` 10, then 9 each: `StationAreaClearanceTests`, `BattleSetupSaveTests`, `SurvivalGameplayTests`.
- Builders / fakes that take the enum: `Support/TestPlayers.CreateSlot`, `CheatPresenterTests.CreateFaction` + its fake view, `EnemyProductionDecisionModelTests.CopyDefinition`, `PlayerSaveTests.CreateRoster`, `MapLayoutGeneratorTests.CreateRoster`, `SurvivalCoopTests.Coop`, `BattleAssetPreloaderTests.CreateBattle`, fake `IMenuFactionSfxService` in `MenuFactionAudioTests`.
- `new PlayerSlot(` appears on 52 lines in 22 test files.
- `[TestCase(FactionType.X, …)]` arguments must be compile-time constants → a `FactionId` struct cannot replace them; use int constants.
- Count checks on `Enum.GetValues`: `FactionAnnouncementTests:79`, `MusicReplacementAssetTests:75`, `BattleBindingTests:41`, `CrowdedRosterRelayTests:78`, `SurvivalUiPrefabTests:37`, `TooltipPrefabTests:67`.
- JSON fixtures with `"faction":2`: `BattleRuleParityTests:29`, `FactionDamageScaleTests:21`.

## J. Non-C# and lookup names

- `Assets/Settings/AssetMappingData.asset`: 5 keys `<Faction>SpaceStationView`.
- Addressables addresses: per faction `<F>SpaceStationView`, `<F>SecondStationReinforcementView`, `<F>SpaceStationWreckView`, `<F>SpaceStationLevel1..4WreckView`. Runtime code builds only the first from the enum name; the others are reached through data.
- Addressables groups `<F>UnitViews` × 5. Runtime code never reads group names; many `Tools/Blender` scripts and 2 tests (`UnitWreckAssetDependencyTests`, `LukeRedSquadronTests`) do.
- `<Faction>` folders under `Art`, `Audio`, `Prefabs`, `Settings`: no runtime lookup. `ShipIconGenerator` and `Tools` scripts hold the paths.
- `Tools/**/*.cs`: 22 files name `FactionType`. They run through `unity command script run`, so a normal recompile does not check them. Several write `FindPropertyRelative("faction").intValue`; `Tools/Blender/Invincible/VerifyInvincible.cs` reads `factionType`.
- `Tools/BattleAudit/Scenarios/*.json`: 20 `"faction"` names. `Tools/AloImport` recipes: `identity.faction` name + `factionGuid`.
- `Tools/SquadronRebalance/ApplyStats.py` writes `faction: 2` as text.
- No `.py` or `.ps1` parses `FactionType.cs`.

## Where a player's faction flows (confirmed)

1. Menu: `SkirmishSlotSetup.Faction`, `SurvivalModel`, `SimulationDraft`, `TutorialSetupModel` → enum.
2. `SkirmishModel.CreatePlayers` / `SurvivalPreset` / `SimulationPreset` / `TutorialPreset` / `SkirmishPreset.Default` → `PlayerSlot.Faction` → enum. `AbandonedPlayerTakeover` copies it for an AI takeover.
3. `BattleDefinition.Players` → `PlayerRoster` (`IPlayerRoster.Get(id).Faction`) → enum. `PlayerRegistry` holds per-player services only, **no faction**.
4. `HumanPlayerScope:39`, `AiPlayerScope:73` → `BattleScope.Factions.Get(slot.Faction)` → `FactionDefinition` → `FactionRoster`.
5. Consumers:
   - Production: `ProductionModel`, `EnemyFactionModel` read `FactionRoster`.
   - AI: `EconomyModule` builds `EnemyFleetPlanModel` from `FactionRoster.Definition.FleetJobs`.
   - Audio: `FactionAnnouncer` ← `ProductionModel.FactionType`; `AudioDialogShipComponent`, `MusicService` ← `PlayerSlot`.
   - Station: `StationSpawner` (human), `EnemyService:54` (AI) → `SpaceStationFactory.Create(owner, faction, …)`.
   - Map: `StationPlacer`, `SurvivalLayoutGenerator` → `GetStationRadius(faction)` → `MapStation.Faction`.
6. Unit's *design* faction (not the owner's): `FactionCatalog.GetShipFaction / GetSquadronFaction` → `ShipInstaller` / `SquadronInstaller` → `WeaponComponent.ConfigureUnitFaction` → bolt color and damage scale.

## `FactionDefinition` and `FactionCatalog` today

- `FactionDefinition` (`Battle/Economy/Factions`): `factionType`, `ships`, `squadrons`, `research`, `miningFacilities`, `defendPlatforms`, `superWeapons`, `shipMarks`, `fleetJobs`, `dockShips`.
- `FactionCatalog`: `factions[]`; `Get(FactionType)` (linear, throws), `TryGet/GetShipFactionData`, `TryGet/GetSquadronFactionData`, `GetShipFaction`, `GetSquadronFaction`.
- Loaded at project start (`ProjectAssetBootstrap:72`), registered in `MainMenuScope:51` and `BattleScope:107` → menus can already use it.
- Outside: every table in section A except `factionType`, plus display name, tutorial opponent, menu selection clip, station view address.

## Online

- Client edit: `LobbySlotEditMessage.Faction` (int). Host snapshot: `SkirmishLobbySlotSnapshot.faction` / `SurvivalLobbySnapshot.*` (int) in JSON. Battle start: `BattleStartMessage.SetupJson` = `BattleSetupSave` JSON (int).
- `LOBBY_PROTOCOL_VERSION = 12` at `Platform/Networking/Online/OnlineMatchService.cs:29`; the hello handler (`:622`) also requires an equal `Application.version`.
- Wire stays int → message layout unchanged → no bump for the type change alone. Adding a faction needs a bump (precedent: version 10).
- Host validates a member's faction (`TryEditMemberSlot`). Clients cast the snapshot without a check (`SkirmishLobbySeating.Apply`, `SurvivalModel.ApplyLobby`).

## AI

- Opponent faction is always picked by a person or a default row; no random or AI choice exists. Tutorial: `TutorialPreset.Opponent`.
- No faction branch in `Battle/EnemyAi`. Differences come from `FleetJobsData` (doctrine, entries, stealth scout) and the roster.
- `FactionDefinition → FleetJobsData` is the standing line 5 of `Tests/Editor/Core/DependencyExceptions.txt`.

## Assumes N factions or a pairing

- `Assets/Prefabs/Ui/Tooltip/TooltipMatchupRow.prefab` has 4 icon slots (view class: `TooltipMatchupRowView`). A 6th faction → 5 icons for a viewer; `Render` drops the fifth silently. `TooltipPrefabTests.MatchupIconsFitRowSlotsAndResolve` fails first.
- `TutorialPreset.Opponent`; `TutorialScript` rows exist only for opponents 0–3.
- `MenuFactionSfxService`: 3 clips, default = Rebellion.
- `MatchupRules`: Underworld has no icon in "Battlecruisers and dreadnoughts" and "Artillery ships".
- Contiguous ids 0..N-1: the 4 dropdown sites in section D.

## Proposal

### 1. Fields `FactionDefinition` gains

| Field | Type | Replaces |
|---|---|---|
| id | `int`, keep the serialized name `factionType` | enum. Same YAML, `Tools` scripts keep working |
| `key` | string (`Republic`, …) | `ToString()`: station address, telemetry, analytics, scenarios |
| `displayName` | string | `FactionDisplayNames` |
| `boltColor` | `Color` | `WeaponsData.factionColors` |
| `damageScales` | list of damage type + multiplier | `DamageMatrixData.factionDamageScales` |
| `stationIcon` | `IconEntry` | `StationLevelData.stationIcons` |
| `stationWrecks` | `StationLevelWrecks` | `SpaceStationData.levelWrecks` |
| `stationHangarBay` | `HangarBay` | `SpaceStationData.hangarBays` |
| `stationRadius` | float | `MapGenerationSettings.stationRadii` |
| `secondStationPreview` | `AssetReferenceGameObject` | `ReinforcementData.secondStationWrapper` |
| `tutorialOpponent` | id or `FactionDefinition` | `TutorialPreset.Opponent` |
| `audio` | **`AssetReference`** to a new `FactionAudioData`: voices, announcer, music list, selection clip | 4 audio tables |

- Stay outside, keyed by int id: `MatchupRules.icons`, `TutorialScript` rows. Both are cross-faction tables or tutorial content.
- `FleetJobsData.faction`: delete, the definition already owns the asset. `WeaponDefinition.faction`: keep as an int for tooling, or delete with `scope` (user decision).

### 2. Runtime id

- `public readonly struct FactionId : IEquatable<FactionId>` in `Battle/Players/FactionId.cs`, namespace `EmpireAtWar.Battle.Players`, beside `PlayerId`, `TeamId`. `PlayerSlot`, `Model` classes and `Platform` may all name it; no `UnityEngine` type.
- Store `value + 1` like `PlayerId`, so `default` = `None`. Why: with a plain int, a forgotten assignment reads as Republic.
- Do not serialize the struct. Save and asset fields stay `int` with the same names → same JSON and YAML as the enum. A serialized struct would turn `"faction":3` into an object and break old saves.
- `ToString()` cannot give the name. Emitters need the `key` (step 4).

### 3. Steps (each compiles alone)

File counts are estimates from this inventory; C# production files unless noted.

| # | Step | Files | Riskiest point |
|---|---|---|---|
| 1 | Add `FactionId`; definition gains `key`, `displayName`, `Id`; catalog gains `Get/TryGet(FactionId)`, index lookup; data test for unique id + key | 1 new + 2, 5 assets | wrong `key` → station address not found |
| 2 | Names and dropdowns read the catalog; index ↔ faction lookup; `IsDefined` in `SkirmishModel` → catalog | 20 | `OnlineSkirmishLobbyUiController` and `SkirmishLobbySetup` create `SkirmishModel` with `new`, no catalog there; catalog order must stay 0–4 |
| 3 | Tutorial opponent and selection clip → definition | 6, 6 assets | `TutorialPreset` is static; the setup model needs the catalog. The 3 clips stay direct references until step 7 |
| 4 | Text output uses `key`: station address, telemetry, analytics, crash, AI logs, scenarios | 16 | a missed interpolation prints a number; no compile error |
| 5 | `FactionType` → `FactionId`, with temporary implicit conversions both ways: a) `Players` + `Flow` 16, b) other `Battle` 36, c) `Platform` 16, d) `Ui`, `Tutorial`, cheats, `Composition` 21 | 89 | the conversions hide missed sites and do not cover collections or tuples; `default` changes meaning |
| 6 | Tests, editor, `Tools` move to id constants; delete the enum and the conversions | 63–66 tests, 8–12 editor, 22 tools | attribute arguments; `Tools` scripts not checked by the compiler |
| 7 | Fold one table per commit into the definition; audio last | 2–8 each, 10 tables | shared-asset copies (below); audio loading becomes asynchronous |

- Step 4 must land before step 5: until then the enum still prints names.
- Step 4 needs a decision: `AiTelemetryLog`, `EnemyAiTelemetry`, `BattleTelemetry` are static and have no catalog. Recommended: one id → key table filled when the catalog loads, used only by telemetry and logs. Avoid: a key on `PlayerSlot`, because slots are rebuilt from saves without a catalog.
- Step 5 must keep `RecordZoneOwner` output defined: today `default` prints `Republic`.

## Is "old enum int = stable id" safe?

Safe for saves, lobby and assets: all of them already store the int. Conditions:

1. **0 is a real faction.** `JsonUtility` gives 0 for a missing field, so an absent faction loads as Republic. Same as today; `None` protects only runtime code.
2. **Ids must be ≥ 0**: `SurvivalModel.NO_ALLY = -1` shares the field.
3. **Dropdown index = id** at 4 sites. Any gap or reorder picks the wrong faction. Fix in step 2 before the first non-contiguous id.
4. `StructureSave.type` and `BattleUnitLoss.typeId` hold a faction, mine or platform id depending on `kind`. Never treat the raw int as a faction without checking `kind`.
5. `Enum.IsDefined` rejects bad saves today. The replacement must check the catalog and keep throwing `InvalidDataException`; `FactionCatalog.Get` throws `KeyNotFoundException`.
6. Two factions created in parallel can take the same id → uniqueness test required.
7. `ShipRequestRestore` depends on ids 2 and 3 → Empire at War-only code.

## Other risks

- **Asset copies.** `FactionDefinition` assets are not addressable; they sit in the `Model` bundle through `FactionCatalog`. `InterfaceSfxData`, `ShipSfxData`, `MapGenerationSettings` are referenced from `SceneContext.prefab`, `MainMenuScene`, `ProjectContext.prefab` (Resources) and 2 `Ui` prefabs. A `FactionDefinition` reference inside those three gives the player build a second copy → `==` fails in builds, works in the Editor. Rule: compare ids, never asset references.
- **Memory.** The catalog loads at project start. Direct clip references on the definition would load all voice sets in the menu → use an `AssetReference`.
- **Worker thread.** `BattleMapLoader` primes `stationRadii` on the main thread and reads it in a background thread. After folding, pass radii in as plain values.
- **Hot path.** `WeaponComponent.ApplyDamage` calls `GetFactionDamageMultiplier` per shot (list scan). `BattleTelemetry` uses the faction in tuple dictionary keys (Editor and development builds). `FactionId` needs `IEquatable` and `GetHashCode` or both allocate.
- **Tutorial.** `TutorialEnemyGroup.GetUnits` throws `InvalidOperationException` for an opponent without `TutorialScript` rows (Underworld today) → a new faction's `tutorialOpponent` must be one of 0–3.

## Likely, not verified

- Enum → int retype of serialized fields needs no asset rewrite (same YAML scalar); check with one asset before step 5.
- Inspector shows raw ints for `DictionaryWrapper<int, …>` keys until step 7 → a small property drawer may be wanted.
- Player-only `#else` branches: the text search covered them and found no extra `FactionType`; they were not compiled.

## TODO

- [ ] Decide: id → key table for static telemetry (step 4).
- [ ] Decide: keep or delete `WeaponDefinition.faction` + `scope`.
- [ ] Decide: `zoneOwner` rows print `None` or keep `Republic`.
