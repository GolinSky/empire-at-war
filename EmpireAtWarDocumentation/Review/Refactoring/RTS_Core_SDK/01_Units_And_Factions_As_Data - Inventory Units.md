---
category: Refactoring
status: todo
created: 2026-12-24
tags:
  - sdk
  - data
  - units
  - inventory
---
# Units Inventory: ShipType, SquadronType, UnitTypeId

Plan → [[Review/Refactoring/RTS_Core_SDK/01_Units_And_Factions_As_Data]]. Owner → [[TODOs/Refactoring/Faction_Scalability]].

- Source: working tree at `9f0e1b0d6` + uncommitted edits, 2026-12-24. Static reading only; nothing compiled or run.
- Paths are relative to `Assets/Scripts` unless they start with `Assets/` or `Tools/`. `.cs` omitted in lists.

## Totals (Confirmed)

| | `ShipType` | `SquadronType` | `UnitTypeId` |
|---|---|---|---|
| Members | 96 | 46 | struct: category + int |
| Prod files (incl. declaration) | 107 | 80 | 115 |
| Editor files | 7 | 7 | 0 |
| Test files | 88 | 43 | 60 |
| Literal members, prod | 82 in 5 files (56 distinct members) | 2 in 2 files | – |
| Literal members, Editor | 89 in 1 file | 3 in 1 file | – |
| Literal members, Tests | 691 in 69 files | 187 in 32 files | – |

- Union of both enums: 135 prod, 13 editor, 104 test files. Prod union with `UnitTypeId`: 194.
- Parent note says 55 literals in 9 files / 7 literals. Measured: 82 in 5 / 2 in 2.

### Serena vs grep

| Symbol | Serena prod / editor / tests | Grep prod / editor / tests | Grep-only files |
|---|---|---|---|
| `ShipType` | 81 / 7 / 88 | 107 / 7 / 88 | 26: the declaration + 25 that only read a property named `ShipType` |
| `SquadronType` | 62 / 6 / 40 | 80 / 7 / 43 | 22: the declaration + readers of a property named `SquadronType` (`UnitTypeId`, `HangarBay`) |
| `UnitTypeId` | 71 / 0 / 60 | 115 / 0 / 60 | 44: readers of `IUnitTypeFacade.UnitTypeId` |

- No Serena-only file. Mismatch cause: property has the same name as its type; Serena counts type references only.
- → A Serena rename of the enum misses property reads. Rename the properties `UnitTypeId.ShipType`, `UnitTypeId.SquadronType`, `HangarBay.SquadronType` separately.
- `#else` branches: 12 files have one; none contains `ShipType`, `SquadronType` or `UnitTypeId`.
- `Assets/Sandbox`: no use.

## Usage classes: file counts (Confirmed counts, a file can be in several classes)

| Class | `ShipType` | `SquadronType` |
|---|---|---|
| A serialized in assets | 7 | 7 |
| B saves, network, stats | 15 | 13 |
| C name-based | 20 + `ShipAssets`, `UnitTypeId` | 17 + `SquadronAssets`, `UnitTypeId` |
| D enum API / int cast / compare | 10 + `UnitTypeId` | 8 + `UnitTypeId` |
| E literal members | 5 | 2 |
| F switch / pattern | 3 (+ type test in `ShipUiController`) | 1 (+ same type test) |
| G pure pass-through | 59 | 39 |

- C and D were collected with regex plus reading; interpolated log strings through a `var` can still be missing (Likely, not verified).

## A. Serialized fields and assets (Confirmed)

`DictionaryWrapper<TKey,TValue>` (package `com.script-utils.editor-serialization`) = `List<KeyValue>`; YAML `keyValue: - key: <enum int>, value: …`.

| Class.field | Asset | Entries | YAML |
|---|---|---|---|
| `ShipsData.shipsData` | `Assets/Settings/Data/Ship/Shared/ShipsData.asset` | 96 | `key: 0` / `value.m_AssetGUID` |
| `ShipUiData.shipIconWrapper` | `Assets/Settings/Data/Models/ShipUi/ShipUiData.asset` | 96 | `key: 0` / `value: {fileID, guid}` |
| `ShipUiData.squadronIconWrapper` | same | 46 | same |
| `ReinforcementData.spawnShipWrapper` | `Assets/Settings/Data/Reinforcement/ReinforcementData.asset` | 96 | `key` / `value.m_AssetGUID` |
| `ReinforcementData.spawnSquadronWrapper` | same | 46 | same |
| `FactionDefinition.ships` (`FactionDataWrapper`) | `Assets/Settings/Data/Factions/<Faction>/<Faction>Faction.asset` | Republic 21, Separatist 21, Empire 24, Rebellion 26, Underworld 14 = 106 | `key: 202` / inline `FactionData` |
| `FactionDefinition.squadrons` (`SquadronFactionDataWrapper`) | same 5 assets | 12, 10, 9, 9, 5 = 45 | same |
| `FactionDefinition.dockShips` (`ShipType[]`) | same 5 assets | 4, 7, 5, 7, 3 = 26 | packed hex, `07000000f4010000…` (int32 little endian), not a YAML list |
| `FleetJobsData.entries[]` (`Row.ship`, `Row.squadron`) | `Assets/Settings/Data/AI/FleetJobs/<Faction>FleetJobs.asset` | 36, 34, 35, 39, 19 = 163 | `ship: 500`, `squadron: 0`; the unused one is always 0 |
| `FleetJobsData.stealthScout` | same 5 assets | 1 real (Republic = 11 `StealthCorvette`) | `hasStealthScout: 0/1`, `stealthScout: 0` |
| `HangarBay.squadronType` in `ShipData.hangarBays` | 54 of 96 `Assets/Settings/Data/Ship/*/*ShipData.asset` | 155 bays, 26 squadron types | `- squadronType: 200` |
| `HangarBay` in `SpaceStationData.hangarBays` (keyed by `FactionType`) | `Assets/Settings/Data/Models/SpaceStation/SpaceStationData.asset` | 5 | `value: squadronType: 300` |
| `SurvivalWaveEntry.isSquadron + unitId` in `TutorialFactionUnits.units` | `Assets/Settings/Data/Tutorial/Guided/TutorialScript.asset` | 24 | `isSquadron: 0`, `unitId: <int>`; the enum name is not in the field type |
| `ShipSfxData.ships` / `squadrons` | `Assets/Settings/Data/Models/Audio/ShipSfxData.asset` | 57 / 39 | `key` / inline `ShipUnitAudioProfile` |
| `ShipSfxData.shipVoices` / `squadronVoices` | same | 38 / 13 | `key` / inline `ShipVoiceSet` |

- Prefabs and scenes: 0 enum fields found (grep of the field names above).
- `ShipSfxData` missing entries are legal: `GetUnit` falls back to `fallbackEngine` / `fallbackExplosion`, `GetVoiceSet` to the faction voices.
- `SurvivalWaveData` holds no units; waves are composed at runtime (`SurvivalWaveComposer`).

## B. Persisted or sent (Confirmed)

| DTO / message | Field | Written as | Where it goes |
|---|---|---|---|
| `UnitSave` | `shipType`, `squadronType`, `isShip` | enum in `JsonUtility` → int | `BattleSave.units`; also network spawn: `HostTickReplicator` `spawn.Payload` → `ReplicaEntitySpawner` |
| `HangarSave.bays` | **`HangarBay[]`, the same struct as the asset data** | `squadronType` int | inside `UnitSave` and `StructureSave`; saves and network |
| `UnitTypeSave` | `shipType`, `squadronType`, `isShip` | int | `SurvivalSave.pending` |
| `UnitRequestSave` | `key` | int | `PlayerSave.production` / `reserve` / `pendingBuilds`; `PlayerReserveReplicatedState` |
| `BattleUnitLoss` | `typeId` | int | `BattleSave.playerLosses` / `enemyLosses`; `BattleRecordSnapshot` |
| `PurchaseUnitCommand`, `DeployReinforcementCommand` | `Key` | int (`WriteInt`) | `Platform/Networking/Messages/PlayerCommandSerialization` |
| `PlayerEconomyFeedbackMessage` | `RequestKey` | int | host → client |
| `CancelPurchaseCommand` | `RequestId` | **string = enum name** (`UnitRequest.Id`) | client → host |
| `SurvivalWaveEntry` | `unitId` | int | runtime waves; asset (see A) |

- `BattleSaveHeader.CURRENT_VERSION = 6`. `OnlineMatchService.LOBBY_PROTOCOL_VERSION = 12`; the handshake also compares `Application.version`.
- Lobby messages carry no unit type.
- Changing the field type `ShipType` → `int` with the same field name keeps the JSON (Likely, not run: add a save round-trip test).
- UGS analytics (`Platform/Analytics`): no unit type.
- Local telemetry files write the name; see C.

## C. Name-based use (Confirmed)

| Use | Site |
|---|---|
| View address `<ShipType>ShipView` | `ShipAssets.GetViewKey` |
| Addresses `<SquadronType>SquadronData`, `<SquadronType>SquadronView` | `SquadronAssets.GetDataKey` / `GetViewKey` |
| Same address built inline | `SimulationSetupUiController.ClassOf`: `unit.SquadronType + nameof(SquadronData)` |
| `UnitRequest<TKey>.Id = key.ToString()` | `Battle/Economy/Production/Requests/UnitRequest` |
| String ids compared with `UnitRequest.Id` | `UnitLimitKey` (request type + string), `ProductionModel._productionQueues`, `EnemyBuildQueue`, `EnemyUnitLimitModel.GetReservedCount<T>(string)`, `EnemyPurchaseRules._cancelledAt`, `EnemyFleetPlanPicker` (`item == kept.Unit.ToString()`), `CancelPurchaseCommand` |
| AI code that makes that string with `.ToString()` | `EnemyShipPicker`, `EnemyWingPicker`, `EnemyPurchaseRules`, `EnemyFleetPlanPicker`, `EnemyProductionStrategy`, `Purchases/{EnemyOrderUpgrade,EnemyStealthScout,EnemySurplus,EnemyScout,EnemyPatrolWing,EnemyParallelInterceptor}Purchase` |
| Labels | `CheatView`, `CheatPresenter`; `EndGameLossCatalog.RetiredUnitName` splits the enum name into words |
| Parse | `ScenarioSpawner` → `ScenarioFile.ParseEnum<ShipType>` (2 calls), names from `Tools/BattleAudit/Scenarios/*.json` |
| Logs read by `Tools/BattleAudit` | `ShipOrderTelemetry` column `shipType`; `EnemyGroupRecorder` (`type=`, `types=`); `EnemyPurchaseRecorder`, `EnemyProductionRecorder`, `EnemyDeploymentRecorder` (`unit=`); `PlayerActionTelemetry.UnitName`; `Squadron`, `HangarComponent`, `HangarAirWing` → `SquadronTelemetry` |
| `UnitTypeId.ToString()` | `WeaponComponent` (line 983), `SuperWeaponFireService`, `EnemyBaseThreatBuilder`, `EnemyProductionStrategy`, `EnemyShipPicker` (`GetQueueRemainingTime`), `EnemyPatrolService`, `EnemyFleetPlanPicker`, `EnemyPurchaseRecorder` |
| Exception and save-change text | `BattleSaveValidator`, `FactionCatalog`, `UnitSheetCatalog`, `CheatService` |

- `GetQueueRemainingTime(string)` and `_productionQueues` compare the string only, not ship vs squadron → keys must stay unique over both. Today the two enums share no name.
- `UnitTypeId.ToString()` needs the enum. Without it the struct needs a string key, or callers ask the catalog.

## D. Enum API (Confirmed)

- `Enum.IsDefined`: `BattleSaveValidator` lines 133, 134 (losses), 528, 530 (requests).
- `Enum.GetValues` in prod: none for these two enums. Editor: `ShipReinforcementPreviewSync`, `WeaponPowerBeaconSetup`.
- Int casts: `UnitTypeId`, `UnitRequestKey`, `UnitRequestSave`, `BattleLossTracker`, `BattleUnitLoss`, `SurvivalWaveEntry`, `PlayerActionTelemetry`, `CheatPresenter` (sort).
- Order depends on the int: `ControlGroupIconPriority` (`CompareTo`), `ShipUiController` (2 `SortedDictionary`), `CheatPresenter.SelectFaction`.
- Arithmetic or range checks on the bands (0–99 Republic, 100s Separatist…): none found.
- Bands are not strict: `QuasarFire = 320` is an Empire ship; `Diamond = 117` follows 118.

## E + F. Literal members and switches (Confirmed)

| Site | Members | Purpose |
|---|---|---|
| `Platform/Saves/HangarStockMigration.GetVersion5Stock`, `GetVersion4Stock` | 47 literals, 2 `switch` expressions | old hangar stock per ship for save versions 4 and 5 |
| `Platform/Saves/BattleSaveValidator.MigrateShipAbilities` | 31 `ShipType` literals, `is` + `switch … when` | old ability slots per ship |
| `BattleSaveValidator.ValidateUnit` | `SquadronType.TIEAvenger` | drops an old ability slot |
| `Battle/Economy/Saves/ShipRequestRestore` | `QuasarFire` + `FactionType.Rebellion` | legacy Rebel Quasar purchase |
| `Battle/Flow/Startup/BattleAssetPreload.PreloadShipViewBeforeRunning` | `CR70`, `Providence` | loads 2 slow first-spawn views before Running |
| `Battle/Abilities/AutoPower/AutoPowerCombatSnapshot` line 131 | `CorellianCorvette` | reference profile for auto power |
| `Ui/Hud/Flow/EndGameLossCatalog` | `SquadronType.Delta7` | display name of a squadron with no roster row |

- Boxed type test: `ShipUiController` line 433, `key is ShipType || key is SquadronType` (tooltip key is `object`). After the change both become one type → branch on `UnitTypeId.IsShip`.

## G. Pure pass-through (Confirmed)

### `ShipType`: 59 files

- `Battle/Combat/Rating`: UnitCombatProfileCatalog
- `Battle/Economy`: Factions/FactionRoster; Production/{ProductionModel, ProductionService}; Production/Requests/{IUnitRequestFactory, ShipUnitRequest, UnitRequestFactory}; Reinforcement/{IReinforcementModelObserver, IReinforcementSpawnRule, ReinforcementModel, ReinforcementSpawnRule, ShipReinforcementPlacement}
- `Battle/EnemyAi/Economy`: EnemyFactionModel, EnemyProductionService, EnemyUnitUnlocks, Deployment/EnemyShipLandingPicker, FleetPlan/IFleetJobs, Purchases/EnemyPurchaseRecorder
- `Battle/EnemyAi/Fleet`: EnemyFlagship, EnemyFleetSituationAssessor, EnemyScuttlePicker, IEnemyHeroShips, Patrol/{EnemyPatrolShipController, EnemyStealthScout, IEnemyStealthScoutShip}
- `Battle/EnemyAi/Group`: EnemyStrategicContextBuilder, IEnemyEconomyObserver
- `Battle/Entities/Ships`: IShipIconProvider, Ship, ShipFactory, ShipInstaller, Audio/AudioShipComponent, Movement/ShipMoveComponent, Orders/Telemetry/ShipOrderTelemetrySource, Selection/{ShipBattleMarker, ShipHullObstacle}, Spawning/{EdgeSpawnPoints, IShipSpawnClearance, IShipSpawnPoints, IShipSpawnReachability, ShipSpawnClearance, ShipSpawnPoints, ShipSpawnReachability}
- `Battle` other: Flow/SurvivalWaveComposer, Map/Generation/EmptyLayoutGenerator, Players/PlayerFactoryLookup
- `Entities/Cheats/Ui`: ICheatView
- `Tutorial/Hints/Conditions`: HazardEnteredHintCondition, LocalUnitHintCondition
- `Ui/Hud`: Economy/HeroUiController, Notifications/{MapNotifier, SuperWeaponNotifier, UnitLossNotifier}, Orders/ControlGroupIconSelector, ShipSelection/{IShipUiPresenter, ShipGroupUi, ShipSelectionGroupView}, ShipSelection/Model/{IShipUiModelObserver, ShipUiModel}

### `SquadronType`: 39 files

- `Battle/Combat`: Rating/UnitCombatProfileCatalog, Shots/ShotPoolPrewarmer
- `Battle/Economy`: Factions/FactionRoster; Production/ProductionModel; Production/Requests/{IUnitRequestFactory, SquadronUnitRequest, UnitRequestFactory}; Reinforcement/{IReinforcementModelObserver, ReinforcementModel, SquadronReinforcementPlacement}
- `Battle/EnemyAi`: Economy/{EnemyFactionModel, EnemyWingPricing}, Economy/Purchases/EnemySurplusPurchase, Wings/{EnemySquadronCommander, IEnemySquadronCommander}
- `Battle/Entities/Ships`: IShipIconProvider
- `Battle/Entities/Squadrons`: ISquadronLauncher, ISquadronSpawner, Squadron (also telemetry name, class C), SquadronFactory, SquadronInstaller, SquadronLauncher, SquadronPool, TeamBaseSquadronLauncher, Hangar/{HangarCapacity, IHangarFacade}
- `Battle` other: Flow/SurvivalWaveComposer, Flow/Startup/BattleAssetPreload, Players/PlayerFactoryLookup
- `Tutorial/Hints/Conditions`: LocalUnitHintCondition
- `Ui/Hud`: Economy/HeroUiController, Notifications/{SuperWeaponNotifier, UnitLossNotifier}, Orders/ControlGroupIconSelector, ShipSelection/{IShipUiPresenter, ShipGroupUi, ShipSelectionGroupView}, ShipSelection/Model/{IShipUiModelObserver, ShipUiModel}

### `UnitTypeId`: 115 files

- `Battle/EnemyAi` 58, `Battle/Entities` 13, `Battle/Flow` 8, `Ui/Hud` 8, `Battle/Combat` 4, `Battle/Economy` 3, `Battle/Abilities` 3, `Ui/Base` 3, `Tutorial/Hints` 3, 2 each in `Battle/Map`, `Battle/Orders`, `Platform/Audio`, `Platform/Saves`, 1 each in `Battle/Players`, `Tutorial/Guided`, `Ui/Menu`, `Composition/DevBattles`.
- Exposed by `IUnitTypeFacade` / `UnitTypeFacade`; registered in `ShipInstaller` and `SquadronInstaller` with `WithParameter("unitTypeId", …)`.
- Runtime key in `UnitCombatProfileCatalog` (2 dictionaries), `UnitSheetCatalog`, `ControlGroupIconSelector`, `ForceCompositionBuilder`, `ProductionModel._reservedUniqueUnits`, `SimulationSetupUiController`.
- `default(UnitTypeId)` = ship 0 = `Venator`. Used as "none" in `AiWorldSnapshot` (line 200), `EnemyProductionStrategy` (`pickId`), `EnemyShipPicker` (`selectedId`) next to a bool.

## H. Editor tools (13 files, Confirmed)

| File (`Editor/`) | Use |
|---|---|
| `ShipIconGenerator` | 89 literals prefab → icon map; writes `ShipUiData.shipIconWrapper` and `FactionDefinition.ships[].Icon` by int key |
| `Ship/ShipReinforcementPreviewSync`, `Ship/ShipReinforcementPreviewPostprocessor` | `Enum.GetValues`; `Enum.TryParse` of the prefab name without `ShipView` |
| `Ship/WeaponPowerBeaconSetup` | `Enum.GetValues`; address = type + `ShipView` |
| `Ship/ShipRoleRoster` | walks `FactionDefinition.Ships` + `ShipsData` |
| `Squadron/SquadronViewSpec`, `Squadron/SquadronViewPrefabBuilder` | 3 literals; output name `<SquadronType>SquadronView` |
| `Balance/BalanceUnitAdapter`, `BalanceStructureAdapter`, `BalanceSquadronView` | read `ships` / `squadrons` / `hangarBays[].squadronType` as `SerializedProperty.intValue`; enum dropdown from `typeof(SquadronType)` |
| `AloImport/AloRegistrationWriter` | recipe identity: `nameof(ShipType)` + `Enum.GetName` |
| `AloImport/AloSquadronCatalogVerifier`, `AloImport/AloExistingShipBuilder` | squadron key int, `Enum.IsDefined`, address from name |

- Suffix-only tools (no enum, but rely on the names): `Editor/Rendering/ShipWreckBuilder`, `Editor/AI/WeaponLoadoutBaker`, `Editor/Ship/HardPoints/ShipHardPointValidator`, `Editor/Ship/ShipUnitViewEditor`.

## I. Tests (Confirmed)

| Folder (`Tests/Editor/`) | `ShipType` files / literals | `SquadronType` files / literals | `UnitTypeId` files |
|---|---|---|---|
| EnemyAi | 23 / 461 | 10 / 41 | 20 |
| GameFlow | 10 / 76 | 7 / 42 | 8 |
| Ships | 17 / 66 | 2 / 4 | 1 |
| Economy | 8 / 25 | 2 / 2 | 4 |
| Abilities | 4 / 19 | 2 / 3 | 4 |
| Core | 3 / 13 | 2 / 2 | 4 |
| BattleInput | 6 / 9 | 3 / 3 | 8 |
| Squadrons | 1 / 1 | 9 / 43 | 1 |
| Combat | 1 / 2 | 1 / 40 | 0 |
| Audio | 4 / 6 | 1 / 0 | 1 |
| Ui | 3 / 5 | 2 / 7 | 4 |
| Navigation | 3 / 3 | 0 | 1 |
| Simulation | 2 / 3 | 0 | 2 |
| Map | 2 / 1 | 1 / 0 | 1 |
| Networking | 1 / 1 | 0 | 1 |
| Balance | 0 | 1 / 0 | 0 |

- Heaviest 15 (both enums, `Type.X` hits): `EnemyProductionDecisionModelTests` 277, `EnemyFactionControllerLifecycleTests` 96, `EnemyUnitCommanderTests` 57, `BattleSaveServiceTests` 55, `WeaponTaxonomyTests` 42, `EnemyFleetPlanModelTests` 25, `ShipBattleMarkerAssetTests` 24, `HangarModelTests` 22, `HangarBayFitTests` 19, `PlayerSaveTests` 16, `CheatPresenterTests` 15, `RealEntityCompositionTests` 15, `ControlGroupPreviewTests` 12, `ShipSpawnPointsTests` 11, `EnemyDecisionSchedulingTests` 9.
- Fakes whose interface or base takes the enum:
  - `IShipSpawnPoints`: `CheatServiceTests.NoShipSpawnPoints`; `EnemyFactionControllerLifecycleTests.{ForwardShipSpawnPoints, RallyShipSpawnPoints, BlockedShipSpawnPoints}`.
  - `IShipSpawnClearance`: `EnemyStructurePlacementServiceTests`, `ForwardLandingTests` (2), `SurvivalSpawnTests`, `ReinforcementSpawnRuleTests`, `ShipNavigationServiceTests`, `BattleMapLoaderHazardTests`.
  - `IShipSpawnReachability`: `EnemyStructurePlacementServiceTests`, `ReinforcementSpawnRuleTests`.
  - `IReinforcementSpawnRule`: `ShipSpawnPointsTests` (3), `ForwardLandingTests`.
  - `ShipFactory` subclass: `EnemyFactionControllerLifecycleTests.TrackingShipFactory`.
  - `ICheatView`: `CheatPresenterTests.CheatView`. `IShipIconProvider`: `EndGameLossCatalogTests.NoIcons`.
  - `TestStealthScoutShip`, `TestHeroShips`, `TestFleetJobs`, `NoPatrolSquadronCommander`, `EnemyProductionDecisionModelTests.PatrolWingCommander`, `EnemyPathfinderTests.WingSide`.
  - `IHangarData`: `HangarModelTests`, `HangarCapacityTests`, `QuasarFireHangarTests`.
- Tests that enumerate the enum: `ShipSfxDataCoverageTests`, `EnemyFactionControllerLifecycleTests`, `BattleSaveServiceTests`, `ScenarioFileTests`, `EndGameLossCatalogTests`, `ShipReinforcementPreviewSizeTests`, `AllegianceShipTests` (regex hits; each use not read).
- Reflection on data fields: `EnemyProductionDecisionModelTests.SetDockShips`, `FactionAnnouncementTests` (`dockShips`), `BalanceSquadronDeploymentTests` and `BalanceInventoryTests` (`squadronType` int), `DockShopUiTests`.

## J. Non-C# (Confirmed)

### Tools

| Item | Dependency |
|---|---|
| `Tools/BattleAudit/fleet_report.py` | **parses `ShipType.cs` and `SquadronType.cs` as text** and reads `FleetJobs` ints → breaks when the enums or the YAML shape go |
| `Tools/BattleAudit/{battle_audit, ship_overlap, ship_hull_overlap, group_splits}.py` | match the telemetry `shipType` name |
| `Tools/BattleAudit/Scenarios/*.json`, `lineup.py` | ship names, parsed in game (5 JSON files, ~516 names) |
| `Tools/AloImport/recipe.schema.json`, `Recipes/{Endurance, Rothana}.json`, `tests/` | `identity.unit.enum = "ShipType"` + name + int |
| `Tools/SquadronRebalance/{DuelSim, ApplyStats}.py`, `Tools/Audio/*Manifest.json`, `Tools/ShipScale/targets.json` | names only |
| Tools `.cs` scripts that name an enum | `Tools/Blender` 55 files, `DockShop` 2, `SquadronRebalance` 1, `BattleBuilder` 1; not compiled by Unity |
| Tools `.md` that name an enum | 43 (`Tools/Blender` 42, `BattleAudit` 1) |
| `Tools/Refactor/specs/05_shared.txt` | historical spec, no action |
| `.ps1` | none |

- Python literal use of an enum type: only `Tools/Blender/Procursator/VerifyFactory.py`.

### Addressables addresses

| Pattern | Entries | Coverage |
|---|---|---|
| `*ShipView` | 96 | all ships |
| `*ShipData` | 96 | all ships |
| `*SquadronView` | 46 | all squadrons |
| `*SquadronData` | 46 | all squadrons |
| `<Ship>ReinforcementView` | 95 | missing `VenatorII` |
| `<Squadron>ReinforcementView` | 46 | all |
| `<Ship>WreckView` | 92 | missing `VenatorII`, `DHOmni`, `InvisibleHand`, `Profundity` |

- 10 more `*ReinforcementView` entries are structures or second stations.

### `Assets/Settings/AssetMappingData.asset` (345 string keys → asset GUID)

- `*ShipView` 96, `*ShipData` 88, `*SquadronView` 43, `*SquadronData` 43; unit extras: `InvincibleWreckView`, `MC80bRemondaWreckView`, `RecusantDreadnoughtWreckView`, `TIEDefenderReinforcementView`.
- Missing `ShipData`: `Rothana`, `Resolute`, `Mandator`, `VenatorII`, `Praetor`, `Malevolence`, `Captor`, `PatrolFrigate`. Missing squadron view + data: `Delta7`, `AWing`, `Belbullab22`.
- Harmless: `AssetMappingData.GetAssetKey` returns the key itself on a miss → the Addressables address is used.

## Registries a unit is listed in (Confirmed)

| Registry | Class | Asset | Key → value |
|---|---|---|---|
| Ship data | `Battle/Entities/Ships/Data/ShipsData` | `Ship/Shared/ShipsData.asset` | `ShipType` → `AssetReferenceT<ShipData>` |
| Squadron data | none | – | address `<SquadronType>SquadronData` |
| Views | none | – | address `<Type>ShipView` / `<Type>SquadronView` |
| Icons | `Ui/Hud/ShipSelection/Model/ShipUiData` (`IShipIconProvider`) | `Models/ShipUi/ShipUiData.asset` | type → `Sprite` |
| Placement preview | `Battle/Economy/Reinforcement/ReinforcementData` | `Reinforcement/ReinforcementData.asset` | type → `AssetReferenceGameObject` (`UnitSpawnView`) |
| Roster + purchase data | `Battle/Economy/Factions/FactionDefinition` | `Factions/<Faction>/<Faction>Faction.asset` | type → `FactionData` |
| Merchant dock mark | `FactionDefinition.dockShips` | same | `ShipType[]` |
| AI jobs, stealth scout | `Battle/EnemyAi/Economy/FleetPlan/FleetJobsData` | `AI/FleetJobs/<Faction>FleetJobs.asset` | rows of job, grade, ship or squadron |
| Sounds, voices | `Platform/Audio/ShipSfxData` | `Models/Audio/ShipSfxData.asset` (serialized on `BattleScope.shipSfxData`, not loaded by address) | type → `ShipUnitAudioProfile` / `ShipVoiceSet` |
| Wreck | `ShipData.Wreck` → `Battle/Health/Wreck/UnitWreckData` | `Models/Wrecks/<Faction>/*.asset` | direct reference, no type key |
| Ship hangars | `ShipData.hangarBays` | the ship's `ShipData` | `HangarBay` list |
| Station hangar | `Battle/Entities/SpaceStations/SpaceStationData.hangarBays` | `Models/SpaceStation/SpaceStationData.asset` | `FactionType` → `HangarBay` |
| Guided tutorial enemies | `TutorialFactionUnits.units` | `Tutorial/Guided/TutorialScript.asset` | `isSquadron` + int |
| String → GUID | `AssetMappingData` | `Assets/Settings/AssetMappingData.asset` | string → `AssetReference` |

Asset paths start at `Assets/Settings/Data/` except the last row.

### `ShipData` / `SquadronData` contents

- Neither stores its own type, display name or icon.
- Both hold `ShipClass`, `Roles`, hull, shields, abilities and the baked `weaponLoadout`. `ShipData` also has `Wreck`, `HangarBays`, movement, hull bounds and height tier. `SquadronData` also has flight, leader and `MemberCount`.
- Name, description, role text, icon, price, build time, level, capacity, `MaxCount`, `isHero`, `isUnique` = `FactionData`, inline in each faction roster.
- `FactionData.Icon` = the `ShipUiData` icon for every roster row (no mismatch) → the icon is stored twice.
- `ShipType` ↔ `ShipData`: 1:1. Defined in `ShipsData.asset`; 96 entries, 96 assets, every file named `<ShipType>ShipData.asset`.

## Load chains (Confirmed)

### Ship, human purchase

1. `ProductionUiController` → `PurchaseUnitCommand.From(owner, request)` (`Key` int).
2. `HumanProductionCommandHandler.Purchase` → `UnitRequestKey.ToRequest` → `roster.Ships[(ShipType)Key]` → `ShipUnitRequest`.
3. `ProductionService.TryPurchaseUnit` → queue → `ReinforcementModel` reserve.
4. `ReinforcementPlacementFactory.TryCreate`: preview = `ReinforcementData.GetSpawnPrefabKey(type)` (GUID); height = `ShipsData.GetShipDataPath(type)` → `ShipData.Height`.
5. `ShipReinforcementPlacement.Spawn` → `ShipFactory.Create(owner, type, position, rotation)`.
6. `ShipFactory`: data = `Assets.Load<ShipData>(ShipsData GUID)`; view = `Assets.LoadComponent<Ship>(ShipAssets.GetViewKey(type))` → `CachedAssetService` → `AddressableHandleLoader.ResolveKey` → `AssetMappingData` GUID or address.
7. `SpawnEntity` → `ShipInstaller`: registers `ShipType` **by type** (`builder.RegisterInstance(_shipType)`), data, components, `UnitTypeFacade`.

- AI: `EnemyDeploymentService` → `ShipFactory.Create`. Restore, network, waves, simulation: `PlayerFactoryLookup`.

### Squadron

1. Same request path → `SquadronUnitRequest` → `SquadronReinforcementPlacement.Spawn` → `ISquadronSpawner.Spawn` (`SquadronPool`).
2. `SquadronPool` reuses by key `(PlayerId, SquadronType)`, otherwise `SquadronFactory.Create`.
3. `SquadronFactory`: data = `SquadronAssets.GetDataKey`, view = `SquadronAssets.GetViewKey`, both by name address → `SquadronInstaller`.

- Hangar launch: `HangarComponent.LaunchFromBay` → `HangarBays[bay].SquadronType` → `ISquadronSpawner.Spawn`.
- AI wings: `ISquadronLauncher.TryLaunchFromStation` → `IHangarFacade.Launch`; without a station `TeamBaseSquadronLauncher` spawns directly.

### Preload

- `BattleAssetPreload`: faction `ShipData`, previews, squadron data + views, then deferred ship views + wrecks. `ShotPoolPrewarmer` and `SquadronPool.CountPrewarm` walk the same rosters and bays.

## Dead members, orphans, sharing (Confirmed)

- No faction roster: `Peleset`, `Recalcitrant`, `CorellianBattlecruiser` (retired; data, view, icon and preview still exist), `SquadronType.Delta7` (icon + data + view; named in `EndGameLossCatalog`).
- No member without `ShipData` / `SquadronData`, view, icon or preview. No `ShipData` / `SquadronData` asset or view address without a member.
- `VenatorII` preview = `ResoluteReinforcementView`. `DHOmni` has no `Wreck`. `VenatorII`, `InvisibleHand`, `Profundity` have wreck data but no `<Name>WreckView` address of their own.
- **Ships are shared between factions**: `Tector` (Republic, Empire); `InterceptorFrigate`, `IPV1`, `MandalorianKeldabe` (all 5, merchant dock). Their `FactionData` is identical in every roster.
- **No squadron is shared today**; code allows it (`FactionCatalog.GetSquadronFaction`).
- Stale in the plan notes: "a ship belongs to one faction only (`CheatPresenter` throws on duplicates)". `CheatPresenter` has no such throw now.
- `SurvivalWaveComposer.IsMerchantShip` depends on sharing: dock ship in more than 1 faction → never in waves.

## Is "old enum int = stable id" safe?

- Git history of both enum files: no member ever changed its int; no int was given to a different unit.
- Renames kept the int: `Aclamator` → `Acclamator` (1), `ImperialIAdvanced` → `ISDI` (201), `ImperialII` → `ISDII` (205), `VictoryIAdvanced` → `VictoryI` (202), `VictoryIIAdvanced` → `VictoryII` (203).
- Removed ship ids, never reused: 3 `StarDestroyer1`, 4 `StarDestroyer2`, 6 `Thranta`, 18 `Procurator`, 206 `ISDIII`. Reserve them.

Safe, with these conditions:

- **Id 0 is a real unit** (`Venator`, `Delta7`). `default(UnitTypeId)`, unset fields and `FleetJobsData` unused columns are also 0 → never use 0 as "none"; null definition = none.
- Ship ids and squadron ids overlap (0, 1, 2, 100…) → an id alone is not unique; always carry the category.
- Retired units need a definition too, or old saves lose the loss-screen name and icon.
- The string key must be unique over ships **and** squadrons (see C).
- The id must be a serialized field, never derived from list order or asset name. Validator: unique per category, key not empty.
- `CancelPurchaseCommand.RequestId` sends the string key → a new key scheme is a protocol change.

## Proposed definitions

`UnitDefinition : Data` (abstract, `Battle/Entities/Shared`), then `ShipDefinition`, `SquadronDefinition`; list in one `UnitCatalog`.

| Field | On | Replaces |
|---|---|---|
| `int id` | both | enum int |
| `string key` | both | enum name: `UnitRequest.Id`, logs, scenarios |
| `string displayName` | both | `RetiredUnitName`, the `Delta-7` literal; fallback when no roster row |
| `AssetReferenceT<ShipData>` / `AssetReferenceT<SquadronData> data` | each | `ShipsData`; `SquadronAssets.GetDataKey` |
| `AssetReferenceGameObject view` | both | `ShipAssets`, `SquadronAssets.GetViewKey` |
| `AssetReferenceGameObject reinforcementPreview` | both | `ReinforcementData` ship + squadron maps |
| `Sprite icon` | both | `ShipUiData` (then delete the `FactionData.Icon` copy in a later step) |
| `bool preloadView` | ship | `CR70` / `Providence` literal |

- Computed: `UnitTypeId Id`.
- Wreck stays on `ShipData`. Class, roles and stats stay on `ShipData` / `SquadronData`.
- Faction roster rows stay `definition → FactionData` (price, level, capacity, limit). Rows are equal today, but the balance tool edits them per faction.
- `dockShips`, AI jobs, hangar bays, tutorial rows → definition references; not fields of the unit.
- Audio: do not put clips on the definition. `ShipUnitAudioProfile` / `ShipVoiceSet` hold direct `AudioClip` references, and a definition is loaded with every roster. Keep `ShipSfxData`, keyed by definition.
- Never reference `ShipData` or a view directly: `FactionCatalog` → definitions → views would load every faction's art.
- `UnitCatalog`: lookup `(category, id)` → definition and `key` → definition; explicit "unknown id" result for save validation (replaces `Enum.IsDefined`).

### Decision needed: name of a `UnitTypeId` without the enum

- Option 1 (recommended): `UnitTypeId` keeps category + int only, `ToString()` prints `Ship:205`; request ids and logs take `definition.Key`. Changes 8 `UnitTypeId.ToString()` files + the AI `.Key.ToString()` sites.
- Option 2: the struct also carries the key string, equality on the int only. Call sites stay, but ids built from saves (`UnitSave`, `UnitTypeSave`, `BattleUnitLoss`, `UnitRequestKey`) have no key without the catalog → two equal ids can print differently.

## Step split

Counts are current files that match; new files listed separately. Categories overlap between steps.

| Step | Content | Prod | Editor | Tests | Assets | Riskiest point |
|---|---|---|---|---|---|---|
| 1 Definitions (additive) | `UnitDefinition`, `ShipDefinition`, `SquadronDefinition`, `UnitCatalog`; asset generator; parity test catalog ↔ enum ↔ old registries | 4 new + ~2 (`BattleDataRegistrations`, `BattleAssetPreload`) | 1 new | 1 new | 142 definitions + 1 catalog + 1 Addressables entry | a direct reference that pulls all art into the `Model` bundle |
| 2a Lookups → catalog | data, view, icon, preview from the definition; then delete `ShipsData`, `ShipUiData` maps, `ReinforcementData` unit maps, `ShipAssets`, `SquadronAssets` | up to 30 | up to 10 | up to 30 | 3 | cache key: views load by name address today, by GUID after. A caller left on the old key misses the preload and loads synchronously (hitch) |
| 2b Split save DTO from asset data | `HangarBaySave` (int, same field names) for `HangarSave.bays`; tutorial authoring entry separate from runtime `SurvivalWaveEntry` | ~13 `HangarBay` + 5 `SurvivalWaveEntry` | 1 | 6 | 0 | must land **before** 2c |
| 2c Asset fields → definitions | rosters, dock, AI jobs, hangar bays, station bays, tutorial rows, SFX maps | 10 classes of table A + direct readers | 6 (Balance, `ShipIconGenerator`, `ShipRoleRoster`, `AloRegistrationWriter`) | up to 41 | 5 factions, 5 job lists, 54 `ShipData`, `SpaceStationData`, `TutorialScript`, `ShipSfxData` = 67 | losing rows on migration: 106 + 45 + 26 + 163 + 155 + 5 + 24 + 147 references. Compare before/after dumps |
| 3a Ids in saves, network, requests | DTO fields `int`; `Enum.IsDefined` → catalog; `UnitRequest.Id` = key | 17 (union of the class B files) | 0 | GameFlow, Networking, Economy | 0 | JSON must stay byte-compatible; add a fixture save from before the change |
| 3b Enum types → `UnitTypeId` in code | all pass-through (G), C, D | 135 union | 13 | 104 | 0 | overload collisions and DI by type, see Risks |
| 4 Delete enums | `ShipType`, `SquadronType`; constants for E sites; tools | 2 deleted + 7 literal files | 2 (`ShipIconGenerator`, `SquadronViewPrefabBuilder`) | test id constants | 0 | `fleet_report.py`, scenarios, AloImport recipes; Unity compile does not check them |

- 3b splits by folder: Economy → EnemyAi → Entities → Ui/Tutorial/Cheats. Keep implicit enum ↔ id bridges on `UnitTypeId` between slices and remove them in step 4.
- Tests: add one file of named ids (`TestUnits.Venator`) before 3b; 878 literals then change by rename, not by meaning.
- E sites in saves (`HangarStockMigration`, `BattleSaveValidator`, `ShipRequestRestore`): game-only constants file with the old names and ints.
- `AutoPowerCombatSnapshot` reference ship → a definition reference in data, not a constant.

## Risks

1. **`HangarBay` is both asset data and save/network payload.** A definition reference in it makes `JsonUtility` write an object instance id into saves and spawn payloads → broken hangars, no compile error. Split first (2b).
2. **Overloads differ only by enum type**: `IUnitRequestFactory.ConstructUnitRequest` (ship, squadron, `int level`, …), `ReinforcementModel.CanSpawnUnit`, `ReinforcementData.GetSpawnPrefabKey`, `ShipSfxData.GetUnit`, `ShipGroupUi.AddGroup`, `ShipSelectionGroupView.Configure`. One shared id type → ambiguous or silently wrong. With plain `int` a ship could bind to the `level` overload. Use `UnitTypeId`, never `int`, in signatures.
3. **DI by type**: `ShipInstaller` / `SquadronInstaller` register the enum value itself; `Ship`, `Squadron`, `AudioShipComponent`, `ShipMoveComponent`, `ShipBattleMarker`, `ShipHullObstacle`, save facades and `ShipOrderTelemetrySource` inject it. A missed registration fails at spawn, not at compile. Guard: `RealEntityCompositionTests`.
4. **Order changes**: 3 int-sorted UI lists need `UnitTypeId` to compare by category, then id. Roster dictionary order drives AI picks and waves → migration must keep list order.
5. **Id 0** (see above).
6. **Lookup lifetime**: reading a UnityEngine object as a dictionary key uses instance identity. An Addressables-loaded definition and a scene- or bundle-duplicated copy are different keys. Runtime dictionaries key by `UnitTypeId`. `ShipSfxData` hangs on `BattleScope` (scene), the rosters are Addressables → a definition referenced from both can be duplicated in builds; look it up by id. (Likely, not verified in a build.)
7. `Model` subclasses hold ids only (rule R7): `ReinforcementModel`, `ProductionModel`, `ShipUiModel`, `HangarModel` readers.
8. Hot paths: `UnitTypeId` keys are fine (`IEquatable`, no allocation); do not add a catalog lookup in `WeaponComponent` shots or `AiWorldSnapshot`.
9. Parallel sessions hold uncommitted `ShipData` edits (Empire, Rebellion and others) → step 2c rewrites 54 of these assets; start from a clean tree.

## Not verified

- JSON equality of enum vs int fields, bundle duplication (risk 6), preload hitch size (2a): need a run.
- Step file counts come from regex; compile errors decide the real list.
- Full meaning of each test enum loop listed in I.
