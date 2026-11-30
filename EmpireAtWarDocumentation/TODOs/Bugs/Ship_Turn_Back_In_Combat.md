---
category: Bugs
status: in-progress
created: 2026-11-30
---
# Ship Turn-Back In Combat (180° loops)

## Goal

- A ship with an enemy in weapon reach never shows it the stern and never flies a turn-back leg.
- Covers Attack, Attack-Move, Guard and AI order hand-offs.

## Status and Next Steps (2026-11-30, after the 18:10 battle)

### Done

| Fix | State | Proven in a log |
|---|---|---|
| Telemetry: `heading`, `plan`, `turn`, `attackMove`, `kept` rows | committed `a18cdc906` | yes |
| Attack-move pull-back never behind the ship (R1) | committed `a18cdc906` | yes: 14:32 |
| Facing target in range first + sticky (R7) | committed `a18cdc906` | yes: switches 1,310 → 633 |
| Brake, pivot, go; no start arc > 180° (R8, R9) | committed `a18cdc906` | yes: arcs > 180° = 0 |
| AI keeps a fighting ship's order | committed `a18cdc906` | partly |
| Planner never substitutes a spot farther than the ship (R10) | committed `b9851ef4a` | yes: 55 → 15 → 1 |
| Spacing hop limit 100° → 90° | committed `b9851ef4a` | yes: 45 → 6 |
| AI order dwell 8 s (S1, R11) | committed `8ad5155b3` | yes, short battle: switches 77 → 26 per min |
| Substitute spot not behind the bow (S3) | committed `8ad5155b3` | yes: 15 → 1 |
| Dwell reads the ship's own order age (N3) | committed (see N3) | no battle yet |

- Backward pivots with enemies on radar: 497 (14:32) → 417 → 327 → 7.2 per min in 18:10 (19.2 per min in 17:32).
- Player ships in 18:10: 2 backward pivots, both after own attack-move orders.
- Not proven: late-battle behaviour (18:10 lasted 5.6 min, 108 ships).

### Next

1. [x] **N1 Commit** S1 + S3: `8ad5155b3`.
2. **N2 Full battle** ≥ 20 min, Editor or Development build → rerun `an8.py` checks against the targets table in `Proposed Solution`. Also check: `kept=dwell` rows after a `self` order; residual `strikeOverflow` → `Attack retarget=new` < 5.
3. **N3 Dwell gaps** (74 of the 146 remaining switches), one rule, 2026-11-30:
   - [x] `ShipOrderRunner._orderAge` (reset in `Issue`, `+= deltaTime` in `Tick`) → `IShipEngagementFacade.CurrentOrderAge` (on the ship-only facade, not `IUnitOrderObserverFacade`: 6 test fakes avoided).
   - [x] `AiOrderDeduplicator.Dwells` compares the new order with the ship's running order (`CurrentOrder`, `AttackTarget`). Dwell holds when this filter sent it < 8 s ago, or the ship's order is < 8 s old from any issuer (not `None`, not `UseAbility`). Exceptions unchanged: same order, attack target lost/cloaked, attack on an enemy in held reach, retreat.
   - [x] Ship's own order ↔ AI order (46): covered by the order age.
   - [x] `strikeOverflow` → `Attack retarget=new` (28): not traced; both suspects (`RetainOnly` dropped `_dwell`, second filter instance) are covered because the age lives on the ship. Verify in N2.
   - Tests: `ShipsOwnRecentOrder_HoldsAnotherOrderUntilItIsOld`, `ShipsOwnRecentOrder_ThatEndedOrLostItsTarget_HoldsNothing`. Run: `AiOrderDeduplicatorTests` 20/20, `EnemyAi` 912/912, `Ships` 645/645.
   - Edge: a player order on an AI-owned ship never happens; a ship's own hand-off (`complete` → `AttackMove`) now holds AI orders 8 s.
4. **N4 S2 sticky strike / overflow roles**: only if N3 leaves strike/overflow switches. Wait for the other session's `EnemyTaskForceExecutor` edits.
5. **N5 Flip metric**: `facingDot` flips on stopped ships are a reference-contact change (11 of 13 player flips). Count turn-aways from `heading` + `turn` rows instead.
6. **N6 Leftovers to watch**, no change planned: attack `leg:approach` to a target behind the ship (12 in 5.6 min), guard follow (7), stall retry bearing growing without limit.

### Log Check 2026-11-30 18:44 battle (commits `8ad5155b3`, `b2aebdcf8`)

- File: `Loading_20261130_184442_ai_orders.csv` (9.7 min, 169 ships). Still shorter than the 20 min asked in N2.

| Metric | 17:32 | 18:10 | 18:44 | Target |
|---|---|---|---|---|
| AI order-type switches within 5 s, per min | 77.1 | 26.3 | 9.8 (95) | < 100 total: met |
| Attack target A → B → A within 15 s | 59 | 6 | 4 | 0: not met |
| Pivots > 90° with enemies on radar, per min | 19.2 | 7.2 | 11.0 (107) | – |
| – after an AI `AttackMove` order | 190 | 10 | 51 | < 60: met |
| – player ships | 3 | 2 | 0 | – |
| Planner swap ahead → behind | 15 | 1 | 0 | 0: met |
| Max orders on one ship | 90 | 27 | 48 | < 20: not met |
| `leg:stallRetry` | 21 | 4 | 6 | – |

- Remaining `strikeOverflow` → `Attack retarget=new` switches (46): pass through the "target in held reach" exception after 1–5 s of `kept=dwell`; the plans go forward (`goalAngle` -3, 54). Not turn-backs.
- AI-order pivots > 90° (91): 81 with no enemy in gun range (redeployment: `strikeOverflow` 24, `capture` 14, Retreat 12, Guard 11). With an enemy in gun range: 10 (Guard 5, Retreat 4, `hold` 1).
- High order counts per ship are kill → next target chains (ship's own `AttackMove`, then AI `Attack`), 3–5 s apart.
- New cost: the AI re-sends a refused order every ~0.5 s → 3,566 `kept` rows in 9.7 min (368 per min). Log volume only; log once per dwell if it matters.
- N3 done (`b2aebdcf8`: dwell also reads `IShipEngagementFacade.CurrentOrderAge`). N4 (S2) not needed on this evidence. N5 (flip metric) open.

### Log Check 2026-11-30 18:56 battle (full length, user played Rebels)

- File: `Loading_20261130_185636_ai_orders.csv` (34.5 min, 444 ships; Player0 77 Rebel ships, 214 own attack-move + 121 attack orders). N2 done.

| Metric | 17:32 | 18:56 |
|---|---|---|
| AI order-type switches within 5 s, per min | 77.1 | 5.1 (175) |
| Attack target A → B → A within 15 s | 59 | 5 |
| Pivots > 90° with enemies on radar, per min | 19.2 | 17.0 (587) |
| – after an AI `AttackMove` order, per min | 11.2 | 8.7 (299) |
| – AI `Guard` order + guard follow | 47 | 122 |
| Planner swap ahead → behind | 15 | 8 (P0 0) |
| Orders per ship-minute | 1.04 | 0.45 |
| `kept` rows | 2,260 | 14,751 |

- Player ships: 16 pivots > 90° with enemies on radar: 10 after own attack-move orders (expected), 5 after `move:pullBack`.

### R12 Bow hunts between out-of-reach facing targets (confirmed, player ships)

- Player facing switches: 1,153 (`inReach` 424, `outOfReach` 729); 349 out-of-reach switches come < 3 s after the previous one. MC75 `…565`: 115 switches.
- `turn:reverse` in look mode on player ships: 503 (329 below 45°) → visible bow wobble. Turns ≥ 90° with enemies on radar: 58 (18 after a facing switch, 17 untriggered in `AttackMoveState`, 12 in `IdleState`).
- Cause: F1 stickiness holds only a target in held reach. With nothing in reach `AttackMoveEngagement.SelectTarget` re-picks every `SEARCH_INTERVAL` 0.25 s by fewest attackers / nearest.
- Proposed: keep an out-of-reach facing target while it is alive and still reported by the group; replace it only when an enemy comes into reach or it is lost.
- [x] Fix (2026-11-30): `AttackMoveEngagement.KeepsFacing(current, isInHeldReach, hasEnemyInHeldReach)` keeps a reported live target while it is in held reach or no non-strikecraft enemy is (`AttackMoveState.HasEnemyInHeldReach`). Test `KeepsFacing_WhileTheTargetIsReportedAliveAndInHeldReachOrNoEnemyIs` (replaces `KeepsFacing_OnlyWhile…`: contract changed).
- Edge: a strikecraft coming into reach does not replace a far facing target.
- Verify in log: player out-of-reach `facing:` switches < 3 s apart → ~0 (was 349); `turn:reverse` in look mode (was 503).

### R13 Cleared pull-back sends a stopped ship to its slot (confirmed, P1 leftover)

- Dauntless `…411` t=891.7: stopped nose-on (`facingDot` 0.95); pull-back cleared → `move:pullBack` goal = slot, 785 away at -119° → pivot, fly off; 2.8 s later pulled back again → second pivot.
- All ships: 142 moves on a cleared pull-back (9 > 90° off the bow), 267 on a pull-back (11 > 90°). Player: 40 + 38 (2 + 3 > 90°).
- Proposed: a ship that already stopped (`_hasArrived`) with a group contact reported does not re-plan when the pull-back changes; only flying ships follow it.
- [x] Fix (2026-11-30): `AttackMoveState.FollowPullBack` returns at once when `_hasArrived && _facingTarget != null && !IsMoving` (a facing target exists whenever the group reports a live enemy). Test `AttackMove_StoppedShipFacingAnEnemyIgnoresAClearedPullBack`.
- Edge: the stale `_goal` stays; stopped-short ships never ran `FollowPullBack` and still close in via `move:closeIn`.
- Verify in log: `move:pullBack` rows with `arrived=1` before them → 0.

### Progress 2026-11-30 (R12, R13)

- Implemented and committed `c69f192de` (R12, R13).
- Tests run: `AttackMoveEngagementTests` 19/19, `ShipPursuitTests` 103/103. Full `Combat` / `Navigation` categories not run.
- Next: battle log (R12/R13 checks above) → N5 flip metric → close-out.

### Accepted, no fix

- Stern-on arrival at an attack-move slot (stop rule kept by the user).
- `hold` → `Retreat` switches inside the dwell.

### Close-out

- Review state when: N2 meets the targets, related tests pass, no known bug left.
- User gate then: attack-move a mixed group into a fight, re-issue it, nobody loops or flies back.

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

## Log Check 2026-11-30 16:22 battle (after commit `a18cdc906`)

- File: `Loading_20261130_162229_ai_orders.csv` (25.5 min, 349 ships). User verdict: worse, ships rotate and move back.
- Backward goals barely fell: in-place pivots > 90° with enemies on radar 417 (14:32 battle: 497 backward plans). F2 turned every one into a visible stop + rotate + fly back.
- Worked: start arcs > 180° gone (max 180); facing switches 633 (was 1,310); `kept` 2,819 AI orders.

### R10 Planner swaps a goal ahead for one behind (confirmed, new)

- `ShipNavigationService.TryPlanNearCandidates` (`ShipNavigationService.cs:356`) + `GetDestinationCandidate` (`:616`): occupied goal → ring slots at `2 × NavigationRadius` and `4 ×` around the request, first slot on the ship's side.
- Hop shorter than the ring spacing → the "ship's side" slot lies behind the ship.
- Tector `…1025` t=525: holds nose-on at 626; `leg:approach dest=(2047,1797)` (129 ahead) → `plan dest=(1857,1723)` (76 behind), `pivot=174` → flies back to 701, stern-on → `leg:approach` again → `stallRetry` → `pivot=179`. Same at ISDI `…1075`, Tector `…1083`.
- Count (goal ahead → plan behind, shift > 30): 55; `leg:approach` 24, attack-move `enter` 16, `move:pullBack` 9, `closeIn` 3, `stallRetry` 2. Player0: 8.
- Only settles check the moved goal (`SETTLE_GOAL_TOLERANCE_FACTOR` in `ShipMoveComponent.Plan`); other moves accept any ring slot.

### Fixes after this log (2026-11-30, uncommitted)

- [x] R10: `ShipNavigationService.TryPlanNearCandidates` skips a substitute spot (ring slot or fallback centre) that is not closer to the requested point than the ship → plan stationary, ship stays. Test `Plan_ReservedDestinationCloserThanTheRingSpacing_StaysInsteadOfFlyingBack`.
- [x] Settle: `ShipSpacingJob.MAX_SETTLE_TURN_DEGREES` 100 → 90; a hop behind the beam is refused, the pair stays overlapped.
- Tests run: `Navigation` 441/441, `Combat` 384/384. No battle run.
- Edge: a stationary plan in `AttackTargetState` → `RetryStalledMove` every 0.5 s with a bearing rotated ±20°, ±40°, … (unbounded). Watch `leg:stallRetry` in the next log.
- Verify in next log: goal ahead → plan behind = 0 (was 55); settle plans > 90° off the bow = 0 (was 45).

### Log Check 2026-11-30 17:32 battle (planner + settle fixes, uncommitted)

- File: `Loading_20261130_173247_ai_orders.csv` (17.0 min, 261 ships).

| Check | 16:22 | 17:32 |
|---|---|---|
| Planner swap, goal ahead → plan behind | 55 (P0 8) | 15 (P0 0) |
| Settle plans > 90° off the bow | 45 | 6 |
| Pivots > 90° with enemies on radar | 417 (P0 27) | 327 (P0 3) |
| – after a settle | 42 | 1 |
| – attack `leg:approach` | 88 | 48 |
| – AI `AttackMove` order | 146 | 190 |
| – AI `Guard` order | 52 | 44 |
| Nose → stern flips per minute | 23.3 (P0 54 total) | 29.1 (P0 22 total) |
| Start arcs > 180° | 0 | 0 |
| `leg:stallRetry` | 16 | 21 |

- Remaining 15 swaps: substitute is closer to the request than the ship but still behind the beam.

### R11 AI flips one ship between Attack and AttackMove (confirmed, main remaining cause)

- AI order-type switches within 5 s: 1,312 on 184 of 251 ships; 850 with enemies on radar.
- `AttackMove path=strikeOverflow` ↔ `Attack retarget=new`: 377. Code: `EnemyTaskForceExecutor.IssueStrikeAttack` → `SplitStrikeOverflow` + `IssueOverflowAttackMove` (`EnemyTaskForceExecutor.cs:1163`): a ship moves between the strike list and the overflow list from one pass to the next.
- `path=hold` (`HoldAtPoint`, `:858`) ↔ `Guard` / `Retreat` / `Attack`: ~180.
- Attack target ping-pong A → B → A within 15 s: 59 on 20 ships (16:22 battle: 14), 43 of them `retarget=new` twice.
- Gladiator `…1140` (Player2): 67 orders; t=602–640 `Attack 258` (200 ahead) ↔ `Attack 670` (944 behind) every 2–8 s → pivot -145°, back, again.
- `AiOrderDeduplicator` keep rule misses these: the ship's nearest enemy is not yet in held reach, or the new target counts as "toward the fight".
- `EnemyTaskForceExecutor.cs` has uncommitted edits from another session (Enemy AI battle review).

### Log Check 2026-11-30 18:10 battle (S1 dwell + S3, uncommitted; S4 committed `b9851ef4a`)

- File: `Loading_20261130_181006_ai_orders.csv`. Short: 5.6 min, 108 ships → compare per minute only; late-battle behaviour not covered.

| Metric | 17:32 | 18:10 |
|---|---|---|
| AI order-type switches within 5 s, per min | 77.1 | 26.3 (146 total) |
| Attack target A → B → A within 15 s, per min | 3.5 | 1.1 (6 total) |
| Pivots > 90° with enemies on radar, per min | 19.2 | 7.2 (40 total; P0 2, both own attack-move orders) |
| – after an AI `AttackMove` order | 190 | 10 |
| Planner swap ahead → behind | 15 | 1 |
| Nose → stern flips per min | 29.1 | 14.2 |
| `kept` rows | 2,260 | 1,177 (`kept=dwell` 1,047) |
| Orders per ship-minute | 1.04 | 1.73 |
| Max orders on one ship | 90 | 27 |

- Residual switches (146): one side issued by the ship itself (`self`: replacement attack, attack-move to the fight) → 46; `hold` → `Retreat` 16 (allowed); `strikeOverflow` → `Attack retarget=new`, both by the executor, 28 → dwell memory lost (`RetainOnly` drops ships that left the group) or a second filter instance; not traced.
- P0 flips 13: 11 on stopped ships with no `turn`/`plan` row → `facingDot` reference contact changed, hull did not turn (metric artifact).
- Open: confirm on a full-length battle; orders per ship-minute did not fall.

### Why the strike/overflow split flips (code reading, not measured)

- `GetStrikeLimit` = `min(scaled cap, slots held by these ships + team free slots)` → changes every pass as any team ship claims or releases a slot.
- Demoted ship → `IssueAttackMove` → `AttackTargetState.Exit` → `IFocusFireClaim.Release` → a slot frees → next pass the limit grows → same ship promoted → `Attack retarget=new` (`_strikeTargets.Remove` made `previous` null).
- `StrikeRank` keeps slot holders (rank 1) but not ships that already attack the target without a slot.
- `AiOrderDeduplicator.IsRepeat` compares only against the same order type → an alternating pair always passes.

## Proposed Solution (R11, 2026-11-30; S1, S3, S4 implemented)

### Progress 2026-11-30 (S1, S3, S4)

- S4: committed `b9851ef4a` (planner substitute + settle 90°).
- S1 + S3: implemented, uncommitted. Tests: `EnemyAi` 912/912, `Navigation` 442/442, `Ships` 636/636. No battle run.
- Telemetry: `kept` rows now `kept=engaged refused=<order>` or `kept=dwell refused=<order>` (`IShipEngagementFacade.NoteOrderKept(refused, reason)`).
- Next: battle → log → targets table below; S2 only if switches cluster at 8 s.

### S1 Order dwell in `AiOrderDeduplicator` (primary; file is clean)

- [x] A ship that got an AI order keeps it for `ORDER_DWELL_SECONDS` 8 s: another order type, or another attack target, is skipped and logged as `kept=dwell`.
- [x] Passes inside the dwell: `Retreat`; the ship no longer runs that order (`CurrentOrder` ≠ the sent type, or `AttackTarget` ≠ the sent target); the attack target is destroyed or cloaked; an attack on an enemy already in held reach.
- [x] One rule covers every pair: `strikeOverflow` ↔ `Attack` (377), `hold` ↔ `Guard`/`Retreat`/`Attack` (~180), target A → B → A (59).
- Implemented: `_dwell` per ship (type, target, time), set by every passed order incl. `Retreat` and `Stop`; same type passes (point changes stay with `IsRepeat`). Retreat starts a dwell → hold/guard after a retreat waits until the retreat ends.
- Clock: `AiOrderDeduplicator(orders, Func<float> clock)`; the one-arg constructor uses `Time.time` (executor unchanged).
- Tests: `RunningOrder_AnotherOrderTypeWaitsOutTheDwell`, `RunningAttack_AnotherTargetWaitsOutTheDwell`, `Dwell_EndsAtOnceWhenTheOrderEndsOrTheTargetIsLost`, `Dwell_RetreatAndAnAttackOnAnEnemyInReachPassAtOnce`, `Retreat_HoldsOtherOrdersUntilItEnds`; `AnotherOrder_ResetsTheMemory` steps the clock past the dwell (contract changed).
- Edge: hit-and-run strike after `strikePullBack` waits until the retreat order ends (or 8 s).
- Why here: single AI issue path, no executor edits, no clash with the other session.
- Cost: an AI ship reacts to a new plan up to 8 s late. Retreat is never delayed.
- Tests: `AiOrderDeduplicatorTests` (`EnemyAi`): alternating pair inside the dwell skipped; passes after it; each exception passes.

### S2 Sticky strike / overflow roles in `EnemyTaskForceExecutor` (root cause; file has another session's edits)

- [ ] `StrikeRank`: a ship already on `Attack` against this target ranks with slot holders → never demoted while it attacks.
- [ ] Overflow ship promoted only when it is not fighting (no enemy in held reach) and the free slot lasted ≥ 2 passes.
- [ ] Ties broken by entity id, not by live distance.
- [ ] Keep `_strikeTargets[ship]` across a demotion → re-promotion logs `slot`, not `new`.
- Do after S1 and after the other session's executor work is committed.

### S3 Substitute spot never behind the beam (15 left)

- [x] `ShipNavigationService.TryPlanNearCandidates`: skip a substitute behind the bow when the requested point is ahead of it (`IsSwappedBehindTheBow`). Test `IsSwappedBehindTheBow_OnlyWhenThePointIsAheadAndTheSubstituteBehind`.
- Changed from the proposal: "> 90° off the bearing ship → requested point" is a no-op. A spot closer to the point than the ship always lies within 90° of that bearing (R10 check already implies it). The 15 swaps are measured against the bow, so the rule uses the hull's forward.

### S4 Housekeeping

- [x] Commit the planner + settle fixes (`ShipNavigationService.cs`, `ShipSpacingJob.cs`, test): `b9851ef4a`.

### Targets for the next log

| Metric | 17:32 | Target |
|---|---|---|
| AI order-type switches within 5 s | 1,312 | < 100 |
| Attack target A → B → A within 15 s | 59 | 0 |
| Pivots > 90° after an AI `AttackMove` order, enemies on radar | 190 | < 60 |
| Planner swap ahead → behind | 15 | 0 |
| Orders per ship (max) | 67 | < 20 |

### Order

1. S4 commit.
2. S1 + S3 → `EnemyAi`, `Navigation`.
3. Battle → log.
4. S2 only if S1 leaves switches at the dwell boundary (every 8 s).

### Other sources of pivots > 90° with enemies on radar (417)

| Count | Source | Code |
|---|---|---|
| 146 | AI `AttackMove` order | `EnemyTaskForceExecutor` paths; `AiOrderDeduplicator` keeps only ships with an enemy in held reach |
| 88 | attack `leg:approach` (24 of them R10) | `AttackTargetState.UpdateMoveState` → `MoveToPursuitDestination` |
| 52 + 21 | AI `Guard` order, guard follow | `GuardState.Follow`, `ShipEngagement.Pursue` |
| 42 | spacing settle; 45 of 164 planned settles > 90° off the bow; 94 flips (was 36) | `ShipSpacingJob.MAX_SETTLE_TURN_DEGREES` 100; pivot route = hop, so the loop guard no longer refuses |
| 15 + 11 | pull-back, close-in | `AttackMoveState.FollowPullBack`, `Tick` |
| 6 | `stallRetry` | `AttackTargetState.RetryStalledMove` |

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
