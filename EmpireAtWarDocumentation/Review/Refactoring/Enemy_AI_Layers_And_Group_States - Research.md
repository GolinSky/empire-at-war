---
category: Refactoring
created: 2026-12-07
verification: Source read 2026-12-07 at 288d7d03f; no code changed, no tests run.
---
# Enemy AI Layers and Group States - Research

Plan: [[Review/Refactoring/Enemy_AI_Layers_And_Group_States]].

## Size and layout (`Assets/Scripts/Battle/EnemyAi`)
- 191 files, 37,080 lines, one namespace `EmpireAtWar.Battle.EnemyAi`.
- `Strategy/` 104 files, 28,113 lines (76%); `Models/` 76 files; `Controllers/` 6; `Cooperation/` 5.
- Folders split by type kind, not feature: strike cycle in `Models/Combat` + `Strategy`; production in `Controllers` + `Strategy` + `Models`.
- 10 classes > 700 lines, 27 > 400. Largest: `EnemyStrategicContextBuilder` 1,735 (`Build` ≈ 500), `EnemyShipTaskGroupPlanner` 1,064, `EnemyTeamRequestPlanner` 1,021, `EnemyProductionStrategy` 998.
- Tests: `Assets/Scripts/Tests/Editor/EnemyAi`, 51 files, 21,617 lines; 14 use reflection.

## Readability findings
- Strings steer logic: `Bypass == "none"`, `bypass is "disengage" or "losingFight"`, `currentInvalid != "blocked"`, `outcome == "go"`, `Kind == "hostileStructure"`, `reason == "outOfReach"`, `previousInvalid == "notVisible"`.
- 148 telemetry string-building sites inside decision code. `Context.AssaultGate += ";canAssemble=..."` builds a log line on the shared context. `RecordArmadaResponse` parses its own string to dedupe.
- 446 ticket codes (`W37`, `P1b`, `N4`) and 207 battle/date references in comments.
- 43 `_xSince` / `_xUntil` / `_xSeen` fields; 21 hold/grace constants; 7 latch/commitment classes; no shared timer type.
- 13 interfaces, 1 implementation each (except `IEnemyAiStateProvider`: `EnemyUnitCommander`, `DirectCombatAiState`).
- `EnemyStrategicContextBuilder`: two constructors repeat 14 `new` lines; callers reach parts through `ContextBuilder.TeamRequests`, `.Capture`, `.LocalFight`.

## `EnemyTeamRequestPlanner` (44 fields, 31 mutable)
| Job | Lines | Hidden states |
|---|---|---|
| Ally station defense | ~90 | None → Answering → Released |
| Armada response | ~250 | None → Intercept / Hold / Gather; hold 15 s, grace 6 s |
| Join allied zone strike | ~40 | none |
| Push with the human ally | ~105 | None → Pushing; hold 20 s |
| Human ally watch (pressure, siege evidence) | ~215 | siege latch |
| Team assault staging, last-stand point | ~155 | none |
- Shared between jobs: constructor dependencies, `ARMADA_LOSS_GRACE_SECONDS`, `ARMADA_REPOINT_DISTANCE`, `_allyHumanShips`.

## Where one group state lives today
| Need | Place |
|---|---|
| Score | 22 rules in `EnemyStrategicDecisionModel._rules` |
| Forbidden when | 8 checks in `EnemyStrategicRuleFilter` |
| Forced entry | `if` blocks after scoring (`disengage`, `losingFight`, `standAndFight`) |
| Exit rule | `IsRetreatLatched`, `MinStateSeconds`, `IsLastStateStillValid` |
| Ship count | `CalculateCommittedShipCount` |
| Orders | 10-case `switch` in `EnemyTaskForceExecutor.Execute`; `GetOrderPoint` |
| Memory | `EnemyTaskForceMemory`, wiped by a 20-line block on state change |
| Allowed for | `IsOutsideDetachmentTask`, turtle list, `IsLastStandState` |
- `EnemyStrategicState.` uses outside tests: 153 in 16 files (`EnemyStrategicDecisionModel` 54, `EnemyTaskForceExecutor` 23, `EnemyShipTaskGroup` 19, `EnemyStrategicRuleFilter` 13, `EnemyUnitCommander` 10).

## Economy ↔ battle coupling
- Economy reads `_stateProvider.CurrentState` 13 times (`EnemyProductionStrategy` 9, `EnemyShipPicker` 2, `EnemyFleetPlanPicker` 1, `EnemyProductionDecisionModel` via snapshot).
- `IEnemyAiStateProvider`: 18 members, most with default bodies, 2 throw.
- `EnemyStrategicContextBuilder` reads 14 `EnemyFactionModel` members (`CurrentLevel`, `MustSpend`, `IsAtUnitCap`, `HeldAssaultCapitals`, …).
- `EnemyProductionDecisionModel.Evaluate`: 12-step priority ladder, no memory between ticks.

## Patterns already in the code
| Pattern | Where | Action |
|---|---|---|
| Utility AI | `EnemyStrategicDecisionModel`, `EnemyStrategicRule`, `ResponseCurve` | keep as each state's score |
| Blackboard | `EnemyStrategicSnapshot`, `EnemyStrategicContext`, `TeamAiPicture`, `TeamAiCooperation` | keep; no log strings on it |
| Chain of Responsibility | `EnemyShipTaskGroup.SelectTeamRequest` | ordered list |
| Subsumption | override `if` blocks, turtle, last stand | forced entries + state lists |
| State machine | hidden in fields; `EnemyStrikeCycleModel` is the clean example | state classes, mode enums |
| Strategy / Bridge | `EnemyTaskForceExecutor` + `*Orders` | keep |
| Influence map | `HostileThreatMap` | keep |
| Behavior Tree, GOAP, HTN | none | do not add |

## Not verified
- Exact owner layer of each file in the step-1 table (from names and summaries; confirm with the dry run).
- `EnemyProductionStrategy` read only in part.
- Whether AI save sources persist any decision-model field.
