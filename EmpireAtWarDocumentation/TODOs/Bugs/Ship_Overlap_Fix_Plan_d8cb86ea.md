---
category: Bugs
status: superseded
created: 2026-12-22
agent: d8cb86ea
superseded_by: TODOs/Bugs/Ship_Overlap_Fix_Plan
---
# Ship Overlap Fix Plan (agent d8cb86ea)

> **Superseded 2026-12-22** by [[TODOs/Bugs/Ship_Overlap_Fix_Plan]] (combined, verified). Kept as evidence; corrections to this note are listed there.

> One of two parallel audits of the same prompt. The other: [[TODOs/Bugs/Ship_Overlap_Fix_Plan_545483ad]] (steps `Q1–Q7`), not read before this one was written. Steps here are `X1–X6`. Nothing built. User decides which plan to run; never run both.

## Goal

- Hull overlap < 15 pair-seconds per 1,000 ship-seconds (gate of [[TODOs/Features/Ship_Height_Separation]]).
- No avoidance stops, plan cost p95 ≤ 2 ms.

## Verdict On The SIPP Plan

- [[TODOs/Features/Ship_Speed_Planning_SIPP]]: P0–P5, T0–T7, O1–O4, F0–F4, F5a are in the code. P6 (battle check) fails: its target < 25 is met in 1 of 9 battles.
- The planner sees the conflict and has no answer: in about two thirds of the overlap time one ship was already `Blocked` (no safe timing) when contact began. Waiting is banned, so it flies on.
- The follow-up that works, height separation, is unfinished (HS4–HS6 open) and off by default. No battle since 2026-12-15 has height rows → it was never on.

## Evidence (9 battles, 2026-12-16 21:25 … 2026-12-19 16:35)

- Source: `BattleTelemetry/Loading_<id>_*`, exact contact log, `Tools/BattleAudit/ship_hull_overlap.py` + session scripts (not kept). Three battles of 2026-12-19 after 17:00 are < 30 s → not used.

| Battle | Per 1,000 | Two map-ignoring ships | `planMs` p95 / max |
|---|---|---|---|
| `20261216_212533` | 93.6 | 59 % | 3.29 / 19.6 |
| `20261216_223401` | 73.9 | 75 % | 3.07 / 21.9 |
| `20261216_233152` | **158.0** | 75 % | 2.27 / 23.7 |
| `20261217_201709` | 98.4 | 69 % | 2.24 / 31.9 |
| `20261217_211719` | 19.5 | 0 % | 1.67 / 9.5 |
| `20261217_213556` | 41.0 | 21 % | 1.57 / 7.9 |
| `20261219_143100` | 55.1 | 0 % | 3.43 / 15.8 |
| `20261219_152829` | 65.4 (45.5 without the mass spawn) | 7 % | 5.07 / 25.8 |
| `20261219_163532` | 32.6 | 30 % | 2.23 / 20.3 |
| **All** | **67.3** (62.8) | 41 % | — |

- Before: 36.7–45.5 on 2026-12-15 (toggle off), 7.6 and 2.8 with height separation on. Fleets, maps and weapon ranges (×1.5 on 2026-12-16) differ → no proof of a regression; no gain either.
- State when contact begins: `Blocked` + standing 33 %, `Blocked` + free 24 %, within 12 s of a spawn 12 %, both standing 10 %, free + standing 5 %, free + free 4 %.
- Longest: Invincible 650 on DHOmni 432, 355 s (`20261219_152829`, order time 407); Lucrehulk 1216 / 1227, 261 s (`20261217_201709`); Lucrehulk 1184 / 1205, 254 s (`20261216_233152`).

## Causes

1. **Ships that ignore map obstacles also ignore other ships when they stop** (verified in code and log).
   - 14 ship types (`IgnoresMapObstacles`: Lucrehulk, Malevolence, Secutor, Mandator, Praetor, Executor, Invincible …).
   - `ShipNavigationService.CanStopAt` → `return true`; `TryFindStopSpot` → `return false`. Fix F3 never applies to them.
   - Stop notes made while touching a hull: **291 of 1,105 (26 %)**; other ships 276 of 4,425 (6 %).
   - All 1,105 are logged `clear=1` → the log hides the defect.
2. **The "is my destination on a hull" test forgets the own length** (verified in code; share of overlap not measured).
   - `ShipNavigationService.IsOnAnotherHull` pads the other hull by the own `HullHalfWidth` only.
   - Malevolence 254 × 71 may park with its center 71 off a hull and its bow 183 inside. `arrived` notes of map-ignoring ships: 88 of 156 touch a hull.
3. **Flying ships: no safe timing → fly on.** Known, by design ([[TODOs/Features/Ship_Speed_Planning_SIPP]] → `Approach Review`). Only a second dimension solves it.
   - 74–85 % of failure rows are repeats without a new search: `NearbyKey` holds ids and standing/moving, no positions.
4. **Ships appear touching** (cause not traced). Start fleets: Player1 and Player3 Lucrehulks 206 apart (half-length 167) in `20261216_212533` and again in `20261217_201709`.
5. **Mass attack order.** `20261219_152829`, 1,325 s: 62 Player0 ships appear at once, one Attack order on target 2 → 2,965 of 5,624 pair-seconds, plan cost average 9.2 ms, 247 ticks > 10 ms in the battle. Looks like the "spawn all ships" cheat (likely, not verified). Attack orders have no group lane.
6. **Turning in place:** both ships already standing when contact begins, 10 %. Speed planning has no answer for it.

## Decision

- **Chosen:** finish height separation as the fix for flying and standing ships (X3, X4); fix the two stop/destination defects first (X1, X2).
- **Why:** only measured cure (39.0 → 7.6 / 2.8 on one seed). X1 and X2 are small and hold with either approach.
- **Room for the big hulls** (5 s samples, interpolated, final heights only, no climb): a free height exists for 92–99 % of map-ignoring pairs. Shift p90 129–213 units → 4–7 s at 31.75 units/s. Room, not proof of reach.
- **Avoid:** more tuning of the speed search (G2–G4, priority swap): ceiling 23 % of overlap, and HS6 removes the search if height separation stays.
- **Conflict with an earlier decision:** X1 is G1, rejected 2026-12-14 because dreadnoughts were 10 % of standing overlap. They are now 59–75 % of all overlap in 4 of 9 battles → needs a new user decision.

## Implementation (one commit per step, compile once per step, tests on request)

1. **X1 Map-ignoring ships stop only on a free spot.**
   - Remove the `IgnoresMapObstacles` short-cut from `CanStopAt` and `TryFindStopSpot`. They keep flying over asteroids and stations. `IsPositionClear` stays as is.
   - `clear=` then logs the truth.
   - Verify: new `ShipNavigationServiceTests` (map-ignoring ship: refused on a hull, gets a spot ahead, obstacles still ignored); `ShipPursuitTests`.
2. **X2 Destination test uses the whole own hull.**
   - `IsOnAnotherHull`: own `ShipHullBox` at the destination, heading = line of arrival, against the other box (`ShipHullBox.Overlaps`). Callers: `PullBackOffHulls`, `TowardOverSlots`.
   - Verify: a 254 × 71 hull sent beside a parked hull ends clear of it; short hulls keep today's result.
3. **X3 Height separation for standing ships (HS4 of the trial).**
   - Stop at a free height; keep the offset while the base place is taken; a turning hull counts with its swept circle; save and restore the offset.
   - Covers causes 1, 3 and 6 where no free spot exists.
4. **X4 Height pass inside 2 ms, then trial (HS5).**
   - The pass adds ~1 ms median, 1.3–2 ms p95. Reject pairs through `ShipPlanningGrid` before sampling; measure again.
   - Runs, toggle off / on, same seed: the HS5 set plus **one dreadnought-heavy line-up** (Lucrehulk, Malevolence, Secutor). The first look had only 12 % map-ignoring pairs.
   - User looks at it in game: 130–210 unit slides of the largest hulls.
   - Gate passed → on by default (HS6).
5. **X5 Trace touching spawns.** Start fleets first (Lucrehulk pair above), then landings beside flying hulls. Fix only after the cause is known.
6. **X6 Only if the gate fails or X4 is rejected:** retry a failed search on a timer (cause 3); lanes for mass attack orders (cause 5).

## Gate

| Value | Now | Required |
|---|---|---|
| Overlap per 1,000 ship-seconds | 62.8 | < 15 |
| Dreadnought-heavy battle | 74–158 | < 25 |
| Map-ignoring ships stopping on a hull | 26 % | < 5 % |
| `planMs` p95 | 1.6–5.1 | ≤ 2 |
| Avoidance stops | 0 | 0 |

## Edge Cases

- No free spot within 6 rings → ship flies its leg out (as other ships today); X3 then gives it a height.
- Lucrehulk radius 174 → search reaches ~1,040 units ahead: watch that it does not fly past its firing range.
- Destination pull-back finds nothing → ship stays where it is (unchanged).

## Not Verified

- No Unity tests and no Play Mode run in this audit; no code changed.
- Share of overlap that X1 and X2 remove: not simulated.

## TODO

- [ ] User picks this plan or `545483ad`
- [ ] User decides X1 (reopens G1)
- [ ] X1 stop gate for map-ignoring ships
- [ ] X2 destination test with the own hull box
- [ ] X3 height separation for standing ships (HS4)
- [ ] X4 cost + trial battles (HS5), user look
- [ ] X5 trace touching spawns
- [ ] X6 conditional
