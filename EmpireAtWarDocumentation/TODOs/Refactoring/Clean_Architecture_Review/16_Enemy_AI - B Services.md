---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 16 Enemy AI — B: `Services/Enemy`

Parent: [[TODOs/Refactoring/Clean_Architecture_Review/16_Enemy_AI]] · Half A: [[TODOs/Refactoring/Clean_Architecture_Review/16_Enemy_AI - A EnemyFaction]] · Inventory: [[TODOs/Refactoring/Clean_Architecture_Review/16_Enemy_AI - B Services Inventory]].

Analysis only. No source edits, no tests run, no Play Mode. Line numbers = 2026-12-02 working tree.

## Scope

- `Assets/Scripts/Services/Enemy`: 72 files, 19,633 lines, 76 top-level types (4 files hold 2 types: `EnemyService.cs`, `EnemyUnitCommander.cs` ×3, `EnemyStrategicContextBuilder.cs`).
- Every file read; the 9 largest read completely.
- No `todo` comment in this half (grep `-i todo`: 0 hits).
- References: whole-word grep over `Assets/Scripts` (Serena not used). Co-change: `git log` over 234 commits that touched this folder.

## Lead verdicts

| First-pass lead (plan 16) | Verdict | Evidence |
|---|---|---|
| Near-leaf: only Composition and Orders depend on it | **Changed** | 19 production files outside the two AI folders name `Services.Enemy`: Composition 5, TacticalMarkers 3 (`AllyAi*`), ShipSpawning 2, Ship 2, Faction, BattleService, CaptureSites, Economy, ReinforcementZones, Saves, ShipAbilities. 8 of them are Battle → EnemyAi edges (Contracts) |
| Split between the two folders has no rule | **Confirmed** | 112 of 234 commits that touched `Services/Enemy` also touched `Entities/EnemyFaction` (48 %). Decision models live in A, their only callers in B |
| Oversized files | **Confirmed** | 4,028 / 1,970 / 1,541 / 1,354 / 819 / 760 / 703. `EnemyProductionStrategy` grew 1,956 → 1,970 (`fea0d9827`, 2026-12-02) |
| AI issues the same commands through the same order path | **Changed** | Ships: same `IUnitOrderService` as the human, but not through `IPlayerCommandSink`. Wings, abilities, super weapons, scuttle, site construction: separate paths (How the AI acts) |
| File IO in `EnemyAiTelemetry`, `ShipOrderTelemetry`; `Debug.Log` in production strategy | **Confirmed, wider** | 5 unguarded `Debug.Log` in release: `EnemyProductionStrategy.cs:543,1311`, `EnemySuperWeaponController.cs:153,186`, `EnemyUnitCommander.cs:747`. `EnemyAiTelemetry` writes in release by design (compact mode) |
| One vocabulary for `Controller`, `Commander`, `Executor`… | **Confirmed** | 14 role suffixes in this half (Proposal) |
| Dreadnought turn rates / ships ignore squadrons | **Kept** | No proposal here changes ship movement or targeting |

## Pipeline

```
EnemyAiScheduler.Tick (battle scope, every frame, 2 ms budget, starvation ×2)
  ├─ EnemyUnitCommander.RunScheduledUnit   every DecisionInterval (Easy 4 s … UltraHard 0.5 s) + stagger
  │    BeginDecisionCycle: EnemyPatrolService.Sample → AssessStation (root builder) → EnemyPatrolShipController.Select
  │                        → EnemyShipTaskGroupPlanner.Reconcile
  │    one EnemyShipTaskGroup per call (HasPendingSubWork = cycle in progress → runs every frame until done):
  │        EnemyStrategicContextBuilder.Build → EnemyStrategicDecisionModel.Evaluate (A) ×2 → requests (markers, ally,
  │        armada, zone strike) → EnemyStrikeCycleAssessor → EnemyTaskForceExecutor → AiOrderDeduplicator → IUnitOrderService
  │    FinishDecisionCycle: publish LastSnapshot → EnemyZoneAllocator via planner.Allocate → scuttle → reservations
  ├─ EnemySquadronCommander.RunPeriodicPass every 3 s (all difficulties): Decide → ISquadron / facade orders
  └─ EnemyProductionStrategy.RunScheduledProduction every max(1 s, 2 × DecisionInterval), no stagger
       → IEnemyPurchaseProcessor (EnemyFactionController, A)

Outside the scheduler (own timers, every frame Tick):
  TeamHostileIntelService.Tick            1 s scan: AiWorldSnapshot + IVisionService → HostileIntelModel (battle scope)
  EnemySiteConstructionController.Tick    3 s ITimer → ICaptureSiteConstruction
  EnemySuperWeaponController.Tick         5 s timer + charge countdown every frame → EconomyModel, ISuperWeaponFireService
  EnemyShipAbilityController.Tick         DecisionInterval + stagger; 4 casters per frame → AutoPowerDecider → ShipAbilityService
  EnemyFactionController.Tick (A)         build queue, landing, deployment
Lazy per frame: AiWorldSnapshot.EnsureCurrent, TeamAiPicture.EnsureRefreshed (frame-stamped on first read)
Telemetry: EnemyAiTelemetry (static) from ~25 call sites; ShipOrderTelemetry scopes around every AI order
```

- Every frame: scheduler, intel scan check, site/super-weapon/ability timers, `EnemyService.Tick` (release-version poll), two diagnostics `Tick`s (dev only).
- On slots: ship cycle, wing pass, production. 4 periodic workers bypass the scheduler budget (intel, site construction, super weapons, abilities) → **F7**.
- Three clocks: `Time.time` (≈45 call sites), `BattleClock.CurrentElapsed` (production, sites, placement), scheduler `_battleClock` (its own `deltaTime` sum).

## Large class breakdowns

### `EnemyStrategicContextBuilder` (4,028)

**What it builds, for whom**

| Output | Consumer |
|---|---|
| `EnemyStrategicSnapshot` (37 fields) | `EnemyStrategicDecisionModel` (A) |
| `EnemyStrategicContext` (targets, forces per ship/target, points, `Func` hooks) | `EnemyTaskForceExecutor`, `EnemyStrikeCycleAssessor`, telemetry, `AllyAiMarkerSource/Emitter` |
| Pool zones (`CollectPoolZones`, staging/hold-back/gather points) | `EnemyShipTaskGroupPlanner` → `EnemyZoneAllocator` |
| Team requests as fake `TacticalMarker` (ids −100, −200, −300) | `EnemyShipTaskGroup` |
| `IEnemyStrikeSituation` answers | `EnemyStrikeCycleAssessor` |
| Player flags (`StationCritical`, `TeamStationPressure`, `LateGameSituation`, armada copy, rally safety, deployment threats) | `EnemyUnitCommander` → `IEnemyAiStateProvider` → production, `EnemyFactionController` |

**Member groups (file lines)**

| Lines | Group | Size | Independent? |
|---|---|---|---|
| 43–171 | `EnemyStrategicContext` DTO | 130 | yes → own file |
| 173–494 | fields, 40 constants, profiler markers | 320 | — |
| 495–630 | root ctor + copy ctor (`_root`), trade ledgers, `CreateGroupBuilder` | 135 | player vs group state seam |
| 638–826 | pool zones for the allocator, staging, centre detour | 190 | yes (needs zone collector, hold assessor) |
| 829–915 | home, own stations, outer zone, reservations | 85 | shared queries |
| 928–1001 | ally defense request | 75 | yes (cooperation) |
| 1007–1050 | root-shared flags (`_root._lateGameSituation` …) | 45 | player-level |
| 1052–1335 | armada response, reach rating, zone strike, last stand | 285 | yes (team requests) |
| 1335–1430 | armada situation, reach collection, reinforcement credits | 95 | player-level |
| 1436–1466 | `AssessStation` (root, once per cycle) | 30 | player-level |
| 1468–1824 | `Build` (one 356-line method) | 356 | assembler |
| 1830–2150 | targets: local threat, last stand, raid, defended, focus enemy, known ship, ion cost | 320 | yes |
| 2153–2520 | capture objective selection (`SelectCaptureObjective` 186 lines) + telemetry | 370 | yes (commitment state) |
| 2522–2745 | route/objective safety, detours, static defenses | 225 | yes (needs own forces) |
| 2752–2810 | hostile economy pressure, unseen fleet | 60 | sensing |
| 2812–2974 | zone majority, withdraw point, cut-off | 160 | yes |
| 2980–3057 | strength mark, scuttle choice | 80 | yes |
| 3060–3331 | team assault staging, human-ally siege latch, assault target | 270 | yes (team) |
| 3333–3540 | recovery update, local forces, deaths, fight ledger | 210 | group-level |
| 3542–3700 | `IEnemyStrikeSituation` implementation | 160 | yes |
| 3722–3930 | base threat, team asset threats, attacker reveal, own base | 210 | player-level |
| 3934–4026 | nearby force helpers | 90 | shared helpers |

**Actors / reasons to change** (83 commits): hit-and-run (`64c24bd33`), end-game assault (`9cb38555a`, `146e31811`), ally help (`fd7896e36`), allocation perf (`b090c7cb4`), facade move (`753b7ddf0`), WIP (`8aa5e460f`, `cffa2cbe1`). At least 5 reasons: fleet behaviour, team cooperation, economy estimate, sensing/perf, diagnostics.

**Duplication**

- 4-angle "clear point" sampling copied in `IsObjectiveSafe` (2551–2565) and `IsDestinationReachable` (2598–2612), plus the ion-cost check in both.
- `IsCloaked() && IsVisible` pairs ×6 (plan 15 F6): `FindLocalThreat`, `FindLastStandTarget`, `FindClosestKnownShip`, `FindStationAttacker`, `BuildBaseThreat`, `AddTeamAssetThreats`.
- "hostile sighting with confidence > 0" loop ≈ 20× here; `TeamAiPicture.ConfidentSightings` exists but is used only in some places.
- `PlanarDistance` private copy in 12 files of this folder; `Utils/Math/PlanarGeometry.Distance` already exists.

**Hidden side effects of "Build"** (why it is not a builder): writes `TeamAiCooperation` (`RequestDefense`, `PublishStrike`, `FocusEnemy`, `RequestZoneStrike`, `JoinAssault`), writes team intel (`RevealStationAttackers`, `RememberStructure`), updates `EnemyStationPressureTracker` and the recovery latch, records telemetry.

**Split proposal** (actor = AI designer unless named)

| New class | From | ~Lines | Notes |
|---|---|---|---|
| `EnemyStrategicContext` | 43–171 | 130 | own file |
| `EnemyFleetSituation` (player-level, one per AI) | 1007–1050, 1335–1466, 3722–3930, trade ledgers, zone caution/hold | 450 | replaces `_root` + copy ctor; one instance shared by group builders |
| `EnemyTeamRequestPlanner` | 928–1001, 1052–1335, 3060–3331 | 600 | actor: team play; the only writer of `TeamAiCooperation` |
| `EnemyPoolZoneBuilder` | 638–915 | 270 | planner-only |
| `EnemyTargetFinder` | 1830–2150 | 320 | |
| `EnemyCapturePlanner` | 2153–2520 | 380 | |
| `EnemyRouteSafety` | 2522–2745, 2812–2974 | 360 | merge the duplicated clear-point check |
| `EnemyStrikeSituation` (implements `IEnemyStrikeSituation`) | 3542–3700 | 160 | |
| `EnemyLocalFightBuilder` | 3333–3540 | 210 | group-level |
| `EnemyNearbyForces` (static) | 3934–4026 + collector statics | 180 | joins `EnemyZoneObjectiveCollector` statics |
| `EnemyStrategicContextBuilder` (assembler) | 1468–1824 + 2752–3057 | ~550 | no team writes |

### `EnemyProductionStrategy` (1,970)

| Lines | Group |
|---|---|
| 142–235 | ctor (22 deps), schedule registration, tick |
| 237–580 | `EvaluateProduction`: 343-line ladder (patrol wing → hero → ally siege → mining → defense → critical ship → plan → counter → fallback → fitting swap → reserves → second station → throttles → category request → purchase → surplus → interceptor) |
| 586–651 | second station + its level |
| 653–735 | capacity, reserve, losses, reserved counts |
| 763–899 | counter-unit candidates |
| 901–1094 | ship selection, critical defender, arrival time |
| 1103–1292 | wing room, saving, surplus, tier floor, hangar wings |
| 1298–1444 | extras: scout, patrol wing, ally siege platform, hero wing/ship |
| 1451–1631 | fleet-plan adapter + nested `FleetUnitStatus` |
| 1639–1837 | wing selection, parallel interceptor, platform selection and tiers |
| 1843–1968 | research, shared helpers (`CanReserve`, `IsAvailable`, `IsAffordable`) |

- Actors (89 commits): AI production designer (`fb97a0e64`, `fea0d9827`, `d36c9bb5b`), human production rules (`fc774bb4c` "human build rules", W69 `PlayerFactionModel.GetQueueLimit` at :1938), economy balance.
- Split: `EnemyPurchaseRules` (~120; `CanReserve`/limits; later the shared `PurchaseLimits` of plan 13) · `EnemyShipPicker` (~400) · `EnemyWingPicker` (~150) · `EnemyStructurePicker` (~250; mining, platforms, second station, ally siege) · `EnemyResearchPicker` (~90) · `EnemyFleetPlanPicker` (~200) · `EnemyProductionPlanner` (ladder ~450, extras ~180 inline).

### `EnemyTaskForceExecutor` (1,541)

| Lines | Group |
|---|---|
| 116–278 | ctor (builds its own `AiOrderDeduplicator`), `CanAssemble`, `Execute` dispatch + memory reset |
| 284–429 | strike-cycle orders, transit + detour, rear approach |
| 465–695 | local fight, site guard, station defense (`ExecuteDefense` 132 lines), interceptors |
| 697–915 | capture (`ExecuteCapture` 155 lines), escorts, hold points |
| 919–1037 | marker orders, rally, retreat |
| 1046–1431 | attack/hunt (125), strike attack, focus-fire limit, overflow, carrier stand-off, battle slots |
| 1445–1539 | body split, stragglers, guard support, stop/hold |

- Split: `EnemyDefenseOrders` (~220) · `EnemyCaptureOrders` (~230) · `EnemyStrikeOrders` (~380) · `EnemyBodyCohesion` (~150) · `EnemyTaskForceCommander` dispatcher (~350). Shared per-ship memory (`_assignedShips`, `_holdPoints`, `_rallyAnchors`, `_strikeTargets` …) → one `TaskForceMemory` object; that is the main split risk.
- Changes ride with ship-movement fixes (`7b22a72e0` touched executor + movement + squadrons).

### `EnemySquadronCommander` (1,354)

- Groups: lifecycle/pass 209–356 · scout 360–465 · order dispatch `IssueOrder` 480–567 · threats/escorts 577–700 · capture targets + wing groups 702–945 · bombers 965–1038 · patrol wing + beacon 1044–1166 · raids 1180–1325 · release 1330–1352.
- Split: `EnemyWingGroupPlanner` (~320) · `EnemyWingRaidPlanner` (~200, incl. bomber strike/hold) · `EnemyWingEscortPlanner` (~130) · `EnemyWingPatrol` (~200, patrol + beacon + scout) · `EnemySquadronCommander` (~350, tracking + orders).

### `EnemyStructurePlacementService` (819)

- Groups: miner gate + caches 120–225 · station ring, zone platforms, repair, ally siege 227–380 · dev telemetry 382–415 · second station 423–487 · main/scout search 496–579 · records 609–656 · ring geometry 658–817.
- Split optional: `EnemyPlatformSiteFinder` (~260). Low priority; one actor (placement).

### `EnemyUnitCommander` (760)

- Lines 31–119 declare `IEnemyAiDebugInfo` and `IEnemyAiStateProvider` (rule: one type per file).
- 121–330 state-provider answers + reinforcement rally resolution → `EnemyReinforcementRally` (~200; consumer is `EnemyFactionController`).
- 467–631 cycle; 634–728 scuttle + spawn-zone exit; 730–758 publish (release `Debug.Log`).

### `EnemyShipTaskGroupPlanner` (703)

- One actor (allocation). Keep size; move the 4 `internal static` helpers (`GetCentre`, `IsInZone` = 2 × radius rule, `GetNeighbour`, `GetOpeningHome`; used by 10 files) → `EnemyZoneGeometry`.

## How the AI acts

| Effect | AI class → call | Human path | Same authority path? | Rule bypassed / difference |
|---|---|---|---|---|
| Ship orders | `EnemyTaskForceExecutor`, `EnemyPatrolShipController`, `EnemyUnitCommander` → `AiOrderDeduplicator` → `IUnitOrderService` | input → `IPlayerCommandSink.Submit(UnitOrderCommand)` → `AuthorityCommandSink` → `IUnitOrderService` | Partly: same service, skips the sink | Sink drops receivers not owned by the issuer (`AuthorityCommandSink.cs:77–86`); AI is trusted. Dedup filter is AI-only (good decorator) |
| Wing orders | `EnemySquadronCommander` → `ISquadron.AttackMoveTo/Guard/Hunt`, `IAttackFacade.Attack`, `IMoveFacade.MoveTo` (`:396, 403–565, 1111`) | `IUnitOrderService` (focus-fire split, overflow points, `OrderIssued`) | **No** | Focus-fire cap re-implemented (`AttackWithinCap` :472); no `OrderIssued` → `HostCombatEventSender`, order feedback, tutorial conditions never see AI wing orders |
| Abilities | `EnemyShipAbilityController` → `AutoPowerDecider` → `ShipAbilityService.TryActivate/TryOwnerCancel` | `ShipAbilityCommand` → `PlayerCommandHandlers.Abilities.Execute` | No (shares the decider, not the handler) | Host-only direct call; handler validation not run (plan 11 accepted) |
| Super weapon fire | `EnemySuperWeaponController.TryFire` → `_model.Consume` + `ISuperWeaponFireService.Fire` | `FireSuperWeaponCommand` → `HumanSuperWeaponCommandHandler.Fire` (`CanFire`, `CanTarget`, `Consume`, `Fire`) | No | Same 4 steps copied; register one handler for AI too |
| Super weapon purchase | `EnemySuperWeaponController.TryPurchase` → `EconomyModel.TrySpend` + own charge timer + own refund | `PurchaseUnitCommand` → `FactionService` | No | Plan 13 R12; refund rule ×3 |
| Unit / research / level purchase | `EnemyProductionStrategy` → `IEnemyPurchaseProcessor` (A) | `PurchaseUnitCommand` → `HumanProductionCommandHandler` | No | Plan 13 R1–R12 |
| Site construction | `EnemySiteConstructionController` → `ICaptureSiteConstruction.TryStartConstruction` | `BuildSiteFacilityCommand` → `TryStartAlliedConstruction` | No | AI entry checks owner + no hostile units (`CaptureSitesSystem.cs:331–335`); human entry checks neither (`:337–338`) — see Possible defects |
| Structure / station placement | `EnemyStructurePlacementService` → `IReinforcementSpawnRule.IsOpenForStructure` + `IStructureSpawnClearance` | `ReinforcementService` drag → same spawn rule | Legality yes | Spawn itself in `EnemyFactionController` via factories (A, plan 13) |
| Reinforcement landing | `EnemyForwardSpawnAnchors` + `PlacementThreatSnapshot` → `IShipSpawnPoints` (A spawns) | `DeployReinforcementCommand` | No | AI forward anchors; plan 05 F12 |
| Scuttle | `EnemyUnitCommander.Scuttle` → `IHealthFacade.ApplyDamage(2 × (hull+shields)+1, PrecisionStrike)` (:640) | `DestroyShipCommand` → `IEntityDestroyFacade.Destroy()` | No | Two destroy paths; AI death counts as damage (attribution/telemetry differ) |
| Station spawn | `EnemyService.Spawn` → `SpaceStationFactory.Create` | `PlayerService.Spawn` (same call) | Same code, two classes | merge |
| Tactical markers | none placed; requests are internal fake `TacticalMarker` objects (`ContextBuilder:945, 1145, 1235`) | `PlaceMarkerCommand` | n/a | Uses the marker model as an internal request DTO |
| Station-defense wings | `EnemySquadronCommander.SetStationDefense` (called by A) | — | — | AI only |

**A single shared path needs:**

1. AI submits `UnitOrderCommand` (ids) to the authority sink, or the sink's ownership filter moves into `IUnitOrderService`; `AiOrderDeduplicator` stays a decorator in front.
2. Wing orders through `IUnitOrderService` (behaviour change: overflow points, focus-fire split, events) — user decision.
3. One `SuperWeaponCommandHandler` (rename from `Human…`) registered for every player; AI calls it.
4. One production use case (plan 13 Proposal 3) and one spend API (`IWallet`).
5. Scuttle through `IEntityDestroyFacade`.
6. One site-construction entry with one rule set.

## How the AI senses

- **`AiWorldSnapshot` is world truth, not perception.** It caches every living entity (all owners, no fog) for cheap loops. Fog filtering happens ad hoc: 29 `IsVisible/IsAreaVisible` calls in 9 files.
- **Intel is the perception:** `TeamHostileIntelService` reports only visible, uncloaked hostiles (`:139–149`) into `HostileIntelModel`; sightings decay (240 s). `TeamAiPicture.ConfidentSightings` derives from it.
- **Live reads:** 155 `GetFacade/TryGetFacade`, 48 `TryGetEntity/GetEntity`, 115 `HealthModel.` reads. Most target own/allied units or a just-checked visible hostile.
- **Decisions cannot depend only on the snapshot today.** `EnemyStrategicDecisionModel` (A) does read only `EnemyStrategicSnapshot`; the builder, executor, commanders and production read live entities.

**Hidden-state reads (code read only)**

| Where | Reads | Note |
|---|---|---|
| `EnemyStrategicContextBuilder.cs:3733–3745, 3877–3889` | invisible hostiles attacking the own base: live position, `IsAttacking`, reported into team intel | deliberate (`136268bb2`, 2026-11-18 "attacker reveal on station damage"); contradicts [[Architecture/Enemy_AI_Objectives]] "hidden attackers supply no live target or updated position" |
| `EnemySiteObjectives.cs:72,149`; `EnemyDefenseSnapshotBuilder.cs:124,189`; `EnemySiteConstructionController.cs:274,286,309`; `TeamAiPicture.cs:127` | `ICaptureSitePresence.HasHostileUnits / GetTeamStrengths`, `IReinforcementZoneSource.GetTeamStrengths`: every ship, no vision | same data drives the capture bar; whether the human sees it under fog: not verified |
| `EnemyZoneObjectiveCollector.cs:203–238` | `IMiningFacilityFacade.GrossIncome` of every mine, hostile hidden ones included | zone worth + average mine income |
| `EnemySquadronCommander.cs:1228–1230` | remembered mine: live owner + `IsDestroyed` | knows an unseen mine died |
| `EnemyStrategicContextBuilder.cs:2002–2003` | blocking facility `IRepairSourceFacade.CanRepair` live | minor |
| `EnemyPatrolSafety:67`, `EnemyRecoveryAnchor:148`, builder `:3174–3178` | `IUnitCombatObserverFacade.WeaponRange` of a sighted unit | type knowledge; acceptable |
| hostile station positions (`AiWorldSnapshot.Bases`) | always | documented as public map knowledge (`EnemyPatrolSafety:87`, `EnemySquadronCommander:446`) |

## Contracts

**Exposed by this half**

| Contract | Consumers | Verdict |
|---|---|---|
| `IEnemyAiStateProvider` (in `EnemyUnitCommander.cs`, 13 members, 10 default bodies) | `EnemyFactionController`, `EnemyProductionStrategy`, `DirectCombatAiState` | K (2 impls); own file; defaults hide missing answers (two throw) |
| `IEnemyAiDebugInfo : IService` | `EnemyDefenseSnapshotBuilder` | merge into `IEnemyAiStateProvider` (`LastSnapshot`, `HasDecision`); `DecisionChanged` has 0 subscribers |
| `IEnemySquadronCommander`, `IEnemyStructurePlacementService`, `IEnemyForwardSpawnAnchors`, `IEnemyRecoveryPolicy`, `IEnemyStrikeSituation` | A + tests | 1 prod impl each + test fakes (open question 7) |
| `IEnemyPurchaseProcessor` | production, super weapons | boundary to A; K |
| `IEnemyCaptureObjectiveSource` | builder, wings | 2 impls; K |
| `EnemyStrategicContext`, `EnemyCaptureObjective`, `EnemySquadronCaptureAssignments`, `EnemyStationPressureTracker`, `TeamIntelRegistry`, `ForceCompositionBuilder`, `UnitCombatProfileCatalog` | `Services/TacticalMarkers/AllyAi*` | AI code outside the AI folder → move `AllyAiMarkerSource/Emitter/Objective` into `EA/Team` |

**Battle → EnemyAi leaks (rule: Battle names EnemyAi only through interfaces it owns)**

| # | Battle file | Names | Owner / direction proposal | Agrees with |
|---|---|---|---|---|
| L1 | `ShipSpawning/IShipSpawnPoints.cs`, `ShipSpawnPoints.cs` | `PlacementThreatSnapshot` (6 methods) | split: Battle keeps zone-based spawn points; AI threat search → `EA/Production/AiDefenseSpawnPoints` | plan 05 F12 |
| L2 | `Ship/Orders/ShipOrderRunner.cs:14`, `ShipInstaller.cs:125` | `ShipOrderTelemetry`, `ShipOrderTelemetrySource` | move both to `Battle/Entities/Ship/Orders/Telemetry`; file sink `Platform/Diagnostics`; AI keeps using the issuer scope (EnemyAi → Ship is allowed) | plan 05; refines plan 01 |
| L3 | `Economy/EconomyService.cs:124` | `EnemyAiTelemetry.RecordEvent("economy")` + `EnemyFactionController` type check | Battle-owned `IBattleTelemetry` (or Diagnostics sink); EnemyAi polls income | plan 13 F1/F2 |
| L4 | `CaptureSites/CaptureSitesSystem.cs:279`, `ReinforcementZones/ReinforcementZonesSystem.cs:179` | `EnemyAiTelemetry.RecordZoneOwner` | **new**: EnemyAi subscribes to ownership events (`OwnershipChanged` exists on zones) or Diagnostics sink | not in earlier plans |
| L5 | `ShipAbilities/AutoPowerCombatSnapshot.cs` | `ForceCompositionBuilder`, `UnitCombatProfileCatalog`, `UnitCombatProfile` | `Battle/Combat/Rating`; `ForceCompositionBuilder` must split first (it reads `AiWorldSnapshot`, `HostileIntelModel`) | plan 11 F6 (adds the split) |
| L6 | `Faction/Model/FactionDefinition.cs` | `FleetJobsData` | AI asset keyed by faction | plan 13 F3 |
| L7 | `BattleService/SimulationResetService.cs` | `TeamIntelRegistry` (clears intel) | **new**: registry clears itself on a reset event Flow owns, or composition wires it | not in earlier plans |
| L8 | `Services/Saves/AiSuperWeaponSaveSource.cs` | `EnemySuperWeaponController` | Platform → EnemyAi is allowed; better owned by EnemyAi (AI's save part) | plan 18 to decide |
| L9 | `IShipEngagementFacade.NoteOrderKept` (BaseEntity) | called by `AiOrderDeduplicator` | telemetry command in a gameplay facade | plan 03 (X1 smell) |

## Findings

| ID | Rule | File | Evidence |
|---|---|---|---|
| F1 | S1, A1, C8 | `EnemyStrategicContextBuilder.cs` | 4,028 lines, ≥5 actors, `Build` 356 lines, `SelectCaptureObjective` 186; writes team state inside "Build" |
| F2 | S1 | `EnemyProductionStrategy.cs:237–580` | 343-line ladder method; 22 ctor deps; reads human rule `PlayerFactionModel.GetQueueLimit` (:1938) |
| F3 | S1 | `EnemyTaskForceExecutor.cs`, `EnemySquadronCommander.cs` | 1,541 / 1,354 lines; 5 and 6 member groups |
| F4 | design | `EnemyStrategicContextBuilder.cs:495–630` | player-level vs group-level state shared through a private copy ctor + `_root` redirect properties (`:1007–1046`) |
| F5 | A3 | `EnemySquadronCommander.cs:472–565` | wing orders bypass `IUnitOrderService`; focus-fire cap logic duplicated |
| F6 | A3 | `EnemySuperWeaponController.cs:179–187` vs `HumanSuperWeaponCommandHandler.Fire` | fire rule copied; spend bypasses `IWallet` (plan 13 R12) |
| F7 | perf rule (scheduled AI) | `EnemySiteConstructionController.cs:77`, `EnemySuperWeaponController.cs:78`, `EnemyShipAbilityController.cs:51`, `TeamHostileIntelService.cs:99` | own timers outside `EnemyAiScheduler` budget; production has no stagger (`EnemyProductionStrategy.cs:198`, delay 0) |
| F8 | D7, C10 (time) | ≈45 `Time.time`, 7 `deltaTime`, 4 `frameCount` | three clocks (`Time.time`, `BattleClock`, scheduler clock); `EnemyAiTelemetry` header even says "Unity.Time.time … not save battleTime" |
| F9 | X1, D5, F9 | `EnemyAiTelemetry.cs`, `ShipOrderTelemetry.cs` | static file writers with `RuntimeInitializeOnLoadMethod` + scene hooks; 2 more copies of `Path.Combine(persistentDataPath,"BattleTelemetry")` pattern (plan 07 F7) |
| F10 | release hygiene | 5 sites (Lead verdicts) | unguarded `Debug.Log` per purchase and per decision change in release |
| F11 | Code Simplicity, one type per file | `EnemyUnitCommander.cs:31–119`, `EnemyService.cs:14`, `EnemyStrategicContextBuilder.cs:43` | 4 extra types in 3 files |
| F12 | C6 | `IEnemyService` (empty, `: IService`), `IEnemyAiDebugInfo` (1 impl, `: IService`, `Id`) | delete / merge; batch-1 decision deletes `IService` |
| F13 | dead code | see Proposal → Delete | 0 production readers, whole-word grep |
| F14 | A3 | 12 files | private `PlanarDistance/PlanarDistanceSquared` copies; `PlanarGeometry` exists in `Utils/Math` |
| F15 | ISP | `IEnemyStructurePlacementService` (6 default bodies), `IEnemyPurchaseProcessor` (6), `IEnemyAiStateProvider` (10) | defaults exist so test fakes compile; a missing override silently returns `false`/`true` |
| F16 | D1 | 8 Battle → EnemyAi edges | Contracts L1–L9 |
| F17 | P9, F6 | AI registrations in 5 composition files | `AiPlayerScope`, `SkirmishScope`, `EconomyModule`, `CaptureSitesModule`, `SuperWeaponsModule` → one `EnemyAiRegistrations` (plan 02) |
| F18 | static mutable | `EnemyShipTaskGroup._nextGroupId` | never reset; test-order dependent ids |
| F19 | X6, C7 | 13 of 51 files in `Tests/Editor/EnemyAi` use `BindingFlags.NonPublic` | convert when classes split |

**Runtime state safety** ([[Rules/RUNTIME_STATE_SAFETY]] scan)

| File:line | Pattern | Risk |
|---|---|---|
| `EnemyAiScheduler.cs:236–244` | `RunUnit()` throws → `DueTime` not advanced → same unit first again next frame; units after it in `_due` skipped every frame | **High**: one throwing AI unit stops every AI worker of every player for the match (same class as `TargetSelectionBatch`). Advance `LastRunTime/DueTime` in `finally`, rethrow |
| `EnemyShipAbilityController.cs:83–94` | `_nextCaster++` runs after `Check`; a throwing caster replays every frame until the next decision restarts the same order | Medium |
| `EnemySquadronCommander.cs:248–249` | `Command` iterates `_squadrons.Keys` while `IssueOrder` can release a wing | Medium (audit S2; trigger not verified). `RunPeriodicPass` already uses `_orderBuffer` |
| `EnemyStructurePlacementService.cs:362–365, 527–533` | `_awayFrom` set, cleared after the search without `finally` | Low: a throw leaves a half-plane filter on later searches (`_bigPlatformSearch` already uses `finally`) |
| `AiWorldSnapshot.cs:167–170`, `TeamAiPicture.cs:98` | frame stamp written before rebuild | Low: partial lists for the rest of that frame |
| `EnemyTaskForceExecutor.cs:359–366` | `_transitVia/_transitDestination` survive a state change | Low |
| Safe references | `GetRouteVia` restores `_objectiveSafetyReason` in `finally`; `TryGetDefensePosition` resets `_bigPlatformSearch` in `finally`; executor X3 reset (`:195–199`) | — |

- `Time.timeScale`: no writer in this half.

**SRP + Common Closure (C8)**

| Group | Recent changes | One change stays inside? | One actor? |
|---|---|---|---|
| Fleet: commander + planner + task group + builder + executor + strike cycle + decision models (A) | hit-and-run `64c24bd33`, end-game `9cb38555a`, ally help `fd7896e36` | No: each touched both AI folders + often `Entities/Ship`, `Components/Ship` | Mostly (fleet behaviour); builder adds team + economy + sensing |
| Production: strategy + `EnemyFactionController` (A) + fleet plan (A) + limits (A) | fleet jobs `fb97a0e64`, plan saving `fea0d9827`, human rules `fc774bb4c` | No: human production rule edits reach it (plan 13 F10) | Two (AI designer, production rules) |
| Wings: commander + capture assignments + site objectives | wing rounds 2–6 (`731b4b50f`, `ddf398f45`, `59a2c0776`) | Mostly yes | Yes |
| Sensing: snapshot + intel service + picture + rating | perf `b090c7cb4`, vision | With combat rating changes | Two (AI, auto power) |
| Telemetry | rides along with every behaviour commit (~25 call sites) | No | Diagnostics actor mixed into gameplay classes |

- Overall: 53 of 234 commits (23 %) stayed inside the AI folders (+ `AllyAi*`); many outliers are multi-topic `- wip` commits.

## Proposal

### Vocabulary (one word, one meaning)

| Word | Meaning | Examples |
|---|---|---|
| `Scheduler` | cadence + budget | `EnemyAiScheduler` |
| `Snapshot` | per-tick cached data, no rules | `AiWorldSnapshot`, `PlacementThreatSnapshot` |
| `Intel` | remembered perception | `HostileIntelModel`, `TeamIntelRegistry` |
| `Tracker` | latch/state built from observations over time | `EnemyStationPressureTracker`, `HostileArmadaTracker` |
| `Builder` | composes a value object for one tick; no writes to shared state | `EnemyStrategicContextBuilder`, `EnemyDefenseSnapshotBuilder` |
| `Model` | pure C# state + rules (`Model` base where it fits) | decision models (A) |
| `Rules` | static, stateless | `EnemyWingOrderRules` |
| `Planner` | assigns ships, wings or money to goals; no orders | `EnemyShipTaskGroupPlanner`, `EnemyProductionPlanner` |
| `Finder` | answers "where" (placement, anchors, scout points) | `EnemyBuildSiteFinder` |
| `Commander` | the only role that issues unit, ability or super-weapon commands | `EnemyFleetCommander`, `EnemySquadronCommander` |
| `Buyer` | the only role that spends money | `EnemySiteBuyer` |
| `Registry` | keyed shared store | `TeamIntelRegistry` |
| `Telemetry` | diagnostics rows | `EnemyAiTelemetry` |

- Retired in this module: `Service`, `Controller` (non-MVC), `Strategy`, `Executor`, `Assessor`, `Collector`. Not used: `Director`, `Flow`, `Sequence`, `Orchestrator`.

### Rename map (this half)

| Old | New |
|---|---|
| `EnemyUnitCommander` | `EnemyFleetCommander` |
| `EnemyTaskForceExecutor` | `EnemyTaskForceCommander` |
| `EnemyProductionStrategy` | `EnemyProductionPlanner` (+ pickers) |
| `EnemyStructurePlacementService` / `IEnemyStructurePlacementService` | `EnemyBuildSiteFinder` / `IEnemyBuildSiteFinder` |
| `EnemyForwardSpawnAnchors` / `IEnemyForwardSpawnAnchors` | `EnemySpawnAnchorFinder` / `IEnemySpawnAnchorFinder` |
| `EnemySiteConstructionController` | `EnemySiteBuyer` |
| `EnemyShipAbilityController` | `EnemyAbilityCommander` |
| `EnemySuperWeaponController` | `EnemySuperWeaponCommander` (purchase → production path) |
| `EnemyPatrolShipController` | `EnemyPatrolCommander` |
| `EnemyPatrolService` | `EnemyPatrolPlanner` |
| `EnemyStrikeCycleAssessor` | `EnemyStrikeCyclePlanner` |
| `EnemyZoneObjectiveCollector` | `EnemyZoneObjectiveBuilder` |
| `EnemyZoneHoldAssessor` | `EnemyZonePlanBuilder` |
| `EnemyRecoveryAnchor` / `IEnemyRecoveryPolicy` | `EnemyRecoveryTracker` / `IEnemyRecoveryTracker` |
| `TeamHostileIntelService` | `TeamIntelTracker` |
| `TeamAiPicture` (+ `Registry`) | `TeamIntelPicture` (+ `Registry`); cooperation moves out |
| `ForceCompositionBuilder` | `ForceRater` (`Battle/Combat/Rating`) + `IntelForceBuilder` (`EA/Sensing`) |
| `EnemyService` | deleted: station spawn → shared spawner; production lifecycle → planner |

- Prefix `Enemy*` kept for now; `Ai*` is more accurate (the same classes run AI allies) → open question 1.

### Layout: one `Battle/EnemyAi` folder, by concern (recommended)

```
Battle/EnemyAi/                 namespace EmpireAtWar.Battle.EnemyAi.<Folder>
  Core/        EnemyAiScheduler, EnemyAiStagger, AiTeamMembership, EnemyAiDifficultyProfile (A)
  Sensing/     AiWorldSnapshot, TeamIntelTracker, TeamIntelRegistry, HostileIntelModel (A), TeamIntelPicture,
               HostileArmadaTracker (+ data), EnemyStationPressureTracker, IntelForceBuilder, EnemyNearbyForces
  Fleet/       EnemyFleetCommander, EnemyShipTaskGroupPlanner, EnemyShipTaskGroup, EnemyZoneAllocator (A),
               EnemyStrategicContext + builders, EnemyStrategicDecisionModel (A), EnemyTaskForceCommander (+ orders),
               AiOrderDeduplicator, EnemyStrikeCycle*, EnemyRecoveryTracker, EnemyCaptureObjective*, Patrol/, EnemyAbilityCommander
  Wings/       EnemySquadronCommander (+ planners), EnemySquadronCaptureAssignments, EnemyWing*, CommandedSquadron
  Production/  EnemyProductionPlanner (+ pickers), EnemyFactionController (A), EnemySiteBuyer, EnemyDefenseSnapshotBuilder,
               EnemyBuildSiteFinder, EnemySpawnAnchorFinder, PlacementThreatSnapshot, EnemySuperWeaponCommander
  Team/        TeamAiCooperation, TeamAssaultRole, AllyAiMarkerSource/Emitter/Objective (from Services/TacticalMarkers)
  Data/        FleetJobsData, FleetTemplatesData, EnemyHitAndRunSettings
  Diagnostics/ EnemyAiTelemetry (row formatting only; file sink in Platform/Diagnostics)
Battle/Combat/Rating/           ForceRater, UnitCombatProfileCatalog, UnitCombatProfileFactory, AbilityDamageRate
                                (+ ForceComposition, CombatMatchup, UnitCombatProfile from A)
Battle/Entities/Ship/Orders/Telemetry/   ShipOrderTelemetry, ShipOrderTelemetrySource
```

- Why concern-first: changes arrive per concern (wing rounds, fleet plan, hit-and-run), not per stage; a stage-first tree would split every change over 3–4 folders (A3). Stage stays visible in the class role word.
- Decision models from A go **beside their caller** (`Fleet/`, `Production/`), not into one `Models/` folder.
- Model-grade types in this half (pure, testable without scene): `EnemyStationPressureTracker`, `HostileArmadaTracker`, `TeamAiCooperation`, `EnemySquadronCaptureAssignments`, `EnemyPatrolMemory`, `PlacementThreatSnapshot`, `EnemyAttackTargetRules`, `EnemyWingOrderRules`, `EnemyWingPricing`.

### Interfaces

- Delete: `IEnemyService`; `IEnemyAiDebugInfo` (merge 2 members into `IEnemyAiStateProvider`); `IService` base on both.
- Own file: `IEnemyAiStateProvider`.
- Keep (boundary or 2 impls): `IEnemyAiStateProvider`, `IEnemyPurchaseProcessor`, `IEnemyCaptureObjectiveSource`.
- Keep pending open question 7 (1 impl + test fake): `IEnemySquadronCommander`, `IEnemyBuildSiteFinder`, `IEnemySpawnAnchorFinder`, `IEnemyRecoveryTracker`, `IEnemyStrikeSituation`. Remove their default bodies either way (F15).
- Add (Battle-owned): `IBattleTelemetry` or Diagnostics sink for L3/L4; zone/site ownership event for L4.

### Delete (0 production readers, whole-word grep)

- `IEnemyService`; `IEnemyAiDebugInfo.DecisionChanged`; `EnemyUnitCommander.Id`; `TeamAiPictureRegistry.RefreshAll`; `TeamAiPicture.SetRepresentativePlayer`; `EnemyCaptureObjective.HostileStrength` getter (1 test reads it).
- `EnemyDecisionDiagnostics.Count/PerSecond`, `EnemyUnitCommander.WorldChangeNotifications` (dev only; read only by `EnemyDecisionSchedulingTests`) → keep `ProfilerMarker`s.
- `EnemyEconomyDebugView`: created disabled, nothing enables it → user decision (open question 6).

### Refactor order (behaviour identical unless marked)

1. Dependency test: seed EnemyAi exceptions L1–L9.
2. Deletions above; one-type-per-file moves (F11). Tests: `EnemyDecisionSchedulingTests`.
3. Shared statics: `EnemyZoneGeometry`, `PlanarGeometry` instead of 12 private copies, `EnemyNearbyForces`.
4. Release hygiene: guard the 5 `Debug.Log` (or route to `EnemyAiTelemetry`). Log output change only.
5. Telemetry: Diagnostics CSV sink; move `ShipOrderTelemetry(+Source)` to Ship; invert L3, L4, L7.
6. Force rating: split `ForceCompositionBuilder`, move rating types to `Battle/Combat/Rating` (with A and plan 11).
7. `IShipSpawnPoints` split (plan 05 step 8).
8. Folder/namespace moves + `EnemyAiRegistrations` (plan 02); move `AllyAi*` into `EA/Team`.
9. Context builder split in this order: DTO → `EnemyStrikeSituation` → `EnemyFleetSituation` (removes `_root`) → `EnemyTeamRequestPlanner` → `EnemyCapturePlanner` → `EnemyTargetFinder` → `EnemyRouteSafety` → `EnemyLocalFightBuilder`. Run `EnemyAi` after each.
10. Split executor (`TaskForceMemory` first), squadron commander, production planner (`EnemyPurchaseRules` first).
11. Runtime safety: scheduler `finally`, ability caster index, `Command` buffer, `_awayFrom` `finally` (fail-fast kept; replay stops).
12. **Behaviour-touching, user first:** one clock (`BattleClock`) for AI; schedule sites/abilities/super weapons/intel through `EnemyAiScheduler`; wing orders through `IUnitOrderService`; shared super-weapon handler; scuttle via destroy facade; `LastSnapshot` fix (Possible defects D1); sensing through intel only where the user wants fog-fair AI.

### Tests affected (not run)

- `Tests/Editor/EnemyAi` (51 files): every fixture naming moved/renamed types; heaviest `EnemyUnitCommanderTests`, `EnemyDecisionSchedulingTests`, `EnemyFactionControllerLifecycleTests` (fakes of `IEnemyStructurePlacementService`, `IEnemyForwardSpawnAnchors`), `EnemyProductionDecisionModelTests`, `EnemyStrengthRatingTests`, `EnemyStructurePlacementServiceTests`, `AiOrderDeduplicatorTests`, `HostileArmadaTrackerTests`, `TeamAiCooperationTests`, `TeamAssaultPlanTests`, `EnemyShipAbilityControllerTests`; helpers `EnemyRecoveryPolicyStub`, `NoForwardSpawnAnchors`, `NoPatrolSquadronCommander`, `TestHitAndRunSettings`, `TestFleetJobs`.
- Outside: `RealEntityCompositionTests` (Composition), `SuperWeaponTests` (Abilities), `PlayerSaveTests`, `CheatServiceTests`, `ShipSpawnPointsTests`, `WeaponLoadoutBakeTests`.
- Categories: `EnemyAi`, `Composition`, `Abilities`, `GameFlow`, `Ships`, `Combat`, `Economy`, `Capture`.

## Risks

- `EnemyStrategicContextBuilder` split: shared scratch fields (`_routeOrigin`, `_nearbyCenter`, `_ownForce`, `_localOwnForce`) feed cached predicates; moving a method without its scratch state changes results silently. Split by moving state with methods; compare `_ai.csv` decisions on one seeded simulation before/after (needs the user or Simulation tooling).
- Executor/commander splits change order of issued orders inside one tick → dedup and focus-fire slots may assign differently. Keep call order.
- Moving `[Serializable]` data assets (`FleetJobsData`, `FleetTemplatesData`, `EnemyHitAndRunSettings`) needs Unity-aware moves; namespace change needs `[MovedFrom]` only for `SerializeReference` (none found here).
- Telemetry sink change alters CSV columns/filenames used by `Tools/BattleAudit` (`group_splits.py` reads `_ai.csv`; other scripts not checked) → keep columns or update the parser.
- Behaviour items (step 12) change AI play; each needs an in-game check by the user.

## Open questions

1. Rename prefix `Enemy*` → `Ai*` (classes also drive AI allies), or keep?
2. Station attacker reveal: keep the code rule (`136268bb2`) and fix [[Architecture/Enemy_AI_Objectives]], or make hidden attackers invisible to the AI?
3. Capture-site / zone presence strength (all ships, no fog) as AI input: acceptable because the capture bar shows it, or must the AI see only what the human sees?
4. Route AI wing orders through `IUnitOrderService` (focus-fire split, overflow points, order events) — wanted?
5. Release builds: keep the compact AI CSV; remove the 5 `Debug.Log`?
6. `EnemyEconomyDebugView`: delete, or keep as a dev overlay in `Platform/Diagnostics`?
7. Does a test fake count as the second implementation for C6? Decides 5 interfaces here.
8. Layout: concern-first (recommended) or stage-first?
9. One AI clock (`BattleClock.CurrentElapsed`) instead of `Time.time` — behaviour shift for timers that started before battle time 0 and after save restore.

## todo answers

- No `todo` / `todo:review` comment exists in `Services/Enemy` (grep, working tree 2026-12-02). The plan-level todo on `EnemyFactionController` belongs to half A.

## Possible defects

Code read only; none reproduced.

- **D1 `LastSnapshot` loses fields.** `EnemyUnitCommander.cs:597–606` rebuilds the snapshot with the positional constructor up to `raidWhenBehind`; `isLateGame`, `hasReachedRetreatPoint`, `tradeCorrection`, `isEndGame`, `joinsAllyAssault`, `strengthRatio` (→ `MAX_ADVANTAGE`), `mustSpend` (→ false) fall back to defaults. Effects: `IsFightingUnequal` (`:201–204`) never sees `StrengthRatio < 1` or `MustSpend` → `EnemyFactionController.cs:907` capacity rule; AI CSV columns `tradeCorrection/lateGame/retreatPointReached` (`EnemyAiTelemetry.cs:148–150`) always print 1 / False / True.
- **D2 Scheduler replay.** `EnemyAiScheduler.cs:236–244` (Runtime state safety, High).
- **D3 Human site construction has no hostile check.** `CaptureSitesSystem.cs:337–338` (`TryStartAlliedConstruction`) skips the `!HasHostileUnits` and owner checks the AI entry (`:331–335`) applies; the UI selection may block it (`IsSelectable`, not traced). Outside this half.
- **D4 Doc/code mismatch** on hidden station attackers (Open question 2).
- **D5 Release log spam:** 5 `Debug.Log` per purchase / decision change.

## Not verified

- No tests, no Play Mode, no simulation; all scenarios are traced from source.
- Reference counts are whole-word grep, not Serena; nested/qualified uses may be missed.
- Diagram step (procedure 8) not done: needs the Unity Editor (`unity command diagram_generate`).
- Half A types were read only where contracts required (`EnemyStrategicSnapshot` ctor, `IsFightingUnequal` caller).
- Whether fog hides the capture bar from the human (open question 3).
- `Tools/BattleAudit` parser dependence on CSV columns beyond `group_splits.py`.
