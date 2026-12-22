---
category: Bugs
status: in-progress
created: 2026-12-22
---
# Enemy AI Crosses the Hostile Fleet and Overrates Itself

Rules for every step: [[Rules/ENEMY_AI_CHANGE_RULES]]. Evidence and numbers: [[TODOs/Bugs/Enemy_AI_Crosses_Hostile_Fleet_And_Overrates_Itself - Research]].

## Goal
- An AI group never retreats or travels through a known hostile fleet it cannot beat.
- A group with a hostile fleet next to it fights or leaves; it does not start a raid.
- The AI's strength number matches what the battle shows: no doubled rating while it loses ships.

## Source
- User battle `20261222_182615` (2v2, DestroyEnemyFleet, 25.7 min). Human `Player0` + AI `Player2` (Empire) vs AI `Player1` + `Player3` (Rebellion).
- User report: "AI moves through my armada", "no real strategy", suspected the TTK balance change.
- Two independent reads of the same log and code (main session + Opus subagent), compared 2026-12-22.
- Losses: `Player1` 65, `Player3` 64, `Player0` 33, `Player2` 21 (last two: subagent count).

## Findings

### F1 Retreats and moves cross the hostile fleet (confirmed)
- Human + ally stood as one body of 25–33 ships between the two Rebel homes from minute 8 to the end.
- 22–27 of 129 Rebel ships died on a `Retreat` order (`NavigateState`, moving, hostiles in reach).
- 776–808 s: `Player1` retreated from its own zone to the far relay `(2630 -1364)`, about 4,200 u east, across the hostile body and `Player3`'s zone.
- `EnemyWithdrawRoute.IsCutOff`: route is blocked only when blockers beat the group at `RetreatAdvantage` (0.5 on UltraHard) → blockers must be about 2× stronger.
- `EnemyWithdrawRoute.WITHDRAW_BLOCK_REACH` = 500 ("weapon range"). Weapon ranges are ×1.5 since `52829b591` (2026-12-16); Empire ships here reach 450–1,220.
- `EnemyStrategicContextBuilder` (kept retreat point, ~line 853): rechecked with `CrossesHostileGround` only → zones and stations, not fleets.
- Subagent, not re-checked: only `IssueTransit` uses detours (`EnemyBodyCohesion`); `HoldAtPoint`, strike, raid and screen orders have none.

### F2 A raid outranks the fleet next to the group (confirmed)
- `EnemyRaidStructuresState.ExposedIncome` 0.66 and `Sabotage` 0.62 > `EnemyEngageLocalState.LocalThreat` 0.55.
- `EnemyRaidStructuresState.Allows` has no local-threat gate. `CaptureZone` has one (`CAPTURE_LOCAL_MARGIN`, F6 of [[TODOs/Bugs/Enemy_AI_Battle_Review_2026-11-29]]).
- `Player3` main group: Raid → Engage 12×, Engage → Raid 11×. Median stay: `EngageLocal` 8.2 s, `RaidStructures` 8.0 s = `MIN_STATE_SECONDS` 8.
- Each flip swaps ship orders: `Replaced by Attack` 850, `Replaced by AttackMove` 876 rows.

### F3 Trade correction doubles the rating of a losing AI (effect confirmed, cause likely)
- Real correction = `fleetRaw / visibleAdvantage` (rows with `unseenInvestment=0`): `Player3` 2.00 (= `EnemyTradeLedger.MAX_CORRECTION`) from minute 12 to the end while it lost 64 ships. `Player1` 0.5–0.9.
- The same factor multiplies `localRaw` (`EnemyStrategicContextBuilder` ~line 948) → `Player3` local 1.5–2.4 was really 0.75–1.2. Example 848 s: rated 1.85 with 70k credits against 103k.
- Logged `tradeCorrection=1.00` in all 1,267 rows is false: `EnemyUnitCommander` rebuilds the snapshot without it. Already listed in [[TODOs/Bugs/Enemy_AI_Audit_Fixes]] (Telemetry item).
- Likely cause, not verified: `EnemyFightRecorder` records the prediction once per fight; a fight that never ends keeps adding actual losses. A fight predicted below 1 expects the whole own force lost, so any hostile death reads as a better trade.

### F4 Losing fights are recognised late (confirmed in code, subagent count)
- `EnemyLocalFightBuilder.FIGHT_START_MAX_AGE_SECONDS` 60: the fight-start rating is retaken every 60 s → "losing" means halved within the last minute.
- Subagent: 21 ships died in fights lost against a start up to 180 s old but not against the current one.
- The 60 s restart was added 2026-12-10 against the opposite fault (stale starts forced retreats at 0.70–0.99). Any change needs a user decision.
- Local rating origin jumps between `fight`, `death` and `body`: 848–904 s read 1.85 → 0.06 → 1.29 → 0.11 → 1.63.

### F5 Rating ignores the new damage scales (confirmed in code, effect not measured)
- `ade637e3e` (2026-12-19): `structureDamageScale` 0.2 (ship → ship hull), `strikecraftStructureDamageScale` 0.5, `buildingDamageScale` 0.5; stations opt out.
- Only `HealthModel` calls `DamageMatrixData.GetStructureDamageScale`. `UnitCombatProfileFactory` rates hull DPS without it.
- Result: squadrons underrated against ships, station hulls overrated, shield-heavy fleets shifted against hull-heavy ones. Subagent: shield share here 0.39 vs 0.37 → small shift in this match.

### F6 Two AIs fight one combined fleet separately (observed, owned elsewhere)
- Each Rebel AI fielded 10–17 ships against 25–33. They answered each other's station (`allyDefense`, `lastResort=True`) by flying between the two homes, past the hostile body.
- Subagent: 80% of `Player1`'s and 61% of `Player3`'s deaths happened outnumbered within 1,000 u; 38 of 129 dead ships were under 100 s old.
- Owner: [[TODOs/Bugs/Enemy_AI_Decision_Churn_And_Fleet_Focus]] ("Hopeless ally defense", open) and G5 in [[TODOs/Bugs/Enemy_AI_Battle_Review_2026-11-30]]. Not repeated here.

## Was it the balance change?
- Mostly no. Raid priority, the route threshold and the 2.0 correction predate it. Subagent: AI losses were as high on 2026-12-17 (66 + 79) and 2026-12-19 before the commit (80 + 85).
- Battle `20261210_113402` already showed `Player3` at 110 state switches (F3 in [[TODOs/Bugs/Enemy_AI_Support_Job_Cheap_Grade_Saving_And_Assault_Reset]]).
- Added by the balance work: F5 (rating blind to the hull scale) and the 500 u route reach that no longer matches ×1.5 weapon ranges.
- Subagent: median hull-to-death time 23–39 s (12-16/17) → 63–71 s (12-19, before the commit) → 68 s here.

## Status
- 2026-12-22: user: "execute full plan". S0–S5 started with Opus subagents on separate file sets; one compile and one commit per step by the main session. Tests written, not run (user rule).
- Decisions taken as recommended: S2 falls back to the own station; S4 fixes the ledger itself, so the interim `MAX_CORRECTION` cap is dropped unless the fault cannot be reproduced; S6 waits for the check battle; F6 stays with the Decision Churn plan.
- 2026-12-22 evening: **S0–S5 implemented and committed on `main`** (7 commits, see Steps). `unity recompile` twice: 0 errors, 0 warnings. 6 Opus subagents wrote the code; the main session reviewed every diff.
- **Tests run 2026-12-22 (user: "run the tests")**, `Tools/Tests/Run-EditModeTests.ps1`, EditMode, explicit off:
  - `-Category Combat`: 452 / 452 passed.
  - `-Category EnemyAi`: 1,331 / 1,332; 1 failed: `NewRaid_UnderALocalThreatNeedsTheCaptureMargin_ARunningRaidContinues` expected `RaidStructures`, got `HuntFleet` in its must-spend case.
  - Cause: test fault. With an even fleet the must-spend hunt (0.88) outranks the must-spend raid (0.86), as before S1. Test now sets the fleet below `MUST_SPEND_HUNT_ADVANTAGE` for that case. Production code unchanged.
  - Rerun `-TestName EnemyStrategicDecisionModelTests`: 148 / 148 passed. The whole `EnemyAi` category was not run again after the test fix.
- **Left:** S6 (decision after the battle), S7 (user battle), `battle_gates.py` before/after (rule 9) on the new log.

## Steps
One behaviour change per commit. Each step: telemetry row, one rule test, `battle_gates.py` before/after (rule 9).

- [x] **S0 Telemetry tells the truth** (no behaviour)
  - Pass `tradeCorrection`, `isLateGame`, `hasReachedRetreatPoint` through the snapshot `EnemyUnitCommander` rebuilds. Tick the Telemetry item in [[TODOs/Bugs/Enemy_AI_Audit_Fixes]].
  - Retreat rows gain `routeBlockers=<ships>`, `routeAdvantage=`, `routeReach=`.
  - Done `6237cff27`: `EnemyUnitCommander.ToFleetSnapshot`. Only the telemetry row reads the three fields. Route fields landed with S2. Test `FleetSnapshot_KeepsTheGroupsTradeCorrectionLateGameAndRetreatPoint`.
  - Not changed: `StrengthRatio` and `MustSpend` are still dropped → two checks in `IsFightingUnequal` never fire (readers: `EnemyDeploymentService`, `EnemyProductionStrategy`, `EnemyFleetPlanPicker`). Passing them changes production → own decision.
- [x] **S1 No new raid beside a hostile fleet**
  - Done `fde47fd4a`: `EnemyGroupStateInput.WasRaiding` + shared `HasClearLocalMargin` (capture and raid read one rule); `EnemyRaidStructuresState.Allows`; decision/sample rows end with `raidRefused=localThreat|none` (primary group, only when ExposedIncome or Sabotage would have scored). Test `NewRaid_UnderALocalThreatNeedsTheCaptureMargin_ARunningRaidContinues`.
  - Limit: threshold = 2 × `RetreatAdvantage` → 1.0 on UltraHard, 1.4 on Hard/Medium, 1.6 on Easy. On UltraHard it blocks only below an even fight; watch `raidRefused` and Raid ↔ Engage flips in S7.
  - `EnemyRaidStructuresState.Allows`: a group not already raiding needs `LocalAdvantage ≥ RetreatAdvantage × CAPTURE_LOCAL_MARGIN` while `HasLocalThreat`. Read the margin through its owner; no copy (rule 2).
  - A raid under way continues. Must-spend keeps its own order.
  - Test: raid refused under a local threat below the margin; allowed without a threat.
- [x] **S2 Retreat route counts fleets** — done `24092c603`
  - `EnemyWithdrawRoute`: `CUT_OFF_ADVANTAGE` 1.0 (own threshold); `MIN_BLOCK_REACH` 500 = floor; reach = longest live weapon range (`EnemyTeamAssaultStaging.GetWeaponRange`) among known hostiles whose guns reach the route.
  - Candidates: cheapest first; after a cut-off the held zones follow by cost, home last.
  - `KeepsRetreatPoint`: a cut-off kept point is dropped; for `CUT_OFF_HOLD_SECONDS` (= `EnemyTargetCommitment.MIN_TARGET_SECONDS`, 10 s, `EnemyAnswerHold`) it is not offered again and its replacement is not dropped for a cut-off.
  - Rows end with `routeBlockers=` (ships only), `routeAdvantage=`, `routeReach=` (0 = no route checked). New `EnemyRouteCheck` struct.
  - Tests in `WithdrawRouteTests`: `EqualForceOnTheRoute_CutsItOff`, `ForceBesideOrBehindTheGroup_DoesNotCutItOff`, `HostileBlocksTheRouteItsWeaponsReach`, `CutOffCandidate_FallsThroughToTheNextZoneThenHome`, `KeptPoint_IsDroppedWhenAFleetMovesOntoItsRouteAndHeldBackUntilTheHoldEnds`.
  - Edge cases: every hostile within the longest reach counts, also one with shorter guns; hostiles < 500 u ahead count as the current fight; hit-and-run fallback points use the same `IsCutOff` → stricter too; `EnemyStrikeSituation.FALLBACK_HOSTILE_REACH` still a fixed 500.
  - Watch in S7: more groups stand and fight (`withdraw=cutOff`).
- Plan text of S2 as written before the work:
  - Blocker reach = longest known weapon range of the sightings on the route, not the 500 constant.
  - Own threshold in `EnemyWithdrawRoute` (start 1.0: blocked when the group cannot beat the blockers), not `RetreatAdvantage`.
  - `FindWithdrawPoint` tries the next candidate when the cheapest is cut off; own station last (open item in Support_Job plan, user chose "log only" on 2026-12-10 → needs a new decision, see Decisions).
  - Kept retreat point: recheck `IsCutOff` each cycle behind a hold (`EnemyAnswerHold` or commitment; rule 8).
  - No open route → stand and fight as today (`HasSafeRetreat` false).
- [x] **S3 Detours for hold, raid and strike approach** — done `13a1bc7e6` + `c5af74573`
  - `13a1bc7e6`: `EnemyRouteSafety.RouteVia` also rejects a leg that fails `IsCutOff`; no waypoint clear of both checks → the old choice. Also changes capture and marker transits.
  - `c5af74573`: `HoldAtPoint` (hold, guard, rally anchor, reserve, `assaultPush`, `assaultStage`, `huntMemory`) keeps a waypoint per ship, each ship flies on by itself; `IssueReadyStrike` (raid, hunt, assault, screens, overflow) shares the transit waypoint (`EnemyTaskForceMemory.TransitLeg`). No detour for a ship with an enemy in reach or for the local fight's target.
  - Order log: `detail` ends with `; via=(x z)`; strikes use `path=strikeApproach; via=(x z)`.
  - Tests in `EnemyUnitCommanderTests`: `Hold_FliesTheDetourWaypointFirst_KeepsIt_AndEachShipGoesOnWithoutWaiting`, `Strike_GoesRoundAHostileFleetFirst_ThenAttacksFromTheWaypoint`, `Strike_OnTheLocalFightsTarget_TakesNoDetour`, `RouteVia_GoesRoundAnEvenFleet_AndStraightWhenShortOrOpen`.
  - Still direct: `ExecuteLocalEngagement` (by design), hit-and-run `IssueStrike`, `IssueCappedMarkerAttack`, `EnemyDefenseOrders` defense points, two single-ship capture orders, `IssueMove` markers, patrols, spawn exit.
  - Edge cases: a fleet or static defense at the destination makes every detour unsafe → straight line (station assaults rarely detour); a ship already flying straight does not re-route when a fleet moves in; front ships of a transit or strike approach can idle at the waypoint until the group center is within `FleetCohesion.RADIUS` (existing transit behaviour, check in S7 against the "ships never wait" rule); `IssueTransit` has one waypoint slot for all capture groups of a cycle (existing).
- Plan text of S3 as written before the work:
  - Use the `EnemyRouteSafety` detour (`RouteVia`) in `HoldAtPoint` and for the approach leg of raid and strike orders.
  - Overlaps G6 in [[TODOs/Bugs/Enemy_AI_Battle_Review_2026-11-30]] (transit through hostiles); do it there or here, not twice.
- [x] **S4 Trade ledger follows long fights** — done `06cb9e241`
  - Cause, reproduced in a Python model of the call pattern (not on the battle log): prediction stored once at first contact, often with only the hostile van in the 1,000 u radius; every group of the AI counts the same hostile death in the shared ledger while each own loss counts once; 27 of 119 `localRating` start/restart rows had hostile value 0.
  - Model: 3 groups of 20k, rated 0.8, hostile value 2k at contact then 60k, AI loses 12k and kills 4k per minute → before 2.00 for minutes 1–8, after 1.04 → 0.98.
  - `EnemyFightRecorder`: predicts at fight start and every `FIGHT_START_MAX_AGE_SECONDS` (60 s); a prediction waits while hostile value is 0 (beyond the plan). Bounds and formula unchanged; no interim cap.
  - `localRating` start/restart rows end with `tradeCorrection; predictedOwn; predictedHostile; actualOwn; actualHostile`. Note: `raw` in `localRating` already includes the correction.
  - Tests in `EnemyStrengthRatingTests`: `FightRecorder_LongLosingFightDoesNotEndWithACorrectionAboveOne`, `FightRecorder_LongWinningFightStillRaisesTheCorrection`, `FightRecorder_PredictsAgainOnceTheFightStartIsRetaken`, `FightRecorder_PredictionWaitsForHostileValue`.
  - Still above 1 for a losing AI: it trades better than a low rating predicted (rated 0.5, loses 10k, kills 4k per minute → about 1.15; documented contract); up to 60 s after a first contact with only the van; kills by allies or stations count; rating covers 2,000 u + spread, values only 1,000 u.
  - Side effect: long fights move the correction less in both directions (bad trade rated 1.5 → 0.59, was 0.50).
  - Proposed, not done: count hostile deaths and predicted hostile value once per AI; scale each window's prediction to the losses seen in it.
- Plan text of S4 as written before the work:
  - After S0 shows the real values in one battle: record a new prediction at each fight restart, so predicted and actual cover the same time.
  - Tests in `EnemyStrengthRatingTests`: a long losing fight never raises the correction above 1.
- [x] **S5 Rating reads the damage scales** — done `8cb9cb426`
  - `UnitCombatProfileFactory.AddHit`: hull and piercing DPS × `GetStructureDamageScale`; shield DPS and squadron targets unscaled (as `HealthModel` / `SquadronHealthModel`).
  - Stations: `UnitCombatProfile.FullHullDps` / `FullPiercingDps` keep the unscaled rates; `ForceComposition.AddStation` tracks station hull and shields; `CombatMatchup.TimeToDestroy` rates stations (full damage) and other structures (building scale) as two targets. `IsStrikecraftSpecialist` compares unscaled rates.
  - No double application: only `HealthModel` applied the scale; the BattleSimulator uses `HealthModel`.
  - Tests: `WeaponLoadoutBakeTests` (`CombatRating_HullDamageTakesTheStructureDamageScale`, `CombatRating_SquadronTargetsTakeFullDamage`, `CombatRating_AbilityDamageTakesTheScaleOfItsDamageType`; `CombatRating_HeavyWeaponsApplyCaliberDamageAndAccuracy` updated), `CombatMatchupTests` (`StationTarget_IsRatedAtFullHullDamage`, `StationInAForce_DiesAtFullHullDamageAndAPlatformBesideItAtTheBuildingScale`, `StrikecraftSpecialist_ComparesDamageBeforeTheStructureScale`).
  - Expected AI effects (direction): squadrons and carriers gain value per credit; shield damage weighs more; superlaser and beam damage gain weight; repair and shield regeneration count for more; platforms and mines rate as slower to kill for ship groups; rated kill times grow → `EnemyStrikeRules.KILL_SECONDS` commits more ships per target (watch in S7).
  - Open: `EnemyStrikeRules.ShipsToKill` passes a null structure kind → a station there would take the building scale without the siege bonus.
- Plan text of S5 as written before the work:
  - `UnitCombatProfileFactory`: hull DPS × `GetStructureDamageScale(damageType, target, fromStrikecraft)`; stations keep full damage (`TakesFullStructureDamage`).
  - Categories: `Combat`, `EnemyAi`, `Balance`. No tuned value pinned.
- [ ] **S6 Losing-fight window** — only after the S1–S5 check battle; decide from its `engage-then-lose` gate.
- [ ] **S7 Check battle**
  - Baseline `20261222_182615` (subagent run of `battle_gates.py`): early switches FAIL (all three AIs), `Player3` 4.76 state switches/min, `Player2` armada switches 1.06/min, engage-then-lose FAIL.
  - Pass marks: deaths on a `Retreat` order < 8% of AI losses (here 17–21%); Raid ↔ Engage flips ≤ 3 per AI; no retreat target beyond a hostile body; correction below 1 for an AI that loses more value than it kills.
  - User plays one 2v2 ≥ 20 min; no agent Play Mode.

## Found, not fixed (outside this plan)
- `Battle/Health/HealthLossEstimate.cs` says it mirrors `HealthModel.ApplyDamage` but lacks the structure damage scale → overkill protection overestimates hull loss, guns may leave a target too early. Affects every player's ships; needs its own fix.
  - Fixed 2026-12-22 in its own session, commit `1d06b8be6`: `HealthLossEstimate.EstimateLoss` takes `fromStrikecraft` and applies `GetStructureDamageScale` (stations full damage through `IHealthModelObserver.TakesFullStructureDamage`). Compile clean. 8 new cases in `HealthModelTests` (`Health`), not run.
- S7 pass mark "correction below 1 for an AI that loses more value than it kills" is not guaranteed by the ledger's contract (see S4); read `predictedOwn/actualOwn` in the new rows instead.

## Decisions (user)
- [x] S2: a cut-off group falls back to its own station (reverses "log only", 2026-12-10)? Taken as recommended on "execute full plan" (2026-12-22): yes.
- [x] S4: cap `MAX_CORRECTION` at 1 until the ledger is fixed? Not needed: the ledger was fixed in the same run; bounds unchanged.
- [ ] S0: pass `StrengthRatio` and `MustSpend` to the fleet snapshot (changes production through `IsFightingUnequal`)?
- [ ] S1: raise the raid margin above the capture margin if UltraHard still flips in S7?
- [ ] S6: lengthen the 60 s fight-start window or compare against the best start of the last ~150 s? Decide after S7.
- [ ] F6: combined AI fleets against a combined hostile fleet stay with the Decision Churn plan?

## Files
- `Assets/Scripts/Battle/EnemyAi/Group/States/EnemyRaidStructuresState.cs`, `EnemyEngageLocalState.cs`, `EnemyRetreatState.cs`, `EnemyGroupStateMachine.cs`
- `Assets/Scripts/Battle/EnemyAi/Sensing/EnemyWithdrawRoute.cs`, `EnemyRouteSafety.cs`, `EnemyLocalFightBuilder.cs`, `EnemyFightRecorder.cs`, `EnemyTradeLedger.cs`
- `Assets/Scripts/Battle/EnemyAi/Group/EnemyStrategicContextBuilder.cs`, `Fleet/EnemyUnitCommander.cs`, `Diagnostics/EnemyAiTelemetry.cs`
- `Assets/Scripts/Battle/Combat/Rating/UnitCombatProfileFactory.cs`, `Battle/Combat/Data/DamageMatrixData.cs`
- Tests: `Assets/Scripts/Tests/Editor/EnemyAi` (`EnemyStrengthRatingTests`, state machine and withdraw tests)

## Not verified
- No fix was simulated; nobody watched the match.
- "Hostiles ahead" counts use true positions from the order log, not what the AI knew.
- Piecemeal arrival is measured; its cause in deployment and gather code is not traced.
- F5 effect size; F3 cause.
