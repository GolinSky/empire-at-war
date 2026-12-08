---
category: Bugs
status: in-progress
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
- Verified cause chain: `EnemyProductionService.AdvanceBuilds` → `EnemyBuildQueue.Advance(shipDeployOrder: CompareHullSize)` orders each tick's ready ships smallest hull first → `EnemyDeploymentService.CanDeployByCapacity`: the first ship that does not fit becomes `_capacityWaiter` (`??=`) → with smallest-first that is the smallest held ship, so freed live capacity is kept for small ships; a big ship needs free room no small ship takes, which never happens at 111–120/120 live.
- A bigger reserve alone → more small ships queued ahead of the strong ones. Landing order must change with it.
- `FreeRoomForSavedShip` refunds held ships cheapest first to make room; keep.
- Readers of the purchase limit (`GetPurchaseCapacityLimit` / `PurchaseCapacityLimit`), none changed: `EnemyPurchaseRules` (`CanReserve`, `FitsRemainingCapacity`), `EnemyProductionService.TryReserveAndSpend` + `AssaultCapitalFits`, `EnemyProductionStrategy` (`SavedShipRoomNeeded`, ship-wait row), `EnemyShipPicker.GetReplacementPrice` + capacity row, `EnemyFleetPlanPicker` (`free`, `FleetPlanSaving.CanFitAtCap/IsWaitedFor`). `IsAtUnitCap` = an affordable choice that no longer fits the purchase limit → still "can buy no more ships", now at 480; `EnemyMustSpendRule`, platforms at cap, `EnemyFleetSituationAssessor`, `EnemySuperWeaponController` read that flag unchanged. `EnemyFieldCapacityRule`, `GetReinforcementBudget` and `allowLoneUnit` read the live cap (120), unaffected. No loop or buffer per reserved unit; the surplus loop ends on pipelines and per-type queue limits.

### F3 — Platform placement (`placementDeferred`)
- `EnemyDeploymentService` (structure branch): no spot → `RecordDeferred(request, 0)` + `_builds.RetryStructurePlacement(request, 5 s)`. No timeout, no refund while the AI can produce. Audit item P12, still open.
- Each stuck platform retries every 5 s; ~4 stuck at once → a row every 0.4–0.8 s. The money is spent and the platform never appears.
- Each retry runs a full search: average 5,614 candidates and 494 safety checks per `placement-search` row (`015149`).
- Why no spot (`defensePlacementBlocked`, 61 rows, 5,856 candidates): `excluded` 4,694 (80%), `unsafe` 537, `outOfBounds` 306, `blocked` 12, `occupied` 0. Zones had 0 platforms of a limit of 1–3.
- `excluded` = near a recently destroyed position, or hazard blocks reinforcement, or inside a `StructureExclusion` area + clearance radius. Which one: not logged.
- The zone search tests 3 rings × 32 points in a band 24 units deep at zone radius + placement radius + 12 (`RING_COUNT 3`, `RING_SPACING 12`).

#### Verified cause chain (2026-12-08, code + `015149` rows)
- Cause 1, zone inside a hazard. Map row `hazard,0,…,bounds,44.7,-2790.2,size=1897.5x1897.5`; capturable zone 5 at (38.7, −2796.2). 51 of 61 `defensePlacementBlocked` rows are this zone: Player2 39 rows (min 4.4–47.1) `firstRing=376.7`, `excluded=96` of 96; Player1 12 rows (min 25–26) `outOfBounds=17`, `excluded=79`. Ring band 377–401 from the zone lies wholly inside the hazard box (half size 949).
  - Chain: `EnemyStructurePlacementService.TryGetDefensePosition` → `TryGetZonePosition` → `TryGetHeldZonePosition` → `EnemyPlacementSearch.TryGetPositionNear` → `IsPlaceable` → `IReinforcementSpawnRule.IsOpenForStructure` → `IsOpen` → `!IHazardService.BlocksReinforcement` false for every candidate. In `RecordDefenseBlocked` bounds, vision and `blocked` pass first, so `excluded` = destroyed point, hazard or `StructureExclusion` only; 96 of 96 at a zone with no losses there → hazard (exact shape not in the map csv; the split counters confirm it next battle).
  - Nothing remembers that the zone can never take a platform: `CanBuildDefense` asks the same search each evaluation, the zone stays a platform target, each paid platform is placed elsewhere or retries.
- Cause 2, one spot sold several times: real. `CanBuildDefense` (`EnemyProductionStrategy`) allows a platform while one is queued when `MustSpend` or `shipBlockedByCapacity`; at the cap (236–240/240 from min ~10) `EnemyStructurePicker.IsPlatformTierReady` also skips the tier interval. Its spot check `TryGetDefensePosition` counts only placed platforms (`EnemyPlatformQuota.CountPlatforms` reads `AiWorldSnapshot.Structures`). Platforms bought and still in the queue or waiting for placement count nowhere → every evaluation sees the same free spot.
  - Evidence `103424` Player1: Xq6 at 673.7 + 674.7 s, Empress 683.8 + 699.9, GolanIII 727.2 + 782.1, five platforms at 933.1–936.8 s. Repair platforms the same: `TryGetRepairPlatformPosition` ignores bought repairers, so two are bought for one uncovered platform; the second finds it covered → 353 `Xq6Repair` deferred rows.
- Stuck result: `EnemyDeploymentService.TryGetStructurePosition` → no spot → `RecordDeferred(request, 0)` + `RetryStructurePlacement(5 s)`, forever while the AI can produce; the placement keeps the purchase flags (`firstOnly`), so other valid places are not tried.
- Miners use `TryGetPosition` (station → own zones → map-wide): no dead end, but each failed retry repeats the map-wide search. Second station: position checked at purchase and placement, 10 s retry; same cost, no dead end found in the logs. Satellites and battle asteroids are capture-site builds (`EnemySiteConstructionController`), not this search.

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
- [x] D1 (user 2026-12-08): Rich template takes the user's numbers as written, SuperHeavy 2 included. The job joins wave 1 once Anchor and CapitalCarrier targets are filled.
  - A dreadnought can be bought once per type (user 2026-12-08) → Empire fields 1 (Executor); Rebellion 2 only as two different types. The unfillable rest of the SuperHeavy target must never hold the wave count or block other jobs.
- [x] D2 (user 2026-12-08): Medium template → Anchor 2, CapitalCarrier 2; its other counts stay.
- [x] D3 (user 2026-12-08): after the opening the strongest held ship lands first; smallest-first stays for the opening and home defense. Applied with the 480 reserve.
- [x] D4 (user 2026-12-08): fallback pick respects the plan's job targets (no job above 1.5 × target outside a critical station).
- [x] D5 (user 2026-12-08: no refund-and-pause; fix placement). Done instead:
  - A place (held zone, station ring) whose every ring candidate is outside the map, in a reinforcement-blocking hazard or in a structure-exclusion area is no platform target and is not searched (`EnemyClosedPlatformPlaces`, rechecked every `CLOSED_PLACE_RECHECK_SECONDS` 30 s; row `platformPlaceDropped`).
  - A bought platform holds the spot found at purchase (`EnemyPlatformQuota` claims via `HoldPlatformSpot`) until placed or refunded; a held repairer covers its armed platform.
  - A paid platform with no spot at its own place → `TryGetPaidPlatformPosition`: any held zone or the station ring up to the at-cap limits, then the base structure search (station, own zones, map). A failed map-wide search waits `PAID_PLATFORM_MAP_SEARCH_RETRY_SECONDS` 30 s.
  - Temporary causes keep the 5 s wait: hostiles in reach (`unsafe`), fog (`notVisible`), occupied spot, big-platform stand-off.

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
- [x] `defensePlacementBlocked` splits `excluded` into `destroyed`, `hazard`, `exclusionArea` (`06a9e9bc7`).
- [x] Closed places dropped as platform targets + `platformPlaceDropped` row (`a0b28ffed`).
- [x] A bought platform holds its spot; gate cannot sell one spot twice (`2fd3bcae2`).
- [x] Paid platform falls back to the next valid place; map-wide retry throttled (`bd46d5d36`). A stuck platform no longer exists while any place is open, so `HasPlatformInProgress` no longer blocks behind one.
- Run 1 verification 2026-12-08: `unity recompile` 0 errors on the final commit; every commit compiled with csc against the project csproj (0 errors). Tests NOT run: the runner was blocked by another session's active test run (exit 2). Pending: `EnemyAi`, `DependencyDirectionTests`, `Economy`.
- [ ] Before/after on a new battle: `platformPlaceDropped` rows, `placementDeferred` count, split counters (user battle).
- Tests: `EnemyAi`, `Economy`.

### Step 4 — Template data (F1; rule 1: data only)
- [ ] `FleetTemplatesData` asset (guid `e290fbe7493f47f4f9c9a9fc754d186e`): Rich = Anchor 3, CapitalCarrier 4, LightCarrier 2, Line 4, Artillery 2, Screen 1, BomberStrike 10, FighterCover 4, SuperHeavy per D1; Medium per D2. Edit through the Unity API, `SetDirty` + `SaveAssets`.
- Tests: `EnemyAi`, `Balance`. No tuned number pinned in a test.

### Step 5 — SuperHeavy joins wave 1 (D1)
- [ ] `EnemyFleetPlanModel.GetTarget`: SuperHeavy counts from wave 1 once Anchor and CapitalCarrier reach their targets. The capacity-fit rule stays.
- Tests: `EnemyAi` (`EnemyFleetPlanModel` fixture).

### Step 6 — Reserve 480 and landing order (F2, D3)
- [x] `EnemyPurchaseMath.RESERVE_FLEETS` 1 → 3; readers checked, none changed (F2) (`1887f87db`).
- [x] Landing order (`2def26e83`): after the opening (`!landingOpeningFleet && !defendHome`) `CompareStrength` = price desc, then hull asc; opening and home defense keep `CompareHullSize`. The strongest held ship that does not fit is the capacity waiter; smaller ships land only when both fit, for at most `EnemyDeploymentRules.STRONGEST_SHIP_HOLD_SECONDS` 180 s, then one fitting ship lands and the hold restarts. A fleet emergency (`TryGetFleetEmergency`) and a station defense skip the hold. Rows: `deployment` + `sincePurchase`, `order`; `landingHeldForStronger` once per hold.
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

## Rollout (user 2026-12-08: Opus subagents complete the plan; main session checks each run)
| Run | Steps | State |
|---|---|---|
| 1 | Step 3 (platform placement, cause fixed, no refund scheme) + step 6 (reserve 480, landing order) | running |
| 2 | Step 2 (spawn facing) + step 4 (template data) + step 5 (SuperHeavy from wave 1) | after run 1 is checked |
| 3 | Step 7 (fallback respects job targets) + step 1 (`fleet_report.py`, `groupRoster` row, release-build rows) | after run 2 is checked |

- One run at a time: one Editor, one git index.
- Each run ends with `EnemyAi` + `DependencyDirectionTests` and the categories of the code it touched.

## Verification
- Per step: `unity recompile --json` 0 errors; related categories at the end of each run (user allowed test runs for this plan).
- Before/after: `fleet_report.py` on one battle per step that changes behaviour (steps 2–7).
- Acceptance (user): one skirmish vs Empire AI. Strong ships land by minute 20–30; flank landings face the fight; no platform stuck for minutes.

## Reusable guidance
- [[Rules/ENEMY_AI_CHANGE_RULES]] written 2026-12-08 from this review (10 rules + tuning facts).
