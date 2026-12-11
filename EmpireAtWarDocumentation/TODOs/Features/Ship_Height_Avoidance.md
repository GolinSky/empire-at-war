---
category: Features
status: blocked
created: 2026-12-11
---
# Ship Avoidance While Moving (trajectory first, height last)

## Goal

- Flying ships avoid other ships on their own height layer. Today nothing does.
- **Far away:** the ship bends its flight early (trajectory sampling, DWA-inspired).
- **Close, last resort:** the ship shifts its height past what the bend could not clear.
- A ship that stops on a taken spot stops at a free height.

> **SUPERSEDED 2026-12-11** by [[TODOs/Features/Ship_Avoidance_NOrca]] (N:ORCA library, user request). Not completed: the home-made solver failed in game. This note stays as evidence (logs, baseline, trial results). K0, A0, the agent shell and the telemetry are reused; H1–H4 are cancelled.

## STOPPED (user, 2026-12-11)

- **The approach failed in game. Stopped by the user. No further fixes to this code.**
- Verdict: the home-made trajectory sampling (DWA-inspired rollout + bend heading) does not work. Reinventing the wheel went wrong. Bending the steering of slow-turning ships does not dodge anything.
- User test 1 (log `Loading_20261211_161558`): ISD II vs Chimaera head-on.
  - Bend/clear flipped every 0.2 s (Munificent 145: 30+ flips in 10 s).
  - The ISD II crawled ~0.3 units per 0.2 s, moved 55 units sideways in 20 s, then met the Chimaera at 53 units apart (contact 165).
  - Ships turned in place and looped: bend → pivot → bend dropped → bend again.
- Fix attempt `a02971ad9` (smallest bend first, rollout at route speed, no bend below pivot speed) did not help.
- User test 2 (log `Loading_20261211_164043`):
  - ISD II 227: 24 avoid events, 26 turn reversals. The bend side flips right/left every 0.2–0.4 s (right 45° → left 22° → right 23° → left 67° → right 90° → left 45°), the hull crawls ~1 unit per snapshot.
  - At 158–161 s: 6 side flips in 3 s, ship nearly stationary (~3 units moved).
  - Battle total: 279 bends, 53 blocked.
- Root problem: a 10°/s, 5°/s² capital cannot change heading inside a 0.2 s decision loop; each new snapshot sees a different pose and picks another side. Every bend slows the hull for its turn, so it neither passes nor gets out of the way.
- Code state: K0–A2 committed (`6e500d2a3`, `a02971ad9`), **active by default**. Off switch: cheat panel → Debug → "Ship avoidance while moving". Decide: revert, or keep it off.
- Next: user chooses a different approach (proven library or design, not another home-made steering layer). H1–H4 cancelled with this approach.

## Library Trial: N:ORCA (2026-12-11, user request)

- User: ready-made solution only, free only. Checked: N:ORCA (fits: jobs + Burst, layers, height exclusion), RVO2 C# (2D only, no layers), RVO2-Unity (stale 2019), `NavMeshAgent` (needs Unity navmesh). Paid assets not checked further (user).
- Installed in `Assets/Sandbox/ShipAvoidance/NOrca/` (source unchanged, Editor-only assemblies, 4 unused helper files left out; details in the folder `README.md`). Compiles against Collections 6.4 / Burst 1.8.29 with 0 errors.
- Scene `Assets/Sandbox/ShipAvoidance/ShipAvoidanceSandbox.unity`: 6 scenarios, real values of Tartan, Nebulon-B, Gladiator, ISD II, Chimaera; ships fly forward only and turn at their real rate. Library = black box: position, velocity, wanted velocity in → safe velocity out.
- Headless run (50 Hz, no Play Mode), avoidance off → on:

| Scenario | Overlap ship-seconds | Time to arrive | Note |
|---|---|---|---|
| 2 corvettes head-on | 1.2 → 0 | 13.1 → 13.5 s | 1 turn reversal each |
| 6 × 6 corvettes crossing | 16.4 → 0 | 17.1 → 25.8 s | 82 turn reversals, worst ship 14 → weave |
| Group through 4 standing cruisers | 31.4 → 0 | 27.1 s → **3 cruisers never arrive** | they stop in front of gaps too narrow for them; the library does not route around |
| ISD II vs Chimaera head-on, capitals steer | 15.7 → 0 | 61.0 → 70.3 s | 1 turn reversal each; no flip-flop |
| ISD II vs Chimaera, capitals hold course | 15.7 → 15.7 | 61.0 s | nothing avoids |
| 4 Gladiators across a moving ISD II | 29.0 → 0 | 51.0 → 62.9 s | 8 reversals, worst ship 3 |
| Corvettes above an ISD II (other height) | 0 → 0 | 41.0 s | ignored, as wanted |

- Limits found: no per-ship priority (every pair shares 50/50); no route around a blocked line (needs the route planner); `job-assist` has no license text; last library commit 2024-07-30.
- Not verified: the battle route follower instead of the sandbox motion model; a 0.2 s decision interval; visuals in Play Mode (user check).
- 2026-12-11: user asked for the battle plan → [[TODOs/Features/Ship_Avoidance_NOrca]].

## Status

- Direction approved by the user 2026-12-11 (sampling first, height last, one solver, no hardcoded tuning values, tiers unchanged).
- **No code.** The user stopped implementation 2026-12-11: two external plan reviews had to go into the plan first. Five scaffold files started that day were deleted again.
- Plan revised 2026-12-11 from both reviews (see `Review Outcome`).
- 2026-12-11 (later): user said "read and execute" → K0, A0, A1, A2 implemented, uncommitted (see `Implementation Log`). Compile clean.
- Next: **A3 battle (user)**: same seed, avoidance on vs off (cheat Debug tab). H1–H4 wait for the A3 go and `Open Decisions` 2–4.

## Implementation Log (2026-12-11)

- **K0** `ShipRotationKinematics`: Burst-safe `CommitTurn`, `StepYawDegrees`, `TurnSpeedLimit`, `MoveTowards`, `PursuitLookahead` (lookahead constants moved here from `ShipPursuitFollower`). `StepYaw`, `GetRemainingYaw`, follower `TargetSpeed` and lookahead delegate. Behaviour-neutral: guard fixtures unchanged and green.
- **A0** `Tools/BattleAudit/ship_overlap.py` + `test_ship_overlap.py` (8 tests): reads ship spans from the `ShipData` / `*HeightTiersData` assets; uses live `y` when present. Reproduces the 12-11 13:20 `Evidence` row exactly (21.5 / 16.6 / 9.3 %, baseline 16.0 / 6.6 %). `_ai_orders.csv` gains a last column `y`.
- **A1** `Battle/Navigation/Avoidance/`: `IShipAvoidanceAgent`, `ShipAvoidanceState`, `ShipAvoidanceInput`, `ShipAvoidanceResult`, `ShipAvoidanceObstacle`, `ShipAvoidanceRollout`, `ShipAvoidanceJob` (Burst), `ShipAvoidanceBatch`, `ShipAvoidanceCoordinator`.
  - `ShipNavigationService` owns the coordinator like `_spacing` (constructor, `Register` / `Unregister`, authority `LateTick` before spacing, `Dispose`). No VContainer registration.
  - `ShipMoveComponent` implements `IShipAvoidanceAgent`; `ShipMovementTweenPlayer` holds the revision (new route, stop, brake) and the last side; `ShipPursuitFollower.SetBend` / `ClearBend`, bend dropped on `Follow`, `Brake`, `Clear`, pivot start and the last lookahead.
  - Work limits: `MAX_NEIGHBOURS` 16, `ROLLOUT_STEPS` 32, `MAX_OBSTACLES` 16 (more → bends blocked). Contact distance = 0.9 × (r1 + r2) (`MIN_PENETRATION_FRACTION`), same as the audit metric.
  - Telemetry: `_avoidance.csv` one row per snapshot (`flying,standing,flyingInContact,standingInContact,bends,blocked,saturated`); `avoid:bend side= yaw=` / `avoid:clear` movement rows in `_ai_orders.csv`.
  - Dev toggle: cheat panel → Debug → "Ship avoidance while moving" (`ShipNavigationService.IsAvoidanceEnabled`).
- **A2** map obstacles: non-ship `ObstacleContact`s copied per snapshot; a bend that enters one on the hull's layer is disqualified, the route steering never.
- User test 2026-12-11 16:15 (ISD II vs Chimaera head-on, log `Loading_20261211_161558`): bend/clear flip-flop every 0.2 s, ships spinning in place, no real dodge. Fixed same day (`a02971ad9`): bends tried smallest first (`BEND_SAMPLES` 4 shares of the largest), rollout starts at route speed, no bend below `PIVOT_SPEED`. Needs a user retest.
- Finding for A3: a hull already deep in an overlap leaves it soonest on its route — a 90° bend slows it (pursuit turn speed limit). Bends mostly act **before** contact. Expect gains on crossing / head-on / overtaking pairs, little on pairs already stacked.
- Tests (all run 2026-12-11): `ShipAvoidanceJobTests` 17/17 (head-on, crossing, overtaking, standing in the way, overlap keeps route, one yields, side kept, default right, destination not avoided, other layer, hyperspace, paused order, free route, obstacle one side, both sides blocked, rollout parity), `ShipPursuitFollowerTests` 14/14 (+4 bend), `ShipRotationKinematicsTests` 15/15, category `Navigation` 493/493, `Composition` 52/52, `CheatServiceTests` 6/6, `CheatPresenterTests` 6/6, `DependencyDirectionTests` 4/4, `test_ship_overlap.py` 8/8.
- `Ships` 717/719: 2 failures in `ForwardMainBatteryTests.SavedSeparatistForwardMountsConvergeAheadOfHull` (Providence 33 vs 17, Invincible 54 vs 26) — pin mount counts on prefabs changed by balance commits `b07569d6f` / `54c2c9f25`; not this work.

## What Exists (verified in source 2026-12-11)

- 8 class tiers, world Y: Deep −341, Lowest −241, Low −154, LowMid −68, Mid −22, HighMid 38, High 65, Highest 80 (`ShipHeightTiersData`, offset 50).
- `ShipHullSpan.Overlaps` → ships whose real hull spans miss ignore each other in the registry, spacing and obstacle filter.
- Routes drop every ship: `ShipNavigationService.BuildNavigationContacts`, `ShipAvoidancePlanner.IsRelevant = !IsShip`.
- `ShipSpacingJob.Execute` returns for `own.Moving` and skips `other.Moving` → flying ships are never separated.
- Movement chain: `ShipMoveComponent` → `ShipMovementTweenPlayer.TickRoute` → `ShipPursuitFollower.Step(deltaTime, maxSpeed, acceleration, rotationSpeed, turnAcceleration)`. The follower steers at an aim point one lookahead ahead on the route; `UpdateProgress` sets `Position.y = route point y`; at the route end it snaps `Position = end`.
- `ShipRotationKinematics` (`StepYaw`, `GetRemainingYaw`) is `Vector3` / `Quaternion` / `Mathf` code → not usable in a Burst job as it is.
- `ShipSpacingCoordinator`: snapshot each 0.2 s; results are consumed ≤ 32 per frame through `_consumeIndex`, and `TryCorrect` runs only when the plan queue is idle (`ShipNavigationService.LateTick`). A new snapshot waits until all results are consumed.
- `ShipSpacingJob` reads 3 × 3 cells of size 2 × largest radius.
- Map obstacles are circles with a height span: `ObstacleContact` (`Position`, `Radius`, `Bottom`, `Top`) from `IMapObstacleContactProvider.CopyContacts`.
- `ShipDestinationRegistry.Entry.HullSpan` is captured once at `Register` and used for the current position and both reservations.
- `AttackTargetState.UpdateMoveState`: against a battlecruiser or dreadnought whose navigation radius exceeds gun range, the approach point lies **inside** the target's navigation circle.
- `AttackTargetState.RetryStalledMove` and group pace react to a ship that stops mid-route.
- Order telemetry (`ShipOrderTelemetry`): X/Z only, `sample` rows every 5 s.

## Evidence (2026-12-11, 9 Editor AI battle logs)

- Metric: position every 1 s, interpolated between log rows (gap ≤ 6.5 s); radius = `ShipData.NavigationRadius`; pair overlaps when center distance < 0.9 × (r1 + r2) **and real hull spans overlap** (tier height, no live Y in the logs); deep = < 0.5.
- Scripts: session scratchpad `overlap_interp.py`, `dodge_sizes.py`, `slot_gaps.py` (temporary → A0 moves them into the repository).

| Log | Flying share | Standing overlapped | Flying overlapped | Flying deep | Flying vs flying | Flying vs standing | All ships |
|---|---|---|---|---|---|---|---|
| 12-09 22:35 | 66.4 % | 11.3 % | 17.8 % | 5.9 % | 14.9 % | 3.6 % | 15.7 % |
| 12-10 11:34 | 60.0 % | 15.9 % | 20.6 % | 7.8 % | 15.8 % | 6.4 % | 18.7 % |
| 12-10 13:41 | 52.6 % | 13.9 % | 18.7 % | 7.5 % | 12.4 % | 8.4 % | 16.4 % |
| 12-10 16:58 | 65.1 % | 17.3 % | 26.3 % | 12.4 % | 20.6 % | 8.8 % | 23.2 % |
| 12-10 17:11 | 64.4 % | 16.1 % | 17.0 % | 6.3 % | 11.2 % | 6.8 % | 16.7 % |
| 12-10 17:58 | 69.6 % | 17.9 % | 18.1 % | 6.7 % | 14.5 % | 4.3 % | 18.1 % |
| 12-10 18:14 | 66.8 % | 20.1 % | 18.2 % | 8.8 % | 13.9 % | 5.4 % | 18.9 % |
| 12-10 18:31 | 68.1 % | 20.8 % | 21.4 % | 9.8 % | 17.4 % | 7.2 % | 21.2 % |
| 12-11 13:20 (S0 + S1) | 48.9 % | 16.6 % | 21.5 % | 9.3 % | 16.5 % | 6.4 % | 19.0 % |

- **Destinations of flying pairs that overlap** (6 logs of 12-10, 35,185 pair-seconds, both flying, own layer), gap between the two destinations in contact distances (r1 + r2):

| Destination gap | Share | Meaning |
|---|---|---|
| < 0.9 | 24.5 % | the orders themselves stack the pair → avoidance cannot cure it (slots, S5) |
| 0.9–1.5 | 19.2 % | slots just apart; the pair overlaps on the way |
| 1.5–3 | 29.9 % | same |
| > 3 | 26.3 % | unrelated routes cross |

- **Like-for-like baseline** (flying ship overlapped by a partner whose destination is ≥ 0.9 contact away; a standing partner's destination is its position), 9 logs in table order: 15.7, 16.7, 14.9, 21.6, 12.3, 13.7, 14.3, 17.9, 16.0 %; deep 5.2, 6.0, 5.9, 9.6, 4.3, 4.7, 6.5, 7.8, 6.6 %. Script: scratchpad `baseline_avoidable.py`.
- Same player 72.6 %; same player flying side by side (heading < 30° apart) 47.5 % of all, of which slots ≥ 0.9 apart 36.6 %.
- Partner of the ship that would yield (85,900 cases): same tier 62,448, another tier 23,452 → tier levels do not describe real hulls.
- Height shift that would clear a pair, by tier of the yielding ship:

| Tier | Cases | Median | p90 | Max |
|---|---|---|---|---|
| Deep | 15,832 | 110 | 154 | 266 |
| Lowest | 16,512 | 18 | 81 | 132 |
| Low | 15,985 | 60 | 73 | 113 |
| LowMid | 10,811 | 37 | 43 | 50 |
| Mid | 632 | 27 | 45 | 50 |
| HighMid | 10,373 | 39 | 44 | 99 |
| High | 8,464 | 7 | 38 | 38 |
| Highest | 7,291 | 14 | 21 | 33 |

## Decision

- **Far layer: trajectory sampling, DWA-inspired.** A flying ship rolls its route steering and two bends forward with its own turn rate and acceleration and takes the motion with the least contact. The route stays.
  - Not full DWA: it does not prove each motion can brake to a stop in time; braking is not sampled in the first version (stall detectors, see `What Exists`).
  - One solver for every ship class; a Burst job with its own snapshot.
- **Close layer: height shift**, same job.
- Why: every tested motion is flyable; map obstacles and height are more clearance tests, not a second mechanism; both external algorithm reviews and both plan reviews support the direction.
- Not chosen: ORCA with a heading limit (home-made patch); one solver per class; packages (ProjectDawn, N:ORCA, A* Pathfinding Project RVO, `NavMeshAgent`); S6 following distance; route re-plans per pair ([[TODOs/Bugs/Ship_Turn_Back_In_Combat]]); pushing transforms; weighted scores (magic values).
- **Limit known before coding:** 24.5 % of overlapping flying pair-seconds have stacked destinations. Avoidance leaves them alone (rule 5). Their cure is slot spacing (S5 of the combat-stops plan, lanes 4a-2).

## Rules

### No magic values (user 2026-12-11)

- No tuning constants in code. Values derive from ship data (`NavigationRadius`, `HullBottom` / `HullTop`, speed, `RotationSpeed`, turn acceleration) or geometry.
- A real design choice is one field on a data asset, never a `const`.
- Reused from source: `ShipSpacingJob.MIN_PENETRATION_FRACTION`, `SEPARATION_MARGIN`, the 0.2 s snapshot.
- Allowed as named work limits (not behaviour): neighbours per ship, rollout samples per motion.

### Who yields (one rule, both layers)

1. A standing, anchored, pivoting or braking ship never yields.
2. A flying ship yields to a standing one.
3. Of two flying ships the smaller `NavigationRadius` yields; tie → later registration id. The other keeps its course.

### Far layer: prediction contract

4. Neighbours: only ships whose real hull spans overlap; ships in hyperspace arrival are ignored.
5. Not avoided: a ship whose contact circle contains this ship's destination (ordered there: hardpoint approach, stacked slots).
6. Not bent: settle hops, arrival corrections, the last lookahead before the destination.
7. Horizon for a contact distance `d` = `sqrt(2 × d / (routeSpeed × turnRate))` (side-step at full turn rate) + `turnRate / turnAcceleration` (spin-up) + one snapshot (result latency). Route speed, not current speed.
   - **Search horizon** per ship: `d` = own radius + largest radius in the snapshot (as the spacing grid sizes its cells) → known before any neighbour is found.
   - **Pair horizon:** `d` = r1 + r2, never longer than the search horizon; contact with that ship counts only inside it.
8. Route speed 0 (paused order) or turn rate 0 → the ship does not yield.
9. Neighbour search: ring by ring outward from the ship's own cell, up to `(own route speed + fastest ship) × search horizon + radii`. Never the fixed 3 × 3. Only ships that count as contact (rule 14) are kept → a capital keeps bigger flying ships and standing ships, not every small ship it reads.
10. Neighbour budget: **nearest first.** Rings fill it from the inside, so the farthest ships are dropped; a ring that overflows keeps its nearest. Overflow is counted in telemetry.
11. Motions tested: the route steering, and one bend per side = the heading a full-rate turn reaches within the horizon, never behind the beam. No half rate.
12. Rollout = the follower's own rules: yaw step with turn acceleration, speed limited by the turn, stop at the route's end. Verified against `ShipPursuitFollower` in a parity test.
13. Other ships are predicted on their current velocity until their own route ends, then standing. Errors are corrected at the next snapshot.
14. **Ranking = time in contact over the horizon, less is better.** A pair that already overlaps picks the motion that leaves the overlap soonest.
    - Contact counts only against ships this ship yields to (`Who yields`: standing ships, and flying ships it must give way to). A ship that yields to this one is never counted → no two-way dodging.
    - **Free** = zero contact time over the horizon. Ties: the side flown last, else away from the ship in the way, else right.
15. A bend is taken only if it has less contact than the route steering. Else nothing changes.
16. Map obstacles in hull span disqualify a bend, never the route steering (the route is trusted). Next to an obstacle bends are blocked → today's behaviour.
17. Stale results: a new route, stop, brake, pivot or re-registration drops the bend at once on the ship; a result is applied once, on the frame its job completes.

### Close layer: height

18. Height tiers are not changed. The shift is a temporary offset on the ship's own height, then back to 0.
19. Shift per side, computed separately: up = partner top − own bottom + `SEPARATION_MARGIN`; down = own top − partner bottom + `SEPARATION_MARGIN`. (Plain "overlap" is wrong when one hull span contains the other.)
20. Trigger: no planar motion is free (rule 14) and time to contact ≤ climb time (`shift / climb rate`) + one snapshot, or the hulls already overlap.
21. The whole climb and return must be free: every nearby ship's span and every map obstacle in the swept span (needs H2 first). Else the other side. Else no shift, counted.
22. No cap, no tier limit; an offset may pass another tier's level when that space is free.
23. Return to offset 0 when the two navigation circles no longer touch.
24. Stop at a taken spot: the ship stops where the order says at a free height. Reservations keep the ship's own-height span; a stop at height stores its span with the reservation. Every height taken → stop at own height as today, counted.

## Important Values

- Design value, data asset: climb rate (`ShipHeightTiersData`). Network limit: `EntityKeyframeCodec.ClimbRate` = sbyte × 0.25 → **max 31.75 units/s**.
- Deep tier at that limit: 110 units → 3.5 s, 266 → 8.4 s. Rule 20 then starts the climb that much earlier. No protocol bump planned; revisit after the height battle.
- Network Y = short × 0.25 (±8,191 units).
- Hull height (top − bottom): 1–374 units, median 35. Pivot up to 7.8 units off the hull's middle → use `HullBottom` / `HullTop`.
- Horizon examples (rule 7, without spin-up): 3°/s capital pair ≈ 20–30 s; 60°/s corvette pair ≈ 1–2 s.

## Implementation

1. **K0 Kinematics, behaviour-neutral**
   - `ShipRotationKinematics`: Burst-safe scalar core (`Unity.Mathematics`) for the yaw step, the committed-turn rule and the turn speed limit. `StepYaw` / `GetRemainingYaw` and the follower's `TargetSpeed` delegate to it. Not a full rewrite.
   - Guard: `ShipRotationKinematicsTests`, `ShipPursuitFollowerTests` must pass unchanged → **run them**.
2. **A0 Baseline**
   - `Tools/BattleAudit/ship_overlap.py` + test: `Evidence` tables, destination-gap table, like-for-like baseline (destinations ≥ 0.9 apart), sample counts per tier.
   - `sample` rows add live `y`.
   - Runs to compare use the same map seed and fleets; gates: frame time p95 / p99 and allocations (`Tools/BattleAudit/battle_gates.py`).
3. **A1 Far layer**
   - `ShipAvoidanceJob` (Burst), `ShipAvoidanceBatch`, `ShipAvoidanceCoordinator` in `Battle/Navigation`: own 0.2 s snapshot and own grid. Not `ShipSpacingCoordinator`: its results wait for the plan queue.
   - Ownership: `ShipNavigationService` owns the coordinator exactly like `_spacing`: creates it in its constructor, adds and removes ships in `Register` / `Unregister`, ticks it in `LateTick` on the authority, disposes it. No VContainer registration → `BattleScopeTickOrderSnapshotTests` stays unchanged.
   - `IShipAvoidanceAgent` in `Battle/Navigation` (the consumer owns the interface), implemented by `ShipMoveComponent`: flight state out, bend heading in.
   - `ShipMovementTweenPlayer` passes both ways; `ShipPursuitFollower` exposes route aim, lookahead, route end, remaining distance and steers to a bend heading until it is dropped.
   - Telemetry: `avoid:` rows on change (side, bend); counters: bends, blocked, saturated; **ships in contact per snapshot** (flying / standing, own layer) → the overlap metric at 0.2 s without log interpolation.
   - Dev toggle to run a battle with avoidance off.
4. **A2 Map obstacles** in the bend test (rule 16). Ships with A1.
5. **A3 Battle, go / no-go**: same seed with avoidance off and on; `Targets`; bends per ship per minute and repeated bends against one partner (weave).
   - Weave high in groups → lanes (4a-2) before more avoidance work.
6. **H1 Live height, no behaviour change**: follower Y = route Y + offset, kept through the end snap; `ShipMoveModel` offset; `NavigationHullSpan` live; registry: live span for the current position, own-height span for reservations.
7. **H2 Height band**: map obstacles for the swept span (`BuildNavigationContacts` drops contacts outside the current span), hazards `HazardFloor` / `HazardCeiling`.
8. **H3 Close-range height shift** (rules 18–23).
9. **H4 Stop at a free height** (rule 24).
10. **Tests** (`Navigation`): head-on; crossing; overtaking; standing ship in the way; already-overlapping pair separates; only one ship yields; side kept; destination inside a hull not avoided; rollout parity with the follower; no bend into an obstacle; new route drops the bend; span-inside-span shift; stop on a taken spot keeps height.
11. **Battle**: second measurement against `Targets`.

## Targets (same metric, same seed)

| Value | Now (9 logs) | After A1–A3 | After H1–H4 |
|---|---|---|---|
| Flying overlapped, destinations ≥ 0.9 apart | 12.3–21.6 % | lower; no-go if not | < 5 % |
| Flying deep, destinations ≥ 0.9 apart | 4.3–9.6 % | lower | < 2 % |
| Flying overlapped, all pairs (reference only) | 17.0–26.3 % | reported | reported |
| Standing overlapped | 11.3–20.8 % | — | < 5 % |
| Dreadnought heading rate, backward pivots | baseline from A0 | not higher | not higher |
| Frame time p95 / p99, allocations | baseline from A0 | within gate | within gate |

## Review Outcome (2026-12-11, two external plan reviews)

| Review point | Result |
|---|---|
| Already-overlapping pairs fail every candidate | Accepted → rule 14 (contact time) |
| Check formation offsets first | Accepted, measured: 24.5 % stacked destinations → rule 5, `Decision` limit, A3 weave gate |
| `ShipRotationKinematics` is not Burst code | Accepted → K0; scalar core only, not a rewrite |
| Horizon ignores turn spin-up | Accepted → rule 7 |
| Limit the horizon to the 3 × 3 grid | Changed: the search follows the horizon (rule 9); neighbours stop at their route end (rule 13) |
| Results trickle through `_consumeIndex` | Accepted, and worse in source (waits for the plan queue) → own coordinator; interface in `Battle/Navigation` per the consumer-owns rule |
| "Half and full turn rate" is a hidden constant | Accepted → rule 11, full rate only |
| Deep ships hit the climb cap | Accepted as a limit; no protocol bump now |
| Yield rule stated twice | Accepted → one section |
| A0 needs live Y, matched seeds, gates | Accepted → A0, A1 contact counter |
| Prediction contract (zero speed, coverage, capacity, stale results, parity) | Accepted → rules 7–17 |
| "DWA" overstated | Accepted → "DWA-inspired" |
| Height shift when one span contains the other | Accepted → rule 19 |
| Validate the whole climb; height band first | Accepted → rule 21, H2 before H3 |
| Stop reservations need their own height geometry; end snap | Accepted → rule 24, H1 |
| Diagram: batch, tween player, navigation service | Accepted → diagram redrawn |
| Third review: rules 7 and 9 depend on each other | Accepted → search horizon from own + largest radius; pair horizon inside it |
| Third review: budget may drop the nearest ship | Accepted → rule 10, nearest first, ring by ring |
| Third review: which ships count as contact | Accepted → rule 14, only ships this ship yields to |
| Third review: "free" undefined | Accepted → rule 14 |
| Third review: targets compare unlike numbers | Accepted, recomputed → like-for-like baseline 12.3–21.6 % |
| Third review: who owns and registers the coordinator | Accepted → A1 ownership line |

## Links To The Combat-Stops Plan

- [[TODOs/Bugs/Ship_Overlap_At_Combat_Stops]]: S1 gates reverted 2026-12-11; `CanStopHere` / `HasStopClearance` remain as `clear=0|1` telemetry. H4 needs its own height-aware test (review: the current one uses the registered span and a fly-on exception).
- S2 → covered by H4. S3, S4 → not needed if H4 measures clean. S5 attack slot arc → now also the cure for the 24.5 % stacked destinations. S6 → rejected.
- Lanes: step 4a-2 of [[TODOs/Refactoring/Unit_Behaviour_And_Group_Navigation]].

## Edge Cases

- Routes through one corridor: bend, return, bend again (weave) → A3 gate.
- Route steering is rolled as a straight aim; a curved route ahead can give a false contact → at worst an unneeded bend, corrected next snapshot.
- Slow turner meets slow turner head-on → the smaller finds no free motion → height.
- Bend at low speed more than 60° off the bow → the follower pivots in place → rule 1 drops the bend.
- Anchored or ion-disabled ship: standing, keeps its height offset.
- Hyperspace arrival, spawn, save restore → no bend, offset 0.
- Weapons, radar, vision measure in the plane; mounts limit yaw only.
- Squadrons are outside both layers.
- Online: the host decides; clients get position, heading and climb rate in keyframes.
- Navigation circles are larger than long hulls → more yielding than the eye needs; capsule hulls are a later option.

## Open Decisions (user)

1. Who implements, and when (coding stopped 2026-12-11).
2. Climb rate: one value in `ShipHeightTiersData`, or a field per ship?
3. May a standing ship keep a shifted height and drift back when the spot clears?
4. Height shift as a plain vertical slide, or pitch the hull a few degrees?

## Files

- New in `Assets/Scripts/Battle/Navigation/`: `ShipAvoidanceJob`, `ShipAvoidanceBatch`, `ShipAvoidanceCoordinator`, `IShipAvoidanceAgent`, input / result / obstacle / state structs
- Changed: `Battle/Navigation/Routes/ShipRotationKinematics.cs`, `ShipNavigationService.cs`, `ShipDestinationRegistry.cs`
- Changed: `Battle/Entities/Ships/Movement/ShipPursuitFollower.cs`, `ShipMovementTweenPlayer.cs`, `ShipMoveComponent.cs`, `ShipMoveModel.cs`, `IShipMovementDiagnostics.cs`
- Changed: `Battle/Entities/Ships/Orders/ShipOrderRunner.cs`, `Orders/Telemetry/ShipOrderTelemetry.cs` (telemetry)
- H4: `Battle/Entities/Ships/States/AttackMoveState.cs`, `AttackTargetState.cs`, `HuntState.cs`, `GuardState.cs`
- Read only: `Platform/Networking/EntityKeyframeCodec.cs`, `EntityMotion.cs`
- Diagram: `Logs/Diagrams/ship_avoidance_plan/` (gitignored)

## Sources

- Fox, Burgard, Thrun, "The Dynamic Window Approach to Collision Avoidance" (1997) — cited from memory, not re-read.
- Two external algorithm reviews and two external plan reviews pasted by the user 2026-12-11.
- [RVO2 Library](https://gamma.cs.unc.edu/RVO2/) — ORCA (replaced option).

## TODO

- [x] User: confirm the revised steps ("read and execute", 2026-12-11). Open: `Open Decisions` 2–4 (needed before H3).
- [x] K0 kinematics scalar core (guard fixtures green).
- [x] A0 baseline: script + test, live Y. Seeds and gates are run procedure for A3.
- [x] A1 far layer + A2 map obstacles (uncommitted).
- [x] Committed `6e500d2a3` (2026-12-11), together with the S1 revert (same files).
- [ ] A3 battle, go / no-go, weave gate.
- [ ] H1 live height. H2 height band. H3 height shift. H4 stop at a free height.
- [ ] Tests; second battle measurement.
