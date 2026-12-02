---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 16 Enemy AI — B Services — Inventory

Parent: [[TODOs/Refactoring/Clean_Architecture_Review/16_Enemy_AI - B Services]]. Scope `Assets/Scripts/Services/Enemy`: 72 files, 19,633 lines (`wc -l`, 2026-12-02 tree), 76 top-level types.

## Legend

- **Stage:** Sch schedule · Sen sense · Ctx context build · Dec decide · Pln plan/assign · Act act · Tel telemetry · Dat data/DTO · Team team cooperation.
- **Reads:** Snap = `AiWorldSnapshot` · Intel = `HostileIntelModel` / `TeamAiPicture` · Live = `IEntity` + facades via `IEntityLocator` · Svc = battle services (zones, sites, nav, vision).
- **Acts:** Ord = `IUnitOrderService` · Fac = facade/entity commands · Buy = money / purchase · Con = site construction · Abl = `ShipAbilityService` · SW = `ISuperWeaponFireService` · Dmg = `IHealthFacade.ApplyDamage` · — none.
- **Engine:** T `Time.time` · dT `Time.deltaTime` · F `Time.frameCount` · uT `Time.unscaledTime` · BC `BattleClock` · R `UnityEngine.Random` · L `Debug.Log` in release · IO file write.
- **Built by:** AiPS `AiPlayerScope` · Sk `SkirmishScope` · Eco `EconomyModule` · Cap `CaptureSitesModule` · SWM `SuperWeaponsModule` · `new X` · static.
- **Target:** `EA/` = `Battle/EnemyAi/`. Verdict K keep · R rename · M move · S split · D delete.
- Prod refs = production files naming the type outside its own file (whole-word grep, not Serena).

## Scheduling, core

| Type | Kind | Lines | Stage | Reads | Acts | Engine | Built by | Prod refs | Tests | Verdict → target |
|---|---|---|---|---|---|---|---|---|---|---|
| `EnemyAiScheduler` (+ nested `WorkHandle`) | battle service, `ITickable` | 293 | Sch | — | — | dT | Sk | 4 | `EnemyDecisionSchedulingTests`, `RealEntityCompositionTests` | K, M `EA/Core` |
| `EnemyAiStagger` | static | 18 | Sch | — | — | — | static | 3 | — | K, M `EA/Core` |
| `EnemyService` + `IEnemyService` | class + empty iface (`: IService`) | 83 | Sch/Act | Svc | spawns station via `SpaceStationFactory` | dT | Eco | 2 | — | S/D: station spawn → shared spawner (same code as `PlayerService.Spawn`); production start/tick → `EnemyProductionStrategy`; D `IEnemyService` (0 users) |
| `AiTeamMembership` | lifecycle glue | 34 | Team | — | registers player in intel/picture | — | AiPS | 1 | — | K, M `EA/Core` |
| `DirectCombatAiState` | `IEnemyAiStateProvider` impl (tutorial / direct combat) | 26 | Dec | Live (LINQ over `Entities`) | — | — | AiPS | 1 | — | K, M `EA/Fleet` |

## Sensing

| Type | Kind | Lines | Stage | Reads | Acts | Engine | Built by | Prod refs | Tests | Verdict → target |
|---|---|---|---|---|---|---|---|---|---|---|
| `AiWorldSnapshot` (+ `Entry`) | per-frame cache of **all** living entities (fog-agnostic) | 254 | Sen | Live | — | F | Sk | 16 | 4+ fixtures | K, M `EA/Sensing`; R `AiWorldCache` optional (it is truth, not perception) |
| `TeamHostileIntelService` | battle service, 1 s scan | 178 | Sen | Snap + `IVisionService` | writes intel | T | Sk | 2 | 3 fixtures | R `TeamIntelTracker`, M `EA/Sensing` |
| `TeamIntelRegistry` | keyed store (intel + patrol memory per team) | 39 | Sen | — | — | — | Sk | 15 (incl. `SimulationResetService`) | many | K, M `EA/Sensing` |
| `TeamAiPicture` | per-team derived view + owns `TeamAiCooperation` + armadas | 268 | Sen/Team | Intel, Snap, `IReinforcementZoneSource.GetTeamStrengths` (live) | — | F | `TeamAiPictureRegistry` | 5 | `TeamAiPictureLostZoneTests` +3 | S: cooperation out; R `TeamIntelPicture`; M `EA/Sensing` |
| `TeamAiPictureRegistry` | keyed store | 61 | Sen | — | — | — | Sk | 3 | 3 | K; D `RefreshAll` (0 callers) |
| `HostileArmadaTracker` | pure tracker | 179 | Sen | positions in | — | — | `new` in `TeamAiPicture` | 2 | `HostileArmadaTrackerTests` | K, M `EA/Sensing` (decision-model grade) |
| `HostileArmada`, `ArmadaAsset`, `ArmadaAssetKind` | data | 31 / 19 / 12 | Dat | — | — | — | tracker | 2–5 | yes | K |
| `EnemyStationPressureTracker` | pure tracker | 120 | Sen | values in | — | — | AiPS; `new` per human ally in builder | 8 | 4 fixtures | K, M `EA/Sensing` (pure; model grade) |
| `ForceCompositionBuilder` | rating service | 231 | Sen | Snap, Live, Intel | — | — | Sk | 12 (incl. `AutoPowerCombatSnapshot`) | 4+ | S: entity rating → `Battle/Combat/Rating/ForceRater`; `BuildKnown(intel)` stays `EA/Sensing` |
| `UnitCombatProfileCatalog` | lazy catalog from assets | 208 | Sen | `IAssetService`, `ShipsData`, ability catalog | — | — | Sk | 10 | 4+ | M `Battle/Combat/Rating` (plan 11 F6); fix superlaser copy (plan 11 F9) |
| `UnitCombatProfileFactory` | static | 97 | Sen | data assets | — | — | static | 2 | 3 | M `Battle/Combat/Rating` |
| `AbilityDamageRate` | struct | 25 | Dat | — | — | — | catalog | 2 | 1 | M `Battle/Combat/Rating` |
| `EnemySiteObjectives` | `IEnemyCaptureObjectiveSource` | 205 | Sen | sites, `ICaptureSitePresence` (live, fog-agnostic), Snap, vision, intel | — | T | Cap | 2 | `EnemyUnitCommanderTests` | K, M `EA/Fleet` |
| `EnemyZoneObjectiveCollector` | per-group zone objective builder + 5 public statics | 492 | Ctx | Intel, Snap, vision, live mine income | — | BC | `new` in builder | 3 | 1 | R `EnemyZoneObjectiveBuilder`; S statics → `EnemyNearbyForces` |
| `EnemyZoneHoldAssessor` | zone plan rating | 258 | Ctx/Dec | Intel, Snap, cooperation | writes `EnemyZoneCaution` | — | `new` in root builder | 1 | — | R `EnemyZonePlanBuilder` |
| `EnemyDefenseSnapshotBuilder` | builds `EnemyDefenseSnapshot` for satellites | 227 | Ctx | sites, presence, Snap, intel, concrete `EconomyService`, concrete `EnemyProductionStrategy`, `IEnemyAiDebugInfo` | — | T | Cap | 2 | — | K; depend on `IIncomeObserver` (plan 13), not concrete classes |

## Fleet: decide, plan, act

| Type | Kind | Lines | Stage | Reads | Acts | Engine | Built by | Prod refs | Tests | Verdict → target |
|---|---|---|---|---|---|---|---|---|---|---|
| `EnemyUnitCommander` | ship decision cycle; implements `IEnemyAiStateProvider`, `IEnemyAiDebugInfo` (both declared in this file) | 760 | Sch/Act | `IShipService`, Live, groups | Ord (zone exit), Dmg (scuttle) | T, dT, L | AiPS | 1 | 3 | R `EnemyFleetCommander`; S interfaces to own files; S `EnemyReinforcementRally` (~120) |
| `EnemyShipTaskGroupPlanner` | reserve + zone groups, allocator glue; 4 `internal static` zone helpers used by 10 files | 703 | Pln | builder, cooperation | — (creates groups: `new` model/executor/assessor) | — | `new` in commander | 8 | 3 | K; S statics → `EnemyZoneGeometry` |
| `EnemyShipTaskGroup` | one group: build → decide → execute; marker/request arbitration | 255 | Dec/Act | context | via executor | static `_nextGroupId` | planner | 2 | 3 | K |
| `EnemyStrategicContext` | DTO with `IEntity` refs, dictionaries, `Func` | (in builder file, ~130) | Dat | — | — | — | builder | 7 (incl. TacticalMarkers) | many | M own file `EA/Fleet` |
| `EnemyStrategicContextBuilder` | context + team requests + base threat + capture + safety + strike situation | 4,028 | Sen/Ctx/Dec/Team | Snap, Intel, Live (heavy), nav, hazards, vision, zones, registry | writes cooperation, intel (`RevealStationAttackers`), trackers, telemetry | T, BC | AiPS (root) + `CreateGroupBuilder` copies | 6 | 4+ | S (see main note) |
| `EnemyTaskForceExecutor` | turns a state into orders | 1,541 | Act | context, Live facades | Ord (via `AiOrderDeduplicator`) | T | AiPS (reserve), `new` per zone group | 5 | 2 | R `EnemyTaskForceCommander`; S 4 parts |
| `AiOrderDeduplicator` | `IUnitOrderService` decorator | 384 | Act | Live order/engagement facades | Ord; calls `IShipEngagementFacade.NoteOrderKept` | T | `new` in executor | 1 | `AiOrderDeduplicatorTests` | K (good shape) |
| `EnemyAttackTaskForce` | strike-group selection wrapper | 123 | Pln | context, target `HealthModel` | — | — | `new` in executor | 1 | — | K, M `EA/Fleet` |
| `EnemyStrikeCycleAssessor` | hit-and-run cycle wrapper of `EnemyStrikeCycleModel` | 274 | Pln | context, `IEnemyStrikeSituation` | — | — | planner | 2 | 1 | R `EnemyStrikeCyclePlanner` |
| `IEnemyStrikeSituation` | iface, 1 prod impl (builder) + 1 test fake | 46 | Ctx | — | — | — | — | 2 | 1 | K (test seam) or merge into extracted `EnemyStrikeSituation` class |
| `EnemyRecoveryAnchor` | `IEnemyRecoveryPolicy` impl: latch, smoother, anchor, placement threats | 328 | Sen/Dec | Intel, Snap, Live (weapon range), zones | — | T | AiPS | 2 | 4 | R `EnemyRecoveryTracker` |
| `IEnemyRecoveryPolicy` | iface | 17 | — | — | — | — | — | 2 | stub | K (test seam) |
| `EnemyCaptureObjective`, `EnemyCaptureObjectiveType` | data | 37 / 8 | Dat | — | — | — | sources | 10 / 6 | yes | K; D `HostileStrength` getter (0 prod readers) |
| `IEnemyCaptureObjectiveSource` | iface, 2 impls (`EnemySiteObjectives`, `AllyAiMarkerSource`) | 11 | — | — | — | — | — | 5 | yes | K |
| `EnemyShipAbilityController` | auto power for AI casters; own timer (not scheduler) | 97 | Dec/Act | Live | Abl (`TryActivate`, `TryOwnerCancel` direct) | dT | AiPS | 1 | `EnemyShipAbilityControllerTests` | R `EnemyAbilityCommander`, M `EA/Fleet` |
| `EnemyPatrolService` | patrol target choice (team memory) | 213 | Pln | Snap, intel, vision, sites, zones | — | T | AiPS | 5 | 3 | R `EnemyPatrolPlanner` |
| `EnemyPatrolSafety` | route safety queries | 109 | Sen | Intel, Live, nav, areas | — | T | AiPS | 3 | 1 | K or merge into patrol planner |
| `EnemyPatrolShipController` | patrol corvette | 109 | Act | Live | Ord | T | AiPS | 2 | 3 | R `EnemyPatrolCommander` |
| `EnemyPatrolMemory`, `EnemyPatrolPoint` | pure model | 94 / 35 | Dat | — | — | — | registry | 3 / 4 | `EnemyPatrolMemoryTests` | K (model grade) |
| `EnemyAttackTargetRules` | static rule | 25 | Dec | — | — | — | static | 1 | 1 | K |

## Wings

| Type | Kind | Lines | Stage | Reads | Acts | Engine | Built by | Prod refs | Tests | Verdict → target |
|---|---|---|---|---|---|---|---|---|---|---|
| `EnemySquadronCommander` | wing tracking, groups, raids, escorts, patrol wing, orders; scheduler 3 s | 1,354 | Pln/Act | Snap, Intel, Live, vision, zones | Fac (`ISquadron.AttackMoveTo/Guard/Hunt`, `IAttackFacade.Attack`, `IMoveFacade.MoveTo`) — **not** `IUnitOrderService` | T, dT | AiPS | 4 | 3 | S 4 parts; M `EA/Wings` |
| `IEnemySquadronCommander` | iface, 1 impl + 1 test fake | 27 | — | — | — | — | — | 4 | 1 | K (seam) |
| `EnemySquadronCaptureAssignments` | pure assignment | 440 | Pln | `ISquadron.WorldPosition` | — | — | `new` in commander | 4 (incl. `AllyAiMarkerSource`) | 2 | K (model grade), M `EA/Wings` |
| `EnemyWingGroup`, `EnemyWingRole`, `CommandedSquadron` | data | 35 / 14 / 35 | Dat | — | — | — | commander | 1–2 | 1 | K |
| `EnemyWingOrderRules`, `EnemyWingPricing` | static rules | 26 / 32 | Dec | — | — | — | static | 1–2 | yes | K |

## Production, placement, super weapons

| Type | Kind | Lines | Stage | Reads | Acts | Engine | Built by | Prod refs | Tests | Verdict → target |
|---|---|---|---|---|---|---|---|---|---|---|
| `EnemyProductionStrategy` (+ nested `FleetUnitStatus`) | purchase ladder + all pickers | 1,970 | Dec/Act | economy, faction model, Live (production base), Snap via builder, intel | Buy (`IEnemyPurchaseProcessor`) | T, BC, L | Eco | 4 | 2 | S 6 parts; R `EnemyProductionPlanner`; M `EA/Production` |
| `IEnemyPurchaseProcessor` | iface, 1 impl (`EnemyFactionController`) + test fakes; 6 default members | 40 | — | — | — | — | — | 3 | 2 | K (boundary to other half); drop default members |
| `EnemySiteConstructionController` | satellites + mines; own `ITimer` 3 s (not scheduler) | 316 | Dec/Act | sites, presence, intel | Con (`ICaptureSiteConstruction.TryStartConstruction`) | T, BC | Cap | 1 | 2 | R `EnemySiteBuyer`; M `EA/Production` |
| `EnemyStructurePlacementService` | build-site search (station ring, zones, second station, scout) | 819 | Sen/Pln | Snap, zones, vision, spawn rule, clearance, recovery | `Physics.SyncTransforms` | T, F, BC | AiPS | 1 | `EnemyStructurePlacementServiceTests` | R `EnemyBuildSiteFinder`; S platform part (~260) |
| `IEnemyStructurePlacementService` | iface, 1 impl + 3 test fakes; 6 default members | 68 | — | — | — | — | — | 5 | 3 | K seam; drop defaults |
| `EnemyForwardSpawnAnchors` | `IEnemyForwardSpawnAnchors` impl | 268 | Sen/Pln | Snap, intel, vision, zones | writes intel (`RememberStructure`) | T | AiPS | 1 | 2 | R `EnemySpawnAnchorFinder` |
| `IEnemyForwardSpawnAnchors`, `ForwardSpawnAnchor` | iface (1 impl + fake), struct | 23 / 17 | — | — | — | — | — | 2–3 | 2–3 | K |
| `PlacementThreatSnapshot` | pure value set | 68 | Dat | — | — | — | builders | 8 (incl. `IShipSpawnPoints`, `ShipSpawnPoints`) | 4 | K in EnemyAi after plan 05 F12 split; Battle must stop naming it |
| `EnemySuperWeaponController` | buy charge + fire; own timer 5 s | 233 | Dec/Act | Live, vision, faction, economy | Buy (`EconomyModel.TrySpend/Refund` direct), SW (`Fire` direct; duplicates `HumanSuperWeaponCommandHandler`) | dT, R, BC, L | SWM | 2 (incl. `AiSuperWeaponSaveSource`) | 3 | R `EnemySuperWeaponCommander`; purchase via shared path (plan 13 R12) |

## Team

| Type | Kind | Lines | Stage | Reads | Acts | Engine | Built by | Prod refs | Tests | Verdict → target |
|---|---|---|---|---|---|---|---|---|---|---|
| `TeamAiCooperation` | team blackboard: reservations, strikes, defense / zone-strike requests, assaults | 420 | Team | values in | — | — | `TeamAiPicture` property | 2 | 2 | K, M `EA/Team`; own registry instead of living inside the picture |
| `TeamAssaultRole` | enum | 13 | Dat | — | — | — | — | 2 | 1 | K |

## Data assets

| Type | Kind | Lines | Stage | Built by | Prod refs | Tests | Verdict → target |
|---|---|---|---|---|---|---|---|
| `FleetJobsData` | `Data` SO (`IFleetJobs`) | 73 | Dat | asset, referenced by `FactionDefinition` | 2 | yes | M `EA/Data`; plan 13 F3 (asset keyed by faction) |
| `FleetTemplatesData` | `Data` SO (`IFleetTemplates`) | 59 | Dat | asset | 1 | 1 | M `EA/Data` |
| `EnemyHitAndRunSettings` | `Data` SO (`IEnemyHitAndRunSettings`) | 66 | Dat | Sk (`RegisterInstance`) | 1 | fake | M `EA/Data` |

## Telemetry, diagnostics

| Type | Kind | Lines | Builds with | Writes | Prod refs | Tests | Verdict → target |
|---|---|---|---|---|---|---|---|
| `EnemyAiTelemetry` | static CSV writer, `RuntimeInitializeOnLoadMethod`, scene hooks | 290 | all builds (compact in release) | `persistentDataPath/BattleTelemetry/<scene>_<time>_ai.csv`; prunes to 20 files in release | 13 (3 outside AI: `EconomyService`, `CaptureSitesSystem`, `ReinforcementZonesSystem`) | none | S: row formatting stays `EA/Diagnostics`; file sink → `Platform/Diagnostics` |
| `ShipOrderTelemetry` (+ `IssuerScope`, `DetailScope`) | static CSV writer | 213 | IO only `UNITY_EDITOR \|\| DEVELOPMENT_BUILD`; scopes compiled always | `..._ai_orders.csv` | 5 (`ShipOrderRunner`, AI) | none | M `Battle/Entities/Ship/Orders/Telemetry` (plan 05); sink → `Platform/Diagnostics` |
| `ShipOrderTelemetrySource` | per-ship counters | 75 | registered only in dev builds (`ShipInstaller:124–126`) | — | 3 | none | M with `ShipOrderTelemetry` |
| `EnemyDecisionDiagnostics` | counter + `ProfilerMarker` | 35 | dev only (whole file `#if`) | — | 2 | `EnemyDecisionSchedulingTests` | D: `Count`/`PerSecond` read only by tests; keep a `ProfilerMarker` field |
| `EnemyEconomyDebugView` | `MonoBehaviour` `OnGUI` panel | 49 | dev only | screen | 1 (`EconomyModule`, created with `enabled = false`, nothing enables it) | none | D or M `Platform/Diagnostics` as overlay (open question) |
