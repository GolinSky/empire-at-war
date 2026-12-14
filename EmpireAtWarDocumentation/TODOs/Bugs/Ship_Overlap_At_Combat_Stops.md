---
category: Bugs
status: in-progress
created: 2026-12-11
tags:
  - flag/issue
---
# Ship Overlap At Combat Stops

## Goal

- Ships that stop to fight (Attack, Attack-Move, Guard) do not stand inside each other.
- Record the station range bug of 2026-12-10, its fix and what the fix changed.
- Flag `flag/issue`: flying ships overlap 17–26 % of the time on their own height layer in every log and nothing separates them (see `Height-Layer Review`; the 39–46 % in `Battle Check` counts ships on different layers). S1 stop gates reverted 2026-12-11 (see `Revisit And Revert`). Next action: user chooses [[TODOs/Features/Ship_Height_Avoidance]] or S6; one battle after the revert.

## Stop Gate Back In Another Form (2026-12-14)

- Built as F3 of [[TODOs/Features/Ship_Speed_Planning_SIPP]] (`Built 2026-12-14`), on user request.
- Attack-Move (`stop:enemyInRange`, `enter:hold`) and Attack (`hold:*` while flying in): `CanStopHere()` false → the ship flies to the nearest free spot ahead (`TryFindStopSpot`, ≤ 45° off the bow, ≤ 6 navigation radii) and stops there.
- Differs from S1: S1 flew on along the old leg through hulls (69.7 % overlapped). Now the spot is planned and reserved, and routes go round parked hulls (T2, F2, F4).
- Arrival (S2): a hull that parks on a flying ship's destination → one rebuild → the slot search picks again.
- Not gated: Hunt, Guard, replacement picks, anchored ships, ships that ignore the map.
- Compiled; Unity tests not run; no battle yet. Measure with `Tools/BattleAudit/ship_hull_overlap.py`.

## Overlap Hop Removed (2026-12-11, user decision)

- The hull spacing pass is deleted: `Battle/Navigation/Spacing/*` (`ShipSpacingCoordinator`, `ShipSpacingBatch`, `ShipSpacingJob`, `IShipSpacingAgent`), `ShipMoveComponent.TrySettle` / `CanSettle`, the `settle` telemetry rows.
- Why: battle 20:33, parked armada ships kept hopping on ugly routes (13 hops planned, 14 refused); user: a stopped ship is never rerouted.
- Effect: ships that stop overlapping stay overlapped until ordered. Mentions of `ShipSpacingJob`, `TrySettle` and S-steps built on them below are history.
- `CanStopHere()` keeps its 0.9 factor as `ShipMoveComponent.STOP_OVERLAP_TOLERANCE` (0.1).
- Follow-up owner: route planning, [[TODOs/Features/Ship_Speed_Planning_SIPP]] T-steps.

## Verdict (2026-12-11)

- The station fix did **not** cause the overlap in the logs: overlap was as high or higher before it.
- 72 % of new overlaps come from Attack-Move stops, 21 % from Attack orders on ships, 0.8 % from Attack orders on structures.
- Cause: a ship that stops for combat stops where it is. Nothing checks that the spot is free.
- Not checked: the user's own battle `Loading_20261211_095512` (player build) wrote no `_ai_orders.csv`.

## Revisit And Revert (2026-12-11, user request)

- **S1 stop gates reverted** (uncommitted): `AttackMoveState.Tick`, `AttackTargetState.HoldAndLookAtTarget`, `HuntState.Tick`, `GuardState` stop at first reach again. `HuntState` and `GuardState` equal the last commit.
  - Why: a refused ship flew on through hulls (69.7 % of that time overlapped) and S1 showed no measured gain (`Height-Layer Review`).
  - Removed with it: `wait:spotTaken`, `spotWaits=`, the 0.25 s answer cache in `ShipMoveComponent.CanStopHere`, 3 `ShipPursuitTests` (`Attack_InReachOnATakenSpot_…`, `Attack_TakenSpotAtTheEndOfTheLeg_…`, `AttackMove_EnemyInRangeOnATakenSpot_…`).
  - Kept (no behaviour): S0 telemetry (`settle:refused reason=`, `clear=0|1` on stop rows); `IShipMovement.CanStopHere` → `IShipNavigationService.CanStopAt` → `ShipDestinationRegistry.HasStopClearance` as the query behind `clear=`; 2 `ShipDestinationRegistryTests`; test fakes.
  - Backup of the state before the revert: `Logs/Patches/ship_stop_gate_S0_S1_20261211.patch` (gitignored; `git apply` restores it on a clean tree).
  - Compile: 0 errors. Tests not run. No battle yet.
- **Station fix (`9dabf344f`) stays.** `ShipEngagement.GunDistance` changes reach for stations only (`IStationHullFacade`). Standing ships, overlapped on own layer, by target:

| Target of the standing ship | 2 logs before the fix | 6 logs after | 12-11 (S0 + S1) |
|---|---|---|---|
| Ship | 17.5 % | 24.2 % | 19.6 % |
| Structure | 24.5 % | 22.5 % | 19.6 % |
| None | 7.8 % | 9.7 % | 9.5 % |

  - → overlap at stations did not rise. Ship-vs-ship fights rose 17.5 → 24.2 % in the same period; no commit touched `Battle/Entities/Ships`, `Battle/Navigation` or `Battle/Orders` between those logs → cause unknown, 2 logs is a thin baseline.
- S2, S3, S4, S6: on hold until the user decides on [[TODOs/Features/Ship_Height_Avoidance]]. S5 stays open.

## Status (2026-12-11, before the revert)

- User approved S0 and S1. Both implemented, uncommitted. Unity compile: 0 errors. Tests written, **not run**. No battle yet.
- S0 as built:
  - `settle:refused` rows end with `reason=reach|noRoute|goalMoved|loop` (`ShipMoveComponent.NoteSettle`).
  - Found while adding it: `reach` and `noRoute` refusals wrote no row before, and `loop` refusals were logged as `settle:planned` → the 16 % refusal share below is too low.
  - Not logged: hops the Burst job drops for a turn over 90° (no hop is requested, job untouched).
  - Stop rows carry `clear=0|1`: Attack-Move `stop:enemyInRange`, `stop:enemyInRangeAtRest`, `arrived`, `enter:hold`; Attack `hold:*`. No blocker id (the registry answers yes/no only).
  - New: Attack-Move event `wait:spotTaken` (once per wait); Attack diagnostics key `spotWaits=N`.
  - Reason strings now end with ` clear=…` → log scripts compare the first token.
- S1 as built:
  - `IShipMovement.CanStopHere()` → `ShipMoveComponent` → `IShipNavigationService.IsPositionClear(ship, position, radius × 0.9)`; 0.9 = 1 − `ShipSpacingJob.MIN_PENETRATION_FRACTION`. A "taken" answer is reused for 0.25 s.
  - Asked before stopping in: `AttackMoveState.Tick` (moving, enemy in range); `AttackTargetState.HoldAndLookAtTarget` (in reach, artillery, hardpoint holds while the approach leg still flies); `HuntState`, `GuardState` holds.
  - Not gated: replacement picks (`replacementInReach`), anchored ships, ships that already stand still, Attack-Move `enter:hold` (new order while in reach). The `clear` flag measures them.
- Tests added (`Navigation`, not run): `ShipPursuitTests.Attack_InReachOnATakenSpot_FliesOnAndHoldsOnTheFirstFreeSpot`, `Attack_TakenSpotAtTheEndOfTheLeg_HoldsThere`, `AttackMove_EnemyInRangeOnATakenSpot_FliesOnAndStopsOnTheFirstFreeSpot`. Fakes updated: `ShipPursuitTests.Movement`, `NavigateStateTests`, `ShipStopTests`, `ShipEngineGlowSyncTests`.
- No test yet: `ShipMoveComponent.CanStopHere` against the real registry; the Hunt and Guard gates.
- Next: one Editor AI battle ≥ 20 min → rerun the overlap metric; read `clear=0` stops, `wait:spotTaken` count, `reason=` split; check backward pivots did not rise.

## Height-Layer Review (2026-12-11)

- **Metric error 2:** the `Battle Check` table ignores height layers. Ships whose hull spans miss pass over each other by design (`ShipHullSpan.Overlaps`). The same script with the span filter gives about half:

| Value | 8 logs before S1 | 12-11 13:20 (S0 + S1) |
|---|---|---|
| Standing overlapped / on own layer | 42.9–56.8 % / 11.3–20.8 % | 40.8 % / 16.6 % |
| Flying overlapped / on own layer | 39.6–46.7 % / 17.0–26.3 % | 43.4 % / 21.5 % |
| All ships, own layer | 15.7–23.2 % | 19.0 % |

- → "standing overlap is the lowest of 9 logs" does not hold on the ship's own layer: 16.6 % sits inside 11.3–20.8 %. **S1 shows no measured gain** (one battle, 30,651 ship-seconds vs 77,559–112,765).
- **S1 adds overlap while it waits:** after `wait:spotTaken` ships flew on for 314 ship-seconds, 69.7 % of that time overlapped on their own layer (normal flight 21.5 %). Attack orders add about 205 s of waits.
  - Cause in source: a refused ship keeps its leg (`AttackMoveState.Tick` returns; `AttackTargetState.HoldAndLookAtTarget` returns; `HuntState` / `GuardState` fall to `ShipEngagement.Pursue`). The leg runs through the ships that stopped ahead; routes ignore ships.
  - Reserved slots block a stop too → near the goal, where slots are 0.9–3 contact apart, most spots count as taken and ships fly to the end of the leg (likely, not measured).
- S1 fix (`HasStopClearance`): the earlier-registered ship may stop inside a later ship that still flies; that ship then flies on through it. Intended; not measured.
- Checked, no effect seen: ships do not hold closer to the target. `hold:inReach` distance / engagement range median 0.95 (before: 0.94–0.99).
- S6 (slow the rear ship): works against `PaceCluster`, delays arrival, ignores crossing pairs (29 % of flying pairs) and standing partners.
- Proposed instead: [[TODOs/Features/Ship_Height_Avoidance]] — far away the flying ship bends its trajectory (trajectory sampling); up close it shifts height as the last resort; a ship refused a stop stops at a free height (replaces the S1 fly-on, covers S2, makes S3, S4 and S6 unnecessary if it measures clean). S5 stays.
- Full per-log table and script: [[TODOs/Features/Ship_Height_Avoidance#Evidence (2026-12-11, 9 Editor AI battle logs)]].

## Battle Check (2026-12-11, log `Loading_20261211_132006`, 36 min, S0 + S1 active)

- User report: ships overlap and fly together, same time, same heading.
- **Metric error found:** the tables under `Evidence: Overlap` took `radius=` from `plan` rows as the hull radius. That value is the **turn-arc radius** (`ShipMoveComponent` plan event). Those percentages are wrong; use the table below.
- Corrected metric: positions interpolated every 1 s between log rows (gap ≤ 6.5 s); radius = `ShipData.NavigationRadius` read from the assets; pair overlaps when center distance < 0.9 × (r1 + r2); deep = < 0.5. Navigation circles are larger than hulls, so visible hull overlap is lower.

| Log | Standing: overlapped / deep | Flying: overlapped / deep | Flying beside a same-heading partner (< 20°) |
|---|---|---|---|
| 12-09 22:35 (before station fix) | 49.3 % / 22.9 % | 39.4 % / 17.0 % | 15.4 % |
| 12-10 11:34 (before station fix) | 48.5 % / 22.6 % | 42.8 % / 18.5 % | 18.4 % |
| 12-10 13:41 | 51.3 % / 22.7 % | 41.3 % / 18.8 % | 14.5 % |
| 12-10 16:58 | 43.1 % / 24.2 % | 46.1 % / 22.6 % | 18.1 % |
| 12-10 17:11 | 54.9 % / 28.5 % | 43.8 % / 21.7 % | 14.5 % |
| 12-10 17:58 | 57.2 % / 34.8 % | 46.4 % / 22.4 % | 15.4 % |
| 12-10 18:14 | 49.6 % / 24.1 % | 44.4 % / 22.5 % | 15.6 % |
| 12-10 18:31 | 45.5 % / 21.5 % | 44.4 % / 21.6 % | 17.7 % |
| **12-11 13:20 (S0 + S1)** | **40.5 % / 20.6 %** | **43.0 % / 21.5 %** | **19.1 %** |

- Reading: standing overlap is the lowest of 9 logs (one battle, not proof). Flying overlap is unchanged: 39–46 % in every log, before and after every fix. The station fix still is not the cause.
- How flying overlap starts (pair-seconds, 4 logs): both flying apart, then converge 58.6 %; one already flying 26.8 %; overlapped at rest, both start 6.9 %; spawned together 5.8 %.
- By orders (4 logs): Attack-Move pairs 55.5 % (slots 0.9–3 contact apart 33.8 %, far apart 15.9 %, slots closer than 0.9 contact 5.8 %); Attack + Attack-Move 18.4 %; same attack target 9.2 %.
- Cause in source: nothing separates flying ships. `ShipSpacingJob.Execute` returns for `own.Moving` and skips `other.Moving`; routes avoid map obstacles only; only destination slots are spaced.

### S1 defect found and fixed (uncommitted)

- `CanStopHere` used `IsPositionClear`, which counts every hull, flying or not. Two ships flying side by side refused each other's stop and flew on together.
- Log: 39 `wait:spotTaken`; 26 had a flying blocker (16 flying only); ships flew on up to 390 units / 21 s. Attack orders: 37 of 199 ships waited, about 205 s in total, longest 13 s.
- Fix: `ShipDestinationRegistry.HasStopClearance` → `IShipNavigationService.CanStopAt` → `ShipMoveComponent.CanStopHere`. Standing hulls and reserved slots always block; a hull still flying blocks only when it registered first → the first of a pair stops, the second flies on until clear.
- Tests added (`Navigation`, not run): `ShipDestinationRegistryTests.StopClearance_OfTwoShipsFlyingTogether_OnlyTheLaterOneIsRefused`, `StopClearance_StandingHullAndReservedSlot_BlockAnEarlierShipToo`. Fake updated: `ShipNavigationServiceTests.RecordingShipNavigationService`.
- Compile: 0 errors. No battle yet.

### S6 Following distance for flying ships (proposed, not approved)

- Chosen: a flying ship that overlaps another flying ship on a similar heading slows down until the pair is clear; the ship behind yields (tie → later registration). No route change, no turn → safe for dreadnoughts.
- Where: extend `ShipSpacingJob` (it already holds every position and radius) with a `SlowDown` result for moving pairs; `ShipMoveComponent` applies it as a speed cap. Data layout and schedule site stay.
- Why: 39–46 % of flying time is overlapped and no existing system acts on it; S1–S5 only touch stops.
- Avoid: lateral steering or re-planning per pair (turn-back loops, [[TODOs/Bugs/Ship_Turn_Back_In_Combat]]), pushing transforms.
- Open: speed cap value, heading window, behaviour of crossing ships (not same heading → leave alone).
- 2026-12-11: alternative proposed → [[TODOs/Features/Ship_Height_Avoidance]] (height change, no slowing). User chooses one; see `Height-Layer Review`.

## Original Bug (2026-12-10)

- User report: on an Attack order every ship goes too close to a station; with the range cheat the station has to be deep inside the radar ring.
- Cause 1: reach was measured to the station **center** (`ShipEngagement.IsInReach`, `IsInRange`, `IsInReachFrom`, artillery hold in `AttackTargetState`).
  - Log `Loading_20261210_113402`: 27 holds on stations, center distance / engagement range = 1.00 (ISD II held at 585, weapon range 650, radar 750).
- Cause 2: radar (`RadarDetectionJob`) and gun visibility (`VisionQueries.IsVisible`) tested the station center only. Ships have a hull outline (`ShipVisionFootprintFacade`); stations have none.
- Station size, measured from the 4 station prefabs: hull box half-diagonal 62–257 by level; hardpoints 0–262 from the center, median 41–105.

## Fix (commit `9dabf344f`, inside "wip -rebalance")

| Change | Where |
|---|---|
| Gun reach to a station = nearest standing hardpoint, never farther than the center | `ShipEngagement.GunDistance` → `IsInReach`, `IsInRange`, `IsInReachFrom`; `AttackTargetState.TryUpdateArtilleryMove` |
| Radar detects a station from its hull edge (main-thread pass, Burst job untouched) | `RadarScanService.DetectStationHulls` |
| Guns and AI see a station once vision reaches its hull | `VisionQueries.IsVisible` |

- Tests added, **never run**: `ShipPursuitTests.Attack_StationIsMeasuredToItsNearestStandingHardPoint`; `RadarScanServiceTests.Scan_DetectsAStationFromItsHullEdge`, `Scan_DestroyedOrRemovedStation_IsNoLongerDetectedByItsHull`; `VisionServiceTests.Station_IsVisibleOnceVisionReachesItsHull`.
- Left as is: approach point (0.65 × engagement range from the center), siege approach, `TeamContactService` (skips stations), fog draw rule (`revealRadius`).

## Analysis Of The Fix

- Works as intended: 13 holds on stations in 6 battles after the fix → center distance / engagement range median 1.23, p90 1.39 (before: 1.00). Small sample.
- Overlap among ships attacking structures: before 82 of 507 held samples (16.2 %, deep 7.5 %) → after 114 of 1,162 (9.8 %, deep 3.3 %).
- Side effects found in source:
  1. `ShipMoveComponent.KeepsHoldTargetInReach` still measures to the station center. A ship holding at 1.23× can only hop to a spot no farther from the center → sideways spacing hops are refused. In logs: 0 refused of 14 structure settles (small sample).
  2. When outer hardpoints die the ship re-approaches → one more stop in place per step. In logs: 0 re-approach legs after 13 station holds.
  3. Auto-picked targets reach stations from farther: `hold:replacementInReach` at center distance 1,859, engagement range 1,811 (Executor, `Loading_20261210_183115`).
  4. Attack-Move groups stop for a station earlier (`AttackMoveState.HasEnemyInRange` → `IsInRange`). Not measured.
- Open gates: run the 4 tests; user in-game check of attack on a station.

## Evidence: Overlap

- Logs: `BattleTelemetry/Loading_*_ai_orders.csv`, Editor AI battles, 4 players. Before the fix: `20261209_223547`, `20261210_113402`. After: `20261210_134157`, `_165856`, `_171153`, `_175810`, `_181431`, `_183115`.
- **Superseded 2026-12-11:** the radius in this section was the turn-arc radius, not the hull radius. Percentages and pair counts below are unreliable; see `Battle Check`.
- Metric: every 5 s of battle time, ships not moving; pair overlaps when center distance < 0.9 × (r1 + r2) navigation radii (the spacing job ignores less than 10 % penetration); deep = < 0.5.

| Log | Held samples | Overlapped | Deep | Pair overlap: median / p90 / max |
|---|---|---|---|---|
| 12-09 22:35 (before) | 6,867 | 54.3 % | 28.6 % | 25 / 85 / 290 s |
| 12-10 11:34 (before) | 7,523 | 22.6 % | 9.5 % | 15 / 40 / 125 s |
| 12-10 13:41 | 10,198 | 27.3 % | 10.4 % | 20 / 135 / 370 s |
| 12-10 16:58 | 6,891 | 34.0 % | 13.0 % | 20 / 65 / 340 s |
| 12-10 17:11 | 6,242 | 36.1 % | 15.1 % | 15 / 75 / 265 s |
| 12-10 17:58 | 7,050 | 27.7 % | 13.9 % | 15 / 70 / 195 s |
| 12-10 18:14 | 6,395 | 12.9 % | 3.6 % | 15 / 35 / 165 s |
| 12-10 18:31 | 5,004 | 17.6 % | 6.9 % | 10 / 30 / 115 s |

- New overlapping pairs in the 6 logs after the fix: 1,668. Each is counted for the ship that stopped last:

| Ship that stopped last | Pairs | Share |
|---|---|---|
| Attack-Move: arrived on its slot (`arrived`) | 543 | 32.6 % |
| Attack-Move: enemy came into range (`stop:enemyInRange`) | 249 | 14.9 % |
| Attack-Move: new order while already in reach (`enter:hold`) | 175 | 10.5 % |
| Attack-Move: other events | 236 | 14.1 % |
| Attack order on a ship (`hold:inReach` 186, artillery 32, hardpoint 30, other 109) | 357 | 21.4 % |
| Guard / Idle / Retreat | 80 | 4.8 % |
| Attack order on a structure | 14 | 0.8 % |

- About 3 of 4 pairs are ships of the same player.
- Spacing hops after the fix: 753 planned, 143 refused (16 %): Attack-Move 101 of 551, Attack on ships 40 of 318. The log does not say why a hop was refused.

## Cause

- Confirmed in source:
  - `AttackMoveState` stops with `_movement.Stop()` (`stop:enemyInRange`, `enter:hold`); `AttackTargetState.HoldAndLookAtTarget` → `HoldPosition` → `Stop()`.
  - `ShipDestinationRegistry.Stop` reserves the current position with no clearance check. Planned destinations are checked only when the route is planned (`HasClearance` in `ShipNavigationService.TryPlanNearCandidates`).
  - → A ship can stop on another ship's reserved slot; that ship then arrives on top of it (the 32.6 % `arrived` bucket: likely, not verified per pair).
- The cure is narrow by design (`ShipSpacingCoordinator`, `ShipSpacingJob`):
  - Only ships holding on a combat target are moved (`ShipMoveComponent.CanSettle` needs `_combatHoldTarget`). Idle ships and Attack-Move ships with no facing target are never moved.
  - One ship of a pair yields; hop ≤ 90° off the bow; hop must keep the target in reach (`KeepsHoldTargetInReach`, no held margin: a sideways hop at the reach edge ends a few units outside reach → refused).
  - 1 correction per navigation tick, 1 s cooldown per ship, failed hops wait for a reservation change.
- Earlier plans accepted this: [[Done/Bugs/Multiselect_Attack_Overlap]] ("combat range stops bypass normal arrival clearance"), [[Done/Bugs/Spacing_Nudge_Turns_Ship_Away]] ("refused pairs stay overlapped").

## Decision (proposed, not approved)

- Chosen: **prevent first** — a ship stops for combat only on a free spot — then widen the cure where the logs show it is refused.
- Why: 72 % of overlaps start at an Attack-Move stop; the spacing system needs 10–25 s (median) to clear a pair and gives up on 16 % of hops.
- Avoid: pushing transforms, all-pairs scans per frame, hops behind the beam, substitute spots farther than the ship ([[TODOs/Bugs/Ship_Turn_Back_In_Combat]] R10, S3), changes to the Burst job layout.

## Implementation (proposed)

1. **S0 Telemetry** (no behaviour change)
   - `settle:refused` rows name the reason: `reach`, `plan`, `turn`.
   - Stop rows (`stop:enemyInRange`, `enter:hold`, `arrived`, `hold:*`) add `clear=0|1` and the blocker id.
   - Keep the two analysis scripts with the other battle-log scripts (now in the session scratchpad: `overlap2.py`, `origin.py`).
   - Verify: one AI battle reproduces the tables above from the new fields.
2. **S1 Stop only on a free spot** (main fix)
   - New `IShipMovement.CanStopHere` → `ShipDestinationRegistry.HasClearance(own id, current position, own radius)`; it counts other ships' positions and reserved slots.
   - `AttackMoveState` (`stop:enemyInRange`) and the first hold of `AttackTargetState` / `HuntState` / `GuardState`: spot occupied → keep flying the current leg, ask again on the next search tick (0.25 s). The leg ends on the planner's reserved destination, so the wait is bounded.
   - Cost: one registry query per stopping ship per 0.25 s, only while it wants to stop. `HasClearance` scans every registration outside a spatial scope → measure in the profiler with 300+ ships.
   - Risk: a ship flies up to its slot or approach point instead of stopping at first reach.
   - Verify: `clear=0` stops near 0; `arrived` bucket drops; backward pivots do not rise (check from the turn-back plan).
3. **S2 Arrival on an occupied slot**
   - First read how `ShipMoveComponent` handles a destination that got occupied during the flight (arrival correction, 1 retry).
   - If it parks: re-resolve the destination with the planner's ring search when the reservation is lost.
4. **S3 Spacing reach check** (only if S0 shows `reach` is the main refusal)
   - `KeepsHoldTargetInReach`: same distance rule as the hold (station → nearest standing hardpoint) and the held margin `ShipEngagement.HELD_REACH_FACTOR` (1.1).
5. **S4 Decision for the user: ships without a target**
   - After a fight, overlapped ships go idle and are never spaced (idle samples overlapped: 7–35 %).
   - Option: allow one spacing hop without a hold target. Conflicts with "idle ships never move on their own" → needs a yes/no.
6. **S5 Attack slot arc** (likely, not verified)
   - `UnitOrderService.AttackOffsets` scales all slot angles down when the arc exceeds 2 × `ATTACK_ARC_HALF_DEGREES` → slots closer than hull clearance.
   - Verify with `slotBearing` in `attackLeg` rows of overlapping same-target pairs; if confirmed, add a second ring instead of scaling.
7. Tests per step (`Navigation`, `Combat`): stop refused on an occupied spot, stop allowed on a free one, leg end still reached, hop allowed inside the held margin. Run only on user request.

## Targets (same metric, AI battle ≥ 20 min)

| Value | Now (6 logs) | Target |
|---|---|---|
| Held samples overlapped | 12.9–36.1 % | < 10 % |
| Deep overlaps | 3.6–15.1 % | < 3 % |
| Pair overlap p90 | 30–135 s | < 20 s |
| Refused spacing hops | 16 % | < 8 % |

## Edge Cases

- Tight moving group: every spot looks occupied by a moving neighbour → ships fly on to their slots. Count only stopped ships and reserved slots if this shows in S1.
- Anchored ship (gravity well) or ion-disabled ship cannot fly on → it stops where it is; the cure handles it.
- `enter:hold` on a ship that already stands still: nothing to prevent → cure only.
- Ships of different players overlap too (about 1 in 4 pairs); the registry check is player-blind, so S1 covers them.
- Online: spacing is authority-only; S1 runs in ship states on the host.

## Files

- `Assets/Scripts/Battle/Entities/Ships/States/AttackMoveState.cs`, `AttackTargetState.cs`, `ShipEngagement.cs`, `HuntState.cs`, `GuardState.cs`
- `Assets/Scripts/Battle/Entities/Ships/Movement/ShipMoveComponent.cs` (`CanSettle`, `TrySettle`, `KeepsHoldTargetInReach`)
- `Assets/Scripts/Battle/Navigation/ShipDestinationRegistry.cs`, `ShipNavigationService.cs`, `Spacing/ShipSpacingCoordinator.cs`, `Spacing/ShipSpacingJob.cs`
- `Assets/Scripts/Battle/Orders/UnitOrderService.cs` (`AttackOffsets`), `AttackMoveLayout.cs`
- `Assets/Scripts/Battle/Vision/Radar/RadarScanService.cs`, `Assets/Scripts/Battle/Vision/VisionQueries.cs`
- `Assets/Scripts/Battle/Entities/Ships/Orders/Telemetry/ShipOrderTelemetry.cs`

## TODO

- [x] User approved S0 and S1 (2026-12-11).
- [x] S0 telemetry implemented (compile clean, tests not run).
- [x] S1 stop only on a free spot implemented (compile clean, tests not run).
- [x] Measured S0 + S1 in battle `20261211_132006` with the corrected metric (see `Battle Check`); the targets table uses the old metric and needs new baselines.
- [x] S1 defect fixed: ships flying side by side no longer block each other's stop (compile clean, tests not run).
- [x] S1 stop gates reverted 2026-12-11 (compile clean, tests not run); S0 telemetry kept.
- [ ] One Editor AI battle ≥ 20 min after the revert: own-layer overlap back inside the earlier range; `clear=0` share of stops as the baseline for the height plan.
- [x] Height-layer review 2026-12-11: `Battle Check` percentages halve on the ship's own layer; S1 fly-on is 69.7 % overlapped.
- [ ] User: choose S6 (following distance) or [[TODOs/Features/Ship_Height_Avoidance]] (height change).
- [ ] If height change is approved: its H3 (stop at a free height) takes the place of S1; hold S2, S3, S4 until H3 is measured.
- [ ] User: play one Editor battle with an attack on a station, so `_ai_orders.csv` covers the case that was seen.
- [ ] Run the 4 station-fix tests and the 2 `ShipDestinationRegistryTests` for `HasStopClearance` (`Navigation`, `Vision`) on request.
- [ ] User: approve S2 and S3 after the measurement; answer S4.
- [ ] Save the overlap scripts in the repository (they exist only in a session scratchpad) → H0 of [[TODOs/Features/Ship_Height_Avoidance]].
