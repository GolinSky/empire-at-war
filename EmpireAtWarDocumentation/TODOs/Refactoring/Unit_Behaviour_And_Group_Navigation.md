---
category: Refactoring
status: in-progress
created: 2026-12-01
---
# Unit Behaviour And Group Navigation

## Goal
- One source of truth for what a ship does: order + stance → one intent per tick.
- Idle ship never moves on its own; fixing one behaviour must not break another.
- Group move = one deterministic plan + formation slots; same inputs → same poses (tests, replays, network).

## Current State (2026-12-01, verified in source)
- Pathfinding: own code, `Services/ShipNavigation` (~4.5k lines): navmesh, Burst A* (`NavMeshRouteJob`), funnel (`NavMeshFunnel`), tangent routes. Only third party: `BurstTriangulator`.
- Movement: `ShipMovementTweenPlayer.Tick` evaluates a route on the main thread and writes `transform`; DOTween only for hyperspace. 8 mode flags (`_isTurningToRoute`, `_isRecoveringHeading`, `_isBraking`, …) → path-dependent, not replayable.
- Group: each ship plans alone; `ShipSpacingCoordinator` corrects overlaps afterwards (0.2 s snapshots, 1 s cooldown) → jitter.
- Order writers: player, enemy AI, abilities, `ShipOrderRunner` itself, saves, replication. Facing writers: states + abilities.

## Idle Self-Order Sources (found 2026-12-01)
- `ShipOrderRunner.WatchForFight`: after attack-move ends, idle ship attack-moves to any radar enemy every 0.5 s → **removed in step 1**.
- `ConcentrateFireAbility.CanRedirect` included `UnitOrderType.None` → automatic cast pulled idle allies → **step 1: idle excluded for automatic casts**.
- `ShipOrderRunner.CompleteOrder` attack fallback (target dead / out of reach → attack-move to the fight): ship still has a live Attack order (commit `504d831f3`, "no idle ships after an attack kill") → kept; revisit under stance leash in step 2.
- `AssaultAbility`, `LuckyShotAbility`: order the caster only → kept.

## User-Reported Issues (2026-12-01, telemetry `GolinSkyCompany/EmpireAtWar/BattleTelemetry/Loading_20261201_114852_ai_orders.csv`, 38,555 rows; Player0 = human)
- **Attack-move ship looks idle.** Not early completion: 0/146 attack-move completions were away from the destination. Rear ships hold on a pulled-back goal (`goalDist≈20`, `slotDist≈420`, `arrived=1`, `inReach=0`) facing an enemy they cannot reach, 15 s+. Cause: `AttackMoveEngagement` pull-back + `FollowPullBack` ignoring arrived ships with a facing target. Fix candidate: after a dwell, a ship with no enemy in its own reach closes to firing range of its facing target. Long term: step 4 removes pull-back.
- **Hull turns at every passing enemy.** `IdleState` and `AttackMoveState` call `LookAtTarget`/`LookInDirection` on the frame a new target is picked. Fix candidate: facing dwell — guns fire at once; hull turns only after the same target stays N s (default 2 s); explicit Attack orders turn at once.
- **180° turns.** 118 route turns ≥150° this battle (6 human). ~100: destination really behind the ship (AI orders to `(0,0)` etc.) → in-place pivot (`ShipRoutePlanner.IsPivotStart` > 90°, `MAX_START_SWEEP` = π). ~10: goal ahead/side but route leaves backward (`pivot=180`, route 1.2–1.7× hop) near obstacles → planner start issue. Also 132 mid-turn reversals ≥150° (`turn:reverse`). Fix: step 5 (U-turn arcs, pure pursuit); planner backward-start needs a repro test.

## Research → Steps
- Pottinger coordinated movement (one path, slots, slowest speed, wheeling) → step 4; replaces `PaceCluster`, pull-back, `ShipSpacingCoordinator`.
- Bjore steering circles + Dubins (Habrador, MIT) → steps 4–5: arrival heading at slot, U-turn arcs instead of pivots.
- Pure pursuit / Reynolds path following + arrival → step 5: replaces `ShipMovementTweenPlayer` flags.
- RVO2-CS (Apache-2.0) → step 5: velocity suggestion, clamped by turn rate.
- 0 A.D. `UnitAI` stances → steps 2–3. UnityHFSM (MIT) → evaluate in step 3 vs own `ShipStateMachine`.

## Decision
- Chosen: keep own A*/funnel; add stance, `Decide()`, group plan, pure pursuit follower.
- Why: no free library handles turn-radius ships; patterns are standard (AoE coordinated movement, stances).
- Avoid: ProjectDawn (paid, ECS), A* Pathfinding Project Pro (paid RVO), `NavMeshAgent` (no turn radius), fixed-point math (only for lockstep; Mirror is server-authoritative).

## Spec
### Rules
1. `Decide(order, stance, senses) → Intent { moveGoal?, facingGoal?, fireTarget? }` is the only writer of intent; movement executes it. Abilities/AI/auto-targeting request orders only.
2. Stance: Hold (never moves, fires in reach) · Defensive (default; chase ≤ leash, return to guard point) · Aggressive (chase anywhere). Idle + Hold/Defensive → no `moveGoal` beyond leash. Hold ≠ Stop.
3. Navigation API, deterministic:
```
GroupPlan PlanGroup(GroupRequest req)         // members sorted by id, goal, formation, speed
SlotAssignment AssignSlots(GroupPlan, members) // one-to-one, once, no crossing
Pose Sample(GroupPlan, slot, float t)          // pure: position, facing, speed
bool IsReachable(from, to, radius)
Pose ArrivalPose(slot)
```
- Plan is a value (path, speed profile, slots, start tick). Client gets `(plan, startTick)` and samples.
- Local avoidance = bounded offset on the slot pose, not a replan.
- Determinism: fixed tick, iterate by entity id, no `Time.deltaTime` in sim.

### Use Cases (EditMode tests)
1. Idle, enemy beyond reach → no move; turns only for enemies in reach.
2. Idle under fire from beyond reach → Hold stays; Defensive closes ≤ leash and returns; Aggressive chases.
3. Stop → no movement until next player/AI order, whatever abilities fire.
4. Group move of 5 → one plan; slots never cross; arrive together facing formation heading.
5. New order mid-turn → plan replaced; no turn reversal unless the goal needs it.
6. Attack → attack slot, hold, face guns; target dies → next target only within leash.
7. Ability turns the hull → order pauses, resumes same plan.
8. Client replica → same `(plan, t)` → same pose as host.

## Steps
- [x] 1. Remove idle self-ordering: `WatchForFight`; automatic Concentrate Fire skips idle allies.
- [x] 0. User-reported fixes (2026-12-01): facing dwell, rear rows close in, heading-aware escape.
- [~] 2. Stances — built 2026-12-01, then **removed the same day at user request** ("not needed, simplify; attack-move covers it"). Idle ships never move on their own; no stance UI, save field or network field. Revisit only if asked.
- [x] 3. One rule source (bounded): idle never self-orders; the after-kill attack-move fallback is the only self-order (in `ShipOrderRunner.CompleteOrder`); `ShipFacingDwell` is the one facing rule for self-picked targets. Full intent object rejected: states already funnel through `ShipOrderRunner`.
- [ ] 4. `PlanGroup` + `Sample()`; replace per-ship plans and `ShipSpacingCoordinator` corrections. Staged (user chose 2026-12-01):
  - [x] 4a-1. Deterministic, non-crossing slots for every group order.
  - [ ] 4a-2. One shared group route — open question below.
    - Evidence 2026-12-05 (battle 13:24): moving overlap 6.6 same-type pairs <25 u per 1000 samples (12-04 19:33: 0.5; 12-01 20:00: 0.4). Cause: a 20-ship human attack-move; every ship planned alone and all routes passed one obstacle corner (detour ≈ (484–525, −1605…−1618)) → Assault Frigates 4–24 u apart for 15 s+. `ShipSpacingCoordinator` only fixes settled ships (skips moving blockers); no ship–ship avoidance while moving. Not a regression: map/fleet dependent.
  - [ ] 4b (+ step 5). Ships follow moving slots along the group route.
  - [~] 4c. Remove `PaceCluster`, attack-move pull-back, `ShipSpacingCoordinator` corrections — pull-back removed 2026-12-01; `PaceCluster` and spacing corrections stay (working).
- [x] 5. Pure pursuit follower replacing the flag-based route player — built 2026-12-01 behind `ShipMoveComponent.usePursuitFollower` (default on); user accepted the trial 2026-12-04; switch and arc tracking removed in W8-k (`a0ff08eab`, follower fixes `d9039f144`).
  - Regression from `d9039f144` (found 2026-12-05): "past the end" radius used the braking speed → stop/turn-back flicker each frame, creep, then 180° turn back. Route turns ≥120° within 300 u of the goal: 1.5 per 100 plans (12-04 10:20) → 20 / 28.5 / 17.6 (12-04 16:51, 19:33, 12-05 13:24). Fix (uncommitted): radius from route speed + latched `_isStoppingPastEnd`; test `UnderWay_JustPastTheEnd_StopsAheadWithoutTurningBack`. Navigation 464/464.

## Handed over (2026-12-04, from closed refactor plans)
- When this plan restructures `ShipNavigationService` / `FormationModel`: split their extra top-level types (`IShipNavigationAgent`, `ShipNavigationPlan`, `IShipNavigationService`; `FormationPoint`) into their own files, and drop their 9 method-level `ArgumentNullException` guards (`ShipNavigationService` 4, `FormationModel` 5). Rules: [[Rules/CODE_RULES]]. Sources: [[Done/Refactoring/Type_File_Split_And_Placement]], [[Done/Refactoring/Injection_And_Guard_Conventions]].

## References
- Pottinger, Coordinated Unit Movement / Implementing Coordinated Movement (gamedeveloper.com).
- Bjore, Formation Movement using Steering Circles — Game AI Pro 1 ch 21 (gameaipro.com).
- Reynolds, Steering Behaviors (red3d.com/cwr/steer); pure pursuit.
- Habrador/Self-driving-vehicle (MIT): Dubins, Hybrid A*. RVO2-CS (Apache-2.0). UnityHFSM (MIT). 0 A.D. `UnitAI.js` (GPL, read only).

## Progress
- Step 1 (2026-12-01): `ShipOrderRunner` lost `WatchForFight`, `_watchesForFight`, `_fightWatchTimer`, `FIGHT_WATCH_INTERVAL`; `ConcentrateFireAbility.CanRedirect` = `AttackMove | Hunt` (idle excluded). Manual (player) casts still order idle allies.
  - Tests changed: `ShipPursuitTests.AttackMove_EndedThenAnEnemyAppearsBeyondReach_StaysIdle` (was `…_ClosesOnlyOnAShip`); `ShipAbilityServiceTests.ConcentrateFire_AuthorityPreservesOrdersOnlyForAutomaticCasts` idle assertion.
  - Verified: compile clean; EditMode fixtures `ShipPursuitTests` 103/103, `ShipAbilityServiceTests` 83/83, `ShipAbilitySymmetryTests` 18/18, `ShipStopTests` 3/3 passed. Full suite not run.
  - Pending user check in game: idle ship after attack-move stays put; AI Concentrate Fire no longer pulls idle ships.
  - Reusable guidance: none yet; the idle rule moves to canonical docs with step 2 (stance).
- Fixes (2026-12-01):
  - Facing dwell: `ShipEngagement.FACING_DWELL_SECONDS` = 2 s; `ShipFacingDwell` in `IdleState`, `AttackMoveState`, `GuardState`, `HuntState`. Guns fire at once; explicit Attack turns at once.
  - Rear rows: `AttackMoveState.CLOSE_IN_DELAY_SECONDS` = 4 s; arrived ship with no enemy in own reach → `CloseIn()` to firing range of facing target; nothing left to face → `ResumeSlot()`; `IsComplete` false while closing.
  - Backward start: `IShipPathGraph.SetHeading(forward, turnRadius)`; `NavMeshEscapeJob` cost = distance + turnRadius × turn angle; `ShipRoutePlanner` sets it before `TryFindPath`.
  - Remaining 180° turns (goal really behind, mid-turn reversals) → step 5.
- Step 2 (2026-12-01): `UnitStance` {Defensive=0 default, Hold, Aggressive} on `UnitOrderModel`; `IUnitStanceFacade` (ship); `ShipStanceDecider` + `ShipStanceSituation` + `StanceIntent`; runner `TickStance` every 0.5 s, guard point = where a non-stance order ended, leash = `IWeaponComponent.AttackDistance`, return after `RETURN_DELAY_SECONDS` = 5 s quiet, 2 s dwell before acting.
  - Commands: `UnitActionId.StanceDefensive|StanceHold|StanceAggressive` (explicit, idempotent) → `AuthorityCommandSink` sets `IUnitStanceFacade`; `IPlayerUnitOrders.IssueStance`.
  - Save: `UnitOrderSave.stance` (old saves → Defensive). Network: `UnitOrderStateMessage.Stance`, `HostUnitOrderSender` tracks it, `ClientUnitOrderReceiver` applies it.
  - UI: 3 compact buttons (DEFEND/HOLD/AGGRESS, reused Guard/Stop/Hunt icons) under `CoreGameUi/ShipActions`, panel 274 → 329; `UnitActionsView.SetActiveStance` highlights the selection's shared stance.
- Verification (2026-12-01, EditMode): categories `Navigation` 451/451, `Composition` 40/40, `Networking` 139/139, `GameFlow` 240/240; fixtures `ShipStanceDeciderTests` 11, `UnitActionsPresenterTests` 9, `PlayerCommandSinkTests` 19, `UnitOrderSaveStanceTests` 2, `UnitActionsPrefabTests` 2, `BattleInputPrefabTests` 5, `PlayerOrderInputHandlerTests` 54 — all passed. `Ships` 652/653: `WeaponPowerBeaconPrefabTests` (Praetor alert lamps) fails from unrelated uncommitted ability work. Full suite not run.
- Stance removal (2026-12-01): stance-only files restored from `HEAD` (presenter, view, command sink, player orders, save, network, `UnitOrderModel`, `ShipOrderFacade`, `CoreGameUi.prefab`, their tests); stance types and tests deleted; runner lost `TickStance`, guard point and `IShipThreatSense`.
- Ping-pong facing fix (battle `Loading_20261201_132002`, 46k rows): look-mode bursts (≥3 reversals in 10 s) = 383, 290 in `AttackMoveState`; MC50 +90° → −122° → +138° in 0.12 s; Home One re-faced a new target on every re-issued order. Causes and fixes:
  - `ShipMoveComponent.LookAtTarget` chose bow-on per frame by `Dot(_solvedFacing, bearing) < 0` (broadside ≈ 90° → flips). Now decided at solve time: bow-on when solved facing > `STERN_FACING_DEGREES` = 100° off the target, leaves bow-on below 80° (`STERN_FACING_HYSTERESIS_DEGREES` = 20) for the same target.
  - `AttackMoveState` chose guns vs bow-on with one check (`CanEngage` held). Now `_isFacingWithGuns`: enter on plain reach, leave on held reach. Test `AttackMove_EnemyAtTheEdgeOfReachDoesNotFlipTheHullBetweenGunsAndBow`.
  - Route reversals 110 → 262 vs the 11:48 battle: 182 right after a new attack-move order while the hull was mid-turn (AI re-orders). Not fixed; step 5.
- Battle log check: Editor.log 13:12–13:58 has no exceptions or errors.
- AI siege overlap (2026-12-01, same battle): 76 AI ship pairs < 40 apart while stopped, 33 for ≥ 20 s (worst Gladiator pair 165 s). Order paths mixed: `path=strikeOverflow` (attack-move to the station centre), `retarget=new` (strike attack with offsets), `path=marker`, `path=hold`, `path=defensePoint`. Common cause: the spacing nudge (`ShipSpacingCoordinator` → `ShipMoveComponent.TrySettle`) refused every hop whose goal the planner moved (50/50 refusals; 174 unmoved hops went through) and never retried an unchanged failure.
  - Fix: `ShipMoveComponent.IsUsableSettleSubstitute` — a moved goal is taken within `SETTLE_SUBSTITUTE_RADII` = 2 hull radii of the asked spot, not behind the beam, and in gun reach; behind-the-ship substitutes stay refused. Test `CombatHold_SettleGoalMovedSlightlyAheadOfTheBeamIsTaken`; existing `CombatHold_SettleGoalMovedByThePlannerIsRefusedAndTheShipStays` still passes.
  - Not changed: overflow attack-move still targets the station centre; defense points are re-issued every 3–7 s and a ship already in reach holds where it is (`enter:hold`). Step 4 (group slots) replaces both.
  - Verified: `Navigation` 448/448; `Ships` 641/642 (same unrelated `WeaponPowerBeaconPrefabTests` Praetor failure). In-game siege check pending.
  - Battle 15:10 check: AI stacks ≥ 20 s fell from 14 to 8 pairs (shorter battle); settle refusals 50 → 12. User confirmed sieges look better.
- Spacing deadlock (2026-12-01, battle 15:10): broadside pairs stacked 7–34 apart for up to 120 s (player attack-move group and AI `Attack` on one station) with no settle at all. Cause: `ShipSpacingJob` lets only one ship of a pair yield; when its away-from-blocker slide was behind its beam the hop was refused, so neither ship moved.
  - Fix: `ShipSpacingJob.SlideGoal` slides ahead past the blocker when the away side is behind the beam. Test `AwaySideBehindHeading_SlidesAheadPastTheBlockerInstead` replaces `GoalBehindHeading_IsRefusedButStillReportsOverlap`.
  - Verified: `Navigation` 448/448. In-game check pending.
- Verification (after removal + facing fix): `Navigation` 447/447, `Composition` 40/40; fixtures `UnitActionsPresenterTests` 8, `PlayerCommandSinkTests` 18, `PlayerOrderInputHandlerTests` 54, `ReconnectOrderBaselineTests` 3, `UnitActionsPrefabTests` 2, `ShipAbilityServiceTests` 83 — all passed. `ShipMoveComponent` sticky bow-on has no unit test (MonoBehaviour); in-game check needed.
- Pending user checks in game: rear rows close in; passing squadrons/ships no longer swing hulls; no flip-flop broadside ↔ bow-on; no backward pivot near obstacles.
- Step 4a-1 (2026-12-01): slots no longer depend on receiver list order or cross.
  - `UnitOrderService.ById`: Move, AttackMove, capped Attack, Guard, WaypointMove, Retreat lay out slots in entity-id order (formation centre sums, greedy ties, `Array.Sort` of attack sides and pace clusters were order-dependent). Explicit-destination/offset overloads keep the caller's pairing.
  - `FormationModel.Untangle`: after greedy compact assignment, swap slot pairs while the summed path length strictly drops → no crossing paths; the point ship keeps the point. Covers player, AI (`EnemyUnitCommander`) and the one-row attack-move clump.
  - Tests: `UnitOrderServiceTests.GroupOrder_SameShipsInAnyListOrderGetTheSameSlots` (Move, AttackMove, Attack, Guard, Retreat), `FormationModelTests.CalculateCompactDestinations_PathsNeverCross` (5 seeds). Both failed with the fix disabled (Attack, Guard; 5/5 seeds).
  - Verified: `Navigation` 453/453, `BattleInput` 500/500, `EnemyAi` 918/918.
- Step 4a-2 open question (2026-12-01): a shared group route is not a drop-in change.
  - Ships fly at different heights and see different obstacles (`BuildNavigationContacts` filters by hull span); graphs are per clearance. One corridor must use every obstacle and the largest clearance → big ships lose fly-over paths and take longer detours.
  - A* runs only when the straight line is blocked, so one search per group saves little CPU; the gain is the group passing obstacles on one side.
  - Needs a group token from `ShipOrderRunner` (`_pace`) through `IShipMovement` to `ShipNavigationService.PlanRoute`.
  - No telemetry yet shows groups splitting around obstacles. Measure that first (log route side per cluster), then decide.
  - Logging added (2026-12-01, user chose "logging first"): `plan` telemetry rows end with `detour=(x,z)|none` (first path corner, `ShipMoveComponent.NotePlan`) and `group=<orderId>.<cluster>` when the ship is in a pace cluster (`ShipOrderRunner`). Report: `python Tools/BattleAudit/group_splits.py <…_ai_orders.csv>` — counts groups whose ships pass the same obstacle (corners < 1,500 apart) on opposite sides. Script tests: `Tools/BattleAudit/test_group_splits.py` 3/3. `Ships` 644/644.
  - Next: user plays a battle with group moves past asteroid fields → run the report → decide on 4a-2.
- Battle 16:01 (`Loading_20261201_160143`, 12 min) review and fixes (2026-12-01):
  - Group splits: 44 groups, 16 with ≥2 detours, 6 split — all AI, none human. Shared route (4a-2) parked unless splits show in game.
  - Hull turns at squadrons: 185 of 399 look turns (56 ≥ 90°). Victory I turned 148° to Y-Wings behind it that died 0.7 s later. Victory II turned 162° to a Nebulon-B behind it. Devastator: a sideways settle hop beside a station left it 135° off and needed a 120° turn back.
  - Decision (user): only anti-strikecraft escorts pick squadrons — `ShipEngagement.PicksStrikecraft(roles, class)` = `AntiStrikecraft` role, not `Carrier`, corvette/frigate (CR90/CR70, Tartan, Raider, Patrol Frigate, C-9979, CD-273, Carrack, Diamond, Lupus). Exposed as `IShipThreatSense.PicksStrikecraft` (`ShipThreatSense` reads `IShipData`); applied in `SelectThreat` (Idle, Guard), `AttackMoveState` facing (`SelectTarget` eligibility) and `HuntState`. Guns still fire at squadrons.
  - Point defense: every mount of family `PointDefense` (weapon types 14, 62, 80, 97) covers 360° (`WeaponHardPoint._isFullCircle` overrides the authored `yAxisRange`); 90 of 114 mounts had < 360°. Range 200 vs squadron weapons 60–80 → unchanged.
  - Turn cost: `IShipMovement.Forward`; `ShipEngagement.IsAhead` (≤ 100° off the bow). `AttackMoveEngagement.ShipFacingRank(inReach 12, ahead 6, preferred 3, threat 0–2)`; `SelectThreat` takes an enemy ahead before one behind whatever the threat rank.
  - Bow-on spacing: `ShipSpacingJob.BOW_ON_DEGREES` = 45; a bow-on ship spaces out along its bow (`Advance`), never sideways.
  - Tests: `PicksStrikecraft_OnlyAntiStrikecraftEscortsThatAreNotCarriers` (6 cases), `SelectThreat_ShipThatDoesNotPickStrikecraftNeverTargetsASquadron`, `SelectThreat_EnemyAheadBeatsAnAttackerBehindTheHull`, `SelectTarget_ShipFacingRankPutsAnEnemyAheadBeforeAPreferredOrThreateningOneBehind`, `BowOnHeldShip_SpacesOutAlongItsBow`; `HeldShip_SlidesSideways…` → `BroadsideHeldShip_SlidesSideways…`. No unit test for the point-defense arc override (MonoBehaviour built by injection).
  - Verified: `Navigation` 462/462, `Combat` 404/404, `Ships` 644/644, `Composition` 40/40. In-game check pending.
- Battle 17:08 (`Loading_20261201_170838`, 7 min, after commit `b73a68332`) and audit before 4b + step 5 (2026-12-01):
  - Squadron hull turns 187 → 13 (15.3 → 1.9/min); look ping-pong bursts 37 → 0; route reversals 262 (13:20) → 8; stacks ≥ 20 s 1 pair; settles 65/65 planned; group splits 3 (AI). Editor.log: no exceptions in play.
  - Remaining squadron turns: after-kill replacement (`ShipOrderRunner.FindReplacement`, "Attack target destroyed; checking contacts in weapons reach") chains Attack orders onto squadrons for big ships (Tector 617 → 728 → 274 …). User: leave for now (risk to escorts).
  - Audit vs proven approaches: planner = navmesh A* + funnel + tangent (Dubins CSC) routes; follower = exact arc tracking with a trapezoid speed profile (`ShipMovementTweenPlayer`); group = shared pace (`PaceCluster`, slowest speed + progress catch-up, Pottinger) + destination slots. Pure pursuit only helps paths that are not curvature-feasible; ours are → follower rewrite (step 5) not justified by data.
  - Remaining motion issue by data: route starts that pivot > 90° in place (111 of 713 plans; 34 turns ≥ 150°) when the goal is behind. Candidate: forward U-turn arc for ships under way, keep pivot from rest.
  - Open decision for the user: keep the follower, do targeted 4b (moving slots) only if formations break in transit.
- Step 5 trial (2026-12-01, user: "let's try full rewrite and see"):
  - `ShipPursuitFollower` (plain C#, deterministic): carrot at max(`MIN_LOOKAHEAD` 8, speed × `LOOKAHEAD_SECONDS` 1.5) ahead on the route; yaw via `ShipRotationKinematics.StepYaw`; speed = min(route speed, arrival √(2·a·d), turn limit ω/κ with κ = max(2 sin α / L, route curvature)), crawl floor a/4; progress = nearest route point within one lookahead ahead (monotonic). At rest with the route > `PIVOT_START_DEGREES` 60° off → pivot in place; under way → forward U-turn. Snaps to the end within `SNAP_DISTANCE` 2.
  - `ShipMovementTweenPlayer(…, usePursuit)`: route ticks go through the follower; a new route keeps speed and yaw rate; `BrakeForReplan` → `Brake()`. Hyperspace, look-at, bank and route line unchanged. `ShipMoveComponent` skips the brake-before-replan in pursuit mode.
  - Switch: `ShipMoveComponent.usePursuitFollower` (serialized, default true; untick on a prefab to compare with the legacy player). Legacy tests keep `usePursuit: false`.
  - Tests: `ShipPursuitFollowerTests` (6: straight arrival within limits, determinism, pivot from rest, U-turn under way without stopping or reversing, arc cross-track < 10 % of radius, brake), `ShipNavigationServiceTests.PursuitFollower_ReplanOffTheBowKeepsMovingInsteadOfBraking`.
  - Verified: `Navigation` 469/469, `Ships` 644/644, `Composition` 40/40.
  - Risk: pursuit cuts inside route arcs (no clearance re-check) — watch ships clipping asteroid fields or station hulls on tight detours.
  - 4b (moving slots) not started: test the follower alone first, one change at a time.
- Pursuit trial battles (2026-12-01): 18:00 (user Rebellion, 4.4 min) and 18:04 (user Empire, same fleet as 17:08, 8.2 min). User: "generally no issue"; Empire ships "regrouping too much".
  - Editor.log: no exceptions in either match (the `TryTierDSpawn` NRE appears only during EnemyAi test runs).
  - Route "reversals" 1.2 → 16–34/min are follower steering noise (89 of 134 under 5°; 9 ≥ 90°). Fix: `ShipMovementTweenPlayer.REVERSAL_EVENT_DEGREES` = 5 — reversals under 5° are no longer logged.
  - Overlaps ≥ 20 s: 1 pair; group splits 11–13 (AI only).
  - Regrouping: attack-move repositioning per order equals the legacy 17:08 battle (close-in to slot 0.8–0.9, pull-back 0.2–0.35, close-to-range 0.7–1.1 per user order), so the follower did not cause it. Candidates: `AttackMoveEngagement` pull-back (a front ship that stops short holds every ship behind it) and ships flying back to their slot after a fight (`move:closeIn`). User to confirm which one they saw.
  - Bug fixed: a refused close-in (goal inside the 5-radius arrival tolerance; planner returned a stationary plan) was re-sent every 4 s without moving (Gladiator 663–679 s). `AttackMoveState.CloseIn` skips the same target while the ship has not left its last close-in start. Test `AttackMove_CloseInThePlannerRefusesIsNotResentWhileTheShipHasNotMoved` (fails without the guard: 5 sends).
  - Verified: `Navigation` 470/470, `Ships` 644/644.
- Replay battle 18:42 (`Loading_20261201_184228`, user Empire, same save and orders, 8.6 min): regrouping = attack-move pull-back.
  - Player 48 pull-back moves vs AI 18; 25 re-pulls within 10 s (12 ships); 11 of 48 behind the bow; 34 in minute 8 after two re-orders west (470 s, 489 s). A Quasar Fire's goal switched 5× in 25 s between its slot and points held by members still fighting at the old order's spot.
  - Editor.log clean; stacks ≥ 20 s: 2 (AI); splits 4 (AI).
  - Decision (user): remove the pull-back. Removed `AttackMoveEngagement.SetPullBack/ClearPullBack/TryGetPullBack/GetPulledGoal/SAME_LAYER_HEIGHT` and `AttackMoveState.FollowPullBack/GetGoal`; each ship flies to its own slot and stops only for an enemy in its own reach. Enemy AI strike-cycle "pull back" (`EnemyStrikeCycleModel`) is unrelated and unchanged.
  - Tests: removed 4 engagement pull-back tests and 2 state pull-back tests; added `AttackMove_RearShipKeepsFlyingToItsSlotWhenAGroupmateStopsShort`.
  - Verified: `Navigation` 469/469, `Combat` 400/400, `Ships` 645/645, `EnemyAi` 932/932. In-game check pending (risk: a short-range rear ship may pass a front ship that stopped early).
- Battle 19:07 (`Loading_20261201_190724`, 25 min; user Republic incl. Mandator and Heavy Dreadnoughts vs 3 AI): "dreadnought rotates too much", "enemy rotates too".
  - Enemy rotation: AI Player 3 `path=defensePoint` sent 2,511 orders; 1,068 re-orders < 1 s apart moved the destination > 200 (Dispatcher 613 cycled four points around one station every ~0.5 s). Cause: `EnemyTaskForceExecutor.ExecuteDefense` gave slots by index in the station-distance order, which changes as ships move. Fix: committed defenders sorted by `EntityId` after `SelectInterceptors` (`BY_ENTITY_ID`). Test `DefendBase_RingSlotsStayWhenDefendersChangeTheirDistanceOrder` (fails without the fix).
  - Mandator: 104°/min heading change, the lowest of all types; no fix needed.
  - Heavy Dreadnought (352°/min): hull swings followed squadron targets — after-kill replacement chained Attack onto Vultures/Coyotes (battle-wide 103 of 266 replacements were squadrons) and automatic Assault opened on Coyotes / Asajj Ventress (132° turn). Fix: `IShipAbilityFacade.PicksStrikecraft` (default true; `ShipAbilityFacade` = `ShipEngagement.PicksStrikecraft(roles, class)`), used by `ShipOrderRunner.FindReplacement` (`MayReplaceWith`) and `AbilityTargetCoordinator.FindFreeTarget`. Escorts (CR90, Carrack, CD-273 …) and squadrons unchanged; player-picked and ordered targets unchanged.
  - Tests: `Attack_TargetKilled_AShipThatIsNotAnEscortNeverTakesASquadronNext`, `OnlySquadronsInRange_OnlyAnEscortCasterOpensOnThem` (2 cases).
  - Verified: `Abilities` 301/301, `Navigation` 470/470, `Ships` 645/645, `EnemyAi` 933/933. Editor.log: no battle exceptions.
- Dreadnought rotation (2026-12-01, user: "dreadnoughts must not rotate too much"; battle 19:07): Praetor 129°/min, Mandator 104°/min; ~1,000° each turned while flying attack approaches vs < 200° while holding. Praetor weaved 30° → 179° → −151° → 159° … for 95 s at ~2 units/s on a route 123° off its bow, then ±50° on the next approach.
  - Cause: `ShipPursuitFollower` crawl floor (a/4) kept slow-turning hulls (Praetor 5°/s, Mandator 3°/s) faster than their turn allows, and the carrot (≥ 8, 1.5 s of travel) sat deep inside the turning circle (Praetor ~286 at 25) → overshoot, circling, weave.
  - Fix: crawl floor removed; turn limit uses the real aim distance; lookahead ≥ `LOOKAHEAD_TURN_RADII` 0.5 × turning radius; a nearly stopped ship (`PIVOT_SPEED`) with the route > 60° off pivots in place.
  - Tests (fail before the fix: 12 and 13 heading reversals): `SlowTurningShip_RouteFarOffTheBowAtCrawlSpeed_ArrivesWithoutCircling`, `SlowTurningShip_StartingBesideAStraightRoute_JoinsItWithoutWeaving`.
  - Verified: `Navigation` 472/472, `Ships` 645/645, `Composition` 40/40. In-game check pending; if holding dreadnoughts still turn too much, next lever = wider facing dead zone for the Dreadnought class.
- Battle 20:00 (`Loading_20261201_200039`, 36 min; user Separatist incl. Malevolence, Recusant Dreadnoughts, Lucrehulks; after the 19:07 fixes):
  - Confirmed: defense-point flips 1,216 → 0; squadron after-kill picks 103 → 9 (escorts only); route reversals ≥ 90° 25.2 → 6.1/min. User dreadnoughts: Malevolence 144°/min (mostly holding + ability facing), Recusant Dreadnought 91, Lucrehulk 111. Editor.log: no battle exceptions.
  - AI churn left: `path=defensePoint` ↔ `path=hold` 240 flips > 500 apart within 5 s (all three AI). Cause: `ExecuteDefense` committed the N nearest ships; ships passing each other at the edge flipped between defender and reserve (gather point). Fix: `CompareDefenseDistance` ranks current defenders first (`IsDefending`). Test `DefendBase_ADefenderStaysCommittedWhenAReserveShipComesNearer` (fails without). Smaller pairs remain (hold/marker/strikeOverflow 20–30 each).
  - Follower bug: a route whose end is behind and within the lookahead was treated as "past the end" → stop facing away / flicker (552 route turn starts logged without a new order; Acclamator 438 looped ~100 around a goal 47 behind). Fix: `isPastEnd` only after progress reaches the end; a ship under way with the end behind and closer than 2 turning radii brakes (sticky `_isBrakingToTurnBack`) and pivots; no completion while braking to turn back. Test `UnderWay_GoalJustBehindInsideTheTurningCircle_BrakesAndTurnsInPlace` (travel < 130; was 202).
  - Verified: `EnemyAi` 936/936, `Navigation` 473/473, `Ships` 645/645, `Composition` 40/40.
- Post-refactor check (2026-12-04, 191 commits after `7b22a72e0`; battle `Loading_20261204_102031`, 39 min): every behaviour fix found at its new location via Serena (`Battle/...` folders; defense orders now `EnemyDefenseOrders` + shared `EnemyTaskForceMemory`; facing rank in `AttackMoveRules`). Battle: defense/hold flips gone, squadron after-kill picks 7 (escorts only), big route starts 32.5 → 18.4/min, Editor.log clean.
  - Stacked-ships metric (same player, stopped, centres < 40) ignores height layers → likely false positives; user saw no stacking. On hold.
  - AI order source conflicts (marker ↔ strikeOverflow 220): user fixes outside this plan.
  - Fix: AI strike orders against a squadron (`retarget=new`) sent Nebulon-Bs after squadrons (93 hull turns). `EnemyStrikeOrders.SplitStrikeOverflow` now moves ships whose `IAbilityCasterFacade.PicksStrikecraft` is false into the overflow attack-move. Test `LocalFight_AgainstASquadronOnlyEscortsAttackItAndTheRestAttackMoveToIt` (fails with the rule off). `EnemyAi` 948/948, `DependencyDirectionTests` 4/4.

## Files
- `Assets/Scripts/Entities/Ship/Orders/ShipOrderRunner.cs`
- `Assets/Scripts/Entities/Ship/StateMachine/IdleState.cs`
- `Assets/Scripts/Services/ShipAbilities/Abilities/ConcentrateFire/ConcentrateFireAbility.cs`
- `Assets/Scripts/Components/Ship/Movement/ShipMovementTweenPlayer.cs`
- `Assets/Scripts/Services/ShipNavigation/ShipSpacingCoordinator.cs`
