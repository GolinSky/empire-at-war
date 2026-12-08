---
category: Bugs
status: todo
created: 2026-12-08
---
# Enemy AI Fleet Quality, Spawn Facing and Platform Placement

Rules for every step: [[Rules/ENEMY_AI_CHANGE_RULES]]. Structure: [[Review/Refactoring/Enemy_AI_Layers_And_Group_States]].

## Goal
- The AI fields strong ships (Anchor, CapitalCarrier, SuperHeavy) in the mid and late game. SuperHeavy matters most against stations.
- A landed ship faces the enemy it lands against. Player auto-facing and AI landing use one rule.
- A paid platform never retries placement forever.

## Evidence (user review 2026-12-08)
- Battles: `Loading_20261208_103424` (build exe, 53 min, Empire AIs Player1 + Player3), `Loading_20261208_015149` (47 min, full row set). Folder: `LocalLow/GolinSkyCompany/EmpireAtWar/BattleTelemetry`.
- Both Empire AIs: purchase capacity 236–240 / 240 from minute ~10 to the end; live 111–120 / 120; bank 47k–152k average per 10 min.
- Venators: Player1 bought 5 at min 6.6–9.8, landed at 7.7, 9.8, 21.5, 27.3, 27.4. Player3 bought 8 at 5.6–11.1, landed 6.7–22.0. None bought after min 11.1.
- After min 20: purchase → landing median 5–10 min, p90 15–27 min. ~73 bought units per Empire AI never landed.
- First 10 min (`015149`, Empire): 43 of 69 ship purchases through the fallback pick, 6 through the fleet plan (attribution by row timing, approximate). At min 10: LightCarrier 16 / want 2, Line 17 / 4, Anchor 0 / 1, CapitalCarrier 0 / 2.
- Wave stayed 1 for 40 of 47 min → SuperHeavy wanted 0. No Executor or Viscount bought in either battle.
- Spawn heading: one value per AI for all 471 matched landings (50°, −70°, −130°) = own station → map center.
- `placementDeferred`: 1,622 rows in 53 min, all `refund=0.0`; Player1 976 rows from min 14.6 to 52.7, median gap 0.4 s.

## Findings

### F1 — Template (user request: Rich = Anchor 3, CapitalCarrier 4, LightCarrier 2, Line 4, Artillery 2, Screen 1, Bombers 10, Fighters 4, SuperHeavy 2)
- Numbers are counts per wave, not ratios: target = count × wave (`EnemyFleetPlanModel.GetTarget`). The shares still act as a ratio.
- `SuperHeavy` target = count × (wave − 1) → 0 in wave 1. With a bigger wave, wave 2 comes later → the new count buys nothing without a rule change.
- `MaxCount`: Executor 1, Viscount 1 (ViscountPrototype 3). Empire can never own 2 SuperHeavy.
- Executor: 70,000 credits, capacity 50 of 120 live, level 5. Viscount: 80,500, capacity 50.
- Rich bill at cheapest grades (decides the tier): Empire 53,100 → 66,900; Rebellion 57,900 → 74,550. Rebellion AIs had ~50k wave budget in `015149` → they stay Medium (Anchor 1, CapitalCarrier 1) and see no change.
- One Rich wave at Quality grades: Empire 169 → 221 capacity, Rebellion 121 → 174, against 120 live.

### F2 — Reserve 240 → 480 (user request)
- `EnemyPurchaseMath.RESERVE_FLEETS = 1` → purchase limit = 120 × 2. 480 = `RESERVE_FLEETS = 3`.
- The reserve lands **smallest hull first** (`EnemyDeploymentService.CompareHullSize`, passed as `shipDeployOrder`). A freed live slot goes to the smallest held ship; big ships wait longest.
- A bigger reserve alone → more small ships queued ahead of the strong ones. Landing order must change with it.
- `FreeRoomForSavedShip` refunds held ships cheapest first to make room; keep.

### F3 — Platform placement (`placementDeferred`)
- `EnemyDeploymentService` (structure branch): no spot → `RecordDeferred(request, 0)` + `_builds.RetryStructurePlacement(request, 5 s)`. No timeout, no refund while the AI can produce. Audit item P12, still open.
- Each stuck platform retries every 5 s; ~4 stuck at once → a row every 0.4–0.8 s. The money is spent and the platform never appears.
- Each retry runs a full search: average 5,614 candidates and 494 safety checks per `placement-search` row (`015149`).
- Why no spot (`defensePlacementBlocked`, 61 rows, 5,856 candidates): `excluded` 4,694 (80%), `unsafe` 537, `outOfBounds` 306, `blocked` 12, `occupied` 0. Zones had 0 platforms of a limit of 1–3.
- `excluded` = near a recently destroyed position, or hazard blocks reinforcement, or inside a `StructureExclusion` area + clearance radius. Which one: not logged.
- The zone search tests 3 rings × 32 points in a band 24 units deep at zone radius + placement radius + 12 (`RING_COUNT 3`, `RING_SPACING 12`). Likely the band sits inside an exclusion area. Not verified.

### F4 — Spawn facing
- AI: `EnemyDeploymentService` → `_shipFactory.Create(Owner, type, position)` → `ShipSpawnPose.Hyperspace` (no rotation) → `ShipMoveComponent` uses `ISpawnFacing.GetRotation(owner)` = station → map center.
- Player: preview auto-yaw = `ISpawnFacing.GetEnemyFacing(owner, position)` = toward the hostile station nearest the owner's own, chosen once and never switched (`SpawnFacingService`). Manual drag or turn keys override it (`ReinforcementFacing`). It ignores where the fight is: the "works bad" part.
- Flank landings (26): median 31° off the enemy, worst 141°. Home-defense landings: 42 of 179 more than 90° off the rally point.
- `ShipFactory.Create(owner, type, position, rotation)` and `IReinforcementSpawnRule.CanSpawnShip(owner, type, position, rotation)` exist. `ShipSpawnClearance.GetFootprint` tests the footprint with `GetRotation(owner)` → must use the same rotation the ship gets.

### F5 — Early fallback fills the cap (found in the logs, not in the user's list)
- `usePlan = _plan.UsesFleetPlan(critical, needsCaptureWings)`; while false the counter and `TrySelectShip` paths buy with no job targets.
- Result: light carriers and line ships fill the first 120 capacity; the cap then blocks the Quality anchors.

### F6 — Telemetry gaps
- Release builds write no `fleetPlan`, `shipLost`, `stateSwitch`, `spawnAttempt` rows → a build-exe battle cannot show job and grade picks.
- No row lists ship types per task group.
- `start` rows in `_ai_orders.csv` log heading 0.

## Decisions (user)
- [ ] D1 SuperHeavy: template count 1 (MaxCount is 1) + it joins wave 1 once Anchor and CapitalCarrier targets are filled. Recommended. Alternative: raise `MaxCount` (balance change).
- [ ] D2 Medium template follows the same direction (proposal: Anchor 2, CapitalCarrier 2, Line 2, Artillery 1, Bombers 5, Fighters 2). Recommended, or Rebellion-budget AIs never see the change.
- [ ] D3 Landing order: strongest job first (SuperHeavy, Anchor, CapitalCarrier, then the rest) once the AI holds an outer zone; smallest-first stays for the opening. Recommended with the 480 reserve.
- [ ] D4 Fallback pick respects the plan's job targets (no job above 1.5 × target outside a critical station). Recommended.
- [ ] D5 Paid platform with no spot for 60 s → full refund, then a 60 s pause before that platform kind is bought again. Recommended.

## Implementation (one behaviour change per commit; compile per step; tests on request)
### Step 1 — Measure first
- [ ] `Tools/BattleAudit/fleet_report.py <yyyyMMdd_HHmmss>`: purchases by job and grade per 10 min, purchase path, capacity and bank, purchase → landing wait, spawn heading against target, deferral counts. Source: the scratch scripts of this review.
- [ ] Telemetry (fields added, none renamed): `groupRoster` row (group, kind, state, ships by job:grade, every 60 s); `defensePlacementBlocked` splits `excluded` into `destroyed`, `hazard`, `exclusionArea`; `deployment` adds `facing` and `faceAt`.
- [ ] Find why release builds drop `fleetPlan` and stability rows; record the reason here before changing it.

### Step 2 — Spawn facing (F4)
- [ ] `ISpawnFacing.GetLandingFacing(owner, position)`: toward the strength-weighted center of visible hostile ships within one engagement radius of the position; none → today's `GetEnemyFacing`. Hostile positions come from a Battle-owned source (vision or team contacts), not from `EnemyAi` (dependency rule R3).
- [ ] Player preview auto-yaw calls it; manual turn still wins.
- [ ] AI landing passes a rotation to `ShipFactory.Create`: flank → the enemy point; drop → the threat; rally landing → the rally point; else `GetLandingFacing`.
- [ ] Landing point search tests clearance with that same rotation.
- Tests: `Navigation` (facing), `Economy` (player placement), `EnemyAi` (landing).

### Step 3 — Platform placement (F3)
- [ ] D5 refund and pause; `HasPlatformInProgress` no longer blocks later platforms behind a stuck one.
- [ ] Read the split counters from step 1 on one battle, then fix the search band (deeper rings or start outside the exclusion area). One commit after the evidence.
- Tests: `EnemyAi`, `Economy`.

### Step 4 — Template data (F1; rule 1: data only)
- [ ] `FleetTemplatesData` asset (guid `e290fbe7493f47f4f9c9a9fc754d186e`): Rich = Anchor 3, CapitalCarrier 4, LightCarrier 2, Line 4, Artillery 2, Screen 1, BomberStrike 10, FighterCover 4, SuperHeavy per D1; Medium per D2. Edit through the Unity API, `SetDirty` + `SaveAssets`.
- Tests: `EnemyAi`, `Balance`. No tuned number pinned in a test.

### Step 5 — SuperHeavy joins wave 1 (D1)
- [ ] `EnemyFleetPlanModel.GetTarget`: SuperHeavy counts from wave 1 once Anchor and CapitalCarrier reach their targets. The capacity-fit rule stays.
- Tests: `EnemyAi` (`EnemyFleetPlanModel` fixture).

### Step 6 — Reserve 480 and landing order (F2, D3)
- [ ] `EnemyPurchaseMath.RESERVE_FLEETS` 1 → 3. Check every reader of `GetPurchaseCapacityLimit` and the must-spend rule.
- [ ] `shipDeployOrder`: strongest job first after the opening; smallest hull first during it.
- Tests: `EnemyAi`, `Composition`.

### Step 7 — Fallback respects job targets (F5, D4)
- [ ] `EnemyShipPicker.TrySelectShip` and the counter pick skip a job above 1.5 × its target unless a station is critical.
- Tests: `EnemyAi` (`EnemyProductionStrategyTests`).

## Edge Cases
- SuperHeavy capacity 50 of 120 live: it lands only when 50 are free → D3 landing order must hold the slot for it, not fill it with small ships.
- Bigger Rich bill → an AI between the old and new bill drops to Medium → D2.
- Facing toward a hostile center inside the landing footprint (distance ≈ 0) → fall back to `GetEnemyFacing`.
- Online: the landing rotation must come from data the host has; clients receive the spawned pose.
- A refunded platform must release its reserved unit and its defense flags (`_defenseFlags`), as the no-base branch does today.

## Verification
- Per step: `unity recompile --json` 0 errors; related categories only, on user request.
- Before/after: `fleet_report.py` on one battle per step that changes behaviour (steps 2–7).
- Acceptance (user): one skirmish vs Empire AI. Strong ships land by minute 20–30; flank landings face the fight; no platform stuck for minutes.

## Reusable guidance
- [[Rules/ENEMY_AI_CHANGE_RULES]] written 2026-12-08 from this review (10 rules + tuning facts).
