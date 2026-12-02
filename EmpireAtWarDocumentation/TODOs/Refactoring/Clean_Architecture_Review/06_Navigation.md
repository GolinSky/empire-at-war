---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 06 Navigation — module review

Parent: [[TODOs/Refactoring/Clean_Architecture_Review]]. Analysis only; follows `Phase 4 — review procedure`. Active related plan: [[TODOs/Refactoring/Unit_Behaviour_And_Group_Navigation]] (behaviour scope; this review is structure, contracts, naming only). Reviewed 2026-12-02 against live source at `fea0d9827` + working tree.

## Scope

- `Components/Movement` (Formation), `Components/Obstacles`, `Services/ShipNavigation`, `Services/SpawnBlocking`, `Services/StationFacing`, `Services/FleetCommand`.
- 55 files / 5,460 lines (ShipNavigation 41 / 4,541; Formation 4 / 606; Obstacles 3 / 53; SpawnBlocking 6 / 153; StationFacing 2 / 107; FleetCommand 1 / 94).
- Contract side checked in plan 05 code: `Components/Ship/Movement` (`ShipMoveComponent`, route types).

## First-pass leads (verdicts)

| Lead | Verdict | Evidence |
|---|---|---|
| Mostly algorithmic policy, easiest to test without a scene (D7) | **Confirmed**, 3 exceptions | `FormationModel`, `ShipDestinationRegistry`, `StationFacingService`, NavMesh/route/spacing jobs need no scene. Hidden deps: `ShipNavigationService.LateTick` (`Time.time`, `Time.deltaTime`, `Stopwatch` budget), `ShipTangentFailureSnapshot` (`Time.frameCount`, `Application.persistentDataPath`, file IO, static `_captureIndex`), `ShipTangentRouteBuilder` static `_nextBuildId` |
| Big files 660 / 529 / 368 / 328 | **Confirmed** | `ShipNavigationService` 659, `FormationModel` 528, `ShipDestinationRegistry` 368, `ShipNavMesh` 328 |
| `FormationModel` is not a component; no inbound cycle | **Changed** | It is a `static class`, not a `Model` and not a component. Inbound: `UnitOrderService`, `EnemyUnitCommander`, `ReinforcementService`, `ShipDestinationRegistry`. Real cycle exists elsewhere: `Services/ShipNavigation ↔ Components/Ship/Movement` (F2) |
| `Request`, `Corner`, `Target` leak into UI | **Refuted** (name collisions) | `FactionUi:239` reads property `FactionUnitUi.Request`; `UiContentLayout:74` uses `GridLayoutGroup.Corner`. Nav types are `internal` nested: `ShipNavigationCache.Request`, `ShipTangentFailureSnapshot.Corner`. `Target` is `SquadronTargetIndex.Target` (plan 09), not in scope. No rename needed |
| 39 method guards; 6 in `ShipNavigationService`, 5 in `FormationModel` | **Changed** | Scope has 11 `ArgumentNullException`: `ShipNavigationService` 4, `FormationModel` 5, `ShipDestinationRegistry` 1, `MapObstacleContactProvider` 1 (+2 in `ShipAvoidancePlanner`, plan 05). See Findings F9 |
| `FleetCommandService` hard-codes Republic / Resolute | **Changed** | Also `HomeOne`, `Rebellion`. Bigger fact: **dead code** — registration removed in `5056c7544` (2026-11-15, "Disable passive Fleet Command ship buffs"); 0 references |
| `ShipMoveComponent` contract (8 / 13 both ways) | **Confirmed** as a folder cycle | Nav → Movement: `ShipRoute`, `ShipRoutePiece`, `ShipRouteSpeedProfile`, `ShipAvoidancePlanner`, `ShipRotationKinematics` (5 nav files). Movement → Nav: `IShipNavigationService`, `IShipSpacingAgent`, `IShipPlanRequester`, `ShipHullSpan`, `ShipNavigationPlan`, `IStationFacingService` |
| `IBattleAreaWriter`, `ISpawnBlockerData` ↔ `SpawnBlockerSource` | **Confirmed**, not navigation | `SpawnBlockerSource` (in `Components/FogOfWar`, not fog) only calls `Register/Unregister(SpawnBlock)` |
| Enemy AI is the top consumer (38) | **Changed** | 19 files in `Services/Enemy`, 5 in `Entities/EnemyFaction`. Mostly `FormationPoint`/`ToVector`/`ToPoint` (161 uses) as a generic planar point; real nav calls: `IShipNavigationService` 3 files, `IBattleAreaService` 4 files |

## Inventory

Verdicts: K keep, R rename, M move, S split, D delete. Consumers = production files outside the type's own folder.

### Services/ShipNavigation — public contract

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `IShipNavigationService` | interface (in `ShipNavigationService.cs`) | 44 | ship registration, plan queue, plan, clearance + reachability queries | 4: `ShipMoveComponent`, `ShipSpawnReachability`, `EnemyPatrolSafety`, `EnemyStrategicContextBuilder` | S (F3), M own file, drop `: IService` |
| `IShipNavigationAgent` | interface (same file) | 11 | ship pose/speed/radius read by nav | via `IShipSpacingAgent`; test fakes 2 | K, M own file |
| `ShipNavigationPlan` | readonly struct (same file) | 44 | route + timings returned to the ship | `ShipMoveComponent`, `ShipMovementTweenPlayer` | K, M own file |
| `ShipNavigationService` | sealed class : `Service` | 659 → ~540 own | owner: plan queue, spacing tick, registration ids, destination search, contact filter, reachability | registered in `SkirmishServiceRegistrations:96` | S (F4) |
| `IShipPlanRequester` | interface | 8 | callback for the per-frame plan budget | `ShipMoveComponent` | K |
| `IShipSpacingAgent` | interface : `IShipNavigationAgent` | 14 | settle nudge target | `ShipMoveComponent` | K |
| `ShipHullSpan` | readonly struct | 21 | vertical hull extent; spans that miss pass over | `ShipMoveComponent`, `EnemyPatrolSafety`, `ShipSpawnReachability` | K |
| `IMapObstacleContactProvider` | interface (in `MapObstacleContactProvider.cs`) | 4 | copy current obstacle contacts | nav, `UnitOrderService`, `PaceClusterMergeService`; 5 test fakes | K (boundary to Orders), M own file, drop `: IService` |
| `IMapObstacleContactSource` | interface (same file) | 4 | obstacle → `RadarContact` | 1 impl `MapObstacle` | D (C6; read `MapObstacle` directly) |
| `MapObstacleContactProvider` | class : `Service` | 66 | map obstacles + living main-station hulls → contacts | nav | K, M own file |
| `ShipNavigationMapPreparer` | class : `Service` | 35 | builds hazard raster on map load | — (composition) | K |
| `ShipDestinationRegistry` | public sealed class | 368 | active/pending final-position reservations, clearance queries, spatial index for spacing | nav, `ShipSpacingCoordinator` | K, make `internal` (no outside use) |

### Services/ShipNavigation — internals (all `internal`)

| Type | Kind | Lines | Purpose | Verdict |
|---|---|---|---|---|
| `ShipNavigationCache` (+ nested `Request`, `StationaryEntry`) | class | 142 | graphs per clearance/obstacle set, rasters, stationary-plan reuse | K |
| `IShipPathGraph` | interface | 34 | graph seam; impls `ShipNavMesh` + test `CapturedGraph` | K (2 impls; replays captured failures) |
| `ShipNavMesh` | class | 328 | lazy navmesh, origin escape, path, sync + async reachability | S optional (F6) |
| `NavMeshData` | class | 110 | native mesh build (points → triangulate → classify → regions) | K |
| `NavMeshRouteWorkspace` | class | 75 | A* buffers + run | K |
| `NavMeshRouteJob` (+ `SearchNode`, `HeapEntry`) | Burst `IJob` | 176 | A* over triangle edges with hazard cost | K |
| `NavMeshFunnel` | struct | 129 | string pulling | K |
| `NavMeshPointsJob`, `NavMeshTriangulateJob`, `NavMeshClassifyJob`, `NavMeshRegionJob`, `NavMeshHazardBoundaryJob` | Burst `IJob` | 106 / 36 / 57 / 42 / 43 | mesh build steps (`BurstTriangulator`) | K |
| `NavMeshLocator` (+ `Result`) | Burst `IJob` | 84 | nearest triangle in region | K |
| `NavMeshEscapeJob` | Burst `IJob` | 140 | leave an obstacle clearance by cheapest heading-aware exit | K |
| `NavMeshReachabilityJob` | Burst `IJobParallelFor` | 59 | batch reachability (spawn grid) | K |
| `NavMeshBuckets`, `NavMeshTriangle`, `NavMeshCorner` | structs | 35 / 83 / 21 | spatial buckets, exact triangle math, tagged corner | K |
| `NavigationHazardRaster`, `NavigationGridCells`, `NavigationTravelCost` | class / structs | 88 / 34 / 31 | hazard cost raster | K |
| `ShipRoutePlanner` + `ShipRoutePlan` | static class + struct, 1 file | 97 | direct segment or graph path → tangent route | K, split file |
| `ShipTangentRouteBuilder` | static class | 280 | waypoints → arcs/lines; polyline fallback | K |
| `ShipTangentRouteJob` | Burst `IJob` | 286 | tangent repair; failure code, no throw (JOB-12) | K |
| `ShipRouteGeometry`, `ShipRouteCircle` | static / struct | 163 / 27 | circle tangents, arc bounds, blocker search | K |
| `ShipTangentFailureSnapshot` (+ `AgentContext`, `Corner`) | class | 106 | dev-build JSON dump of failed builds | K, M `Navigation/Diagnostics` |
| `ShipSpacingCoordinator` | class | 207 | snapshot every 0.2 s → job → ≤32 settles/frame | K (wait for plan step 4c) |
| `ShipSpacingBatch`, `ShipSpacingJob`, `ShipSpacingInput`, `ShipSpacingResult` | class / Burst job / structs | 119 / 171 / 21 / 20 | async overlap solve | K |

### Components/Movement/Formation

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `FormationPoint` | readonly struct (in `FormationModel.cs`) | 11 | pure planar point | 22 prod files (orders, AI, save, squadron) | R `PlanarPoint`, M `Core/Math` (F10) |
| `FormationModel` | static class | 517 | slot layouts: compact clump, attack-move rows, grid, untangle, circle clearance | `UnitOrderService`, `EnemyUnitCommander`, `ReinforcementService`, `ShipDestinationRegistry` | R `FormationLayout`, trim dead members (F8) |
| `BattleFormationModel` | static class | 56 | ring of slots around a target | `EnemyTaskForceExecutor` only | R `SurroundFormation` |
| `FormationRow` | enum | 10 | attack-move row | `UnitOrderService` | K |
| `FormationConversion` | static class, namespace `EmpireAtWar.Utils` | 12 | `ToPoint` / `ToVector` | 25 prod files | R `PlanarPointConversion`, M `Core/Math` |

### Components/Obstacles

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `MapObstacle` | MonoBehaviour | 19 | asteroid field collider → bounds, contact | `BattleMap`, `MapLayoutView`, `CaptureSiteComponent`, `AsteroidSpawnBlockers`, Editor `CaptureSiteEditorTool` | M `Battle/Map` |
| `StationObstacle` | class | 25 | station footprint obstacle data | `BattleMap`, `BattleMapLoader`, `MapObstacleContactProvider` | M `Battle/Map` |
| `IObstacleBoundsSource` | interface | 9 | world bounds | 1 impl; `MiniMapUiController`, `WorldTooltipPresenter` | D (C6; use `MapObstacle.WorldBounds`) |

### Services/SpawnBlocking (not navigation)

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `BattleAreaService` | class | 50 | 3 owned-circle layers: spawn block, structure exclusion, order snap | `SkirmishScope:318` | M `Battle/Map/Areas` |
| `IBattleAreaService` | interface | 18 | read side | 9: minimap, spawn overlay, Enemy ×4, reinforcement rule, order input | K (boundary) |
| `IBattleAreaWriter` | interface | 12 | write side | 8: station, `SpawnBlockerSource`, capture sites, relays, gravity well, asteroids | K (boundary) |
| `BattleAreaLayer` | enum | 9 | layer id | 12 | K |
| `ISpawnBlockerData` | interface | 7 | spawn block radius | `EntityComponentData`, 3 installers, `SpawnBlockerSource` | K, M with `SpawnBlockerSource` |
| `AsteroidSpawnBlockers` | class | 57 | asteroid obstacles → spawn-block circles | `MapRegistrations:31` | M `Battle/Map/Areas` |

### Services/StationFacing, Services/FleetCommand

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `IStationFacingService` | interface (in `StationFacingService.cs`) | 8 | home rotation per player; facing toward enemy spawn | `ShipMoveComponent`, `ReinforcementPreviewFactory`, `ShipSpawnClearance` | K (2 impls by mode), M own file |
| `StationFacingService` | class | 85 | face map centre / nearest hostile spawn | Skirmish, Simulation, Tutorial modes | M `Battle/Map` |
| `CenteredStationFacing` | class | 13 | identity rotation (Survival) | `SurvivalMode` | M with it |
| `FleetCommandService` | class | 94 | Resolute/Home One aura → `CombatModifiers.SetFleetCommand` | **none** (unregistered since `5056c7544`) | D (open question 1) |

## Pipeline

### Per-ship route (every order)

`UnitOrderService` / `EnemyUnitCommander` / abilities → `ShipOrderRunner` state → `ShipMoveComponent.MoveTo` (destination pre-check `IsPositionClear(agent, …)`) → `EnqueuePlan` → `IShipNavigationService.RequestPlan` (queue) → **`ShipNavigationService.LateTick`** (order `NAVIGATION_LATE_TICK` 2000; ≤4 plans or 2 ms `Stopwatch` budget) → `IShipPlanRequester.ExecuteQueuedPlan` → `ShipMoveComponent.Plan` → `IShipNavigationService.Plan(agent, forward, dest, Array.Empty<RadarContact>(), 0.5f, radius, mapRange, preserveCourse, reserveAsPending)` →

- `IgnoresMapObstacles` → `PlanUnrestricted`: one line piece, reserve without clearance.
- else `PlanRoute`: `BuildNavigationContacts` (`MapObstacleContactProvider.CopyContacts` = `MapObstacle.Contact` (collider bounds) + living main-station hull facades; drop contacts outside the hull span) → `ShipNavigationCache.TryGetStationary` / `GetGraph` (`ShipNavMesh` per clearance + obstacle set; `NavigationHazardRaster` per map + hazards) → `TryPlanNear` (requested point, 2 rings × 8 candidates; `ShipAvoidancePlanner.TryResolveDestination/IsPointClear`; `ShipDestinationRegistry.HasClearance`; `IsKnownUnreachable`; skip substitutes farther away or behind the bow) → fallback `TryGetNearestReachable` + 1 ring → `ShipRoutePlanner.Build` (direct segment, else `TryFindPath`: lazy `NavMeshData` build → `NavMeshRouteJob` A* + `NavMeshFunnel`) → `ShipTangentRouteBuilder.Build` (`ShipTangentRouteJob`; on failure dev snapshot + polyline) → registry `CommitActiveFinalPosition` / `ReservePendingFinalPosition` → `ShipNavigationPlan` (+ internal `ShipRouteSpeedProfile`) → `ShipMovementTweenPlayer` / `ShipPursuitFollower.Tick` moves the transform (plan 05).
- No route → stationary plan; `Stop` unless `preserveCourse`.

### Spacing (host only)

`ShipNavigationService.LateTick` (after queued plans, `_session.IsAuthority`) → `ShipSpacingCoordinator.Tick(Time.time)` snapshot every 0.2 s → `ShipSpacingBatch.Schedule` (`ShipSpacingJob`, completed a later frame — JOB-05 latency stated in code) → `TryCorrect(Time.time)` only when the plan queue is empty and budget remains → `IShipSpacingAgent.TrySettle` → `ShipMoveComponent` plans again inside `ShipDestinationRegistry.BeginSpatialQueries/EndSpatialQueries`.

### Group slots (upstream of navigation)

`UnitOrderService` → `FormationModel.CalculateCompactDestinations` / `CalculateRowDestinations` (`PlanarPoint` slots, untangled, id-ordered per plan step 4a-1) → per-ship order. AI: `EnemyUnitCommander` (compact), `EnemyTaskForceExecutor` → `BattleFormationModel` (ring). Reinforcement drop: `ReinforcementService` → `CalculateGridDestination`.

### Queries without a ship

`ShipSpawnReachability` → `IsReachable` / `FillReachability` / `TryFillReachability` (`NavMeshReachabilityJob`, async, cached by array identity). `EnemyPatrolSafety`, `EnemyStrategicContextBuilder` (9 call sites) → `IsPositionClear(point, radius, includeReservations)` + `IsReachable`.

### Map load

`INotifier<BattleMap>` → `MapObstacleContactProvider.UpdateState` (obstacles, station slots) and `ShipNavigationMapPreparer` → `ShipNavigationService.PrepareMap` (hazard raster). `AsteroidSpawnBlockers` → `IBattleAreaWriter.Register(SpawnBlock)`.

### Lifecycle and teardown

- Ship `ITickable` enqueues → nav `ILateTickable` 2000 runs plans + spacing in the same frame. `LifecycleOrders`: fighter pose −2000, combat −1000, ship SFX 1000, navigation 2000.
- `IOrderedDisposable.Dispose` → `_spacing.Dispose()` (completes job, frees buffers) → `_cache.Dispose()` (graphs complete reachability jobs, free native data). JOB-09 order holds.
- `Unregister` does not remove the agent from `_planQueue`; `ShipMoveComponent.ExecuteQueuedPlan` returns on `_isReleased`. Safe today, but the queue trusts the caller (Not verified for pool reuse within one frame).

## Contracts

| Contract | Owner → consumer | Both-side check | Verdict |
|---|---|---|---|
| `IShipNavigationService` (10 members) | Nav → Ship movement, Spawning, Enemy AI | Two disjoint client groups: ship uses `Register/Unregister/Stop/CancelPendingDestination/IsPositionClear(agent)/RequestPlan/Plan`; spawning + AI use only `IsPositionClear(position)/IsReachable/FillReachability/TryFillReachability` | S into 2 interfaces (S4, F3) |
| `Plan(… obstacleContacts, heightTolerance …)` | Nav ← `ShipMoveComponent` | Both production calls pass `Array.Empty<RadarContact>()` and const `HEIGHT_TOLERANCE` 0.5 (since `c2190ec58`, 2026-07-29). Tests pass contacts | Drop `obstacleContacts`; keep or fold `heightTolerance` (F5) |
| `IShipNavigationAgent` / `IShipSpacingAgent` | Ship → Nav | 1 prod implementer (`ShipMoveComponent`); coordinator does `agent as IShipSpacingAgent` | K; type test tolerated (test fakes implement the base only) |
| `IShipPlanRequester` | Ship → Nav | callback inversion (D2) | K |
| `ShipHullSpan` | Nav → Ship, Spawning, AI | plain value | K |
| `ShipNavigationPlan`, `ShipRoute*` | Nav ↔ Movement | Route value types live in `Components/Ship/Movement` but are produced by nav → folder cycle | M route types to Navigation (F2) |
| `IMapObstacleContactProvider` | Nav → Orders (`UnitOrderService`, `PaceClusterMergeService`) | returns `RadarContact` (Vision type) as obstacle shape | K; `RadarContact` coupling → open question 5 |
| `IMapObstacleContactSource` | Map obstacle → Nav | 1 impl; `BattleMap.Obstacles` is already `IReadOnlyList<MapObstacle>` | D |
| `IStationFacingService` | Map/spawn rule → Ship movement, Reinforcement, Spawning | 2 prod impls by mode, 2 test fakes | K, M `Battle/Map` |
| `IBattleAreaService` / `IBattleAreaWriter` / `ISpawnBlockerData` | Map areas → 6 features | reader/writer split matches clients | K, M `Battle/Map/Areas` |
| Map input (plan 14) | `BattleMap`, `IHazardSource`, `IHazardService.Sources`, `IMapModelObserver` | `ShipNavigationMapPreparer` relies on `Layout.Hazards` being the same list instance as `HazardService.Sources` (comment, raster matched by reference) | K; record as plan 14 contract |
| Structures | `IStationRegistry`, `IStationHullFacade`, `ISecondStationFacade` | nav encodes "main station only" rule | K; open question for plan 10 |
| `INavigationFootprintFacade`, `IShipArrivalFacade`, `IShipRouteReplicaFacade`, `IShipSpeedFacade`, `ShipSpeedSample` | plan 03 assigns to `Battle/Navigation` | not in this scope's folders | Accept plan 03 assignment |

- C4 check: nothing in scope leaves the battle. `FormationPoint` appears in `UnitOrderSave` only as a local conversion; get-only properties, not serialized by `JsonUtility`. Captured route JSON (`ShipTangentBattle*.json`) uses snapshot field names, not type names.

## Findings

| # | Rule | File / evidence | Fix |
|---|---|---|---|
| F1 | P9, X9, main F7 | Namespaces `EmpireAtWar.Services.ShipNavigation`, `.Components.Movement.Formation`, `.Components.Obstacles`, `.Utils` (`FormationConversion` in `Components/Movement/Formation`). `FormationModel` is a static class in `Components/` | Feature folder `Battle/Navigation`, one namespace |
| F2 | C4 ADP, C2 CCP | `Services/ShipNavigation → Components/Ship/Movement` (5 files) and back (2 files). 9 of the last 15 `ShipNavigationService` commits also touched `Components/Ship/Movement` | Route types into Navigation; preferably the whole movement component too (Proposal, open question 2) |
| F3 | S4 ISP, C6 | `IShipNavigationService` serves ship movement and placement queries | `IShipNavigationService` (ship) + `INavigationReachability` (spawning, AI); one class implements both |
| F4 | S1 | `ShipNavigationService` 659 lines, 4 types in one file. Reasons to change (git, 45 commits): substitute-spot rules (`b9851ef4a`, `8ad5155b3`: user-reported movement feel), spacing (`bf9a0b564`), spawn reachability (`3210bfae1`), tractor beam unrestricted (`872b28513`), perf (`a17cac31b`). One actor (unit movement) except reachability (spawning/AI) | Split files; extract `ShipDestinationSearch` (`TryPlanNear*`, `GetDestinationCandidate`, `GetFallbackProbe`, `IsSwappedBehindTheBow`, ~170 lines) and `NavigationContactFilter` (`BuildNavigationContacts`, `IsAtHullHeight`, dedup, ~55 lines). Keep queue + spacing tick in the service |
| F5 | Code Simplicity, B4 | `Plan` params `obstacleContacts` (always empty) and `heightTolerance` (always 0.5) in prod; `ArgumentNullException(obstacleContacts)` guards a dead path | Remove `obstacleContacts`; make height tolerance a nav constant. Wait for plan step 4a-2 (it will add a group token to `Plan`) — change the signature once |
| F6 | S1 (smell) | `ShipNavMesh` 328: routing + spawn-overlay reachability. 4 of 9 commits are spawn reachability (`aec386848`, `3d27f7631`, `3210bfae1`, `a434704f4`) | Optional: extract async reachability state (`_reachability*` fields, `Schedule/CompleteReachability`, ~90 lines) into `NavMeshReachabilityQuery` owned by `ShipNavMesh` |
| F7 | CQS smell | `ShipDestinationRegistry.Version` getter scans every entry and increments `_version` (side effect in a property; used as cache key) | Rename to method `RefreshVersion()`; no behaviour change |
| F8 | dead code, naming | `ShipNavigationService.Spacing*` 6 diagnostic properties: 0 readers. `FormationModel.CalculateDestinations`, `CalculateDestination`: test-only. `CalculateCenter`, `SlotGap`, `ROW_SLOT_CLEARANCE`, `OVERSIZED_RADIUS_FACTOR` public, prod-unused outside the class. `BattleFormationModel` comment "ShipService preserves fleet order" is stale (`EnemyTaskForceExecutor` sorts by id). `NavigationHazardRaster`: comment about "hazard surcharge" sits above `Dispose`, belongs to `IsUnpenalizedSegment` | Delete dead members; make helpers private; fix comments |
| F9 | AGENTS Code Simplicity | `ArgumentNullException` list below | Remove 10 of 11 |
| F10 | naming, P9 | `FormationPoint` is the project's pure planar point: 22 prod files, 161 uses in Enemy AI alone, `UnitOrderModel`, `HostileIntelModel` | `PlanarPoint` in `Core/Math` beside `PlanarGeometry` |
| F11 | C6, F5 main plan | `IMapObstacleContactSource`, `IObstacleBoundsSource`: 1 impl each (`MapObstacle`), no test fakes | Delete; consumers read `MapObstacle` |
| F12 | AGENTS one type per file | `ShipNavigationService.cs` 4, `MapObstacleContactProvider.cs` 3, `FormationModel.cs` 2, `ShipRoutePlanner.cs` 2, `StationFacingService.cs` 2 | Split |
| F13 | main F8, decided deletes | `ShipNavigationService`, `MapObstacleContactProvider`, `ShipNavigationMapPreparer` derive `Service`; 2 interfaces derive `IService`. 4 unused `using VContainer;` (`ShipNavigationService`, `MapObstacleContactProvider`, `AsteroidSpawnBlockers`, `FleetCommandService`) | Drop with the plan 01 wave |
| F14 | S1, P9 | `SpawnBlocking` = map-wide area layers (spawn block, structure exclusion, order snap); `StationFacing` = spawn orientation; neither plans routes. `SpawnBlockerSource` sits in `Components/FogOfWar` but has no fog logic | Move to `Battle/Map` (Proposal) |
| F15 | dead code, S3 | `FleetCommandService` unregistered since 2026-11-15; hard-codes `ShipType.Resolute/HomeOne`, `FactionType.Republic/Rebellion`. `CombatModifiers.SetFleetCommand` now has only test callers | Delete or re-enable through data (open question 1); `CombatModifiers` part → plan 07 |
| F16 | perf smell (not measured) | `IsPositionClear(position, …)` and `IsReachable` rebuild contacts per call: `CopyContacts` reads every `MapObstacle` collider `bounds` and station facades. `EnemyStrategicContextBuilder` calls it in candidate loops (lines 2558, 2605, 3637) | Cache static obstacle contacts per map; refresh station hulls on station change. Measure first |
| F17 | X1/F9 main (IO), statics | `ShipTangentFailureSnapshot` writes JSON to `persistentDataPath` (dev builds only, `#if`); static `_captureIndex`, `_nextBuildId` | Accept (dev diagnostics); move to `Navigation/Diagnostics` |
| F18 | robustness | `MapObstacleContactProvider:66` `source == null` on an interface uses reference equality: a destroyed `MapObstacle` passes and throws `MissingReferenceException` on `bounds` anyway | Remove the check (no value) |
| F19 | C7 / plan 22 | `ShipNavigationServiceTests` reflects into `ShipMoveComponent` privates (`_motion`, `SyncAnchor`, `FinishHyperSpaceJump`, `Construct`); fixture tests plan 05 code under a nav name. ~1.4 k lines of retired grid pathfinder kept in `Tests/Editor/Navigation` (`ShipPathGrid`, `Navigation*Job`, `NavigationGridOracleSearch`) as oracle, declared in production namespace `EmpireAtWar.Services.ShipNavigation` | Plan 22: rename fixture after the movement move; decide if the grid oracle still earns its cost |

### Method guards (F9)

| Location | Guard | Removable | Why |
|---|---|---|---|
| `ShipNavigationService.Plan:209` | `agent` | yes | next line dereferences `agent.IgnoresMapObstacles` |
| `ShipNavigationService.Plan:214` | `obstacleContacts` | yes | prod always passes empty; param removed by F5 |
| `ShipNavigationService.Register:465` | `agent` | yes | `Dictionary.ContainsKey(null)` throws `ArgumentNullException` itself |
| `ShipNavigationService.GetRegistrationId:607` | `agent` | yes | `Dictionary.TryGetValue(null)` throws itself |
| `ShipDestinationRegistry.Register:52` | `currentPosition` | yes | `Entry` ctor calls `currentPosition()` at once |
| `MapObstacleContactProvider.CopyContacts:59` | `destination` | yes | next line `destination.Clear()` |
| `FormationModel.CalculateDestinations:106,111` | `positions`, `destinations` | yes (method is test-only, F8) | next lines dereference |
| `FormationModel.CalculateCompactDestinations:144,149,154` | `positions`, `radii`, `destinations` | yes | dereferenced in the count check |
| Keep | count-mismatch `ArgumentException`, radius ≤ 0 `ArgumentOutOfRangeException` (`FormationModel`, `BattleFormationModel`, `ShipDestinationRegistry.ValidateRadius`), registration `InvalidOperationException`s | no | they change behaviour: bad data would give silent wrong slots/clearance |

- No test asserts any of these guards (grep `Throws` in `Tests/Editor/Navigation`: only `NavigateStateTests` `InvalidOperationException`).

### Testability per main class (C10: Unity value types allowed)

| Class | Runs without a scene | Unity types | Hidden scene dependency |
|---|---|---|---|
| `ShipNavigationService.Plan` / queries | yes (tests build it with fakes) | `Vector3`, `Quaternion`, native containers | — |
| `ShipNavigationService.LateTick` | partly | — | `Time.deltaTime`, `Time.time`; `Stopwatch` 2 ms budget (tests must assert limits/order, not counts per frame) |
| `ShipDestinationRegistry` | yes | none | — |
| `FormationModel`, `BattleFormationModel` | yes | none (pure C#) | — |
| `ShipNavMesh`, jobs, `ShipTangentRouteBuilder` | yes (Burst `Run`/`Complete` in EditMode) | `Vector3`, `Unity.Mathematics`, native containers | `Debug.Log*`; static `_nextBuildId`; dev snapshot IO |
| `ShipSpacingCoordinator` | yes | `Vector3` | none (time passed in) |
| `MapObstacleContactProvider` | with fakes | `RadarContact` | `MapObstacle` collider bounds |
| `BattleAreaService` | needs `GameObject`s | `Transform` as circle key | — |
| `StationFacingService` | yes | `Quaternion` | — |
| `FleetCommandService` | — | — | `Time.deltaTime` (dead) |

### SRP + Common Closure (C8)

| Group | Recent changes (git) | One change → one group? | One actor? |
|---|---|---|---|
| `ShipNavigationService` + cache + registry + planner | substitute spots, spacing, reachability, tractor beam, perf | No: 9/15 also edit `Components/Ship/Movement`; 3/15 edit `Services/UnitOrders` | Unit movement, plus spawning/AI for reachability → F3, F2 |
| NavMesh internals | spawn pocket fixes, escape heading, triangulation | Yes (inside `ShipNavigation`) | Movement + spawn reachability → F6 |
| Tangent routes | turn-backs, pivot starts, heading continuity | Yes, with `Components/Ship/Movement` | Unit movement feel |
| Spacing (coordinator, batch, job) | siege overlap, bow-on spacing, slide ahead (`b73a68332`, `7a1e6e67e`, `b9851ef4a`) | With `ShipMoveComponent.TrySettle` | Unit movement; plan step 4c may remove it |
| `FormationModel` | attack-move rows, stable slots, untangle (12 commits) | With `Services/UnitOrders` + `Entities/Ship/StateMachine` | Group orders; plan step 4 adds `PlanGroup/AssignSlots` to navigation → keep in Navigation |
| `SpawnBlocking` | layered areas with capture sites (`5abf8a440`), relays | With `CaptureSites`, `ReinforcementZones` | Map spawn/build rules → `Battle/Map` |
| `StationFacing` | reinforcement previews face enemy spawn (`93a93d867`), multi-side skirmish | With Reinforcement, modes | Spawn orientation → `Battle/Map` |

## Proposal

### Target folders and namespaces

| Target folder | Namespace | Types |
|---|---|---|
| `Battle/Navigation` | `EmpireAtWar.Battle.Navigation` | `IShipNavigationService`, `INavigationReachability` (new split), `IShipNavigationAgent`, `IShipSpacingAgent`, `IShipPlanRequester`, `ShipNavigationPlan`, `ShipHullSpan`, `ShipNavigationService`, `ShipDestinationSearch` (new), `NavigationContactFilter` (new), `ShipDestinationRegistry`, `ShipNavigationCache`, `IMapObstacleContactProvider`, `MapObstacleContactProvider`, `ShipNavigationMapPreparer`, plan 03 facades (`INavigationFootprintFacade`, `IShipArrivalFacade`, `IShipRouteReplicaFacade`, `IShipSpeedFacade`, `ShipSpeedSample`) |
| `Battle/Navigation/NavMesh` | same | `IShipPathGraph`, `ShipNavMesh`, `NavMeshData`, `NavMeshRouteWorkspace`, all `NavMesh*` jobs/structs, `NavigationHazardRaster`, `NavigationGridCells`, `NavigationTravelCost` |
| `Battle/Navigation/Routes` | same | `ShipRoutePlanner`, `ShipRoutePlan`, `ShipTangentRouteBuilder`, `ShipTangentRouteJob`, `ShipRouteGeometry`, `ShipRouteCircle`; from plan 05: `ShipRoute`, `ShipRoutePiece`, `ShipRouteSpeedProfile`, `ShipAvoidancePlanner`, `ShipRotationKinematics` |
| `Battle/Navigation/Spacing` | same | `ShipSpacingCoordinator`, `ShipSpacingBatch`, `ShipSpacingJob`, `ShipSpacingInput`, `ShipSpacingResult` |
| `Battle/Navigation/Formation` | same | `FormationLayout`, `SurroundFormation`, `FormationRow` |
| `Battle/Navigation/Diagnostics` | same | `ShipTangentFailureSnapshot` |
| `Battle/Navigation/Movement` *(open question 2)* | same | plan 05 `Components/Ship/Movement` (`ShipMoveComponent`, `ShipMoveModel`, `ShipMovementTweenPlayer`, `ShipPursuitFollower` …) — mirrors the approved Health example (components live in their feature folder) |
| `Core/Math` (plan 01) | `EmpireAtWar.Core` | `PlanarPoint`, `PlanarPointConversion` |
| `Battle/Map` (plan 14) | `EmpireAtWar.Battle.Map` | `MapObstacle`, `StationObstacle`, `IStationFacingService`, `StationFacingService`, `CenteredStationFacing` |
| `Battle/Map/Areas` (plan 14) | `EmpireAtWar.Battle.Map` | `BattleAreaService`, `IBattleAreaService`, `IBattleAreaWriter`, `BattleAreaLayer`, `ISpawnBlockerData`, `AsteroidSpawnBlockers`, `SpawnBlockerSource` (from `Components/FogOfWar`, plan 15), `OwnedCircle*` (from `Services/OwnedAreas`, plan 14 decides) |

- Dependency direction after the move: `Ship → Navigation → Map`, `Orders → Navigation`, `EnemyAi → Navigation`; no `Navigation → Ship` edge (cycle F2 removed).

### Rename map

| Old | New |
|---|---|
| `FormationModel` | `FormationLayout` |
| `BattleFormationModel` | `SurroundFormation` |
| `FormationPoint` | `PlanarPoint` |
| `FormationConversion` (`ToPoint`/`ToVector`) | `PlanarPointConversion` (method names kept) |
| `ShipDestinationRegistry.Version` (property) | `RefreshVersion()` |
| `Services/SpawnBlocking` folder | `Battle/Map/Areas` (types keep `BattleArea*` names) |
| namespace `EmpireAtWar.Services.ShipNavigation` (incl. test helpers declared in it) | `EmpireAtWar.Battle.Navigation` |
| nested `ShipNavigationCache.Request`, `ShipTangentFailureSnapshot.Corner` | keep (internal, nested; collisions were scan noise) |

### Splits (actor named)

- `IShipNavigationService` → ship-movement interface + `INavigationReachability` (spawning, Enemy AI). One class implements both; registration `AsImplementedInterfaces` unchanged.
- `ShipNavigationService` → service + `ShipDestinationSearch` (movement feel: candidate rings, behind-bow rules) + `NavigationContactFilter` (hull-span obstacle filter). Same actor; split for size and churn isolation.
- Optional: `ShipNavMesh` → + `NavMeshReachabilityQuery` (spawn overlay actor).
- No merges proposed. `SurroundFormation` stays apart from `FormationLayout` (AI tactics vs player orders, A4).

### Interfaces: add / move / delete (C6)

- Add: `INavigationReachability` (boundary: Spawning, EnemyAi).
- Delete: `IMapObstacleContactSource`, `IObstacleBoundsSource` (1 impl, no fakes); `IService` bases.
- Keep: `IShipNavigationService`, `IShipNavigationAgent`, `IShipSpacingAgent`, `IShipPlanRequester`, `IMapObstacleContactProvider`, `IShipPathGraph`, `IStationFacingService`, `IBattleAreaService`, `IBattleAreaWriter`, `ISpawnBlockerData`.
- Delete class: `FleetCommandService` (pending open question 1).

### Order of work (for synthesis)

1. Behaviour-neutral now: delete dead members (F8), guards (F9), unused `using VContainer`, `IMapObstacleContactSource`, `IObstacleBoundsSource`; split files (F12). Category `Navigation`.
2. Moves + namespaces: `SpawnBlocking`, `StationFacing`, `Obstacles` → `Battle/Map`; `Formation` → `Battle/Navigation/Formation`; `PlanarPoint` → `Core`.
3. After plan step 4a-2 / 4b / 4c settle: route-type move (+ movement component with plan 05), `IShipNavigationService` split, `ShipNavigationService` extraction, `Plan` signature change (F5) in one pass.

### Affected test fixtures (do not run here)

- `Navigation`: `ShipNavigationServiceTests`, `ShipNavMeshTests`, `ShipDestinationRegistryTests`, `ShipSpacingCoordinatorTests`, `ShipSpacingJobTests`, `ShipTangentRouteBuilderTests`, `ShipTangentCapturedGeometryTests`, `ShipTangentFailureSnapshotTests`, `NavigationGridCellsTests`, `NavigationOptimizationParityTests`, `FormationModelTests`, `BattleFormationModelTests`, `FleetCohesionTests`, `PaceClusterBuilderTests`, `ShipPursuitTests`, `ShipStopTests`, `ShipRotationKinematicsTests`, `ShipSpawnClearanceGridTests`, `StationFacingServiceTests`, `BattleAreaServiceTests`; helpers `ShipPathGrid`, `Navigation*Job`, `NavigationGridOracleSearch`, `NavigationRouteParityBuffers`, `Support/EmptyObstacles`.
- `ShipArchetypeRouteSweepTests`: explicit. Quick instance = `Navigation` with `--include-explicit true` only when authorized; **`NavigationExhaustive` never without an explicit user request.**
- `EnemyAi`: `EnemyUnitCommanderTests`, `EnemyDecisionSchedulingTests`, `EnemyPatrolMemoryTests`, `EnemyRecoveryAnchorTests`, `EnemySpotFacilityTests`, `EnemyStrengthRatingTests`, `EnemyStrikeFallbackPointTests`, `EnemyStructurePlacementServiceTests`, `ForceCompositionBuilderTests`, `HostileIntelModelTests`, `TeamAiPictureLostZoneTests` (`PlanarPoint` rename, fakes of `IMapObstacleContactProvider`, `IBattleAreaService`).
- `BattleInput`: `PlayerOrderInputHandlerTests`, `UnitActionsPresenterTests`, `UnitOrderModelTests`. `Economy`: `ReinforcementPreviewRotationTests`, `ReinforcementSpawnRuleTests`. `Capture`: `ReinforcementZonesSystemTests`. `Abilities`: `ShipAbilityFactoryTests`, `ShipAbilitySymmetryTests`. `GameFlow`: `UnitSaveTests`. `Ships`: `ShipSpawnPointsTests`. `Core`: `AuditSharedOperationsTests`, `SerializedReferenceTests`. `Composition`: `RealEntityCompositionTests`.

## Risks

- Active plan [[TODOs/Refactoring/Unit_Behaviour_And_Group_Navigation]] is editing `ShipNavigationService` (group token for 4a-2), `FormationModel` (4a-1 untangle), `ShipSpacingCoordinator` (4c keeps it for now) and `ShipMoveComponent` (pursuit follower trial). Structural waves 3 must wait for those steps; waves 1–2 are safe between steps.
- `MapObstacle` is a MonoBehaviour on map prefabs: move with Unity tooling so the script GUID stays; namespace change is safe for serialization.
- `InternalsVisibleTo("Assembly-CSharp-Editor")` lives in `Components/Weapon/WeaponTargetSelectionJob.cs`; nav tests use many `internal` types. Moving or deleting that file breaks nav tests → move the attribute to a `Core` `AssemblyInfo.cs`.
- `PlanarPoint` rename touches ~42 production + 20 test files; mechanical but wide. Not serialized.
- Behaviour must not change: idle units never move on their own; no follower change (dreadnought 3–5°/s turn rates). All proposals here are moves, renames, dead-code removal and interface splits.
- `Stopwatch` budget makes plans-per-frame machine-dependent; refactored tests must keep asserting limits and eventual completion (AGENTS scheduler rule).

## Open questions

1. `FleetCommandService` has been unregistered since 2026-11-15. Delete it (and the passive fleet-command path in `CombatModifiers`, plan 07), or bring it back through faction/ship data instead of hard-coded `Resolute`/`HomeOne`?
2. Move the ship movement component (`Components/Ship/Movement`) into `Battle/Navigation/Movement`, like Health components move into `Battle/Health`? Evidence: 9 of 15 recent navigation commits edit both. Alternative: keep it under `Battle/Entities/Ship` and move only the 5 route/kinematics types. Needs plan 05 agreement.
3. Station facing (home rotation, reinforcement facing): `Battle/Map` or `Battle/Economy` (reinforcement)?
4. Rename `FormationPoint` → `PlanarPoint` in `Core` (wide but mechanical), or keep the name?
5. Navigation uses `RadarContact` (Vision) as its obstacle shape and drops `IsShip` contacts. Add a nav-owned obstacle struct, or accept the coupling? Recommendation: accept for now (touches `ShipAvoidancePlanner` and Orders).
6. Remove the dead `Plan` params now, or together with the step 4a-2 group-token signature change? Recommendation: together.

## todo answers

- `grep -rniE "todo"` over all 6 folders: **0 markers** (no `// todo`, no `todo:review`). Nothing to answer.

## Not verified

- Serena not used; references checked with word-boundary grep plus manual reads of every call site listed. Multi-line class declarations were checked by hand (`ShipMoveComponent`).
- Diagram step (needs the Unity Editor) not done.
- F16 performance cost of rebuilding contacts per query: not measured.
- Plan queue holding an unregistered agent when a pooled ship is reused within one frame: reasoned from code, not tested.
- No tests run (analysis only).
- Plan 05, 14, 15 reviews are still `todo`; placements proposed for their types need their confirmation.
