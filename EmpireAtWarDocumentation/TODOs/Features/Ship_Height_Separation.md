---
category: Features
status: in-progress
created: 2026-12-15
---
# Ship Height Separation (trial)

## Goal

- Two hulls that would overlap pass over or under each other: the smaller ship shifts its height, holds, returns.
- No turn, no speed change, no stop for it. Routes stay as planned.
- A trial behind a cheat toggle. The speed planner of [[TODOs/Features/Ship_Speed_Planning_SIPP]] stays until this passes its gate.

## Decision

- **Chosen:** vertical separation. Height offset per ship, decided on the host every planning tick from who meets whom.
- **Why:** it needs 1–3 s of lead, not 10–20 s; it survives re-orders; it works for flying and standing pairs. Measured on exact contact data (below).
- **Avoid:** a second steering layer (bend, ORCA: failed 2026-12-11); height baked into routes; removing speed planning before the gate.
- Replaces the cancelled H1–H4 of [[TODOs/Features/Ship_Height_Avoidance]] (rules 18–24 reused where they still fit).

## Evidence (spectator battle `Loading_20261215_102259`, exact contact log)

- Every ship type flies one fixed height: 80, 65, 38, −22, −68, −154, −241, −341, −520. That already removes 78 % of flat overlap.
- Overlap left: 1,769 pair-seconds, 36.7 per 1,000 ship-seconds. 88 % is between ships at the same height.
- By height pair: −154/−154 48 %, −68/−68 20 %, 38/38 9 %, 80/65 6 %, 65/38 6 %, 80/80 6 %.
- Shift the yielding ship needs: median 24.6 units, p90 70, max 110. In piles of 3+ (22 % of pair-seconds): median 49, p90 87, max 133.
- Pair-seconds cleared, climb starts one tick after first contact: 81.3 % at 31.75 units/s, 68.8 % at 15, 53.3 % at 8.
- Climb starts at the planner's first naming of the pair: 97.1 % / 93.0 % / 81.8 %.
- **The stack is dense.** Bands of neighbouring heights touch or overlap (gap −34 to +8 units). A shifted ship enters the next band → room is local only. 19 of 249 shifted ships would land in a hull of another height.
- Blind spots of these numbers: no climb ramp, no return leg, no height limits, routes assumed unchanged.

## Rules

### Who shifts

1. Standing, anchored, ion-disabled, pivoting or arriving (hyperspace) ships keep their height in the trial's first version (HS3). HS4 lets a standing ship keep an offset it already has.
2. Flying against standing → the flying ship shifts.
3. Two flying ships → the smaller `HullHalfLength` shifts; tie → the lower entity id. Never depends on planning order.
4. Pile of 3+ (connected by contact or predicted contact): larger hulls keep their height; each smaller ship clears every larger one it meets. One assignment per pile, checked as a whole before any ship moves.

### When

5. Trigger: the two hull boxes overlap now, or will within the lead time, on overlapping height spans. Prediction = the positions the reservation table already holds (`ShipReservationTable`), not a new model.
6. Lead time = shift ÷ climb rate + one planning tick. A pair seen later than that still shifts (late is better than never).
7. Hold until the boxes are apart in plan and no new contact with that ship lies inside the lead time.
8. Return to offset 0 only when the base-height box is free of every ship for the whole way back. Else hold. Count holds longer than 30 s.

### Where

9. Up shift = partner top − own bottom + margin; down shift = own top − partner bottom + margin (rule 19 of the old plan: plain "overlap" is wrong when one span contains the other).
10. Take the smaller shift whose **whole climb and hold** is free: every ship in plan reach on its live and reserved spans, every map obstacle in the swept band, the map's height limits.
11. Else the other side. Else no shift: the ship flies on as today, counted as unresolved.
12. The side is kept per pair until rule 8 releases it. No side change mid-pass.

### How it flies

13. The offset lives in `ShipMoveModel`, never in a route. Every route is built at base height.
14. Visible height = base height + offset. Level slide at the climb rate (no pitch) in the trial.
15. Hull span for ship-vs-ship checks = live span now; base span for where a ship will park; swept span (base ∪ target) for a reservation's window.
16. Host decides. Clients get Y and climb rate in keyframes as today. Nothing new is replicated.
17. Speed planning: a pair with a height assignment is skipped by the speed search both ways (as lane mates are). Everything else in it is unchanged. Toggle off → today's behaviour exactly.

## Important Values

- Climb rate: one value on `ShipHeightTiersData` (user decision 1). Network limit `EntityKeyframeCodec.CLIMB_STEP` 0.25 × sbyte → 31.75 units/s; above it clients lag behind.
- Margin: `SEPARATION_MARGIN` 2 units (the audits used 2). A data value if it needs tuning.
- Map limits (`MapGenerationSettings`): asteroid fields −150…110, hazards −651…180, planet ceiling −701, station height −40.
  - −241 ship climbing 130 → enters the field band. Executor, Mandator or Praetor (all −560 since 2026-12-24) diving 130 → reaches the planet ceiling.
- Planning tick at 4× speed: 0.21–0.27 s.

## What Reads Ship Height (code survey 2026-12-15, spot-checked)

### Must change

- `ShipPursuitFollower.UpdateProgress` (line 277) writes `Position.y` = route y every step; end snap (233) drops any offset.
- `ShipMovementTweenPlayer.TickRoute` (335) is the only per-frame Y writer, and only while a route exists → a standing ship cannot climb or return. `PlayPath` (273) seeds the follower from the transform (offset leaks in).
- Routes take y from the live transform: `ShipTangentRouteBuilder` (53, `waypoints[0].y`), `ShipRoutePlanner` straight case, `ShipGroupLane` (49, 52), `ShipNavigationService.PlanUnrestricted`, `ShipMoveComponent.Plan` (697, `destination.y = transform.position.y`). Ships re-plan every 0.5 s in pursuit → an offset in the transform gets baked into the next route.
- `ShipMoveComponent.NavigationHullSpan` reads the model (static). `ShipDestinationRegistry.Entry.HullSpan` is stored once at `Register`.
- `ShipAvoidanceCoordinator.Read` refreshes the span per tick, but each reservation carries one span for its whole window (`ShipReservation`, `ShipPlanReservation`, `ShipSpeedPlanKernel` span test).
- `ShipNavigationService.BuildNavigationContacts` / `IsAtHullHeight`: the only map-obstacle height filter, on the static span.
- `CollectShipBlockers`, `IsOnAnotherHull`: compare spans as of now only.

### Wrong under an offset unless handled

- `ShipMoveComponent` `Stop` / `Arrive` / `FinishArrival` store `transform.position` as destination; `ShipMoveModel.PositionsEqual` compares Y within 0.05 → duplicate orders re-plan.
- `PlayerOrderInputHandler.ReferencePosition`: projects the click on the plane at the ship's live Y → the order point shifts.
- `ShipSaveFacade` saves `transform.position`; restore resets to base height → a save taken mid-pass restores inside the other hull.
- `ShipMoveComponent.Tick` skips motion while ion-disabled → a stunned ship freezes mid-climb (rule 1 decides: it keeps its offset).
- `ShipNavigationCache` keeps one graph per contact set for the whole battle → a swept span must not create new sets (check the climb against contacts directly, HS2).
- Minor, 3-D distances: `HarmonicBombService` (207), `SquadronPilot.IsInAttackZone` (65–67), `AudioShipComponent` engine pitch (70).

### Works unchanged

- Weapons: planar range, no pitch or elevation limits; shots fly to live aim points; no physics hits.
- Vision, radar, fog: planar. Enemy AI: planar. Abilities: planar range.
- Squadrons: own height; hangar launch points are live transforms.
- Selection: live raycasts. Overlays, rings, plumes, wrecks follow the transform.
- Networking: `HostTickReplicator` samples the root transform; `EntityMotion.FromSamples` already derives `ClimbRate`; Y is a short × 0.25.

## Implementation (one commit per step; compile per step; tests on request)

1. **HS0 Telemetry and baseline** (contact log exists)
   - Contact rows: add `yA,offsetA,yB,offsetB`. `_avoidance.csv`: add `flatContacts` (boxes overlap at any height) → shows transit conflicts.
   - New `_avoidance_height.csv`: one row per assignment and release: time, `orderTime`, both entity ids, yielding ship, side, shift, lead at decision, outcome (`shifted | late | noSide | released | held`).
   - `ship_hull_overlap.py`: weight contact rows by the real tick spacing (today rows × median tick, 6.3 % low); `height` block (assignments, late share, unresolved, time off base height, shifts per ship-minute).
   - Baseline: one spectator battle and the nine scripted scenarios on a fixed seed with fixed spawn points (the cheat spawn scatters ships; add fixed positions to the scenario helper).
   - **Done 2026-12-15** (compiled 0 errors, Unity tests not run, Python tests 18/18):
     - Contact rows end with `yA,yB`; `_avoidance.csv` ends with `flatContacts`. Offset columns come with HS1 (no offset exists yet); the height log `_avoidance_height.csv` comes with HS3 (nothing would write it before).
     - `ship_hull_overlap.py`: a contact row lasts until the next planning tick (max 0.5 s); `heights` split, `flatPairSeconds`; a naming on the first contact tick is no warning; a ship registered before the first tick gives no clock reading.
     - Runner: `Tools/BattleAudit/Scenarios/` (`run_battle.sh`, `ScenarioRunner.cs`, `scenarios.json`, `spectator.json`, `contact_seconds.py`, `lineup.py`, README). Every ship is ordered alone to a fixed slot before a scenario; all line-ups ended exactly in place (0.0 units off) in both runs.
   - **Baseline (toggle does not exist yet = off), agent-run:**
     - Scripted, map seed 1618723564: `Loading_20261215_121023` / `121805`. Scenario total 33.8 / 49.7 pair-seconds (obstacle 22.5 / 29.9, crossing 11.1 / 19.4, prep move 19.1 / 19.1, head-on 0.2 / 0.4, the rest 0). Whole battle 267.4 / 245.1 pair-seconds = 12.7 / 11.4 per 1,000. Every contact is between ships of one height.
     - Spectator, seed −1914649481: `Loading_20261215_122552`: 2,081 pair-seconds, 45.5 per 1,000 (the morning battle on the same seed: 36.7 → battle-to-battle spread about ±10 %). 260 episodes; named before contact 232, median warning 3.9 s; repeats 70 % of hold rows.
     - Spectator heights: same height 1,935 pair-seconds, different heights 146 (7 %). Flat (any height) 9,580 → fixed heights remove 78 %.
   - Open: the crossing scenario starts from wherever the prep move stopped (90 s cap; 11 s vs 37 s CLI delay) → max 460 units apart between runs. Give it its own line-up before HS5.
2. **HS1 Live height, behaviour unchanged (offset stays 0)**
   - `ShipMoveModel`: `HeightOffset`, `CurrentHeight`. `ShipMoveComponent`: ticks the offset toward a target at the climb rate, with or without a route; writes Y = base + offset.
   - Follower and tween player work at base height; routes built at base height (5 sites above); stored destinations flattened to base; order point projected at base height.
   - `NavigationHullSpan` live, plus a base span. Registry: live span for the hull's current place, base span for its slots.
   - Verify: with offset 0 every route, plan row and contact count is unchanged in kind; `Navigation`, `Ships`, `BattleInput`, `GameFlow`, `Networking` (on request).
   - **Done 2026-12-15** (compiled 0 errors; Unity tests not run; no battle run on it yet):
     - Data: `ShipHeightTiersData.climbRate` (default 31.75, assets not edited) → `ShipData.ClimbRate` → `IShipMoveData.ClimbRate`.
     - `ShipMoveModel`: `HeightOffset`, `HeightOffsetTarget`, `CurrentHeight`, `SetHeightOffsetTarget`, `StepHeightOffset`. Nothing in the game sets a target yet (HS3 does); only tests call the setter.
     - Writer: `ShipMoveComponent.ApplyHeight` after the motion tick. Steps the offset unless ion-disabled or anchored; skipped while arriving and after release; writes the transform only when Y differs → no write at offset 0. Follower and tween player untouched.
     - Base height: route origin in `ShipRoutePlanner.Build`, `ShipNavigationService.PlanRoute` and `PlanUnrestricted` (covers the tangent builder, lanes, hull detours); `ShipMoveComponent.Plan` destination; every stored destination through `BasePosition` (6 sites).
     - `NavigationHullSpan` = current height + hull bottom/top. `NavigationHeight` stays base.
     - Orders: new `IOrderHeightFacade` (`ShipOrderFacade.OrderHeight` = base height); `PlayerOrderInputHandler.ReferencePosition` uses it. `IMoveFacade.WorldPosition` stays live: `ShipUiController.FocusEntityIfOffScreen` and `CinematicCamera` need the live Y.
     - Telemetry: contact rows end with `offsetA,offsetB`.
     - Tests added: `ShipMoveModelTests` (offset start, climb to target and back), `ShipNavigationServiceTests` (straight, path-graph and map-ignoring routes stay at base height with the hull 40 above), `ShipGroupLaneTests` (lane at base height), `ShipHeightTierTests` (climb rate > 0). Fakes of `IShipMoveData` updated (3).
   - **Battle check 2026-12-15** (`Loading_20261215_142304`, `Logs/BattleScenarios/hs1_check`, same scenarios and map seed as the baseline):
     - S1..S9 total 33.2 pair-seconds (baseline 33.8 / 49.7). Whole battle 261.1 pair-seconds over 21,579 ship-seconds = 12.1 per 1,000 (baseline 12.7 / 11.4).
     - Per step: obstacle 29.8 (22.5 / 29.9; same worst pair as run B, Tector–Gladiator 16.4 s), prep 19.0 (19.1 / 19.1), crossing 3.4 (11.1 / 19.4; start not fixed, see HS0 open item), head-on 0 (0.2 / 0.4), the rest 0.
     - All 1,219 contact rows: offset 0.0 on both ships; heights only tier values (−154, 80). `flatContacts ≥ contacts` on every tick. Console: 0 errors.
     - Line-ups: all in place. One ship 3.7 units off its slot (Raider 101, first line-up, random spawn start; baseline 0.0 everywhere). Within the 5-unit tolerance; cause not traced.
   - Moved to HS2: the registry's live span (matters only once offsets exist).
   - **For HS3:** online clients also run `ShipMoveComponent.Tick`; their models keep offset 0 while the host's keyframes carry the real Y → the writer must be host-only before any offset is set, or it snaps clients to base height every frame. The component has no host/client flag today.
3. **HS2 Height-aware checks**
   - `ShipDestinationRegistry`: live span for the hull's current place, base span for its slots (span is stored once at `Register` today).
   - Reservations carry the swept span of their window. `CollectShipBlockers` / `IsOnAnotherHull`: base span for predicted and parked places.
   - Climb check: the ship's box against `ObstacleContact` bottom/top in the swept band and the map limits. No new nav graphs.
   - Verify: unit tests for span-inside-span, a field above a −241 ship, the planet ceiling under a Mandator.
   - **Done 2026-12-15** (compiled 0 errors, 0 warnings; Unity tests not run; no battle run on it). With offset 0 all three spans are equal → behaviour unchanged.
     - Three spans. Live: `IShipNavigationAgent.NavigationHullSpan`. Base: new `NavigationBaseHullSpan`. Swept: new `IShipAvoidanceAgent.SweptHullSpan` = min/max over base, current and target height + hull bottom/top (wider than the planned base ∪ target: also covers a shifted ship on its way back). `ShipHullSpan.Union` added.
     - `ShipDestinationRegistry.Register(position, radius, Func<ShipHullSpan> currentHullSpan, baseHullSpan, slot)`. Other ship's current place → its live span; its active and pending slots → its base span (also in the spatial index: `SpatialPoint.HullSpan`). Asking ship: a slot (`HasClearance(id, …)`) → base span; stop where it flies (`HasStopClearance`) → base ∪ live.
     - `ShipNavigationService`: `PlanRoute` filters map obstacles by the base span (an offset never makes a new contact set or nav graph); `CollectShipBlockers` and `IsOnAnotherHull` compare base spans on both sides.
     - `ShipAvoidanceCoordinator`: `Entry.Span` = swept span → reservations, search request, planning band and grid, `NearbyKey`, `IsDue`. New `Entry.LiveSpan` → contact telemetry only. `ShipReservation`, `ShipPlanReservation` and the Burst kernel unchanged.
     - New `ShipClimbCheck.IsClear` (`Battle/Navigation/Avoidance`): hull box at one place, or anywhere on a route stretch, over a swept span → false when the span reaches the floor or a non-ship `ObstacleContact` in the band touches the box (`ShipHullBox.OverlapsDisc`, new). No caller in the game until HS3; `floor` is a parameter.
     - Tests added: `ShipClimbCheckTests` (6), `ShipDestinationRegistryTests` (lifted flying hull, slot at base height, span inside span; 25 `Register` calls updated), `ShipNavigationServiceTests` (obstacles by base span), `ShipBlockerRouteTests` (lifted parked hull still blocks). Fakes updated (5). Not added: swept-span crossing test in `ShipAvoidanceScenarioTests` (the fixture flies real ship data and cannot set an offset).
   - **For HS3 (found while building):**
     - Wire the climb check: `floor` = `MapGenerationSettings.PlanetSurfaceCeiling`; obstacles = the raw provider contacts (`_mapObstacleContacts` is already filtered to the base span). Ships with `IgnoresMapObstacles` skip the obstacle part.
     - The climb check sees no hazards (`_hazards.Sources` are not contacts; band −651…180). Decide whether a hazard band blocks a climb.
     - `ShipDestinationRegistry.Version` / `ReservationVersion` change with positions and slots only → a live-span change alone wakes no cached stationary plan and no failed spacing work.
     - One swept span covers the whole window → a yielding ship still conflicts with its partner in the speed search until it is back at base height. Rule 17 (skip assigned pairs) is required, not optional.
     - `HasStopClearance` checks every height between base and live (HS4 may want only the two spans).
     - `ShipRerouteWatch` (T6) has no height filter at all (older than this plan).
4. **HS3 Assignment (the behaviour), cheat toggle, default off**
   - New plain class in `Battle/Navigation/Avoidance`, owned by `ShipAvoidanceCoordinator`: builds piles from contacts and predicted contacts, applies rules 1–12, sets offset targets through `IShipAvoidanceAgent`.
   - Speed search skips assigned pairs (rule 17).
   - **Done 2026-12-15** (compiled 0 errors, 0 warnings; Unity tests not run; no battle run on it). Toggle off = default: one bool check per planning tick, nothing else runs.
     - **Toggle:** cheat panel "Ships pass over or under each other (height separation trial)" → `ICheatService.SetShipHeightSeparation` → `ShipNavigationService.IsHeightSeparationEnabled` → `ShipAvoidanceCoordinator.IsHeightSeparationEnabled`. Turned off → every shifted ship gets target 0 once.
     - **Host-only writer:** `ShipMoveComponent.ApplyHeight` returns before touching the transform when the offset is 0 before and after the step. Only the host's coordinator sets a target → clients keep following keyframes. No session code.
     - **`ShipHeightSeparation`** (`Battle/Navigation/Avoidance`, plain class, no allocations after warm-up; inputs `ShipHeightSeparationShip`, outputs `ShipHeightSeparationResult` + `ShipHeightOutcome`). Called at the end of `Replan()` (inside `planMs`), after every ship has this tick's profile.
       - No per-pair state: a ship keeps only its own target (`Entry.HeightTarget`, the coordinator is the only writer).
       - Prediction: each ship's hull along its speed profile, sampled every 0.4 s, stretched by half a sample of flight; a ship without a profile stands. `tc` = first time two hulls meet (0 = now).
       - Order: ships that cannot yield (not planning) are fixed; flying ships from the longest hull down (tie → higher entity id first, so the lower id yields); each decides against all decided before it.
       - Blocker of Y: a decided ship whose planned span (base ∪ live ∪ target) overlaps Y's column (base ∪ base at target) with `tc ≤ lead`; `lead = min(up, down) ÷ climb rate + 0.2 s`. While Y is shifted the limit is the horizon `H = (own thickness + thickest hull + margin) ÷ climb rate + 0.2 s` (hysteresis).
       - New shift: up = highest blocker top − own base bottom + 2; down = own base top − lowest blocker bottom + 2. A side is free when the newly entered heights hold no other ship within `H`, `ShipClimbCheck` passes on the route stretch flown within `H`, and the hull stays above the floor. Smaller free side; equal → up; none → `noSide`, no shift.
       - Shifted: side kept, target never shrinks, grows only into free heights. No blocker left → back to 0 when no ship is in the column within the way-back time, else `held`.
     - **Rule 17:** a shifted ship's planning span is its base span at the target height (`Read`), so the existing span test skips the pair in the speed search both ways. No change in `ShipReservationTable`, `ShipPlanReservation` or the Burst kernel.
     - **Floor:** `IMapObstacleContactProvider.FloorHeight` = `MapGenerationSettings.PlanetSurfaceCeiling` (provider registered only in `BattleScope`, settings registered there too). Obstacles: the raw provider contacts, copied once per tick. Ships with `IgnoresMapObstacles` check the floor only. Hazards do not block a climb (decision).
     - **Telemetry:** `_avoidance_height.csv` `time,orderTime,shipId,entityId,partnerId,partnerEntityId,side,shift,lead,outcome,seconds`; outcomes `shifted | late | extended | noSide | held | released`, one row per transition. `ship_hull_overlap.py` → `height` block (assignments, late and unresolved share, shift, lead, time off base, open at end, per ship-minute); Python tests 23/23.
     - **Tests added (not run):** `ShipHeightSeparationTests` (16 methods: head-on, equal hulls, flying vs standing, two standing, late, lead time, smaller side, side taken, no side, obstacle band, floor, pile of three, side kept and extended, return, held, span inside span, stopped while shifted); `ShipBlockerRouteTests.HeadOnPair_HeightSeparation_OnlyWhenOn_OnlyTheSmallerShifts` (coordinator, off and on). Fakes updated: 9 obstacle providers, 3 avoidance agents, 2 cheat fakes.
     - **Changed from the brief:** a side's free check looks only at the heights the climb newly enters (a ship already at Y's own height meets it with or without the climb; checking the whole span made every pile `noSide`).
   - **First look 2026-12-15, spectator, seed −1914649481, 4 AiUltraHard, 1,300 game s** (`Logs/BattleScenarios/hs3_spectator_off | on1 | on2`; runner switch `battle.heightSeparation`, `spectator_height.json`):

     | Value | Off `191323` | On `191925` | On `192536` |
     |---|---|---|---|
     | Contact pair-seconds per 1,000 ship-seconds | 39.0 | 7.6 | 2.8 |
     | Contact pair-seconds | 1,874 | 390 | 140 |
     | Both flying | 1,026 | 66 | 62 |
     | One flying | 496 | 68 | 49 |
     | Both standing (HS4 scope) | 353 | 256 | 29 |
     | Between different base heights | 380 | 128 | 100 |
     | Episodes, median length | 252, 3.6 s | 124, 0.8 s | 98, 0.7 s |
     | Shifts (late share) | — | 407 (12.5 %) | 330 (10.6 %) |
     | Unresolved (`noSide`) share | — | 9.2 % | 8.1 % |
     | Shift median / p90 / max | — | 30 / 60 / 129 | 27 / 70 / 259 |
     | Warning before contact, median / p90 | — | 0.4 / 1.2 s | 0.4 / 1.6 s |
     | Time off base, median / p90 / max | — | 4.5 / 16 / 67 s | 5.0 / 23 / 178 s |
     | Ships off base > 30 s | — | 15 | 21 |
     | Plan cost `planMs` p50 / p95 | 0.73 / 2.60 | 1.71 / 4.57 | 1.72 / 3.90 |
     | Failed speed searches, share of planning ship-ticks | 1.5 % | 0.9 % | 0.7 % |

     - Off matches the morning baseline (36.7, 45.5) → HS1–HS3 change nothing with the toggle off. Console: 0 errors in all three.
     - Gate so far: overlap < 15 ✓ (both), different-height contact not higher ✓, unresolved < 10 % ✓ (close), **plan cost ≤ 2 ms ✗** (the height pass adds about 1 ms median, 1.3–2 ms at p95).
     - Open after this look: plan cost (pair reject per yielding ship, samples); one shift of 259 units and one ship 178 s off base (pile + extend); user has not looked at it in game.
   - **Known limits to watch in HS5:**
     - A thicker ship of the same height within `H` that is not yet a blocker makes both sides "not free" → `noSide`. Lever if the unresolved share is high: clear it too instead of refusing.
     - A shifted ship that meets a new larger ship at its shifted height climbs further on the same side; it does not go back to a free base height.
     - The yielding ship's reservation sits at the target height from the first tick → the speed search ignores the pair while the hull still climbs (first 1–2 s of overlap accepted).
     - Cost: one cheap pair reject per yielding ship against every ship, plus about `H ÷ 0.4 s` samples per near ship → check `planMs` p95 against the 2 ms gate.
     - A stunned or anchored ship that still counts as flying can get a target it cannot fly to.
     - `held` rows can repeat when a ship alternates between blocked and held.
   - Verify: scenario tests in `ShipAvoidanceScenarioTests` (head-on, crossing, overtaking, standing ship in the way, pile of three, already-overlapping pair separates, only one ship shifts, side kept, no shift into a field, return when clear).
5. **HS4 Standing ships and saves**
   - A ship that stops under or over another keeps its offset; a ship stopping on a taken spot stops at a free height (old rule 24); return when the base place is free.
   - Save and restore the offset.
6. **HS5 Trial battles**
   - Same seed and fixed spawns, toggle off vs on: scripted scenarios ×3 each, spectator ×2 each (agent-run needs the user's go each time).
   - User looks at it in game: the slide, the stack, the camera.
7. **HS6 Decide**: keep, tune the climb rate, or drop. Only on keep: remove the speed search, its free-flight fallback and the rebuild-on-failure in a follow-up plan.

## Gate (HS5, exact contact metric, same seed)

| Value | Off (baseline) | On, required |
|---|---|---|
| Overlap pair-seconds per 1,000 ship-seconds, spectator | 36.7 and 45.5 (two battles, one seed) | < 15 |
| Scripted scenarios, total pair-seconds | 33.8 and 49.7 (fixed line-ups) | < 20 |
| Contact between ships of different heights, spectator | 146 pair-seconds (7 % of contact) | not higher |
| Plan cost p95 | 2.78 ms (2026-12-14) | ≤ 2 ms |
| Unresolved pairs (rule 11) | — | < 10 % of assignments |
| Ships off base height > 30 s | — | reported |
| Avoidance stops, arrival time | 0, baseline | 0, not worse |

## Edge Cases

- One span contains the other → rule 9 gives both shifts; never use the overlap depth.
- Yielding ship gets a new route mid-pass → offset and side stay (they live outside the route).
- Larger ship of a pair is destroyed or leaves → rule 8 releases.
- Ship reaches its destination while offset → stops at the offset (HS4); before HS4 it returns on arrival if free, else stays.
- Ion-disabled or anchored mid-climb → keeps its current offset, no further climb.
- Hyperspace arrival, spawn, restore → offset 0 (restore: saved offset from HS4 on).
- Pile where no assignment clears everything → shift what can be shifted, count the rest.
- Client: climb above 31.75 units/s clamps; dead reckoning resends at 2 units drift at the end of a climb.
- Player clicks while ships are offset → order point at base height (HS1).

## Risks To Check At Runtime

- Dense stack: 48 % of overlap is on −154 (hulls 51–108 thick); its neighbours are −68 (15 ship types) and −241. Local room may be scarcer in a big melee than the 92 % measured.
- Weapon arcs on tilted mounts with a target steeply above or below.
- Speed planning when a span changes between ticks (repeat key, stagger, bands).
- Look: capitals sliding 50–130 units; fog hole, dust and hazard visuals above 180; cinematic camera.

## Decisions (user, 2026-12-15: "Yes, start step 1")

1. Climb rate for the trial: 31.75 units/s (network limit; 81 % cleared with zero warning, 53 % at 8).
2. Level slide, no pitch, for the trial.
3. A standing ship may keep a shifted height until the place under it clears (HS4).
4. No cap on the offset beyond the map limits (measured need: max 133).

## Files

- Change: `Battle/Entities/Ships/Movement/{ShipMoveModel, ShipMoveComponent, ShipPursuitFollower, ShipMovementTweenPlayer}.cs`, `Battle/Entities/Ships/Facades/ShipSaveFacade.cs`
- Change: `Battle/Navigation/{ShipNavigationService, ShipDestinationRegistry}.cs`, `Routes/{ShipTangentRouteBuilder, ShipRoutePlanner, ShipGroupLane}.cs`, `Avoidance/{ShipAvoidanceCoordinator, IShipAvoidanceAgent}.cs`, `SpeedPlanning/{ShipReservation, ShipReservationTable, ShipPlanReservation, ShipSpeedPlanBatch, ShipSpeedPlanKernel}.cs`
- Change: `Battle/Orders/PlayerOrderInputHandler.cs`; data `ShipHeightTiersData` (climb rate); cheat toggle (`Services/Cheats`)
- New: the assignment class in `Battle/Navigation/Avoidance/`
- Read only: `Platform/Networking/{EntityKeyframeCodec, EntityMotion, HostTickReplicator}.cs`
- Tools: `Tools/BattleAudit/ship_hull_overlap.py` (+ test, README)

## Tests To Review Or Add

- Fakes of `IShipNavigationAgent` / `IShipAvoidanceAgent`: `ShipAvoidanceScenarioTests`, `ShipBlockerRouteTests`, `ShipGroupLaneTests`, `ShipNavigationServiceTests`, `EnemyUnitCommanderTests`.
- Span behaviour: `ShipDestinationRegistryTests`, `ShipNavigationServiceTests`, `ShipPlanningGridTests`, `ShipSpeedPlannerTests`, `ShipSpeedPlanJobTests`.
- Route and Y: `ShipNavMeshTests`, `ShipPursuitFollowerTests`, `RealEntityCompositionTests`, `UnitSaveTests`.
- Climb replication: `NetworkTickReplicationTests`. Order projection: `PlayerOrderInputHandlerTests`.
- Data invariants that hold for base height only: `AsteroidFieldHeightTests`, `HazardHeightTests`, `ShipHeightTierTests`.

## TODO

- [x] User decides 1–4 and gives the go for HS0 (2026-12-15: all four recommended defaults accepted)
- [x] HS0 telemetry columns, tool fixes, scenario runner with fixed line-ups, baseline (2026-12-15; height log moved to HS3, offset columns to HS1)
- [ ] Before HS5: own line-up for the crossing scenario
- [x] HS1 live height with offset 0 (2026-12-15: built, compiled, Unity tests not run; registry span moved to HS2)
- [x] After HS1: one scripted run, contact numbers inside the baseline range, offsets all 0 (2026-12-15)
- [ ] HS1 Unity tests: `Navigation`, `Ships`, `BattleInput`, `GameFlow` on request
- [x] HS3 precondition: height writer host-only (2026-12-15: the writer does nothing unless the ship is shifted)
- [x] HS2 height-aware checks (2026-12-15: built, compiled, Unity tests not run)
- [ ] HS2 Unity tests: `Navigation` (and `EnemyAi`, fake only) on request
- [x] HS3 assignment behind the cheat toggle (2026-12-15: built, compiled, Unity tests not run, no battle run)
- [ ] HS3 Unity tests on request: `-TestName ShipHeightSeparationTests`, `ShipBlockerRouteTests`, `CheatPresenterTests`; then `Navigation`, `EnemyAi`
- [x] After HS3: spectator first look, 1 off + 2 on (2026-12-15: 39.0 → 7.6 and 2.8 per 1,000; runner switch added)
- [ ] Plan cost of the height pass: 3.9–4.6 ms p95 against the 2 ms gate
- [ ] Scripted scenarios with the toggle on (fixed line-ups; Play Mode: user's go)
- [ ] HS4 standing ships, stop at a free height, save/restore
- [ ] HS5 trial battles against the gate; user looks at it in game
- [ ] HS6 keep, tune or drop; follow-up plan for removing the speed search only on keep
