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
- [ ] 4. `PlanGroup` + `Sample()`; replace per-ship plans and `ShipSpacingCoordinator` corrections.
- [ ] 5. Pure pursuit follower replacing the flag-based route player.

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

## Files
- `Assets/Scripts/Entities/Ship/Orders/ShipOrderRunner.cs`
- `Assets/Scripts/Entities/Ship/StateMachine/IdleState.cs`
- `Assets/Scripts/Services/ShipAbilities/Abilities/ConcentrateFire/ConcentrateFireAbility.cs`
- `Assets/Scripts/Components/Ship/Movement/ShipMovementTweenPlayer.cs`
- `Assets/Scripts/Services/ShipNavigation/ShipSpacingCoordinator.cs`
