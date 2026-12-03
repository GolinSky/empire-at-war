---
category: Refactoring
status: in-progress
created: 2026-12-03
tags:
  - refactor-plan
  - prep
---
# Clean Architecture Refactor — W6 Prep (class splits)

Prep for [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves]] → `### W6 — Class splits`. That note is the authority; this is execution detail. Per-class designs: [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves - W6 Prep - Classes]].

- Source read 2026-12-03, read-only, while W4 was moving files. **Symbols are the primary reference**; paths are "current location (may move in W4)". `EnemyFactionController` already moved to `Battle/EnemyAi/Controllers/` (W4 step 15, `11f8bd3b2`).
- Line counts are `wc -l` on 2026-12-03 (S1 counts are from 2026-12-02 and run ~5–10 lines higher).
- Not verified: anything needing Unity (compile, Burst, Play Mode), and the post-W5 shape of `BattleScope`, `HangarComponent`, the networking and tooltip contracts. Re-check each class against live code at its step.

## Goal

- Split the W6 classes with **no behaviour change**: same events in the same order, same tick and lifecycle order, same RNG call sequence, same hot-path layout (Q7).
- One commit per class (AI builder: ~10 sub-commits, see below). Test edits go in the same commit (speed rule 7). Compile only per step; tests once at wave end.

## Rules for every W6 step

1. **Build pieces with `new` inside the owner** (ctor, `Construct` or field initializer) unless the class notes say "register". Then installers, `Construct` signatures and test constructions stay the same in most splits.
2. **No new lifecycle interfaces on pieces.** No piece implements `ITickable`, `ILateTickable`, `IPostTickable`, `IInitializable` or `ILateDisposable` unless its class section says so. The owner calls the pieces from its existing entry points in today's order.
   - `BattleScopeTickOrderSnapshotTests` lists `CaptureSitesSystem` (2nd), `SettingsRouteUiController` (23rd), `MarkerInputController` (30th) and `PerformanceAnalyticsSampler` (31st) as order-0 Tick entries. Their type names and registration positions must stay.
3. **No interfaces between pieces** on hot paths (Q7 P48, P97). Pieces are `internal sealed`; tests reach them through `internal` members.
   - `InternalsVisibleTo("Assembly-CSharp-Editor")` already exists in `WeaponTargetSelectionJob.cs` (Q7 P45 wants it in `AssemblyInfo.cs`; not a W6 item).
4. **Move code verbatim.** No formula merge, no "unify the 3 copies", no duplicate-helper merge: that is W7. Where two pieces need the same one-line private helper, copy it and list it for W7.
5. **Keep order-sensitive sequences in one place:**
   - subscribe/unsubscribe order;
   - `UnityEngine.Random` call count and order (global stream);
   - `Release`/`LateDispose` order;
   - order of issued AI orders and of telemetry rows.
6. **Profiler markers:** explicit `ProfilerMarker` strings stay at the same call sites. Lifecycle markers `<FullName>.<Phase>()` change only when the ticking type changes; record old → new in the wave evidence (Q7 guard rail 4).
7. **BattleAudit reflection paths stay valid:** do not rename `Ship._orders`, `ShipOrderRunner._stateMachine`, `ShipNavigationService._planQueue`, `ShipMoveComponent._hasQueuedPlan` (`Tools/BattleAudit/README.md` ~`:125`). `FindObjectsByType<WeaponComponent>` and `FindObjectsByType<Squadron>` need the type names unchanged.
8. **Member order** (code conventions): apply to new files and the moved blocks; do not reorder untouched members of the owner in the same commit (smaller diff to review).
9. **Fixture names stay**, even when the class under test becomes a piece (inventory and categories are unchanged until W9).
10. **New `.cs` files:** `AssetDatabase.Refresh()` before recompile (speed rule 9). One type per file.

## Scope check against the live code (flags)

| W6 item | Verdict | Reason / action |
|---|---|---|
| `SimulationResetService` | **Drop from W6 if W5-f lands as planned** | 63 lines, one method. W5-f (S1 rows 46/207) already replaces its body with `IBattleResettable` entries. At W6 start: if the class still exists unchanged, ask whether W5-f was skipped; do not do the `IBattleResettable` change here, because reset order is behaviour (Q7 P27). |
| `UnitMiniMapMarks` (battle-wide, replaces `MiniMapUnitMarkerPresenter`) | **Not structure-only; ask the user** | Q5 itself calls it a behaviour wave. Today there is one presenter per entity (`EntityInstaller.Register`, `.WithParameter(miniMapMarkOverride)`), with `IRespawnable`/`IDespawnable` pool hooks. A battle-wide version changes when markers are added (`EntityAdded` timing vs entity-scope `Initialize`), the order of `SlowTickService._tickables` (the spread interleaves with `FogVisibilityComponent`), and `MiniMapData.Markers` insertion order. Default: move to W8 as its own step; W6 skips it. |
| `OnlineMatchService` → 7 classes | **Reduce scope or add an 8th type; run last, after W5-g** | ~12 state fields (`Role`, `IsInBattle`, `HasBegun`, `BattleGeneration`, `_attempt`, `_recovering`, `_leaving`, `LastError`, the shared `OnlineLobby`, `_loaded`) are read and written across 4–6 of the planned pieces, and `ResetMatch`/`CloseSession` reset them in one sequence. A faithful split needs an `OnlineSessionState` type that plan 17 does not list. Default: split only `OnlineTransport`, `ReconnectClient`, `ReconnectHost`; lobby and launcher stay in the facade. |
| `WeaponComponent` → 4 pieces | Do it, smaller gain | Orchestration (`ApplyTarget`, `ApplyReset`, `RemoveTargetsOf`, `OnGroupDestroyed`, `RebuildCandidates`) must stay in the component: each runs "targets → `Bump` → `CancelWaits` (reads `_retryAt`, calls `Random`) → table op". The component ends at ~600 lines, not ~350. `WeaponDamage` saves ~10 lines; optional. |
| `ShipOrderRunner` extractions | Do `ShipOrderPace` + static `ShipEngagement.FireRangePoint`; keep `FindReplacement` in the runner | As a static, `FindReplacement` needs ~11 params plus the 2 scratch lists. Optional `IShipMovementDiagnostics` ctor param costs 15 test call edits for little gain. |
| `EnemyStrategicContextBuilder` (10 classes) | Do it, with 2 corrections | (1) Plan 16B's shared `EnemyFleetSituation` would merge per-task-group state: only 7 fields are per-AI (`_root.`), so it holds only those. (2) `EnemyNearbyForces` must be an instance, not static: its cached predicate reads instance scratch (P97). Add holder `EnemyGroupForces`. |
| `EnemyFactionController` → production / deployment / rules | Do it, cut differently | Cut at "purchase/queue/tick" vs "completion": deploy code calls the queue (`HoldForCapacity`, `Retry*`, `RemoveAll`) and refunds. A purchase-vs-deploy cut creates a cycle. Keep `TryGetStructurePosition` out of `EnemyStructurePlacementService` (it would widen an interface with many fakes). |
| `EnemySquadronCommander` | Do it, add `EnemyWingAssignments` | `IssueOrder`/`Release` read the assignment tables that every planner writes. |
| `UnitOrderService` | Do it; no merge of the 3 `Create*Clusters` | `IMoveFacade`, `IAttackFacade` and `IAttackMoveFacade` share no base with `WorldPosition`/`NavigationRadius`/`PaceSpeed`; a merge needs a new interface or delegates (P73). |
| `ReinforcementService` | Do the authority/drag split; leave the hazard tooltip in the drag class | Moving the tooltip to `ReinforcementUiController` (Q5) changes when it shows/hides. Moving drag state out of `ReinforcementModel` breaks `OrderCursorService` reads (`IsTrySpawning`, `CanDeployPreview`). |
| `PerformanceAnalyticsSampler` → UGS + `BattleHitchMonitor` | Do it as an owned dev-only helper, not a second tickable | A second tickable adds a snapshot entry. In dev builds the hitch gate (`TryObserveHitchFrame`) decides whether the UGS histogram gets the frame, and `_history.ObserveFrame` reads `_frames.WorstSeconds`. Separate histograms (plan 01 F7) would change both. Gain is ~30 lines. |
| `SettingsRouteUiController` | Do `DisplayChangeConfirmation` + `SettingsTooltips` only | `DisplayConfirmationCountdown` already exists. "Screen text from `IDisplayOptions`" and "key-conflict check → settings apply" (plan 20) are contract changes, not W6. |
| `CaptureSitesSystem` | Build-selection split only | `*System → *Service` rename and plain-class change are not approved (H17). |
| `ThreatNotifier`, `SkirmishScreenText`, `HangarComponent`, `Squadron`, `EnemyProductionStrategy`, `EnemyTaskForceExecutor` | As planned | See the class notes. |
| `MarkerInputController` split (S1 E row) | Not in the W6 list → not done | S1 lists it as W6 (Q5), the waves note does not. Ask if wanted; it is the 30th order-0 tickable (keep the name of whatever stays registered). |

## Dependencies on earlier waves

- **W4 done** before W6 starts (paths, namespaces, `DependencyModules.txt`).
- **W5-k** moves the guard-carrier rule into `HangarComponent`. Design the `HangarAirWing` split on post-W5 code.
- **W5-e** (tooltips built by UI) and **W5-g** (`ILobbySeating`, networking interfaces) remove the dependency-exception lines that `ReinforcementService` (8 R3 tooltip lines) and `OnlineMatchService` (3 R4 `SkirmishModel`/`SkirmishLobbySnapshot`/`SkirmishLobbySeat` lines) carry. Without them, the split moves each line to a new source type. The dependency test reads that as "stale + new violation", which by rule stops and asks.
- **W5-j** splits `BattleScope` registrations. Registration sites below name today's owner (`BattleScope`, `BattleNotificationRegistrations`, `CaptureSitesModule.ConfigureBattle`, `EconomyModule.ConfigureAi`, `HumanPlayerScope.RegisterPlayerServices`, `ShipInstaller`, `SpaceStationInstaller`, `SquadronInstaller`, `ProjectScope`); find the line by type name after W5-j.
- **W5-f** handles `SimulationResetService` (see flags).

## Recommended order

Least risk and fewest shared files first; AI splits contiguous so one BattleAudit pair brackets them; the two hot-path splits late; networking last.

| # | Class | Commits | Why here |
|---|---|---|---|
| 1 | `PerformanceAnalyticsSampler` | 1 | 109 lines, no test reflects it |
| 2 | `ThreatNotifier` | 1 | No direct test; 1 registration line |
| 3 | `SkirmishUi` → `SkirmishScreenText` | 1 | View-only; prefab test is the guard |
| 4 | `SettingsRouteUiController` | 1 | Two scopes register it; snapshot entry |
| 5 | `HangarComponent` → `HangarAirWing` | 1 | Smallest entity split; needs W5-k |
| 6 | `UnitOrderService` | 1 | Ctor unchanged, no reflection |
| 7 | `CaptureSitesSystem` → `CaptureSiteBuildSelection` | 1 | 1 test helper edit; snapshot entry |
| 8 | `ShipOrderRunner` → `ShipOrderPace` (+ `FireRangePoint`) | 1 | No reflection on the runner |
| 9 | `Squadron` → `SquadronOrderRunner` + `SquadronPace` | 1 | Rewrites `SquadronTargetSelectorTests` reflection |
| 10 | `ReinforcementService` | 1 | 5 caller files + 2 test files; needs W5-e or the "ask" |
| 11 | `EnemyFactionController` | 1 | AI block starts (BattleAudit baseline before this, see below) |
| 12 | `EnemyProductionStrategy` | 1 | No test edits |
| 13 | `EnemyTaskForceExecutor` | 1 | No reflection |
| 14 | `EnemySquadronCommander` | 1 | 19 reflected names |
| 15 | `EnemyStrategicContextBuilder` | ~10 | One extraction per compile-only sub-commit |
| 16 | `WeaponComponent` | 1 | Highest hot-path risk (Q7 P47) |
| 17 | `OnlineMatchService` (reduced) | 1–3 | After W5-g; two-PC check |
| — | `SimulationResetService`, `UnitMiniMapMarks`, `MarkerInputController` | 0 | See flags |

- Rule "one commit per class" bends for #15 (4,018 lines): ~10 sub-commits, each compiling, all inside the W6 window.

## End-of-wave test run (once)

- Categories touched, by class:
  - `Combat`, `Ships`, `Squadrons`, `Navigation`, `Balance` (`BalanceSharedMountTests`): #5, #8, #9, #16.
  - `EnemyAi`, `Economy`, `GameFlow`: #6, #10, #11–#15.
  - `BattleInput`: #6, #10. `Capture`, `Networking`: #7, #17. `Audio`: #10 (`FactionAnnouncementService` subscribes to reinforcement events).
  - `Ui`: #2, #3, #4, #7, #10, #17. `Core`: #1 (`BattlePerformanceCaptureReportTests`), #10.
- **Union:** `Combat,Ships,Squadrons,Navigation,Balance,EnemyAi,Economy,GameFlow,BattleInput,Capture,Networking,Audio,Ui,Core,Composition`, then `-TestName DependencyDirectionTests`.
- Cost: 15 passes × ~15 s + `Composition` ~60 s ≈ 4.5 min, about the full suite (~5 min). **Ask the user at wave end** whether to run the full EditMode suite instead (the full suite needs the user's ask).
- `BattleScopeTickOrderSnapshotTests` (in `Composition`) must pass unchanged. The W5-j Survival and Simulation snapshots must pass unchanged too.
- No `NavigationExhaustive`, `MapExhaustive` or explicit sweeps.

## BattleAudit before/after (user runs; agents do not enter Play Mode)

- **When:** baseline on the commit before step 11 (or at wave start, so the same pair also covers #8, #9 and #16); comparison on the wave-end commit. Not per class.
- **Setup, identical both sides:** same map seed (`seed` column of `BattleTelemetry/<scene>_<time>_map.csv`), factions, AI difficulty and count, Editor or Development Player, time scale 1, same battle length (~12 min).
  - Two matches: 1v1 vs AI with the human holding at home; one match with an allied AI (team requests, siege, armada).
  - **Run the baseline twice** to measure noise. AI decisions are not deterministic across runs, so rows will not match one-to-one. Exact decisions are guarded by the `EnemyAi` fixtures.
- **Compare:**
  1. Perf CSV at the same battle minute (`BattlePerformanceCapture.StartCapture(60)`), then `python Tools/BattleAudit/battle_audit.py csv <after>.csv <before>.csv`: frame median/p95, `ship_order_tick_ns`, `squadron_order_ns`, `TargetRequests`, `DueRecords`, `pool_*`.
  2. Profiler, 90 frames (`render_audit_profiler` → `battle_audit.py profiler <summary.json>`):
     - AI: `EnemyAI.Scheduler.Tick` (p95), `EnemyAI.Production.Evaluate`, the 5 `EnemyAI.Context.*`, `EnemyAI.Ship.{Build,Executor,AssessStation,Decision.*,Reconcile,Telemetry}`, `EnemyAI.Squadron.Periodic`/`Launch.<id>`, `EnemyAI.WorldSnapshot.Rebuild`, `EnemyAI.Placement.*`, `Battle.Enemy.Build`.
     - Combat/squadrons (#9, #16): `Battle.Combat.*`, `TargetBatch*`, `DueBatch*`, `WeaponTick`, `WeaponTryFire`, `WeaponRebuildCandidates`, `Battle.Squadron.*`.
     - Lifecycle `<FullName>.Tick()`: `EnemyFactionController` → `EnemyProductionService` (AI scope). Map old → new.
  3. Allocations, 40–80 frames: `battle_audit.py decoder allocations <first> <last> …`. GC bytes per frame must not rise; no new piece type in allocation stacks.
  4. `_ai.csv` per AI player: count of each `kind` per minute; share of time per `state`; first 15 `purchaseAccepted` units; `tier=`/`anchor=` shares on deployment rows; `reason` formats byte-identical. No kind appears or disappears; differences within baseline noise.
  5. `_ai_orders.csv`: order counts per type; `battle_audit.py combat-facing <orders.csv>`: stern-facing share within noise.
  6. Outcome and console: same winner, similar length; no new `[EnemyAI:*]` warnings or errors.
- AI-scope tick order is not pinned by any test (`EnemyFactionController` registers in `AiPlayerScope`, not the battle scope). If in doubt, read `OrderedLifecycleCoordinator._tickables` of `AiPlayerScope` by reflection in both builds and compare.

## User checks at wave end (one list)

- One skirmish vs AI (all HUD screens touched: notifications, settings in battle and main menu, skirmish setup, capture-site build selection, reinforcement drag/deploy, carrier launches).
- The BattleAudit comparison above.
- Two-PC session if #17 runs: join, ready, start, kick, rejoin within the grace period, rejoin after it expires, host leave.
- In game: dreadnought turn 3–5°/s; idle ships do not move; only AA ships target squadrons; fighter guns fire from the current pose.

## Open questions (ask once, at wave start)

> [!done] Answered 2026-12-03 (user): defaults taken for 1, 2, 4, 5, 6, 7; 3 → lines surviving W5 may be renamed to the new class; 8 → union of categories, no full suite. Recorded in the parent plan, W6.

1. `UnitMiniMapMarks`: move to W8 as a behaviour step (default), or keep in W6 as a rewrite?
2. `OnlineMatchService`: reduced 3-piece split (default), or approve an 8th type `OnlineSessionState` for the full 7-class split?
3. Dependency exceptions: if W5-e/W5-g have not removed them, may the 11 R3/R4 lines be retargeted to the new types (`ReinforcementDragPlacement`, `LobbyHost`)?
4. New names (H15 role words): `Enemy` prefix + plan words (`…Picker`, `…Orders`, `…Cohesion`, `…Situation`, `…Safety`, `…Patrol`, `EnemyTaskForceMemory`) plus the 2 extra holders `EnemyGroupForces`, `EnemyWingAssignments`. Keep `EnemyProductionStrategy`, `EnemyTaskForceExecutor`, `EnemyStrategicContextBuilder` names in W6 (default yes).
5. `ShipOrderRunner`: keep `FindReplacement` in the runner (default) and skip the `IShipMovementDiagnostics` ctor param (default)?
6. `SquadronOrderFacade`: forward through `Squadron` (default, fewer files) or call the runner directly (plan 09)?
7. `SimulationResetService` and `MarkerInputController`: confirm both are out of W6.
8. End-of-wave run: union of 15 categories or the full EditMode suite (similar time)?
