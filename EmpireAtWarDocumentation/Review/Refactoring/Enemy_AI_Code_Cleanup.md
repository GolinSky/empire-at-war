---
category: Refactoring
status: review
created: 2026-12-07
acceptance: pending-user
---
# Enemy AI Code Cleanup

## Goal
- Readable, plain AI code in `Assets/Scripts/Battle/EnemyAi/` after the user's code review (2026-12-07).
- Behaviour unchanged; one commit per step.

## Done (2026-12-07)
- [x] `a38b71c92` Team request chain: first request wins again (later selectors not called). `EnemyTeamRequest` value + named deferrals (`DeferTeamRequest`, `ApplyStandingOrders`).
- [x] `600e0ceda` Group id: `EnemyShipTaskGroupPlanner` numbers groups, passes id to the constructor. No static counter. Ids now start at 1 per player per battle (telemetry rows carry the player id).
- [x] `0ff2d9165` Braces in `Battle/EnemyAi` via `dotnet format style --diagnostics IDE0011`; `.editorconfig` `csharp_prefer_braces = true:warning`.
- [x] `5df32ec2e` Same braces pass on `Tests/Editor/EnemyAi`.
- [x] `acc573fba` `GameEntity` alias → `IEntity` (23 files).
- [x] `f9258a0a2` `EnemyStrategicDecisionModel.Evaluate`: rule skips → `EnemyStrategicRuleFilter.Allows` (one named check each); named methods for fight/retreat/hold; state committed once (`CommitState`).
- [x] `e4b2e068f` `EnemyTeamRequestPlanner`: long conditions → named checks.
- [x] `46aaabb28` `EnemyDeploymentService.Build`: one method per request type; ship deployment = `ReadReinforcementRally` → `AimRally` → `ChooseLanding` → record (`EnemyShipRally`, `EnemyShipLanding`).

## Decisions
- Comment removal (step 5): skipped by the user 2026-12-07. Facts of comments dropped from restructured code: git history (`acc573fba` and earlier) + list below.
- Test comments stay.

## Facts from removed comments
- Team request deferrals: localFight (N3; user 2026-12-04: ally station under larger threat is kept, 66 of 89 decisions deferred while 29–31 hostiles sieged it); pullBackPause (battle 20261207_171735: 9 Hold↔RetreatValue flips in 40 s); pullBack (20261205_182225); lostFight (20261207_161230: 87 ships died holding an intercept at local 0.5–1).
- Decision model: G3 must-spend skips strength gates and idle states, never pulls back; W48 weak late fleet gathers; S2 hunt before assault vs DestroyEnemyFleet; L3 disengage needs the live rating (raw 1.13 vs smoothed 0.27 → 94 s retreat); W49 retreat latch; F6 EngageLocal↔GuardSite min hold (26 of 46 flips within 10 s); DefendBase commit (20261206_193905).
- Team requests: P3 step 4 nearby armada answered only when beaten (13 flips 2026-12-06 14:12); L8 siege order counts only within radar of the station (flagged 250 s early).
- Deployment: D2 ally rear rings; D3 drop point; W38 capital relay landing; W56 body-only capital, refund after `DEPLOYMENT_EMERGENCY_SECONDS`; W68 planned wave; user 2026-12-07 flank landing behind a sieging armada.

## Splits (user approved 2026-12-07, done)
- [x] `f64a8d463` Context builder: 32 forwarding methods removed; callers use `PoolZones`, `TeamRequests`, `Capture`, `StrikeSituation` (pool-zone and strike search were already their own classes).
- [x] `71c28129d` + `9c93d749e` Base threat → `EnemyBaseThreatBuilder` (one per group builder); tests call `builder.BaseThreat.Build` instead of reflection.
- [x] `f202cc600` Per-cycle inputs → `EnemyGroupCycleInput` passed to `Build` (`IsReserve`, `AssignedZoneId`, `MainBodyPoint` stay: set once per group or by the planner).
- [x] `a9b2ef9f9` Landing search → `EnemyShipLandingPicker`, built inside `EnemyDeploymentService` (no composition change needed).
- [x] `29ecd7179` Planner → `EnemySiegeWatch` (stall clocks, `STALLED_SIEGE_SECONDS`, `STALL_NO_FLIP_SECONDS`) + `EnemyGatherPointPicker`.
- [x] `7e4f6a70f` `IsMainForce` set once in the constructor; turtle/last stand → `EnemyGroupRole` passed to `Evaluate` (`planner.GetRole(group)`).
- Sizes after: context builder 2,126 → ~1,750 lines; deployment service 1,023 → 748; planner 1,178 → ~1,060.

## Acceptance
- User: play one skirmish vs AI; behaviour should match before the cleanup (team requests, landings, zone forces, last stand).

## Follow-up (not in scope)
- `EnemyStrategicContextBuilder.Build` (~500 lines) is the next split candidate.

## Reusable guidance
- No reusable guidance: refactor rules already live in `Rules/CODE_RULES`.

## Verification
- Every step: `unity recompile --json` 0 errors.
- 2026-12-07 rerun after `66595a394` (test fixes only): `EnemyAi` 1,039 / 1,039 passed. The 23 earlier failures were stale tests:
  - Lifecycle fixture passed `profiles: null` → `FrigateCatalog()` (every ship rates as a frigate).
  - Allocator tests asserted the old leftover rule → follow `64cb7c773` (won zone takes no leftover).
  - Zone macro tests: wings rated by type via the catalog (`Vulture` profile added), fake wings at full hull (hull 1 lost to the satellite), no scout target (it pulled a center wing).
  - Platform-at-cap test set `MaxUnitCapacity` = used capacity, but the purchase limit is `Max × (1 + RESERVE_FLEETS)` → test fills exactly to the limit (above it even zero-capacity platforms fail `CanReserve`).
- Earlier run, before the fixes: 1,039 tests, 1,016 passed, 23 failed.
  - 18 × `EnemyFactionControllerLifecycleTests`: NRE in `BeginTick` → `_profiles.Get` with `profiles: null` in the fixture. Lookup added by `da162f1d2` (before this cleanup); the move kept the same line → pre-existing.
  - `EnemyZoneAllocatorTests.Allocate_ShipsBeyondTheNeededForceJoinItInsteadOfWaiting`, `EnemyUnitCommanderTests.Allocation_PoolFarTooWeakGathers_ReinforcedPoolAttacksTogether`: allocator leaves ships in reserve; allocator untouched except formatting → likely pre-existing (`da26a164b` lean zone forces). Not verified against a baseline run.
  - `ZoneMacro_BombersStrikeTheAntiFighterSatelliteFirst…` (NRE `UnitCombatProfileCatalog.CreateSquadron`), `ZoneMacro_WingsCaptureFirst…`, `EnemyProductionStrategyTests.PlatformInProgress_AtTheUnitCap…`: code untouched except formatting/alias → likely pre-existing. Not baseline-verified.
