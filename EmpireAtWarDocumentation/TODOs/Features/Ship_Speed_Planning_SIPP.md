---
category: Features
status: in-progress
created: 2026-12-11
---
# Ship Speed Planning Around Moving Ships (SIPP-IP)

## Goal

- Ships never weave or turn in place to avoid each other: each ship keeps its planned route and plans *when* to be where along it, around the planned hulls of ships that plan before it.
- Algorithm: SIPP-IP (Ali & Yakovlev, AAAI 2023, `github.com/PathPlanning/SIPP-IP`, MIT, C++ reference `src/SIPP-IP.cpp`), ported, not invented.
- Supersedes [[TODOs/Features/Ship_Avoidance_NOrca]] (reactive ORCA steering: left-right wiggle, in-place turns, circles wrong for long hulls).

## Decision

- **Chosen:** prioritized planning with path–velocity decomposition. Route (existing planner, turn limits respected) fixed; SIPP-IP searches a speed profile along it against a per-layer space-time reservation table.
- **Why:** the only published, complete method that fits non-holonomic hulls at ~200 ships live: the search is 1-D (distance along route × time), cheap and Burst-friendly; plans are deterministic (host).
- **Avoid:** reactive velocity avoidance (ORCA, RVO, sonar), CL-CBS / db-CBS (seconds per 10–20 agents), circles as hull shapes.
- Research: subagent 2026-12-11 (options and links in the chat; summary in `Ship_Avoidance_NOrca` → Status).

## Reference algorithm (what is ported)

- State = (cell, velocity level, safe arrival interval `[t_lower, t_upper]`, parent). Orientation dimension dropped: the route fixes heading.
- Primitive = change velocity level i → j over n cells; for every cell it passes: `ftt` (first-touch time from start) and `swt` (time the hull center stays in it); `isEndCell` for the last.
- `applyPrimitive`: project the start interval through each passed cell's free intervals (reservation table) → zero or more successor intervals. A primitive ending at v = 0 may wait: its end interval extends to the next blocked interval.
- OPEN ordered by `t_lower + h`, `h` = remaining distance / max speed; CLOSED per (cell, v) trims `t_lower` (reference `checkCLOSED`).
- Goal: window end cell (or route end with v = 0).

## Rules

1. **Reservations:** per height layer (hull spans overlap = same layer, as `ShipAvoidanceCoordinator`). A planned ship reserves its hull rectangle (baked `HullHalfLength` × `HullHalfWidth`, oriented by route tangent) along its planned trajectory over the window.
2. **Blocked intervals of a cell:** times when the own hull rectangle at that cell (center, route tangent) overlaps any reserved rectangle (OBB–OBB separating axis) sampled at the plan time step. Standing ships (no route) reserve their pose for the whole window.
3. **Priority:** larger hull first (`HullHalfLength`), then registration id. Capitals keep their speed; smaller ships time around them.
4. **Window and replan:** plan the next `PLAN_WINDOW` seconds; all ships replan in priority order every `REPLAN_INTERVAL` (WHCA*), and a ship replans at once on a new route, stop or brake.
5. **Follower:** flies the planned speed: `maxSpeed = min(route speed, v_plan(t) + (s_plan(t) − s) / CATCH_UP_SECONDS)`. Heading never changes for avoidance.
6. **No plan found** (blocked ahead the whole window): hold at the last safe cell (speed 0) and request a side lane (P4).
7. **Host only**, nothing saved; clients follow keyframes (as today).

## Important Values (derived, not tuned)

- Cell length = own `HullHalfWidth` (fine enough that one cell never hides a passing hull).
- Time step = cell length / route speed (one cell per step at full speed).
- Velocity levels: 0 … route speed in `VELOCITY_LEVELS` steps; acceleration = `RouteAcceleration` (route speed / `SPEED_RAMP_TIME`).
- `PLAN_WINDOW` = the own look-ahead `90 / RotationSpeed + RotationSpeed / TurnAcceleration` (time to swing clear) — capitals see further.

## Implementation

1. **P0 Park N:ORCA** — coordinator steering removed; keep: baked `HullHalfLength/HullHalfWidth`, debug cheat (redraw as hull boxes + reservations), deterministic tick, scenario harness.
2. **P1 Trajectory + reservation table** — `ShipSpeedPlan` (piecewise constant acceleration, s(t), v(t)), `ShipHullBox` (OBB), `ShipReservationTable` (per layer, blocked intervals per own route cell). Tests: blocked intervals for a crossing ship, standing ship, other layer ignored.
3. **P2 SIPP-IP search** — `ShipSpeedPlanner` port (states, primitives, interval projection, CLOSED trimming). Tests against hand cases: free route = full speed; ship crossing ahead = slows/waits then goes; reference behaviour of waiting at v = 0.
4. **P3 Battle wiring** — coordinator plans in priority order, follower flies the plan (rule 5), telemetry `_speedplan.csv` (plans, failures, delay vs free). Scenario tests (`ShipAvoidanceScenarioTests` → speed planning): no heading change from avoidance, other heights untouched, crossing → no overlap, capitals keep speed.
5. **P4 Side lanes** — no plan → route planner offset route around the blocking hull; same speed check. Head-on and standing-line scenarios need this.
6. **P5 Burst** — job over ships per priority band (search per ship is independent once higher bands are planned).
7. **P6 Battle check (user)** — same seed on/off: overlap, delay, frame time.

## Edge Cases

- Head-on on the same line: speed alone cannot pass → lower priority holds, P4 lane.
- Ship stopped by plan forever behind a standing ship → P4.
- Route replanned by orders often (attack moves) → replan at once, priority unchanged.
- Hyperspace arrival / not placed → no reservation, no plan.
- Different layer → never in each other's table.

## Status

- 2026-12-11: plan written on user request ("do it"). Reference source read (`SIPP-IP.cpp`, 300 lines).
- 2026-12-11: **P0–P3 done, commit `4c16233ac`.** Toggle still off by default.
  - Files: `Battle/Navigation/SpeedPlanning/{ShipHullBox, ShipSpeedProfile, ShipReservationTable, ShipSpeedPlanner, ShipSpeedRequest}.cs`; coordinator rewritten (no `Nebukam.*` left in game code); `ShipMovementTweenPlayer.SetSpeedPlan` + `PlannedSpeedCap`; cheat "Show speed-planning hulls" (`ShipSpeedPlanDebugBoxes`).
  - Deviation from Important Values: segment length = (route speed / 3)² / (2 · acceleration), 3 speed levels — grid acceleration equals the hull's. Half-width segments planned slower than the ship accelerated → every replan restarted it from rest → ships crawled to a halt (scenario test).
  - Fixes found by tests: a standing ship and a ship still in the way at the window end block forever (planner otherwise "waited out" the window and drove through); start level = level at/above real speed.
  - Tests: `ShipSpeedPlannerTests` 5/5 (crossing hull checked every 0.05 s, never touches). `ShipAvoidanceScenarioTests` 3/6: crossing corvette groups 7.3 vs 12.6 overlap off, ISD across Gladiator column 0 overlap all arrive, other layers unchanged; **0° turning from avoidance in every scenario**. Red: the 3 head-on cases (need P4). Related green: navigation service 70, follower 16, rotation 15, move model 9, unit save 8, cheat 6+6, dependency 4.
  - N:ORCA library (`Assets/ThirdParty/NOrca`) now unused by game code (sandbox only) — remove on user OK.
- 2026-12-11 night, user battles 19:14 / 19:20 (on) vs 19:18 (off): left-right spam gone; ships red and stuck while overlapping; head-on: smaller stops, bigger rams it; plan cost p95 15.6 ms / tick at 17 ships (19:20).
  - Bugs found and fixed (uncommitted): overlapping hulls blocked the ship from flying out (now skipped); "moving at window end = forever" sent columns onto lanes (now only stopped ones); start level rounded up made a braking ship unable to stop on paper (fallback: brake to the level below first); no tracking margin (plan with margin route speed × 0.2 s, fallback without); waiting checked with the stretched segment box (now the exact hull box per boundary); cheap distance reject for cost.
  - P4 built (uncommitted): `ShipSideLane` (3 straight legs at 30°, right first, offsets 2–6 half-widths, map clearance, same speed planner), `FlySideLane`/`FlyLane`, one lane per lane-legs, aging (held ≥ window plans first, through held ships), held ships stand for ships flying along them. Hold log `_avoidance_holds.csv` (reason + blockers); cheat colors cyan = lane.
  - Scenario results now (on / off overlap ship-s): capitals head-on 0 / 14.4 ✓, Tector–Imperator 8.2, corvettes head-on 1.0, crossing groups 17.4 / 12.6 ✗, ISD across Gladiator column 21.3 (commit 4c16233ac: 0) ✗; all ships arrive; no in-place spin.
  - Variants measured: lanes off → crossing 4.6 but head-on deadlock and column 57; lanes only for blockers flying along → crossing 26.6, column 27.8. Not converging by heuristics → stopped, user decides.
- 2026-12-11, match 20:01 logs (read by another session, not re-checked here): 2,930 holds in 433 s, all "no safe timing"; blockers 2,390 parked, 1,044 holding, 188 moving, mostly the ship's own group. Plan cost 24 ms average, 97 ms p95, 386 ms worst per tick.
  - User decision: avoid by route, not by holding. Routes are built per ship and ignore ships → speed planning cannot fix a route through a parked ship. Steps R1–R3 (TODO) go before P4–P6.
- 2026-12-11, battle 20:33 (after `5ddda7084`, planning on), user verdict: rejected. Dozens of useless reroutes, 90° corners, ships pivot with the target ahead and room in front, parked armada ships get rerouted.
  - Log `Loading_20261211_203354_ai_orders.csv`: 204 route plans, 68 ships, 950 s. Triggers: attack-move enter 64, attack legs 45, orders 39, closeIn 20, closeToRange 18, settle hops 13.
  - 74 plans carry a detour point; 32 of them < 150 from the ship, 21 of those > 60° off the bow.
  - 29 pivot starts; 21 with the goal within 45° of the bow. 24 plans: goal within 30° of the bow, first turn > 60°. 10 start arcs with radius < 40 and sweep > 90° (radius down to 1–3 = a pivot).
  - Example: Tector 84 at 501 s, goal 8° off the bow, detour point 42 away at 98° → pivot 98°. Same at 557 s: ships 84, 89, 98, 100 of one order all detour round each other.
  - Holds (`_avoidance_holds.csv`): 1,816, all "exhausted"; blockers 2,240 parked, 134 held, 118 moving. Ship 37 held 47.6 s + 33 s behind parked ship 1. Side lanes taken: 0.
  - Cost (`_avoidance.csv`): 6.4 ms average, 19.2 p95, 49 p99, 368 worst per tick; 117 ticks > 30 ms. At 65 s: 7 ships, ~97 ms per tick for seconds.
  - Causes (read in code):
    - `ShipNavigationService.CollectShipBlockers`: the parked check runs before the same-order check → mates still waiting for their queued plan count as parked obstacles.
    - Blocker = circle of `NavigationRadius`, not the hull box → in a dense armada every departure "hits" a neighbor.
    - `ShipRouteDetours.TryDetour`: `along0 = Clamp(entry, 0, length)` → blocker near the start puts the first detour point beside the ship → 90° first leg; two points at one side offset = a square bracket; side picked by smaller offset only, even backwards.
    - `ShipRoutePlanner.IsPivotStart` reads the first leg, not the goal → a sideways detour leg = pivot.
    - Start arcs shrink to fit a detour point 15–45 away → radius 1–16.
    - Re-plans of one parked ship (closeIn, closeToRange, settle, stallRetry) get a new stamp → every neighbor is a blocker.
    - Order stamp = `Time.frameCount`: orders issued in one frame (attack overflow, save restore) merge into one group.
    - A failed search reruns every 0.2 s and tries up to 10 lanes each time.
  - Decision: route overlay by `ShipRouteDetours` is replaced (steps T0–T7); cost steps O1–O4.
- 2026-12-11 late: T0–T6 and O1–O4 built, one commit each (`b0383b5ea` T0, `08bb0f8ef` T1, `6b192837e` T2, `50975bb6c` T3, `2b28c30e0` T4, `99abceb4d` T5, `4d6f2f649` T6, `df4f1ea4a` O1, `d50e5ff98` O2, `cc1a1fe45` O3, `3d47ec1b1` O4). Compiled 0 errors each; Unity tests not run (user rule). Toggle still off.
  - T7 open: the plan does not say how a ship not yet in formation joins its group's shared route → question to the user.
  - Next: user battle check of T0–T6 + O (done criteria in the request: `_ai_orders.csv` pivots/detour points/start arcs, `_avoidance_holds.csv` ≤ 5 s behind parked ships, `_avoidance.csv` p95 ≤ 2 ms, max ≤ 10 ms); then T7.
- 2026-12-11, battle 21:50 (after O4, planning on), user verdict: "still shit". Two Imperators (225/226, reg 12/13) sat stuck ~50 s; an ISD I flew sideways to the station. New user rule: **avoidance never stops a ship** (memory `ships-never-stop-for-avoidance`).
  - Logs (`Loading_20261211_215036_*`; hold-log time ≈ order-log time + 188 s): 226 had a detour round idle 225 (57.8 s); 225 got an order (58.9 s) → T6 rebuilt 226's route (59.0 s, preserve=1) without the detour (225 now oncoming, detour start < 1 turn radius → refused) → head-on → both "hold" (brake to 0) until new orders; 226 on and off until ~415 s. ISD 261: attack approach point refused by `HasClearance` (252's slot 123 away) → ring slot 90° sideways, 390 units off → flew west, held 30 s, U-turned at 383 s. Facing code untouched by any commit today.
  - Fixes (one commit): planner (managed + kernel) never plans speed 0 before the route end, never waits at the start, never brakes to 0 (min level 1 = 1/3 route speed); no safe timing → ship flies on with a free profile, debug state `Blocked` (was `Holding`), one `Reroute` per route revision; hold machinery removed (held reservations, aging, `IgnoreHeld`, `IsHold`, `Hold()`); a T6 rebuild that comes back `IsShipBlocked` (hull on the route, no accepted way round) keeps the current route (`ShipMoveComponent._isReroutePlan`); oncoming ships (KeepRight) are exempt from the "detour ≥ one turn radius away" rule; destination candidates: the point and slots ±45° toward the ship first, then the same over other ships' slots (committed with `requireClearance: false`), side slots last.
  - Burst pitfall: after kernel-only edits the Editor ran stale `ShipSpeedPlanJob` code (garbage plans); a change in `Execute` (NODE_CAPACITY 1024 → 2048) forced the recompile; Burst = managed exactly afterwards (smoke diff, 3672 expansions). Memory `burst-stale-kernel-cache`.
  - Tests: `ShipSpeedPlannerTests.CrossingShip_PlanNeverStopsBeforeTheRouteEnd`, `ShipHullDetoursTests.OncomingShipClose_IsStillPassedKeepingRight`, `ShipSpeedPlanJobTests.AgedReservation_Equal` (held case removed). Compiled 0 errors; tests not run. `ShipAvoidanceScenarioTests` may now show more overlap (no holds) — not run.
- 2026-12-11, battle 22:15 (after `346be5935`), user: "overall better"; avoidance on by default from now (user).
  - Logs (`Loading_20261211_221453_*`, 1,020 s, up to 22 planning ships): plan cost avg 0.26 ms, p95 0.56, p99 2.07, worst 40 ms; 5 ticks > 10 ms (4 of them ship 111 hitting the 20,000-node budget behind standing ship 127, ~38 ms each). No-timing rows 524 (46 ships), all flying on. 23 plans turned in place with the goal ≤ 45° off: 11 at rest beside a map obstacle with every start arc `tight` (Captor r=71: the T3 1/3 floor), 12 Allegiance/Invincible starting inside an obstacle's clearance (escape leg, no start arc tried; older behaviour, not changed).
  - Fixes: planner (managed + kernel) fails at once when a segment before the goal is blocked from now for good (a ship that may not stop never passes a standing hull) → no budget burn; start arcs without hull wraps may shrink to 1/6 turn radius before a pivot (with wraps still 1/3, else the detour drops). Burst = managed on the crossing smoke and on the walled case (both null, 0 expansions, exhausted). `ShipAvoidanceCoordinator.IsEnabled` = true, cheat toggle starts ticked. Compiled 0 errors; tests not run.
  - Risk: with avoidance on by default, `ShipNavigationServiceTests` and composition tests that plan several ships now build hull blockers; not run.
- 2026-12-11 late, full EditMode run (first since T0): 6,291 total, 12 failed; 9 movement failures traced and fixed.
  - `e0ee4c7c5` `ShipRouteSweep.AddWrap`: last corner on a tie took the far side → detours round a hull lying across cut through it.
  - `f9eab43be` `ShipHullDetours`: a moving hull is wrapped again (≤ 3) where the detour still meets it → oncoming ships are passed (no oncoming detour was ever accepted before).
  - `51279136f` `ShipRerouteWatch`: same hull = same owner within own half-width (floored cells split a slot at z 499.99997 from the hull at 500).
  - `32f06b432` `StartArc_NeverTighterThanASixthOfTheTurn` follows the 1/6 floor.
  - `Navigation` category after fixes: 465/468. Still red: `ShipAvoidanceScenarioTests` CapitalsHeadOn (on = off, 14.4 s), CorvettesHeadOn (0.9 s), HeavyCruisersAcrossCapital (17.6 s). Cause: the harness flies scripted straight lines (`SimShip`), so detours never run; with "never stop" a head-on on one line must overlap. Next: route scenario ships through `ShipRoutePlanner`/`ShipHullDetours`.
  - `b10aeb02a` scenario harness: `SimShip` plans with the real `ShipNavigationService` (blockers, `ShipHullDetours`, slots, its coordinator via new `internal TickAvoidance()`), rebuilds on `Reroute` (T6; keeps the route when the rebuild is `IsShipBlocked`), defers like `ShipMoveComponent`. Turn totals read yaw deltas: `Quaternion.Angle` returned 0 for turns < ~0.08°/frame, so slow turns and slow spins went uncounted. No production avoidance bug found.
  - Results (on / off overlap ship-s): capitals head-on 0 / 14.4 (Chimaera keeps right, ~120 out, 72° turned), corvettes head-on 0, ISD across Gladiator column 0, Tector–Imperator 0, crossing groups 6.9 / 12.6, other heights unchanged; no in-place turn anywhere. `Navigation` 468/468.
  - `b7804f5b1` order onto a leaving ship's spot: `ShipDestinationRegistry.HasClearance(registrationId, …)` (own slot pick, commit, arrival check) skips a leaving hull (active slot ≠ pose) and a standing ship's spot while its new order waits in the plan queue (`NoteQueuedOrder`, set in `ShipMoveComponent.SetTargetPosition`, cleared on commit/defer/stop). Slots still block; any-ship `HasClearance(position)` (AI) unchanged. Before: capitals ordered onto each other's start stopped 183 short (first-planned ship saw the other as standing). Tests: `ShipDestinationRegistryTests` +2, scenario capitals end within one navigation radius of their orders (all scenario ships now miss by 0). Navigation 470, Ships 719, BattleInput 511, Composition 52 — all green.
- 2026-12-13: T7 built (see T7). Client logs 2026-12-12 (two online matches as client): no errors, RTT ~80 ms, but avoidance runs on the host only → no avoidance evidence. Next: rerun Navigation, BattleInput, Ships with the Editor idle; then P6 user playtest (host).
- 2026-12-13, battles 12:20 / 12:50: Home One and MC80 Independence rammed head-on. Causes: (1) wraps round an oncoming capital at the full turn radius could not be built, refused sharp detours kept the direct route (`c1c0ae99b`: moving hulls retry wraps at 2/3 and 1/3 radius; a refused-but-clear quickest candidate is flown); (2) both are `IgnoresMapObstacles` (14 dreadnoughts/heroes) → `PlanUnrestricted` never collected ship blockers (`85c538bb9`: `DetourShips` on a map-free graph). User confirmed in-game 2026-12-13: "now they worked". Tests: `ShipHullDetoursTests` 18/18, `ShipBlockerRouteTests` 2/2, `ShipNavigationServiceTests` 52/52.
- Old next: T0. P4 approach below stays for reference. Old next: P4 side lanes. Approach: local lane change — route offset around the blocking hull with turn-radius arcs (route geometry pieces), map clearance via `ShipAvoidancePlanner.IsSegmentClear`, keep-right side, then the same speed planner. Not via the nav-mesh: dynamic ship contacts would build a new `ShipNavMesh` per change (`ShipNavigationCache` never evicts).

## Trajectory Rework (T)

Replaces `ShipRouteDetours`. Goal: a route leaves along the bow, has no corner tighter than the hull's arc, and goes round a ship only when the hull would really touch it.

1. **T0 Stop the damage**
   - Same-order check before the parked check in `CollectShipBlockers`.
   - Order id from `UnitOrderService` replaces `Time.frameCount`; closeIn, closeToRange, stallRetry keep the group's id.
   - Done 2026-12-11 (user: "Overlap hop only"): the spacing pass is deleted (`Battle/Navigation/Spacing/*`, `TrySettle`, `settle` rows, 2 fixtures, 8 settle tests). Range creep (closeIn, closeToRange) stays. Commit `8cf47c1e7`.
   - Done 2026-12-11: `Battle/Orders/UnitOrderGroups` (battle scope). Every public `UnitOrderService.Issue*` opens one group (nested issues share it); `ShipOrderRunner` joins it on each order (`IShipMovement.JoinOrderGroup`), outside a group order a ship gets an id of its own. `ShipMoveComponent.MoveToPosition` no longer stamps → closeIn, closeToRange, stallRetry keep the group. `IShipAvoidanceAgent.OrderStamp` → `OrderGroup`. `CollectShipBlockers` skips group mates before the parked check. Test `UnitOrderServiceTests.Order_GivesItsReceiversOneGroup_AndEveryOrderANewOne`. Compiled 0 errors; tests not run.
   - Not changed: the reservation table still lets parked group mates stand for each other in speed planning (spec covers route blockers only).
2. **T1 Hull-shaped blockers** — oriented box `HullHalfLength × HullHalfWidth` + own half-width + margin; test = own box swept along the route (as `ShipReservationTable` does). No `NavigationRadius` circles.
   - Done 2026-12-11: `ShipRouteBlocker` = `ShipHullBox` + `KeepRight` (parked pose; slot = hull at the route end, heading = end tangent; oncoming = hull-wide box over its path to the slot). Agents outside speed planning: square of `NavigationRadius`. New `Routes/ShipRouteSweep`: own hull padded by 0.5 own half-width on every side (`Margin`), `At` (pose) and `Leg` (exact sweep of a straight leg = one box). `ShipRouteDetours` tests legs with SAT against the box and offsets by the box corners projected on the leg axes (deleted in T2). Test added: long hull across the leg with a far center blocks. Compiled 0 errors; tests not run.
3. **T2 Detours as arcs** — a blocking hull becomes a wrap circle for `ShipTangentRouteBuilder` (it already wraps corners with arcs): arc off the bow → tangent → arc round the hull at ≥ own turn radius → tangent → goal. No detour point closer than one turn radius ahead. Check the builder takes extra circles before coding.
   - Builder check: yes. `ShipTangentRouteJob` works on a linked list of `ShipRouteCircle`; extra circles with `DiskIndex = -1` are flown as arcs, dropped when the route does not wrap them (sweep ≤ 0); legs are repaired only against map disks.
   - Done 2026-12-11: `ShipTangentRouteBuilder.Build(..., wraps)` inserts `ShipRouteWrap` circles per waypoint segment (sorted by segment, then along); with wraps a failed build returns null (caller drops them), not the polyline. `ShipHullDetours` (replaces `ShipRouteDetours`, deleted with its fixture): build direct → `ShipRouteSweep.FirstHit` (padded own hull sampled every own half-length, skip hulls touched at start or end) → wrap that hull on each side (oncoming: right only) → shortest candidate that clears it; up to 2 hulls deep. Wrap = one circle per passing-side corner (first, outermost, last along the route), radius = max(turn radius, keep), center = corner + away × (radius − keep), keep = 1.6 × own half-width (padding 0.5 + slack 0.1): straight along a long hull's side, no circle round its whole length. `Detour` telemetry = start of the first wrap arc (else first nav-mesh corner). New fixture `ShipHullDetoursTests` (parked, oncoming keep-right, beside unchanged, long hull across, long hull along stays close; MinimumCostAssignment and pivot cases moved). Compiled 0 errors; tests not run.
   - "No detour point closer than one turn radius" is enforced in T5 (candidate rejection), not here.
4. **T3 Start rule** — pivot decided by the goal bearing (behind the beam and close), never by a detour leg. Smallest start arc = 1/3 turn radius; no fit → drop the detour, do not shrink the arc.
   - Done 2026-12-11: `ShipRoutePlanner` passes `destination - origin` to `IsPivotStart` (param renamed `goalOffset`). `TryStartCircle` rejects radii under `turnRadius / 3` (`tight`, shows in the `start=` telemetry). With wraps: no start arc fits, or the job turns the start arc into a pivot → `Build` returns null → `ShipHullDetours` keeps the route without that wrap. Without wraps no fit still turns in place (radius 0), as before. Tests: `ShipHullDetoursTests.StartArc_NeverTighterThanAThirdOfTheTurn` (3 cases), `HullCloseAhead_NoArcFits_DirectRouteKept`. Reviewed `ShipTangentRouteBuilderTests` (half-turn, map-edge pivot, curved-round-disk cases): no change needed. Compiled 0 errors; tests not run.
5. **T4 Time-aware check** (user 2026-12-11: use moving ships at their extrapolated position) — a moving ship is tested where it will be when this ship gets there: `ShipSpeedProfile.HullAt(t)` with a plan, position + velocity × t along its route without. Parked hulls static; a slot counts from its owner's arrival time.
   - Done 2026-12-11: `ShipRouteBlocker.At(t)`: parked → its pose; `Planned` → its last plan (`ShipAvoidanceCoordinator.TryGetPlan`, same route only, aged by `clock − plannedAt`); `Flying` → its route from its route distance at route speed. Past the route end it stays there, so the slot blocks only from the owner's arrival (no separate slot or oncoming-path box any more). A flying hull is stretched by speed × `TIME_SLACK` (1 s) fore and aft. Own time = route distance ÷ `NavigationSpeed` (constant speed). `FirstHit` prefilters by bounds (route samples + reach), skips hulls touched at the start (now) or at the own end time. A wrap goes round the hull where it is at the hit time. Tests: oncoming now flies (passed right), `ShipCrossingAheadThatWillHaveLeft_RouteUnchanged`, `ShipParkingOnTheRouteFirst_RouteGoesRoundItsSlot`. Compiled 0 errors; tests not run.
6. **T5 Candidates and cost** — direct, pass left, pass right, at most 2 hulls deep; least time wins. Reject: longer than 1.3 × direct, or first turn > 60° with the goal within 30° of the bow → keep the direct route, speed plan handles it.
   - Done 2026-12-11: `ShipHullDetours` searches a tree: the first hull hit → left and right wraps (oncoming: right only) → if the result still hits another hull, both sides of that one (depth 2). Clear routes are candidates; time = in-place turn onto the route + `ShipRouteSpeedProfile.Duration`. Rejected: length > 1.3 × direct; goal ≤ 30° off the bow and heading after the first arc (or along the first leg) > 60° off; first wrap arc starts < one turn radius (planar) from the ship. None left → direct route, no detour point. New `Routes/ShipDetourHull` (half-length, half-width, route speed, current speed, rotation speed). Tests: `DetourLongerThanAThirdMore_DirectRouteKept`, `TwoHullsStaggered_RouteClearsBoth`. Compiled 0 errors; tests not run.
7. **T6 Re-route on change** — a flying ship whose route gets a new parked hull or slot on it rebuilds once. Replaces P4 lanes (0 taken, 1,816 holds in battle 20:33).
   - Done 2026-12-11: `Avoidance/ShipRerouteWatch`. Each planning tick the coordinator adds every placed ship: no route → parked hull; route → slot (hull at the route end, end tangent). A changed set (count, owner or route) bumps a version; a flying ship's rest of route is swept again only then (`ShipRouteSweep.CollectHits`, static boxes, skip touched now / at the end). New route → the hulls on it are known. Later a hull not known (owner + cell of own half-width: parking on its known slot is the same hull) → `IShipAvoidanceAgent.Reroute(revision)` once per revision; group mates ignored. `ShipMoveComponent.Reroute` = `QueuePlan(Model.Destination, preserveCourse: true)` (waits out `REPATH_INTERVAL` while moving). Removed: `ShipSideLane`, `FlyLane`, `FlySideLane`, coordinator lane code, its map-contact copy and constructor parameter, `ShipSpeedRequest.WithRoute`, planner `LastTrafficStart/End`. Debug state `SideLane` → `Rerouted` (still cyan). Tests: new `ShipRerouteWatchTests` (4); scenario fake counts reroutes. Compiled 0 errors; tests not run.
8. **T7 Group routes** (rest of R1) — one route per order, each ship shifted by its slot offset.
   - User decision 2026-12-13: a ship joins its lane at the lane's start (first corner still ahead); own speed, no waiting for the slowest.
   - Done 2026-12-13: `ShipGroupFormation` (ships' center `From`, order point `To`, farthest slot `Radius`) recorded by `UnitOrderService` (`NoteFormation`) for move, attack-move and both retreats with ≥ 2 ships → `UnitOrderGroups.SetFormation` (open group only) → `ShipOrderRunner.JoinOrderGroup` → `IShipMovement.JoinOrderGroup(group, formation)` → `IShipAvoidanceAgent.OrderFormation`.
   - `ShipNavigationService.GetGroupPath`: first ship of a group to plan searches the center path once (`ShipGroupPaths`, last 256 groups). Clearance = own + `Radius` rounded up to 200 (`GROUP_CLEARANCE_STEP`; margin > 800 → own clearance), retry at own clearance. Straight center line clear at the wide clearance → null (own routes).
   - `ShipGroupLane.TryBuild`: corners + (destination − `To`), corners the ship is level with or past dropped; none for a destination > `Radius` + 1 off `To` (closeIn, attack legs). `ShipRoutePlanner.TryBuildLane`: every leg `IsSegmentClear` at own clearance, else own route. Lane waypoints untagged: `IShipPathGraph.ForgetRouteCorners` (stale corner tags of equal count bent arcs round the wrong disk).
   - Not covered: guard (moving point), waypoint move (already translated), attack on a target, single-ship orders, AI orders through `IssueMove(receivers, destinations)`.
   - Tests: `ShipGroupLaneTests` 4/4 (lane = shifted path, join past a corner, refusals, two ships round an asteroid same side and > 2 radii apart); `UnitOrderServiceTests.GroupMove_RecordsItsFormation_SingleShipAndLaterOrdersDoNot` not run. Compiled 0 errors. `Navigation` run 2026-12-13: 452/474 — 22 failures all NRE in `ShipOrderTelemetry.Record` because the Editor was in Play Mode during the run (`Application.isPlaying`), not T7; BattleInput, Ships, Composition not run (Editor left playing Battle, not stopped by the agent).

## Optimization (O)

Target: planning inside the navigation budget (`PLAN_BUDGET_MILLISECONDS` = 2 ms per frame). Now 6.4 ms average, 368 ms worst.

1. **O1 No repeat of a failed search** — keep "exhausted" until the blocker set changes (ids + parked/moving state).
   - Done 2026-12-11: `ShipReservationTable.NearbyKey` = XOR of mixed (owner, standing/held/moving) over reservations on the own layer within 2 own window distances (route speed × window) + hull radius, own reservation and moving group mates left out. A ship held last tick with the same route revision, key and aging holds again without searching (`Repeats` counter). Moving reservations now store their hull now (`Box`) once at reserve time; `BuildBlocked` reads it instead of evaluating the profile. Test `ShipSpeedPlannerTests.NearbyKey_ChangesOnlyWithTheShipsAround`. Compiled 0 errors; tests not run.
2. **O2 Broad phase** — spatial hash per layer; a ship with no hull inside its window reach skips the planner.
   - Done 2026-12-11: `Avoidance/ShipPlanningGrid`, 500-unit cells. Each placed ship adds a disk: hull radius, plus route speed × window when it plans. A planning ship whose disk meets no other on an overlapping hull span (both disks count, so moving ships closing in are caught) skips the search: it reserves `Free` (ramp to route speed, then cruise for the window) and gets no plan. Layers = span overlap at query time. Tests `ShipPlanningGridTests` (3). Compiled 0 errors; tests not run.
3. **O3 Stagger** — a slice of ships per tick; at once only on a new route or a stop.
   - Done 2026-12-11: a planning ship searches when `(id + tick) % 3 == 0` (every 0.6 s), or at once with no kept plan, a new route revision, or a ship that stopped this tick (was planning, now not) within its reach. Otherwise it keeps its plan: reserved with `age = now − plannedAt` (`ShipReservationTable.ReserveMoving(..., age)`; samples at `time + age`), last debug state kept, no new `SetSpeedPlan`, T6 check still runs (`Kept` counter). Alone ships (O2) always get a fresh `Free`. Per-ship work moved to `PlanShip`, `KeepPlan`, `CheckReroute`. Test `ShipSpeedPlannerTests.AgedReservation_StandsWhereItsPlanPutsTheShipNow`. Compiled 0 errors; tests not run.
   - `ShipAvoidanceCoordinator` is 447 lines (> 200): candidate split = planning tick (`Replan`, `PlanShip`, `KeepPlan`) vs debug/telemetry (`DrawDebug`, `Record*`). Not done; ask first.
4. **O4 Burst** (was P5) — job per priority band.
   - Done 2026-12-11: `SpeedPlanning/ShipSpeedPlanKernel` = line-by-line port of `ShipSpeedPlanner.Plan` + `ShipReservationTable.BuildBlocked` (same constants, now `internal` on the managed classes; same op order; OPEN = binary heap with the SortedSet comparer, node ids = insertion order; raw intervals sort-merged = the table's merged lists; start drops applied while merging). `ShipSpeedPlanJob` (`IJobParallelFor`, `[BurstCompile(High, Strict, CompileSynchronously)]`, Temp scratch per request, outputs result i + `NativeStream` index i → deterministic). `ShipSpeedPlanBatch` (Persistent buffers, owned + disposed by the coordinator): syncs the table as it grows (routes, profile pieces via `ShipSpeedProfile.GetPiece`, `ShipReservation` now top-level), schedules + completes in one call, rebuilds profiles with `ShipSpeedProfile.Add`. Primitives built once (`ShipSpeedPlanner.CreatePrimitives`, shared).
   - Bands (`Avoidance/ShipPlanningBand`): ships join the band in priority order; a search whose read region (route bounds + reach, O1 circle) meets a member's reservation region (route bounds + hull + longest sample sweep, same layer, not a group mate) flushes the band first → every ship sees exactly the sequential reservations. Keep (O3), Free (O2), Repeat (O1) members finish in order at the flush. Non-finite input → managed planner (JOB-11).
   - Equality: `ShipSpeedPlanJobTests` (7 cases: free, crossing, standing/fail, arc route, full-speed oncoming fallback, held/aged × ignoreHeld) compares profile pieces, failure, traffic, blockers, expansions exactly. Only sin/cos differ (Burst High ≤ 1 ulp vs `Mathf`): a hull exactly touching could differ by a tick. Smoke run in the Editor (not a test run): crossing case, Burst 90 pieces / end 35.625 s = managed. Tests not run.

## TODO

- [x] T0 same-order check first, order id (overlap hop removed 2026-12-11)
- [x] T1 hull-shaped blockers
- [x] T2 detours as arcs through the tangent builder; delete `ShipRouteDetours`
- [x] T3 start rule (pivot by goal bearing, arc ≥ 1/3 radius)
- [x] T4 time-aware check against moving ships
- [x] T5 candidates and cost
- [x] T6 re-route on change (replaces P4)
- [x] T7 group routes (2026-12-13, see T7 below)
- [x] O1 no repeat of a failed search
- [x] O2 broad phase
- [x] O3 stagger
- [x] O4 Burst (was P5)
- 2026-12-11 R1–R3 built, commit `5ddda7084` (with the P4 work). Battle 20:33: rejected by the user, see Status; T and O steps supersede the route overlay.
  - R1: `MinimumCostAssignment` (Hungarian) replaces greedy + `Untangle` in `FormationLayout.CalculateCompactDestinations`. Route overlay `ShipRouteDetours` + `ShipRouteBlocker` in `ShipRoutePlanner.Build` (blockers from `ShipNavigationService.CollectShipBlockers`, only with speed planning on). Order stamp = `Time.frameCount` of the fresh order (`ShipMoveComponent.OrderStamp`); same-order moving reservations skipped.
  - **Not done from R1:** "one route per order, each ship flies it shifted by its slot offset". Hungarian slots + detours instead; group routes around map obstacles can still converge.
  - R2: `ShipTangentRouteBuilder` start arcs at 1, 2/3, 1/3 of the turn radius; `ShipRoutePlanner.IsPivotStart(forward, leg, radius)` pivots only behind the beam and closer than 2 × radius / 3.
  - R3: oncoming other-order ships = capsule blockers passed keeping right at route build; ships with no traffic get no plan (fly free; plan still reserved).
  - Tests: new `ShipRouteDetoursTests` 5/5; formation 21, tangent route builder 33, navigation service 70, planner 5, plan follow 1, follower 16, cheat 6+6, dependency 4 — all green. `ShipAvoidanceScenarioTests` 3/6 (straight scripted routes, the route overlay is not exercised there): capitals head-on 0 / 14.4 off, Tector–Imperator 7.6, corvettes head-on 0.5, ISD across column 9.8, crossing groups 27.4 / 12.6 off (free flight costs here: 17.4 without it).
- [x] R1 Group routes (first: removes blocking inside an armada) — partial, see above
  - One route per order; each ship flies it shifted by its slot offset → routes of one order never cross.
  - Slots by minimum total distance (Hungarian algorithm).
  - Parked ships and slots about to be parked on = route obstacles, as an overlay on the static map (no `ShipNavMesh` rebuild). Today `ShipAvoidancePlanner.IsRelevant` drops every ship.
  - Ships of one order skip each other in speed planning.
- [x] R2 Slow start arcs (needs R1's parked-ship check)
  - Turn radius = speed ÷ turn rate → `ShipTangentRouteBuilder` tries radii for full, 2/3 and 1/3 speed and takes the widest clear arc.
  - Ship moves and turns from rest; pivot only when the tightest arc is blocked or the target is close astern.
  - Cause today: no arc fits → straight route off the bow → follower aims 8 ahead (`MIN_LOOKAHEAD`) → turn-speed limit holds the ship near 1 unit/s until it faces the route.
- [x] R3 Between groups (needs battle check)
  - Speed planning only for crossings between different orders; smooth speeds (today 3 levels, replanned every 0.2 s).
  - Head-on → shift right when the route is built, not once blocked.
- [x] P0 park N:ORCA steering
- [x] P1 trajectory, hull box, reservation table + tests
- [x] P2 SIPP-IP planner port + tests
- [x] P3 battle wiring, follower, telemetry, scenario tests (head-on red until P4)
- [x] P4 side lanes — superseded by T6 (re-route on change); `ShipSideLane` removed
- [x] P5 Burst — superseded by O4
- [ ] P6 battle check (user) — playtest after T7: group orders round asteroids/stations, overlap, reroutes, frame time
