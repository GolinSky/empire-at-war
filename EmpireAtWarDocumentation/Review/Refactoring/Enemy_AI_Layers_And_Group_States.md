---
category: Refactoring
status: review
created: 2026-12-07
acceptance: pending-user
---
# Enemy AI Layers and Group States

Evidence and pattern mapping: [[Review/Refactoring/Enemy_AI_Layers_And_Group_States - Research]]. Earlier pass: [[Review/Refactoring/Enemy_AI_Code_Cleanup]].

![[Enemy_AI_Layers_And_Group_States - Layers.png]]

## Goal
- One behaviour = one class. A new group behaviour is one state class, not edits in ~10 files.
- Folders follow layers; layers exchange data through shared models with one writer.
- Behaviour unchanged in steps 1–4, 6–8. Step 5 can shift priority order → parity tests first.

## Decision (user, 2026-12-07)
- Chosen: utility-scored state machine. `EnemyGroupState` classes own score, gates, forced entry, exit rule, ship count, orders, memory. `EnemyGroupStateMachine` only switches.
- Why: `EnemyStrategicDecisionModel` already is a state machine that assigns enums (`state = EnemyStrategicState.EngageLocal`); state knowledge sits in 16 files, 153 `EnemyStrategicState.` uses.
- Why: states can be mixed. A group kind = a list of states (main force, capture detachment, turtle, last stand).
- Avoid: Behavior Tree, GOAP, HTN. Avoid: states that switch themselves (same rule as ship states under `ShipOrderRunner`).
- `EnemyTeamRequestPlanner` → 4 small team answers, each with a mode enum + one shared hold/grace timer. They become main-force states in step 5.
- Step 5 (orchestrator, 2026-12-07): team answers do NOT become `EnemyGroupStateMachine` states.
  - Why: while a group answers, `Evaluate` reports `Hold` / `RetreatValue` and executes the marker, but the machine has already committed its own scored state with its hold timers and hysteresis → answers inside the machine would reset them and change what the group does after the answer ends.
  - Why: new `EnemyStrategicState` values would change `stateSwitch` rows and every reader of `Decision.State` / `IEnemyAiStateProvider.CurrentState` (frozen).
  - Chosen: three explicit layers: own state (machine, untouched) → team answer (may take the group over) → role (turtle / last stand may veto). Each answer holds its whole feature: selection, own deferral rules, decision, execution, telemetry label, facts others read. The allied-marker request becomes one more answer; a group kind picks its answers from a list (first non-null wins).
- Layer data exchange: shared model or narrow contract, one writer each. No hidden call order.
- Economy is not a state machine (no memory between ticks) → ordered purchase steps. Design open until `EnemyProductionStrategy` is read in full.

### Layers
| Layer / folder | Decides | Changes when |
|---|---|---|
| `Economy` | buy, build, research; where ships land | units, prices, build rules |
| `Fleet` | which groups exist, which zone each takes | map and zone rules |
| `Group` | what one group does now (states) | a behaviour is added or changed |
| `Orders` | ship orders for a state | order and movement API |
| `Wings` | squadron tasks | squadron rules |
| `Team` | requests and cooperation between allies | cooperation rules |
| `Intel` | what the team knows about hostiles: sightings, armadas, threat map, team picture | intel rules, fog and memory |
| `Sensing` | per-group ratings: forces, threats, targets, routes | rating formulas |
| `Diagnostics` | telemetry, debug views | log formats |

### Shared models
| Direction | Model | Writer | Readers |
|---|---|---|---|
| Battle → economy | `EnemyFleetSituation` + `IEnemyFleetSituationObserver` (facts: needs quick ships, station critical, fleet emergency, rally) | group layer | production, pickers, deployment |
| Economy → battle | `EnemyFactionModel` behind `IEnemyEconomyObserver` (must-spend, level, unit cap, assault reserve) | economy | context builder |
| Team | `TeamHumanAllies` (human ships, sieged station, center near a station) | `EnemyHumanAllyWatch`, once per cycle | assault staging, team answers, context builder |

## Rules for every step
- One commit per step. Move/rename commits hold no behaviour change.
- Batch all `.cs` edits of a step → one `unity recompile --json`. Each save reloads the user's Editor.
- Tests: write them; run only when the user asks. Report "tests not run".
- Commit exact file paths (`git commit -- <files>`); never a directory, never `git add -A`. No branches. No attribution lines.
- C# edits through Serena; bulk moves through `Tools/Refactor/feature_move.py`.
- Namespace stays `EmpireAtWar.Battle.EnemyAi` for every file.
- Telemetry stays byte-identical: event names, `key=value` fields, labels (`Tools/BattleAudit` parses them).
- `EnemyStrategicState` names and ints stay. Check AI save sources before touching any persisted field.
- Ticket codes in comments stay (user skipped comment removal 2026-12-07).
- No other session runs on this checkout during the plan (user 2026-12-07); uncommitted AI edits are not a stop.
- `DependencyExceptions.txt` (user 2026-12-07, this plan only): try the no-exception fix first; else add the line with a reason, carry on, report it.
- Editor or test runner not responding (user 2026-12-07): one `unity command test cancel`; still hung → restart the Editor, wait for ready, continue from the last committed step. Report each restart.

## Implementation

### Step 1 — Folders by layer (moves only)
- [x] Spec `Tools/Refactor/specs/` → `--dry-run` → read the move list → one real run → one recompile → `git status` for half-moved folders.
- [x] Grep old paths in `Tools/`, `AGENTS.md`, `Tools/Jenkins/TEST_INVENTORY.md`, vault notes; repair.
- Done 2026-12-07: `5e597702b` (spec `50_enemyai_layers.txt`, namespace kept with `=`). 191 files, 382 renames at 100% (GUIDs kept), 0 code edits; recompile 0 errors; tests not run.
  - Every file went where the table says; no deviation. Root holds the 4 root files; `Models/Objectives/*` → `Fleet/Zones/`, `Cooperation/*` → `Team/`.
  - Step 1b `8f95b83a7` (user change after `5e597702b` landed; spec `51_enemyai_intel.txt`): 12 files `Sensing/` + `Team/` → `Intel/` (`Models/Intel/*`, `HostileThreatMap`, `TeamHostileIntelService`, `TeamIntelRegistry`, `TeamAiPicture*`, `HostileArmada*`, `ArmadaAsset*`). 24 renames at 100%; recompile 0 errors; tests not run. No vault note pointed at these files.
  - Old folders: Unity moved the files; `feature_move.py` removed the emptied folders and their `.meta`, then `AssetDatabase.Refresh`.
  - Path repairs: vault `18a5f406e` (7 reference notes). `Tools/`, `AGENTS.md`, `TEST_INVENTORY.md` had none; old specs `11_orders.txt`, `15_enemyai.txt` are history, left as is.
- Old folders `Strategy`, `Models`, `Controllers`, `Cooperation` end empty and are deleted through Unity.
- A file not listed → its owner layer; record the choice here.

| Target | Files |
|---|---|
| root | `EnemyService`, `EnemyAiScheduler`, `EnemyAiStagger`, `EnemyAiDifficultyProfile` |
| `Economy` | `EnemyProduction*`, `EnemyPurchase*`, `IEnemyPurchaseProcessor`, `EnemyBuildQueue`, `EnemyPendingBuild`, `EnemyUnitLimitModel`, `EnemyMustSpendRule`, `EnemyFieldCapacityRule`, `EnemyScuttleRule`, `EnemyResearchPicker`, `EnemyShipPicker`, `EnemyWingPicker`, `EnemyWingPricing`, `EnemyFactionModel`, `EnemyCounterProductionModel`, `ProductionCandidate`, `EnemyReinforcementBudget` |
| `Economy/FleetPlan` | `Models/FleetPlan/*`, `FleetJobsData`, `FleetTemplatesData`, `EnemyFleetPlanPicker` |
| `Economy/Structures` | `EnemyStructure*`, `IEnemyStructurePlacementService`, `EnemySiteConstructionController`, `EnemyDefenseStrategy`, `EnemyDefenseSnapshot*`, `EnemyDefenseChoice`, `EnemyDefenseOption`, `EnemyDefensePad`, `EnemyPlatformTier`, `EnemyRepairPlatformRule`, `EnemyForwardSpawnAnchors`, `IEnemyForwardSpawnAnchors`, `ForwardSpawnAnchor` |
| `Economy/Deployment` | `Controllers/EnemyDeployment*`, `EnemyShipLanding*`, `EnemyShipRally` |
| `Fleet` | `EnemyUnitCommander`, `EnemyShipTaskGroupPlanner`, `EnemySiegeWatch`, `EnemyGatherPointPicker`, `EnemyGroupRole`, `EnemyLastStandLatch`, `EnemyFleetSituation`, `IEnemyAiStateProvider`, `DirectCombatAiState` |
| `Fleet/Zones` | `Models/Objectives/*`, `EnemyZoneObjectiveCollector`, `EnemyPoolZoneBuilder`, `EnemyZoneHoldAssessor`, `EnemyZoneTaskRules`, `EnemyZoneScoutGate`, `EnemyScoutStep` |
| `Fleet/Patrol` | `EnemyPatrol*` |
| `Group` | `EnemyShipTaskGroup`, `EnemyStrategic*`, `EnemyGroupCycleInput`, `ResponseCurve`, `EnemyAdvantageSmoother`, `EnemyRecoveryLatch`, `EnemyRecoveryAnchor`, `IEnemyRecoveryPolicy`, `EnemyTargetCommitment` |
| `Group/Capture` | `EnemyCapturePlanner`, `EnemyCaptureObjective*`, `IEnemyCaptureObjectiveSource`, `EnemySiteObjectives` |
| `Orders` | `EnemyTaskForce*`, `EnemyAttackTaskForce`, `EnemyAttackTargetRules`, `EnemyStrikeOrders`, `EnemyDefenseOrders`, `EnemyCaptureOrders`, `EnemyBodyCohesion`, `FleetCohesion`, `AiOrderDeduplicator`, `EnemyShipAbilityController`, `EnemySuperWeaponController` |
| `Orders/StrikeCycle` | `EnemyStrikeCycle*`, `EnemyStrikePhase`, `EnemyStrikeRules`, `EnemyStrikeGroupRules`, `EnemyStrikeFallback*`, `EnemyHitAndRun*`, `IEnemyHitAndRunSettings` |
| `Wings` | `EnemySquadron*`, `IEnemySquadronCommander`, `CommandedSquadron`, `EnemyWing*` (except picker, pricing) |
| `Team` | `TeamAiCooperation`, `AiTeamMembership`, `TeamAssaultRole`, `EnemyTeamRequest*`, `EnemyAllySiegeLatch`, `AllySiegeEvidence`, `Cooperation/*` |
| `Intel` (user 2026-12-07: one folder, not split over `Team` and `Sensing`) | `Models/Intel/*` (`HostileIntelModel`, `HostileSighting`, `IntelConfidence`), `TeamHostileIntelService`, `TeamIntelRegistry`, `TeamAiPicture`, `TeamAiPictureRegistry`, `HostileArmada`, `HostileArmadaTracker`, `ArmadaAsset`, `ArmadaAssetKind`, `HostileThreatMap` |
| `Sensing` | `EnemyGroupForces`, `EnemyNearbyForces`, `EnemyLocalFightBuilder`, `EnemyBaseThreatBuilder`, `EnemyTargetFinder`, `EnemyRouteSafety`, `EnemyStrikeSituation`, `IEnemyStrikeSituation`, `EnemyStationPressureTracker`, `EnemyZoneGeometry`, `KnownForceBuilder`, `EnemyFleetRating`, `EnemyFightRecorder`, `EnemyTradeLedger` |
| `Diagnostics` | `EnemyAiTelemetry`, `EnemyDecisionDiagnostics`, `EnemyEconomyDebugView`, `IEnemyAiDebugInfo` |

### Step 2 — Control-flow strings → enums
- [x] `EnemyStrategicDecisionModel.Bypass` (`none`, `noShips`, `stationLost`, `disengage`, `losingFight`, `standAndFight`, `defend`) → enum; `EnemyShipTaskGroup.IsPullingBack` and `_answer` follow.
- [x] `EnemyTeamRequestPlanner`: `currentInvalid` (`none`, `gone`, `noThreat`, `blocked`), `answer` (`intercept`, `hold`, `gather`).
- [x] `EnemyPatrolPoint.Kind` (`sector`, `hostileStructure`), `EnemyStrategicContextBuilder` `outcome == "go"`, `EnemyStrikeOrders` `reason == "outOfReach"`, `EnemyTargetFinder` `previousInvalid == "notVisible"` / `previousDrop`.
- One label map per enum; telemetry text unchanged.
- Done 2026-12-07: `70255d13a`; recompile 0 errors; tests not run.
  - Enums (+ `XLabels.ToLabel`): `EnemyStateBypass` (Group), `EnemyTeamAnswerKind`, `EnemyArmadaAnswerMode` (Team), `EnemyTargetDropCause`, `EnemyHuntMemoryOutcome` (Sensing), `EnemyRetargetReason` (Orders), `EnemyPatrolPointKind` (Fleet/Patrol).
  - Deviation: one `EnemyTargetDropCause` serves the target finder and the armada pick (both feed `EnemyTargetCommitment`); `Kept` replaces the old `null`. Patrol kinds cover all 7 values (`relay`, `alliedMine`, `mine`, `satellite`, `intel` too).
  - `EnemyTargetCommitment.Select` still takes the label string (its `invalid:` cause row); left as is.
  - Tests updated: `EnemyDecisionStabilityTests`, `EnemyStrategicDecisionModelTests`, `EnemyPatrolMemoryTests`, `EnemyRecoveryAnchorTests`.

### Step 3 — Split `EnemyTeamRequestPlanner`
![[Enemy_AI_Layers_And_Group_States - Team Answers.png]]
- [x] Tests first, against the current class: ally-defense idle release, armada hold 15 s / grace 6 s / repoint 500, armada switch through `EnemyTargetCommitment`, human push hold 20 s, flank staging fallback angles.
- [x] `EnemyAnswerHold`: started, last seen, `IsHeld(now, seconds)`, `InGrace(now, seconds)`.
- [x] One class per job (line ranges of the 1,021-line file):

| New class | From | Mode |
|---|---|---|
| `EnemyAllyDefenseAnswer` | 128–232, 853–867 | None → Answering → Released |
| `EnemyArmadaAnswer` | 234–463, 869–891 | None → Intercept / Hold / Gather |
| `EnemyZoneStrikeAnswer` | 465–503 | none |
| `EnemyHumanPushAnswer` | 505–609 | None → Pushing |
| `EnemyHumanAllyWatch` + `TeamHumanAllies` | 747–851, 914–1018 | siege latch |
| `EnemyTeamAssaultStaging` | 677–745 | Lead / Flank |
| → `EnemyGatherPointPicker` | 634–675, 896–912 (`TryGetLastStandPoint`) | none |

- [x] `CanAlliesReach`, `IsArmadaThreateningTeamStation` → their single callers' owner.
- [x] `IEnemyTeamAnswer.Select(planned, now) : EnemyTeamRequest`; `EnemyShipTaskGroup.SelectTeamRequest` loops an ordered array. Order today: allied marker → ally defense → armada → zone strike → human push. First non-null wins.
- [x] `out` results (attacker, reason, push target) travel in `EnemyTeamRequest`.
- [x] Remove the four "W7: copy of" helpers where the split gives them one owner.
- Done 2026-12-07: tests `1f646df6b` (`EnemyTeamAnswerTests`, 8 characterization tests), split `d551dc720`; recompile 0 errors. `EnemyTeamRequestPlanner` deleted through Unity.
  - Lines: `EnemyArmadaAnswer` 314, `EnemyHumanAllyWatch` 258, `EnemyAllyDefenseAnswer` 167, `EnemyHumanPushAnswer` 155, `EnemyTeamAssaultStaging` 111, `EnemyZoneStrikeAnswer` 94, `TeamHumanAllies` 46, `EnemyAnswerHold` 25, `IEnemyTeamAnswer` 12; `EnemyGatherPointPicker` 142 (+`TryGetLastStandPoint`, `CountTeamPlatforms`).
  - Builder exposes `TeamAnswers` (ordered array), `AllyDefense`, `ArmadaAnswer`, `ZoneStrike`, `HumanPush`, `TeamAssault`, `CreateGatherPointPicker()`. All in `Team/` (picker stays `Fleet/`).
  - Deviation: the allied marker stays inline in `SelectTeamRequest` before the loop (it applies to every group, the 4 answers only to the main force).
  - Deviation: no mode enums. Modes stay implicit in each answer's marker; nothing reads a mode yet (no speculative types). Step 5 adds them when states read them. `EnemyAnswerHold` carries armada and push hold/grace; ally-defense idle/release keeps its NaN-based fields.
  - Deviation: `CanAlliesReach` → `EnemyZoneStrikeAnswer` (same W47 job as `RequestStrike`/`ClearRequest`), not `EnemyShipTaskGroupPlanner`: the planner has no roster/force builder. `IsArmadaThreateningTeamStation` had 0 callers → deleted with the planner.
  - W7 copies: `CenterPosition` → one owner `EnemyZoneGeometry.GetCenterPosition` (builder, staging, picker). `RateAgainstArmada` copy kept in `EnemyArmadaAnswer`: its body differs from the builder's (`Center` for an armada that threatens no asset) → merging changes behaviour. The 2 copies outside the planner (`EnemyPoolZoneBuilder`, `EnemyCapturePlanner`) are out of step-3 scope.
  - `TeamHumanAllies` is written at the same point as before (`FindAllyAssaultStation`), so the order dependency in the edge case below is unchanged in timing; it is now explicit data.
  - Tests updated: `EnemyStrengthRatingTests`, `EnemyUnitCommanderTests` (zone strike), `EnemyTeamAnswerTests` (+`EnemyAnswerHold` test). The new fixture seeds `UnitCombatProfileCatalog._profiles` by reflection, as `EnemyStrengthRatingTests` does (no public way without shipped data).

### Step 4 — Group states (one sub-step per commit)
```csharp
internal abstract class EnemyGroupState
{
    public abstract EnemyStrategicState Id { get; }
    public abstract float Score(...);          // its rules × phase scale; 0 when its gates forbid it
    public virtual bool MustEnter(...) => false; // disengage, losing fight, stand and fight
    public virtual bool CanExit(...) => true;    // retreat latch
    public virtual float MinSeconds(...);        // 8 s; DefendBase 25 s under threat
    public abstract int CommittedShips(...);
    public virtual void Enter() { }
    public abstract void Execute(EnemyStrategicDecision decision, EnemyStrategicContext context, float now);
    public virtual void Exit() { }               // clears the state's own memory
}
```
- [x] 4a: 11 state classes take rules, `EnemyStrategicRuleFilter` gates, `PhaseScale`, `CalculateCommittedShipCount`. `EnemyStrategicDecisionModel.Evaluate` keeps its signature and loops the states.
  - Done 2026-12-07 `a0310b27c`; recompile 0 errors. `Group/States/`: `EnemyGroupState` (abstract: `Id`, `Allows(in EnemyGroupStateInput)`, `PhaseScale`, `CommittedShips`, `FleetShare` helper), `EnemyGroupStateInput` (snapshot, profile, flags; replaces the filter struct), 11 states, `EnemyGroupStateMachine` (static catalog by enum int + global rule order).
  - Deviation: rules are `public static readonly` fields of their state class; the machine lists all 23 in the old array order (ties: AssaultBase before HuntFleet), so `BestScore`/`RunnerUpScore` come from the same loop. States are stateless singletons shared by all groups.
  - `IsOutsideDetachmentTask` stays in the model until 4e. `EnemyStrategicRuleFilter` deleted through Unity.
  - Test: `EnemyGroupStateTests` (state per enum value, rule order + tie order, runner-up from the winner's own state).
- [x] 4b: forced entries, retreat latch, minimum hold, `IsLastStateStillValid` → states; `EnemyGroupStateMachine` extracted.
  - Done 2026-12-07 `97bc9dcc6`; recompile 0 errors. State members: `Winner` (Assault ally-assault reason, GuardSite → Consolidate), `MustEnter` (Retreat: disengage, losing fight; EngageLocal: stand and fight), `EntryBypass` (DefendBase → `Defend`), `CanExit` + `StayReason` (Retreat latch), `MinSeconds` (DefendBase 25 s under threat), `IsStillValid` (EngageLocal, GuardSite, Retreat, Hold, Rebuild), `ContinuesWith` (Consolidate continues GuardSite).
  - Machine keeps the cross-state rules: hysteresis, `PrefersHuntOverAssault`, assault-failed stamp, whole-group fight count, `AssaultRetrySeconds`. Model forwards `Evaluate` and the 6 telemetry values; public constants and statics stay on the model.
  - `wholeGroupFights` = (forced entry or latch) — same as before: disengage implies stand-and-fight.
- [x] 4c: `EnemyTaskForceExecutor.Execute` switch and `GetOrderPoint` → `state.Execute` / `state.OrderPoint`, delegating to the `*Orders` classes.
  - Done 2026-12-07 `15e258a63`; recompile 0 errors. `Execute(EnemyTaskForceExecutor, decision, context, float? now)`; the executor exposes `Memory`, `Cohesion`, `Strike`, `Defense`, `CaptureOrders`, `UnitOrders` (internal) and `AttacksNow` / `IsWholeFleetAssault` (internal static; `CanAssemble` uses them too). Hold and RebuildFleet share `EnemyGroupState.HoldAtGatherPoint`.
  - `ExecuteRetreat` → `EnemyRetreatState.Execute`; `_retreatAnchor` → `EnemyTaskForceMemory.RetreatAnchor` (never reset, as before).
  - Only difference: an out-of-range `EnemyStrategicState` int now throws `IndexOutOfRangeException` at the state lookup instead of `ArgumentOutOfRangeException` after the prune. No caller passes one.
- [x] 4d: per-state memory out of `EnemyTaskForceMemory` into its state; `Exit` replaces the wipe block. Keep W49: a new state with the same order point (≤ `ORDER_POINT_KEEP_DISTANCE`) keeps assignments.
  - Done 2026-12-07 `fcf75196c`; recompile 0 errors. `EnemyGroupState.Exit(memory)`: Capture clears `CaptureApproaches`, `CaptureEntered`, `HasCaptureTarget`; DefendBase clears `DefenseStation`, `DefensePoints`, `DefenseTargets`, `NoFiringSince`, `DefenseAdvance`.
  - W49: `EnemyTaskForceMemory.EnteredStates` (bit per state). A change of state and point runs `Exit` for every state entered since the last such change, then the executor clears shared memory. Same outcome as the wipe: those fields are written only by their state's `Execute` (`ExecuteCapture` / `ExecuteDefense` have no other caller).
  - Deviation: storage stays in `EnemyTaskForceMemory` (group-owned), not in the state objects: states are shared, stateless singletons (model and executor use one catalog; tests build each alone). The state owns which fields it clears; the memory fields carry an owner comment.
  - Left shared, with reason: `AssignedShips` (Capture + Retreat), `RallyAnchors`, `HoldPoints`, `HeldAnchor` (cohesion, every state), `AttackForce` (written by `CanAssemble` for a candidate state, strike and defense), `StrikeTargets`, `WasReady`, `ReadyTarget`, `StateSlots` (strike pieces of Hunt, Assault, Raid, EngageLocal, DefendBase). Not wiped before, not wiped now: `CaptureEscortPoints`, `OverflowTargets`, `SentTargets`, `RetreatAnchor`.
- [x] 4e: state lists per group kind replace `IsOutsideDetachmentTask`, the turtle list and `IsLastStandState`.
  - Done 2026-12-07 `86667cd07`; recompile 0 errors. `EnemyGroupStateList` (bit mask): `MainForce` (all 11; every group that is not a capture detachment), `CaptureDetachment` (Capture, EngageLocal, GuardSite, Rebuild, Hold), `Turtle` (DefendBase, Hold, Rebuild, Retreat), `LastStand` (DefendBase, GuardSite, EngageLocal, Rebuild).
  - Two meanings kept apart, as before: main/detachment lists filter scored rules (forced entries still apply); turtle/last-stand lists are standing orders in `EnemyShipTaskGroup.Evaluate`, order unchanged (turtle → last stand → team request).
  - Tests: `EnemyGroupStateTests.GroupKindLists_AllowExactlyTheirStates`, `CaptureDetachment_NeverScoresAHunt_ButCanStillBeForcedToRetreat`; `EnemyGroupRulesTests.LastStand_AllowsOnlyDefendGuardAndLocalFights` now reads the list.
- Selection order: forced entries (fixed order) → current state may refuse exit → highest score + 0.05 hysteresis.

### Step 5 — Team answers own their feature (not machine states; see Decision)
- [x] Parity tests first `c08018ae9`: `EnemyTeamRequestLadderTests` (6 cases, through `EnemyShipTaskGroup.Evaluate`): kept ally-defense request → `Hold` + its reason, `IsAnsweringTeam`, `AllyDefenseRequester`, `MarkerPoint`, `ExecuteMarker` ran (`ActionReason`); local fight elsewhere → `requestDeferred=localFight` vs ally station under the larger threat → kept; pull-back → `pullBack`, then `pullBackPause` while retreating under threat, then kept once the fight is over; turtle / last stand drop the request (no deferral row) and keep their list's state.
  - Fix `c40a3ed7a`: the last-stand case runs as the planner's reserve with a `LastStandPoint` (GuardSite needs a guard position; old code threw the same way without one).
- [x] Restructure `e7c06aea0` (one commit; both parts compile together):
  - `EnemyTeamAnswer` (abstract, 47 lines, replaces `IEnemyTeamAnswer`): `Select(context, planned, now)`, `IsTeamAnswer`, `CanDefer`, `KeepsDespiteLocalFight`, `DefersForLostFight`, `Requester`, `Kind`, `Decide`, `Execute`.
  - `EnemyAlliedMarkerAnswer` (60): `AllyAiMarkerSource.SelectRequest` + approach safety (moved from `EnemyStrategicContextBuilder.IsMarkerApproachSafe`); retreat never deferred; `Decide` → `RetreatValue` / `Hold` "Accepted allied X request."; `Execute` resolves the Attack target (`TryGetAttackTarget`); not a team answer.
  - `EnemyAllyDefenseAnswer` (178): keeps its request against a local fight when the allied station faces the larger threat; never deferred for a lost fight; `Requester` = marker sender; `Kind` = AllyDefense. Armada 314, zone strike 94, human push 155: base rules.
  - `EnemyTeamRequest` (25): `Answer`, `Marker`, `Reason`, `Target`, `IsRetreat`, `IsIntercept` (`IsAllyDefense`, `AnswerKind` gone).
  - Builder `TeamAnswersFor(isMainForce)`: every group = [marker]; main force = [marker, ally defense, armada, zone strike, human push]. No marker source → no marker answer (as before: null source → no request).
  - `EnemyShipTaskGroup` 411 → 443 lines (doc comments); `Evaluate` ~15 lines: `BuildContext` → `DecideOwnState` → `AnswerTeam` (select + defer) → `VetoRequest` (role) → `RecordAnswer` → `ApplyRole` → `answer.Decide` → `CommitDecision` (+ `RecordStateSwitch`) → `Act` → `ReportExecution`. Generic deferrals (local fight elsewhere, pause, pull-back) stay in the group.
  - No mode enum: still no reader.
- Possible differences, checked by reading: target fallback `TryGetAttackTarget` now only for marker requests (other answers' markers have `TargetId = -1` → it returned false); `IsAnsweringTeam` = `IsTeamAnswer` instead of `Reason != null` (every non-marker answer always sets a reason); `AllyDefenseRequester` reset after selection instead of before (no reader in between). Telemetry text unchanged.
- Tests at the new seam (`EnemyTeamAnswerTests`): `LostFight_DefersOnlyAnInterceptAndNeverAllyDefense`, `AlliedMarker_RetreatIsNeverDeferredAndRetreatsTheGroup` — lost intercept fight and the retreat marker had no cheap end-to-end setup.

### Step 6 — Economy ↔ battle shared models
- [x] 6a `30c037d35`: state reads → named facts. Each `EnemyGroupState` declares 5 virtual facts (default false); `IEnemyAiStateProvider` exposes them as default members `EnemyGroupStateMachine.State(CurrentState).<Fact>`. No file under `Economy/` names `EnemyStrategicState`.

| Fact | True for | Replaced | Read by |
|---|---|---|---|
| `NeedsQuickShips` | CaptureZone, RebuildFleet | `state == CaptureZone \|\| state == RebuildFleet` | `EnemyShipPicker` → `CalculateShipPriority(fleetNeedsQuickShips, …)` |
| `DefendsBase` | DefendBase | `!= DefendBase` / `== DefendBase` | `EnemyProductionStrategy` (plan-ship refund; snapshot `FleetDefendsBase` → `IsLevelDue`), `EnemyFleetPlanPicker` (`urgent`) |
| `AssaultsBase` | AssaultBase | `== AssaultBase` | `EnemyProductionStrategy` (orbital research), `EnemyProductionService.AdvanceBuilds` (assault wave plan) |
| `PrefersAssaultCapitals` | Consolidate, AssaultBase, RaidStructures | `is (Consolidate or AssaultBase or RaidStructures)` | `EnemyProductionStrategy` level-4 capital override |
| `IsFighting` | EngageLocal, DefendBase, HuntFleet, AssaultBase, RaidStructures, RetreatValue | the 6-state `is` pattern | `EnemyShipPicker.IsFleetFighting` (P6 replacement reserve) |

  - Deviation: no `EnemyFleetSituation` facts — the facts belong to the state, not to a shared per-player picture; `EnemyFleetSituation` unchanged. Default interface bodies → `EnemyUnitCommander`, `DirectCombatAiState` (AssaultBase facts, as before) and the 4 test fakes need no code.
  - `CurrentState` stays for telemetry: `EnemyProductionStrategy` `RecordPurchase` ×5 and the `DetailedConsoleLogs` line (`State=` text unchanged); non-economy readers unchanged.
  - Tests: `EnemyGroupStateTests` +6 (one per fact over all 11 states vs the old expression; `DirectCombatAi_AnswersAsAnAssault`). `EnemyProductionDecisionModelTests`: helper takes `fleetDefendsBase`, priority calls `CAPTURE_NEEDS_QUICK_SHIPS`.
- [x] 6b `cde9937a8`: `Group/IEnemyEconomyObserver` (14 members: `CurrentLevel`, `IsAtTopLevel`, `MustSpend`, `IsAtUnitCap`, `HeldShips`, `ReserveReadyCapacity`, `HeldAssaultCapitals`, `IsAssaultCapitalCapped`, `HasAssaultSurplus`, `HasAssaultReinforcementPlan`, `HasWingPatrolLevel`, `ShipFactionData`, `SuperWeapons`, `IsAssaultCapital`), implemented by `EnemyFactionModel`.
  - Consumers: `EnemyStrategicContextBuilder`, `EnemyPatrolShipController`, `EnemySuperWeaponController` (field + constructor type only).
  - Registration: none changed — `AiPlayerScope` registers `EnemyFactionModel` `.AsImplementedInterfaces().AsSelf()`.
  - Left: `EnemyFactionModel.MINIMUM_ASSAULT_CAPITALS` const read by context builder, `EnemyAssaultBaseState`, `EnemyTaskForceExecutor` (a shared rule, not an instance dependency). `Dictionary` types kept (an `IReadOnlyDictionary` foreach would box the enumerator).
- Save sources checked: `AiProductionSaveSource` persists `CurrentLevel`, `AdditionalStationsBuilt` only; `EnemyProductionSnapshot` is a local built every tick.

### Step 7 — Economy purchase steps
- [x] Read in full; proposal below (run D). Main session decides before any edit.
- [x] Implementation (run E, 2026-12-07; main session accepted "split less"):
  - [x] Characterization tests `d95db9ac2` (in `EnemyProductionStrategyTests`, 17 cases): patrol wing takes the tick, hero wing next tick; hero ship reads last tick's kept plan pick (kept → no hero, none → hero); cap tick → next tick buys the same platform tier again (tier interval skipped); ally-siege gate shut on the first capped tick, open on the next; early return keeps `IsAtUnitCap`, `HasAssaultSurplus`, `SavedShip*`, `DefenseReserve`; second station / second-station level each the tick's only buy; second-station reserve held before a payable ship; throttle (active production + pending satellite) holds a platform; L4 capital override only in `Consolidate` (not `RebuildFleet`); surplus loop stops when money does not drop (4× price → 2 ships, 1.5× → 1); parallel interceptor leaves the missing miner's price. Run against pre-split code: 63/63.
    - Left out: golden list of telemetry event names — `AiTelemetryLog.RecordEvent` / `RecordPurchase` return when `!Application.isPlaying`, so EditMode cannot observe rows without a new production hook.
    - Fakes: `StateProviderStub.CurrentState`, `IncomeRateStub.IncomePerSecond` settable; `RecordingPurchaseProcessor.HasActiveProduction`; new `CountingPlacement`, `PatrolWingCommander`; test data via the fixture's existing `_profiles` / backing-field reflection pattern (no production state).
  - [x] 7a `764c4694d`: `Economy/Purchases/EnemyPurchaseRecorder` (87 lines) owns `_savingUnit`, `_savingSince`, `_lastCapSpend`: `TrackSaving`, `ClearSaving`, `GetSavingForSeconds`, `RecordExtraPurchase`, `RecordCapSpend`.
  - [x] 7b `93d89456d`: `IEnemyPurchaseStep.TryBuy(shipCount, capacityBlocked)` for the ordered pre-list `_earlyPurchases` = `EnemyPatrolWingPurchase` (71, `_retryAt` 60 s) → `EnemyHeroPurchase` (112, wing then ship; no timer) → `EnemyAllySiegePlatformPurchase` (67; gate reads last tick's cap flag). Called at their points: `EnemyScoutPurchase` (71), `EnemySecondStationPurchase` (102, `_nextPlacementCheck` 10 s; `TryBuyStation`, `TryBuyLevel`), `EnemySurplusPurchase` (118; gets this tick's fresh cap flag), `EnemyParallelInterceptorPurchase` (61). All built in the strategy constructor; no registration or tick-order change.
    - Deviation: `shipCount` is counted before the patrol wing (was after it). `CountReservedShips` is a pure count and the patrol wing returns when it buys, so no tick sees a different value.
  - [x] 7c `616443ce6`: named stages `CanBuildDefense` (platform gate), `SelectLevelUpgrade`, `UpdateAssaultSurplus`, `GetSecondStationReserve`.
    - Left inline (shared locals, order is the behaviour): combat choice (P1 defender → plan → counter → wing fallback → balance → F4 → W46), reserves + faction `SavedShip*` outputs, cap flag + `production-wait` rows, research holdbacks, ladder overrides, request + buy. A stage there would need a per-tick context object.
  - Result: `EnemyProductionStrategy` 997 → 716 lines; `EvaluateProduction` 464 → 415 lines. Strategy keeps `_capacityBlocked`, ship-loss memory, combat-research and miner timers, `DefenseReserve`, faction outputs.
  - Reusable guidance: none new (the split follows existing `CODE_RULES`; no new rule found).

### Step 7 — proposal (run D)
Source at `cde9937a8`. Lines are `EnemyProductionStrategy.cs`.

**The tick today** — `EvaluateProduction` 203–666, scheduled every max(1 s, 2 × difficulty interval), `MarkDue` when a unit is released.

| # | Lines | Step | Condition | Buys / writes | Returns |
|---|---|---|---|---|---|
| 1 | 206 | `_plan.Evaluate()` | always | fleet plan tier/wave/fill | – |
| 2 | 207, 845–866 | patrol wing | no station pressure, `NeedsPatrolWing`, 60 s retry | cheapest patrol wing | yes |
| 3 | 213, 907–927 | hero wing | not critical, no priority build, minimum fleet, money − price ≥ `SavedPickPrice` | hero wing | yes |
| 4 | 218, 933–953 | hero ship | same guards | hero ship | yes |
| 5 | 223, 873–894 | ally siege platform | no priority build; no platform in progress unless last tick capped | repair, then armed platform | yes |
| 6 | 228–243 | structure options | – | mining (10 s rebuy, peak count), `TrackPlatformLosses`, defense selection | – |
| 7 | 245–312 | combat choice | – | writes `DefenderArrivalSeconds`; P1 defender → plan pick (`FleetPlanSaving`) → counter → wing fallback → balance ship → F4 late defender → W46 fitting override | – |
| 8 | 313–339 | reserves | – | `NoteShipLosses`, `DefenseReserve`, faction `SavedShipRoomNeeded/Capacity`, `SavedShipMoneyNeeded/Price` | – |
| 9 | 341–397 | platform gate + cap | – | `canBuildDefense` (placement query), `production-wait`, `capSpend`, `_capacityBlocked`, `IsAtUnitCap`, `TrackSaving` | – |
| 10 | 398–441 | level + research | – | income / combat research (30 s), holdbacks while saving | – |
| 11 | 443–468 | assault surplus, second station | – | `HasAssaultSurplus`; second-station reserve | – |
| 12 | 470–475 | scout | no priority income, not critical, mining has no visible spot | 1 fighter | yes |
| 13 | 477–499 | ladder | – | `EnemyProductionDecisionModel.Evaluate` (12 steps) → category | – |
| 14 | 501–505 | second station | not Mining/Level, no missing miners, no level due | second station (10 s placement retry) | yes |
| 15 | 508–515 | second-station level | affordable, not Mining/Level/income research/level saving | level | yes |
| 16 | 518–525 | throttle | active build, not critical, fleet ≥ min, Ship/Defense, priority build or level due or unpaid income tier | – | yes |
| 17 | 527–531 | level saving | None + level due | `DefenseReserve` = level price | – |
| 18 | 532–539 | second-station reserve | reserve > 0, fleet ≥ min, Ship/Defense/combat research | `DefenseReserve` | yes |
| 19 | 541–551 | L4 capital override | Ship, not plan, level ≥ 4, `PrefersAssaultCapitals` | swaps choice to a capital | – |
| 20 | 553–567 | wing vs ship; priority hold | Ship + priority build pending | – | yes |
| 21 | 569–606 | request | category → request; `mandatoryCosts`; none → parallel interceptor | – | yes |
| 22 | 608–645 | buy | – | `DefenseReserve`, purchase row, `Purchase` / `PurchaseDefense` + `DelayPlatformTier` | – |
| 23 | 647–650, 735–790 | surplus loop | level ≥ surplus level, not critical, money ≥ 2 × last price | re-runs `_plan.Evaluate` + plan pick or balance ship; stops when money does not drop | – |
| 24 | 652–665 | timers, interceptor | – | miner rebuy, combat research timer, parallel interceptor (money − mandatory) | – |

**Memory between ticks — there is some** (the "no memory" premise is wrong; it does not force a state machine, but every step must own its fields):
- Strategy: `_capacityBlocked` (last tick's cap flag, read by steps 5, 6, 7 and re-set mid-tick at 376), `_lastShipCount` / `_lastShipLossAt` (P6, 60 s), `_patrolWingRetryAt` (60 s), `_nextCombatResearchTime` (30 s), `_nextStationPlacementCheck` (10 s), `_peakMiningCount` / `_nextMinerRebuyTime` (10 s), `_savingUnit` / `_savingSince` (saving rows), `_lastCapSpend`, `_observedReleaseVersion`.
- `EnemyFleetPlanPicker._planSaving` (kept pick; `SavedPickPrice` gates heroes with last tick's pick). `EnemyStructurePicker` platform counts + small/big tier timers.
- Outputs others read between ticks: `DefenseReserve` (`EnemyDefenseSnapshotBuilder`), faction `IsAtUnitCap`, `HasAssaultSurplus`, `SavedShip*` (battle side, `EnemyProductionService` refunds). Shared input: `PriorityConstructionPending` (written by `EnemySiteConstructionController`).
- Not saved: none of these is in `AiProductionSaveSource`.

**Proposed split (smaller than a full step list):**
- `EnemyPurchaseRecorder`: `RecordExtraPurchase`, `TrackSaving`, `GetSavingForSeconds`, `RecordCapSpend` + `_savingUnit`, `_savingSince`, `_lastCapSpend` (792–804, 835–840, 981–995). Every buy needs it.
- `IEnemyPurchaseStep { bool TryBuy(int shipCount); }` for the self-contained buys, each owning its timer:
  - `EnemyPatrolWingPurchase` (845–866, `_patrolWingRetryAt`), `EnemyHeroPurchase` (wing + ship, 900–953), `EnemyAllySiegePlatformPurchase` (873–894; needs last tick's cap flag passed in).
  - Pre-list order: patrol wing → hero wing → hero ship → ally siege platform (as today); `shipCount` computed before the list (`CountReservedShips` is a pure count).
- `EnemyScoutPurchase` (809–833), `EnemySecondStationPurchase` (672–717, `_nextStationPlacementCheck`), `EnemySurplusPurchase` (735–790), `EnemyParallelInterceptorPurchase` (960–977): called at their current points, not from a list (each sits between ladder overrides).
- Stays in `EnemyProductionStrategy`: steps 6–22 as one method (~420 lines → ~400), `_capacityBlocked`, ship-loss memory, research/miner timers, `DefenseReserve`, faction outputs. Strategy ~998 → ~700 lines.
- Avoid: one class per ladder category. Steps 7–22 share ~40 locals (`shipChoice`, `pickId`, `hasPick`, `levelData`, `secondStationReserve`, `mandatoryCosts`, `snapshot`); a per-tick context object would carry them all and hide the override order.

**Parity risks:**
- `_capacityBlocked` lags one tick for steps 5–7 and is fresh for later `TrySelectShip` calls (391, 544, surplus 769).
- Heroes read last tick's kept plan pick (`SavedPickPrice`) before this tick's plan pick; moving them after step 7 changes buys.
- Early returns (2–5, 12) skip the faction outputs and `DefenseReserve`; they keep last tick's values. A step list that always writes them changes the battle side and refunds.
- Money is spent live (`Purchase` → wallet); only `mandatoryCosts` and `DefenseReserve` reserve. Reordering any two buying steps changes which one gets the money.
- `_plan.Evaluate` + `TrySelectPlanUnit` mutate the kept pick; the surplus loop calls them again.
- `DefenderArrivalSeconds` is written on the shared pressure tracker at 247 before the ship picker reads it.
- Telemetry row order per tick (`fleetPlan`, `fittingShip`, `production-wait`, `capSpend`, purchase rows) must stay.

**Tests:** `EnemyProductionDecisionModelTests` (ladder, `IsLevelDue`, priority), `EnemyProductionStrategyTests` (20 scenarios through the public API with a fake purchase processor), `EnemyFactionControllerLifecycleTests` (service). Write first:
- one tick with patrol wing + hero both due → only the patrol wing; hero waits for last tick's kept pick;
- cap at tick N → tick N+1 defense selection and ally-siege gate see it;
- an early-return tick leaves `IsAtUnitCap`, `HasAssaultSurplus`, `SavedShip*`, `DefenseReserve` unchanged;
- second station / its level / reserve return before a ship; throttle with active production;
- L4 capital override only in `PrefersAssaultCapitals` states; surplus loop stops when money does not drop; parallel interceptor respects `mandatoryCosts`;
- golden list of telemetry event names for one full tick.

**Recommendation: split less.** Move the recorder and the 7 self-contained buys out (they already are separate methods with their own timers); keep the main choice and ladder overrides in one method, because their order and shared locals are the behaviour. A full per-category step list is not clearly better than today: it needs a ~40-field tick context and makes the override order harder to see. Main parity risk: the one-tick lag of `_capacityBlocked` and of the kept plan pick, both read before they are rewritten.

### Step 8 — Telemetry and context builder
- [x] Telemetry out of decision code (run G, 2026-12-07): one `Enemy<Feature>Recorder` per feature, built by its user from its own dependencies (no registrations, no constructor changes); decision classes call event-named methods.
  - 8f `76bfe3904`: `Team/EnemyTeamAnswerRecorder` (107): armadaPick, armadaResponse, allyDefense, humanPush. One per answer → `_lastArmadaPick`, `_armadaPickCause`, `_armadaPickSince`, `_lastArmadaResponse`, `_lastAllyDefense` keep per-answer lifetime.
  - 8g `1b0913455`: `Group/EnemyGroupRecorder` (89; no memory): stateSwitch, stateSwitchHeld, objectiveSwitch (group rows, anchor), shipLost, strikeCycle, groupOrders, reinforcementDrop, scuttle, decision, recoveryAnchor, recoveryMode. `Fleet/EnemyZoneAllocationRecorder` (151): zoneAlloc + `_lastAllocation`, zoneDefense + `_defendedZones` (one per planner). Builder gained `internal Owner`.
  - 8h `94707cccc`: `Group/Capture/EnemyCaptureRecorder` (101): capture objectiveSwitch, zoneEval + reported verdicts, captureBlocked + filter counts + report interval (one per capture planner).
  - 8i `788f8e08f`: `Wings/EnemyWingRecorder` (243, > 200): wingAssignment, wingJobs (+ change memory, 6 s interval, job describers), wingZoneLeft, raidSkip, zoneStrikeSkip (+ per-group reasons), patrolWing, pathfinder, spawnBeacon. One per planner. `IsGuardingCarrier` → `EnemyWingAssignments` (describer + zone macro).
  - 8j `6e79c93e9`: `Economy/Deployment/EnemyDeploymentRecorder` (109): deployment*, defenseWaveHeld, buildCompleted, capitalRefunded (+ interval, count; service instance), spawnAttempt, flankRejected.
  - 8k `48ede8ecb`: `Economy/Structures/EnemySiteBuildRecorder` (75): siteBuild rows, satellite row, idle pads + `_lastIdlePads`.
  - 8l `7fa495565`: `Economy/EnemyProductionRecorder` (67): purchaseAccepted/Rejected, station (+ 15 s interval, last station), reserveRefund, queueRefund. `EnemyPurchaseRecorder` (113) gained the main purchase row, fittingShip, both production-wait rows; `SavingUnit` removed (no reader).
  - 8m `a603cbfc4`: `Sensing/EnemyTargetRecorder` (49): objectiveSwitch (committed, local), huntMemory + `_lastHuntMemory`. `_localSwitchId/_localSwitchAt` stay in the finder: the squadron hold reads `_localSwitchAt`.
  - 8n `cb1dc9819` AssaultGate: `Group/EnemyAssaultGateText` (static, 32): `Mark`, `CanAssemble`, `AssaultRetry`, `RequestDeferred`, `TeamAssault`, `Staged`. Each call replaces one `+=` at the same point → same text and order (Build mark → `DecideOwnState` → `DeferTeamRequest` → `TeamAssault.Update`). Context keeps `string AssaultGate` (tests read it; no per-context object). The base gate rating text stays in `RateAssaultGate` (20 values).
  - 8o `592be95f1` fix: `EnemyShipTaskGroup` builds its recorder on the first row (a test passes a null builder; the old rows read the builder only when writing).
  - Stayed inline (short rows or entangled with decision state): `EnemyStructurePlacementService` (placement / placementDeferred / placement-search / defensePlacementBlocked sit in dedicated record methods over placement internals), `EnemyShipPicker` (3), purchases (1–2 each), `EnemyFleetPlanPicker`, patrol service/ship controller, `EnemyLocalFightBuilder` localRating, `EnemyGatherPointPicker`, builder `RecordStabilityEvent` / `RecordZoneAllocation` (public entry points), pathfinder sent/arrived memory in `EnemyWingPatrol` (drives the staging re-search).
  - Parity proof: scratch scan of every string literal under `EnemyAi` (interpolation holes reduced to `{}` + format spec): `fe30b0434` 808 vs HEAD 802, identical multisets except `"siteBuild"` 7 → 1 (recorder writes the event name once). Telemetry calls in decision files e.g. deployment service 9 → 0, landing picker 4 → 0, production service 7 → 0, strategy 4 → 0, site construction 8 → 0, capture 5 → 0, task group 8 → 0, commander 4 → 0, planner 3 → 0, wing planners 9 → 0, target finder 3 → 0, team answers 5 → 0.
  - Evaluation-order deltas (no output change): counts passed eagerly where rows read them lazily (`zoneStrikeSkip` list counts, `captureBlocked` counts in release); `GetArrivalSeconds` of the production-wait row evaluated as an argument (pure).
- [x] Context builder (run F, 2026-12-07): `EnemyStrategicContextBuilder` 1792 → 1363 lines; `Build` 500 → 54 lines; longest method `AssembleContext` 68.
  - 8a `4cd9aee93`: one wiring path — both constructors set their dependencies, then call `WireCollaborators()` (all per-builder `new` lines). Root creates the shared `EnemyZoneCaution`, `EnemyZoneHoldAssessor`, `EnemyFleetSituation`; the group copy takes them. Collaborator fields lost `readonly` (set once there). Why not a chained private constructor: VContainer picks the constructor with the most parameters, private included.
  - 8b `54709c91c`: `Sensing/EnemyTeamZones` (138; `_enemyTeamZones`, `_rosterTeams`: count held, majority, behind, nearby held zone, hostile zone), `Sensing/EnemyHomeFinder` (125; own base, home, own station count), `Sensing/EnemyUnseenFleetEstimator` (65; consts incl. `MAX_UNSEEN_INVESTMENT_SHARE`), `Group/EnemyRecoveryAssessor` (50; recovery update). One per builder. Reflection test `AssaultGate_CountsZonesHeldByTheWholeTeam` → `builder.TeamZones.CountTeamHeldZones`.
  - 8c `0af9746cf`: `Fleet/EnemyFleetSituationAssessor` (221; `AssessStation`, armada situation, `RateStationDefenseWith`, `TryCopyOutmatchingArmada`, `GetFlankWaveHoldSeconds`; station defenders, flank, fleet and outmatching-armada forces). Writes the `EnemyFleetSituation` flags directly; builder flag properties are now getters. Base threat force → `EnemyBaseThreatBuilder.ThreatForce` + `BuildThreatForce(now)` (one cached predicate; Build and `AssessStation` on the main builder still share it). `EnemyFleetSituation.GetTradeCorrection` added. `_hostileEconomyPressure` field → Build local (Build always rewrote it before reading).
  - 8d `ba240456d`: `Fleet/EnemyScuttlePicker` (143), `Economy/Deployment/EnemyDeploymentSafety` (126; `CAPITAL_LANDING_SAFE_RADIUS` moved, no other reader). Created by the main builder, shared by group builders (no state).
  - 8e `fe30b0434`: `Build` = `CollectOwnShips` → `MeasureOwnFleet` → `FindHomeAndFocus` → refresh + fleet target → `BuildFleetForces` → `BuildBaseThreat` → `FindLocalFightAndTargets` → `ShareStrikeStrength` → zone count + `SelectCaptureObjective` → `PlanRetreat` → `FindGuardPosition` → base threat ratio → `RateFleet` → `RateAssaultGate` → `SampleAdvantageAndDecideHunt` → assault target, mark → `CreateSnapshot` → `CollectShipAndTargetForces` → `AssembleContext`. Results travel as `EnemyContextFocus`, `EnemyContextRatings`, `EnemyRetreatPlan`, `EnemyAssaultGateResult` (readonly structs, `Group/`), passed `in`.
  - Callers: `EnemyUnitCommander` caches `FleetSituation`, `DeploymentSafety`, `Scuttle` from the builder; planner reads `HomeFinder`, `TeamZones`. Still reached through the builder: `Group`, `RouteSafety`, `Targets`, `Capture`, `LocalFight`, `PoolZones`, `BaseThreat`, answers, `TeamAssault`, `StrikeSituation`, `TeamAnswersFor`, `TeamCooperation`, `AlliedMarkers`, the fleet flags, `OwnReinforcement`, `RecordStabilityEvent` / `RecordZoneAllocation`.
  - Stayed in the builder (Build helpers on its own fields): `FindZoneStrikecraft`, `FindOwnSatelliteInAssignedZone` (reads `AssignedZoneId`), `RateStrengthMark`, `AddEscortingAirWing`, `IsRegrouped` (formation buffers), `IsRetreating` / `IsStrikeCycleShip` (`_cycle`), `GetShips`. The ~700 lines of stages stay: they write group, target, capture and retreat state in order; moving them into collaborators is a later step, not needed for named stages.
  - Allocation per Build: closures moved with their stage → 2 closure objects (`FindHomeAndFocus` on `focusEnemy`, `BuildFleetForces` on `self` + `focusEnemy`) instead of 1; the base-threat predicate is now cached (one delegate fewer). Net object count per Build unchanged; no LINQ, lists or new buffers. Markers keep names and cover the same calls.
  - Reusable guidance: VContainer picks the most-parameter constructor including private ones → share constructor wiring through a private method, not a longer private constructor. Candidate for `Rules/CODE_RULES` (not added in this run).
- [x] Remaining 700+ line classes, one per commit. Run H (2026-12-07) did the first three; run I (2026-12-08) the last three:
  - 8s `0cffd3eba` `EnemyTargetFinder` 957 → 460. New in `Sensing/`: `EnemyLocalThreatPicker` (300; `LocalThreat`, `SiegeFight`, focus queue + candidates, priority state, `_localSwitchId/_localSwitchAt`), `EnemyFleetHunt` (241; `FleetTarget`, hunt commitment, `_emptyFleetIds`, `HUNT_FLEET_*`), `EnemyRaidTargetPicker` (164; `RaidTarget`, raid commitment, `RAID_CONTEST_*`). Stayed: last stand, assault, station attacker, focus enemy, counts, shared `IsNearHostileBase` / `GetTargetScore` / `Commit` (+ recorder). Finder forwards the moved members → builder and reflection tests (`GetMethod("FindLocalThreat")` etc.) unchanged. Longest: `EnemyLocalThreatPicker.FindLocalThreat` (~100: one scan writing 5 shared locals in order; no clean cut), `EnemyRaidTargetPicker.FindRaidTarget` (~95, same).
  - 8t `3045c87cf` `EnemyRouteSafety` 730 → 465. New in `Sensing/`: `EnemyHazardCheck` (101; `ION_RISK`, `HAZARD_EXIT_*`), `EnemyWithdrawRoute` (264; withdraw point, hostile ground, `IsRouteThrough`, cut-off, under fire; `WITHDRAW_BLOCK_REACH`, own `_blockers` scratch + route fields + cached predicate). Stayed: objective/route safety, static defense, detours, retreat anchor (share `_objectiveThreat`, `_route*`, reason text). `WithdrawRouteTests` → `EnemyWithdrawRoute.IsRouteThrough`. Longest: `FindWithdrawPoint` (~75).
  - 8u `23f22cbcd` `EnemyStructurePlacementService` 989 → 743. New in `Economy/Structures/`: `EnemyPlacementSearch` (164; ring constants, counters, `AwayFrom`, markers `Near`/`Map`/`IsPlacementSafe`, `placement-search` row), `EnemyPlacementLosses` (97; destroyed queue, lost bases, `BaseLostAt`), `EnemyPlatformQuota` (135; zone holds, settled zone, ring/zone limits, platform count, repairer cover, `PLATFORM_ZONE_HOLD_SECONDS` → tests follow). Stayed (743, above the ~500 guide): the six searches, frame caches, station tracking (lost-base detection invalidates the caches), candidate filter (`_siegeSearch`/`_bigPlatformSearch` flags), rows `placement` / `placementDeferred` / `defensePlacementBlocked`. Second station (~72) and defense search share all of these → moving them needs callbacks into the service; not done. Test added: `EnemyPlacementLossesTests` (3). Longest: `TryGetSecondStationPosition` (~72).
  - Parity: string-literal scan of `EnemyAi` `ac0e1cafe` vs `23f22cbcd`: 332 = 332, identical multiset (events, fields, markers). No new per-call allocation: new pieces built once by their owner; cached delegates kept (`_includeWithdrawBlocker` moved, `_acceptPlacement` passed as argument); one extra `ForceComposition` per route safety (construction, not per call). Order of steps unchanged; `Reset` clears the same state in a different but independent order.
  - 8p `7372e1c98` `EnemyShipTaskGroupPlanner` 948 → 565; `Allocate` 205 → ~60 (stages: `NoteCurrentZones` → `RunAllocator` → `OverrideAllocator` → `MoveShips` → park + guard points → `SetGatherAndDeployment` → `CountExpansionZones` → rows); longest method `Allocate`. New in `Fleet/`: `EnemyAllocationPool` (155; pooled ships, forces, force cache, total, distance delegate, weak target, `WEAK_ATTACK_FLOOR`), `EnemyZoneBlocks` (124; blocked-until map, blocked ids, expiry list, siege watch, evaluator, group force, `WEAK_ZONE_SWITCH_SECONDS`), `EnemyZoneAssignment` (219; current/target lists, recall rules, siege raid, W47 zone plans, W68 scout first, `SIEGE_RAID_MAX_SHIPS`), `EnemyFallbackRoles` (92; station count, turtle-until, last-stand latch + point). Stayed: membership (reconcile, park, rebuild, find/create zone groups: the planner's own job; tests reflect `GetOrCreateZoneGroup`/`RebuildGroups`), gather/deployment points, guard points, recall labels (`_recall` telemetry), `TURTLE_SECONDS`/`RICH_BANK`/`SIEGE_RAID_BANK` (read outside). Reflection on `_lastStand` → `planner.Fallback.LastStandLatch`. Test added: `EnemyZoneAssignmentTests` (4).
  - 8q `74de3dab4` `EnemyUnitCommander` 794 → 522; longest method `FinishDecisionCycle` (~64). New: `Fleet/EnemyReinforcementRally` (157; rally resolution, task rally, ally-defense landing; no state), `Fleet/EnemyReinforcementDropRequest` (50; D3 point + until, `DROP_REQUEST_SECONDS`), `Fleet/EnemyFleetLossWatch` (61; fleet + cycle time-to-loss and point), `Orders/EnemySpawnZoneExit` (125; W55 exit targets). Stayed: the scheduled cycle (begin / one group / finish; order of steps, markers, scheduler unit) and `IEnemyAiStateProvider` itself — the class is registered `AsImplementedInterfaces().AsSelf()`, so moving the interface would change registrations; its members are now one-line forwards. No direct test for the fleet-loss watch / drop request (need a builder with a local threat); covered through `EnemyUnitCommanderTests`.
  - 8r `ac0e1cafe` `EnemyStrikeOrders` 904 → 411; `IssueAttackOrHunt` 190 → 40 (stages `TryAssembleAttackers` → `CheckReady` → `PickDpsAnchor` → `IssueReadyStrike`/`IssueScreens` or `HoldForCounters` → `OrderUncommittedShips`); longest method `OrderUncommittedShips` (~52). New in `Orders/`: `EnemyFocusFireOrders` (316 > 200: strike limit/rank, overflow split, multi-target focus, overflow attack-move, capped marker attack; one job, its five scratch lists), `EnemyShipTargetCommitment` (124; retarget reason, sent-target row, hold, keep own target; state stays in `EnemyTaskForceMemory`), `EnemyBattleFormation` (123; slot scratch lists, carrier stand-off), `StrikeCycle/EnemyStrikeCycleOrders` (115; cycle slots, cycle ships, retreat points; built by the executor, strikes through `EnemyStrikeOrders.IssueStrike`). Callers moved: executor (`_strikeCycle.Apply`, `Strike.FocusFire.IssueCappedMarkerAttack`), defense (`Strike.Formation.BattleOffsets`, `Strike.FocusFire.StrikeLimit/StrikeRank`). Test added: `EnemyShipTargetCommitmentTests` (1).
  - Parity: string-literal scan of `EnemyAi` `592be95f1` vs `ac0e1cafe`: identical except whitespace inside two multi-line literals' regex artefacts and one `""` (the local fight now passes `path: ""`, the old default). No new per-call allocation: new pieces are built once by their owner; lists passed as `List<T>` so `foreach` keeps struct enumerators; delegates cached as before. Markers and `#if` code untouched. Only ordering change: `_reserveTurtle = turtle` is written a few statements earlier in `Allocate` (no reader in between).

#### `EnemyShipTaskGroupPlanner` job map (run H, source `592be95f1`, 948 lines) — parity checklist
| Job | Lines | Fields it owns | Called by |
|---|---|---|---|
| Membership: reconcile ships, park/rebuild groups, find/create zone groups | 126–178, 856–946 | `_groups`, `_zoneGroups`, `_members`, `_reserve`, `_idleZoneGroups`, `_lastGroupId` | commander `Reconcile`; tests reflect `GetOrCreateZoneGroup`, `RebuildGroups` |
| Allocation cycle (`Allocate` 184–388: one 200-line method) | 184–388 | `_allocator`, `_zoneReservations`, `_recall`, `_scoutGate`, public points | commander cycle end |
| Pool collection: pooled ships + forces, center, speed, distance, weak target | 753–762, 769–799, 805–854 | `_poolShips`, `_poolForces`, `_forceCache`, `_poolTotal`, `_distance`, `WEAK_ATTACK_FLOOR` | `Allocate`, stalled-siege check |
| Zone blocks: retreats, stalled sieges, expiry | 664–751 | `_blockedUntil`, `_blockedZoneIds`, `_expiredBlocks`, `_siegeWatch`, `_evaluator`, `_groupForce`, `_hasZoneForce`, `WEAK_ZONE_SWITCH_SECONDS` | `Allocate` start |
| Assignment overrides: siege raid, W47 zone plans, W68 scout first | 395–412, 529–610, 636–662 | `_current`, `_assignment`, `SIEGE_RAID_MAX_SHIPS` | `Allocate` recall stage |
| Fallback roles: turtle after station loss, W48 last stand | 461–506 | `_stationCount`, `_turtleUntil`, `_lastStand`, `_reserveLastStand`, `LastStandPoint` | `Allocate` start; `GetRole`; test reflects `_lastStand` |
| Gather / deployment / guard points | 326–345, 617–634 | `GatherPoint`, `DeploymentPoint`, `PlannedWaveTarget` (stay) | `Allocate` |

#### `EnemyUnitCommander` job map (run H, source `7372e1c98`, 794 lines) — parity checklist
| Job | Lines | Fields it owns | Called by |
|---|---|---|---|
| Scheduled cycle: begin (patrol sample, own ships, `AssessStation`, pathfinder/patrol pick, `Reconcile`), one group per unit, finish (primary, snapshot copy, publish, `Allocate`, scuttle, reservations) | 315–479, 481–537, 580–678 | `_ships`, `_reservedCaptureObjectives`, `_workHandle`, `_cycle*`, `_nextGroupIndex`, markers | `EnemyAiScheduler` (`RunScheduledUnit`); container lifecycle |
| Decision publish (`LastDecision`, `LastSnapshot`, decision row, console log) | 764–792 | `_hasDecision`, `_lastContext`, `_actionReason`, `_recoveryStartedAt` | cycle finish; debug views |
| `IEnemyAiStateProvider` simple facts (forwards to planner, builder, `EnemyFleetSituationAssessor`, `EnemyDeploymentSafety`) | 93–123 | – | economy (production, deployment) |
| Reinforcement rally: defended station, pressured group base, last stand, main-force task rally, deployment/gather point, any task rally; ally-defense landing | 144–277 | – (reads planner, deployment safety, locator, `_hasDecision`) | economy; cycle begin (pathfinder rally) |
| D3 reinforcement drop request | 32, 84–85, 125–135, 539–554 | `_dropRequest`, `_dropRequestUntil`, `DROP_REQUEST_SECONDS` | group evaluation; economy `TryTakeReinforcementDrop` |
| Fleet emergency: shortest time-to-loss of the last cycle | 87–91, 137–142, 556–578 | `_fleetTimeToLoss`, `_fleetLossPoint`, `_cycleFleetTimeToLoss`, `_cycleFleetLossPoint` | group evaluation, cycle begin/finish; economy |
| W55 spawn-zone exit orders | 53–54, 680–762 | `_zoneExitTargets` | group evaluation; ship removal; `LateDispose` |

#### `EnemyStrikeOrders` job map (run H, source `74de3dab4`, 904 lines) — parity checklist
| Job | Lines | Fields it owns | Called by |
|---|---|---|---|
| Hit-and-run cycle orders: forget lost strikers, strike / pull back / recover | 65–142 | `_cycleSlots`, `_cycleShips`, `_cycleRetreatPoints` | executor `Execute` (before the state) |
| Attack or hunt: assemble the attack force, readiness + anchor, strike / screens / hunt, wait for counters, push + uncommitted ships, action reason (one 190-line method) | 162–353 | `_committedShips`, `_pushShips`; consts `READY_*`, `ANCHOR_DPS_SWITCH_FACTOR` | assault, hunt, raid states; defense orders |
| Local engagement | 144–160 | – | engage-local state |
| Strike attack: overflow split, retarget reasons, one attack order per reason | 363–412 | `_strikeShips`, `_retargetReceivers` | cycle, local fight, attack-or-hunt |
| Focus fire limits: strike limit/rank, overflow split, multi-target focus, overflow attack-move, capped marker attack | 415–685 | `_overflowShips`, `_strikeOrder`, `_keptTargetShips`, `_focusPool`, `_focusReceivers` | strike attack; executor marker attack; defense (`StrikeLimit`, `StrikeRank`) |
| Sent-target memory (per-ship commitment): retarget reason, sent-target row, hold, keep own target | 691–772, 821–834 | – (`SentTargets`, `TargetSwitches` live in `EnemyTaskForceMemory`) | strike attack, focus fire |
| Battle-formation slots + carrier stand-off | 778–819, 841–889 | `_positions`, `_radii`, `_destinations`, `_newSlotShips` | strike attack; defense (`BattleOffsets`) |

#### `EnemyTargetFinder` job map (run I, source `ac0e1cafe`, 957 lines) — parity checklist
| Job | Lines | Fields it owns | Called by |
|---|---|---|---|
| Local threat: closest visible ship by distance² ÷ priority², kept pick, squadron hold, focus queue, switch memory + row | 109–245, 773–870 | `LocalThreat`, `SiegeFight`, `_focusQueue`, `_focusCandidates`, `_localMeanDps`, `_localFinishing`, `_localOwnClass`, `_localSwitchId`, `_localSwitchAt`; `DAMAGED_SHARE`, `FINISH_WEIGHT`, `MIN/MAX_DPS_RATIO`, `LOCAL_FOCUS_QUEUE` | builder `FindLocalThreatAndTargets`; tests reflect `FindLocalThreat` |
| Fleet hunt: closest known ship (fleet-focus scale), commitment, remembered fleet, hunt memory row | 477–580, 872–954 | `FleetTarget`, `_huntCommitment`, `_emptyFleetIds`; `HUNT_FLEET_*` | builder (fleet target, hunt memory); `FindFocusEnemy`; tests reflect `FindClosestKnownShip` |
| Raid / sabotage target: closest safe structure, mines first, contested race | 316–412, 749–766 | `RaidTarget`, `_raidCommitment`; `RAID_CONTEST_*` | builder; tests reflect `FindRaidTarget` |
| Last stand target (weakest killable ship, else a mine) | 247–314 | `_lastStandShip`, `_lastStandCommitment` | builder (last stand) |
| Assault target near a hostile station (siege weight) | 599–680, 840–854 | `_assaultShip`, `_assaultCommitment` | builder; `EnemyStrengthRatingTests` |
| Focus enemy, station attacker, known-ship count | 437–475, 582–597, 682–707 | – | builder, pool zones, situation assessor, recovery, ally defense, human-ally watch |
| Shared: near hostile base (+ cached delegate), closest entity, target score, `Commit` (+ objectiveSwitch row) | 414–435, 709–771 | `_recorder`, `IsNearHostileBaseCheck`; `BASE_EXCLUSION_MARGIN` | every pick above; capture, pool zones, home finder |

#### `EnemyRouteSafety` job map (run I, source `0cffd3eba`, 730 lines) — parity checklist
| Job | Lines | Fields it owns | Called by |
|---|---|---|---|
| Objective / route safety: defended target, objective safe, reachable, retreat anchor, route + static defense + threat verdict, reason text | 141–163, 244–358, 512–518, 565–676 | `_objectiveThreat`, `_includeDefender`, `_includeRouteThreat`, `_defenderCenter`, `_route*`, `_objectiveSafetyReason` | capture planner, raid picker, builder, allied-marker answer, recovery, tests |
| Detours: around a hostile center, G6.3 route via | 88–139, 520–563 | `_routeVia`, `DETOUR_OFFSETS`, `CENTER_ROUTE_MARGIN` | builder context, capture planner; test `RouteAroundHostileCenter` |
| Hazards: ion risk, in storm, in any hazard, avoid ion fight, rest point out of the storm | 165–242 | `ION_RISK`, `HAZARD_EXIT_*` (reads `_hazards`, `_group.ShieldShare`) | target pickers, builder, strike situation, own safety checks |
| Withdraw: withdraw point (P4 cost, hostile ground, N4 under fire), cut-off, route-through geometry | 360–510, 678–727 | `WITHDRAW_BLOCK_REACH`, `_includeWithdrawBlocker` (shares `_objectiveThreat`, `_routeOrigin`, `_routeSegment` with route safety as scratch) | builder retreat plan, strike situation (fallback points); `WithdrawRouteTests` |

#### `EnemyStructurePlacementService` job map (run I, source `3045c87cf`, 989 lines) — parity checklist
| Job | Lines | Fields it owns | Called by |
|---|---|---|---|
| Ring search: rings near an anchor, map-wide rings, bounds, away-from-hostiles half, hostile-reach safety, counters + `placement-search` row | 23–32, 63–68, 872–972 | `_candidatesTested`, `_safetyChecks`, `_awayFrom`, `_placementRadius`; markers `Near`, `Map`, `IsPlacementSafe` | every search below; defense-blocked report |
| Loss memory: recent destroyed positions, lost own bases (closed area), base-lost time | 33–35, 49–50, 87–88, 96, 788–808, 838–850, 974–987 | `_recentDestroyedPositions`, `_lostBases`, `_baseLostAt` | `IsPlaceable`, miner gate, placement row, station tracking, `Reset` |
| Platform quota: W50 zone holds + settled zones, station-ring and zone limits, own armed platforms, repairer cover | 37–44, 53–54, 89–91, 246–267, 270–383, 453–465 | `_zoneHeldSince`; `PLATFORM_ZONE_HOLD_SECONDS` (tests read it) | defense, repair, ally-siege searches; defense-blocked report |
| Searches (miner/structure, defense, repair, ally siege, second station, scout) + frame caches | 155–244, 389–451, 536–728 | `_placement*`, `_scout*`, `_hasPlacement`, flags `_bigPlatformSearch`, `_siegeSearch`, `_placementSource`; markers `TryGetPosition`, `Zones`, `ScoutTarget`, `ThreatSnapshot` | economy purchases, deployment, wings (through `IEnemyStructurePlacementService`) |
| Station tracking (production base, lost-base detection → invalidates caches), candidate filter, physics clear | 730–760, 810–870 | `_trackedBase`, `_trackedBaseCenter`, `_physicsFrame`, `_threats`, accept delegates | searches |
| Rows: `placement`, `placementDeferred`, `defensePlacementBlocked` (+ interval, `#if`) | 467–534, 762–780 | `_nextDefenseBlockedReport` | purchases; defense search |

#### `Build` map (run F, source `616443ce6`, lines of `EnemyStrategicContextBuilder.cs`) — parity checklist
| # | Lines | Block | Reads | Writes / side effects |
|---|---|---|---|---|
| 1 | 785–788 | cycle setup | `cycle`, `preferStrategicObjectives` | `_cycle`; `_group.GroupId`, `.CommittedBody`, `.PreferStrategicObjectives` |
| 2 | 790–809 | own ships | `ships`, `_shipService`, `_entityLocator` | `_group.GroupScoped`; `_group.OwnShips` (cleared, refilled) |
| 3 | 810 | reserved sites | `reservedCaptureObjectives` | `_capture.ReservedCaptureObjectives` |
| 4 | 811–854 | measure fleet | `_faction` (level, faction data, assault capital), health | `_group.IonRiskWeight`, `.OwnShipIds`, `.ShieldShare`; `_assaultCapitals`; locals `fleetInvestment`, `assaultInvestment` |
| 5 | 855–858 | origin, home | ships, `_productionAccess`, `_stationPressure`, snapshot, `_targets.FindClosestEntity` | locals `origin`, `ownBase`, `home` |
| 6 | 860–871 | focus enemy | `_humanAllyWatch.FindAllyAssaultStation` (S6, main force, no pressure), `_targets.FindFocusEnemy(home)` | `_teamPicture.Cooperation.FocusEnemy` (ally assault only) |
| 7 | 872–875 | base target | `_targets.FindClosestEntity` (closure on `focusEnemy`) | `_group.StrategicCenter` |
| 8 | 876–882 | refresh + fleet target | clock | `_teamPicture.EnsureRefreshed`; `_targets.FleetTarget`; `_group.GetHostileEconomyPressure` (writes `OwnIncome`, `HostileIncome`) |
| 9 | 883–898 | forces (`FORCE_BUILDS_MARKER`) | `_group.GroupScoped`, `.OwnShipIds` | `_group.OwnForce`, `.OwnForceValue`, `.OwnTeamForce` (root only), `.FocusTeamForce` |
| 10 | 899–908 | base threat (`BUILD_BASE_THREAT_MARKER`) | `ownBase` | `_baseThreat` threats + `DefendedAsset`; `_baseThreatForce` (shared with `AssessStation` on the root builder) |
| 11 | 909–926 | local forces (`FORCE_BUILDS_MARKER`) | `_localFight.BuildLocalForces`, ion storm | `_group.LocalOwnForce`, `.LocalThreatForce`, `.LocalOrigin`, `.BuiltOwnBase` |
| 12 | 927–937 | local / raid targets (`FIND_RAID_TARGET_MARKER`) | pressure, `TeamStationPressure` | `_targets.SiegeFight`, `.LocalThreat`, `.RaidTarget` |
| 13 | 938–941 | recovery (root only) | `_group` forces | `_recovery.Update` |
| 14 | 943–963 | strike share (main force) | ships' speed, `IsRetreating` | `PublishStrike`, `AddAlliedStrikeStrength` → `_combinedStrikeForce` |
| 15 | 965–977 | zones + capture (`SELECT_CAPTURE_OBJECTIVE_MARKER`) | zones | `_group.AssessedForce`, `.Home`; `_enemyTeamZones`; `_capture.BehindOnZones`; capture selection (sticky state) |
| 16 | 978–1001 | withdraw / retreat | live local rating, `_localFight.FightStartRaw` | `_retreatPoint` |
| 17 | 1002–1023 | guard position | center zone, `ZoneHoldsBack`, `ZoneGuardPoint`, `IsReserve`, `LastStandPoint`, `ReserveStagingPoint` | – |
| 18 | 1025–1031 | reasons, base ratio | `_baseThreatForce` | – |
| 19 | 1033–1074 | fleet rating | reach, unseen estimate, trade ledger | `_localFight.RecordFight` (group), `_group.UpdateReinforcementCredits`, `.ReachExcluded`, `.CollectReach`; `_localFight.NoteRating` |
| 20 | 1076–1110 | assault gate | `_faction`, `FleetAssaultCapitals`, `EndGameSituation`, `PressSituation` | `AssaultGate` (telemetry text) |
| 21 | 1111–1144 | smoother + hunt | profile | `_advantageSmoother.Sample`; `_targets.RecordHuntMemory`; `_targets.LocalThreat` (last stand) |
| 22 | 1146–1150 | assault target, mark | intel | `AssaultGate +=` `mark`, `mustSpend` |
| 23 | 1151–1193 | snapshot | all above | – |
| 24 | 1194–1221 | ship / target forces (`ADD_TARGET_FORCE_MARKER`) | entities | `_group.ResetLent`, `.Receivers`, `.ShipForces`, `.TargetForces` |
| 25 | 1222–1278 | assemble | capture area | context (`LocalFocusQueue` list copy, zone strikecraft) |
- Per-`Build` allocations at `616443ce6`: one closure object (`self`, `focusEnemy`), delegates at 873, 887, 891 (root), 895, 905, 1259; `LocalFocusQueue` list when not empty; the context and its strings.

## Edge Cases
- R7: `Model` subclasses name no `UnityEngine` type → `EnemyGroupState` is not a `Model`; `EnemyStrategicDecisionModel` may hold states but not call `Execute`.
- 14 AI test files use reflection → convert when their class is split (`Rules/CODE_RULES` → Tests).
- Only 2 fixtures reach the planner today (`EnemyStrengthRatingTests`, `EnemyUnitCommanderTests`).
- `UpdateTeamAssault` reads `_allyHumanShips` filled by `FindAllyAssaultStation` earlier in the cycle → `TeamHumanAllies` removes that order dependency.
- Hot paths: none here; AI decides every 0.5–4 s per group. Keep `EnemyAiScheduler` units and markers unchanged.

## Verification
- Per step: `unity recompile --json` 0 errors.
- Phase end (steps 1–3, 4, 5, 6–8): `EnemyAi`, `Composition`, `-TestName DependencyDirectionTests` — on user request only.
- Acceptance: user plays one skirmish vs AI after steps 3, 4 and 5.
- Run A (2026-12-07, after `d551dc720`, scenes clean, standard runs): `-Category EnemyAi` 1048 passed / 0 failed / 0 skipped (25 s); `-TestName DependencyDirectionTests` 4 passed / 0 failed. No fixes needed; no `DependencyExceptions.txt` change. `Composition` not run (not asked for run A). In-game skirmish check pending.
- Run B (2026-12-07, after `86667cd07`, scenes clean, standard runs): `-Category EnemyAi` 1056 passed / 0 failed / 0 skipped (27 s; +8 new tests); `-TestName DependencyDirectionTests` 4/4; `-Category Composition` 50/50 (83 s). No fixes, no `DependencyExceptions.txt` change, no Editor restart. In-game skirmish check pending.
- Run C (2026-12-07, after `e7c06aea0`, scenes clean, standard runs): `-Category EnemyAi` 1063 / 1064 (25 s); failed `EnemyTeamRequestLadderTests.TurtleAndLastStand_…(False,True)` (test setup: no guard position) → fixed `c40a3ed7a`, `-TestName EnemyTeamRequestLadderTests` 6/6; `-TestName DependencyDirectionTests` 4/4. Parity tests were not run against pre-restructure code (no runs between commits). No `DependencyExceptions.txt` change, no Editor restart. In-game skirmish check pending.
- Run D part 0 (2026-12-07, step 5 parity): detached `c08018ae9` (pre-restructure code) + `EnemyTeamRequestLadderTests.cs` from `c40a3ed7a` (not staged); recompile 0 errors; `-TestName EnemyTeamRequestLadderTests` 6/6 passed (kept ally defense, local fight ×2, pull-back, turtle, last stand). Same 6/6 on `c40a3ed7a` (run C) → no behaviour difference found by these cases. Restored: file reset, `main` at `c40a3ed7a`, recompile 0 errors.
- Run D (2026-12-07, after `cde9937a8`, scenes clean, standard runs): `-Category EnemyAi` 1070/1070 (28 s; +6 fact tests); `-TestName DependencyDirectionTests` 4/4; `-Category Composition` 50/50 (89 s). No fixes, no `DependencyExceptions.txt` change, no Editor restart. Not run: `SuperWeaponTests` (`Abilities`), `PlayerSaveTests` (`GameFlow`) — they construct `EnemySuperWeaponController` with an `EnemyFactionModel` (compiles; parameter type only).
- Run E (2026-12-07, step 7, scenes clean, standard runs): characterization fixture on pre-split code (`cde9937a8` + tests) `-TestName EnemyProductionStrategyTests` 63/63. After `616443ce6`: `-Category EnemyAi` 1087/1087 (29 s; +17 new); `-TestName DependencyDirectionTests` 4/4; `-Category Composition` 50/50 (84 s). Recompile 0 errors after every commit. No fixes, no `DependencyExceptions.txt` change, no Editor restart. Telemetry row order not covered by a test (EditMode writes no rows); checked by source diff only. In-game skirmish check pending.

- Run F (2026-12-07, step 8 context builder, scenes clean, standard runs, after `fe30b0434`): `-Category EnemyAi` 1087/1087 (17 s); `-TestName DependencyDirectionTests` 4/4; `-Category Composition` 50/50 (79 s). Recompile 0 errors after every commit (8a–8e). No fixes, no `DependencyExceptions.txt` change, no Editor restart. Telemetry text (`AssaultGate`) and snapshot/context arguments checked by source diff only (copied verbatim; `reserveShips` reads the same count). In-game skirmish check pending.

- Run G (2026-12-07, step 8 telemetry, scenes clean, standard runs): recompile 0 errors after every commit (8f–8o). `-Category EnemyAi` 1086/1087 after `cb1dc9819`: `EnemyUnitCommanderTests.StrikeCycle_LostStriker_AsksForAReinforcementDropAtTheSafePoint` NRE (8g dereferenced the builder in the task-group constructor) → fixed `592be95f1`; `-TestName EnemyUnitCommanderTests` 230/230; `-Category EnemyAi` 1087/1087 (24 s); `-TestName DependencyDirectionTests` 4/4. No `DependencyExceptions.txt` change, no Editor restart. Rows checked by source diff + string-list scan only (EditMode writes no rows); player (`!UNITY_EDITOR`) compile not run. In-game skirmish check pending.

- Run H (2026-12-07, step 8 remaining large classes part 1, scenes clean, standard runs, after `ac0e1cafe`): recompile 0 errors after every commit (8p–8r). `-Category EnemyAi` 1092/1092 (21 s; +5 new); `-TestName DependencyDirectionTests` 4/4; `-Category Composition` 50/50 (85 s). No fixes, no `DependencyExceptions.txt` change, no Editor restart. Rows checked by string-literal scan + source diff only (EditMode writes no rows); player (`!UNITY_EDITOR`) compile not run. In-game skirmish check pending.

- Run I (2026-12-08, step 8 remaining large classes part 2, scenes clean, standard runs, after `23f22cbcd`): recompile 0 errors after every commit (8s–8u). `-Category EnemyAi` 1095/1095 (28 s; +3 new); `-TestName DependencyDirectionTests` 4/4; `-Category Composition` 50/50 (90 s); `-Category Economy` 153/153; `-TestName SuperWeaponTests` 31/31; `-TestName PlayerSaveTests` 20/20. No fixes, no `DependencyExceptions.txt` change, no Editor restart. Rows checked by string-literal scan only (EditMode writes no rows); player (`!UNITY_EDITOR`) compile not run. In-game skirmish check pending.

## Result
- Commits: `5e597702b` … `23f22cbcd` (runs A–I, 2026-12-07 → 2026-12-08). Every commit compiles; all related tests green after run I.
- Files under `Assets/Scripts/Battle/EnemyAi`: 191 → 279 `.cs`.
- Layer folders: `Economy` (`Deployment`, `FleetPlan`, `Purchases`, `Structures`), `Fleet` (`Patrol`, `Zones`), `Group` (`Capture`, `States`), `Orders` (`StrikeCycle`), `Wings`, `Team`, `Intel`, `Sensing`, `Diagnostics`.

| Class | Before (`5e597702b^`) | After (`23f22cbcd`) |
|---|---|---|
| `EnemyStrategicContextBuilder` | 1735 | 1365 |
| `EnemyShipTaskGroupPlanner` | 1064 | 565 |
| `EnemyTeamRequestPlanner` | 1021 | split into team answers (`Team/`) |
| `EnemyProductionStrategy` | 998 | 709 |
| `EnemyStructurePlacementService` | 989 | 743 |
| `EnemyTargetFinder` | 958 | 460 |
| `EnemyStrikeOrders` | 903 | 411 |
| `EnemyUnitCommander` | 793 | 522 |
| `EnemyCapturePlanner` | 750 | 693 |
| `EnemyDeploymentService` | 748 | 702 |
| `EnemyWingGroupPlanner` | 732 | 589 |
| `EnemyRouteSafety` | 730 | 465 |

- Top 5 now: context builder 1365, placement service 743, production strategy 709, deployment service 702, capture planner 693.
- New group behaviour → one `EnemyGroupState` class in `Group/States` (score, gates, exit, orders, facts) + its entry in the state lists (`EnemyGroupStateMachine`, `EnemyGroupStateList`).
- New team answer → one `EnemyTeamAnswer` class in `Team/` (selection, deferral, decision, execution, telemetry label, facts) + its entry in `EnemyStrategicContextBuilder.TeamAnswersFor` (first non-null wins).
- New purchase → one `IEnemyPurchaseStep` in `Economy/Purchases` + its place in the ordered steps of `EnemyProductionStrategy`.
- Not reached:
  - Context builder 1365 lines against a ~700 guide (stages stay in order; collaborators later).
  - `EnemyProductionStrategy` main method ~415 lines.
  - `EnemyWingRecorder` 243 lines (> 200).
  - Step 5 changed by decision: team answers are a layer above the state machine, not machine states.
  - Ticket codes in comments kept (user skipped removal).
  - Run I: placement service 743 (> ~500); `FindLocalThreat` ~100 and `FindRaidTarget` ~95 lines (single ordered scan); moved members reached through one-line forwards on the old class (callers and reflection tests unchanged).
- Reusable guidance: added to [[Rules/CODE_RULES]] → `Composition and Unity entry points` (VContainer most-parameter constructor) and `Design` (state / team answer owns its feature).

## Rollout (user 2026-12-07: complete the whole plan with Opus subagents)
- One subagent at a time; every step edits the same files and shares one Editor and one git index.
- Each subagent starts fresh from this note; the main session checks its commits before the next one starts.

| Run | Steps | Starts when |
|---|---|---|
| A | 1–3 | running |
| B | 4 (4a–4e) | A verified, `EnemyAi` run read |
| C | 5 | B verified |
| D | 6, then 7 | C verified. Step 7: subagent writes the purchase-step list here first; main session checks it keeps behaviour, then it edits |
| E | 8 | D verified |

- Tests (user 2026-12-07, for this plan): run `EnemyAi` + `DependencyDirectionTests` at the end of every run (A–E); add `Composition` after runs B and D (registrations change). Fix failures the run caused; list pre-existing ones. No runs between steps inside a run.
- Roles (user 2026-12-07): Opus subagents make every change; the main session only reads, validates and starts the next run.

## Progress
- 2026-12-07: plan approved; steps 1–3 started (Opus subagent).
- 2026-12-07: `Intel` folder added to step 1; test run after step 3 authorized by the user.
- 2026-12-07: run A done — steps 1 (`5e597702b`, `8f95b83a7`), 2 (`70255d13a`), 3 (`1f646df6b`, `d551dc720`); EnemyAi 1048/1048, DependencyDirectionTests 4/4.
- 2026-12-07: run B done — step 4a `a0310b27c`, 4b `97bc9dcc6`, 4c `15e258a63`, 4d `fcf75196c`, 4e `86667cd07`; EnemyAi 1056/1056, DependencyDirectionTests 4/4, Composition 50/50. `EnemyGroupStateMachine` is 272 lines (> 200): candidate split (scoring loop vs. switch rules) for step 8.
- 2026-12-07: run C done — step 5 tests `c08018ae9`, restructure `e7c06aea0`, test fix `c40a3ed7a`; EnemyAi 1064/1064 (after fix), DependencyDirectionTests 4/4. `EnemyShipTaskGroup` 443 lines (> 200): telemetry rows leave it in step 8.
- 2026-12-07: run D done — part 0 parity 6/6 on pre-restructure code; step 6a `30c037d35`, 6b `cde9937a8`; EnemyAi 1070/1070, DependencyDirectionTests 4/4, Composition 50/50. Step 7 proposal written (recommendation: split less); awaiting main-session decision before any step 7 edit.
- 2026-12-07: run E (step 7, "split less") done — tests `d95db9ac2`, recorder `764c4694d`, buys `93d89456d`, stages `616443ce6`; EnemyAi 1087/1087, DependencyDirectionTests 4/4, Composition 50/50. Strategy 997 → 716 lines. Next: step 8.
- 2026-12-07: run F (step 8, context builder only) done — `4cd9aee93`, `54709c91c`, `0af9746cf`, `ba240456d`, `fe30b0434`; builder 1792 → 1363 lines, `Build` 500 → 54; EnemyAi 1087/1087, DependencyDirectionTests 4/4, Composition 50/50. Step 8 telemetry and remaining large classes still open.
- 2026-12-07: run G (step 8 telemetry) done — `76bfe3904`, `1b0913455`, `94707cccc`, `788f8e08f`, `6e79c93e9`, `48ede8ecb`, `7fa495565`, `a603cbfc4`, `cb1dc9819`, fix `592be95f1`; EnemyAi 1087/1087, DependencyDirectionTests 4/4. Remaining large classes open (`EnemyWingRecorder` 243 lines is a new candidate).
- 2026-12-07: run H (step 8, remaining large classes part 1) done — planner `7372e1c98` (948 → 565), commander `74de3dab4` (794 → 522), strike orders `ac0e1cafe` (904 → 411); EnemyAi 1092/1092, DependencyDirectionTests 4/4, Composition 50/50. Next: `EnemyTargetFinder`, `EnemyRouteSafety`, `EnemyStructurePlacementService`.
- 2026-12-08: run I (step 8, remaining large classes part 2) done — finder `0cffd3eba` (957 → 460), route safety `3045c87cf` (730 → 465), placement `23f22cbcd` (989 → 743); EnemyAi 1095/1095, DependencyDirectionTests 4/4, Composition 50/50, Economy 153/153, SuperWeaponTests 31/31, PlayerSaveTests 20/20. Plan code-complete → `Review/Refactoring/` pending user acceptance.
