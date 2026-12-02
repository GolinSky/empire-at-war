---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - follow-up
---
# Q2 Ships, Navigation, Structures — reworked questions

Parent: [[TODOs/Refactoring/Clean_Architecture_Review]]. Sources: [[TODOs/Refactoring/Clean_Architecture_Review/05_Ship]], [[TODOs/Refactoring/Clean_Architecture_Review/06_Navigation]], [[TODOs/Refactoring/Clean_Architecture_Review/10_Structures]], [[TODOs/Refactoring/Clean_Architecture_Review/14_Map_Capture]], [[TODOs/Refactoring/Clean_Architecture_Review/15_Vision]], [[TODOs/Refactoring/Unit_Behaviour_And_Group_Navigation]].
Analysis only, 2026-12-02, working tree at `9f1c7b852`. No source edits, no tests run. Paths are under `Assets/Scripts`. Counts are grep file counts unless stated.

## Resolved by source check

- **Arc-tracking motion mode has no live use.**
  - `usePursuitFollower` is declared `[SerializeField] … = true` (`Components/Ship/Movement/ShipMoveComponent.cs:82`). Grep of every `.prefab`, `.asset`, `.unity` under `Assets` → 0 hits. All 77 ship prefabs that hold `ShipMoveComponent` use the default → pursuit.
  - Runtime branches on the flag: `ShipMoveComponent.cs:243` (ctor arg), `:705` (brake-before-replan only when `!UsesPursuit`); `ShipMovementTweenPlayer.cs:24,88–90,103,109,116,200–218,287–289`.
  - Arc-only code: `TickRoute` body `ShipMovementTweenPlayer.cs:291–409`, `RebuildSpeedProfile` `:411`, `FindNextTurn` `:422`, arc tail of `PlayPath` `:209–218`, fields `_speedProfile`, `_profileTime`, `_isRecoveringHeading` (~150 lines).
  - Tests that still run arc mode (ctor default `usePursuit = false`): `ShipNavigationServiceTests` (21 of 22 `CreateReadyComponent` calls; helper `:1570`), `ShipRotationKinematicsTests` (9 constructions), `TitanShipTests:144`, `ShipEngineHardpointTests:33`. Only `ShipNavigationServiceTests:1422` uses pursuit.
  - Introduced by `32ac06ec3` (2026-12-01, "pure pursuit follower, no attack-move pull-back").
  - `ShipRouteSpeedProfile` stays: Navigation builds it for every plan (`ShipNavigationService.cs:241,297`) and the follower uses `SPEED_RAMP_TIME` (`ShipMovementTweenPlayer.cs:265`). Timing of the delete → question 6.
- **`RadarContact` → `ObstacleContact` (approved): exact files.**
  - Production 12 + declaration: `Components/Radar/RadarContact.cs`, `Components/Obstacles/MapObstacle.cs`, `StationObstacle.cs`, `Components/Ship/Movement/ShipAvoidancePlanner.cs`, `ShipMoveComponent.cs`, `Services/ShipNavigation/IShipPathGraph.cs`, `MapObstacleContactProvider.cs`, `ShipNavigationCache.cs`, `ShipNavigationService.cs`, `ShipNavMesh.cs`, `ShipRoutePlanner.cs`, `Services/UnitOrders/PaceClusterMergeService.cs`, `UnitOrderService.cs`.
  - Tests 11: `EnemyDecisionSchedulingTests`, `EnemyUnitCommanderTests`, `PaceClusterBuilderTests`, `ShipArchetypeRouteSweepTests`, `ShipAvoidancePlannerTests`, `ShipNavigationServiceTests`, `ShipNavMeshTests`, `ShipPathGrid`, `ShipTangentCapturedGeometryTests`, `ShipTangentRouteBuilderTests`, `Support/EmptyObstacles`.
  - Jobs/Burst: the struct is managed-side only. `ShipNavMesh` copies each contact into `NativeArray<float3>` (`ShipNavMesh.cs:44–60`); no job struct holds `RadarContact`. Rename = move only; native layout, scheduling and call count unchanged.
- **Unused `Plan` parameters (approved): exact scope.**
  - `IShipNavigationService.Plan(… obstacleContacts, heightTolerance …)` (`ShipNavigationService.cs:110–120`). Both production callers pass `Array.Empty<RadarContact>()` and `HEIGHT_TOLERANCE` 0.5 (`ShipMoveComponent.cs:647–650,657–660`). Guard `:212–214` exists only for this parameter.
  - Test cost: 14 test calls; 13 pass empty contacts. `ShipNavigationServiceTests:750,764` and helper `:1544` pass real contacts → rewrite them to feed obstacles through a fake `IMapObstacleContactProvider`. Fake `RecordingShipNavigationService` (`:1848`) changes signature.
  - Not job code; the contacts reach Burst only as `float3` via `ShipNavMesh`.
  - Link to [[TODOs/Refactoring/Unit_Behaviour_And_Group_Navigation]] step 4a-2: plan 06 said "change the signature once, with the group token". Step 4a-2 is now parked ("Shared route parked unless splits show in game", battle 16:01). **Recommendation:** remove the two parameters in the Navigation move wave; do not wait for 4a-2.
- **`PaceCluster*` types and users.**
  - `PaceCluster` (`Entities/BaseEntity/Orders/PaceCluster.cs`, 424 lines): facades `IMoveFacade`, `IAttackFacade`, `IAttackMoveFacade`, `IHardPointAttackFacade`, `StationaryAttackFacade`; `ShipOrderFacade`, `ShipOrderRunner`, `SquadronOrderFacade`, `Squadron`, `UnitOrderService`, `PaceClusterMergeService`.
  - `PaceClusterBuilder` (109): `UnitOrderService`, `PaceClusterMergeService`. `PaceMemberCandidate` (20): `PaceClusterBuilder`, `UnitOrderService`. `PaceClusterTuning` (91, constants + struct): `PaceCluster`, `PaceClusterBuilder`, `ShipOrderRunner`, `PaceClusterMergeService`, `UnitOrderSettings` (15 serialized defaults, `:22–36`).
  - `MovePace` is **not** a pace-cluster helper: a command enum used by orders, AI and network serialization (10 files) → stays with Orders.
  - `PaceClusterMergeService` lives in `Services/UnitOrders`, not Navigation; it reads `UnitOrderSettings` and `IMapObstacleContactProvider`. No job/Burst code in any pace file. Placement conflict → question 9.
- **`OwnedCircleSet` is not one shared snapshot.** Four independent instances: `VisionService.cs:15` (vision sources) and `BattleAreaService.cs:11` (3 layers). They hold different circles, so no per-frame work is duplicated between them. Details in question 8.
- **Ships are never pooled.** `IPooledEntityEvents` is implemented only by `Squadron`. `Ship.OnRelease` therefore means "died", never "returned to pool" (question 2).
- **Giving MiningFacility a kind facade changes no rule.** Every `IStructureKindFacade` reader tests for `DefendPlatform`, `SpaceStation` or `SecondStation` only: `WeaponComponent.cs:598,1279` → `SiegeDamage.IsEligibleTarget` (`MiningFacility` → false, multiplier 1); `ShipThreatSense.cs:62`; `EnemyZoneObjectiveCollector.cs:322,385,414`; `EnemyStrategicContextBuilder.cs:1308,3252,3323,3812`; `EnemyAttackTaskForce.cs:45` → `ForceComposition.DamageRates:240` treats `MiningFacility` like `null`.

## Questions for the user

### 1. Keep the ship list service, or find ships through the entity locator?

**Today:**
- `IShipService` (`Services/Ship/ShipService.cs:10–24`): `Ships`, `ShipAdded`, `ShipRemoved`, `Add`, `Remove`, `AddShipStrength`. `IShipEntity` (`Entities/Ship/Ship.cs:36–44`): `Owner`, `WorldPosition`, `NavigationRadius`, `NavigationSpeed`, `EntityId`, `CurrentOrder`.
- 14 production users. Events: `EnemyUnitCommander.cs:374–375` (wake AI), `MatchAnalyticsTracker.cs:64,113` (ships lost/destroyed). Iteration with typed values: AI 9 files (229 `IShipEntity` uses in `Services/Enemy`, many as dictionary/set keys), `CaptureSitesSystem.cs:369`, `CaptureStrengthSampler.cs:113`, `BattleVictoryService.cs:139`, `AllyAiMarkerSource.cs:132`, `SurvivalWaveAnalytics.cs:63`.
- Timing differs from the locator: a ship leaves the list at death (`Ship.cs:236`); it leaves `IEntityLocator` only at scope teardown, after the death delay (`Entity.cs:75`). Ships join the list before the locator (`EnemyStrategicContextBuilder.cs:3377` comment).
- No job, Burst or native code reads the list. AI runs in scheduled decision cycles, the capture sampler every 0.25 s.

**Why it matters:**
- Real duplicates: add/remove events (but with different timing); `BattleVictoryService` counts ships twice, once from the list (`:139–144`) and once from the locator with `IsShip()` (`:146–155`); `AddShipStrength` is capture logic in the ship service (already planned to move into `CaptureStrengthSampler`).
- The locator is no cheaper: `Entities` holds every ship, squadron and structure; `IsShip()` and each of the 4 values is a `TryGetFacade` linear scan over ~20 facades per ship (`Entity.cs:84–98`). The list gives the same values in one interface call. AI already re-looks up each ship by id (`EnemyUnitCommander.cs:479`, `EnemyStrategicContextBuilder.cs:1483,1502,1756`).

**Options:**
- **A — keep the list, trim it.** Split `IShipEntity`/`IShipService` into own files, drop `IService`, move `AddShipStrength` to the sampler (approved). Cost: 3 files. Risk: none. Move only.
- **B — delete the list, use `IEntityLocator` + facades.** Benefit: one registry. Cost: 14 files, 229 AI references, analytics needs a per-entity death subscription, AI and analytics see dead ships until teardown. Risk: AI timing and loss counts change. Behaviour change. No jobs touched.
- **C — keep the list; also fix the double ship count in `BattleVictoryService`** (count from one source). Cost: 1 file + `BattleVictoryServiceTests`. Behaviour change only if the two counts ever differ (dead ships inside the death delay).

**Recommendation:** A — the list is a cheap, typed, death-timed view the locator cannot give without extra scans; C can follow as its own small item.

**Decision needed:** A, B or C?

### 2. Ship death: replace `Ship.OnRelease` with the health death event?

**Today:**
- Declared `Ship.cs:80` as `event Action<ShipType> OnRelease`. Raised at `Ship.cs:240` only on death (`HealthModel.OnDestroy` → `HandleDestroyed`), after components are released, the Dead layer is set and the ship leaves `IShipService`, and only if `gameObject.activeInHierarchy`. Not raised on scope teardown (`LateDispose` → `Release(false)`).
- Subscribers (all want "this ship died, free its slot"; each already knows the type): `EnemyFactionController.cs:942` (AI unit limit), `CheatService.cs:124` and `ShipReinforcementPlacement.cs:64` (reinforcement capacity), `ReinforcementSaveSource.cs:76` (capacity after restore, via concrete `BattleRestoreContext.Ships`).
- Same event elsewhere: `MiningFacility.OnRelease` (`:135`) and `DefendPlatform.OnRelease` (`:143`) raised inside `Release(true)`; `SpaceStation.Destroyed` raised after release (`:121–124`); `Squadron.Released` (`:920`) fires on **every** release (death, stow, scope end) and is cleared on respawn (`:259`); `IHealthModelObserver.OnDestroy` (`HealthModel.cs:306,324`) fires on damage death and `Kill()`.
- You approved "structure factories return `IEntity` and use health events and facades".

**Why it matters:**
- Callers hold the concrete `Ship` only for this event; `ShipFactory` returning `Ship` keeps EnemyAi, Cheats, Reinforcement and Saves tied to the entity class.

**Options:**
- **A — keep `OnRelease`.** No cost. Move only.
- **B — same as structures:** `ShipFactory.Create` returns `IEntity`; the 4 subscribers use `entity.HealthModel.OnDestroy` and capture the type they already have. Cost: `ShipFactory`, 4 subscriber files, `BattleRestoreContext.Ships`, `PlayerFactoryLookup`; tests `CheatServiceTests`, `EnemyFactionControllerLifecycleTests`, `ReinforcementInteractionTests`, `BattleSaveServiceTests`. Behaviour change in one edge: today a ship that dies while inactive never frees its slot; with B it does.
- **C — rename only:** `OnRelease` → `Destroyed`, keep the concrete return. Cost: 5 files. Move/rename only.

**Recommendation:** B — it matches the approved structure contract and the edge case it changes is a likely capacity leak today.

**Decision needed:** A, B or C?

### 3. Ship movement component: stay with the ship, or move into Navigation?

**Today:**
- `Components/Ship/Movement` holds 16 types; `ShipMoveComponent` is a MonoBehaviour on 77 ship prefabs. It uses ship-side services (`Services/Ship` scheduler, `ShipSpawnClearance`, `ShipType`) plus Vision, Combat, Weapon, Radar (`ShipMoveComponent.cs:1–25`).
- Navigation uses 5 movement types: `ShipRoute`, `ShipRoutePiece`, `ShipRouteSpeedProfile`, `ShipRotationKinematics`, `ShipAvoidancePlanner` (`ShipNavigationService`, `ShipRoutePlanner`, `ShipTangentRouteBuilder`, `ShipRouteGeometry`, `ShipTangentRouteJob`). That is the folder cycle.
- `ShipRoutePiece` is an unmanaged struct inside the Burst job: `NativeList<ShipRoutePiece> Pieces` (`ShipTangentRouteJob.cs:24`).
- Re-measured co-change (git, `--name-only`): last 30 Navigation commits → 14 also touch Movement; last 30 Movement commits → 9 touch Navigation. Of the 14 shared commits, 12 touch `ShipMoveComponent` (11) or `ShipMovementTweenPlayer` (5); top Navigation partners: `ShipSpacingJob` 6, `ShipTangentRouteBuilder` 5, `ShipNavigationService` 5. Last 30 Movement commits → 20 also touch `Entities/Ship` (orders, states), 14 of them without Navigation.

**Why it matters:**
- The cycle is real; the co-change mostly runs through the component's settle/plan calls, not through the route types.

**Options:**
- **A — keep the component in Ships; move only the 5 route/kinematics types to Navigation.** Direction becomes Ships → Navigation only. Files: 5 plain C# files + `.meta`; no prefab impact. Burst: `ShipRoutePiece` changes namespace only; layout, job and schedule unchanged; re-check Burst compile after the move. Of the 14 shared commits, only 1 (`7220b4f6e`) would have stayed in one folder. Move only.
- **B — move the whole Movement folder to Navigation.** Removes Navigation↔Movement crossings (9 of 30) but adds Navigation → Ships/Spawning/Vision/Combat/Weapon edges and makes the 20-of-30 Movement↔ship-orders crossings cross features. Files: 16 + `.meta`; 77 prefabs keep the script GUID; `EntityBindings.ShipMove`, `ShipInstaller` and 10 states reference it. Move only; jobs as in A.
- **C — keep everything as is.** Keeps the cycle. No cost.

**Recommendation:** A — it removes the cycle without moving a ship component out of the ship's lifecycle; B moves more files and creates more cross-feature commits than it removes.

**Decision needed:** A, B or C?

### 4. Where does the "spawn facing" code live?

**Today:**
- Station placement: stations spawn with `Quaternion.identity` (`SpaceStationFactory.cs:48`) at `IMapModelObserver.GetStationPosition` (`PlayerService.cs:45`, `EnemyService.cs:62`). `StationFacing` is not involved; its class comment "every station … faces the map center" (`StationFacingService.cs:17`) is wrong.
- Home rotation `GetRotation(owner)` (`StationFacingService.cs:71–92`): from map bounds centre and the owner's station position (Map data only). Consumers: ship spawn heading when no rotation is given (`ShipMoveComponent.cs:250`; AI `EnemyFactionController.cs:847`, cheats `CheatService.cs:118`, `PlayerFactoryLookup.cs:35`); hull footprint for clearance and landing (`ShipSpawnClearance.cs:81,116,130` → `ReinforcementSpawnRule.cs:54,69`, `EdgeSpawnPoints.cs:56`, `ShipSpawnPoints.cs:65,321`); default preview rotation (`ReinforcementPreviewFactory.cs:22`).
- Reinforcement facing `GetEnemyFacing(owner, position)` (`:33–69`): toward the nearest hostile station, chosen once per owner (Map + `IPlayerRoster`). Consumer: `ReinforcementPreviewFactory.cs:32` → `GetAutoFacing` in 3 placements → `ReinforcementService.cs:412,435,438` (player can turn it).
- Mode picks the rule: Skirmish/Simulation/Tutorial register `StationFacingService`; Survival registers `CenteredStationFacing` (identity).

**Why it matters:**
- Today's folder (`Services/StationFacing`) is fine functionally. The open point is only the target folder: the values are computed from map data and consumed by ship spawning and reinforcement.

**Options:**
- **A — keep as its own small service** (`Battle/StationFacing` or unchanged path). Move only.
- **B — `Battle/Map`.** Inputs are all Map; both consumers already depend on Map → no new edge. Files: 2 + `StationFacingServiceTests`, `ReinforcementPreviewRotationTests` usings. Move only.
- **C — split:** home rotation to Ships/Spawning, enemy facing to Reinforcement. Adds a second interface and a second Survival registration; both halves still read Map. Move only, more files.

**Recommendation:** B — computed from map layout, read by two features that already depend on Map.

**Decision needed:** A, B or C?

### 5. Rename `StationFacingService`? It never rotates a station.

**Today:**
- Name and comment say stations; code orients spawned ships, ship footprints and reinforcement previews (question 4 evidence).

**Why it matters:**
- The name sends readers to station code. No runtime cost.

**Options:**
- **A — keep the name; fix the class comment.** 1 line.
- **B — rename** to `SpawnFacingService` / `ISpawnFacing`, `CenteredStationFacing` → `CenteredSpawnFacing`. Cost: 2 classes, 1 interface, 4 mode registrations, 3 consumers, 2 test fixtures + fakes. Rename only (plain C#, no serialization).

**Recommendation:** B — the name is wrong today; cost is mechanical.

**Decision needed:** A or B?

### 6. Delete the old arc-tracking motion mode now, or after the pursuit trial is accepted?

**Today:**
- No live use (see Resolved). The pursuit follower is still an in-game trial ("in-game check pending" in [[TODOs/Refactoring/Unit_Behaviour_And_Group_Navigation]] step 5). `usePursuitFollower` is the only rollback switch.

**Why it matters:**
- ~150 dead lines in a 509-line class and two motion paths to keep in mind. ~33 test sites exercise only the dead path.

**Options:**
- **A — keep both modes.** No cost.
- **B — delete now.** Remove the field, `UsesPursuit`, arc branches; move the 4 arc-mode test fixtures to pursuit or delete arc-only assertions. Game behaviour unchanged; test expectations change. Loses the rollback switch.
- **C — delete right after you accept the pursuit trial in game.** Same work as B, later.

**Recommendation:** C — the game already runs pursuit everywhere, but the switch is the cheap rollback while the trial is open.

**Decision needed:** A, B or C?

### 7. One "what is this structure" facade for loss reporting

**Today:**
- `BattleLossTracker.cs:115–135`: ships and squadrons via `IUnitTypeFacade` (`UnitTypeId`: ship or squadron type); structures via `IStructureSaveFacade.Kind` + `TypeId`, plus `IStationLevelFacade` for stations.
- `IStructureSaveFacade` (save + network hook) is read for `Kind`/`TypeId` only by the tracker; Saves and Networking call only `Capture`, `CaptureHealth`, `RestoreHealth`, `ApplyReplicaHealth` (`UnitSaveService.cs:55,85`, `HostTickReplicator.cs:207`, `NetworkTickService.cs:105`, `ReplicaEntitySpawner.cs:47,90`).
- `IStructureKindFacade` (gameplay kind, no type id) is registered on Station and Platform, **not** on MiningFacility (`MiningFacilityInstaller.cs:47` registers only the save facade). Readers: Weapon, `ShipThreatSense`, EnemyAi (see Resolved).
- `IUnitTypeFacade`: 29 production files; `UnitTypeId` has only Ship/Squadron categories (`Entities/Units/UnitTypeId.cs`).

**Why it matters:**
- Loss stats depend on the persistence hook; a save-format change could break end-game stats. Mining has no gameplay identity at all.

**Options:**
- **A — keep.** No cost.
- **B — `IStructureKindFacade` gains `int TypeId`; register it on MiningFacility; tracker reads it; `IStructureSaveFacade` drops `Kind`/`TypeId` from its interface** (the class keeps them for `Capture`). Cost: 5 production files (facade + impl, 3 installers, tracker) + fakes in `EnemyUnitCommanderTests`; `EndGameLossCatalogTests`, `BattleSaveRepositoryTests` re-run. No rule changes (Resolved). Move only.
- **C — extend `UnitTypeId` with structure categories so `IUnitTypeFacade` covers every entity.** Cost: `UnitTypeId` semantics (`IsShip`/`IsSquadron` callers in 29 files, saves). Risk: high. Behaviour change risk.

**Recommendation:** B — smallest change that gives save and loss reporting separate owners and closes the Mining gap.

**Decision needed:** A, B or C?

### 8. Where do `OwnedCircle` / `OwnedCircleSet` live?

**Today:**
- `Services/OwnedAreas` (2 files, 142 lines). `OwnedCircleSet` = circles keyed by `Transform`; lazy per-frame snapshot per (team, allied) filter built on first query (`OwnedCircleSet.cs:78–103`, `Time.frameCount`). Managed `List<Vector3>`; no native or job data.
- Writers: `IVisionService.Register` (5 vision writers) and `IBattleAreaWriter.Register` (station, capture sites, relays, asteroids, gravity well). Instances: `VisionService.cs:15` (1), `BattleAreaService.cs:11` (3 layers).
- Readers of raw circles: `FogOfWarSystem.cs:169`, `MiniMapFogMask.cs:94`, `SpawnAreaOverlay.cs:186` (via `IVisionService.Sources`); `SpawnAreaOverlay.cs:198,237`, `PlayerOrderInputHandler.cs:315` (via `IBattleAreaService.Get`).
- Only Vision-specific piece: `AnyIntersects` calls `VisionHullGeometry.IntersectsCircle` (`:72`); plan 15 F4 already moves that function to `PlanarGeometry`.
- `IMapBoundsListener` is unrelated: Map → fog renderer bounds (`MapLayoutView.cs:166` → `FogOfWarSystem`). No option changes it.

**Why it matters:**
- Only the cycle `OwnedAreas → Vision → OwnedAreas` (via `VisionHullGeometry`) is a real cost, and the geometry move removes it in every option. A shared snapshot would save nothing: the 4 sets hold different circles.

**Options:**
- **A — keep a small shared folder** (`Battle/OwnedAreas`). Edges: Vision → OwnedAreas, Map/Areas → OwnedAreas. Move only.
- **B — `Battle/Vision`.** Map/Areas → Vision; Map already depends on Vision (sites and zones register vision) → no new feature edge. Move only.
- **C — `Battle/Map/Areas`.** 3 of 4 instances live there; adds Vision → Map at the Vision root (today only the fog sub-folder touches Map). Move only.

**Recommendation:** B — no new feature dependency, matches plan 14.

**Decision needed:** A, B or C?

### 9. Pace-cluster types: next to the merge service in Orders, or all of them in Navigation?

**Today:**
- Your decision: "Place `PaceCluster*` with Navigation, alongside `PaceClusterMergeService`". Source: the merge service is in `Services/UnitOrders` (namespace Orders), not Navigation, and reads `UnitOrderSettings` (Orders asset with 15 pace tuning fields).
- Pace types are used by Orders (`UnitOrderService`), entity order facades, `ShipOrderRunner`, `Squadron`; none by Navigation code.
- Behaviour plan step 4c may delete `PaceCluster` later ("stay (working)" for now).

**Why it matters:**
- Putting them in Navigation means Navigation → Orders (`UnitOrderSettings`) unless the merge service takes `PaceClusterTuning` instead.

**Options:**
- **A — all 4 pace types + merge service in Orders** (`Battle/Orders`). Pace stays next to its merge service and settings. Move only.
- **B — all 4 pace types + merge service in Navigation;** merge service receives `PaceClusterTuning` instead of `UnitOrderSettings`. Cost: 6 files + registration in `SkirmishScope`; `PaceClusterBuilderTests`, `PaceClusterTests`. Move + one constructor change (no behaviour change).
- **C — leave in `Entities/BaseEntity/Orders`** until step 4c decides whether pace survives.

**Recommendation:** A — it keeps your rule "next to the merge service" with no new dependency.

**Decision needed:** A, B or C?

## Still unknown

- Whether a ship can die while its GameObject is inactive (the `activeInHierarchy` gate, `Ship.cs:238`). Establish: search for code that deactivates ship roots during battle, or log `OnDestroy` vs `OnRelease` counts in one battle.
- Real cost of locator-based ship queries: number of facades per ship at runtime and AI decision-cycle time. Establish: Profiler capture of `EnemyUnitCommander` cycles, or count `_facades.Count` in a composition test.
- Whether `ShipArchetypeRouteSweepTests` and `ShipRouteTests` depend on `ShipRouteSpeedProfile` durations beyond the follower's ramp constant (they construct it, `:153`). Establish: read both fixtures before any profile cleanup.
- Whether `ShipRotationKinematicsTests` assertions are arc-specific or hold for pursuit. Establish: run the fixture with `usePursuit: true` once question 6 is decided.
- Not run: no tests, no Editor, no Serena (grep + reads only).
