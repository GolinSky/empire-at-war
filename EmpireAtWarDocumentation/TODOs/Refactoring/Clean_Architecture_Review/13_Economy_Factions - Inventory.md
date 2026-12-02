---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 13 Economy, Factions — Inventory

Companion of [[TODOs/Refactoring/Clean_Architecture_Review/13_Economy_Factions]]. Consumer counts = production files naming the type (whole-word grep, excl. `Tests`/`Editor`, 2026-12-02); tests in brackets.

Verdicts: K keep · R rename · M move · S split · D delete. Targets use the approved tree; `Eco` = `Battle/Economy`.

## Entities/Economy (6 files / 325 lines)

| Type | Kind | Lines | Purpose | Consumers | Verdict → target |
|---|---|---|---|---|---|
| `EconomyData` | `Data` SO | 12 | `IncomeDelay`, `StartMoneyAmount` | 7 [4] | K → `Eco`. `StartMoneyAmount` read only by the test-only ctor + `Editor/Balance/BalanceGlobalAdapter` |
| `IEconomyModelObserver` | interface (in `EconomyModel.cs`) | — | money + change event | 14 (UI 3, AI 4, tutorial 5, super weapon) [1] | K, own file |
| `EconomyModel` | `Model` | 98 | money, total earned, income timer, restore | 8 [6] | K; S file; one ctor (F5) |
| `MiningPool` | static | 20 | mine income per spot | 2 [1] | K → `Eco` |
| `StationIncome` | static | 13 | station income formula (human + AI) | 9 [2] | K → `Eco` |
| `EconomyUi` | `BaseUi` | 65 | credits text | `EconomyUiController` | M → `Ui/Hud/Economy` |
| `EconomyUiController` | `UiController` | 117 | route + income tooltip | composition | M → `Ui/Hud/Economy`; depend on `IIncomeObserver` not concrete `EconomyService` |

## Services/Economy (5 files / 291 lines)

| Type | Kind | Lines | Purpose | Consumers | Verdict → target |
|---|---|---|---|---|---|
| `EconomyService` | `Service` | 190 | ledger: income sources, pay tick, telemetry, replicated income | 6 concrete (UI, AI ×2, Networking, module) | K → `Eco`; drop AI type checks + telemetry (F1, F2) |
| `IWallet` | interface | 10 | `TrySpend/Refund(UnitRequest)` | 3 (impl + `FactionService`, `EnemyFactionController`) [3] | K (AI boundary); take `int price` (F9) |
| `IEconomyProvider` | interface (in `IIncomeProvider.cs`) | 12 | `AddMoney`, `AddProvider`, `RemoveProvider`, `RecalculateIncome(IIncomeProvider)` | 9 [4] | R `IPlayerEconomy`; `RecalculateIncome()` (param unused); own file |
| `IIncomeProvider` | interface | 4 | `float Income` | 7 [5] | R `IIncomeSource` |
| `IIncomeRate` | interface | 8 | `IncomePerSecond` | 3 (AI) [1] | R/widen → `IIncomeObserver` (+`TotalIncome`, `IncomeBreakdown`) |
| `TeamIncomeSource` | class | 65 | facility income shared by allied economies | 4 (`MiningFacility`, `DefendPlatform`) [2] | K → `Eco` |

## Entities/Faction/Controller/Requests (14 files / 346 lines)

| Type | Kind | Lines | Purpose | Consumers | Verdict → target |
|---|---|---|---|---|---|
| `UnitRequest`, `UnitRequest<TKey>` | abstract classes (one file) | 27 | purchase = `FactionData` + key + `Id` | 70 [14] | K → `Eco/Production`; S file; key type changes in FS phase 2 |
| `ShipUnitRequest`, `SquadronUnitRequest`, `LevelUnitRequest`, `ResearchUnitRequest`, `MiningFacilityUnitRequest`, `DefendPlatformUnitRequest`, `SuperWeaponUnitRequest`, `SecondStationUnitRequest`, `SecondStationLevelUnitRequest` | classes | 10–18 | one per purchase kind | 26/22/10/14/18/15/7/13/8 | K → `Eco/Production` |
| `UnitLimitKey` | struct | 32 | `(Type, Id)` key; walks base types (no request has a deeper hierarchy) | 6 [3] | D → `UnitRequestKey` (F12) |
| `UnitRequestKey` | struct | 60 | `(Kind, Key, Tier)`; `From`, `ToRequest` — save, network, commands | 7 | K |
| `UnitRequestKind` | enum | 15 | 9 kinds | 9 [3] | K |
| `IUnitRequestFactory`, `UnitRequestFactory` | interface + class (one file) | 78 | `new X(...)`; throws when super weapons off | 14 (Saves 4, Networking 3, AI, commands, UI) [5] | K (boundary); S file |

## Entities/Faction/Model (+ Research) (24 files / 1,213 lines)

| Type | Kind | Lines | Purpose | Consumers | Verdict → target |
|---|---|---|---|---|---|
| `FactionType` | enum | 9 | 4 factions | 95 [57] | M → `Battle/Players` (beside `PlayerSlot`); D in FS phase 3 |
| `ShipType` | enum | 96 | 81 ship ids, explicit persisted values | 83 [71] | M → `Battle/Entities/Shared` (plan 05); D in FS phase 2 |
| `FactionCatalog` | `Data` SO | 72 | all factions; cross-faction ship/squadron lookup | 29 [20] | K → `Eco/Factions` |
| `FactionDefinition` | `Data` SO | 46 | roster, research, shared buildables, ship marks, **AI fleet jobs** | 13 [17] | K; move `fleetJobs` to EnemyAi (F3) |
| `FactionData` | `[Serializable]` | 43 | purchase data: name, icon `Sprite`, price, build time, capacity, level, `MaxCount`, hero/unique | 70 [25] | K; drop `TooltipIconEntry` (F4); FS phase 2 merges into unit definitions |
| `FactionDataWrapper`, `SquadronFactionDataWrapper`, `FactionResearchWrapper` | dictionary wrappers | 7–9 | serialized dictionaries | 2 each | K; D in FS phase 2 (first two) |
| `FactionDisplayNames` | static ext | 13 | `Separatist → "Confederation"` | 4 | D in FS phase 3 (definition display name) |
| `FactionRoster` | class | 40 | per-player buildables resolved from catalogs | 27 [11] | K → `Eco/Factions` |
| `IFactionLevelObserver` | interface | 13 | station level + events | 12; impls `PlayerFactionModel`, `EnemyFactionModel`, `SecondStationLevelModel` | K (3 impls) |
| `IPlayerFactionModelObserver` | interface (in model file) | — | queue, limits, level, **selection** | 19 (tutorial 14) | R `IProductionModelObserver`; drop selection + `IsUniqueReserved` (0 callers); own file |
| `PlayerFactionModel` | `Model` | 438 | human queue (7 pipelines, per-type limit), unique + structure reservations, main level, **selection type** | 22 [13] | R `ProductionModel`; S selection out (F7) |
| `ProductionQueueItem`, `ProductionQueueSnapshot` | classes | 27, 21 | queue entry, UI snapshot | 4, 18 | K |
| `SecondStationLevelModel` | class | 56 | second station built + level | 15 [9] | K |
| `StationLevelData` | `Data` SO | 42 | level costs, second station, station icons by `FactionType` | 23 [10] | K; icon map → definition in FS phase 3 |
| `FactionResearchModel` | `Model` | 89 | completed tiers → multipliers | 10 [5] | K → `Eco/Research` |
| `IFactionResearchModelObserver` | interface | 22 | research read side | 21 (Combat, Health, Repair, AI, tutorial) [3] | K (boundary); R `IResearchObserver` optional |
| `ResearchType`, `ResearchStat`, `ResearchEffect`, `ResearchLineData`, `ResearchTierData` | enums / data | 13–21 | research config | 31/10/6/6/9 | K → `Eco/Research` |

## Entities/Faction/Ui (16 files / 1,646 lines)

| Type | Kind | Lines | Purpose | Verdict → target |
|---|---|---|---|---|
| `FactionUi` | `BaseUi` | 588 | roster cards, filters, research buffs, tutorial marks | R `ProductionUi`; S (UI conformance) → `Ui/Hud/Production` |
| `FactionUiController` | `UiController` | 340 | purchase submit, availability, sort order, unit class lookup, tooltips, HUD status | R `ProductionUiController`; rule out (F6), tooltips out → `Ui/Hud/Production` |
| `IFactionPresenter` | interface | 22 | view → presenter | R `IProductionPresenter` |
| `FactionUnitUi` | Mono widget | 167 | one card | R `ProductionCardUi` |
| `FactionProductionMenus` | Mono | 194 | Research/Structures popup + attention | K name; M |
| `IFactionProductionMenusProvider` | interface | 7 | impl `CoreGameUiController` | K (Ui-internal) |
| `FactionTypeFilterButton` | Mono | 25 | class filter button | R `ProductionClassFilterButton` |
| `LargeResearchTiles` | Mono | 73 | "Temporary research layout"; prefab flag `useLargeResearchTiles: 0` | Open question: delete or adopt |
| `ResearchBuffIcon` | Mono | 34 | research status icon | M |
| `ResearchTooltipContent` | static | 71 | research tooltip text | M |
| `ShipBuildUi` / `ShipBuildUiController` / `IShipBuildPresenter` | view / presenter / iface | 74 / 150 / 14 | build queue (all kinds, not only ships) | R `BuildQueueUi` / `BuildQueueUiController` / `IBuildQueuePresenter` |
| `BuildPipelineView`, `PipelineView` | `[Serializable]` helper, Mono widget | 95, 76 | queue rows | K (UI widgets); key by `UnitRequestKey` (F12) |
| `IBuildQueueCancelObserver` | interface | 10 | tutorial hint | K |

## Entities/Reinforcement (10 files / 1,032 lines)

| Type | Kind | Lines | Purpose | Consumers | Verdict → target |
|---|---|---|---|---|---|
| `ReinforcementModel` + `IReinforcementModelObserver` | `Model` (one file) | 197 | reserve counts, population, **drag state** (`IsTrySpawning`, `CanDeployPreview`, placement-ended) | 20 / 9 [10] | K → `Eco/Reinforcement`; S drag state out (F8); own file |
| `ReinforcementData` | `Data` SO | 82 | preview Addressable keys per unit, **UI button prefab**, `MaxUnitCapacity` | 9 [16] | K; button prefab → `ReinforcementUi` field (F4); unit maps D in FS phase 2 |
| `UnitSpawnView` | Mono | 129 | placement hologram | 11 | R `ReinforcementPreview` (non-UI `*View`, AGENTS legacy) → `Eco/Reinforcement` |
| `ReinforcementUi` | `BaseUi` | 257 | reserve cards, capacity, panel size, tutorial marks | — | M → `Ui/Hud/Reinforcement` |
| `ReinforcementUiController` | `UiController` | 171 | route, tooltips, HUD capacity | composition | M → `Ui/Hud/Reinforcement` |
| `SpawnShipUi`, `ISpawnShipUi` | Mono + iface, ns `EmpireAtWar` root | 132, 21 | reserve card, drag start | 4 | R `ReinforcementCardUi`; D `ISpawnShipUi` (1 impl, C6) |
| `IReinforcementVisitor` | interface | 18 | row → panel callback | 4 [1] | R `ISpawnShipRowHost` per plan 01 → here `IReinforcementCardHost` (Handle → Select) |
| `IReinforcementPresenter`, `IReinforcementPanelObserver` | interfaces | 13, 12 | view → presenter; tutorial | 2, 4 | K |

## Entities/Heroes (4 files / 286 lines)

| Type | Kind | Lines | Purpose | Verdict → target |
|---|---|---|---|---|
| `HeroUi`, `HeroIconUi` | `BaseUi`, Mono | 68, 54 | friendly/enemy hero icons | M → `Ui/Hud/Heroes` |
| `HeroUiController`, `IHeroPresenter` | `UiController`, iface | 156, 8 | tracks hero entities, select/focus | M → `Ui/Hud/Heroes` |

- No hero purchase code here. Heroes are bought as ordinary `ShipUnitRequest`/`SquadronUnitRequest`; `FactionData.IsHero → IsUnique` limits them to one.

## Services/Faction (1 file / 297 lines)

| Type | Kind | Lines | Purpose | Consumers | Verdict → target |
|---|---|---|---|---|---|
| `IFactionService` | interface | 11 | 5 members; `ChangeSelection`, `CloseSelection` 0 callers | 3 (`HumanProductionCommandHandler`, `CheatPresenter`) | K (boundary); D 2 dead members; own file |
| `FactionService` | `Service` | 285 | human purchase/cancel/complete, station income provider, unique tracking, **selection → model** | 9 concrete (Audio, notifications, Networking ×2, saves) [5] | R `ProductionService`; S (F7, F10) |

## Services/Reinforcement (18 files / 1,210 lines)

| Type | Kind | Lines | Purpose | Consumers | Verdict → target |
|---|---|---|---|---|---|
| `IReinforcementService` + `ReinforcementService` | iface + `Service` (one file) | 454 | drag-to-place input (pointer, camera, input lock, UI hit test, cancel, tooltip, facing) + authority deploy + reserve pool | 2 / 7 | S by actor (F11) |
| `IReinforcementPool` | interface | 9 | `Add(UnitRequest)` | 3 | D (1 impl, inside feature, C6) |
| `IReinforcementPlacement` + 5 impls (`Ship`, `Squadron`, `MiningFacility`, `DefendPlatform`, `SecondStation`) | strategy | 21 + 55–68 | preview, validity, spawn per kind | 8 | K → `Eco/Reinforcement` |
| `ReinforcementPlacementFactory` | class | 108 | request → placement | 3 | K |
| `ReinforcementPreviewFactory` | class | 34 | instantiates preview, station facing | 8 | K |
| `IReinforcementSpawnRule`, `ReinforcementSpawnRule` | iface + class | 29 + 79 | the single "where may I deploy" rule; shared by AI (`ShipSpawnPoints`, `EnemyStructurePlacementService`) and cheats | 11 | K (boundary) |
| `IStructureSpawnClearance`, `StructureSpawnClearance` | iface + class | 14 + 61 | structure physics clearance | 5 | K |
| `IReinforcementDeployInput`, `ReinforcementDeployInput` | iface + class | 20 + 22 | Shift/RMB/Q/E/R keys | 3 | M → drag placement (Ui/Hud or `Platform/Input`, plan 12) |
| `ReinforcementFacing` | class | 61 | manual preview heading | 2 [1] | M with drag placement |
| `SpawnType` | enum | 10 | — | **0 users** | D |
