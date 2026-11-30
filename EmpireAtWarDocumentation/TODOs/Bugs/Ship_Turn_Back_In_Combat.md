---
category: Bugs
status: in-progress
created: 2026-11-30
---
# Ship Turn-Back In Combat (180° loops)

## Goal

- A ship with an enemy in weapon reach never shows it the stern and never flies a turn-back leg.
- Covers Attack, Attack-Move, Guard and AI order hand-offs.
- Status: investigation + plan only (2026-11-30). No code changed, no tests run.

## Evidence

- Log: `%USERPROFILE%/AppData/LocalLow/GolinSkyCompany/EmpireAtWar/BattleTelemetry/Loading_20261130_132957_ai_orders.csv` (30 min, 390 ships, 29,705 rows).
- Nose → stern flips (`facingDot` > 0.5 → < -0.5 within 20 s, contacts > 0): 619 on 236 ships.

| Flips | Preceding event |
|---|---|
| 138 | AI re-issued `AttackMove` over `AttackMove` |
| ~190 | AI switched order type (`AttackMove` ↔ `Attack` ↔ `Guard` ↔ `Retreat`) |
| 113 | none; `AttackMoveState`, moving (internal goal change or flying to slot) |
| 71 | none; `AttackMoveState`, stopped (facing target change) |
| 54 | planned spacing settle |
| 17 | none; `AttackTargetState` |
| 5 | `attackLeg` |

- Limits: `facingDot` reference = attack target ?? tracked contact ?? nearest contact; samples every 5 s; no heading column.

## Root Causes

### R1 Slot pull-back moves the goal behind the ship (confirmed)

- `AttackMoveEngagement.TryGetPullBack` returns another member's full shortfall vector (`slot − stop position`); `AttackMoveState.FollowPullBack` → `MoveToPosition(_goal)` whenever the goal moved > `NavigationRadius`.
- The vector ignores this ship's position and heading. Largest shortfall wins → goal jumps when members stop or call `ClearPullBack`.
- CD273 `…276` t=590: goal `(2386,-204)` → `(-1416,2598)` (~3,800 back) → `(2431,-242)` 5 s later.
- Imperial Venator `…328` (player) t=902: goal 763 back → brake + turn-back, 300 past the new goal.
- Acclamator `…251` (player) t=907: 200 sideways hop → `facingDot` -0.99 → stop → 0.999.
- Internal goal changes while moving in `AttackMoveState`: 82 of 213 sampled turned ≥ 90°.

### R2 Attack-move flies to the slot past enemies already in gun range (confirmed)

- `HasEnemyInRange` stops only at `HasEnoughRange` (0.8 × range) and every bow-on main reaching.
- Enemy abeam or behind the route, inside weapon range → ship flies on → arrives stern-on → turns 145–180° in place.
- Victory I `…255` t=882–892: `facingDot` -0.66 → -0.81 moving, 1.0 after stop; contact at 634–807, `weaponRange` 715.

### R3 "Close in to the slot" has no direction check (code, not measured alone)

- `AttackMoveState.Tick`: `_isStoppedShort && !ShouldHold()` → `MoveToPosition(_goal)`; retry every `MOVE_RETRY_INTERVAL` 2 s.
- `Enter` lets a ship stand past its slot → the slot is behind it → turn-back once its enemies leave held reach.

### R4 AI re-issues orders to fighting ships (confirmed)

- 6,563 orders in 30 min; `AttackMove` → `AttackMove` 2,614 (destination moved > 300 in 2,010); `AttackMove` ↔ `Attack` 1,220.
- Largest paths: `strikeOverflow` 833, `defensePoint` 770, `hold` 590, `marker` 550, `capture` 464.
- Each `ShipOrderRunner.Issue` → `CancelCombatHold` + state `Exit`/`Enter` + new plan. Re-issue with contacts, turn ≥ 90°: 80 of 689 sampled.
- This is the "attack-move, then attack, then back" switching seen in game.
- `ShipOrderRunner.CompleteOrder` adds its own hand-offs: target destroyed → `AttackMove` (187), held replacement out of reach → `AttackMove` (2), `fightWatch` (3).

### R5 Any short combat hop flies a loop

- Loop guard `ARRIVAL_CORRECTION_MAX_ROUTE_FACTOR` (route > 2 × hop → stay) covers only settles and arrival corrections in `ShipMoveComponent.Plan`.
- Other moves to a point behind or beside the hull → turn in place (`_isTurningToRoute`) → arc → turn back. R1 and R3 feed it.

### R6 Spacing settle still turns hulls away

- 1,750 settles: 1,557 refused, 193 planned; 54 flips follow a planned settle.
- `MAX_SETTLE_TURN_DEGREES` 100 allows a hop that puts the target abeam or aft.

### R7 Stopped attack-move ship swings between facing targets (likely, no switch telemetry)

- `AttackMoveEngagement.SelectTarget` re-picks every `SEARCH_INTERVAL` 0.25 s with no stickiness (fewest attackers, nearest).
- Preferred beats in-reach → `LookInDirection` to a far preferred enemy while an in-reach enemy is behind.

### R8 Turn side is picked by route length only (code, 2026-11-30; no telemetry)

- Start arc: `ShipTangentRouteBuilder.Build` tries both sides (`TryStartCircle`, sign -1 = left first) and keeps the shorter `arc + tangent leg`.
- Goal dead astern → both lengths equal → float noise or the left-first tie decides. Ships side by side with the goal a few degrees left/right of astern turn opposite ways.
- No memory: every re-plan (`REPATH_INTERVAL` 0.5 s, re-issued order, pull-back) picks again → side can flip mid-turn, with `BrakeForReplan` in between.
- Ignored inputs: current yaw rate, the side already being turned, enemy / hold target side, neighbours' side.
- `LimitRadius` shrinks the circle on the side with an obstacle → shorter arc → the cramped side wins.
- Goal closer than the turning circle → that side's circle shrinks to pass through the goal → tight arc; other side sweeps ~300°.
- Turn radius = `NavigationSpeed / RotationSpeed` at full speed, also from standstill → a stopped ship flies a wide arc instead of pivoting.
- Pivot happens only when both arcs fail (`CheckStart` → radius 0), on the escape leg, or on the polyline fallback → same order sometimes arcs, sometimes pivots.
- In-place turn: `ShipRotationKinematics.StepYaw` takes `Vector3.SignedAngle` every frame. Near 180° the sign is noise; a target or re-solved facing crossing astern reverses the turn mid-way.
- `ShipMoveComponent.LookAtTarget` swaps `_solvedFacing` ↔ raw bearing when their dot crosses 0 and re-solves every ~1 s or 2° → the look direction can jump across astern.
- Arc side and the final in-place turn use separate rules → arc left, then pivot right.

### Checked, not a cause

- Stationary gun-arc facing: `LookAtTarget` replaces a solved facing with `dot < 0` by the bearing.
- `AttackTargetState` legs: 990 of 990 end closer to the target (`destDist <= dist`).
- Hold/approach flapping remains (105 of 990 legs within 3 s of a hold), all toward the target.

## Earlier Fixes

| Fix | State | Relation |
|---|---|---|
| Tangential settle slide, `MAX_SETTLE_TURN_DEGREES` ([[Done/Bugs/Spacing_Nudge_Turns_Ship_Away]]) | works partly | R6 remains |
| `SETTLE_GOAL_TOLERANCE_FACTOR` 0.25, held main-battery margin, slot reuse 300 ([[TODOs/Bugs/Battle_Facing_AttackMove_And_Xyston_Fixes]]) | works | symptom fixes; R4 bypasses slot reuse when the point moves > 300 |
| `Enter` holds when an enemy is in reach; pull-back rows ([[TODOs/Features/AttackMove_Spread_Fire_And_Formation]]) | pull-back is cause R1 | replace in P1 |
| ±60° attack arc, `TryRefreshAttackSlot` ([[Review/Bugs/Attack_Order_Hold_In_Range]]) | works | Attack legs are clean |
| Bow-on mains must all reach ([[Done/Bugs/Main_Battery_Hold_Distance]]) | works | makes the R2 stop rule late |

## Progress 2026-11-30

- Implemented, uncommitted: P0 telemetry, P1 pull-back clamp, pivot start (P6b decision). Rest waits for the next battle log.
- Tests run: `AttackMoveEngagementTests` 16/16; `Navigation` 436/436; `Combat` 381/381; `Ships` 636/636. No battle run.
- Tests changed: `Plan_DestinationBehind_StartsForward` → `…AtRest_PivotsAndFliesStraight` + `…UnderWay_StartsForward`; `Plan_ObstacleAheadAndDestinationBehind…` now under way (contract changed by the pivot decision).
- Next: user plays a Development/Editor battle → read the new `_ai_orders.csv` → decide P2–P6b.

### New log rows (`_ai_orders.csv`, Editor/Development only)

| Row | Content |
|---|---|
| column `heading` (last) | hull yaw, degrees, 0 = +Z, 90 = +X |
| `plan` | `dest`, `hop`, `route`, `goalAngle` (+ right), `pivot`, `side` (`left`/`right`/`line`), `sweep`, `radius`, `speed`, `preserve`, `settling` |
| `turn` | `turn:start` (≥ 45°) / `turn:reverse`, `remaining`, `yawRate`, `mode` (`route`/`look`) |
| `attackMove` | `enter:hold/move/stay`, `stop:enemyInRange`, `arrived`, `move:retry`, `move:closeIn`, `move:pullBack`, `pullBack:stay`, `facing:<old>-><new> inReach` + `goal`, `goalDist`, `slotDist` |

### Checks for the next log

- `move:pullBack` rows with `goalAngle` > 90 on the following `plan` row → should be 0.
- `plan` rows with `speed` 0 and `|goalAngle|` > 90 → `side=line`, `pivot` ≈ `goalAngle`.
- `turn:reverse` count and what precedes it (R8).
- `move:closeIn` with `|goalAngle|` > 90 (R3); `facing:` switch rate per stopped ship (R7).
- Arrival with `heading` > 90° off the facing target (R2).

## Log Check 2026-11-30 14:32 battle

- File: `Loading_20261130_143237_ai_orders.csv` (27.9 min, 354 ships, 44,328 rows, 5,590 `plan` rows). Scripts: scratchpad `an4.py`, `an5.py` (not kept).
- Flip count 889 (Player0 22) is not comparable with 619: event rows add samples.

| Check | Result |
|---|---|
| Pivot start | works: 699 of 759 at-rest plans with the goal > 90° off the bow are straight; the other 60 have a first leg < 90° |
| Pull-back clamp | works: 159 `pullBack:stay` (old code: turn-backs), 282 `move:pullBack`; 34 of those still plan > 90° off the bow (hull not pointed at its slot) |
| R2 arrival facing | confirmed: `arrived` 50 stern + 99 beam of 351; `stop:enemyInRange` 3 stern of 215 |
| R3 close-in | 148 `move:closeIn`, 20 planned > 90° off the bow |
| R4 AI orders | confirmed: ~600 of 943 goal-behind plans with contacts follow an executor order (Guard 120, `strikeOverflow` 107, `marker` 99, `hold` 64, `defensePoint` 60, Retreat 59, `capture` 53, `defenseRear` 36) |
| R7 facing switches | confirmed: 1,310 switches on 212 ships (max 41 per ship); 123 within 1 s, 200 within 1–3 s; 584 to an enemy out of reach; 139 big look reversals within 1 s of a switch |
| R8 reversals | 1,256 `turn:reverse` vs ~900 `turn:start`; 576 at ≥ 45° remaining, 223 at > 135° |
| Attack legs | 262 of 1,337 `approach` legs start with the goal > 90° off the bow, hull beam or stern to the new target (`held=0`): the new target is behind the ship |

### R9 Long-way-round arcs (new, confirmed symptom; cause not found)

- 430 of 5,590 plans (7.7%) start with an arc sweeping > 180°; 231 arcs turn to the side away from the goal.
- Under way, radius ≥ 50: 103 away-side arcs > 180° (MC75 Guard: goal 131° right, hop 887 → 228° sweep, route 2,071).
- Radius < 5: 38 arcs > 180° (MC75 Attack: goal 16° left, hop 76 → 344° sweep, radius 8): the hull spins almost a full turn.
- 156 of the > 180° arcs have route > 2 × hop.
- Suspects, not verified: short side has `LimitRadius` 0 next to a disk → `TryStartCircle` fails → only the long side is left; `CheckStart` swaps to `AlternateStart`; `preserveCourse` plans from the path tangent.
- Next: log both candidate sides (radius, length, why rejected) in `ShipTangentRouteBuilder`, or replay a captured case in a test.

## Progress 2026-11-30 (F1–F5)

- F1–F5 implemented and committed with P0/P1 telemetry and pivot start. Open: F6 (battle log + user battle).
- Tests: `Combat` 384/384, `Navigation` 440/440, `EnemyAi` 907/907, `Ships` 636/636. No battle run.
- No reusable guidance extracted yet: wait for the F6 log check.

## Fix Plan (decided 2026-11-30)

### Decisions (user)

| Topic | Decision | Effect |
|---|---|---|
| Attack-move stop rule | keep today's rule | R2 stays: stern-on slot arrivals accepted; no P2 |
| Facing target | enemy in gun range first, then preferred class; sticky | changes "preferred class first" for ship facing |
| Moving ship, point behind | brake, pivot, go | no arcs to a point behind the beam, at any speed |
| AI order churn | fix in this plan | one rule at the AI order layer |

### F1 Facing target: in range first, sticky (R7)

- [x] `AttackMoveState`: keep `_facingTarget` while it is alive, still reported by the group and in held reach (`AttackMoveEngagement.KeepsFacing`); search only when it fails.
- [x] Ship facing rank: in reach → preferred → threat → fewest facing → nearest. `AttackMoveEngagement.ShipFacingRank` (in reach 6 + preferred 3 + threat 0–2) passed as `priority` with no preferred filter. Squadron callers of `SelectTarget` keep their order (generic contract unchanged).
- [x] Tests: `SelectTarget_ShipFacingRankPutsReachBeforePreferredBeforeThreat`, `KeepsFacing_OnlyWhileTheTargetIsReportedAliveAndInHeldReach`; `SelectTarget_PreferredEnemyOutranks…` and `SelectTarget_InReachEnemyRanks…` kept (they cover the squadron contract).
- Verify in log: `facing:` switches from a live in-reach target → 0; switches to `inReach=0` only when nothing is in reach.

### F2 Brake, pivot, go (R5, R8, R9 part)

- [x] `ShipRoutePlanner.IsPivotStart(forward, firstLeg)`: at-rest condition and `PIVOT_START_MAX_SPEED` removed; first leg > 90° off the bow → no start arc.
- [x] Moving ship → existing `ShipMoveComponent.Plan` branch (`HasMomentum` + tangent > 1°) → `BrakeForReplan` → re-plan from rest → pivot. No code change needed there.
- [x] Tests: `Plan_DestinationBehindUnderWay_PivotsAndFliesStraight`, `Plan_ObstacleAheadAndDestinationBehindUnderWay_PivotsAwayFromTheObstacle`, `IsPivotStart_OnlyAFirstLegBehindTheBeam`.
- Verify in log: `plan` rows with `|goalAngle|` > 90 and `side` ≠ `line` → only first-leg detours.
- Edge: retreat and group move orders also brake and pivot; slow turners stand still longer (see `Capital_Movement_And_Class_Rework_Fixes`).

### F3 No start arc over 180° (R9)

- [x] `ShipTangentRouteBuilder.TryStartCircle`: a side whose start arc sweeps > `MAX_START_SWEEP` (π) is rejected (`longWay`), as primary and as `AlternateStart`. Both sides rejected → start circle radius 0 → pivot. Map-edge / blocker rejection stays in `ShipTangentRouteJob.CheckStart` (falls back to radius 0 when no alternate).
- [x] `plan` row: `start=left:r=..,len=..,sweep=..[,reason];right:...` (`ShipRoute.StartCandidates`, Editor/Development only); reasons `blocked` (radius ≤ 0.05), `noTangent`, `longWay`; `pivot` when the planner chose a pivot start; `none` for polyline / one-piece routes.
- [x] Tests: `ShorterStartTurnLeavesMap_PivotsInsteadOfTurningTheLongWayRound` (replaces `…StartTurnsTheOtherWayWithoutStopping`: contract changed), `GoalAbeamInsideTheTurningCircle_NoStartArcOverHalfTurn`.
- Verify in log: `sweep` > 180 → 0 (was 430 of 5,590).

### F4 AI keeps the order of a fighting ship (R4)

- [x] Single AI issue path: `AiOrderDeduplicator` (every executor order). `KeepsFight` runs in `Filter` (move, attack-move, attack) and `Pass` for move-type orders (guard → friendly position, waypoints → first waypoint, hunt → no point = kept). Stop and hard-point attack unchanged.
- [x] Rule: ship with an enemy in held reach keeps its order, unless the new order is `Retreat`, an `Attack` on a target already in held reach, or its point (attack target position) lies within 90° of the nearest in-reach enemy (`AiOrderDeduplicator.IsTowardFight`). A kept order is not stored, so the next order is not a repeat.
- [x] Narrow read: new `IShipEngagementFacade` (`WorldPosition`, `TryGetNearestEnemyInHeldReach`, `IsInHeldReach`, `NoteOrderKept`) on `ShipOrderFacade` → `ShipOrderRunner` → `ShipEngagement.TryGetNearestInHeldReach` (non-strikecraft, held reach 1.1×). Squadrons do not implement it → unfiltered.
- [x] Tests: `AiOrderDeduplicatorTests.FightingShip_KeepsItsOrderUnlessTheNewPointLiesTowardTheFight`, `…AttackPassesOnlyOnATargetInReach`, `ShipWithNoEnemyInReach_GetsEveryOrder`, `IsTowardFight_WithinNinetyDegreesOfTheEnemyBearing`. Telemetry: `kept` rows, reason `kept=engaged refused=<order>`.
- Assumption: no time limit on a kept order; only `Retreat` pulls a ship out of a fight. Station-defence paths (`defensePoint`, `defenseRear`) follow the same rule.
- Verify in log: goal-behind plans with contacts that follow an executor order → < 10% of 600.

### F5 In-place turn keeps its side (R8)

- [x] `ShipRotationKinematics.GetRemainingYaw`: a hull already turning (`angularVelocity` ≠ 0) keeps its side while the other side is > `COMMITTED_TURN_DEGREES` 150° away (remaining becomes up to 210°). Used by `StepYaw` (all in-place and look turns) and the `turn` telemetry (`NoteTurn`). Stateless: side = sign of the yaw rate.
- [x] Tests: `StepYaw_TargetCrossingAsternMidTurnDoesNotReverseTheTurn`, `GetRemainingYaw_ReversesOnlyWhenTheOtherSideIsShort`.
- Verify in log: `turn:reverse` with `remaining` > 135 → 0 (was 223).

### F6 After the next battle

- [ ] Rerun the checks; compare `turn:reverse` ≥ 45° (was 576) and long arcs.
- [ ] Spacing settle turn limit `MAX_SETTLE_TURN_DEGREES` (36 flips) only if it still shows.
- [ ] User battle: attack-move a mixed group into a fight; re-issue; nobody loops or turns the long way.

### Order and tests

1. F1 → `Combat`.
2. F2 + F3 → `Navigation`.
3. F5 → `Navigation`.
4. F4 → `EnemyAi`, `Ships`.
5. Battle → F6.

## Earlier Plan (superseded by Fix Plan)

### P0 Telemetry first

- [x] Add hull heading to `ShipOrderTelemetry` rows; measure turn angle directly.
- [x] `AttackMoveState` event rows: goal change (`pullBack`, `closeIn`, `retry`) and facing target change.
- [x] `plan` and `turn` rows (`ShipMoveComponent.NotePlan`, `ShipMovementTweenPlayer.NoteTurn`).
- [ ] One battle; rerun the flip count as the baseline.

### P1 Pull-back never sends a ship backwards (R1)

- [x] Apply only the shortfall component along this ship's own approach line: `AttackMoveEngagement.GetPulledGoal`.
- [x] Goal at or behind the ship → stop and wait in place (`pullBack:stay`); `AttackMoveState.Enter` stops instead of re-planning.
- [ ] A shrinking or cleared pull-back does not re-plan a ship that already holds with an enemy in held reach. Not done: check the log first.
- Verify: EditMode tests on `AttackMoveEngagement` + `AttackMoveState` with built inputs; category `Combat`, `Navigation`.

### P2 Stop and resume by enemy bearing (R2, R3)

- [ ] Stop when a non-strikecraft enemy is inside weapon reach and the slot lies > 90° off its bearing.
- [ ] Resume toward the slot only when the slot is within 90° of the nearest group contact, or the group reports none.
- Decision needed: this stops earlier than the rule "hold only when every bow-on main reaches".

### P3 One movement guard for combat hops (R5)

- [ ] `IShipMovement` combat reposition call that applies the loop guard and refuses a first turn > 90° away from the hold target or nearest reported enemy.
- [ ] `AttackMoveState` close-in, pull-back and retry use it. Player orders keep `MoveToPosition`.
- Avoid: a guard on every `MoveToPosition`; retreat and move orders must still turn around.

### P4 Facing target stickiness (R7)

- [ ] Keep the facing target while it is alive and in held reach.
- [ ] In-reach rank above preferred for facing only.

### P5 AI order churn (R4)

- [ ] Executor keeps the current order of a ship that has an enemy in held reach, unless the new point is within 90° of that enemy or the order is `Retreat`.
- [ ] `AttackMove` ↔ `Attack` switch on a fighting ship keeps its hold (`holdAttackPosition` path).
- Owner: [[TODOs/Bugs/Enemy_AI_Battle_Review_2026-11-30]] ("rotation through hostiles"); do it there or here, not both.

### P6 Settle turn limit (R6)

- [ ] Lower `MAX_SETTLE_TURN_DEGREES` after P0 shows the hop angles of the 54 flips.

### P6b One turn-side rule (R8)

- [ ] Telemetry: start-arc side, sweep and radius per plan; in-place turn side and reversals.
- [ ] Side order for the start arc: side already turning (yaw rate above a threshold) → previous side of this order unless the other is > 20% shorter → side of the enemy / hold target → fixed side.
- [ ] Compare sides by time (arc at its speed limit + leg), not length, so a shrunken circle does not win by default.
- [ ] `StepYaw` callers commit: remaining angle > 150° keeps the committed side until below it.
- [ ] Group orders: goal within ±20° of astern → the whole order turns one side.
- [x] Decision (user, 2026-11-30): stopped ship, goal behind → pivot in place, then fly straight. Why: removes the visible loop. Avoid: the full-speed start arc from standstill.
- Implemented: `ShipRoutePlanner.IsPivotStart` (speed ≤ `PIVOT_START_MAX_SPEED` 0.01, first leg > `PIVOT_START_ANGLE` 90° off the bow) → `ShipTangentRouteBuilder.Build(pivotStart: true)` skips the start arc. A ship under way keeps the arc. Applies to every order, not only combat.
- Verify: EditMode tests on `ShipTangentRouteBuilder` (goal astern ±1° → same side; re-plan mid-turn keeps side) and `ShipRotationKinematics.StepYaw` (target crossing astern does not reverse); category `Navigation`.

### P7 Acceptance

- [ ] Flip count per ship-minute in an AI-vs-AI battle: baseline 619 / 30 min → target < 5% of baseline, none on player ships.
- [ ] User battle: attack-move a mixed group into a fight; re-issue it; nobody turns back.

## Files

- `Assets/Scripts/Entities/Ship/StateMachine/AttackMoveState.cs`
- `Assets/Scripts/Entities/BaseEntity/Orders/AttackMoveEngagement.cs`
- `Assets/Scripts/Components/Ship/Movement/ShipMoveComponent.cs`, `IShipMovement.cs`
- `Assets/Scripts/Entities/Ship/Orders/ShipOrderRunner.cs`
- `Assets/Scripts/Services/Enemy/EnemyTaskForceExecutor.cs`, `ShipOrderTelemetry.cs`
- `Assets/Scripts/Services/ShipNavigation/ShipSpacingJob.cs`

## Edge Cases

- Transit groups (`MovePace.Transit`, uncommitted G6) fly past contacts on purpose → P2 applies only outside transit.
- Anchored ships only turn → unchanged.
- Retreat and plain Move orders may turn 180° → unchanged.
- Ships in other height layers (`SAME_LAYER_HEIGHT` 50) → pull-back still skipped.
