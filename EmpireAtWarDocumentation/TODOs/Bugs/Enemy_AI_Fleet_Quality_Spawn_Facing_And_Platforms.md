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
- Was: `SuperHeavy` target = count × (wave − 1) → 0 in wave 1.
- Run 2 (2026-12-08, `37a7d35ce`): `GetSuperHeavyTarget` = 0 until Anchor and CapitalCarrier stand at their current-wave targets (`IsTargetReached`: filled ≥ target, or nothing of the job offered); then min(count × wave, owned + offered super-heavy types). Wave count, `HasOpenJobs`, `GetBill` still skip SuperHeavy; the fits-after-one-loss rule (`TrySelect`: limit = free + largest own capacity) unchanged.
  - Count 2 with one buyable type (Empire, Executor `MaxCount` 1): target 1 before purchase, = owned after (type blocked) → deficit 0, never picked, no saving, no wave held.
  - The gate closes again when the wave advances (Anchor target grows) and opens when the new anchors are bought.
- Template asset `Assets/Settings/Data/AI/FleetTemplatesData.asset` (`90a83cd2f`, read back from disk): Rich anchor 3, capitalCarrier 4, lightCarrier 2, line 4, artillery 2, screen 1, bomberStrike 10, fighterCover 4, superHeavy 2; Medium anchor 2, capitalCarrier 2, lightCarrier 0, line 2, artillery 1, screen 0, bomberStrike 5, fighterCover 2, superHeavy 0; Poor and `waveSeconds` 120 unchanged.
- 50-capacity ship, read from code: offered while 50 ≤ purchase limit 480. Picked only when free purchase capacity + largest own ship capacity ≥ 50; with the purchase capacity full (236–240/240 in both logs) it is not picked. Landing: flagship (≥ `FLAGSHIP_CAPACITY` 20) may field the whole 120 cap; needs live ≤ 70; as capacity waiter it holds freed room for `STRONGEST_SHIP_HOLD_SECONDS` 180 s, one smaller ship lands per hold. Not verified in a battle.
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
- Run 2 verified in code and fixed (2026-12-08):
  - Shared rule `ISpawnFacing.GetLandingFacing` (`9030894c5`): toward the center of visible hostile ships within `SpawnFacingService.LANDING_FACING_RADIUS` 1000 (count-weighted, ships only, from `ITeamContacts`: team vision, cloak excluded); none, or center within `MIN_FACING_DISTANCE` 1 → old `GetEnemyFacing`. Player auto preview heading (`ReinforcementPreviewFactory.GetEnemyFacing` → ships, squadrons, platforms) uses it; manual turn unchanged.
  - AI (`bcc7f3e11`): `ShipLandingFacing` per landing, resolved at each candidate; `ShipSpawnPoints` tests hull clearance with it (`CanSpawnShip`/new `CanLaunchStationDefenseShip` rotation overload/forward ring) and `GetLandingRotation` returns the same heading for `ShipFactory.Create(..., rotation)`. Flank → `Toward(enemy center)`; rally, planned wave, home/ally defense, defense wave → `HostilesOr(rally)`; drop and no rally → `LandingRule`. `deployment` row + `facing` (yaw °, 0 = +Z) + `faceAt=(x z)|none`.
  - Squadrons launch from the station hangar (`TryLaunchFromStation`): no landing heading, not this bug. AI platforms and miners: `Create(owner, type, position)` → identity rotation (+Z), not the station heading; left as is.
  - Online: clients create an arriving host ship with `ShipSpawnPose.Hyperspace` (`PlayerFactoryLookup.SpawnArrivingShip`, station heading) for player and AI ships alike; the host heading reaches them through replicated keyframes (`EntityKeyframe.Heading`). Saves: `ShipSaveFacade.Capture` stores the view rotation → `ShipSpawnPose.Restored`. Same path as a player-placed rotation; no message changed.
  - `start` rows heading 0: `Ship.Initialize` writes them (`ShipOrderRunner.Start`) before `ShipMoveComponent.Initialize` applies the pose (view registered first in `DynamicEntityInstaller.Install`; transform still identity). Not a one-line fix; open.

### F5 — Early fallback fills the cap (found in the logs, not in the user's list)
- `usePlan = _plan.UsesFleetPlan(critical, needsCaptureWings)`; while false the counter and `TrySelectShip` paths bought with no job targets.
- Result: light carriers and line ships fill the first 120 capacity; the cap then blocks the Quality anchors.
- Why `UsesFleetPlan` stays false (`015149`, Empire Player2, verified by elimination 2026-12-08): level 2 done by min ~3 (fleetPlan rows min 2–4), yet min 4–8.5 has 8 fleetPlan rows and 0 counter-selection rows while ~32 ships were bought. Purchases say `critical=False`; `wingAssignment` shows 28–41 wings (capture target = eligible zones + 1) → not capture wings; open jobs exist (Anchor 0/1) → the cause is `TryGetFleetEmergency`. Counter under emergency finds nothing that arrives in time → balance `TrySelectShip`.
  - `EnemyFleetLossWatch`: the fastest-dying group of any kind (one zone ship is enough) sets the emergency for the whole economy while `LocalTimeToLossSeconds < FleetEmergencySeconds`. Designed behaviour ("a dying fleet keeps its own path"), not a one-line bug → left; no telemetry row records it (open: add a field if it matters).
  - Level 1 (min 0–2.4) is the intended opening.
- Fixed (D4, `bce605aaa`): outside the plan a ship whose first own job holds `EnemyFleetPlanModel.FALLBACK_JOB_FILL_LIMIT` (1.5) × its target is skipped; target 0 → one ship. Exempt: critical station, wings, heroes; no other candidate → old choice. Run 4 (`6af4667cd`, `a6f2fe7c6`): constant now `JOB_FILL_LIMIT`; no other candidate → no ship (money kept); the plan's own pick obeys it too. Row `fallbackJobFull` (unit, job, owned, target) once per change of unit. Purchase rows carry `path=` (`02401a6a3`).

| Caller | When | Job limit | Why |
|---|---|---|---|
| `EnemyProductionStrategy` critical defender `TrySelectShip` | station critical | no | buys what arrives in time |
| `TrySelectCounterUnit` | `!usePlan`, no defender, no capture-wing need; hostiles known or emergency | yes (not while critical) | fallback pick |
| balance `TrySelectShip` | `!critical && !usePlan`, no counter or wing pick | yes | the F5 path |
| F4 late defender `TrySelectShip(allowLateDefender)` | critical, nothing else | no | critical |
| W46 fitting ship | `!pickedByPlan`, choice does not fit | yes | outside the plan |
| `bestFit` of the capacity wait row | telemetry only | no | buys nothing |
| level-4 capital override (`capitalOnly`) | `!pickedByPlan`, level ≥ 4, assault | yes | outside the plan |
| `EnemySurplusPurchase` balance branch | after a non-plan ship | yes (plan re-evaluated first) | outside the plan |
| `TrySelectHeroShip` (`EnemyHeroPurchase`) | hero rule | no | heroes exempt |

### F6 — Telemetry gaps
- Release builds write no `fleetPlan`, `shipLost`, `stateSwitch`, `spawnAttempt`, `flankRejected` rows. Cause (verified): `AiTelemetryLog.RecordEvent` keeps only `_compactKinds` when `IsCompact` (`!(UNITY_EDITOR || DEVELOPMENT_BUILD)`); none of these kinds is listed. Rows in `015149` (dev, 47 min): fleetPlan 4,640, shipLost 457, stateSwitch 326, spawnAttempt 305, flankRejected 38; in `103424` (release): 0. fleetPlan is written per plan evaluation (thousands) → stays development-only; release purchase rows now carry `path=` instead.
- `groupRoster` row added (`daa51dbcd`), written in release too (`7ce02ecd3`): every 60 s per task group `group;kind=main|zone|capture;zone;state;ships;jobs=Anchor:Q=1,Line:S=4;types=ISDII=1,...`. Labels: `IEnemyEconomyObserver.GetFleetJobLabel` (EnemyFactionModel, first own job of the faction FleetJobs list, built once); built only when `AiTelemetryLog.Writes(kind)`.
- `start` rows in `_ai_orders.csv` log heading 0 (open, see F4).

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
- [x] `Tools/BattleAudit/fleet_report.py <yyyyMMdd_HHmmss> [--dir]` + `test_fleet_report.py` (fixture `fixtures/fleet_report`) (`c36f93b60`): per AI and 10 min purchases by unit, job:grade, path (`path=`, else `approx`), credits, bank, income, capacity and wait reasons, purchase → landing, never landed, spawn heading vs target, fleet plan, platform rows, map hazard zones, `fallbackJobFull`/`landingHeldForStronger`/`groupRoster`.
- [x] Telemetry (fields added, none renamed): `groupRoster` (`daa51dbcd`, release `7ce02ecd3`); purchase `path=` (`02401a6a3`); `defensePlacementBlocked` split (`06a9e9bc7`, run 1); `deployment` `facing`/`faceAt` (`bcc7f3e11`, run 2).
- [x] Release builds drop rows through the `_compactKinds` filter (F6); only `groupRoster` lifted.

### Step 2 — Spawn facing (F4)
- [x] `ISpawnFacing.GetLandingFacing(owner, position)` + `TryGetHostileCenter`: toward the center of visible hostile ships (count-weighted, not strength) within `LANDING_FACING_RADIUS` 1000; none or center on the point → `GetEnemyFacing`. Source `ITeamContacts` (Battle/Vision) (`9030894c5`).
- [x] Player preview auto-yaw calls it; manual turn still wins (`9030894c5`).
- [x] AI landing passes a rotation to `ShipFactory.Create`: flank → the enemy point; drop → shared rule (the threat beside it); rally, planned wave, defense → hostiles near the point, else the rally point; else `GetLandingFacing` (`bcc7f3e11`).
- [x] Landing point search tests clearance with that same rotation (`ShipLandingFacing`, `bcc7f3e11`).
- Tests: `Navigation` (facing), `Economy` (player placement), `EnemyAi` (landing).
- Run 2 verification 2026-12-08: `unity recompile` 0 errors after each code commit (the `bcc7f3e11` compile showed 4 errors only in another session's `MenuFactionAudioTests`/`PopupServiceTests`, fixed by that session). Tests (TestResults.xml read): `EnemyAi` 1107/1107, `DependencyDirectionTests` 4/4, `Navigation` 469/469, `Economy` 153/153, `Composition` 50/50, `Balance` 79/79, `ShipSpawnPointsTests` 11/11, `ForwardLandingTests` 2/2, `CheatServiceTests` 6/6. New: `SpawnFacingServiceTests` ×4, `ForwardLandingTests.HullIsTestedWithTheHeadingTheShipLandsWith`, `EnemyFactionControllerLifecycleTests.FlankLanding_FacesTheEnemyItFlanks`, `EnemyFleetPlanModelTests` ×2 (3 cases).
- [ ] Before/after on a new battle: `deployment` `facing`/`faceAt` against the flank enemy and rally (user battle).

### Step 3 — Platform placement (F3)
- [x] `defensePlacementBlocked` splits `excluded` into `destroyed`, `hazard`, `exclusionArea` (`06a9e9bc7`).
- [x] Closed places dropped as platform targets + `platformPlaceDropped` row (`a0b28ffed`).
- [x] A bought platform holds its spot; gate cannot sell one spot twice (`2fd3bcae2`).
- [x] Paid platform falls back to the next valid place; map-wide retry throttled (`bd46d5d36`). A stuck platform no longer exists while any place is open, so `HasPlatformInProgress` no longer blocks behind one.
- Run 1 verification 2026-12-08: `unity recompile` 0 errors on the final commit; every commit compiled with csc against the project csproj (0 errors). Tests: `EnemyAi` 1103/1103, `DependencyDirectionTests` 4/4, `Economy` 153/153 passed (TestResults.xml read).
- [ ] Before/after on a new battle: `platformPlaceDropped` rows, `placementDeferred` count, split counters (user battle).
- Tests: `EnemyAi`, `Economy`.

### Step 4 — Template data (F1; rule 1: data only)
- [x] `FleetTemplatesData` asset (guid `e290fbe7493f47f4f9c9a9fc754d186e`): Rich = Anchor 3, CapitalCarrier 4, LightCarrier 2, Line 4, Artillery 2, Screen 1, BomberStrike 10, FighterCover 4, SuperHeavy 2; Medium Anchor 2, CapitalCarrier 2. `SerializedObject` + `SetDirty` + `SaveAssetIfDirty` (only this asset) (`90a83cd2f`).
- Tests: `EnemyAi`, `Balance`. No tuned number pinned in a test.

### Step 5 — SuperHeavy joins wave 1 (D1)
- [x] `EnemyFleetPlanModel.GetTarget`: SuperHeavy counts from wave 1 once Anchor and CapitalCarrier reach their targets, capped at owned + offered types. The capacity-fit rule stays (`37a7d35ce`).
- Tests: `EnemyAi` (`EnemyFleetPlanModel` fixture).

### Step 6 — Reserve 480 and landing order (F2, D3)
- [x] `EnemyPurchaseMath.RESERVE_FLEETS` 1 → 3; readers checked, none changed (F2) (`1887f87db`).
- [x] Landing order (`2def26e83`): after the opening (`!landingOpeningFleet && !defendHome`) `CompareStrength` = price desc, then hull asc; opening and home defense keep `CompareHullSize`. The strongest held ship that does not fit is the capacity waiter; smaller ships land only when both fit, for at most `EnemyDeploymentRules.STRONGEST_SHIP_HOLD_SECONDS` 180 s, then one fitting ship lands and the hold restarts. A fleet emergency (`TryGetFleetEmergency`) and a station defense skip the hold. Rows: `deployment` + `sincePurchase`, `order`; `landingHeldForStronger` once per hold.
- Tests: `EnemyAi`, `Composition`.

### Step 7 — Fallback respects job targets (F5, D4)
- [x] `EnemyShipPicker.TrySelectShip` and the counter pick skip a job above 1.5 × its target unless a station is critical (`bce605aaa`; tests fixed `c9647c711`). Callers: table in F5.
- Tests: `EnemyAi` (`EnemyProductionStrategyTests`: `FallbackPick_RespectsTheFleetPlanJobLimit` ×3, `FallbackPick_CriticalStation_IgnoresTheJobLimit`, `FleetJobLabel_IsTheFirstOwnJobOfTheFactionJobList` ×2).
- Run 3 verification 2026-12-08: `unity recompile` 0 errors after every code commit. Tests (TestResults.xml): `EnemyAi` 1113/1113, `DependencyDirectionTests` 4/4, `Economy` 153/153, `Composition` 50/50; `python -m unittest test_fleet_report` 10/10. Rename `ReinforcementPreviewFactory.GetEnemyFacing` → `GetLandingFacing` (`2d41ffc21`, 4 refs = grep).
- [ ] Before/after on a new battle (user): `fleet_report.py` → paths, `fallbackJobFull`, have/want by min 10–30.

## Spectator check 2026-12-08 (battle 20261208_141800)
- 4 Hard AIs, Empire P0+P2 vs Rebellion P1+P3, 30 battle min. Tool: `fleet_report.py 20261208_141800`.
- Platforms: pass — 0 `placementDeferred`.
- Reserve and landing: Empire pass; Rebellion stuck at 480 from min 10 with 80k–134k unspent (anchors/carriers that cannot land, live 116–120/120).
- Strong ships: pass — first Quality anchors at min 16.7–19.6; Cheap grade 0–2 of 10–15 ships at min 30.
- Dreadnought: fail — no Executor (Empire picked and saved for it, 45 + 23 `fleetPlan` rows fits=True, never banked > ~20k; tier flipped Rich ↔ Medium); ViscountPrototype bought twice, not landed.
- Fallback: fail — A: 221 `fallbackJobFull` rows, 103 followed within 1 s by a buy of the same unit (78 path=fallback), the "old choice still buys" exemption (e.g. P1 min 12.2 MonCalCruiser 9/6); B: plan picks full jobs at `FULL_JOB_NEED` (Anchor 14/6, 16/6, 21/3; min 20 P1 Anchor 22/6, P3 15/6).
- Spawn facing: pass — worst 0.6° over 353 landings, 62 flank landings.
- Nebula zone: pass.
- Health: no game errors; `objectiveSwitch` up to 25 rows/s; `battle_gates.py` early switches fail for every AI.
- Saved-for money (P3 ViscountPrototype): 11 `fittingShip` buys at min 22.8–31.2, each needed money ≥ Viscount + fitting price (56k–138k banked) → they took purchase room, not the saving; every one was a full-job unit (`fallbackJobFull` same second) → refused by the run 4 rule. Nothing else found eating the saving (research 8k/18k with 100k+ banked).
- Fleet emergency (F5): `EnemyFleetLossWatch` sets it when any group (one zone ship is enough) has local time-to-destroy < `fleetEmergencySeconds` (data 30/45/60/75 s by difficulty) and the cycle saw no station pressure; re-evaluated each decision cycle with no hold (rule 8 gap) → can be on for most of a busy battle. Behaviour unchanged; purchase rows now show it.

### Run 4 changes (2026-12-08)
- `c4a3c527c` telemetry: main purchase row ends with `planOff=level1|critical|captureWings|noJobs|emergency|none` (`EnemyFleetPlanPicker.GetPlanOffReason`, replaces `UsesFleetPlan`); `groupRoster` label of a ship the job list does not name → `unlisted` (Devastator, InterdictorStarDestroyer).
- `70bdf3629` rename only: `FALLBACK_JOB_FILL_LIMIT` → `EnemyFleetPlanModel.JOB_FILL_LIMIT` (3 refs = grep).
- `6af4667cd` fallback: with every candidate over the limit the counter and balance picks select nothing (fitting, level-4 capital, surplus go through the same `TrySelectShip`) → no ship, money kept; row `shipBuyHeld` (`reason=allJobsFull;money`) once per held stretch. `fallbackJobFull` unchanged (no `bought=`: no exempt path can buy the refused unit in that tick).
- `a6f2fe7c6` plan: `GetNeed` = 0 at the limit (shared `IsAtFillLimit`); below it a full job keeps `FULL_JOB_NEED`.
- Exempt: critical-station defenders (P1 + F4 late defender), wings, heroes, patrol wing, parallel interceptor; target-0 job → one ship.
- No stall: the wave = min over offered template jobs of filled ÷ count + 1, so the job that sets it is always below its target → it has a deficit need (ship job) or is a wing job the plan buys into its gap. Its fill advances the wave, targets grow, limits rise. Jobs with nothing offered do not hold the wave. `TrySelectNextWave` (money ≥ ½ bill, nothing of this wave queueable) picks against next-wave targets/limits. A lost ship lowers filled below the limit → buying resumes. Only remaining hold: the purchase cap (480) itself.
- Tests: new `FallbackPick_EveryJobAtItsLimit_BuysNoShip_UntilAShipIsLost`, `FullJob_BelowTheFillLimit_KeepsItsSmallNeed`, `FullJob_AtTheFillLimit_IsNotPickedByThePlan`; removed case `FallbackPick_EveryJobAtItsLimit_KeepsTheBalanceChoice` (contract changed by D4); `FleetJobLabel_IsTheFirstOwnJobOfTheFactionJobList` expects `unlisted`.
- Verification: `unity recompile` 0 errors after each commit. Tests (TestResults.xml read): `EnemyAi` 1115/1115, `DependencyDirectionTests` 4/4, `Economy` 153/153, `Balance` 79/79. `battle_gates.py` before/after needs the next battle.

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
| 2 | Step 2 (spawn facing) + step 4 (template data) + step 5 (SuperHeavy from wave 1) | done 2026-12-08 (`9030894c5` `bcc7f3e11` `90a83cd2f` `37a7d35ce`) |
| 3 | Step 7 (fallback respects job targets) + step 1 (`fleet_report.py`, `groupRoster` row, release-build rows) | done 2026-12-08 (`02401a6a3` `bce605aaa` `daa51dbcd` `7ce02ecd3` `2d41ffc21` `c36f93b60` `c9647c711`) |

- One run at a time: one Editor, one git index.
- Each run ends with `EnemyAi` + `DependencyDirectionTests` and the categories of the code it touched.

## Progress
- 2026-12-08 run 4: spectator battle `141800` checked (section above); one job limit for plan and fallback, all full → money kept, `planOff`/`shipBuyHeld`/`unlisted` telemetry (`c4a3c527c` `70bdf3629` `6af4667cd` `a6f2fe7c6`). Open: dreadnought never bought, fleet emergency without hold, `objectiveSwitch` churn; next user battle → `fleet_report.py` + `battle_gates.py`.
- 2026-12-08 run 3: all code steps done (1–7). Open acceptance (user): play one skirmish vs Empire AI with a new Development build, then run `python Tools/BattleAudit/fleet_report.py <stamp>`: strong ships land by min 20–30, few `fallback` paths over full jobs, flank landings face the fight, no platform stuck. Plan closes after that battle.

## Verification
- Per step: `unity recompile --json` 0 errors; related categories at the end of each run (user allowed test runs for this plan).
- Before/after: `fleet_report.py` on one battle per step that changes behaviour (steps 2–7).
- Acceptance (user): one skirmish vs Empire AI. Strong ships land by minute 20–30; flank landings face the fight; no platform stuck for minutes.

## Spectator check 2 (battle `20261208_144937`, same setup, after the job-limit fix)
- Job limit: works. `fallbackJobFull` 221 → 90 rows; bought within 2 s after a rejection 104 → 0. `shipBuyHeld` 0 → 82 rows, longest 89 s. No AI stalled (no gap over 3 min).
- Reserve and money: Rebellion purchase room peaks 289 and 367 of 480 (was stuck at 478–480); Rebellion bank max 17k–19k (was 80k–134k unspent). Empire bank max 32k and 69k (was ~20k).
- Ships alive at min 10 / 30, all AIs: 138 / 206 (first battle 192 / 201).
- No regression: `placementDeferred` 0; spawn facing worst 0.5° over 312 landings; no spawn inside the nebula; landing wait median 2.1–4.4 min in min 20–30.
- Churn: `objectiveSwitch` 28–36 per minute, peaks 13–16 per second (was 36–56 and 23–25).

### Open after check 2
- [ ] Dreadnought still not fielded. P2 reached 70,556 credits at min 15.57 with the Executor picked; the plan was off that tick (`planOff=emergency`) → research, a fallback ISDII and 3 surplus ships spent it (bank → 40k). `EnemySurplusPurchase.TryBuy` never checks `SavedPickPrice`. Verified in source.
- [ ] Fleet emergency turns the plan off for 26–66% of purchase rows per 10-min window; longest stretch 6.8 min. It fires when any group, even one zone ship, dies within 30–75 s; no hold (rule 8).
- [ ] Ships not in the job list are never "full": 16 InterdictorStarDestroyer bought by one AI, 15 never landed (`IsFallbackJobFull` → false for unlisted units).
- [ ] ViscountPrototype: `MaxCount` 3 in `RebellionFaction.asset`; one AI bought 3 (user: a dreadnought is bought once per type). None completed or landed by min 30.9 (live room 118–120 of 120).
- [ ] One Empire AI holds 8 Cheap-grade ships of 20 at min 30 (first battle 0–2).
- [ ] `fleetPlan` `deficits` log `GetTarget(job)`, but `GetNeed` uses a target with shared slots moved to Line, and ahead picks use the next wave's target → the log shows over-limit picks that are not.
- [ ] `battle_gates.py`: state switches fail for both Empire AIs (4.53, 5.03 per AI-minute); engage-then-lose fails for every AI.

## Latest player battles (2026-12-08 evening; read 2026-12-09)
- Logs: `162443` (40 min, Empire AIs + Rebellion AI, full rows), `201517` (45 min, Separatist vs Republic, release), `214852` (release, roster only from min 113).
- User facts (2026-12-09): `ViscountPrototype` is a battlecruiser, not a dreadnought (only `ViscountDreadnought` is) → it sits wrongly under `SuperHeavy` in `RebellionFleetJobs`. `InterdictorStarDestroyer` is a special-role ship (gravity well: stops hostile ships spawning around it).
- Ship `MaxCount` is a queue limit, not an ownership cap (`PurchaseLimits.GetQueueLimit`, `EnemyPurchaseMath.GetPurchaseLimit`): only `isUnique` ships exist once. Interdictor (`MaxCount` 3, not unique) → 12 and 7 bought in `162443`, 17 of 19 on the fallback path during `planOff=emergency`; 3–4 landed.
- Dreadnoughts: Empire AI bought the Executor at min 32.2 (70,594 banked, `path=plan`); no `buildCompleted` or `deployment` row by min 40.5. Republic AI bought Praetor + Mandator at min 21.7 (102k banked); Praetor landed min 23.5. The other Empire AI saved for the Executor from min 12.2 and spent 37,500 meanwhile (Xyston 20,000 at 25,261 banked).
- Cheap grade still fielded (`162443`, Empire): AI 1 → 7 of 18 (min 10), 6 of 16 (min 20), 4 of 14 (min 37); AI 2 → 9 of 19, 4 of 13, 2 of 11. Cause: the plan picks Cheap on purpose when the bank is 2k–8k (49 Cheap plan picks for AI 1: Procursator 18, QuasarFire 16, Venator 8, Gladiator as carrier 7). They die: QuasarFire 12 landed / 12 lost, Procursator 6 / 6, Venator 4 / 4, Gladiator 10 / 9.
- Roster label artifact: a multi-job ship shows its first job (Gladiator → `CapitalCarrier:C` even when bought as `Artillery:S`).
- `battle_gates.py` on `162443`: state switches pass (1.98, 3.19, 2.49 against 4.3; the fails were only in the 4× spectator battles). Engage-then-lose: 4/4, 7/8, 7/10.
  - Fail 1: main force answering ally station defense, rating 0.50 at min 17.2, stays to min 32.2, 27 ships lost. Ally defense is never dropped for a lost fight (user 2026-12-04). At min 17.93 it switched to `RetreatValue` and back to `Hold` within one second.
  - Fail 2: main force in `AssaultBase` at rating 0.46 (min 33.2): Assault → Hunt → Hold → Assault → Hold in 52 s, 7 ships lost, no pull-back. Reading, not verified: re-entering `AssaultBase` calls `LocalFight.RestartFight()`, which resets the fight's start rating, so the losing-fight test never trips.
  - Fails 3–4: zone groups whose fight started with no hostile present (start rating 44.9 and 100); 1 ship lost each. Gate noise.
- Early switches still fail for every AI (33–37, strike domain); reinforced zones fail for both Empire AIs (4/5, 2/4).

## Reusable guidance
- [[Rules/ENEMY_AI_CHANGE_RULES]] written 2026-12-08 from this review (10 rules + tuning facts).
