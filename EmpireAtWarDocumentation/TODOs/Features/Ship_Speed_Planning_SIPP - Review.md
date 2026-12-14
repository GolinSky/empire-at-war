---
type: independent-review
status: proposed
created: 2026-12-14
---
# SIPP-IP Review After the 19:03 Match

Independent review for comparison with the other proposals in [[TODOs/Features/Ship_Speed_Planning_SIPP]]. The implementation sequence below tests whether the existing route and speed approach can be recovered. It is an option for review.


## Evidence and interpretation

- Audited all 11 December 14 order captures. At 19:03, 4,662 overlapping hull pair-seconds across 466 episodes, 64.5 per 1,000 ship-seconds. At 12:17, 13,032 across 597, 75.4 per 1,000. Different seeds, fleets and dirty revisions make this a descriptive comparison. Two later-in-the-day map captures before 19:03 had no order CSV.
- Latest match: standing blockers accounted for 2,063 pair-seconds (44.2%), moving blockers 1,739 (37.3%). These are audit categories inferred near onset from sampled boxes, motion and timing failure. Both ships were flying during about 62% of overlap time.
- Replay 19:03 at order-log t=1760: Lucrehulk #755 named Malevolence #751 as a standing blocker, then received a preserving rebuild with `ships=14/-/0/clear`. Their hulls overlapped for 151 sampled seconds from t=1775. Both were moving at onset. At t=2375, #877 named moving Lucrehulk #755, then their hulls overlapped for 95 sampled seconds. Use both cases to check how the blocker prediction changes.
- Every recorded timing failure in the two long matches was `exhausted`, including standing walls. `ShipAvoidanceCoordinator.Apply` installs free travel on failure while the rebuild waits. `ShipRouteSweep.FirstHit` uses distance / nominal speed and skips the entire blocker on start/end contact. A `clear` rebuild can therefore coexist with a timing failure. The logs do not identify which sweep rule fired on #755's rebuild.
- SIPP-IP's completeness result applies to a single agent on a graph with modeled dynamic obstacles and waits at zero velocity. Here, paths are fixed per search, a moving ship cannot stop for avoidance, traffic changes between snapshots, and path tracking departs from nominal speed on turns. Treat the search as a candidate generator. [Ali and Yakovlev, SIPP-IP](https://arxiv.org/html/2302.00776)
- Preserve the no-stop rule. Apply it as a bounded movement constraint with explicit infeasibility. A narrow, blocked route can have no forward, nonzero-speed solution. The goal is to detect while a feasible turn or speed change still exists and expose the cases where none remains.

## Proposed implementation

1. **Capture and reproduce.** Extend the existing development telemetry and scenario harness. Emit route/traffic revision, blocker registration id and order-log id, first conflict's distance and time band, present pose/speed and predicted pose/speed, endpoint/start contact, and the selected motion. Distinguish standing wall, moving timing failure, search budget, and no viable movement. Label early broad-phase or estimate results separately from validated motion. Recreate #755/#751, the #755/#877 crossing, and the Recusant follower at t=1607 as deterministic fixtures. Verify the current behavior before changing it. The offline audit suite passed 17 tests. Unity regressions for this plan remain pending.
2. **Make hull clearance apply at destinations and combat stops (G1).** In `ShipNavigationService`, separate map exemption from ship clearance for `PlanUnrestricted`, the destination registry's pending/active commit, and `CanStopAt`/`TryFindStopSpot`. Check the arriving hull pose and heading and use the existing straight-back search for an occupied goal. Test unrestricted hulls on both orders and stops, same-layer occupancy, a departing ship's old pose, and the original map exemption. Add checks in other combat stop paths only when replay ties one to an overlap.
3. **Validate the motion the follower can fly (replaces the fixed G2 cap).** Keep the managed and Burst searches as candidate generators. For conflicted ships, check selected motion over the next replan/repath interval plus the lead time needed to react. Anchor prediction to current pose, speed and yaw, include ramping, turning, braking and arrival, and use conservative swept hull checks where the route approximation cannot bound follower motion. Revalidate on material traffic changes, including while a replacement route is pending. With an aligned lead, derive the cap from signed hull gap, relative speed and available deceleration. Pair recovery can tolerate existing penetration only while it decreases and clearance returns without re-entry. Keep checking both ships against the rest of traffic. Verify slow and braking leaders, already-overlapping pairs, and contact between sample times. A lead at 3–5 units/s can still be caught by a fixed one-third cap of 11.5.
4. **Reroute from the failed conflict (revises G3).** Send structured evidence through `ShipAvoidanceCoordinator` → `ShipMoveComponent.Reroute` → `ShipNavigationService`/`ShipHullDetours`: route revision, blocker, conflict segment/time, pose, and boundary condition. Use evidence to seed a bounded candidate search. Initial contact is an escape check, transient endpoint contact is a timing check, and enduring endpoint contact reselects the destination. Validate each candidate against the same snapshot/model as its timing profile, then confirm current revisions before commit. Include relevant moving ships outside the accepted plan set in the commit check. Exercise off-lane mates and lane joins where an order id alone cannot establish separation. Keep a validated prefix while rebuilding. If no forward motion passes the check, choose the deterministic feasible control with least predicted contact and log it as unresolved. Reopen on material changes to the conflict with throttling, even when nearby ids match. Verify a rejected rebuild cannot replace a validated trajectory or silently select free speed.
5. **Verify and profile (G4).** Maintain managed/Burst parity for conflict evidence and decisions. Keep existing batching and spatial/layer culling. Use the same seed, fleets, orders and host settings for baseline and candidate runs. Measure overlap depth and duration, progress/arrival and pivots, blocked-to-contact conversion, rebuild share and p95 planning time. Match gates: <25 pair-seconds per 1,000 ship-seconds, <20% named standing cases overlap within 40 s, <3% of plans rebuild after no safe timing, p95 ≤2 ms. Run affected Navigation, Ships, BattleInput and dependency tests under the project's test-run authorization. Keep infeasible cases visible and the plan active until gates are verified.

- UML: `Logs/Diagrams/ShipAvoidancePlanReview/ShipAvoidancePlanReview.png`.
- If this option is selected and verified, record confirmed follower prediction bounds and collision-check rules in canonical guidance.

## Reproduce the audit

- Use `Tools/BattleAudit/ship_hull_overlap.py` with `Loading_20261214_190313_ai_orders.csv` and `Loading_20261214_121719_ai_orders.csv` from `%USERPROFILE%/AppData/LocalLow/GolinSkyCompany/EmpireAtWar/BattleTelemetry`. Keep each `_avoidance_holds.csv` beside its order log so the audit can match clocks and IDs.
- Compare `ShipAvoidanceCoordinator.Apply`, `ShipRouteSweep.FirstHit`, and `ShipMovementTweenPlayer.TickRoute` when evaluating the fallback and follower-prediction claims.

## Questions for a reviewer

- Can the production follower prediction reproduce both replay anchors and the same-way Recusant case? Identify any missing telemetry that would change the diagnosis.
- With avoidance stops ruled out, how often does the live scene still have a reachable forward solution by the time the conflict is detected? Compare the recorded traces against the height separation proposal in the parent plan.
- Can a shared near-term collision check fit the existing p95 budget? Check priority ordering, reservations from earlier snapshots, and how the check handles lane joins and combat movement.
