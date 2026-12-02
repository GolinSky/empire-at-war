---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 16 Enemy AI — A: `Entities/EnemyFaction`

Half A of [[TODOs/Refactoring/Clean_Architecture_Review/16_Enemy_AI]]. Half B (`Services/Enemy`) → [[TODOs/Refactoring/Clean_Architecture_Review/16_Enemy_AI - B Services]]. Parent: [[TODOs/Refactoring/Clean_Architecture_Review]]. Analysis only: no source edits, no tests run.

## Scope

- `Assets/Scripts/Entities/EnemyFaction`: 73 files, 6,722 lines (`wc -l`, 2026-12-02). `Controllers/` 2 files (1,157), `Models/` 71 files (5,565): root 30, `Combat/` 21, `FleetPlan/` 10, `Intel/` 3, `Objectives/` 7.
- All 73 files read in full. `Services/Enemy` read only to follow contracts.
- Reference counts: whole-word `grep -rlw` file counts (comments included). Serena not used.
- Sources: user audit `Enemy AI Audit.md` (repo root, 2026-11-23), [[Architecture/Enemy_AI_Objectives]], plans 02, 03, 04, 05, 09, 10, 11, 13.

## Lead verdicts

| First-pass lead | Verdict | Evidence |
|---|---|---|
| Near-leaf: only Composition and Orders depend on it | **Changed** | Half A types are named by 20 non-AI prod files: Flow/Menu/Saves/Players/UI 14 (`EnemyAiDifficulty`), `AutoPowerCombatSnapshot`, `MatchupRules`, `AllyAiMarkerSource`/`Emitter`, `EconomyService`, `IPlayerRegistry`/`PlayerRegistry`, `AiStationLevelReplicatedState`, `AiProductionSaveSource`, `HostedFactionLevel`, 4 composition files |
| No rule for the split; 202 refs Services → Entities, 12 back | **Confirmed, sharper** | Every back-edge comes from **one file**: `EnemyFactionController.cs:20` (`using EmpireAtWar.Services.Enemy`). The 71 model files name 0 `Services/Enemy` types. The models are already a clean inner layer; the controller is the misfiled class |
| `EnemyFactionController` 1,149 lines owns spawn logic (user todo) | **Confirmed** | 1,148 lines; ~470 are ship/squadron deployment and structure placement (breakdown below) |
| It implements `IEnemyPurchaseProcessor`, `IEnemyStationCheat`, `IIncomeProvider`, ticks; injects 4 concrete factories | **Confirmed, wider** | + `IInitializable`, `ILateDisposable`; 22 ctor params; concrete `ShipFactory`, `SpaceStationFactory`, `MiningFacilityFactory`, `DefendPlatformFactory`, `FactionResearchModel`, `SecondStationLevelModel`, `EnemyUnitLimitModel`, `ReinforcementData`, `UnitCombatProfileCatalog` |
| AI buys through the same economy use cases as the human | **Refuted** | Shares only `IWallet`. Own queue (`EnemyBuildQueue`), limits (`EnemyUnitLimitModel`), completion (`Build`), refunds, income, cheat. Maps to plan 13 R1–R12 (below) |
| Decision models look pure | **Confirmed** | 70 of 71 model files import no `UnityEngine`; `EnemyZoneTaskRules` uses `Vector3` only. 0 uses of `Time.*`, `Random`, `Debug.*`, `VContainer` in `Models/`. Time enters as a `now` parameter → deterministic |
| Tests cover models without scene setup | **Confirmed** | 40+ `EnemyAi` fixtures build models directly (`EnemyStrategicDecisionModelTests`, `EnemyZoneAllocatorTests`, `EnemyStrikeCycleModelTests`…). Exception: `EnemyFactionControllerLifecycleTests` (1,600+ lines of fakes) |
| `Debug.Log` in controller | **Confirmed** | `EnemyFactionController.cs:861` (`Debug.Log`), `:1080` (`Debug.LogError`) |
| `EnemyStrategicDecisionModel` 561 lines oversized | **Changed** | 560 lines, but 212 are three other types (enum, snapshot, decision) in the same file; the model itself ≈ 350 |

## Inventory

Legend — Pure: `Y` no Unity/time/random; `Y*` Unity value type only. Built by: `DI` (scope/module), `new` (class named). Callers: `A` half A, `B` `Services/Enemy`, `X` outside AI. Verdict: K keep, R rename, M move, S split, D delete. Tests = fixtures naming the type.

### Controllers

| Type | Kind | Lines | Purpose | Pure | Built by | Callers | Tests | Verdict |
|---|---|---|---|---|---|---|---|---|
| `EnemyFactionController` | `Controller<EnemyFactionModel>` | 1,148 | purchase, build queue, completion, deployment, placement, refunds, income, cheat, telemetry, wing config | no (`Time`, `Debug`, factories, `Vector3`) | DI `EconomyModule:77` | B 2 (via `IEnemyPurchaseProcessor`), X `EconomyService`, `AiProductionSaveSource` | `EnemyFactionControllerLifecycleTests`, `RealEntityCompositionTests` | **S** (below) |
| `IEnemyStationCheat` | interface | 9 | cheat: free station level | Y | — | X `IPlayerRegistry`, `PlayerRegistry`, `CheatWorldService` | — | **D** → shared cheat contract |

### Models — root (strategy, production, defense, latches)

| Type | Kind | Lines | Purpose | Pure | Built by | Callers | Tests | Verdict |
|---|---|---|---|---|---|---|---|---|
| `EnemyStrategicDecisionModel` | `Model` | 348 (file 560) | utility selector → state + committed ships; 8 s hold, retreat latch | Y | DI `AiPlayerScope:45` (reserve group) + `new` in `EnemyShipTaskGroupPlanner:602` | B 4 | `EnemyStrategicDecisionModelTests`, `EnemyDecisionStabilityTests` +3 | K, file split |
| `EnemyStrategicState` | enum (in model file) | 16 | 11 strategic states | Y | — | B 8, X `AllyAiMarkerEmitter` | 7 | M own file |
| `EnemyStrategicSnapshot` | readonly struct (in model file) | 174 | 36-field decision input | Y | `new` in context builder | B 4 | 5 | M own file; R `EnemyFleetSnapshot`? (open q.) |
| `EnemyStrategicDecision` | readonly struct (in model file) | 13 | output | Y | model | B 4, X `AllyAiMarker*` 2 | 3 | M own file |
| `EnemyStrategicRule` | sealed class | 32 | weight × consideration | Y | static table | A | — | K |
| `ResponseCurve` | static | 29 | 0..1 ramps | Y | — | A | — | K |
| `EnemyProductionDecisionModel` (+ `EnemyProductionCategory`, `EnemyProductionSnapshot` in file) | `Model`, stateless | 190 | snapshot → production category; ship priority | Y | DI `EconomyModule:72` | B 1 | `EnemyProductionDecisionModelTests` | K; split file (3 types) |
| `EnemyUnitLimitModel` | `Model` | 175 | reservation ledger: unique/MaxCount/population; ship order count | Y | DI `AiPlayerScope:72` | A ctrl, B 1, X `AiProductionSaveSource` | `EnemyUnitLimitModelTests` +4 | K now; shrink with `PurchaseLimits` (plan 13) |
| `EnemyBuildQueue` | sealed class | 252 | AI production queue: pipelines, deploy waves, capacity holds, retries | Y | `new` in controller | A | `EnemyFactionControllerLifecycleTests` | K (act stage, production); D when AI uses human queue (Proposal 5) |
| `EnemyPendingBuild` | sealed class | 24 | queue item | Y | queue | A, X `AiProductionSaveSource` (via `PendingBuilds`) | — | K with queue |
| `EnemyFactionModel` | `IModel` (not `Model`) | 84 | roster + station level + 9 blackboard flags | Y | DI `AiPlayerScope:78` | B 7, X 5 | 10 | **S** (F5) |
| `EnemyAiDifficulty` | enum | 10 | difficulty id (persisted) | Y | — | X 14 | 35 | **M** `Battle/Players`, R `AiDifficulty` |
| `EnemyAiDifficultyProfile` | sealed class, static instances | 89 | per-difficulty thresholds | Y | static | A 3, B 10 | 5 | R `EnemyAiDifficultyTuning` |
| `EnemyDefenseStrategy` | sealed class | 270 | pick satellite type + pad (mandatory, scored, fill, repair) | Y | DI `CaptureSitesModule:56` | B 1 | `EnemyDefenseStrategyTests` | R `EnemySatelliteChoiceModel`; registration → AI |
| `EnemyDefenseSnapshot`, `EnemyDefensePad`, `EnemyDefenseOption`, `EnemyDefenseChoice` | readonly structs | 31/53/21/22 | defense input/output | Y | B `EnemyDefenseSnapshotBuilder` | A, B | 1 | R `EnemySatellite*` with the model |
| `EnemyAdvantageSmoother` | sealed class | 64 | rating filter: rise over 4 s, drop confirm 1 s, threat grace 3 s | Y | `new` in context builder, recovery anchor | B 2 | 2 | R `EnemyAdvantageFilter`? keep (open q. vocabulary) |
| `EnemyRecoveryLatch` | sealed class | 70 | recovery mode on/off | Y | `new` `EnemyRecoveryAnchor` | B 1 | `EnemyRecoveryLatchTests` | K |
| `EnemyLastStandLatch` | sealed class | 27 | last-stand hold 60 s | Y | `new` planner | B 1 | 2 | K |
| `EnemyAllySiegeLatch` + `AllySiegeEvidence` | class + flags enum | 78/17 | which hostile station allies siege | Y | `new` context builder | B 1 | `EnemyAllySiegeLatchTests` | K |
| `EnemyTargetCommitment` | sealed class | 43 | 10 s / 20 % target hysteresis | Y | `new` ×3 (context, patrol, recovery) | B 3 | 1 | R `EnemyTargetLatch` |
| `EnemyZoneScoutGate` + `EnemyScoutStep` | class + enum | 43/13 | scout-first wait per zone | Y | `new` planner | B 1 | 1 | R `EnemyZoneScoutLatch` |
| `EnemyFieldCapacityRule`, `EnemyMustSpendRule`, `EnemyPlatformTier`, `EnemyRepairPlatformRule`, `EnemyScuttleRule`, `EnemyZoneTaskRules` | static | 21/16/22/21/14/32 | one rule each | Y (`EnemyZoneTaskRules` Y*) | — | A/B | 0–2 each (`EnemyPlatformTier` 0) | R suffix `Rules` (vocabulary) |
| `FleetCohesion` | static | 89 | body anchor by hull gap | Y | — | B 3 | `FleetCohesionTests` (Navigation) | K |

### Models — `Combat/`

| Type | Kind | Lines | Purpose | Pure | Callers | Tests | Verdict |
|---|---|---|---|---|---|---|---|
| `ForceComposition` | sealed class | 249 | per-class hull/shields/DPS accumulator | Y (names `SiegeDamage`, `StructureKind`) | A 12, B 19, X `MatchupRules`, `AutoPowerCombatSnapshot`, `AllyAiMarkerSource` | 20 | **M** `Battle/Combat/Rating` |
| `CombatMatchup` | static | 158 | time-to-kill, Lanchester advantage, loss shares, expected gain | Y | A 14, B 9, X 2 | 6 | **M** `Battle/Combat/Rating` |
| `UnitCombatProfile` | sealed class | 106 | unit DPS per target class | Y | A 5, B 10, X 1 | 19 | **M** `Battle/Combat/Rating` |
| `IShipClassMatchups` | interface | 14 | class preference vs hostile mix | Y | A 1; impl `MatchupRules` (X) | 2 | **M** `Battle/Combat/Rating` (boundary, keep) |
| `UnitStrengthMark` | readonly struct | 62 | live strength mark (G9) | Y | B 3 | 1 | K EnemyAi |
| `EnemyFleetRating` | static | 42 | fleet rating incl. credits | Y | B 3 | 1 | K |
| `EnemyTradeLedger`, `EnemyFightRecorder` | classes | 81/82 | predicted vs actual loss exchange (W67) | Y (recorder takes `Func<long,bool> isDestroyed`) | B 1 | 1 each | K; R `EnemyTradeMemory` (merge? no: recorder = per group, ledger = per team) |
| `EnemyReinforcementBudget` | readonly struct | 36 | bank + capacity credits + ready time | Y | A ctrl, B 4 | 1 | K |
| `EnemyCounterProductionModel` + `ProductionCandidate` | `Model` + struct | 130/27 | best counter unit by log-advantage gain per cost | Y | DI `EconomyModule:73`; B 1 | 2 | K |
| `EnemyTaskForceSelectionModel` | sealed class | 76 | strike members vs target + defenders | Y | `new` `EnemyAttackTaskForce` | 1 | K |
| `EnemyStrikeCycleModel` + `EnemyStrikeCycleInput`, `EnemyStrikePhase` | `Model` + struct + enum | 171/67/15 | hit-and-run phases | Y | `new` `EnemyStrikeCycleAssessor` | 1 | K |
| `EnemyStrikeGroupRules` | sealed class (buffers) | 93 | pick strikers | Y | `new` assessor | 2 | K |
| `EnemyStrikeFallbackRules` + `Candidate`, `Kind` | static + struct + enum | 53/21/15 | pull-back point | Y | B 1–3 | 1–2 | K |
| `EnemyHitAndRunTuning`, `IEnemyHitAndRunSettings` | class + interface | 53/8 | per-difficulty hit-and-run tuning | Y | DI `SkirmishScope` (asset impl in B) | 2 | K; interface = test seam (C6 candidate, low value) |

### Models — `FleetPlan/`, `Intel/`, `Objectives/`

| Type | Kind | Lines | Purpose | Pure | Built by | Callers | Tests | Verdict |
|---|---|---|---|---|---|---|---|---|
| `EnemyFleetPlanModel` | `Model` | 315 | budget tier, wave, job deficits → `FleetPlanPick` | Y | DI factory `EconomyModule:74` from `FactionDefinition.FleetJobs` | B 1 | `EnemyFleetPlanModelTests`, `FleetJobsDataTests` | K |
| `FleetJob`, `FleetJobGrade`, `FleetBudgetTier`, `FleetJobEntry`, `FleetPlanPick`, `FleetJobExtensions` | enums/structs | 8–25 | plan vocabulary | Y | — | B | 2–6 | K |
| `FleetPlanSaving` | sealed class | 37 | 90 s saving hold | Y | `new` production strategy | B 1 | `FleetPlanSavingTests` | R `FleetSavingLatch` |
| `IFleetJobs`, `IFleetTemplates`, `IFleetUnitStatus` | interfaces | 14/11/30 | model input ports (asset, live roster) | Y | impl `FleetJobsData`, `FleetTemplatesData`, private `FleetUnitStatus` (B) | B | test fakes | K (D2 ports keep the model asset-free) |
| `HostileIntelModel` | `Model` | 95 | team sightings, remembered mines/structures | Y | `new` `TeamIntelRegistry` | B 16, X `AllyAiMarker*` 2 | `HostileIntelModelTests` +5 | R `HostileIntelMemory` |
| `HostileSighting` | readonly struct | 45 | one sighting | Y | B | B 13, X 1 | 8 | K |
| `IntelConfidence` | static | 34 | age → trust curve | Y | — | A 2 | 3 | K |
| `EnemyZoneObjective` | sealed class (mutable record) | 124 | per-zone input: defenders, support, threat, worth, plan | Y | `new` `EnemyZoneObjectiveCollector` | B 4 | 4 | K; R `EnemyZoneSnapshot`? (it is sense output) |
| `EnemyZoneEvaluator` + `EnemyZoneAssessment`, `EnemyZoneVerdict` | class + struct + enum | 123/24/13 | Go/Assemble/Deny, tier, score | Y | `new` ×4 | B 3 | `EnemyZoneEvaluatorTests` | R `EnemyZoneRules`? (holds one buffer) — keep name, see vocabulary |
| `EnemyZoneAllocator` | sealed class | 448 | pool ships → zones (keep, trim, garrison, fill, leftovers) | Y (distance via `Func<int,int,float>`) | `new` planner | B 1 | `EnemyZoneAllocatorTests` | K; R `EnemyZoneAllocationModel`; inputs as one struct (F9) |
| `EnemyZoneCaution` | sealed class | 155 | per-zone failure/loss memory → plan | Y | `new` context builder | B 2 | `EnemyZoneCautionTests` | R `EnemyZoneHistoryMemory` |
| `EnemyZonePlan` | enum | 27 | TakeAndHold / HoldBack / AllyCombined / RaidAndLeave / Skip | Y | — | A 5, B 4 | 4 | K |

- Dead code: 0 dead types. Members with **0 production readers**: `EnemyFactionController.HasPendingReinforcement` (`:113`, tests only), `EnemyFactionController.Advance(float)` (`:324`, test seam). Spot check of ~70 model members (allocator, evaluator, defense, fleet plan, latches, limits): all have production callers.
- Likely unused imports (not compiled): `EnemyFactionController.cs:30` `using VContainer` (no `[Inject]`, no container type), `:25` `using EmpireAtWar.Services.Saves`.

## Decision pipeline

Sense → decide → act. Half A holds almost all of **decide**; half B holds sense (builders, collectors, intel services) and act (commanders, executor, placement), plus the large mixed classes.

```
Sense (B)                         Decide (A, pure)                                 Act
EnemyStrategicContextBuilder ──▶ EnemyStrategicSnapshot ─▶ EnemyStrategicDecisionModel ─▶ EnemyTaskForceExecutor (B)
EnemyZoneObjectiveCollector ──▶ EnemyZoneObjective[] ─▶ EnemyZoneEvaluator / EnemyZoneAllocator ─▶ EnemyShipTaskGroupPlanner (B)
EnemyStrikeCycleAssessor ─────▶ EnemyStrikeCycleInput ─▶ EnemyStrikeCycleModel, EnemyStrikeGroupRules ─▶ executor (B)
EnemyProductionStrategy (B, also decides) ─▶ EnemyProductionSnapshot ─▶ EnemyProductionDecisionModel,
                                   EnemyFleetPlanModel, EnemyCounterProductionModel ─▶ IEnemyPurchaseProcessor = EnemyFactionController (A!)
EnemyDefenseSnapshotBuilder ──▶ EnemyDefenseSnapshot ─▶ EnemyDefenseStrategy ─▶ EnemySiteConstructionController (B)
TeamIntelRegistry ────────────▶ HostileIntelModel (memory, read by all builders)
EnemyFactionController (A) ◀── IEnemyAiStateProvider (rally, waves, drops) ── decides deployment itself ─▶ factories
```

| Group | Inputs | Outputs | Snapshot-only? | Hidden state | Deterministic |
|---|---|---|---|---|---|
| Production decision | `EnemyProductionSnapshot` (20 fields) | `EnemyProductionCategory`, ship priority | Yes | none | Yes |
| Fleet plan | money, income, `IFleetUnitStatus` (live roster query), `IFleetJobs` asset | tier, wave, `FleetPlanPick` | **No**: calls back into a live query object | `Tier`, `Wave`, `_filled` cached between `Evaluate` and `TrySelect` (temporal coupling); `TrySelectNextWave` mutates `Wave` and restores it | Yes |
| Counter production | own/hostile `ForceComposition`, candidates | index, `StrikecraftCovered` | Yes (+ `IShipClassMatchups` data) | output props only | Yes |
| Defense (satellites) | `EnemyDefenseSnapshot` | `EnemyDefenseChoice` | Yes | `TopChoices` (diagnostic) | Yes |
| Strategic decision | `EnemyStrategicSnapshot`, `now`, flags `captureDetachment`, `allowOffense`, `commit` | state + committed count + reason | Yes | last state, start time, hold episode, `hadBase`; 6 diagnostic props; `commit:false` = dry run that restores state (query and command in one method) | Yes |
| Strike cycle | `EnemyStrikeCycleInput` (31 fields), tuning | phase | Yes | phase timers | Yes |
| Task-force selection | candidate forces, defenders, target | selected indexes | Yes | buffers only | Yes |
| Zone evaluation | `EnemyZoneObjective`, force | verdict, advantage, score, tier | Yes | buffer | Yes |
| Zone allocation | zones, ship forces, current, `distance` callback, `behindOnZones` + 4 settable properties (`WeakTarget`, `StrongEconomy`, `LeanZones`, `BlockedZoneIds`) | assignment list, `GatherZone`, `DeployZone`, `GetPlan`, `GetGarrison` | **Mostly**: `distance` reads live `IShipEntity.WorldPosition` (`EnemyShipTaskGroupPlanner:577`) | inputs set as properties before the call (F9) | Yes within one call |
| Zone memory | owned/presence observations, losses | failures, retakes, held seconds, plan | Yes | per-zone records (300 s memory) | Yes |
| Intel | sightings from B | sightings, mines, structures, scout target | Yes | memory (240 s) | Yes |
| Trade correction | predictions, losses, `isDestroyed` callback | correction 0.5–2 | **No**: `Func<long,bool>` resolves live entities | ledger | Yes |
| Latches | rating, flags, `now` | bool / id / filtered float | Yes | timers | Yes |
| Deployment (controller) | `IEnemyAiStateProvider` (15 members), live capacity, spawn points | landing point, wave release, refund | **No** | `_capacityWaiter`, `_dropPoint`, `_defenseLandings`, `_landedShips`, assault plan timer | uses `Time.time` |

- Determinism: no `Random` in half A. The only `Time` reads are in the controller (`:314`, `:318`, `:418`, `:421`, `:931`, `:936`).
- Decide-stage logic outside half A: deployment policy inside the controller (wave size `:425–430`, capacity waiter `:904–922`, tier escalation `:546–620`, body-only capital refund `:767–803`); `EnemyProductionStrategy` overrides after `Evaluate` (half B).

## EnemyFactionController breakdown

| Lines | Member group | What it does | Actor |
|---|---|---|---|
| 43–110 | constants, 30 fields | deployment timings (8 constants), queue, flags, caches | — |
| 111–138 | queries | `Income`, `HasPendingReinforcement`, `IsUpgrading*`, `HasActiveProduction`, `PendingBuilds`, `HasPlatformInProgress`, `CanQueue`, queue times, external pipelines, `BuiltSquadrons` | production |
| 140–188 | ctor | 22 dependencies | — |
| 190–220 | lifecycle | registers income provider, level/second-station events, cheat in `IPlayerRegistry` | economy, cheats |
| 222–233 | `ForceUpgradeStation` | cheat: refund queued upgrade, +1 level | cheats (R8) |
| 235–297, 995–1016, 1033–1036 | purchase | gates (queue, production host, second-station rules) → reserve limits → `IWallet.TrySpend` → queue; platform flags; ally-siege set | production rules (R1–R5, R9, R11, R12) |
| 299–322 | `Tick` | wing-commander config (outer wing count, patrol, station defense, scout target); budget report; drop held ship; station telemetry; advance queue | wings, AI state, telemetry, production |
| 324–328 | `Advance(float)` | test seam | — |
| 335–371 | reinforcement budget | bank, capacity credits, ready time; writes `Model.MustSpend`; pipeline wait | AI strategy (W63, G3) |
| 377–397 | `DropHeldReinforcement` | lands a held ship beside a fighting group (D3) | AI deployment |
| 399–470 | queue advance policy | assault-plan flag, hold reserve, opening single landings, wave size; writes 4 model flags | AI deployment |
| 472–475 | `CompareHullSize` | smallest hull lands first | AI deployment |
| 477–544 | `DeployDefenseWave` | rear-ring landing reservation for a home-defense wave | AI deployment |
| 546–662 | spawn search | tiers A/B/C/D/E, forward anchors (F), tier-D fallback, deployment host | AI deployment |
| 664–697, 968–975 | save restore / adopt | re-reserve limits, track restored units | persistence |
| 699–896 | `Build` (completion) | level, research, second level, **ship landing**, **squadron launch**, **second station placement**, **miner/platform placement**, telemetry | production + deployment + placement |
| 898–937 | capacity gate, capital refund report | G4 field share, waiter queue; refund telemetry throttle | AI deployment |
| 939–993 | `Track` ×5 | release limits on death; record destroyed structure positions; hand squadrons to commander | production + placement + wings |
| 1018–1043 | income recalculation, second-station loss refund, release | economy (R6, R7) | economy |
| 1045–1101 | `ExecuteBuild`, `CancelPendingBuilds` | completion gate + refund-on-base-loss; exception → refund + `Debug.LogError` | production (R6) |
| 1103–1146 | `TryGetStructurePosition` | repair/siege/defense/miner position; refund or retry | AI base building |

### Answer to the user todo "why we have here spawn logic"

- **Short answer: there is no reason beyond history.** Spawn logic arrived with AI rounds 2, 5, 6, 9 (`731b4b50f`, `59a2c0776`, `9d0f57830`, `9f891f9e7`) because the controller already owned the build queue and the completion callback. Nothing else forces it here.
- What lives here (≈ 470 of 1,148 lines):
  - **Ship landing** (`Build` ship branch `717–849`, `TryFindShipSpawnPosition 546–620`, `TryForwardSpawn 626–649`, `DeployDefenseWave 477–544`, `DropHeldReinforcement 377–397`): 6 landing modes (rear ring, forward anchors, planned wave, ally rear ring, drop beside group, relay/station) and a 5-tier time escalation.
  - **Squadron launch** (`850–870`): `ISquadronLauncher.TryLaunchFromStation`, refund if no station.
  - **Structure placement** (`871–893`, `1108–1146`): second station, miners, platforms via `IEnemyStructurePlacementService`.
  - **Wave/capacity policy** (`411–440`, `904–922`): decide-stage rules.
- Direct calls: `ShipFactory.Create` (`:847`), `SpaceStationFactory.CreateSecond` (`:879`), `MiningFacilityFactory.Create` (`:885`), `DefendPlatformFactory.Create` (`:891`), `IShipSpawnPoints` 9 methods, `IEnemyForwardSpawnAnchors`, `ISquadronLauncher`, `IWallet` (`TrySpend` ×3, `Refund` ×7), `IEconomyProvider` (provider + recalc), `EnemyAiTelemetry.RecordEvent` ×14.
- Telemetry rows written here: `purchaseRejected`, `purchaseAccepted`, `station`, `deploymentBlocked`, `spawnAttempt`, `deploymentEmergency`, `deploymentForced`, `deployment`, `buildCompleted`, `capitalRefunded`.

### Duplicates of the human path (plan 13 R1–R12)

| Rule | Controller lines | Human copy | Note |
|---|---|---|---|
| R1 unique once, R2 `MaxCount` | `995–1016` → `EnemyUnitLimitModel.GetPurchaseLimit` | `PlayerFactionModel` | same rule, two ledgers |
| R3 queue limit | `238` `PlayerFactionModel.GetQueueLimit` | `PlayerFactionModel` | shared static, owner = human class |
| R4 7 pipelines | `EnemyBuildQueue.CanAdd:41`, `Advance:156`, controller `370` | `PlayerFactionModel.CanQueueUnit` | constant shared, logic twice |
| R5 production gate | `237–247`, `1047–1053` | `FactionService.TryPurchaseUnit` | twice |
| R6 completion + refund when base fell | `699–896`, `1045–1085`, `1133–1141`, `1020–1031`, `795–803`, `856–865` | `FactionService.BuildUnit` | 6 refund sites here alone |
| R7 station income | `112`, `1018–1022` | `FactionService.Income` | `StationIncome.Get` twice |
| R8 cheat upgrade | `222–233` | `FactionService.ForceUpgradeStation` | twice |
| R9 second-station upgrade ≤ main | `1034–1036` | `IsBuilt && Level == CurrentLevel` | diverges |
| R10 unlock = main level only | `343`, `405` (`AvailableLevel <= Model.CurrentLevel`) | max(main, second) in UI | diverges |
| R11 second station needs level 2, once | `126–130` | `MaxCount` + `AvailableLevel` | diverges |
| R12 spend API | `IWallet` only (good) | `IWallet` | super weapons diverge (half B) |
| — reserve capacity cap | `1000` `GetPurchaseCapacityLimit` = 2 × fleet cap | none | plan 13 open q. 3 |
| — completed-unit reserve | `EnemyBuildQueue` holds finished units | `ReinforcementModel` reserve | see Possible defects 1 |

### AI as an actor on the human path

| AI action | Human path today | Same path for AI needs |
|---|---|---|
| Buy unit / structure / research / level | `PurchaseUnitCommand` → `HumanProductionCommandHandler` → `FactionService.TryPurchaseUnit` → `PlayerFactionModel.QueueUnit` | (1) `PurchaseLimits` shared (plan 13 wave B); (2) handler not named "Human" (`ProductionCommandHandler`); (3) `ProductionModel`/`ProductionService` registered in `AiPlayerScope`; (4) per-request AI metadata (platform flags, ally siege, super-weapon external pipelines) kept AI-side keyed by request; (5) decide R9–R11 and the 2× reserve cap |
| Hold finished units, land later | `ReinforcementModel` reserve → `DeployReinforcementCommand` → `IReinforcementCommandHandler.Deploy` → `IReinforcementPlacement.Spawn` → factories | (6) AI uses `ReinforcementModel` as its reserve (replaces `EnemyBuildQueue` hold/retry); (7) AI deployment computes points and calls `Deploy`; human legality (`IReinforcementSpawnRule`) then applies to the AI |
| Forward landing beside own ships, drop beside a fighting group, ally rear ring | **no human equivalent** | user decision: AI privilege (keep a separate AI placement rule) or rule for both |
| Cheat level-up | `CheatPresenter` → `FactionService.ForceUpgradeStation` | one `ForceUpgradeStation` on `ProductionService` for both; delete `IEnemyStationCheat` |
| Save | `HumanProductionSaveSource` + `ReinforcementSaveSource` | `AiProductionSaveSource` collapses into them; `PlayerSave.PendingBuilds` format changes → migration |

- Result if done: `EnemyBuildQueue`, `EnemyPendingBuild`, most of `EnemyUnitLimitModel`, `IEnemyPurchaseProcessor` purchase members, `AiProductionSaveSource` disappear (~700 lines). Size: large. Order: after plan 13 waves B and C (agrees with plan 13 Proposal 3.4 / wave E).

## Contracts

### Exposed by half A

| Contract | Consumers | Verdict |
|---|---|---|
| Decision models (`Evaluate`/`Select`/`Allocate`) + snapshot structs | half B only | K; one namespace with B |
| `IEnemyPurchaseProcessor` (impl here, declared in B) | `EnemyProductionStrategy`, `EnemySuperWeaponController` | K now; members move to `EnemyProductionService` after split; default-implemented members (`=> false`) exist only for fakes → remove when tests use the concrete class (C6) |
| `IIncomeProvider` (controller) | `EconomyService` type-checks `is EnemyFactionController` (`EconomyService.cs:183`) | D → `StationIncomeSource` (plan 13 F2) |
| `IEnemyStationCheat` | `IPlayerRegistry:25,37,60`, `CheatWorldService:66` | D → shared `ForceUpgradeStation` on production service, registered per player (plan 03 F7 `PlayerServices<T>`) |
| `EnemyFactionModel` (`IFactionLevelObserver`) | `HostedFactionLevel`, `AiStationLevelReplicatedState`, `AiProductionSaveSource`, `StationLevelReplicatedState` (writes `CurrentLevel`), scopes | S (F5) |
| `EnemyAiDifficulty` | 14 non-AI files + 35 tests | M `Battle/Players` |
| Force rating (`ForceComposition`, `CombatMatchup`, `UnitCombatProfile`, `IShipClassMatchups`) | `AutoPowerCombatSnapshot`, `MatchupRules`, `AllyAiMarkerSource` | M `Battle/Combat/Rating` |
| `EnemyStrategicState`, `EnemyStrategicDecision`, `HostileIntelModel`, `HostileSighting` | `Services/TacticalMarkers/AllyAiMarkerSource`, `AllyAiMarkerEmitter` | AI actor code in the wrong feature → move `AllyAiMarker*` into EnemyAi (plan 12 to confirm) |

### Consumed by the controller

- From B: `IEnemyAiStateProvider` (15 members), `IEnemyStructurePlacementService`, `IEnemySquadronCommander`, `IEnemyForwardSpawnAnchors`, `ForwardSpawnAnchor`, `PlacementThreatSnapshot`, `UnitCombatProfileCatalog`, `EnemyWingPricing`, `EnemyAiTelemetry`.
- From Battle: `IShipSpawnPoints` (9 methods; 6 take `PlacementThreatSnapshot` → plan 05 F12 split into `AiDefenseSpawnPoints`), `IProductionAccess`, `ISquadronLauncher`, `IWallet`, `IEconomyProvider`, `IEconomyModelObserver`, `IPlayerRegistry`, 4 concrete factories, `FactionResearchModel`, `SecondStationLevelModel`, `ReinforcementData`, `PlayerFactionModel` (2 statics), `ReinforcementModel.UsesCapacity` (via queue/limits), `StationIncome`.
- Concrete entities: subscribes `Ship.OnRelease`, `DefendPlatform.OnRelease`, `MiningFacility.OnRelease`, `SpaceStation.Destroyed`, reads `transform.position` (plans 05 Q5, 10 Q1: factory return type).

## Findings

| # | Rule | File | Evidence |
|---|---|---|---|
| F1 | S1, C8 | `Entities/EnemyFaction/Controllers/EnemyFactionController.cs` | 4 actors in one class: production rules (shared with human), AI deployment design, AI base building, economy/cheat/telemetry. Git: of its last 15 commits, 7 are deployment/placement (`731b4b50f`, `59a2c0776`, `9d0f57830`, `9f891f9e7`, `b68d77339`, `fd7896e36`, `8aa5e460f`), 4 production rules (`14685b67e`, `b090c7cb4`, `d36c9bb5b`, `fc774bb4c`), 2 blackboard flags (`146e31811`, `8ead050de`) |
| F2 | A3 (true duplication) | controller + `EnemyUnitLimitModel` + `EnemyBuildQueue` | R1–R8, R12 copies (table above); `14685b67e` changed `PlayerFactionModel`, `FactionService`, `FactionUi`, `EnemyFactionController`, `EnemyUnitLimitModel` together |
| F3 | D1 placement / wrong folder | `EnemyFactionController.cs:20` | only back-edge from half A into `Services/Enemy`; it is an act-stage service living among models |
| F4 | X5, S5 | `EnemyFactionController.cs:140–162` | 22 ctor params; 9 concrete Battle types; factories return concrete entities |
| F5 | S1, hidden coupling | `Models/EnemyFactionModel.cs:25–36` | not a `Model` but `IModel`; mixes roster, station level, and 9 settable blackboard flags. Writers: controller (6 flags), `EnemyProductionStrategy` (`IsAtUnitCap`, `HasAssaultSurplus`, `CurrentLevel` `:128,131,1215`), `AiProductionSaveSource`, `StationLevelReplicatedState`, `HostedFactionLevel`. Readers: context builder, production, executor. Scheduler workers talk through mutable flags; result depends on worker order |
| F6 | D1 (Battle → EnemyAi) | `Entities/Units/Matchups/MatchupRules.cs:15,33`; `Services/ShipAbilities/AutoPowerCombatSnapshot.cs` | Battle types implement/use `IShipClassMatchups`, `ForceComposition`, `UnitCombatProfile`, `CombatMatchup` |
| F7 | D1 (Flow/Saves/Players → EnemyAi) | `Entities/Players/PlayerSlot.cs`, `PlayerSlotSave`, `SurvivalSetupSave`, `SurvivalSettings`, 3 presets, 5 menu files, `BattleOpponentLabels` | `EnemyAiDifficulty` named by 14 non-AI files (plans 03 F11, 04 F22) |
| F8 | D1 (Players → EnemyAi), S4 | `Services/Player/IPlayerRegistry.cs:25,37,60` | registry names `IEnemyStationCheat` |
| F9 | S4, temporal coupling | `Models/Objectives/EnemyZoneAllocator.cs:69–85` | 4 inputs passed as settable properties before `Allocate`; `EnemyFleetPlanModel.Evaluate` must precede `TrySelect` (`Tier`, `Wave` cached) |
| F10 | CQS | `Models/EnemyStrategicDecisionModel.cs:354–514` | `Evaluate(commit:false)` mutates then restores 5 fields; a dry run should not share the committing path |
| F11 | one type per file | `EnemyStrategicDecisionModel.cs` (4 types), `EnemyProductionDecisionModel.cs` (3) | AGENTS C# File Organization |
| F12 | wrong module registration | `Services/VContainer/Battle/Modules/CaptureSitesModule.cs:56`, `EconomyModule.cs:69–85` | AI types registered by Capture and Economy modules → one `EnemyAiRegistrations` (plan 02) |
| F13 | X1 (dev IO in gameplay) | controller, 14 `EnemyAiTelemetry.RecordEvent` calls | half B decides telemetry sink; here: deployment code builds strings per landing (allocation in hot path when telemetry is off — not measured) |
| F14 | fail-fast (AGENTS) | `EnemyFactionController.cs:831` → `:1071–1084` | expected situation (no spawn point, no base) thrown as `InvalidOperationException`, caught, refunded, logged as error |
| F15 | naming | 22 suffix words in half A + B | `Model`, `Rule`, `Rules`, `Latch`, `Gate`, `Commitment`, `Strategy`, `Evaluator`, `Allocator`, `Assessment`, `Smoother`, `Recorder`, `Ledger`, `Caution`, `Tuning`, `Profile`, `Saving`, `Plan`, `Tier`, `Mark`, `Rating`, `Budget` → vocabulary below |
| F16 | misnomer | `Enemy*` prefix | the same classes run allied AI (`AllyAi*`, hosted AI, `TeamAiCooperation`); "Enemy" is wrong for an ally. Rename = open question (churn) |
| F17 | C8 / CCP across halves | git, last 20 commits on half A | 18 of 20 also touched `Services/Enemy` (exceptions: `14685b67e` production rule, `2a932b5ec` tooltips/rating). The two folders change together → one module |

### SRP + Common Closure (C8)

| Group | Recent changes | Stays in group? | One actor? |
|---|---|---|---|
| `EnemyFactionController` + `EnemyBuildQueue` + `EnemyUnitLimitModel` | see F1 | No: production-rule commits also edit human `Faction` files; deployment commits also edit `ShipSpawnPoints`, `EnemyForwardSpawnAnchors`, placement service | No (4 actors) → split |
| `EnemyStrategicDecisionModel` + rules + snapshot | `fc774bb4c`, `84e655e23`, `fd7896e36`, `8aa5e460f` | No: each also edited `EnemyStrategicContextBuilder` (snapshot fields) | Yes (AI combat design) → keep; snapshot fields are the seam |
| Zone allocation (`EnemyZoneAllocator`, evaluator, objective, caution, plan, task rules) | `731b4b50f`, `fc774bb4c`, `174f6c7ab` | No: + planner, collector, context builder (B) | Yes (AI zone design) |
| Fleet plan (`FleetPlan/*`) | `fb97a0e64`, `5c3bf4614`, `fea0d9827` | No: + `EnemyProductionStrategy`, `FleetJobsData` (B), `FactionDefinition` (Battle, plan 13 F3) | Yes (AI production design) |
| Strike cycle (`EnemyStrike*`) | `64c24bd33` | No: + `EnemyStrikeCycleAssessor`, executor (B) | Yes |
| Force rating (`ForceComposition`, `CombatMatchup`, `UnitCombatProfile`) | `2614f45f9`, `fc774bb4c`, `9916c9ff8`, `2a932b5ec` | No: + `UnitCombatProfileCatalog`/`Factory` (B), tooltips, weapon data | **Two**: combat balance (shared with auto power, tooltips) and AI → supports the move to `Battle/Combat/Rating` |
- Conclusion: groups change **by concern across both halves**, never by pipeline stage. Supports a concern-first layout.

### Oversized models

| Type | Lines | Member groups | SRP verdict |
|---|---|---|---|
| `EnemyStrategicDecisionModel` | 560 (348 own) | types 1–212; constants 220–243; rule table 245–339; `Evaluate` 354–521 (filters, scoring, hunt-over-assault, disengage/stand-and-fight override, retreat latch, 8 s hold, dry-run restore); committed count 523–558 | one actor → **no split**; move 3 types out (F11); replace `commit:false` with a separate `Preview` (F10) |
| `EnemyZoneAllocator` | 448 | `Allocate` 117–188; win checks 192–222; trim + garrison 231–316; deploy zone 327–334; leftovers 341–367; fill 375–438 | one actor → **no split**; inputs as `EnemyZoneAllocationInput` struct (F9) |
| `EnemyFleetPlanModel` | 315 | tier/bill 85–118; evaluate 125–142; select 152–216; need/weights 223–254; entry lookup 263–313 | keep |
| `EnemyDefenseStrategy` | 270 | 4 selectors 20–126; type pick 177–201; scoring 226–268 | keep; rename |
| `EnemyBuildQueue` | 252 | pipelines + waves + holds | keep until Proposal 5 removes it |
| `ForceComposition` | 249 | accumulator | keep; move |

## Proposal

### 1. Split `EnemyFactionController` (actor named)

| New class | Actor | Content (current lines) | ≈ Lines |
|---|---|---|---|
| `EnemyProductionService` | production rules | purchase + gates (`235–297`, `995–1016`, `1033–1036`), queries (`111–138`), queue advance call, level/research/second-level completion, refunds (`1018–1101`), save restore/adopt (`664–697`, `968–975`), `Track`/release, reinforcement budget + `MustSpend` (`335–371`). Implements `IEnemyPurchaseProcessor`. Calls `PurchaseLimits` (plan 13). Hands finished ships/squadrons/structures to the deployment service | 380 |
| `EnemyDeploymentService` | AI deployment design | ship landing (`377–397`, `472–662`, ship branch `717–849`), squadron launch (`850–870`), capacity waiter (`898–937`), queue wave policy (`411–470`). Owns `ShipFactory`, `ISquadronLauncher`, `IShipSpawnPoints`/`AiDefenseSpawnPoints`, `IEnemyForwardSpawnAnchors` | 430 |
| `EnemyDeploymentRules` (static, pure) | AI deployment design | wave size, lone-unit release, capacity-waiter admission, tier escalation by held seconds, body-only capital refund rule | 90 |
| into `EnemyStructurePlacementService` (B) | AI base building | `TryGetStructurePosition` (`1108–1146`), second-station / miner / platform creation (`871–893`), destroyed-position records. Owns `SpaceStationFactory`, `MiningFacilityFactory`, `DefendPlatformFactory` | +90 there |
| removed | — | income → `StationIncomeSource` (plan 13 F2); cheat → shared `ForceUpgradeStation`; wing config (`303–310`) → `EnemySquadronCommander` reads `IEnemyAiStateProvider` and `EnemyFactionModel` itself; station telemetry (`313–320`) → telemetry service (B) | −60 |

- Keep `Controller<TModel>`? After the split none of the three needs the model base; the user keeps the base for `GameController`. Recommend plain classes (no `Controller` suffix: these are services, AGENTS architecture table).
- `Advance(float)` stays as the queue tick on `EnemyProductionService` (no test-only public member).

### 2. Split `EnemyFactionModel` (F5)

| Part | Target | Why |
|---|---|---|
| `CurrentLevel`, `CompleteLevelUpgrade`, level events, `IFactionLevelObserver` | shared station-level model in `Battle/Economy` (plan 13: "2 level models") used by human, AI, `HostedFactionLevel`, network, saves | removes Battle → EnemyAi edges from `HostedFactionLevel`, `AiStationLevelReplicatedState`, `StationLevelReplicatedState` |
| roster lookups (`ShipFactionData`…, `SecondStationData`, `IsAssaultCapital`) | `FactionRoster` (already injected) | read-only data |
| 9 flags | `EnemyProductionStatus` (EnemyAi, read-only interface for readers, one writer each) | make the worker-to-worker channel explicit |

### 3. Types used outside the AI → homes

| Type | Outside users | Home |
|---|---|---|
| `EnemyAiDifficulty` | `PlayerSlot`, saves, presets, menus, labels | `Battle/Players` as `AiDifficulty`; keep int values (persisted) — agrees with plans 03, 04 |
| `EnemyAiDifficultyProfile` | none | EnemyAi, R `EnemyAiDifficultyTuning` |
| `ForceComposition`, `CombatMatchup`, `UnitCombatProfile`, `IShipClassMatchups` (+ B: `UnitCombatProfileCatalog`, `UnitCombatProfileFactory`, `ForceCompositionBuilder`, `AbilityDamageRate`) | auto power, `MatchupRules`, ally markers | `Battle/Combat/Rating`, ns `EmpireAtWar.Battle.Combat` — agrees with plan 11 F6 |
| `UnitStrengthMark`, `EnemyFleetRating`, `EnemyTradeLedger`, `EnemyFightRecorder`, `EnemyReinforcementBudget` | none | EnemyAi (AI-only rating policy) |
| `EnemyFactionModel` | 5 (above) | split (Proposal 2) |
| `EnemyUnitLimitModel`, `EnemyFactionController` | `AiProductionSaveSource`, `EconomyService` | AI-internal; move `AiProductionSaveSource` into EnemyAi (it is the AI save hook; Saves keeps the `ISaveSource` contract); `EconomyService` edge goes with F2 of plan 13 |
| `IEnemyStationCheat` | `IPlayerRegistry` | delete (Proposal 1) |
| `EnemyStrategicState/Decision`, `HostileIntelModel`, `HostileSighting` | `AllyAiMarkerSource`, `AllyAiMarkerEmitter` | move those 2–3 marker classes into EnemyAi (`Cooperation/`) |
| `EnemyCounterProductionModel`, `EnemyFleetPlanModel`, `EnemyProductionDecisionModel`, `EnemyDefenseStrategy`, `EnemyStrategicDecisionModel` | composition modules | registrations → `EnemyAiRegistrations` |

- **Disagreement with plan 03 F11 / Proposal**: plan 03 moves `MatchupRules.GetPreference` scoring into EnemyAi. Once `ForceComposition` and `IShipClassMatchups` sit in `Battle/Combat/Rating`, `MatchupRules` names no EnemyAi type and the scoring can stay with the matchup data (tooltips also read `MatchupRules`). Recommend plan 11's move only.

### 4. Vocabulary (one meaning per word)

| Word | Meaning | Stage |
|---|---|---|
| `Snapshot` | immutable input of one decision (struct) | sense → decide |
| `Decision` | immutable output of one decision | decide → act |
| `Model` | pure C# decider; `: Model`; may keep state or buffers between calls | decide |
| `Rules` | static pure functions, no state | decide |
| `Latch` | time-based hold of one bool/id with enter/exit conditions | decide |
| `Memory` | remembered observations that age out | decide (input store) |
| `Tuning` | designer constants per difficulty or asset | data |
| `Builder` | builds a snapshot from live entities | sense |
| `Commander` | issues unit orders | act |
| `Service` | acts on the world without unit orders (buy, land, place) | act |
| `Telemetry` | writes diagnostic rows | — |

- Not used: `Strategy`, `Evaluator`, `Assessor`, `Assessment`, `Allocator`, `Planner`, `Executor`, `Controller`, `Gate`, `Commitment`, `Saving`, `Caution`, `Recorder`, `Ledger`, `Smoother` (and never `Director`, `Flow`, `Sequence`, `Orchestrator`).
- Rename map, half A (prefix kept; see open question 2):
  - `EnemyFactionController → EnemyProductionService + EnemyDeploymentService` (Proposal 1)
  - `EnemyAiDifficulty → AiDifficulty` (moves); `EnemyAiDifficultyProfile → EnemyAiDifficultyTuning`
  - `EnemyDefenseStrategy → EnemySatelliteChoiceModel`; `EnemyDefenseSnapshot/Pad/Option/Choice → EnemySatelliteSnapshot/Pad/Option/Decision`
  - `EnemyZoneAllocator → EnemyZoneAllocationModel`; `EnemyZoneEvaluator → EnemyZoneRatingModel`; `EnemyZoneAssessment → EnemyZoneRating`; `EnemyZoneObjective → EnemyZoneSnapshot`
  - `EnemyZoneCaution → EnemyZoneHistoryMemory`; `HostileIntelModel → HostileIntelMemory`
  - `EnemyZoneScoutGate → EnemyZoneScoutLatch`; `EnemyTargetCommitment → EnemyTargetLatch`; `FleetPlanSaving → FleetSavingLatch`
  - `EnemyAdvantageSmoother → EnemyAdvantageLatch` (it holds a pending drop; filter part stays)
  - `EnemyFightRecorder → EnemyFightMemory`; `EnemyTradeLedger → EnemyTradeMemory`
  - `EnemyStrikeCycleInput → EnemyStrikeCycleSnapshot`; `EnemyStrikeGroupRules → EnemyStrikeGroupModel` (holds buffers); `EnemyTaskForceSelectionModel` keep
  - `EnemyFieldCapacityRule → EnemyFieldCapacityRules`; same `Rule → Rules` for `MustSpend`, `RepairPlatform`, `Scuttle`; `EnemyPlatformTier → EnemyPlatformTierRules`; `EnemyStrategicRule` keep (instance = one rule)
  - Half B words (`Executor`, `Planner`, `Assessor`, `Collector`, `Strategy`) → half B maps them (`EnemyTaskForceExecutor → …Commander`, `EnemyProductionStrategy → EnemyProductionModel`+`Builder`…).
- New names: 0 existing uses (grep 2026-12-02), except `EnemyProductionService` must not collide with half B's choice for `EnemyProductionStrategy`.

### 5. `Battle/EnemyAi` layout: by concern, not by stage

- **Recommend concern sub-folders, one namespace `EmpireAtWar.Battle.EnemyAi`** (sub-folders without sub-namespaces, as plans 05, 13). Stage shows in the suffix (vocabulary).
- Why: F17 + C8 table — every concern change crossed sense, decide and act together (fleet plan `fb97a0e64`, strike cycle `64c24bd33`, zones `fc774bb4c`). A stage layout (`Sense/`, `Decide/`, `Act/`) would put every such commit into 3 folders and leave 40–60 files per folder. Purity is already guaranteed per type by the `Model` rule, not by a folder.
- Avoid: keeping two root folders (`Entities/EnemyFaction`, `Services/Enemy`) — the current split has no rule (F3) and 18 of 20 commits touch both.

```
Battle/EnemyAi/
  Core/         EnemyAiDifficultyTuning, EnemyProductionStatus (ex EnemyFactionModel flags), scheduler, stagger, telemetry, ResponseCurve
  Intel/        HostileIntelMemory, HostileSighting, IntelConfidence, team intel/picture, armada tracker, patrol memory
  Rating/       UnitStrengthMark, EnemyFleetRating, EnemyTradeMemory, EnemyFightMemory, EnemyReinforcementBudget, EnemyAdvantageLatch
  Fleet/        EnemyStrategicDecisionModel + Snapshot/Decision/State/Rule, latches (Recovery, LastStand, Target), FleetCohesion,
                context builder, task groups, planner, unit commander, task force + selection
  Fleet/Strike/ EnemyStrikeCycleModel + Snapshot/Phase, EnemyStrikeGroupModel, EnemyStrikeFallbackRules, EnemyHitAndRunTuning, assessor
  Zones/        EnemyZoneSnapshot, EnemyZoneRatingModel, EnemyZoneAllocationModel, EnemyZoneHistoryMemory, EnemyZoneScoutLatch,
                EnemyZonePlan, EnemyZoneTaskRules, collector, hold assessor, capture objectives
  Production/   EnemyProductionDecisionModel, FleetPlan/*, EnemyCounterProductionModel, EnemyUnitLimitModel, EnemyBuildQueue,
                EnemyProductionService, EnemyDeploymentService, EnemyDeploymentRules, forward anchors, AiDefenseSpawnPoints (plan 05),
                super weapon purchase, AiProductionSaveSource
  Structures/   EnemySatelliteChoiceModel + structs, EnemyPlatformTierRules, EnemyRepairPlatformRules, placement service, site construction
  Wings/        squadron commander, capture assignments, wing group/pricing/order rules
  Cooperation/  TeamAiCooperation, EnemyAllySiegeLatch, AllyAi markers (from TacticalMarkers)
  Abilities/    EnemyShipAbilityController
```

- Types in half A that are really act-stage services: `EnemyFactionController` (all of it), `EnemyBuildQueue` (production act state). Everything else in half A is decide-stage.
- Half B types that look like decide-stage models (pure or `Vector3`-only, no entity refs; grep check): `EnemyStationPressureTracker`, `EnemyPatrolMemory`, `EnemyWingPricing`, `EnemyWingOrderRules`, `EnemyAttackTargetRules`, `HostileArmadaTracker`, `EnemyZoneHoldAssessor`. Half B confirms.

### 6. Interfaces (C6)

- Delete: `IEnemyStationCheat` (Proposal 1); default members of `IEnemyPurchaseProcessor` after the split (B owns the interface).
- Move: `IShipClassMatchups` → `Battle/Combat/Rating` (boundary to `MatchupRules`).
- Keep: `IFleetJobs`, `IFleetTemplates`, `IFleetUnitStatus` (input ports that keep `EnemyFleetPlanModel` free of assets and live roster, D2); `IEnemyHitAndRunSettings` (1 impl + test; low-value delete candidate).
- Add: none. `EnemyDeploymentService` and `EnemyProductionService` stay concrete inside the feature.

### 7. Order of work

1. Pure moves: folder + namespace, file splits (F11), registrations → `EnemyAiRegistrations` (F12), unused imports. No behaviour change. Tests: `EnemyAi`, `Composition`.
2. Rating move to `Battle/Combat/Rating` with plan 11; `AiDifficulty` move with plans 03/04 (`[MovedFrom]` not needed: enums are serialized as ints; verify presets/assets).
3. Controller split (Proposal 1) + `EnemyDeploymentRules` + `EnemyFactionModel` split. Behaviour-neutral by design; needs `EnemyAi`, `Economy`, `GameFlow` runs and a user battle check.
4. Renames (vocabulary) — after 3, one rename commit per concern folder.
5. AI on the human production path (Proposal "AI as an actor") — after plan 13 waves B, C.

### 8. Tests affected (not run)

- `EnemyAi` (51 files in `Tests/Editor/EnemyAi`), heaviest: `EnemyFactionControllerLifecycleTests` (split → `EnemyProductionServiceTests`, `EnemyDeploymentServiceTests`, `EnemyDeploymentRulesTests`; most fakes shrink), `EnemyUnitCommanderTests`, `EnemyStrategicDecisionModelTests`, `EnemyDecisionStabilityTests`, `EnemyDecisionSchedulingTests`, `EnemyZoneAllocatorTests`, `EnemyZoneEvaluatorTests`, `EnemyZoneCautionTests`, `EnemyProductionDecisionModelTests`, `EnemyUnitLimitModelTests`, `EnemyFleetPlanModelTests`, `FleetPlanSavingTests`, `FleetJobsDataTests`, `EnemyDefenseStrategyTests`, `EnemyStrikeCycleModelTests`, `EnemyStrikeGroupRulesTests`, `EnemyStrikeFallbackPointTests`, `EnemyTaskForceSelectionModelTests`, `EnemyStrengthRatingTests`, `EnemyStrengthAndSpendRuleTests`, `EnemyRecoveryLatchTests`, `EnemyAllySiegeLatchTests`, `HostileIntelModelTests`, `MatchupRulesPreferenceTests`, `EnemyStructurePlacementServiceTests`, helpers `TestFleetJobs`, `TestFleetUnits`, `TestHitAndRunSettings`.
- `Combat`: `CombatMatchupTests`, `NeutralShipClassMatchups`, `WeaponLoadoutBakeTests`. `Navigation`: `FleetCohesionTests`, `ShipArchetypeRouteSweepTests`. `Capture`: `CaptureStrengthBuilderTests`.
- `GameFlow`: `BattleSaveServiceTests`, `BattleSaveRepositoryTests`, `BattleSetupSaveTests`, `BattleVictoryServiceTests`, `GameControllerTests`, `MatchSessionTests`, `PlayerSaveTests`, `SkirmishModelTests`, `SurvivalCoopTests`, `SurvivalGameplayTests` (mostly `EnemyAiDifficulty`).
- `Economy`: `PlayerFactionProductionTests`, `ProductionAccessTests`. `Core`/`Composition`: `RealEntityCompositionTests`, `PlayerCoreInstallerTests`, `BattleAssetPreloaderTests`. `Map`: 7 fixtures (difficulty in setups). Others: `FactionAudioDomainEventTests`, `FocusFireSettingsTests`, `SuperWeaponCooldownReplicationTests`, `TacticalMarkerRepliesTests`, `TestPlayers`.
- New tests: `EnemyDeploymentRules` cases from local inputs (no shipped balance numbers); AI reserve counted for victory (Possible defect 1) once decided.
- Categories: `EnemyAi`, `Combat`, `Navigation`, `Capture`, `GameFlow`, `Economy`, `Core`, `Composition`, `Map`, `Audio`, `BattleInput`, `Networking`.

## Risks

- **Deployment behaviour is tuned by battle logs** (rounds 5–10, W38/W56/W68): moving landing code must keep order of checks exactly; `EnemyFactionControllerLifecycleTests` is the safety net and is fake-heavy.
- **Telemetry row names** (`deployment`, `spawnAttempt`…) feed `Tools/BattleAudit`; keep strings through renames.
- **Saves**: `PlayerSave.PendingBuilds`, `PaidSquadrons`, `AdditionalStationsBuilt`, `EnemyAiDifficulty` ints in `PlayerSlotSave`/`SurvivalSetupSave`. Pure moves are safe; Proposal "AI on human path" changes the save format → migration.
- **Network**: `AiStationLevelReplicatedState` reads `EnemyFactionModel`; the level split touches replication.
- **Rename churn**: ~145 files, 51 test fixtures, telemetry dashboards. Do renames per concern after behaviour work, not mixed.
- Gameplay rules to keep (user): dreadnought turn 3–5°/s, ships ignore squadrons except AA corvettes/frigates, idle units never move on their own, no stances. Nothing here changes unit behaviour; the AI keeps issuing explicit orders.

## Open questions

1. Forward landing beside own ships / fighting group / ally rear ring: AI-only privilege (separate AI placement rule), or a rule for both sides? Decides whether AI deployment can use `IReinforcementCommandHandler.Deploy`.
2. Prefix: keep `Enemy*` (low churn) or rename to `Ai*` (correct for allied AI, ~145 files)? Folder name `Battle/EnemyAi` is approved; `Battle/Ai` would match `Ai*`.
3. Accept the vocabulary table (11 words) and the concern-first layout?
4. `EnemyFactionModel` level → shared station-level model with the human (needs plan 13 agreement)?
5. `MatchupRules` scoring: stay with the data (this review) or move to EnemyAi (plan 03)?
6. AI on the human production path (`ProductionService` + `ReinforcementModel` reserve): wanted at all, or keep the AI queue and share only `PurchaseLimits`?

## todo answers

- `Entities/EnemyFaction/Controllers/EnemyFactionController.cs:39` — `//todo: why we have here spawn logic`
  - **Answer:** no design reason; history. The controller owned the queue completion callback, so each AI round added landing code there (≈ 470 lines, 6 landing modes, 5 escalation tiers, 4 concrete factories).
  - **Fix:** `EnemyDeploymentService` (ship/squadron landing, ~430) + `EnemyDeploymentRules` (pure, ~90) + structure creation into `EnemyStructurePlacementService`; production keeps buy/queue/refund (~380). Later the AI can land through the human reinforcement path (Proposal, open q. 1).
- No other `todo` in half A (`grep -rni todo Entities/EnemyFaction`, 2026-12-02).

## Possible defects (code read only; none reproduced)

1. **AI finished-but-held units do not count as a pending reserve for "destroy the fleet" victory.** `BattleVictoryModel.cs:126–129` checks `player.HasPendingReinforcement` → `PlayerRegistry.cs:122–125` reads only a registered `ReinforcementModel`; `AiPlayerScope` registers none (only `HumanPlayerScope:78` registers `ReinforcementService`). The AI's own `EnemyFactionController.HasPendingReinforcement` (`:113`) has 0 production readers. An AI whose base fell, with 0 units on the map and ships held for capacity (`HoldForCapacity`) counts as defeated; a human in the same state does not. Severity low (needs dead base + held reserve).
2. **Level 1 blocks the minimum fleet.** `EnemyProductionDecisionModel.cs:150–151, 182–184`: at `CurrentFactionLevel == 1` the level is always due, so with 0 ships and money below the level price the category is `None`. Audit P2 for levels ≥ 2 is **fixed** (`!NeedsMinimumFleet` gate). Overrides in `EnemyProductionStrategy` not traced.
3. **Ally-siege platform loses its siege role after one failed search.** `EnemyFactionController.cs:1113–1116`: `_allySiegeBuilds.Remove(request)` runs before the siege position search; if no siege point is found the platform is placed as ordinary (or retried as ordinary), although the comment says this happens only once the siege is over.
4. **Expected failure reported as an error.** `:831` throws when a ship cannot land without a base; `:1071–1084` catches, refunds, `Debug.LogError` per ship.

### Audit items in half A re-checked (2026-12-02)

| Audit | Status | Evidence |
|---|---|---|
| P2 level due blocks minimum fleet | Changed (fixed ≥ level 2; level 1 remains, defect 2) | `EnemyProductionDecisionModel.cs:182–188` |
| P11 "none waiting" vs `CountUnfinished > 1` | Confirmed unchanged | `EnemyFactionController.cs:132` |
| A6 `IsCleared` counts units | Changed: now "no armed hostile" (`Defenders.IsEmpty && StaticDefenders == 0`) | `EnemyZoneAllocator.cs:94–97` |
| A1 stall clock 1.25 | not in half A (constant removed per [[Architecture/Enemy_AI_Objectives]]) | — |
| D2 recovery exit literal 1.0 | Confirmed | `EnemyRecoveryLatch.cs:43` |
| D3 raid commit literal 2, `OwnShipCount ≥ 6` | Confirmed | `EnemyStrategicDecisionModel.cs:549`, `:332` |
| I2 confidence curve not monotonic | Confirmed (0.5 at 55 s, ≈0.34 at 67 s, 0.5 at 90 s) | `IntelConfidence.cs:23–28` |
| I5 `AddShare` adds full `UnitCount` | Confirmed | `ForceComposition.AddShare` (last lines) |

## Not verified

- No Unity run, no tests, no diagram (needs the Editor; 3+ types change → diagram due in synthesis).
- Counts are whole-word grep; Serena not used. Common member names (`Skip`, `Select`) may be over-counted.
- Unused `using VContainer` / `Services.Saves` in the controller: not compiled.
- Possible defects 1–4: code reading only. `EnemyProductionStrategy` overrides after `Evaluate` (half B) not traced for defect 2.
- `EnemyZoneObjective.Reset` does not clear `Defenders`/`OwnSupport`; the collector clears `OwnSupport` (`EnemyZoneObjectiveCollector.cs:174`) and rebuilds `Defenders` in `BuildDefenders`, and `EnemyStrategicContextBuilder.cs:727` adds route defenders afterwards. Whether route defenders accumulate across cycles not traced.
- Telemetry string allocation cost when telemetry is off: not measured.
