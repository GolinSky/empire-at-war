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
- 2026-12-14, battle 12:17 (source `110e11ab1`), user: ships still overlap on attack-moves. Log analysis: overlap unchanged (20.8 % of ship-seconds on the circle metric); 5 causes found, fixes F0–F6 proposed. See `Battle 2026-12-14 12:17`.
- 2026-12-14 later: F0–F4 and F5a built on user request ("do all the plan"); F5b and F6 wait for the next battle's log. Compiled 0 errors, Unity tests not run. See `Built 2026-12-14`. Next: user battle ≥ 20 min, then `ship_hull_overlap.py`.
- 2026-12-14, battle 19:03 (first long battle on F0–F5a): overlap 75.4 → 64.5 per 1,000 ship-seconds, target < 25 not met; plan cost p95 1.14 → 2.78 ms. Same destination gone, standing overlap halved, two flying ships unchanged (62 % of overlap), free-flying dreadnoughts in 53 %. F6 dropped (limits are not the limiter). Fixes G1–G4 proposed, not built. See `Battle 2026-12-14 19:03`.
- 2026-12-14, user rejected G1–G4 and asked for a change of approach. Code and log review: speed planning cannot work here (waiting banned, routes live 5 s median, every ship plans alone). Proposed: separate in height, not in time. Not built; user decides. See `Approach Review 2026-12-14`.
- 2026-12-14 night: four views rechecked on the 19:03 log (`Validation 2026-12-14 Night`). Other agents' numbers reproduce. Height: 99 % is room; reach with zero warning is 51–72 % of overlap time. Priority swap + follow speed ≤ 23 %. All views agree on contact telemetry first. Next: user decides.
- 2026-12-14 night: contact telemetry built (two Opus subagents: game code, audit tool). Exact hull contacts every 0.2 s with entity ids and the order log's clock. No behaviour change. Compiled 0 errors, Unity tests not run, Python tests 14/14. Next: user battle ≥ 20 min, then the audit.
- 2026-12-15: agent-run matches on the telemetry build (user request): one spectator battle + 9 scripted move scenarios. Exact overlap 36.7 per 1,000; the old 5 s method was within 2.6 %. Half of flying contact is between two ships the planner rated free. Largest scripted cause: a faster ship of one order catches a mate ahead on the same line. Height shift clears 81 % with zero warning at 31.75 units/s. See `Matches 2026-12-15`. Next: user decides.
- 2026-12-15: same-order catch-up traced and fixed: slots by least total squared distance (CAPT) instead of distance, so a rear ship no longer gets the slot ahead of the mate in front of it. Compiled 0 errors; Unity tests not run. See `Same-Order Catch-Up`. Next: user battle check; then the height trial plan.
- 2026-12-15: scripted scenarios rerun twice on the slot fix. Crossing scenario 53.8 → 5.0 / 6.0 pair-seconds, order swaps 39 → 5 / 7; scenario total 135.9 → 107.1 / 39.0 (spawn positions random, so noisy). New: the route planner moves ships off their assigned slot by up to 392 units. Next: user decides (height trial plan as agreed, or the slot-moving first).
- 2026-12-15: height trial plan written as its own note: [[TODOs/Features/Ship_Height_Separation]] (HS0–HS6, gate, code survey). Speed planning stays until that gate. Next: user decides its four open points.
- 2026-12-22 (agent d8cb86ea): 9 battles of 2026-12-16…19 audited, height separation off in all: 62.8 per 1,000, P6 still fails. Causes and fix plan X1–X6: [[TODOs/Bugs/Ship_Overlap_Fix_Plan_d8cb86ea]].
- Old next: T0. P4 approach below stays for reference. Old next: P4 side lanes. Approach: local lane change — route offset around the blocking hull with turn-radius arcs (route geometry pieces), map clearance via `ShipAvoidancePlanner.IsSegmentClear`, keep-right side, then the same speed planner. Not via the nav-mesh: dynamic ship contacts would build a new `ShipNavMesh` per change (`ShipNavigationCache` never evicts).

## Battle 2026-12-14 12:17: Overlap On Attack-Moves (report + proposed fixes)

User report: ships still overlap on attack-moves. Status: every step P0–P5, R1–R3, T0–T7, O1–O4 is built; only P6 is open. Built ≠ working: overlap is unchanged. Fixes F0–F6 below: approved and built the same day except F5b and F6 (see `Built 2026-12-14`).

### Evidence

- Logs: `BattleTelemetry/Loading_20261214_121719_{ai_orders,avoidance,avoidance_holds}.csv`. Editor AI battle, 4 players, 877 ships, 6,690 s, source `110e11ab1` (dirty).
- Hold-log time = order-log time − 41.5 s. Hold-log `shipId` = rank of the ship's entity id (0-based; 296 of 296 matched by position).
- Metric (session script, not in the repository): hull boxes `HullHalfLength × HullHalfWidth` at the logged heading, own height span, 1 s steps, rows ≤ 6.5 s apart.
- Result: **13,032 overlap pair-seconds** in 172,778 ship-seconds; 398 pairs, 597 episodes; median 10 s, p90 60 s, max 263 s; 69 % of the time in episodes ≥ 30 s; 83 % deeper than half the smaller half-width.
- `Tools/BattleAudit/ship_overlap.py` (navigation circles): all 20.8 %, flying 18.8 %, standing 22.5 % → inside the range before SIPP (15.7–23.2 %). No measured gain.
- Orders of the pair: Attack-Move + Attack-Move 43 %, Attack + Attack 29 %, Attack + Attack-Move 20 %.
- Owner: same player 75 % (same order 33 %), enemy 25 %. "Same order" = both ships' last order issued in the same instant to one player (the log has no group id).
- Per second: both standing 42 %, both flying 22 %, one flying into one standing 20 %, a pivoting ship involved 16 %.
- The planner knew: for 64 % of the overlap time it had named the partner as a standing hull with "no safe timing" (`exhausted <id>f`), for 14 % as a moving one; 22 % never named.
- After "standing hull, no safe timing" (451 pair events): **72 % overlap within 40 s**. The rebuild (T6) gave: route without a detour 56 %, route kept 27 %, detour 17 % (52 of 77 still hit).
- Reroute churn: 1,675 rebuilds follow a no-timing row = 17 % of all 9,686 plans; up to 19 per ship in 10 s (HomeOne 1025 at 3,125 s: `preserve=1 detour=none` every 0.5 s).
- Cost is fine: 0.43 ms average, 1.14 p95, 1.88 p99, 29.5 worst per tick; 3 ticks > 10 ms; up to 39 planning ships.

### Causes (share of overlap pair-seconds)

| # | Cause | Share | Where in code |
|---|---|---|---|
| 1 | Two ships get the same destination | 19.9 % (same point 12.4 %, inside a standing dreadnought hull 6.0 %) | `ShipNavigationService.TryPlanNear` pass `TowardOverSlots` commits onto another ship's slot (`requireClearance: false`, fix of battle 21:50) |
| 2a | Group mate stands on the route | 15.3 % | `CollectShipBlockers`: `ship.OrderGroup == order → continue` runs for standing mates too; `ReserveStanding` counts them → no timing → fly in |
| 2b | Other standing hull, no detour built | 33.2 % | see split below |
| 3 | Moving hull, no safe timing, fly on | 14.0 % | planner min speed 1/3, no wait; rebuild sees no hit (`detour=none`) → loop |
| 4a | Flying group mates never timed against each other | 11.4 % | `ShipReservationTable.BuildBlocked` line 139 (R1: "ways never cross" holds only for T7 lanes) |
| 5 | Other (unseen, both standing at start) | 6.2 % | — |

- Split of 2b (331 events, mover and blocker of different orders):
  - 41 %: the destination touches the standing hull → `ShipRouteSweep.FirstHit` skips hulls touched at the route end ("speed planning handles them"; since `346be5935` it cannot: no stop, no wait).
  - 24 %: hull nearer than one turn radius + own half-length → parked hulls keep the full wrap radius (`tightest = WRAP_RADIUS_SHARES`), entry ≥ one turn radius.
  - 30 %: room to go round, still `detour=none`. **Not explained by the logs** (the `plan` row does not say why). Likely, not verified: `MAX_DEPTH` 2 (31 % of events have ≥ 2 standing hulls beside the line), `MAX_LENGTH_RATIO` 1.3, wrap dropped when no start arc fits.
- Where the standing hulls come from: combat stops. Standing overlap time by the last stop: `hold:inReach` 3,658 s, `stop:enemyInRange` 1,316 s, `enter:hold` 1,108 s, `arrived` 745 s. Stops logged `clear=0`: 3,833 s. `clear=` gates nothing since the S1 revert ([[TODOs/Bugs/Ship_Overlap_At_Combat_Stops]]).
- Reroute loop: `Apply` asks one rebuild per route **revision**; every rebuild is a new revision → asked again 0.5 s later (`REPATH_INTERVAL`).

### Traced cases

- Cause 2a, 783 s: VictoryII 401 and VictoryI 273 (one order). 401 `stop:enemyInRange clear=0` at (−463, −365). 273, 111 behind on the same line: `exhausted 401f` → rebuild `detour=none` → `stop:enemyInRange clear=0` at (−461, −358), 7 units from 401. Overlapped 94 s.
- Cause 1, 5,148 s: goal (2026, −2073) not reachable. Procursator 1395 stands at (1624.6, −1965.0), `move:retry` every 2 s. New Procursator 1407 is planned to `dest=(1625,−1965)` = 1395's spot. Stacked 194 s. Same at (1625.9, −2072.6): VictoryII 1021, 1035, 1038. `move:retry`: 3,033 rows, 69 ships.
- Cause 3, 3,125 s: HomeOne 1025 against Viscount 984 (moving): 12 rebuilds in 5 s, all `detour=none`; overlapped 172 s.

### Proposed fixes (order = gain ÷ size)

1. **F0 Measure first.** Move the hull-box metric and the cause split into `Tools/BattleAudit/ship_overlap.py`. Add to the `plan` row why a rebuild has no detour: `ships=<blockers>/<first hit>/<candidates>/<reject: length|depth|turn|near|build|endTouch>`. Closes the 30 % gap of 2b.
2. **F1 No shared destination** (cause 1). `TowardOverSlots` never commits a taken point: it takes the nearest free spot on the line from the point back to the ship (contact distance behind the occupant). No sideways slot (21:50 rule stays). `AttackMoveState` stops `move:retry` once the ship holds the nearest free spot.
3. **F2 Group mates count** (causes 2a + 4a, 26.7 %).
   - `CollectShipBlockers`: skip a mate only while it flies or its order waits in the plan queue (`NoteQueuedOrder`); a standing mate is a parked hull.
   - `BuildBlocked`: mates time around each other unless both fly lanes of one group path (T7).
4. **F3 Stop and arrive on a free spot** (41 % of 2b; `clear=0` stops). Needs a user decision: S1 was reverted.
   - Combat stop with `CanStopHere` false → the ship plans to the nearest free spot ahead (≤ 45° off the bow, existing ring search) with a normal route; not "fly on the old leg" (S1: 69.7 % overlapped).
   - `ShipRerouteWatch`: a hull that parks on a flying ship's destination → pick the destination again once (S2 of the combat-stops plan).
5. **F4 Tight wraps round parked hulls** (24 % of 2b). Parked hulls retry at 2/3 and 1/3 turn radius like moving ones (`c1c0ae99b`); the `sharp` fallback picks.
6. **F5 One verdict for planner and route builder** (cause 3 + churn).
   - `Reroute` once per (destination, `NearbyKey`), not per revision.
   - The failed search passes its blocker ids to the rebuild; `ShipHullDetours` wraps them even when its own sweep sees no hit.
7. **F6 Detour limits**, only after F0 shows which rule rejects: wrap a cluster of standing hulls as one obstacle; length rule relative to the remaining route.

### Built 2026-12-14 (user: "do all the plan")

- Compiled 0 errors (2 compiles). **Unity tests not run** (user rule). Python tool tests: 17/17. No battle yet.
- **F0 done.**
  - `Tools/BattleAudit/ship_hull_overlap.py` + `test_ship_hull_overlap.py` (9 tests). On log 12:17 it prints the numbers of this report (75.4 pair-seconds per 1,000 ship-seconds; causes 19.9 / 15.3 / 33.2 / 14.0 / 11.4 / 6.2 %).
  - `plan` rows end with `ships=<hulls>/<hit at>/<ways round>/<round|sharp|none|clear>;long=;refused=;build=;hit=;deep=` (`ShipHullDetours.Note` → `ShipRoute.ShipDetours`).
- **F1 done.**
  - `ShipNavigationService.IsOnAnotherHull`: the point lies in another ship's hull box (where it stands, or at its route end), widened by the own half-width; a ship about to leave is skipped.
  - `TowardOverSlots` skips such candidates. `PlanUnrestricted` (ships that ignore the map) moves the point back along the line to the ship (`PullBackOffHulls`); none free → stays.
  - `AttackMoveState` `move:retry`: wait doubles 2 → 16 s while the ship has not moved one navigation radius.
- **F2 done.**
  - `ShipAvoidanceState.HasQueuedPlan` (queued, in the plan queue, or deferred). `CollectShipBlockers` skips a mate only with a route or a queued plan. Reroute watch: a standing mate without a queued plan is added with group 0.
  - `ShipRoute.IsGroupLane`, set by `ShipRoutePlanner.Build` when the T7 lane is flown without a ship detour. Coordinator `Entry.PlanGroup` = order group only on a lane → reservations, requests, O1 key, O4 bands. `ShipSpeedPlanKernel` untouched.
- **F3 done.**
  - `IShipMovement.TryFindStopSpot` → `IShipNavigationService.TryFindStopSpot`: 6 rings × 5 bearings (0°, ±22.5°, ±45° off the bow), step = navigation radius, test `HasStopClearance`.
  - `AttackMoveState`: stop refused → `stop:spotTaken` / `enter:spotTaken`, goal = the spot, one search per stop; no spot → flies its leg, stops on the first free spot. `AttackTargetState.FliesOnToAStopSpot`: leg `stopSpot`, holds when the leg ends.
  - Not gated: Hunt, Guard, replacement picks, anchored ships, ships that ignore the map (`CanStopAt` is always true for them).
  - Arrival: `ShipRouteSweep.CollectHits(…, endHits)`; `ShipRerouteWatch` counts a parked hull on the route end → one rebuild → the planner's slot search steps off it.
- **F4 done.** Parked hulls retry wraps at 2/3 and 1/3 turn radius. Editor smoke run (script eval, not a test run), hull 60 × 30, own turn radius 150: parked 200 ahead → passed clear on arcs down to 50 (`sharp`); lying across 130 ahead → still direct (`build=4;hit=2`).
- **F5 half done.**
  - Done: one rebuild per route end + `NearbyKey` (`Entry.AskedEnd`, `AskedNearby`), not per revision.
  - Not built: "rebuild wraps the hulls the planner named". The three known disagreements are fixed at their source (F1, F2, F3). The one left (moving hull: the sweep times the own ship at constant speed, the planner flies its profile) needs the `ships=` rows of the next battle before the time model changes.
- **F6 not built**: waits for `rebuildNotes` of the next battle (`ship_hull_overlap.py`).
- Tests written, not run: `ShipHullDetoursTests.ParkedHullCloseAhead_IsPassedOnATighterArcInsteadOfRammed`; `ShipRerouteWatchTests` +2 (hull parks on the destination, slot beside it); `ShipBlockerRouteTests.GroupMateOnTheLine_…` (2 cases); `ShipPursuitTests` +2 (Attack-Move and Attack on a taken spot); `ShipGroupLaneTests` lane flag. Fakes updated: `ShipPursuitTests.Movement` (`IsSpotFree`, `StopSpot`), `NavigateStateTests`, `ShipStopTests`, `ShipEngineGlowSyncTests`, `ShipNavigationServiceTests.RecordingShipNavigationService`.
- Not covered by a test: coordinator `PlanGroup` and the one-rebuild rule (need the scenario harness), `IsOnAnotherHull`, `TryFindStopSpot` against the real registry.
- Watch in the next battle:
  - Mates now slow down for each other off lanes (never under 1/3 speed, never stop). Speed dips inside one order's group are expected; report them if they look wrong.
  - Ships refused a stop fly up to 6 navigation radii further before they fire from rest.
  - `ShipAvoidanceScenarioTests` numbers may move (mate timing, tight wraps).

### Targets (same log metric, Editor AI battle ≥ 20 min)

- Overlap pair-seconds per 1,000 ship-seconds: 75 now → < 25 after F1–F3.
- "Standing hull, no safe timing" → overlap within 40 s: 72 % → < 20 %.
- Rebuilds after a no-timing row: 17 % of plans → < 3 %.
- Plan cost stays p95 ≤ 2 ms.

### Not changed by these fixes

- Avoidance never stops a ship; a stopped ship is never rerouted; no overlap hop.
- Stale in this note: Rules 5 and 6 (hold, side lane) describe the state before `346be5935`.

## Battle 2026-12-14 19:03: Result Of F0–F5a (report + proposed fixes G1–G4)

User: "analyze last matches again since your last change". One battle since `887ba816e` is long enough: `BattleTelemetry/Loading_20261214_190313_*`. Editor AI battle, 4 players, 374 ships, 2,360 s, Republic + Separatist fleets (12:17 was Empire + Rebellion). Its `plan` rows carry `ships=` → ran on the F0–F5a code. Five shorter logs (16:38–18:31, ≤ 4 min) not used.

### Result against the targets

| Metric | 12:17 | 19:03 | Target |
|---|---|---|---|
| Overlap pair-seconds per 1,000 ship-seconds | 75.4 | **64.5** | < 25 |
| Episode length median / p90 / max | 10 / 60 / 263 s | 5 / 24 / 155 s | — |
| "Standing hull, no timing" → overlap in 40 s | 72 % | 63 % | < 20 % |
| Rebuilds after a no-timing row, share of plans | 17 % | 8 % | < 3 % |
| Plan cost avg / p95 / p99 per tick | 0.43 / 1.14 / 1.88 ms | 0.91 / **2.78** / 4.76 ms | p95 ≤ 2 ms |

- No target met. Overlap −14 %. Plan cost up: 0.038 → 0.051 ms per planning ship (mates now time each other, F2), 11 → 18 ships planning per tick; 9.1 % of ticks > 2 ms (was 0.8 %).
- Fleets differ between the two battles → compare rates per state, not totals.

### What worked, what did not (pair-seconds per 1,000 ship-seconds)

| Cause | 12:17 | 19:03 | Verdict |
|---|---|---|---|
| Same destination (F1) | 15.0 | 0.0 | fixed |
| Standing mate (F2) | 11.6 | 7.6 | partly |
| Other standing hull (F3, F4) | 25.0 | 21.0 | little |
| Moving hull, no timing | 10.5 | **24.1** | worse |
| Flying mates never timed (F2) | 8.6 | 5.8 | moved to the row above |
| Other | 4.7 | 6.1 | — |

- By state: both standing 31.4 → 10.3 (per 1,000 standing ship-seconds: 58 → 28); one flying into one standing 17.7 → 14.3; **both flying 26.3 → 39.9** (per 1,000 flying ship-seconds: 57 → 63, unchanged). Both flying is now 62 % of the overlap time.
- F3: `stop:enemyInRange` on a taken spot 0 of 211. Gate fired 118 times (`enter:spotTaken` 43, `stop:spotTaken` 37, `leg:stopSpot` 38). Left: 189 stop notes with `clear=0` (10 %): `enter:hold` 50 and `enter:stay` 50 (ship already standing), `arrived` 34, `hold:inReach` 29, `hold:replacementInReach` 23 (not gated).
- F2: mates are timed now, but timing fails: `exhausted …m` 4,187 blocker mentions in 39 min (12:17: 2,293 in 111 min). Mate overlap while flying per 1,000 flying ship-seconds: 20.6 → 26.2. No gain, and it is the source of the plan-cost rise.
- F5a: rebuild share halved, not < 3 %.

### Why two flying ships still overlap (2,791 s, 326 episodes)

- Who: same order 43 %, same player other order 33 %, other player 25 % (12:17: 3 %).
- Shape: same way (headings < 30° apart) 51 % — column 31 %, side by side 20 %; crossing 45 %; head-on 4 %.
- Length: same way > 15 s = 855 s in 27 episodes (18 % of all overlap); crossing ≤ 5 s = 289 s in 110 episodes.
- Mechanism 1, no way to wait: `ShipSpeedPlanner` has 3 levels, floor 1/3 speed, speed 0 only at the route end, a ship at rest must leave on tick 0 (`Search`: "never waits where it is"). A conflict nearer than the distance the ship can lose at 1/3 speed has no safe timing → flies on at full speed.
- Mechanism 2, overlapped pairs ignore each other: `ShipReservationTable.BuildBlocked` skips every hull the own hull overlaps now (both ships) → neither slows → a same-way pair stays overlapped to the destination.
- Mechanism 3, the rebuild does not help. After a no-timing row (652 rebuilds): own sweep says `clear` 61 %, `none` 23 %, `round` 13 %, `sharp` 3 %. The named hull is overlapped within 40 s after: `clear` 66–78 %, `none` 63–69 %, `round` 55 % (standing, 40 cases) / 86 % (moving, 37 cases), `sharp` 75–80 %.
  - `clear` with a standing hull (152): 37 % destination pose touches the hull (end-touch skip), rest: hull within ~30 of the bow or the route not straight.
  - Rejected ways round (1,343): `build` 75 %, `hit` 20 %, `deep` 3 %, `refused` 2 %, `long` 1 %. → length and depth limits are not the limiter: **F6 as proposed is dropped**.
- Traced, 1,607 s: RecusantDreadnought 705 and 706, one order, destinations 410 apart on one line, start 188 apart. 705 (ahead) swings its heading −144/−101/−139/−100° and slows to 12.4, 4.7, 3.2 (full 34.5) over 10–15 s (samples at 1605, 1610, 1615). 706: `exhausted 705m` → rebuild `ships=11/-/0/clear` → flies through 705 at 34.5 → both at 34.5, 136 apart (hull 177 long) for 50 s until 706 arrives. Overlapped 65 s.

### Free-flying dreadnoughts

- The 14 hulls with `IgnoresMapObstacles` (here Secutor, Invincible, Lucrehulk, Malevolence, RecusantDreadnought, Mandator, Praetor): 23 % of ship-seconds, in **53 % of the overlap time** (12:17: 16 % and 32 %).
- Rate of pairs with such a hull per 1,000 of their ship-seconds: 146 → 147. Pairs of other ships only: **61.6 → 39.7** per 1,000 (−36 %).
- Code: `PlanUnrestricted` commits the destination with `requireClearance: false`; `CanStopAt` returns true; `TryFindStopSpot` returns false → F1 slot search and F3 gate skip them. Hull widths up to 486 (Praetor), Lucrehulk 288.

### Side finding (not from F0–F5a)

- Flying ships swing their heading back and forth (> 15° each way between 5 s samples): 3.9 % of flying samples, 49 of 374 ships (12:17: 3.8 %). A swinging ship crawls; the ship behind has no timing. Owner: route follower / turn code, not this plan. `turn:reverse` rows: 1,298.

### Proposed fixes (order = share of overlap)

1. **G1 Free-flying dreadnoughts take a free spot** (in 53 % of overlap). They keep ignoring the map; destinations and combat stops go through `ShipDestinationRegistry` clearance like other ships (`PlanUnrestricted`: nearest free spot back along the line; `CanStopAt` / `TryFindStopSpot` no longer short-cut).
2. **G2 Follow slower** (same way: 30 % of overlap; 16 % lies past the first 8 s of an episode). No safe timing and the blocker flies the same way ahead (headings < 45° apart) → fly the floor speed (1/3) until the bow is clear, not full speed. A pair that overlaps now: the rear ship does the same; the front one flies on (`BuildBlocked` skip stays for the front ship and for crossings). Not a stop. Needs the same change in `ShipSpeedPlanKernel` only if done in the table; cheaper in `ShipAvoidanceCoordinator.Apply`.
3. **G3 Rebuild goes round what the planner named** (= F5b, now measured: 61 % `clear`). The failed search passes the hull and the place of its first blocked segment; `ShipHullDetours` wraps that place even when its own sweep sees no hit; end-touch hulls are not skipped for a ship that may not stop. Open risk: detours round moving hulls fail today (86 % still overlap, 37 cases).
4. **G4 Plan cost** back under p95 2 ms: mates on one lane line are already skipped; skip mates farther than one window apart before the box tests, or cut the O1 repeat for `…m` rows. Measure first (`ShipAvoidanceCoordinator` markers).
- Not proposed: crossings ≤ 5 s (6 % of overlap) — no fix without a wait, and waits are ruled out.
- Not proposed: a ship at rest delaying its own start for a passing hull. Only 3.9 % of the no-timing rows come from a ship at rest (20 % sit within 7 units of the route start, but already moving), and it is a wait (2026-12-11 rule).

### Targets (unchanged)

- Overlap < 25 per 1,000 ship-seconds; p95 plan cost ≤ 2 ms. Expected after G1 + G2: 35–45 (estimate, not measured).

## Point of View 2026-12-14 Evening (one session): Priority Inversion + Plan PB0–PB6

> **Point of view, not a decision.** Written by one agent session; no user approval; nothing built. Other sessions read and edit this note: do not treat PB0–PB6 as the agreed plan, and do not delete other sections' items in favor of it. Labels `PB` (priority-based) avoid a clash with H1–H4 of [[TODOs/Features/Ship_Height_Avoidance]].
> Written before the section `Approach Review 2026-12-14` below appeared. That review records that the user rejected G1–G4; PB3, PB4 and PB6 reuse G3, G1 and G4 and fall with them unless the user reopens them. See `Relation to the height approach` at the end of this section.

Re-read of battle 19:03 (`Loading_20261214_190313_*`, `ship_hull_overlap.py` + session script) and `ShipAvoidanceCoordinator`, `ShipSpeedPlanner`, `ShipReservationTable`, `ShipHullDetours`, `ShipRouteSweep`. Numbers match the 19:03 report (64.5 per 1,000; standing hull 32.5 %, moving hull 37.3 %).

### New evidence

- **Priority inversion.** Moving-hull overlap: the ship that failed ("no safe timing") is the larger one in **0 s**; equal hull 950 s, smaller 789 s. Same-way pairs: the failing ship is the **front** one in 416 of 1,075 s (39 %). Equal hulls: the failing ship always has the higher id (620 s).
  - Cause: `ComparePriority` = hull length, then id; the table is cleared every tick and only earlier ships are reserved. The higher-priority ship never sees the lower one. A front ship cannot outrun a ship behind it (no speed above route speed) → fails → `Free` at route speed → the rear ship, planned first, drives through it. Rule 3 ("capitals keep their speed") is the cause, not a fix.
  - Stale code comment: `ComparePriority` says "Rule 3 with aging"; aging was removed in `346be5935`.
- **Failure = full speed.** `Apply` installs `Free` (ramp to route speed) on every failure, including when the named hull is ahead. 81 % of overlap seconds follow a failure that named the partner.
- **Speed floor is a design choice, not a user rule.** The rule is "never stop" (memory `ships-never-stop-for-avoidance`: "fly on slower, detour or overlap"). The 1/3 floor comes from 3 speed levels. SIPP-IP's guarantees need waits; with a 1/3 floor every conflict nearer than the distance lost at 1/3 speed has no answer.
- **Turning in place is not planned.** Both-standing overlap 799 s (17 %); 692 s of it have a `turn`, `facing` or `attackHold` row within 5 s. The table reserves a standing hull's current box; a long hull swinging to face a target sweeps a circle of radius √(L² + W²). Not in G1–G4 or the revised plan.
- **Sticky failures (likely, not verified).** O1 `NearbyKey` = set of (owner, standing/moving), no positions. Same route revision + same ships around → no new search for as long as they stay around, while the ships close in. Hold rows do not say whether a row was a repeat.
- **Onset is abrupt.** 40 % of moving-hull episodes start deeper than half a hull width in the first sampled second (no slowdown seen before contact).

### Issues in the approach

1. Prioritized planning with a fixed priority is incomplete; with no feedback from failures it guarantees collisions when the lower ship cannot yield (it is in front, or the floor is too high). Standard repair: Priority-Based Search (Ma et al. 2019) — on a conflict, the pair gets an order and the higher one replans with the lower one reserved.
2. Speed-only planning on a fixed route cannot separate merging or side-by-side routes (20 % of flying overlap): no speed keeps two ships apart when both routes end next to each other. Only the route (G3) or the destination (F1/G1) can.
3. Two collision models disagree: planner (hull + route speed × 0.2 s margin, segment-stretched boxes, profile timing) vs route sweep (hull + 0.5 half-width, constant speed, skips hulls touched at start and end). 61 % `clear` rebuilds come from this (= G3).
4. The revised "Implementation Plan After The 19:03 Audit" (steps 3–4: motion validation layer, structured reroute evidence, "least predicted contact" control) is a new subsystem with no first measurable step. It treats symptoms of issue 1 and of the 1/3 floor. This view: replace its steps 3–4 by PB1–PB3 below; keep its step 2 (= G1) and step 5 (verification).

### Proposed plan, this view (one commit each, measured after each battle)

0. **PB0 Telemetry.** Hold row: `repeat` flag, own priority rank, per blocker `a`/`b`/`s` (ahead/behind/side along own route) and the speed flown after the failure. `ship_hull_overlap.py`: cause `turning` (a standing ship of the pair has a `turn`/`facing` row at onset) and the front/rear split. Python tests in `test_ship_hull_overlap.py`.
1. **PB1 Failed pairs swap priority (PBS-lite, one level).** In `ShipAvoidanceCoordinator`, after a band flush: a failed ship whose named blocker is a moving, higher-priority ship → replan that blocker once with the failed ship's `Free` reservation in the table; keep the new plan if found, else the old one. The pair order sticks while both stay in each other's `NearbyKey` (no ping-pong). Bounded: ≤ 1 extra search per failure. Burst: the replans go into one extra batch. **Needs user decision: rule 3 changes — a capital slows for a smaller ship ahead it would otherwise ram.**
   - Tests (`Navigation`): scenario two same-type ships same way, front one has the higher id → 0 overlap; ISD behind a corvette → ISD slows; head-on and crossing scenarios unchanged.
2. **PB2 Failure flies the follow speed, not full speed.** `Apply`: no safe timing and a named moving hull ahead (headings < 45° apart) → speed cap = that hull's speed along the own route, minus a gap term (signed hull gap / catch-up time), never 0 while it moves. Standing hull ahead → floor speed (1/3) while G3 rebuilds. Replaces G2 (fixed 1/3 cap cannot follow a 3–5 units/s leader). Overlapped pair: the rear ship keeps the front one as a blocker in `BuildBlocked` (skip stays for the front ship and crossings).
   - Tests: Recusant 705/706 fixture (leader crawling 3–5, follower 34.5) → follower stays behind; overlapped same-way pair separates.
3. **PB3 = G3 one collision verdict** (G3 rejected by the user; kept here only as this view). Failed search passes blocker id + first blocked segment to `ShipMoveComponent.Reroute`; `ShipHullDetours` wraps it even without its own hit; end-touch hulls not skipped for a ship that may not stop. Fixtures #755/#751, #877/#755.
4. **PB4 = G1** (rejected by the user; see `Approach Review` verdict: G1 touches 10.4 %, not 53 %) dreadnoughts (`IgnoresMapObstacles`) use destination and stop-spot clearance (53 % of overlap involves them).
5. **PB5 Turning in place** (only if PB0 shows `turning` ≥ 10 %). Facing turns pick the turn direction whose swept hull misses standing neighbours; no clear direction → turn anyway (never stop) and log it. Owner: facing code, not the planner.
6. **PB6 = G4 cost** (G4 rejected by the user), measured after PB1 (extra searches). Then remove O1 repeat for `m` blockers if PB0 shows repeats > 30 % of failures.

- Gates unchanged: < 25 pair-seconds per 1,000; < 20 % named standing → overlap in 40 s; < 3 % rebuild share; p95 ≤ 2 ms.
- Expected order of gain (estimate, not measured): PB1 + PB2 on moving hull (24.1 per 1,000), PB4 on dreadnought pairs, PB3 on standing hulls.

### Relation to the height approach (this view)

- Agrees with `Approach Review` findings 1–2 (no waits → no timing; two collision models). Adds a cause it does not name: the fixed priority order (front or equal-hull ships fail and the planned-first ship drives through them).
- PB0 (telemetry) and PB5 (turning in place, 17 % of overlap is two standing ships, 87 % of that with a turn row) apply under either approach.
- If the user picks height separation, PB1–PB3 and PB6 are void. Lesson for it: the per-pair "smaller ship shifts" rule must not depend on planning order; an equal-hull pair needs a rule both ships compute the same way (e.g. the lower id shifts), or the inversion comes back.
- If the user keeps speed planning, PB1 + PB2 are this view's smallest fix for the largest bucket (moving hull, 37 %).

## Approach Review 2026-12-14 (user: G1–G4 rejected, "suggest changing approach")

### Verdict

- G1 does not touch moving overlap. It acts on destinations and stop spots → two standing free-flying hulls = 487 of 4,662 pair-seconds (10.4 %).
- User's point holds: 73 % of dreadnought overlap is dreadnought–dreadnought (1,791 of 2,458 pair-seconds), on the low layers (−241, −341, −520). One dreadnought + one other ship: 667 (14.3 % of all).
- G2–G4 patch a planner whose mechanism is switched off (below). Withdrawn by their author.
- The section `Implementation Plan After The 19:03 Audit` (another session) keeps the same approach; findings 1–3 below apply to it.

### Why the approach cannot work (code + log 19:03)

1. **SIPP avoids by waiting; waiting is banned.** `ShipSpeedPlanner`: 3 speed levels, floor 1/3, `Search` start interval `[t, t]`, speed 0 only at the route end. Most delay a ship can make before a conflict D ahead = 2 · D ÷ route speed. No timing → `ShipAvoidanceCoordinator.Apply` flies it free at full speed: 4,875 rows in 39 min (≈ 725 spells, see `Validation`).
2. **Two models that disagree.** Route: `ShipRouteSweep.FirstHit` (constant speed, 1 s slack, skips start/end touch, ≤ 2 hulls deep). Speed: `ShipReservationTable`. 61 % of rebuilds after a failed search come back `clear`.
3. **Routes die before the prediction pays off.** Route life: median 5.0 s; 79 % replaced before the end (4,404 of 5,604); 75 % < 10 s. Random pair of flying ships: one got a new route < 5 s ago in 64 %, < 10 s in 85 %. Time a hull needs to turn clear: Tartan 2.5 s, Gladiator 8 s, ISD II 11 s, Praetor 20 s.
   - Where new routes come from: AI orders (median 9.2 s apart per ship, 80 % to a new spot), attack-move legs, and avoidance itself: 1,170 same-spot `preserve=1` rebuilds (22 % of replacements).
   - Moving into standing: the standing ship stopped < 10 s before in 50 % of episodes.
4. **Every ship plans alone.** One order = N routes. Lanes only when the group path bends (`ShipGroupLane.TryBuild`: `centerPath.Count < 3` → false). Same-order pairs: 26 % of overlap while flying + 12 % standing mate.
5. Same cause sank both earlier layers (bend sampling, N:ORCA): each passed scenarios with fixed routes and failed in battle.

### Room in height (log 19:03, script: per pair on logged poses)

- Room, not reach (reach: see `Validation`, 51–72 % with zero warning). 99 % of overlap pair-seconds (4,632 of 4,662): one of the two ships has a free height next to the other's span. Shift: median 51 units (1.0 own hull height), p90 110, max 216.
- Tested against every other hull in plan contact that second. Piles of 3+ hulls (18 % of pair-seconds) need one consistent assignment → real share lower.
- Heights flown today: 80, 65, 38, −22, −68, −154, −241, −341, −520. Hull thickness 1–127 units.

### Proposed approach: separate in height, not in time (proposed, not built)

- Known pattern: vertical separation. Same as H1–H4 of [[TODOs/Features/Ship_Height_Avoidance]] (direction approved 2026-12-11, never built).
- **Keep:** routes, hull boxes, `ShipReservationTable` (who meets whom, when), priority (larger hull keeps its height), Burst batch, hull spans as the collision rule.
- **Replace the speed search:** conflict in the window → the smaller ship takes a height offset clear of the other's span (the free side), holds it until the hulls are apart in plan, returns. Committed per pair → no flip-flop. No turn, no speed change, no stop.
- **Remove:** SIPP search (managed + kernel), free-flight fallback, rebuild-on-failure, F2 mate timing.
- **Standing:** a ship that stops on a taken spot stops at a free height (H4).
- **Why:** lead time = shift ÷ climb rate. At the network limit 31.75 units/s: 51 units → 1.6 s, 110 → 3.5 s. Both < route life 5 s. Dreadnoughts never turn for it.
- **Not verified:** what else reads ship height (weapon arcs, map obstacle spans = H2, vision, selection, squadron launch, replication); the look from the game camera; piles of 3+.
- Second lever, independent of this one: one route per order, each ship on its slot offset, straight paths too (R1 "not done") → same-order pairs gone by construction.

## Point of view 2026-12-14 — Can ships reach a clear height in time?

My proposal for review only. G1–G4 remain rejected. No implementation or Unity tests. Keep the current baseline until a height trial earns replacement. See [[TODOs/Features/Ship_Speed_Planning_SIPP - Review]] and the cancelled [[TODOs/Features/Ship_Height_Avoidance]] rules 18–24, H1–H4.

### What the captures establish

- Rechecked all 11 December 14 order captures. The nine short ones cover 179–2,070 ship-seconds each. 12:17 → 19:03 gives 13,032/172,778 → 4,662/72,277 overlapping pair-seconds per ship-seconds (75.4 → 64.5 per 1,000). Different matches cannot isolate the fixes. Planning p95 rose from 1.14 to 2.78 ms.
- 19:03 has 466 episodes. Standing labels cover 2,063 pair-seconds and moving labels 1,739. Both moving flags are set for 2,883. `ship_hull_overlap.py` interpolates boxes at 1 s intervals across gaps up to 6.5 s. `cause` looks from 25 s before onset into the episode. Eight moving episodes first name the partner after onset. Split warning from diagnosis.
- Moving labels by reporting half-length give 789 smaller, 950 equal, 0 larger. Same-way (≤45°), reporter ahead at onset weighted by episode duration gives 416/1,075 (39%). This fits `ComparePriority` and earlier reservations. It does not show that swapping priority would save those seconds.
- PB reports 799 standing pair-seconds and 692 near turns (17% and 87%). With both sampled `moving=0` I get 743, of which 285 have a turn/facing/attackHold row within ±5 s of that second. A window around a whole stationary spell counts more. Record actual yaw and distinguish contact created by rotation from a turn during existing contact.
- Both endpoints have additional overlaps in 831/4,662 pair-seconds (18%). Counting either endpoint gives 1,983 (43%). A chain A–B–C already needs one assignment.

### Replay checks in order-log seconds

- #755 names #751 standing at ~1758.53. Preserving `ships=14/-/0/clear` at 1760.22 → 151 samples from 1775. Both flags read moving at the grid boundary, but #751 logs Idle at 1775.03. The logs cannot identify the sweep branch or exact onset velocity.
- #877/#755 overlap 2307–2373, then 2376–2470 (67 and 95 samples). At ~2375.4 #877 names #755 moving **and** #884 standing. From base height, 129.44 units takes ≥4.08 s at 31.75 units/s. The apparent 0.6 s warning is late. Check for re-entry before returning to base.
- #706 names #705 at ~1600.52 → `ships=11/-/0/clear` at 1600.77. Contact at 1602–03 precedes 1607–71. At 1610/1615 #705 logs 4.7/3.2 against #706 at 34.5. At 1600/1605 #705 logs 24.4/12.4. A continuous 25 s crawl is unproven.

### Why I would trial height

- All 6,525 and 4,875 failure rows say `exhausted`. `Apply` may reuse evidence and releases the speed cap. `TickRoute` still ramps and turns. `FirstHit` uses nominal travel time and skips start/end touches. The 395 clear results in 652 nearby plan rows do not identify 395 false negatives.
- A swept follower check can reject a collision. It cannot supply a legal way past a stationary wall. A safe prefix can end where every positive forward choice hits. A least-contact choice is unresolved. A slower lead may allow matching speed with enough braking distance. The discrete 1/3 level is no guarantee of actual speed. Measure real progress and distinguish order stops from avoidance stalls.
- Repeatable static check on `Loading_20261214_190313_*` using audit boxes and an inferred 2-unit margin. At each overlapping pair-second try both adjacent offsets from rule 19. Reject final spans intersecting any third ship in planar box contact. Either ship → 4,632/4,662, median/p90/max 51/110/216. Smaller half-length shifts, lower entity ID on ties → 4,430/4,662, p90 129.
- At each onset use the earliest matched pair report in the preceding 25 s. Compare lead with the shortest permitted offset divided by 31.75. Of 466 episodes, 325 pass this timing screen, 48 are late, 24 have a report but no adjacent slot for the chosen ship, 69 lack a prior report. This is a proxy using inferred clocks and IDs. It ignores transit, map, latency and joint assignments. The codec ceiling is not a measured climb rate. Neither this screen nor median route lifetime predicts prevention.

### Proposed sequence if approved

1. **PB0 first.** Hold/shift rows need both stable IDs, common tick, repeat and original detection tick, priority ranks, ahead/behind/beside, route revision, pose, yaw rate, actual speed, predicted first contact, selected side, required time, live offset and outcome. Add `turning` to the audit with measured sweep evidence, keep legacy labels for comparison. Separate late, already touching, no slot and unknown.
2. **Shadow replay.** Predict all nearby pairs before failure, including lane joins, already touching ships, arrivals and standing pivots. Use the corner radius for screening, then sweep the actual yaw arc. The managed and Burst filters skip same lanes, disjoint current spans and initial overlap. Reusing them unchanged misses transit conflicts. Replace cancelled rule 20’s steering prerequisite with predicted contact and a deadline including snapshot, actuation and prediction uncertainty.
3. **Assign once per connected group.** Preserve existing safe commitments, then process longer hulls first, higher stable entity ID first on ties. Smaller or equal lower-ID ship shifts independently of speed planning order. Check both sides against all committed swept spans and pending ships. Reserve climb, hold and return together. Validate the group before committing. If neither side works, keep legal forward motion and count unresolved contact. No avoidance stop or instant height jump.
4. **H1–H4 in stages.** Keep base tier plus live offset through replans, pivots, arrival snaps and occupied stops. `NavigationHullSpan` currently reads model height. Verify live occupancy and future reservations separately. Query map and hazard bands across full transit before enabling motion. Check replication, combat, launch, selection and camera. Keep the side until all conflicts clear and return is safe through the next predicted encounter. Recheck on order changes. Count persistent offsets.
5. **Decision gate.** Compare matched baseline and height-only runs on identical orders, fleets, seed and host. Require <25 pair-seconds/1,000 ship-seconds, p95 ≤2 ms, zero avoidance stops, no new transit contacts or arrival regressions. Track depth, turning, piles, missed deadlines and time away from tier. Verify the three traces above and fresh battles before removing speed planning. No Unity tests without user request.

## Validation 2026-12-14 Night (author of `Approach Review`): all four views rechecked

Log `Loading_20261214_190313_*`, own script on the audit's boxes. Views: `- Review` note (recover speed planning), `Priority Inversion + PB0–PB6`, `Approach Review` (mine), `Can ships reach a clear height in time?`. Nothing built, no Unity tests.

### Reproduced exactly

- Moving-hull overlap, failing ship vs partner hull: larger 0 s, equal 950 s, smaller 789 s. Same way (≤ 45°), failing ship ahead along its own heading: 416 of 1,075 s.
- Two standing ships: 743 pair-seconds; a `turn`/`facing`/`attackHold` row within ±5 s of that second: 285 (38 %).
- Chains: both ends have another overlap 831 (18 %); either end 1,983 (43 %).
- Height room: either ship 4,632 (99.4 %); smaller hull, lower id on ties 4,430 (95.0 %), shift p90 129.
- Timing screen on 466 episodes: 325 in time, 48 late, 24 no slot, 69 no prior report.

### What those numbers do not show

- **"Failing ship is never larger" holds by construction.** A ship can only name ships that planned before it (`ComparePriority`, table cleared each tick). It is no evidence of harm.
  - Harm case = failing ship in front, same way: 416 s = 9 % of all overlap; strict column (along > across) 283 s = 6 %. → PB1 ceiling 6–9 %.
  - Failing ship behind, same way: 429–659 s = 9–14 %. → PB2 ceiling. PB1 + PB2 ≤ 23 % (1,075 s), not the 37 % moving-hull bucket; the other 664 s cross.
- **Turning in place:** PB's 87 % counts a row anywhere in the standing spell (reproduced: 614 of 705). Per second it is 38 %, = 6 % of all overlap. Neither shows the turn made the contact.
- **Sticky failures (PB, "not verified"):** code confirms it: `Classify` → `Repeat` while route revision and `NearbyKey` are unchanged, no new search. Log: 4,150 of 4,875 rows (85 %) repeat that ship's previous row (same blockers, ≤ 0.9 s later). 4,875 rows ≈ 725 spells; spell median 3.0 s, p90 9.6 s, max 34.8 s. The log cannot tell a repeat from a search that failed again.
- **Resolution of every timing number:** `sample` rows come every 5 s; 75 % of ship time is interpolated across gaps > 4 s. Episodes ≤ 5 s: 56 % of episodes, 15 % of pair-seconds. Anything under ~5 s (the 0.6 s warning, "late", onset depth 40–44 %) is below the log's resolution. The headline rate rests on long episodes and stands.

### Corrections to `Approach Review` (mine)

- **99 % is room, not reach** (the height view is right). Bound with zero warning: the yielding ship (smaller, lower id) starts its climb 0.6 s after first contact → clears 72 % of pair-seconds at 31.75 units/s, 62 % at 15, 51 % at 8; no slot 4 %. → 64.5 becomes ~18–32 per 1,000 before chains and transit. Height alone does not assure < 25.
- Worst-case lead (time since the newer route, or since the standing ship stopped): 265 in time, 172 late, 29 no slot of 466.
- "4,875 times at full speed" = rows; ≈ 725 spells.
- "Routes live 5 s → prediction cannot work" is circumstantial: 44 % of replacements go to the same spot. Kept as a risk, not a proof.
- "Remove the SIPP search" was premature → keep it until a height trial passes its gate.
- Trace 705/706: 705 logs 24.4, 12.4, 4.7, 3.2, 34.5 units/s at 1600–1620 → slow for 10–15 s, not "3–5 for 25 s".
- "61 % `clear`" ≠ 61 % wrong answers; 66–78 % of those did overlap the named hull within 40 s.

### Verdict per view

- **`- Review` note (motion validation + evidence reroutes):** step 1 (telemetry, three fixtures) sound. Steps 3–4 cannot make a way past a standing hull under the no-stop rule (44 % of overlap is named standing) and have no first measurable step.
- **PB:** mechanism real, gain ≤ 23 % of overlap. PB0 sound. PB5 unproven. Worth it only if speed planning stays.
- **Height trial:** numbers reproduce; sequence right (telemetry → shadow → assign per connected group → H1–H4 → gate). Zero-warning bound above supports a trial, not a promise.

### Agreed by all four views

1. **Contact telemetry first** (PB0): `ShipAvoidanceCoordinator` logs hull contacts per planning tick (0.2 s) with both ids, states and the hold-row fields. Behaviour-neutral. Replaces the 5 s interpolation every number above rests on.
2. G1–G4 stay rejected.

## Matches 2026-12-15: First Exact Contact Data (agent-run, user request)

Two Opus subagents: one drove the Editor (Play Mode authorized by the user for this run), one audited. Key numbers rechecked by the session. No game code changed. Files: `%TEMP%/claude/s/899618464556/scratchpad/matches/` (`scenarios.json`, `*_audit.json`, `analysis/results.json`; scratch, not durable).

### Runs

- `Loading_20261215_102259`: spectator, Empire + Rebellion vs Republic + Separatist, all `AiUltraHard`, Medium map, 4×, 1,300 game seconds, no winner yet.
- `Loading_20261215_104111`: 13 human-commanded Empire ships, Large map, enemy AI frozen at runtime (`EnemyAiScheduler.UpdateState(BattleState.Paused)`), 4×. Scenarios S1–S9 on the `orderTime` clock.
- `Loading_20261215_102944`, `Loading_20261215_103507`: same scenarios with a live enemy; only S1–S3 usable (fleet destroyed).
- How to repeat: Play Mode → `SkirmishModel` from `MainMenuScope.Container` (`SelectSlotOccupant` / `SelectSlotFaction` / `SelectSlotTeam` / `SelectMapSize`) → `IGameFlow.StartBattle(model.CreateBattle())`; speed `BattleOrchestrator.ToggleSpeedUp()`; ships `ICheatService.ForceSpawnShipAtDefaultZone`; group orders `IPlayerUnitOrders.IssueMove(receivers, point, MovePace.Formation)` / `IssueAttackMove` (the HUD right-click path).

### Telemetry check

- Works end to end: both new files in every battle, ids exist in the order log, `orderTime` matches its clock. 0.2 % of contact rows miss on recompute (≤ 0.55 units, rounding).
- Exact vs the old 5 s method, spectator: 1,769 vs 1,816 pair-seconds (+2.6 %). The old method found every episode > 5 s, 65 % of episodes ≤ 2 s, and invented 21 (47 s). → yesterday's headline numbers stand.
- At 4× planning ticks are 0.21–0.27 s apart (median 0.25); 97 gaps > 0.4 s, max 1.34 s.
- Defects: `_avoidance_ships.csv` `time` = 0.00 for ships registered before the first tick (`orderTime` correct). `ship_hull_overlap.py` `contacts_block` / `short_episodes` use rows × median tick → 6.3 % low; `warnings()` counts a naming on the first-contact tick as "before" (2 episodes). Order log `start` rows write y = 0, heading 0 → `ship_seconds()` interpolates height from 0 for up to 6.5 s after spawn.

### Spectator match (1,769 pair-seconds, 249 episodes, 36.7 per 1,000 ship-seconds)

- State: both flying 59.5 %, one flying 27.0 %, both standing 13.6 %.
- Relation: same player, other order 55.0 %; mates off lanes 31.7 %; other player 10.6 %; mates on lanes 1.4 %.
- Both flying: same way 64.3 %, crossing 29.1 %, head-on 6.6 %.
- Episodes: median 3.6 s, p90 16.8 s, max 80.8 s. Episodes > 10 s: 53, with 64.8 % of pair-seconds. Deeper than half the smaller hull's half-width: 76.1 %.
- **Planner blind in half of flying contact:** Free/Free pairs = 48.7 % of both-flying contact; 7 % of those had a hold row within 1 s. The higher-priority ship is `Free` 82 % of the time.
- Warning: 220 of 249 episodes named before contact; median 3.7 s, p25 1.9 s; 57 episodes < 2 s. Never named: 24 episodes, 13.3 % of pair-seconds. Named episodes still made 1,407 s of overlap → naming does not prevent contact.
- Hold rows: 74.8 % are repeats without a new search; streak median 2.3 s, max 33.6 s.
- Same way, one ship named the other: the naming ship was ahead 150 s, behind 52 s; it was the lower-priority ship for 200 of 201 s.

### Height (spectator, exact data)

- Height already separates ships: every ship type flies one fixed height (80, 65, 38, −22, −68, −154, −241, −341, −520). Flat overlap 8,182 pair-seconds; 1,816 overlap in height (78 % already removed). 88 % of contact is between ships at the same height.
- Shift for the yielding ship (smaller hull, lower id): median 24.6 units, p90 70, max 110. Climb time at 31.75 units/s: median 0.8 s, p90 2.2 s.
- Cleared pair-seconds, climb starts one tick after first contact (zero warning): 81.3 % at 31.75 units/s, 68.8 % at 15, 53.3 % at 8.
- Climb starts at the planner's first naming: 97.1 % / 93.0 % / 81.8 %.
- Chains: 22 % of pair-seconds involve a ship touching 2+ others; the per-pair rule conflicts in 283 of 593 groups. A consistent assignment exists (bigger keeps height, smaller clears all): shifts median 49, p90 87, max 133.
- Blind spots: 19 of 249 shifted ships land in a hull at another height; no climb ramp, no return leg, no height limits; routes assumed unchanged.

### Scripted scenarios (`104111`)

- No contact: one ship alone, group straight, group past standing ships.
- Round an obstacle: 50.7 s. Crossing: 53.8 s. Destination where ships stand: 17.6 s. Re-order every 5 s: 7.5 s. Attack-move: 3.8 s. Head-on: 2.6 s.
- **Largest cause is inside one order, not crossing traffic:** ISDI 95 behind Gladiator 98, same order, no lanes, nearly one line (side offset 28–30 units, half-widths sum 76). ISDI `Free` at 20 units/s, Gladiator `Blocked` at 18 → the ISDI closes at 2 units/s and flies through (56 s in the obstacle scenario, 52.3 s of the 53.8 s in the crossing one; the crossing itself gave 1.5 s).
  - The Gladiator named the ISDI 2.4 s and 8.2 s before contact; its rebuild returned `ships=1/-/0/clear`.
  - Not traced in code: why the ISDI flies 20 inside an 18 pace (`ShipOrderPace` / `PaceCluster.TryGetSpeedCap` lag correction is the suspect).
- Obstacle scenario: the group split round the asteroids (3 ships east, the rest west); detour lines of the pair 53 units apart.
- Prep move: ISDI 103 flew through standing ISDI 95 at 93 units depth; its route note `ships=4/0/0/none` (no way round).

### What this changes

- Height trial: supported. 81 % with zero warning at the network's top climb rate; the rate matters (53 % at 8 units/s).
- New, cheaper cause to fix first or alongside: a faster ship of one order catching a mate ahead on the same line. No avoidance layer needed: pace or slot order.
- Speed planner: half of flying contact is between two ships it rated free. PB1/PB2 (priority swap, follow speed) cannot touch those.

## Same-Order Catch-Up: Cause And Fix (2026-12-15, user: "catch-up first")

### Cause (traced in code, confirmed in log `104111`)

1. `FormationLayout.CalculateCompactDestinations` gave slots by least total **distance**. For a group flying one way every assignment adds up to the same length: the swapped one won by 0.6 of 3,230 units (crossing scenario), 0.4–1.3 in the obstacle one. → who gets the front slot was arbitrary. ISDI 95 started 201 behind Gladiator 98 (33 to the side) and got the slot 251 ahead of the Gladiator's.
2. `PaceCluster.TryGetSpeedCap`: a member more than `LEAD_TOLERANCE` (150) behind the cluster's mean remaining distance is uncapped. The ISDI was 285–409 "behind" → flew its own 20; the cluster pace was 18 (Tector). Speed switches 18 → 20 exactly when its lag crosses 150.
3. Speed planning cannot help: the Gladiator is the lower-priority ship, capped at pace, in front.

### Fix (built, compiled 0 errors, Unity tests not run)

- Known pattern: CAPT (Turpin, Michael, Kumar 2014): assign by least total **squared** distance → no pair swaps its order.
- `FormationLayout`: cost `Length` → `SquaredLength` (one line). `MinimumCostAssignment` unchanged.
- Simulated before the change (straight flights at one pace, hull overlap pair-seconds): 16 logged group orders 380 → 214; 60 synthetic group moves 1,772 → 816 (orders with overlap 52 → 31).
- Trade-off: paths may now cross (0–3 per 8-ship order in the logged set; distance cost: 0). The simulation counts those crossings and still halves overlap. One logged order got worse (26 → 100 s).
- Tests (`FormationModelTests`, `Navigation`): `CalculateCompactDestinations_PathsNeverCross` → `…_ShipsKeepTheirOrder` (contract changed on purpose); new `…_RearShipOfAColumnKeepsTheRearSlot` (fails on the distance cost: 6,050.5 vs 6,051.4).
- Covers: move orders and every caller of the compact layout (`UnitOrderService.Compact`, `EnemySpawnZoneExit`, one-row attack-moves).

### Rerun on the fix (2026-12-15, agent-run, user-approved Play Mode)

- Same recipe as `104111`, same map (seed 1618723564), run twice: `Loading_20261215_110952`, `Loading_20261215_111550`. Spawn positions are random (`ForceSpawnShipAtDefaultZone`): mean 190 and 305 units off the morning's → group orders start from other shapes; not like for like. Run 1's driver died after the obstacle scenario and was resumed in the same battle.
- Contact pair-seconds, morning / run 1 / run 2 (recounted by the session, same script for all three):
  - Crossing: 53.8 / 5.0 / 6.0. ISDI–Gladiator pair in it: 52.3 / 0 / 0; the ISDI's slot is now behind the Gladiator's.
  - Destination on standing ships: 17.6 / 0 / 0. Head-on: 2.6 / 0 / 0. Prep move 2: 16.4 / 0 / 0.
  - Obstacle: 50.7 / 55.3 / 6.1. Straight group: 0 / 44.7 / 11.8. Prep move 1: 45.9 / 59.8 / 18.7.
  - Total of the nine scenarios: 135.9 / 107.1 / 39.0. → the target case is fixed; the total is inside run-to-run noise.
- Order swaps in move orders (pairs within 100 sideways, > 30 apart along): 39 → 5 and 7. Path crossings per order went up (0–1 → 1–4).
- What the remaining long episodes are:
  - Straight group, run 1, 44.7 s: Tector and Gladiator were **spawned touching** (128 apart, hull half-lengths 84 + 45) and flew on side by side at pace 18. Spawn artefact, not slots.
  - Prep move 1, run 1, 53.4 s: ISDI crosses the Tector's path at 16° and passes through it; ISDI 18–20, Tector 14.4 (= pace × `AHEAD_SLOWDOWN`). A shallow crossing plus the pace corrections: the trade-off of squared cost showing once.
  - Obstacle, run 1, 41.6 s: ISDII on a lane at 20, Gladiator of the same order off its lane at 18, converging sideways. Same cause as the morning's obstacle case, not slots.
- **New finding: the route planner moves ships off their assigned slot.** Order slot vs planned destination in run 2: head-on scenario ISDI moved 392 units, Gladiator 220, Tector (on the point) 203; obstacle scenario Gladiator 220, Tartan 162, VictoryI 142. Every pair that still breaks the squared rule involves such a moved ship or the ship on the point. Owner: `ShipNavigationService.TryPlanNear` (destination candidates). Not traced.

### Not covered

- Attack-move rows (`CalculateRowDestinations`) put the largest hulls in front by design → a capital behind a smaller mate still has to pass it.
- The uncapped catch-up itself (cause 2) is unchanged. Spectator `102259`: group mates flying one way = 22 % of contact; the rear mate is > 5 % faster in a third of that (7.6 % of all contact) → ceiling of a "no catch-up through a mate ahead" rule in `PaceCluster`.
- Obstacle scenario: the pair's detour lines sat 53 units apart (half-widths sum 76); neither ship was on a lane. Not traced.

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
  - 2026-12-14 battle 12:17: failed on overlap (13,032 pair-seconds, unchanged vs before SIPP). See `Battle 2026-12-14 12:17`.
- [x] User approved F0–F6 (2026-12-14: "do all the plan")
- [x] F0 overlap metric + cause split: `Tools/BattleAudit/ship_hull_overlap.py`; `plan` row `ships=` says why no detour
- [x] F1 no shared destination (`TowardOverSlots`, ships that ignore the map); `move:retry` backs off
- [x] F2 standing group mates are route blockers; flying mates time around each other outside T7 lanes
- [x] F3 combat stop (Attack-Move, Attack) and arrival only on a free spot
- [x] F4 tight wraps round parked hulls
- [x] F5a one rebuild per destination and blocker set
- [ ] F5b rebuild wraps the hulls the planner named — measured in battle 19:03 (61 % of rebuilds `clear`); now G3
- [x] ~~F6 detour limits~~ — dropped 2026-12-14: rejected ways round are `build` 75 %, `hit` 20 %; `long` 1 %, `deep` 3 %
- [ ] Run `Navigation`, `BattleInput`, `Ships` (on user request): F1–F5 tests were written, not run
- [x] User: one Editor AI battle ≥ 20 min → `ship_hull_overlap.py` (battle 19:03: 64.5 per 1,000, no target met)
- [x] User decides on G1–G4 (`Battle 2026-12-14 19:03`) → rejected 2026-12-14: G1 touches standing overlap only (10 %), G2–G4 patch the same planner. G1–G4 below on hold.
- [ ] User decides on the approach change: separate in height (`Approach Review 2026-12-14`; corrected in `Validation 2026-12-14 Night`: 51–72 % reach with zero warning, a trial, not a promise)
- [x] Contact telemetry per planning tick (PB0, agreed by all four views, behaviour-neutral) — built 2026-12-14 (user: "build telemetry - then commit"). Compiled 0 errors; Unity tests not run; Python audit tests 14/14.
  - New logs (Editor + development builds): `_avoidance_contacts.csv` (one row per 0.2 s tick per overlapping hull pair: both planner ids, both entity ids, pose, speed, state, order group, lane), `_avoidance_ships.csv` (planner id → entity id, hull size).
  - Added columns: `_avoidance_holds.csv` + `orderTime,entityId,repeat,rank`; `_avoidance.csv` + `orderTime,contacts`. `orderTime` = `Time.time` = the order log's first column → exact join, no clock or id guessing.
  - `IShipAvoidanceAgent.EntityId` (new); contact scan runs after `Replan`, outside `planMs` and the plan profiler marker.
  - `ship_hull_overlap.py`: `contacts` block (exact pair-seconds, episodes, state / mates-on-lanes / heading splits, short episodes, warning seconds, repeat share, legacy metric beside it); `planner.idSource` = `ships` | `holds` | `position`. Old logs give the old numbers (19:03: 64.5 per 1,000 unchanged).
  - Not in this step (PB0 extras): blocker ahead/behind/side per hold row, speed flown after a failure, `turning` cause.
- [x] One AI battle ≥ 20 min on the telemetry build + scripted move scenarios (agent-run 2026-12-15, user request) → `Matches 2026-12-15`. Spectator 36.7 per 1,000; height shift clears 81 % with zero warning at 31.75 units/s.
- [x] User decides: height trial and/or the same-order catch-up fix → both (2026-12-15): catch-up first (done), then the height trial plan → [[TODOs/Features/Ship_Height_Separation]]
- [x] Trace why a ship flies above its group's pace: lag correction uncaps a member > 150 behind the mean, and the slot picker had put it behind the mate it must pass → `Same-Order Catch-Up`
- [x] Slots by least total squared distance (CAPT) so no pair of one order swaps its order — built 2026-12-15, compiled, Unity tests not run
- [x] Rerun of the scripted scenarios on the fix (agent-run 2026-12-15, two battles): crossing scenario 53.8 → 5.0 / 6.0 pair-seconds, order swaps 39 → 5 / 7; total 135.9 → 107.1 / 39.0 (noisy: random spawn positions)
- [ ] User: battle check of group moves (rear ships keep rear slots; watch for crossing paths inside a group)
- [ ] Open: route planner moves ships off their assigned slot by up to 392 units in open space (`ShipNavigationService.TryPlanNear`)
- [ ] Open: ships spawned touching stay overlapped while they fly side by side at one pace
- [ ] Open: no catch-up through a mate ahead (`PaceCluster`, ceiling 7.6 % of spectator contact); attack-move rows force capitals past smaller mates; why the obstacle-scenario pair had no lanes
- [ ] Telemetry/tool defects: ships-file `time` 0 before the first tick; `contacts_block` real tick spacing; `warnings()` first-tick naming; order-log `start` rows y = 0
- [ ] G1 free-flying dreadnoughts take a free destination and stop spot
- [ ] G2 follow slower behind a ship flying the same way; rear ship of an overlapped pair slows
- [ ] G3 rebuild goes round what the planner named (= F5b)
- [ ] G4 plan cost back to p95 ≤ 2 ms
- [ ] Proposal, one session's view, not approved (`Point of View 2026-12-14 Evening`): user decides speed planning (PB) vs height separation (`Approach Review 2026-12-14`), and PB1 (capitals slow for a smaller ship ahead)
  - [ ] PB0 telemetry: repeat flag, priority rank, blocker ahead/behind/side; `turning` cause (useful under either approach)
  - [ ] PB1 failed pair swaps priority (PBS-lite) — only if speed planning stays
  - [ ] PB2 failure flies the follow speed behind a same-way hull — only if speed planning stays
  - [ ] PB5 facing turns avoid sweeping standing neighbours (if PB0 shows ≥ 10 %)
