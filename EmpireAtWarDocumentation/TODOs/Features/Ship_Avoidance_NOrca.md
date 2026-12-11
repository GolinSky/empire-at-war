---
category: Features
status: blocked
created: 2026-12-11
superseded_by: TODOs/Features/Ship_Speed_Planning_SIPP
---
# Ship Avoidance In Battle (N:ORCA library)

## Goal

- Flying ships avoid other ships on their own height layer, using the N:ORCA library as a black box.
- No avoidance solver of our own. Our code = one adapter + the hook that flies the library's answer.
- Replaces the stopped home-made layer of [[TODOs/Features/Ship_Height_Avoidance]].

## Status

- 2026-12-11: plan written on user request after the sandbox trial. **No battle code yet.**
- Trial evidence: `Assets/Sandbox/ShipAvoidance/` (scene, README), results table in [[TODOs/Features/Ship_Height_Avoidance]] → `Library Trial`.
- 2026-12-11: decisions answered (see `Open Decisions`). L0–L3 code done, compiles clean (`unity recompile`: 0 errors). **No tests run** (run on request).
  - L0: `ShipAvoidanceCoordinator.IsEnabled` and the cheat toggle default off.
  - L1: library in `Assets/ThirdParty/NOrca` (+ README); asmdefs player-enabled. **IL2CPP build not yet verified.**
  - L2: coordinator drives `ORCABundle<Agent>` (async `Schedule` / `TryComplete`); six solver files + `ShipAvoidanceJobTests` deleted; constructor no longer takes the obstacle provider (L5 brings it back); `_avoidance.csv` columns `steering,waiting`; service counters `AvoidanceSteering` / `AvoidanceWaiting`.
  - L2 deviation: `IsFlying` no longer needs speed > 0, and `CanBend` no longer needs the follower's `CanBend` (speed > `PIVOT_SPEED`). Why: a ship capped to 0 would drop out of avoidance, lose its cap and creep (rule 9).
  - L3: `ShipMovementTweenPlayer.SetAvoidanceVelocity` → bend (if ≥ 1° off the route aim and the follower accepts it) + speed cap; cap reset on new route / stop / brake; `avoid:bend|slow|clear` rows carry `speed=`. Follower unchanged. New test `SpeedCapOfZero_WaitsMidRoute_ThenGoesWhenTheCapLifts`.
- 2026-12-11 later: user battle with toggle on → ships spun (log `Loading_20261211_173649_ai_orders.csv`: Tector 77 / Imperator 75 head-on, avoid yaws ±50–179° at 1–2 u/s). Cause: holonomic answers flown by a forward-only hull (in-place turns, collision-branch back-out, pivot back to route, follower turn limit braking dodges to a crawl).
- L4 harness written: `ShipAvoidanceScenarioTests` (real follower + movement player + coordinator, ShipData values). **L4 = NO-GO** after 8 mapping variants; uncommitted. Best variant (steady one-side dodge, no in-place turns, 25 % steerage, contact = keep course): spin gone (in-place turn 0° everywhere), corvettes head-on clean, other heights identical; but ISD II vs Chimaera overlap 50.6 ship-s (off 15.7), Tector/Imperator from rest 400 apart stall forever, crossing corvettes overlap 22.0 (off 16.4). Follow-the-library variants (sandbox mapping): pairs arrive but spin 250–1070° in place.
- Kept fixes regardless of mapping: deterministic solve (complete next tick), keep-right 5° lean on the wanted velocity (exact head-on deadlock), follower turn limit off while dodging.
- 2026-12-11 evening (user retest: still rotating, Victory II circle too big, slowdowns with nothing near):
  - Measured: `NavigationRadius` ≈ hull half-length (Victory II 59 vs 50×30 half-extents; Recusant 66 vs 64×11). New baked `ShipData.HullHalfLength/HullHalfWidth` (`ShipHullHeightBaker`, heights restored to HEAD values — re-bake would change 5+ ships' HullBottom/Top, out of scope). Avoidance circle = (half-length + half-width)/2 (`ShipMoveModel.AvoidanceRadius`), also for contact.
  - Lean removed from the flown answer (was a 5° bend/clear wiggle: ISD II 117 bend/clear ×6 in 3 s, log `Loading_20261211_180534`).
  - Dodge floor = radius × turn rate (was 25 % of route speed). Steering ships judged by heading × route speed (column of same-way ships no longer dodges).
  - Scenario results now (avoidance on / off overlap ship-s): capitals head-on 5.3 / 11.2, Tector–Imperator from rest 8.2 arrive, crossing corvettes 7.9 / 9.0, across capital 3.6; in-place turn 0° everywhere; reversals 2–7. Tests still red on own strict asserts (overlap 0, reversals ≤ 3). Related tests green: follower 16, move model 9, rotation 15, navigation service 70, unit save 8.
- 2026-12-11 night (user: left-right wiggle, formation ships steering, rotate-then-move, wants debug circles and a planned-trajectory solution):
  - Formation wiggle cause (log `Loading_20261211_182222`): Xyston 295 + Titan 289 same layer, 275 apart in formation, circles 98 + 170 = 269 → always "touching" → push/release flicker. Circles cannot model long hulls side by side (needed ~175). Different-height ships correctly ignored (ISD II 68 away, spans −177…−130 vs −280…−203).
  - Debug cheat added: Debug → "Show avoidance circles" (`ShipAvoidanceDebugRings`, `IShipAvoidanceDebugView`, coordinator draws live each LateTick, host only). Avoidance ring colored by state, white = navigation radius.
  - Rotate-then-move: follower, not avoidance. `PursuitLookahead` from current speed → 8-unit carrot at rest → `TurnSpeedLimit` holds ISD at ~2 u/s for a 20° turn. Fix candidate: lookahead from route speed (touches all movement; Praetor circling history) — user decides.
  - Research (subagent): no ready library does space-time planning for non-holonomic agents at 200 agents. Recommended published combo: keep routes, plan speed along them with SIPP-IP (github PathPlanning/SIPP-IP, MIT, C++) against per-layer time-stamped hull reservations, prioritized (capitals first), side-lane fallback from the route planner. Rejected: CL-CBS / db-CBS (seconds for 10–20 agents), NH-ORCA (no code, still reactive), A* Pathfinding Project RVO / Agents Navigation sonar / NavMeshAgent (reactive, holonomic).
- Next (user decides): see chat 2026-12-11 — options were non-holonomic adapter work vs replacing the black-box rule.
- Earlier next: run L2/L3 tests (`ShipPursuitFollowerTests`, `ShipNavigationServiceTests`, `CheatServiceTests`, `CheatPresenterTests`, `DependencyDirectionTests`); IL2CPP build boots; then L4.

## Decision

- **Chosen:** N:ORCA (`com.nebukam.orca` commit `703ec43`), vendored, source unchanged. Every flying ship steers by it; standing ships are avoided and never move.
- **Why:** free; jobs + Burst; real hull-height exclusion; in the sandbox it cleared overlap in 5 of 6 scenarios, including ISD II vs Chimaera head-on (1 turn reversal each, +9 s), where the home-made solver flip-flopped.
- **Avoid:** another solver, rollout or scoring layer of our own; edits inside the library; a second mechanism (height shift) before the battle measurement asks for it.
- **Keep from the stopped layer (the shell):** `IShipAvoidanceAgent`, `ShipAvoidanceCoordinator` ownership in `ShipNavigationService`, the revision check, the cheat toggle, the `avoid:` and `_avoidance.csv` telemetry, `ShipPursuitFollower.SetBend` / `ClearBend`.
- **Remove (the brain):** `ShipAvoidanceJob`, `ShipAvoidanceRollout`, `ShipAvoidanceBatch`, `ShipAvoidanceInput`, `ShipAvoidanceObstacle`, `ShipAvoidanceResult`, `ShipAvoidanceJobTests`.

## What The Trial Did Not Prove

- The sandbox ships use a simple motion model, not `ShipPursuitFollower` (pivot below `PIVOT_SPEED`, turn speed limit, last-stretch rules).
- The sandbox asks the library 50 times a second; battle snapshots run every 0.2 s.
- The library has no route planning: 3 cruisers stopped for good in front of a line of standing ships.
- The library has no priority: every pair shares the dodge 50/50.
- Crossing groups weave: 82 turn reversals for 12 corvettes, worst ship 14.
- Player build: Windows uses IL2CPP; the library schedules its jobs through generic classes (`ParallelProcessor<T>`). Not built yet.

## Rules

### How the library is driven (adapter contract)

1. One `ORCABundle<Agent>`, plane XZ, owned by `ShipAvoidanceCoordinator`. Only that file names `Nebukam.*` types.
2. Per snapshot, per registered ship → its agent:
   - `pos` = (x, hull bottom, z); `height` = hull top − hull bottom, both from the live `NavigationHullSpan`.
   - `radius` = `NavigationRadius`. `velocity` = forward × current speed (the real one).
   - `prefVelocity` = direction to the follower's aim point × route speed. Standing ship → 0.
   - `maxSpeed` = route speed.
   - `timeHorizon` = `90 / RotationSpeed + RotationSpeed / TurnAcceleration` (seconds for a quarter turn from rest).
   - `neighborDist` = (own route speed + fastest ship) × `timeHorizon` + largest radius.
   - `maxNeighbors`: library default (15).
3. `navigationEnabled` = flying and `ShipAvoidanceState.CanBend` and the dev toggle. `CanBend` already excludes settle hops, arrival corrections, the last lookahead, pivot and brake.
4. `collisionEnabled` = false only for ships in hyperspace arrival or not placed.
5. Result → `SetAvoidanceVelocity(revision, velocity)`. A result equal to `prefVelocity` (the library returns it unchanged when nothing is in the way) → drop the bend and the speed cap.
6. Stale results: the existing revision check (new route, stop, brake).
7. Host only: ticked from the authority branch of `ShipNavigationService.LateTick`, as today. Clients follow keyframes. Nothing is saved.

### How the ship flies the answer

8. Heading: `ShipPursuitFollower.SetBend(direction of the safe velocity)`.
9. Speed: `ShipMovementTweenPlayer` passes `min(route speed, safe speed)` to `ShipPursuitFollower.Step`. The cap lives and dies with the revision, not with the bend: a ship told to wait stays slow even after the follower drops the bend below `PIVOT_SPEED`.
10. A pivoting or braking ship never yields (unchanged).

### Battle cases the library does not cover

11. **Target approach and stacked slots:** a ship stops steering by the library once it is within (own radius + that ship's radius) of a destination that lies inside another ship's circle on its layer. Stops then behave as today; `ShipSpacingJob` keeps separating standing ships.
12. **Map obstacles:** not given to the library (its obstacles ignore height). A safe heading that leaves the clear corridor (`ShipAvoidancePlanner.IsSegmentClear` over one look-ahead) → keep the route heading, apply the speed cap only.
13. **Stuck ship:** measured first (L6). Fix only if battles show it (L7).
14. **Priority:** none in v1. Option after L6: ship classes on `ORCALayer`s, big classes ignore smaller ones (library feature, no library edit).

## Important Values

- Look-ahead (`timeHorizon`): Tartan 2.5 s, Nebulon-B 4 s, Gladiator 8 s, ISD II 11 s, Praetor 20 s, Executor 32 s.
- Snapshot interval: 0.2 s today (`ShipAvoidanceCoordinator.SNAPSHOT_INTERVAL`). L4 compares 0.2 s with every frame and keeps the slower one if results match.
- Hull spans decide who meets: Tartan (76–83) never meets ISD II (−177 to −130).
- Baseline to beat (9 logs, flying ship overlapped, destinations ≥ 0.9 contact apart): 12.3–21.6 %, deep 4.3–9.6 %.
- Stopped layer for comparison: 279 bends, 53 blocked, ISD II 227 reversed its turn 26 times in one battle.

## Implementation

1. **L0 Stop the failed layer** (1 line)
   - `ShipAvoidanceCoordinator.IsEnabled` default → `false`. It is active by default in `main` today.
   - Verify: `unity recompile --json`.
2. **L1 Library into the build**
   - `unity command asset move`: `Assets/Sandbox/ShipAvoidance/NOrca` → `Assets/ThirdParty/NOrca` (GUIDs stay; the sandbox keeps working).
   - Library `.asmdef`s: drop `defineConstraints: UNITY_EDITOR`; `autoReferenced: true` on `Nebukam.ORCA`, `Nebukam.Common`, `Nebukam.JobAssist`.
   - The 4 left-out files stay out (`Static.cs`, `Singleton.cs`, `PrefabPool.cs`, `PoolablePrefab.cs`); README moves along.
   - Verify: recompile; **one Windows IL2CPP build boots to the menu** (Jenkins builds committed `main`). Build fails → stop, report.
3. **L2 Adapter: swap the solver**
   - `ShipAvoidanceCoordinator`: rules 1–7. `Register` → `NewAgent`, `Unregister` → `agents.Remove(agent, true)`, `Dispose` → bundle `Dispose`.
   - `IShipAvoidanceAgent.SetAvoidanceBend` → `SetAvoidanceVelocity(int revision, Vector3? velocity)`.
   - `ShipAvoidanceState`: drop fields only the old solver read (`YawRate`, `Acceleration`, `TravelLeft`, `LastSide`); keep `Revision`, `IsFlying`, `CanBend`, `Forward`, `Speed`, `RouteSpeed`, `TurnAcceleration`, `AimPoint`, `Destination`.
   - Delete the six solver files and `ShipAvoidanceJobTests` with `unity command asset delete`.
   - Telemetry: keep `_avoidance.csv`; columns `bends,blocked,saturated` → `steering,waiting` (ships with a changed heading / with a speed cap below `PIVOT_SPEED`).
   - Verify: recompile; `ShipNavigationServiceTests`, `CheatServiceTests`, `CheatPresenterTests`, `DependencyDirectionTests`.
4. **L3 Follower: fly the safe velocity** (rules 8–10)
   - `ShipMovementTweenPlayer`: `SetAvoidanceVelocity`, the speed cap, `avoid:` rows with the capped speed.
   - `ShipPursuitFollower`: no new state if the cap arrives as `maxSpeed`; bend rules unchanged.
   - Verify: recompile; `ShipPursuitFollowerTests` (4 bend tests stay green), new test "a capped ship waits, then goes when the cap lifts".
5. **L4 Scenario proof with the real follower — go / no-go 1, no battle needed**
   - New fixture `ShipAvoidanceScenarioTests` (`Navigation`): the 6 sandbox scenarios with real `ShipPursuitFollower`s on straight `ShipRoute`s, the L2 adapter, values read from the `ShipData` assets.
   - Asserts (relations, no pinned numbers): overlap with avoidance < without; no overlap in head-on, crossing, across-a-capital and capital head-on; every ship arrives in those; other-height pair flies exactly as with avoidance off.
   - Reports turn reversals per ship and the result at 0.2 s vs every frame.
   - **No-go:** capitals overlap, or a ship never arrives outside the standing-line scenario → stop, report to the user before L5.
6. **L5 Battle rules** (rules 11–12)
   - Rule 11 in `ShipAvoidanceCoordinator` (it has every ship's position, radius, span and destination).
   - Rule 12 with `ShipAvoidancePlanner.IsSegmentClear` and the contacts the coordinator already copies.
   - Telemetry: `avoid:stalled` when a flying ship stays below `PIVOT_SPEED` with a route speed above 0 for longer than its `timeHorizon`.
   - Verify: tests "destination inside a hull is reached", "no heading into an asteroid on the hull's layer".
   - Dev toggle default → on.
7. **L6 Battle — go / no-go 2 (user)**
   - Same seed and fleets, avoidance off vs on (cheat panel → Debug).
   - `Tools/BattleAudit/ship_overlap.py` → `Targets`; stalls; turn reversals per ship-minute; dreadnought heading rate; `battle_gates.py` (frame time p95 / p99, allocations).
8. **L7 Only what L6 asks for**
   - Many stalls → a stuck ship gets one re-plan with the standing ships in its way as route obstacles (`BuildNavigationContacts` already reads them; `ShipAvoidancePlanner.IsRelevant` drops them today). Check against [[TODOs/Bugs/Ship_Turn_Back_In_Combat]] first.
   - Capitals dodge small ships too much, or dreadnoughts turn more → rule 14.
   - Groups weave → lanes, step 4a-2 of [[TODOs/Refactoring/Unit_Behaviour_And_Group_Navigation]].
9. **L8 Close**
   - Guidance: library provenance and "only the coordinator names the library" → `Rules/CODE_RULES` or `Architecture` note; test category table unchanged (`Navigation`).
   - Old plan stays superseded; sandbox stays as the library trial.

## Targets (same metric, same seed, avoidance off vs on)

| Value | Now | After L6 |
|---|---|---|
| Flying overlapped, destinations ≥ 0.9 apart | 12.3–21.6 % | clearly lower; no-go if not |
| Flying deep overlap, same pairs | 4.3–9.6 % | lower |
| Ships stalled longer than their look-ahead | 0 (no avoidance) | reported; decides L7 |
| Turn reversals per ship-minute | baseline from the off run | reported; no ship flip-flops like ISD II 227 (26) |
| Dreadnought heading rate | baseline from the off run | not higher |
| Frame time p95 / p99, allocations | baseline from the off run | within gate |

## Edge Cases

- Ship attacks a battlecruiser whose navigation circle is wider than gun range → rule 11, else it never reaches its spot.
- Two ships ordered onto slots closer than their radii → rule 11 near the slots; on the way the library keeps them apart.
- Library slows a ship below `PIVOT_SPEED` → the follower drops the bend and may pivot to the route; the speed cap still holds (rule 9). L4 has a test for it.
- Ship stops mid-route by the cap → `AttackTargetState.RetryStalledMove` and group pace see a slow ship; watch for extra re-plans in L6.
- Squadrons are not registered: outside avoidance.
- Hyperspace arrival, spawn, restore from a save → no agent collision until placed; no bend, no cap.
- Anchored or ion-disabled ship → standing: avoided, never steers.
- Executor (radius 1,059, 3°/s): look-ahead 32 s, `neighborDist` ≈ 3,300. Only ships on its height meet it.
- More than 15 neighbours in range → the library keeps the nearest 15.
- Navigation circles are wider than long hulls → ships pass wider than the eye needs.

## Open Decisions (user)

Answered 2026-12-11: 1 → treat as MIT, proceed (no author issue); 2 → `Assets/ThirdParty/NOrca`; 3 → every flying ship.

1. **License:** `com.nebukam.job-assist` has no license text; `orca` and `common` carry MIT in file headers; all three `LICENSE.md` are empty. Recommended: ask the author in a GitHub issue now; block only the public release on the answer, not L0–L6.
2. **Where the library lives:** recommended `Assets/ThirdParty/NOrca` (pinned copy, no git fetch on Jenkins, unused files stay out). Other way: git URLs in `Packages/manifest.json` (then the two Play-start hook files come back).
3. **Who steers in v1:** recommended every flying ship (best sandbox result). Other way: capitals and larger hold their course.

## Files

- Move: `Assets/Sandbox/ShipAvoidance/NOrca/` → `Assets/ThirdParty/NOrca/`
- Changed: `Battle/Navigation/Avoidance/ShipAvoidanceCoordinator.cs`, `IShipAvoidanceAgent.cs`, `ShipAvoidanceState.cs`
- Deleted: `Battle/Navigation/Avoidance/ShipAvoidanceJob.cs`, `ShipAvoidanceRollout.cs`, `ShipAvoidanceBatch.cs`, `ShipAvoidanceInput.cs`, `ShipAvoidanceObstacle.cs`, `ShipAvoidanceResult.cs`; `Tests/Editor/Navigation/ShipAvoidanceJobTests.cs`
- Changed: `Battle/Entities/Ships/Movement/ShipMovementTweenPlayer.cs`, `ShipMoveComponent.cs`; `ShipPursuitFollower.cs` only if L3 needs it
- Unchanged: `ShipNavigationService.cs` (owner, tick, toggle), `ShipSpacing*`, `ShipDestinationRegistry`, `ShipRotationKinematics` (K0 stays)
- New test: `Tests/Editor/Navigation/ShipAvoidanceScenarioTests.cs`
- Diagram: `Logs/Diagrams/ship_avoidance_norca/` (gitignored)

## Tests

- Run only on user request, once per phase: `-TestName` for `ShipAvoidanceScenarioTests`, `ShipPursuitFollowerTests`, `ShipNavigationServiceTests`, `CheatServiceTests`, `CheatPresenterTests`, `DependencyDirectionTests`; category `Navigation` at the end of L5.
- `BattleScopeTickOrderSnapshotTests` unaffected: no VContainer registration changes.

## TODO

- [x] User: `Open Decisions` 1–3 (2026-12-11: treat as MIT; `Assets/ThirdParty/NOrca`; every flying ship).
- [x] L0 failed layer off by default.
- [ ] L1 library in `Assets/ThirdParty` ✓, IL2CPP build boots (open).
- [ ] L2 adapter, solver files deleted (code ✓, tests not run).
- [ ] L3 follower flies the safe velocity (code + test ✓, tests not run).
- [ ] L4 scenario tests → go / no-go 1.
- [ ] L5 battle rules, toggle on.
- [ ] L6 battle measurement (user) → go / no-go 2.
- [ ] L7 only what L6 asks for.
- [ ] L8 guidance, close.
