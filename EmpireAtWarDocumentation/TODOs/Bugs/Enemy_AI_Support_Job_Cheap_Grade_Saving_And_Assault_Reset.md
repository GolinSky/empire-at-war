---
category: Bugs
status: in-progress
created: 2026-12-09
---
# Enemy AI: Support Job, Cheap Grade, Saved Money, Assault Reset

Rules for every step: [[Rules/ENEMY_AI_CHANGE_RULES]]. Evidence: [[TODOs/Bugs/Enemy_AI_Fleet_Quality_Spawn_Facing_And_Platforms#Latest player battles (2026-12-08 evening; read 2026-12-09)]]. Structure: [[Review/Refactoring/Enemy_AI_Layers_And_Group_States]].

## Goal
- Special-ability ships (Interdictor and its peers) get their own job with a hard limit.
- No Cheap-grade ship after the early game. Money saved for a planned ship stays saved.
- A lost assault is detected and pulled back.

## Decisions
- D1 accepted (user 2026-12-09): `ViscountPrototype` is a battlecruiser → `Anchor`, `Quality`. Only `ViscountDreadnought` stays `SuperHeavy`.
- D2 accepted: new `Support` job for special-ability ships, limit 1 per AI. Ships: Empire `InterdictorStarDestroyer`, Rebellion `Dauntless`, Republic `HeavyDreadnought`, Separatist `Munificent`.
  - User 2026-12-09: only the Interdictor has Support as its one job. `Dauntless`, `HeavyDreadnought` and `Munificent` **keep their current jobs** ("others are important - anchors") and gain a Support entry.
  - D2a accepted: `HeavyDreadnought` and `Munificent` get **Sensor Jamming** (`DauntlessSensorJamming` 39). Data only. No gravity well (`Interdict` 57 needs a `GravityWellEmitter` on the prefab).
  - D2b accepted: Separatist ship = `Munificent`; it stays `Line` Cheap. (`Peleset` and `Recalcitrant` are not in `SeparatistFaction.asset` → not buyable.)
- D3 changed (user 2026-12-09: "more advanced but simple logic - calc current money + income + your fix"): no fixed level gate. The grade follows **money + income**: Cheap only when no better grade is reachable within a wait; the wait is longer from station level 4. Station critical → money only.
- D4 accepted: money saved for a planned ship is protected from other purchases.
- D5 accepted: verify and fix the assault fight reset.
- D6 accepted: critical only when the station dies within 180 s, see Step 6.
- D7 accepted: fleet emergency only from the main force, with a 30 s hold, see Step 4b.
- Not in scope: ally defense holding a lost fight (user decision 2026-12-04 stands). `Praetor` stays `SuperHeavy` until the user says otherwise.

## Verified Facts (source, 2026-12-09)

### Special ships
| Ship | Faction data | Abilities now | Jobs now |
|---|---|---|---|
| `InterdictorStarDestroyer` 217 | level 4, 6,000, `MaxCount` 3, not unique | 39 Sensor Jamming, 57 Interdict | none |
| `Dauntless` 310 | level 3, 5,000, `MaxCount` 3 | 39 Sensor Jamming | `Anchor` LastResort, `Line` Standard |
| `HeavyDreadnought` 5 | level 3, 4,000, `MaxCount` 20 | 6 Assault | `Anchor` Cheap |
| `Munificent` 102 | buyable | 5 Boost Weapon Power | `Line` Cheap |

- `MaxCount` is a queue limit (`PurchaseLimits.GetQueueLimit`); only `isUnique` ships exist once.
- `FleetJob` has 9 values (0–8); ints are serialized in `Assets/Settings/Data/AI/FleetJobs/*.asset` → append only.
- `SuperHeavy` is already a special job: not in the tier bill (`GetBill`), does not hold the wave (`Evaluate`).

### Cheap grade
- `EnemyFleetPlanModel.TryGetBestEntry`: first grade from Quality with an entry priced ≤ `spendLimit`. Low bank → Cheap.
- `EnemyFleetPlanPicker.TrySelectPlanUnit` spend limit: station pressure → money; `buyNow` or urgent → money + 30 s income; else the wave budget.
- Jobs with no Quality or Standard entry: Separatist `Artillery` (`Lupus` Cheap only).
- Roster label artifact: a unit with two jobs shows its first own entry (`FleetJobExtensions`), e.g. `Gladiator` reads `CapitalCarrier:C` when bought as `Artillery:S`.
- `162443`, both Empire AIs, 34 Cheap plan purchases (`Procursator`, `QuasarFire`, `ImperialVenator`, `Gladiator`) matched to their `fleetPlan` row:
  - 23 with `spend` = money: station pressure, so only the bank counted. Example minute 16.9: money 2,238, budget 83,382 → income ≈ 676/s (budget − money over 120 s). A Standard ship was seconds away; the AI bought a 2,000 `QuasarFire` every few seconds instead.
  - 10 with `spend` = budget at minutes 5–8, tier Medium. Likely, not verified: the better grades were still locked by station level.
  - 1 with the short limit (money + 30 s income).

### Station critical
- `EnemyStationPressureTracker.IsStationCritical` = `HasPressure` and time-to-loss < 2 × arrival of the quickest affordable defender (120 s when none is known).
- Time-to-loss = durability × window / damage in the last 5 s. Pressure latch = visible threat, or ≥ 0.5 % of maximum durability lost in the window. Both scale with station durability: no fixed health number.
- No upper cap: arrival includes the AI's own queue, so a long queue calls a far-off loss critical.
- Logs: 3 battles, 105 battle minutes, 11 AIs → one AI critical. `162443` Player1: 44 `production-wait` rows `critical=True` with time-to-loss 103–376 s and `etaSeconds=Infinity` ("no affordable combat unit can arrive before station loss"). 0 of 875 purchases had `critical=True`.
- Not verified: whether anything else is bought on a critical-wait tick.

### Saved money
- `EnemyFleetPlanPicker.SavedPickPrice` (kept pick, `FleetPlanSaving`). Only `EnemyHeroPurchase.LeavesPlanSaving` respects it.
- `EnemySurplusPurchase.TryBuy`, fitting ship, fallback, platforms, research, scout and second station ignore it.
- Urgent (defends base, team station pressure, unequal fight) drops a kept pick priced above money + 30 s income.
- `planOff=emergency` skips the plan; the fallback spends. Emergency was on for 26–66 % of purchases in spectator check 2.

### Assault reset
- `EnemyShipTaskGroup.CommitDecision`: every entry into `AssaultBase` from another state calls `EnemyLocalFightBuilder.RestartFight()` → `FightStartRaw` = NaN → next `NoteRating` takes the live rating as the start.
- `IsLosingFight(raw, start)` = raw < 1 and raw × 2 ≤ start. Re-entering at 0.46 → losing only at ≤ 0.23.
- Why the reset exists: battle `20261206_181755`, one fight ran 1,100 s on a start of 2.11.
- `162443` Player3: Assault → Hunt → Hold → Assault → Hold in 52 s at rating 0.46, 7 ships lost, no pull-back.

## Steps

One behaviour change per commit. Every step: telemetry row + test + `battle_gates.py` and `fleet_report.py` on the check battle. Code changes go through Opus 5.5 subagents; one recompile per run.

### Step 1 — ViscountPrototype job (data)
- [x] `RebellionFleetJobs.asset`: row `job 8, grade 0, ship 331` → `job 0, grade 0, ship 331`. Commit `3a5b5e93b`.
- [x] Review `EnemyAi` and `Balance` tests that read the Rebellion job list. No change needed.
- Done when: `fleet_report.py` shows `ViscountPrototype` under Anchor; `SuperHeavy` offers one Rebellion unit.

### Step 2 — Support job
- Run A 2026-12-09: commits `0fa407f97` (code, fields, tests), `53622845d` (job rows), `255261a21` (`fleet_report.py`). `EnemyAi` 1,122/1,122; `test_fleet_report.py` 12/12.
  - `FleetJobExtensions.IsFlat()` (Support) and `IsBesideWave()` (SuperHeavy or flat). Read in `GetTarget`, `IsAtFillLimit`, `CountSharedSlots`, `GetBill`, `Evaluate`, `GetNeed`.
  - `IsFallbackJobFull` judged only a unit's first job. Now a unit is over the limit only when every own job is full. Side effect: `Gladiator` (CapitalCarrier + Artillery) is full only when both are.
  - Sensor Jamming needs a live `HardPointType.SensorArray` hardpoint (`SensorJammingSettings.RequiredSubsystem`). `HeavyDreadnoughtShipView` and `MunificentShipView` have none → not data only. Run A2 adds the hardpoint to both prefabs, then the ability.
- [x] `FleetJob.Support = 9` (appended). Summary: special-ability ship (jamming, gravity well); flat limit.
- [x] `FleetTemplatesData`: field `support` per tier. Values: Poor 0, Medium 1, Rich 1.
- [x] `FleetJobsData.Doctrine`: `support` weight, default 1.
- [x] `EnemyFleetPlanModel`: Support is a flat job: target = template count (not × wave), not in `GetBill`, does not hold the wave, fill limit = target (no `JOB_FILL_LIMIT` 1.5×). Put the "flat job" rule in one place (`FleetJobExtensions`), not as a second `job == SuperHeavy` branch.
- [x] Count owned = alive + queued + waiting reserve (same count the other jobs use).
- [x] Job data, added rows only (no row removed):
  - Empire `217` Support Quality (its only job).
  - Rebellion `310` Support Quality; keeps `Anchor` LastResort and `Line` Standard.
  - Republic `5` Support Quality; keeps `Anchor` Cheap.
  - Separatist `102` Support Quality; keeps `Line` Cheap.
- [x] Run A2 2026-12-09, commit `7dce6d08f`: SensorArray hardpoint on `HeavyDreadnoughtShipView` and `MunificentShipView`, last in `HealthComponent.ShipUnits` and `EntityBindings.Injectables`.
  - Built with `ShipHardPointRegistry.AddClone` from each ship's shield generator; `healthWeight` 1 (health comes from `HardPointHealthBudget`, SensorArray type weight 1.2; no per-ship health list).
  - Heavy Dreadnought: parent `Body`, local (0, 5.62, −26), top of the aft command block.
  - Munificent: prefab root, local (0, 12.06, −17), top of the aft dorsal tower. Not the bow bridge: the shield generator already sits there at (−0.37, 10.01, 34.94).
  - Previews: `Logs/SensorArrayPreview/*.png`; marker on the hull in both.
- [x] Ability data, commit `dcfec64ce`: `DauntlessSensorJamming` (39) appended to `HeavyDreadnoughtShipData` (6, 39) and `MunificentShipData` (5, 39).
  - Old saves: `BattleSaveValidator.MigrateShipAbilities` adds a ready Sensor Jamming slot for both ships; `FitHardPoints` already adds a missing last hardpoint at full health.
  - AI uses it on its own: `AutoPowerDecider`, Defensive auto-power role.
  - Tests: Abilities 323/323, Balance 79/79, `RealEntityCompositionTests` 47/47 + 4 new cases, new save test 2/2.
  - Other failures seen in the same runs, in other assets (not checked on a clean checkout): Ships 4 (`ShipEngineGlowPrefabTests`, `ShipRoleValidationTests` Praetor and VictoryII, `UnitLightsHullPairingPrefabTests` Rebellion station), GameFlow 1 (`Validator_AddsReadyAbilitiesToLegacySecutor`), Health 4 (`WreckMaterialSyncTests` stations).
  - User: check hardpoint position and health in game.
- [x] Fallback path already asks the job limit (`IsJobFull`, commit `6af4667cd`) → covers Support after the all-jobs-full change; tested.
- [x] `fleet_report.py`: Support column.
- Rule: an owned ship counts in every job it has an own grade in → a `Dauntless` bought for `Line` fills Support; no second one is bought for Support.
- Edge: a full Support job must not block these ships in their other job. A unit is over the limit only when **all** its jobs are full; test with `Dauntless` (Support full, `Line` open → bought).
- Edge: `CountSharedSlots` gives a two-job unit's spare slot to a firepower job → flat jobs are left out, so Support adds no `Anchor` or `Line` slot.
- Edge: station critical keeps its exemption from job limits.
- Edge: Poor tier has target 0 → no Interdictor; confirm the fallback does not buy one either.
- Done when: every roster row shows ≤ 1 Interdictor (alive + queued) per Empire AI; the other factions hold ≥ 1 jammer from Medium tier on; their `Anchor` and `Line` purchases of those ships still happen.

### Step 3 — Grade follows money + income
- Rule: `gradeReach` = money + income per second × `standardWaitSeconds`. A ship job takes the best grade whose price ≤ `gradeReach`. Cheap only when no unlocked Quality or Standard entry of the job is within `gradeReach`.
- Run B 2026-12-09: commits `34fa1ad8c` (rule, data, waiting path, telemetry), `09f13738c` (fallback and counter path), `432bb23a0` (`fleet_report.py`). `EnemyAi` 1,141/1,141; `test_fleet_report.py` 13/13.
  - Formula owner: `EnemyFleetPlanModel.GetGradeReach(money, income, stationLevel)`; level from `EnemyFactionModel.CurrentLevel`.
  - Outside the plan: `EnemyFleetPlanModel.IsCheapGradeWaiting`, read by `EnemyShipPicker` (`TrySelectShip`, skip pass, counter pick, `RemoveJobFullCandidates`).
  - Waiting path: station pressure blocked keeping a pick, urgent dropped a kept pick above money + 30 s income. Both fixed: a kept pick stays while its price ≤ max(spend, reach); under pressure a paid pick that only lacks room is dropped.
  - LastResort cannot replace a skipped Cheap pick in the plan (it is tried after Cheap). Gap left open: in the fallback a unit listed only as LastResort, or whose own job elsewhere is above Cheap, is not held. Check in Step 7.
  - The picker's "critical → reach = money" branch is unreachable today (the plan is off while critical).
  - Side effect: kept picks now exist under pressure and when urgent → `EnemyHeroPurchase.LeavesPlanSaving` holds hero buys more often.
  - `fleet_report.py` ranks Support last among equal grades, so `Dauntless` reads `Line:S`, Interdictor `Support:Q`, `Gladiator` `Artillery:S`.
- [x] `FleetTemplatesData` (one owner for the numbers): `standardWaitSeconds` = 30; `standardWaitSecondsLate` = 90 from `lateStationLevel` = 4.
- [x] `EnemyFleetPlanModel.TryGetBestEntry` takes `gradeReach` beside `spendLimit`: Quality and Standard are tested against the larger of the two, Cheap against `spendLimit` and only after the better grades failed `gradeReach`. Wing jobs unchanged.
- [x] `EnemyFleetPlanPicker.TrySelectPlanUnit` computes `gradeReach` from `IEconomyModelObserver` money and the income rate it already reads. Station critical → `gradeReach` = money (today's behaviour).
- [x] A pick above the bank is kept and saved for (`FleetPlanSaving`), also under station pressure and when urgent. The wait is at most `standardWaitSeconds` by construction.
- [x] Fallback and counter picks (`EnemyShipPicker`) ask the same plan-model rule for a unit whose own grade is Cheap; no second copy.
- [x] Telemetry: `gradeReach` on the `fleetPlan` row; `cheapGradeSkipped` with job, unit wanted, price, money, income.
- [x] `fleet_report.py`: a unit with several jobs is labelled by its best own grade.
- Worked example (`162443`, minute 16.9): money 2,238, income ≈ 676/s → reach 22,518 at 30 s, 63,078 at 90 s → Standard and Quality in reach → the AI waits seconds, no `QuasarFire`.
- Edge: low income (50/s, bank 1,000) → reach 2,500 early, 5,500 late → Cheap stays allowed; a poor AI still gets bodies.
- Edge: Poor tier opens LastResort. If LastResort picks replace the Cheap ones in the check battle, apply the same reach rule to tier-opened LastResort (separate commit).
- Edge: Separatist `Artillery` keeps `Lupus` (no other entry).
- Done when: no Cheap-grade ship purchase with `critical=False` while a better unlocked entry of that job was within `gradeReach`.

### Step 4 — Saved money is a floor
- Run C 2026-12-09: commit `b02da5824`. `EnemyAi` 1,155/1,155 after Step 4b.
  - Rule owner: `EnemyFleetPlanPicker.LeavesSavedMoney(path, item, price)`; the hero's private copy is deleted.
  - Blocked: counter, fitting, fallback ship and wing, capture-wing fallback, capital override, surplus balance ship, platforms past the first, combat research, scout, patrol wing, interceptor, second station and its level, allied-siege platforms, heroes.
  - Left alone: station level, mining, income research (ranked above ships); first platforms; platforms for the own besieged station (user rule 2026-12-06); orbital-weapons research during a station assault; research at the unit cap.
  - No starvation: test `SavedMoney_KeptPickRenewedEveryTick_StillBuysMinersLevelsAndFirstPlatforms` (3 cases). A saving lasts at most 90 s (`FleetPlanSaving.TIMEOUT_SECONDS`), then is re-picked.
  - Measured leaks while a pick was kept (count / credits), `162443` then `144937`: emergency fallback 35 / 142,250 and 42 / 191,100; combat research 13 / 39,900 and 15 / 45,200; platforms 9 / 38,000 and 4 / 4,000; surplus 3 / 15,000 and 6 / 31,500; second station level 4 / 12,000 and 8 / 26,300.
  - Open: paths without their own test (fitting, capital, surplus, scout, patrol wing, interceptor, allied siege, combat research, second-station level) rely on the shared rule. The second station comes later. On `captureWings` and `noJobs` ticks a stale kept pick can hold beside-plan buys up to 90 s.
- [x] One rule in `EnemyPurchaseRules` (or the plan picker): a purchase outside the kept pick is allowed only when money − price ≥ `SavedPickPrice`.
- [x] Apply to: surplus, fitting ship, fallback ship and wing, platforms, combat research, scout, second station and its level. Hero already does.
- [x] Exceptions: station critical; fleet below its minimum (`NeedsMinimumFleet`).
- [x] Telemetry: `savedMoneyHeld` with the blocked path, unit, money, saved price.
- Edge: income research and mining stay allowed (they shorten the wait) → confirm with the user if the check battle shows long stalls.
- Done when: no purchase row with `path` ≠ plan while a kept pick exists and money − price < saved price, outside the exceptions.

### Step 4b — Fleet emergency scope (D7)
- Without it Step 4 is partial: emergency turns the plan off and the fallback spends the saved money.
- [x] `TryGetFleetEmergency`: main force only (`3a60bf175`, `EnemyShipTaskGroup.IsMainForce`); 30 s hold before it turns on and before it turns off (`e7e6d6879`, `EnemyFleetLossWatch.EMERGENCY_HOLD_SECONDS`, `fleetEmergency` on/off rows).
- [x] Emergency keeps a kept pick the money reaches within 30 s of income (`2aaf1e834`, `PLAN_SHORT_SAVE_SECONDS`). Otherwise it releases the kept pick and the fallback spends as before.
- First 30 s of a real collapse: the plan stays on, usually in urgent mode (money + 30 s income); no "what arrives in time" buying; the strongest-ship landing hold is not skipped. Emergency time is 30–75 s by difficulty, so a fast collapse can end before the emergency turns on. Check in Step 7.

### Step 5 — Assault fight reset
- Run D 2026-12-09: commits `3ca86e0f1` (re-entry keeps the start), `485118001` (`battle_gates.py`). `EnemyAi` 1,160/1,160; `test_battle_gates.py` 25/25.
  - Stamp: `EnemyLocalFightBuilder._assaultEndedAt`, rule `NoteAssault(assaulting, now)`; `stateSwitch` row gains `fightStart=restart|keep|none`.
  - Tests: `AssaultReentry_WithinTheReentryTime_KeepsTheFightStartAndPullsBack` (red before the fix), `AssaultReentry_AfterTheReentryTime_RestartsTheFight`.
  - **Correction of the first reading.** Log `162443`, Player3 main force:
    - The re-entry at 2,040 s reset the start from 1.561 to 0.893 (not to 0.46); the losing line fell from 0.78 to 0.45.
    - With the fix the later ratings (0.87–0.99) still sit above 0.78 → this fix alone would not have pulled the group back.
    - At 1,993 s `IsLosingFight` was already true (0.46 against 1.561). No retreat: "No safe local retreat anchor" → `CanDisengage` false. **The block was the missing withdraw point.**
  - The 52 s flip: no transition skipped the hold. Hunt and Assault ended because their gates closed (`canAssemble`, `canAssault` went false), which releases the hold by design; the armada intercept answer then took the group. The one-second Retreat → Hold at 1,076 s: the rating centre moved from the death spot to the fight (0.516 → 1.827), the retreat point was already reached, ally defense took the group back (decided behaviour).
  - Gate inputs flip with no hold. Main force in `162443`, all flips / flips under 8 s: `canAssemble` 39/18, 44/21, 112/52; `reinforcementPlan` 50/22, 53/20, 21/6; `endGame` 15/5, 6/2, 29/10 (Player1, 2, 3).
  - Gate tool signal: start rating ≥ `NO_HOSTILE_START_RAW` 20 (rows carry no hostile-present fact). `162443` engage-then-lose: Player2 7/8 → 7/7 pass, Player3 7/10 → 7/9 (2 real fights: 588 s, 1,948 s).
- [x] Test first: group assaults at start rating ≥ 1, drops below 0.5, leaves to Hunt or Hold, re-enters `AssaultBase` within 60 s → `IsLosingFight` stays true and the group retreats.
- [x] `EnemyShipTaskGroup.CommitDecision`: `RestartFight()` only when the last assault ended more than `ASSAULT_REENTRY_SECONDS` (60) ago. The `20261206_181755` case (1,100 s fight) still restarts.
- [x] Find why Assault → Hunt → Hold → Assault → Hold passed the switch hold in 52 s (rule 8). No hole in the hold; nothing changed.
- [x] `battle_gates.py`: engage-then-lose skips a fight whose start had no hostile (2 false alarms in `162443`).
- [ ] Open (user decision): a losing group with no safe withdraw point never retreats.
- [ ] Open (user decision): hold on the gate inputs (`canAssemble`, `reinforcementPlan`, `endGame`).
- Done when: the test passes; `162443`-style assault at 0.46 shows a retreat row within 30 s in the check battle.

### Step 6 — Critical window cap (D6)
- [x] `EnemyStationPressureTracker`: critical = pressure and time-to-loss < min(2 × arrival, `CRITICAL_MAX_SECONDS` 180). Commit `80bb327bd`; tests `Critical_IsCappedAtTheCriticalMaximum`, `Critical_WithoutAKnownDefenderKeepsTheFallback`.
- [x] Telemetry on every critical row: time-to-loss, arrival, `DefenseAdvantage`. Commit `22941f821`: `defenderArrival`, `criticalWindow`, `defenseAdvantage` appended to `purchase`, `production-wait`, `criticalLateDefender`, `lateDefenderSkipped`, `decision`/`sample`, `recoveryMode`, `defenseWaveHeld`.
- [x] Critical-wait tick: the AI buys only a missing miner it can pay for, else nothing. Blocked while critical: ships, wings, platforms, level, research, scout, hero, patrol wing, second station. A siege platform at the own besieged station is bought in the early step (no critical-wait row that tick). Log agrees: none of Player1's 44 critical-wait ticks has a purchase.
- Why: a tanker station dies slowly; a loss 6 minutes away is not critical, and critical switches off the plan, research and the Cheap rule of Step 3.

### Step 7 — Check battle
- [ ] One spectator battle at 4× (subagent), ≥ 35 battle minutes, all four factions.
- [ ] `fleet_report.py` and `battle_gates.py` on its stamp; record numbers per "Done when" above.
- [ ] Related tests: `-Category EnemyAi`, plus `Balance` and `Abilities` when Step 2 changes ability data.

### Check battle 1 — `20261209_223547` (2026-12-09)
- Seed 4242, Hoth Medium, 2 v 2 Hard: Empire (P0) + Republic (P2) against Rebellion (P1) + Separatist (P3). 37.5 battle minutes at 4×, stopped by hand, no decisive side, no station lost, no game exception.
- Outputs: scratchpad `fleet_report_223547.txt`, `gates_223547.txt`, `check7_223547.txt` (comparison `check7_144937.txt`).

| Step | Result | Numbers |
|---|---|---|
| 1 ViscountPrototype | holds | listed `Anchor:Q`; Rebellion bought no Viscount |
| 2 Support | holds | Empire Interdictors bought 2, lost 1 (`144937`: 6 and 16); jammer held 87–97 % of samples by the other three; Sensor Jamming fired on Heavy Dreadnought 4×, Munificent 3×, Dauntless 4× |
| 3 Grade rule | **does not hold** | 21 Cheap or LastResort buys with a better entry in reach: Republic 14 (10 plan), Empire 4, Separatist 2, Rebellion 1. Cause not known yet → Run F |
| 4 Saved money | mostly holds | emergency-fallback leaks 0 (`144937`: 17), combat research 0 (7). Left: second-station level 11 (before minute 8), heroes and extras 10, defense 3 |
| 4b Emergency | partly | purchases with `planOff=emergency`: Rebellion 6 %, Republic 6 %, Separatist 5 % (were 29–44 %); **Empire 23 %**, emergency on 54 % of the battle and from minute 28.0 to the end while `fleetAdvantage` read 1.9–2.8 |
| 5 Assault | cannot tell | no AI entered `AssaultBase` |
| 6 Critical | cannot tell | 0 critical rows; closest station pressure had time-to-loss 538 s |

- SuperHeavy purchases, all by the plan: Empire `Executor` minute 16.1 (bank 70,990); Republic `Praetor` 13.0 and 32.7, `Mandator` 14.5 and 21.8; Separatist `Malevolence` 14.5.
- No starvation: second station at minute 1.6 for all; station level 4 at 7.3–8.3 (`144937`: 7.1–7.7).
- New findings:
  - **Executor never landed** (bought 16.1, needs 50 capacity, free live capacity stayed 3–14; `landingHeldForStronger` held others up to 167 s). Republic `Praetor` took 15 minutes to land.
  - Bought but never landed: Empire 25, Rebellion 48, Republic 75, Separatist 44. Republic ended at 120/120 live with 148,423 banked.
  - "No safe local retreat anchor" while losing: 37 / 19 / 114 / 21 rows (`144937`: 28 / 11 / 41 / 19).
  - Gate "early switches (strike)": 81 / 40 / 67 / 70 against 16 / 19 / 23 / 46 in `144937` (other lineup and seed).
  - Empire Interdictors logged no auto-power rows.

### Run F — why Cheap picks remained (2026-12-09)
- Commits `6a4d862b2` (fitting pass), `5b7a47321` (`IsCheapGradeWaiting`), `72def78a4` (`fleetPlan` field `betterBlocked=<unit>:<room|waitingBuild|queue|none>`). `EnemyAi` 1,168/1,168.
- Causes of the 21 Cheap buys in `223547`:

| Count | Cause | State |
|---|---|---|
| 18 | Better ship in reach but could not be queued that tick: its build line was busy (`HasWaitingBuild`) or all ~7 production pipelines were in use. Republic bought one `Arquitens` per build time and `Pelta` in between | open decision; test `Grade_BetterEntryAtItsQueueLimit_TakesTheCheapShip` pins today's behaviour |
| 1 | Cheap ship fitted the last free capacity, the better one did not (`Pelta` at 3 free) | fixed `6a4d862b2`: job passed over in the fitting pass; under station pressure unchanged |
| 1 | Fallback: `HeavyDreadnought`'s Support Quality entry counted as a "better own grade" with Support at 5/1 | fixed `5b7a47321` |
| 1 | Stale kept pick: Bothan (Line LastResort) picked at level 2, bought 8 s after level 3 unlocked Standard | open decision |
| 1 | Correct: `Munificent` bought for Support Quality; the check read the wrong row | none |

- Saved-money floor leftovers: no spender skips the rule.
  - **Real leak:** the saving is cleared on the tick the pick becomes payable; level and hero steps run before the ship is bought and spend it (11 second-station levels, 3 heroes). Fix: keep the floor until the pick is bought.
  - `GolanIII` 12,000 at minute 15.3: the 90 s saving timeout ran out 4 s before the re-pick; the Executor slipped to 16.1.
  - Platforms at the own besieged station and first platforms: intended exemptions.
- Empire emergency 54 %: the main force's time-to-loss is a theoretical matchup (`CombatMatchup.TimeToDestroy`) of 11 ships against 56–75 local hostile units; it never stayed clear 30 s. Fleet advantage read 1.8–2.0. Proposed: dying = time-to-loss under the limit **and** fleet advantage < 1.
- Dreadnought landing: the Executor (capacity 50) lands only when live capacity ≤ 70 of 120; live stayed 87–115. Fleet emergency skips the strongest-ship hold (on 77 % of the time after the buy); the hold's 180 s expiry lets the next fitting ship land. Paid and never landed: Empire 25 / 266,000 credits, Rebellion 48 / 250,800, Republic 75 / 346,800, Separatist 44 / 233,600. Proposed: for a waiting ship of capacity ≥ 20, no emergency skip and no expiry; only defending the home station skips it.
- Early strike switches: all 258 in `EngageLocal` or `RaidStructures`, none in `AssaultBase`; growth from capture groups and non-ship targets; not tied to today's commits. Confirm only by a same-seed run on the commit before `34fa1ad8c`.
- Abilities at 4× speed: `EnemyShipAbilityController` restarts its caster list every 0.5 s of scaled time and checks 4 casters per frame; ships that landed late never get checked (25 entities with no auto-power rows, also in `144937`). Not from today's changes. Proposed: finish a round of casters before starting the next.

### Open decisions (2026-12-09)
- User 2026-12-09: "apply all four" → Run H: busy better ship skips the job, cancel rule with its four guards, emergency needs fleet advantage < 1, ability controller finishes its round.
- Run H done 2026-12-10. `EnemyAi` 1,213/1,213.
  - `bc8ff540d` busy better ship: `EnemyFleetPlanModel.TryGetBusyBetterEntry`; "busy" = offered, within max(spend, reach), `CanOrder` false (waiting build, queue limit or no free pipeline). Job passed over in both passes and next wave; Cheap and LastResort both held; station pressure turns it off. All jobs passed over → no ship, wings and other categories as usual, money banks, no kept pick. Row `busyBetterSkipped`.
  - `f20728fb1` cancel rule: `Economy/Purchases/EnemyOrderUpgradePurchase.cs`, first early purchase step, built on the saved-ship queue refund (`EnemyProductionService.CancelQueuedShip`, full refund). `CANCEL_MAX_PROGRESS` 0.5, `CANCEL_HOLD_SECONDS` 30, `EnemyPurchaseRules.CANCELLED_UNIT_REBUY_SECONDS` 120 (enforced in `CanReserve`). Cancel and better purchase on the same tick; lowest progress first, then cheapest. Bound: ≤ 20 cancels per 10 minutes per AI; worst-case test got 10. Rows `orderCancelled`, `cancelHeld`.
    - Open: cancels are still allowed during a fleet emergency and under non-critical station pressure.
    - Side effect: a type inside its 120 s rebuy hold counts as "busy" in another job where it is Quality or Standard → that job's Cheap entry waits up to 120 s.
  - `d25871e95` emergency: dying = time-to-loss under the limit and main-force `Snapshot.FleetAdvantage` < 1; 30 s hold on the combined condition; `fleetEmergency` row gains `fleetAdvantage=`.
  - `5778634c8` ability round: a new round starts only after the interval passed and the last caster was checked. 100 casters: 0.5 s at 1×, about 1.7 game seconds at 4×.
  - Found, unchanged: `AutoPowerTuning.castersPerFrame` duplicates `EnemyShipAbilityController.CASTERS_PER_TICK` (two owners of one number).
- [x] Busy better ship (18 of 21): pass the job over like the room case, except under station pressure. Accepted.
  - Correction: the Cheap ship does not "only join the queue". It builds on its own line in parallel. It then waits in the reserve behind stronger ships: the field cap (120) is the limit, not production (Republic: 75 bought ships never landed).
- [x] New (user 2026-12-09): the AI cancels Cheap or outdated queued orders, without a cancel loop, never past 50 % build progress. Design accepted:
  - Cancel a queued ship order whose job grade is Cheap or LastResort when a better ship of that job is unlocked and the money plus the refund pays it.
  - Guards: progress < 50 %; one cancel per 30 s per AI; the cancelled unit type is not bought again for 120 s; not while the station is critical or the fleet is below its minimum.
  - Existing base: the plan-ship refund (`SavedShipMoneyNeeded`, user 2026-12-07; loop history in battle `20261207_152659`, 243 refunds).
- [ ] Release a kept Cheap/LastResort pick when its job unlocks a better grade (recommended).
- [x] Keep the saved-money floor until the kept pick is bought. User 2026-12-09: "let's try it" → Run G, commit `f4216fc9e`.
  - The saving ends in `EnemyProductionStrategy.EvaluateProduction` after the plan ship's `Purchase` (`EnemyFleetPlanPicker.NoteBought`). Becoming payable no longer ends it.
  - Cause of the leak: the second-station level is checked before the ship in the same tick; heroes run on the next tick before the plan picks again.
  - Timeout left at 90 s: renewing it would let a stale pick block beside-plan buys for ever on `captureWings`, `noJobs` or `critical` ticks. Remaining gap: one production interval (1–4 s) after the timeout, the `GolanIII` case.
  - Test `SavedMoney_PayableKeptPick_IsBoughtBeforeAFlooredSpender_ThenTheFloorEnds` (3 cases); not run against the old code.
- [x] Emergency also needs fleet advantage < 1. Accepted.
- [x] Flagship landing: no emergency skip and no 180 s expiry for a waiting ship of capacity ≥ 20. User 2026-12-09: okay → Run G, commit `249cbeff8`. `EnemyAi` 1,181/1,181, `Balance` 79/79.
  - `EnemyDeploymentRules.IsFlagshipHold(capacity, fieldCap)`: capacity ≥ `EnemyFieldCapacityRule.FLAGSHIP_CAPACITY` (20, existing constant reused) and ≤ the whole field cap.
  - Home defense still lands everything (`defendHome`; any station pressure counts, so critical is covered).
  - While a flagship waits: wings wait too; structures land; anything that fits together with it lands.
  - No hard deadlock: it lands once losses bring live capacity to cap − its size. A quiet field with no losses holds everything else for as long as it stays quiet (follows from "no expiry").
  - Expected wait from `223547` (Empire after minute 16.1): about 22 capacity lost per minute, 17–45 to shed → 1–2 minutes.
  - `landingHeldForStronger` row gains `flagship=`, `missingCapacity=`.
- Rebel data, commit `534c0b92e`: `MC50` and `MC80Freedom` Line Cheap; capacity 5 → 4 and 8 → 5 (`RebellionFaction.asset` is the only place capacity lives).
- [ ] Losing group with no safe withdraw point falls back to its own station.
  - Source 2026-12-10: `EnemyWithdrawRoute.FindWithdrawPoint` checks the cut-off once, for the cheapest candidate only, and returns no point without trying the next. Home is already a candidate.
  - Not proven that the `162443` case was the cut-off: the anchor was already missing at 1,986 s with rating 1.50 (not losing).
  - User 2026-12-10: log the reason only, no behaviour change. Commit `9542e4a20`: `decision` and `sample` rows end with `withdraw=<none|noOwnShips|noLocalThreat|stationPressure|underFire|alliedStation|inAlliedZone|noCandidate|atPoint|cutOff>` (`EnemyWithdrawBlock`, carried through `EnemyRetreatPlan.WithdrawBlock`). `EnemyUnitCommanderTests` 247/247.
  - Battle `20261210_113402`: `cutOff` blocked 1 of 37 samples (F5 below) → no change recommended; the opposite problem (retreat at near-even odds, F1) dominates.
- [ ] Hold on the gate inputs `canAssemble`, `reinforcementPlan`, `endGame`.
- [x] Ability controller finishes a round of casters before restarting (4× speed). Accepted.
- User 2026-12-09: no more spectator battles for now; the user checks battles.

### User battle 2 — `20261210_113402` (2026-12-10)
- Log: `BattleTelemetry/Loading_20261210_113402_ai.csv`, 53 min. Human `Player0` Empire + AI `Player2` Empire beat AI `Player1` + `Player3` Republic (both Republic stations lost).
- User 2026-12-10: "too much retreat when need to attack". Plan only; nothing below is implemented.
- Main-force time by state:

| AI | Hold | DefendBase | AssaultBase | RetreatValue | Engage + Hunt + Raid |
|---|---|---|---|---|---|
| `Player1` (enemy) | 54 % | 23 % | 1 % | 9 % | 4 % |
| `Player3` (enemy) | 36 % | 34 % | 0 % | 9 % | 11 % |
| `Player2` (ally) | 56 % | 5 % | 21 % | 4 % | 9 % |

#### F1 — Retreat line is 1.0, not the profile's 0.5–0.8 (all three AIs)
- 28 main-force retreats; 25 by `losingFight`, 3 by `disengage`.
- 13 of 28 entered at local rating ≥ 0.70; 5 at 0.90–0.99 (`Player1` 777 s: 0.99, `Player3` 732 s: 0.98, 2,923 s: 0.95).
- 17 of 28 entered with fleet advantage ≥ 1.5 (`Player3` 2,583 s: 18 ships against 9, fleet 7.62, local 0.81).
- Cause: `EnemyStrategicDecisionModel.IsLosingFight` = `raw < EVEN_FIGHT && raw * 2 <= startRaw`. The start rating never expires outside an assault entry:
  - `Player3`: start 4.52 taken at 184 s (own value 2,500, hostile value 0) still used at 860 s.
  - `Player2`: start 1.61 taken at 411 s still used at 1,499 s (1,088 s old).
  - 14 of 25 losing-fight retreats used a start rating older than 180 s.
  - Any start ≥ 2.0 → every later dip under 1.0 forces a retreat for the rest of that "fight".
- Cost: the retreat latches up to 45 s (`MAX_RETREAT_LATCH_SECONDS`); losses in `RetreatValue`: `Player1` 18, `Player3` 13, `Player2` 6.
- More evidence, battle `20261214_190313` (user 2026-12-14, "retreat all the time"): `Player1` retreated at 0.99 (551 s), `Player3` at 0.93 (1,738 s); late-game losing-fight retreats at 0.5–0.9 for all three AIs. Source: [[Review/Bugs/Enemy_AI_Station_Assault_Gate_And_Center_Hold]] C7; that plan does not change `IsLosingFight`.
- Retreat → re-engage → retreat loops: `Player3` 2,570 s (11 s), 2,583 s (9 s), 2,923 s (10 s), 2,950 s (6 s); `Player2` 1,130 s (13 s), 1,146 s (5 s).
- Known since battle `20261206_181755` (one fight 1,100 s on start 2.11); Step 5 fixed it for assault entries only (`NoteAssault`).
- Proposed, one commit each:
  1. [x] Fight start rating ages out (`d13573241`): `EnemyLocalFightBuilder` takes a new start rating when the current one is older than 60 s (`FIGHT_START_MAX_AGE_SECONDS`, same length as `ASSAULT_REENTRY_SECONDS`). "Losing" then means "halved within the last minute". Row: `localRating event=restart`.
  2. [ ] Losing fight needs a real deficit: `raw < EVEN_FIGHT` → `raw < CAPTURE_PULL_BACK_ADVANTAGE` (0.8, existing constant). Only if retreats at 0.8–1.0 remain after item 1.
- Check: retreats entered at ≥ 0.8 → 0; retreats with fleet advantage ≥ 1.5 → few; losses per minute not higher than this battle.

#### F2 — Ally AI walks between two points instead of attacking (`Player2`)
- 46 `Hold` ↔ `AssaultBase` switches; 15 less than 10 s apart, 30 less than 30 s apart; fastest 0.5 s (2,095.3 → 2,095.8 → 2,096.4 s).
- The two destinations lie 2,000–2,300 units apart: assault staging (3,427 −221) and the human's fight (3,215 2,105).
- `Hold` here = "Push: joining the human ally's fight" (`EnemyHumanPushAnswer`), 1,138 s = 40 % of the battle.
- Cause 1, no hold on the override: the push answer replaces the state outside `EnemyGroupStateMachine`; the machine stays in `AssaultBase` (`stateHeldSeconds` keeps counting 12.1 → 12.7 → 13.2), so `MIN_STATE_SECONDS` never applies. The push ended 26 times: `outmatched` 18, `noFight` 4, `blocked` 4. `HUMAN_PUSH_HOLD_SECONDS` 20 holds a taken push only; nothing stops the next push 0.5 s after one ended. Breaks `Rules/ENEMY_AI_CHANGE_RULES` "every switch gets a hold".
- Cause 2, the assault never leaves staging: 117 of 148 `AssaultBase` samples read `teamAssault=Flank;staged=False;finalLeg=False` (392 s staging, 188 s of attack orders).
  - The AI is the flank of the human's siege and stages on the far side of the station, while the human already fights (`siege=orders|damage|fight`).
  - Every push override calls `EnemyTeamAssaultStaging.Leave()` → last member gone → `TeamAiCooperation` deletes the assault → `StartedAt` resets → `ASSAULT_STAGE_TIMEOUT_SECONDS` (60) never runs out.
- `canAssault=True` in 24/24 and 20/20 samples at 2,306–2,516 s; the fleet stayed in the push.
- Proposed, one commit each:
  1. [x] Push rejoin hold (`2762b60bd`): after a push ends, no new push for 20 s (`HUMAN_PUSH_REJOIN_SECONDS`). Row: `humanPush event=held`.
  2. [x] No staging beside a fighting human (`703e18927`): when the human siege reports `damage` or `fight`, the final leg starts at once; the AI attacks the station from its own side.
  3. [ ] Staging clock survives a short leave: `TeamAiCooperation` keeps an empty assault 60 s, so `StartedAt` is not reset by a brief override.
- Check: `Hold` ↔ `AssaultBase` switches under 30 s apart → 0; `staged=False;finalLeg=False` share of `AssaultBase` < 30 %.

#### F3 — State switches inside the 8 s minimum (all three AIs)
- Main-force switches less than 8 s after the previous one: `Player1` 30 of 84, `Player2` 46 of 128, `Player3` 45 of 110.
- `battle_gates.py`: early switches FAIL (strike 53 / 59 / 45); engage-then-lose FAIL (5/8, 2/6, 5/7 pulled back).
- Sources: forced states (`losingFight`, F1), answer overrides (F2), strike switches (open since `223547`).
- [ ] Recount after F1 and F2; decide then.

#### F4 — Enemy side defended for the whole battle (no change proposed)
- `Player1`: 866 s answering `Player3`'s pressed station, 50 of its 150 losses there (`Hold/allyDefense`). `Player3`: 50 of 171 losses in `DefendBase`.
- Strength mark 0.14–0.6 for most of the battle (enemy 20–28 ships against 7–15): staying home matches the 2026-12-04 decision (ally defense holds a lost fight).
- `fleetAdvantage` read 1.5–7 at the same time; the value is not comparable with `mark`. Do not use it alone as "should attack".
- Not explained by the log: `Player1` 495 s in `DefendBase` with "No recent station pressure" (1,337–2,281 s, 4–12 ships). [ ] Verify the source of that state before any change.

#### F5 — Withdraw reasons (answers the open decision above)
- Main force in a local fight below 0.6 and not retreating: 37 samples ≈ 3 min over three AIs.
- Reasons: `atPoint` 11, `inAlliedZone` 8, `noOwnShips` 7, `stationPressure` 4, `underFire` 3, `alliedStation` 3, `cutOff` 1.
- The cut-off blocked one sample → the per-candidate cut-off fix is not worth a change on this evidence.

#### F6 — Imperator never bought (user 2026-12-10)
- User: "no imperator - maybe enable hangar deployment - as it is same ship as isd I - so we can use it with venator II and secutor as capital carrier".
- Battle: Republic AIs bought `Tector` 37, `Secutor` 32, `Rothana` 1, `Imperator` 0.
- `RepublicFleetJobs`: `Imperator` (10) = Anchor Standard beside `Tector` (210) and `Rothana` (7), all 7,000 credits. The pick takes the best value per credit → `Tector` 236 pick rows, `Rothana` 19, `Imperator` 0.
- `ImperatorShipData`: 3 hangar bays (ARC-170, Y-Wing, V-Wing; reserve 2, `maxActive` 1 each) and `HangarMaxActive` 0 → never launches. `ISDIShipData`: 3 bays, `HangarMaxActive` 3.
- `ImperatorShipView.prefab` already has `HangarComponent`, `HangarLaunchPoint` and `Hangar` objects, like `ISDIShipView.prefab`.
- CapitalCarrier rows today: Quality `VenatorII` (6,500), `Secutor` (15,000), `Resolute` (hero); Standard `Venator`; LastResort `Acclamator`.
- Proposed (data only):
  1. [x] `ImperatorShipData.HangarMaxActive` 0 → 3 (`8c3630f28`).
  2. [x] `RepublicFleetJobs`: add `Imperator` CapitalCarrier Quality (user: with Venator II and Secutor); keep its Anchor Standard row.
- Checks at implementation: `EveryUnitPrefab_EveryHardPointIsAHealthUnit` (`Ships`); Hangar hardpoint present; `Balance` category; value per credit of `Imperator` against `VenatorII` (6 squadrons in reserve against the Venator II's count), else it loses that tie too.
- `ImperatorShipData.asset`, `ImperatorShipView.prefab` and `RepublicFaction.asset` carry uncommitted edits of another session (weapon loadout; one unit level 4 → 2, capacity 15 → 25). Commit only the hangar line, or wait for that session's commit.

#### Proposed order
1. F1.1 (fight start ages out) → 2. F2.1 (push rejoin hold) → 3. F2.2 (no staging beside a fighting human) → 4. F6 (Imperator data) → 5. user battle → 6. F1.2, F2.3, F3 only if the numbers still fail.

#### Run L — steps 1–4 implemented (user 2026-12-10: "Yes, start 1–4")
- [x] F1.1 `d13573241`: `EnemyLocalFightBuilder.FIGHT_START_MAX_AGE_SECONDS` 60; `NoteRating` retakes the start from the live rating; row `localRating event=restart`. `fightSeconds` now counts from the last restart. Trade recorder untouched.
  - Tests: `FightStartRating_OlderThanItsMaxAge_IsTakenAgainSoASteadyFightUnderEvenIsNotLosing`, `FightStartRating_HalvedInsideItsMaxAge_IsStillALosingFight` (`EnemyStrengthRatingTests`).
  - Test changed: `AssaultReentry_WithinTheReentryTime_KeepsTheFightStartAndPullsBack` re-entered at exactly 60 s → now 50 s, with an assert that it stays under the max age.
- [x] F2.1 `2762b60bd`: `EnemyHumanPushAnswer.HUMAN_PUSH_REJOIN_SECONDS` 20, second `EnemyAnswerHold` started in `ClearHumanPush` (any end cause); a running push is not affected. Row `humanPush event=held;secondsLeft=`. Test `HumanPush_EndedPushIsNotRetakenInsideTheRejoinHold`.
- [x] F2.2 `703e18927`: `TeamAiCooperation.CanStartFinalLeg(stationId, now, humanLeadInFight)` starts on `HumanLead && humanLeadInFight`; `TeamHumanAllies.SiegeEvidence` / `SiegeInFight` (Damage or Fight) fed from the siege latch. Orders-only siege still stages; AI lead + flank unchanged. Gate text gains `humanInFight=`.
  - Tests: `AHumanLeadInTheFightStartsTheFinalLegAtOnce`, `AHumanSiegeKnownByOrdersOnlyStillWaitsForStagingOrTheTimeout`, `AnAiLedTeamAssaultIgnoresTheHumanFightFact`.
  - Not covered by a test: the evidence → bool line inside `EnemyTeamAssaultStaging.Update`.
- [x] F6 `8c3630f28`: `ImperatorShipData.HangarMaxActive` 0 → 3, `roles` 33 → 97 (Carrier flag, required by `ShipRoleValidationTests` once the hangar launches; ISD I has it); `RepublicFleetJobs` + `Imperator` CapitalCarrier Quality; Anchor Standard row kept.
  - Committed through a temporary index: only these lines; the other session's weapon-loadout edits stay uncommitted in the working copy.
  - Prefab: 32 hardpoints, all in `HealthComponent.ShipUnits` and `EntityBindings.Injectables`, Hangar included.
  - Saves: no migration; the ship cap is read from data at load.
  - Value per credit (live data, includes the other session's loadout): `Resolute` 1.287, `VenatorII` 1.285, `Imperator` 1.217, `Secutor` 1.043. The first three tie inside the 10 % share → the fewest-owned wins → `Imperator` about one carrier pick in three. `Secutor` falls outside the tie.
- Tests, one run at the end: `EnemyAi` 1,254/1,254, `Balance` 79/79, `RealEntityCompositionTests` 49/49, `DependencyDirectionTests` 4/4.
- `ShipRoleValidationTests` 9/10: `Carrier_HasEnoughHangarBaysAndLaunchesSquadrons` fails on `RecusantDreadnoughtShipData` (2 bays, max active 1; data from commit `c15ccd07e`, another session). Not from this run; reported to the user.
- Not run: `Ships` category beyond that fixture, full suite, `battle_gates.py` on a battle after the change.
- `60c3e5210`: `battle_gates.py` engage-then-lose takes the losing line from the latest `start` or `restart` row; `test_battle_gates.py` 27/27; old log `113402` unchanged (5/8, 2/6, 5/7).
- Left for the user's next battle: retreats entered at ≥ 0.8 → 0; `Hold` ↔ `AssaultBase` switches under 30 s apart → 0; `finalLeg=False` share of `AssaultBase`; `Imperator` bought.

### User battle 3 — `20261210_134157` (2026-12-10, read only, no code)
- Log: `Loading_20261210_134157_ai.csv`, 4,512 s, source `0ed0944fc` (Run L in). Medium map, seed 144182492, `DestroyEnemyFleet`.
- Sides: human `Player0` + AI `Player2` (Republic) vs AI `Player1` + `Player3` (Empire). Stations: human (2351, 1530), `Player2` (−150, 2801).
- User: left the battle near the end, came back, asks whether the enemy attacked the station and whether that attack was long.

#### Timeline of the human's absence
- 2,294 s: last manual order. Automatic abilities until 2,563 s → the human fleet fought on alone and was gone by then (visible hostile ships 27 → 3).
- 2,560–2,950 (6.5 min): no assault. `assaultRaw` ≥ 3 in 46/50 (`Player1`) and 62/62 (`Player3`) samples, fleet advantage ≥ 4, zone majority and secured center in all → `canAssault=False` in 47/50 and 56/62. Only closed term: `reinforcementPlan=False` (46/50, 56/62).
- 2,951–3,070: `Player3` alone assaults the human station (gate opened when its unit capacity filled → `capitalCapped=True`). Nearest ship 626 from the station. `Player2`'s fleet (12–16 ships) comes to defend → `assaultRaw` 6.46 → 0.90 → assault dropped. Correct behaviour.
- 3,070–3,454 (6.4 min): both enemy fleets fight `Player2` at its base under the armada answer `Hold / Intercept: … threatens its None`. `Player2` main force 12 → 1 ships; its station shields 1.6 M → 0.
- 3,454: second assault on the human station (`Must spend: the reserve is full`). 4 ships per fleet.
  - 3,512–3,657: staging 1,300 from the station (145 s; the 60 s wait restarted once).
  - 3,657: final leg. 3,690: first `allyDefense requester=Player0`.
  - 3,740–3,830: back to staging (90 s). 3,830: final leg.
  - ≈ 3,880: human station destroyed (last `allyDefense` for `Player0` 3,882; `Player1` pathfinder and rally retarget to (−150, 2801) at 3,880; `StationIncomeSource` 175 → 140 at 3,894, same step `Player2` shows when its last station dies).
- 3,880–4,190: `Player2`'s station (already 20 % hull) and its second base (`entity=276`) destroyed.
- 4,333 s: the human's first manual order after the break.

#### Answer: the attack itself was short, its start was late
- Under fire ≈ 190 s (3,690 → 3,880). Decision → kill 425 s, of which 235 s waiting in staging.
- First attempt 657 s after the last human order; the kill 1,586 s (26 min) after it.
- Station kill rate with 7–8 ships ≈ 21,000 hull/s (`entity=276`: 2.47 M in 116 s).

#### G1 — A base assault needs a reinforcement plan even at `assaultRaw` ≥ 3
- `EnemyStrategicContextBuilder.RateAssaultGate`: `assaultPlanned = assaultRaw >= 1 && (allyAssault || HasAssaultReinforcementPlan && (zoneMajority || decisiveSurplus || endGame))`.
- `pushes` (`assaultRaw >= PUSH_ADVANTAGE` 2.5) only waives the center term, not the plan term.
- `EnemyProductionService`: plan = `IsAssaultCapitalCapped || hasCapitalBuilding && (hasHeldReserve || …)` → below the capacity cap the fleet waits for a capital in the queue plus a held reserve.
- Cost in this battle: 6.5 min at 4–10× fleet advantage against a base with no fleet.
- Proposed: `assaultPlanned` also true when `pushes` (rating includes the base's guns and platforms). Row: existing `canAssault=` fields. Test: plan false + `assaultRaw` 3 → `canAssault`.

#### G2 — Team assault staging restarts when one fleet leaves `AssaultBase` for a few seconds (was F2.3)
- 3,539: `Player1` → `Consolidate` 56 s → back → `staged=False` → second 60 s wait. Total 145 s at the staging point.
- 3,740–3,742: both fleets drop `staged=True;finalLeg=True` → `False;False` while they fire on the station; no `stateSwitch` row at that time, roles unchanged. Cause not identified from the log (hostile count 4 → 7 → 11 in the same samples). Needs a row on assault create/delete.
- 3,758: lead `Player3` → `Consolidate` 7 s → back at 3,765 → roles swap (`Player1` Lead, `Player3` Flank), consistent with `Leave()` deleting the assault. Final leg again at 3,830 → 90 s lost in total.
- Staging share of `AssaultBase` samples: `Player1` 38/102 (37 %), `Player3` 39/143 (27 %).
- Proposed: (a) an assault whose final leg started stays in its final leg for a fleet that rejoins inside `ASSAULT_RETRY_SECONDS`; (b) `StartedAt` survives a leave shorter than the stage timeout.

#### G3 — Flank staging point outside the map
- 3,740–3,756: `Player1` flank staging `orderDestination=(3614–3632, 493–497)`; `map_max` 3450.
- `EnemyTeamAssaultStaging.GetFlankStaging` only checks the distance to the center (`limit = distance(station, center) + standOff * 0.5`), not the map rectangle.
- Not verified: where the ships actually went (nearest ship to the station in that minute: 171).
- Proposed: skip flank angles whose point lies outside the map bounds.

#### G4 — Armada intercept rates ships only, also when the armada stands at its own station
- 3,070–3,454: `armadaResponse response=intercept;asset=None` with `mobile` 1.36–5.41; the same fleets' `localRaw` median 0.60 (`Player1`, 44/49 samples under 0.8) and 0.42 (`Player3`, 34/34 under 0.8).
- Intercept points 113–813 from `Player2`'s station → the station and platforms fire, the rating does not count them (`RateAgainstArmada(…, false)`).
- State is `Hold` (team answer) → the retreat rule of the state machine does not run.
- `battle_gates.py` losses: `Hold/intercept` is `Player1`'s top cause, 56 of 111.
- Outcome here was still a win for the enemy (the ally's fleet died first), so this is a cost, not a lost battle.
- Proposed: rate an intercept at the armada's position with hostile stations/platforms in reach (same rating the assault gate uses), or drop the intercept when `localRaw` < `RetreatAdvantage` for `MIN_STATE_SECONDS`.

#### G5 — Ally AI flips between its own base and the human's
- `Player2` main force 3,680–3,900: 22 switches `DefendBase` ↔ `Hold / Answering an allied station under pressure`, 1–8 s apart, with 3–5 ships and its own station at 20–45 % hull.
- `Player2` lost 194 ships (`Hold/hold` 58, `DefendBase` 52); new ships entered the base fight one at a time (`RebuildFleet` → `EngageLocal` at `localRaw` 0.01, 5 loops 3,453–3,640).
- Proposed: ally defense is not taken while the own station is under pressure (own base first), plus the answer hold from F3.

#### G6 — Observation: fleet size at the field cap
- Field cap 120 (`live=116/120`): `Executor` 50 + 2 `Allegiance` 40 + `Xyston` → 3–4 ships per enemy fleet from 3,200 s.
- Purchase capacity 480/480 from 3,015 s (`Player3`) and 3,700 s (`Player1`); `heldCapitals` 16–18 wait in reserve.
- Money at the end: `Player1` 486,453, `Player3` 633,543 (income 795/s). Nothing left to buy.
- No change proposed; user decides whether a 4-ship super-heavy fleet is wanted.

#### Run L numbers in this battle
- Main-force retreats: 17 in 75 min (battle 2: 28 in 53 min). `RetreatValue` share 4 % (was 9 %).
- Entered at `localRaw` ≥ 0.8: 8 of 17 (`Player1` 2, `Player2` 3, `Player3` 3), all `losingFight` → F1.2 (losing needs raw < 0.8) still open.
- `localRating event=restart` rows: 94 / 104 / 114 → the 60 s expiry runs.
- Human push: 16 pushes, 10 ends, 0 started inside 20 s of an end, 2 `held` rows → F2.1 holds.
- Ally `Hold` ↔ `AssaultBase`: 0 switches; `Player2` never assaulted and `humanInFight=True` never occurred → F2.2 not exercised.
- `Imperator`: 10 bought by `Player2` (`Secutor` 24, `Tector` 15, `Resolute` 12) → F6 works.
- `battle_gates.py`: early switches FAIL (strike 16 / 31 / 27); engage-then-lose FAIL (4/6, 3/7, 4/8 pulled back); gaps < 2 s FAIL `Player1` 11 %; reinforced zones FAIL `Player2` 8/10; other gates PASS.
- Main switches under 8 s after the previous: 28/106, 53/132, 29/99 → F3 still open.

#### Proposed order
1. G1 → 2. G2 → 3. G3 → 4. G4 (Run M, done) → 5. F1.2 → 6. G5 / F3 (not approved).

### Run M — G1–G4 (2026-12-10, user approved "start 1–4")
- G1 `7fa9e7630`: `EnemyStrategicContextBuilder.IsAssaultPlanned` → `assaultRaw` ≥ `PUSH_ADVANTAGE` (2.5) passes the plan term like an allied assault. Other `canAssault` terms unchanged. `HasAssaultCapitals` already passed at 2.5. Gate text adds `push=`.
- G4 `97918672b`: `EnemyGroupForces.RateInterceptAt(own, value, area, fight)` → fleets at the reach area as before + hostile armed platforms, stations and repairers within `LOCAL_ENGAGEMENT_RADIUS` (1000) of `armada.Center`. Own structures stay out. `EnemyArmadaAnswer.RateIntercept` feeds `SelectArmadaResponse` and `BeatsNearbyArmada`; `armadaResponse mobile=` carries it.
  - An armada beside a hostile base that threatens no asset → not answerable → `response=none` (not `noAssetOutmatched`).
- G3 `96c764d7f`: flank candidates must lie `MAP_EDGE_MARGIN` (= `FleetCohesion.RADIUS`, 800) inside `IMapModelObserver.SizeRange` and pass the center test; lead point and fallback clamped with `ShipAvoidancePlanner.ClampToMap`. `EnemyStrategicContextBuilder` takes `IMapModelObserver` (last constructor parameter). Test support `Tests/Editor/Support/TestMap.cs`.
  - Read: `ShipMoveComponent.SetTargetPosition` and `TacticalMarkerRegistry` clamp destinations to the map → ships stopped at the edge; staging was measured against the unclamped point → likely `staged=False` until the 60 s timeout (not confirmed from the log).
- G2 `a6f6fcc83` (+ test setups `5111413da`):
  - `TeamAiCooperation.ASSAULT_REJOIN_SECONDS` 120: the assault record lives until no member joined for 120 s. A rejoin coordinated within the window, or a replaced AI lead → `StartedAt` and `FinalLegStarted` kept. A lapsed human lead still restarts. `LeaveAssault` takes no time.
  - `EnemyAssaultBaseState.Execute` did attack-move a force inside the stand-off to the staging point (`Cohesion.HoldAtPoint`). Now: inside the stand-off → no `AssaultStaging`, counts as staged.
  - Gate text adds `inStandOff=`, `stageStart=new|coordinated|lead|kept`, `stageAge=`. `finalLeg=` now reads the team's final leg (before: "no staging point").
- Verification: recompile 0 errors; `EnemyAi` 1,267/1,267, `DependencyDirectionTests` 4/4, `Composition` 52/52.
- Not run: `battle_gates.py` before/after (no new battle log yet).
- Check in the next battle: `push=True` rows with `canAssault=True` and no plan; `stageStart=` / `stageAge=` at every staging start; no `response=intercept` at a hostile base; staging share of `AssaultBase` samples (was 37 % / 27 %).
- Tuning values for the user: rejoin window 120 s; map edge margin 800.

### Spectator check after Run M (2026-12-10, agent, user asked for it)
- Setup: 4 AIs, all UltraHard, Medium map (±3000), fast speed (4×), 46 battle min each, source `b42640d16`, 0 console errors. Runner: scratch `run_battle.sh <label> <min> <Faction:team>...` (not in the repo).
- Battle 1 `20261210_165856`: Empire + Empire (`Player0/1`) vs Republic + Republic (`Player2/3`). Lost ships 39 / 29 vs 120 / 127. No station dead; `Player3` station 284k hull at the end.
- Battle 2 `20261210_171153`: Empire + Rebellion vs Republic + Separatist. Lost ships 41 / 54 vs 121 / 127. No station dead; both losing stations at full hull (1,620k).
- Full EditMode suite before the battles: 6,252/6,252 + `EditorPlayMode` 7/7, after 7 fix commits for 20 older asset/data failures (`9d9f7c974` `0d02b6e9d` `ea3ac01ec` `ac924a49b` `40e8a1077` `66275bcfd` `b42640d16`).

#### Run M fixes in these battles
- G2: one team assault (battle 1, 2,516 s): staging 46–48 s, one `stageStart=coordinated`, no restart, final leg before the 60 s timeout. Battle 2: assaults alone (`teamAssault=None`).
- G3: 25 staging rows, max |coordinate| 1,804 → none outside the map margin.
- G4: main rows under an intercept → `localRaw` median 1.52 / 1.37 (battle 1), 1.44 / 0.97 (battle 2); under 0.8 in 2–9 %. Losses in `Hold/intercept` 6, 4 (battle 1), 11 (battle 2 `Player1`). Was median 0.42–0.60 and 56 losses.
- G1: `push=True` + `canAssault=True` with no plan in 73 / 89 rows (battle 1) and 20 / 8 (battle 2), all in the first 10 min → state stayed `Hold` (armada intercept), `EngageLocal`, `Consolidate`. The idle-enemy case of battle 3 did not occur.

#### New findings
- H1 **Leader cannot finish** (both battles; same as G6 and the 2026-12-05 sweep):
  - From ~1,200–1,400 s the winners field 3–7 ships (`live=90–111/120`, `capacity=478–480/480`), `heldCapitals` 17–29, money 350k–676k at the end, income 683–690.
  - Their ratings: fleet 1.6–2.5, `localRaw` 0.40–0.60, `assaultRaw` 0.31–0.86 → `canAssault` 0 in every 3–5 min window after 900–1,080 s.
  - State: `HuntFleet` "Must spend: the reserve is full, so the whole fleet attacks the enemy fleet." 190 / 194 rows (battle 1), 196 / 84 (battle 2) at `localRaw` median 0.45–0.59. `AssaultBase` only by must-spend (29 / 26 rows, battle 1).
  - End rosters: `Allegiance`+`Executor`+`Xyston` (3 ships); `Allegiance`×3+`Executor`; `HomeOne`+`Mediator`×2+`Viscount`.
- H2 **A base never seen rates as undefended**: battle 2 `Player2` (Republic, 8–11 ships, losing) → `assaultRaw` median 24.65 / 58.47 / 37.03 in 2,100–2,766 s against stations at 4,205k (hull + shields); `canAssault` 67/67 in 2,100–2,400. `EnemyNearbyForces.AddHostileStations` skips a station that was never visible. It did not assault only because it answered allied station pressure / `DefendBase`. G1 widens this: no reinforcement plan needed at `assaultRaw` ≥ 2.5.
  - Proposed: a standing hostile player base always counts in `RateAssaultAt` (its position is known from the start; it is the assault target).
- H3 Intercept scan radius (small): 10/14, 9/12 (battle 1) and 9/12, 9/12 (battle 2) intercept points lie 1,002–1,488 from a hostile station, just outside the 1,000 scan of G4. Station reach incl. hull ≈ 1,240 (from the 1,638 stand-off in battle 3; not measured here). Ratings there were fine (see G4 above).
  - Proposed: count a hostile station when the armada is inside its hull radius + weapon range, not a fixed 1,000.
### Run N — H1–H3 (2026-12-10, user: "fix all 3 issues")
- H2 `a8c2e1629`: `EnemyNearbyForces.AddStandingHostileBases` → every standing hostile player base counts in `RateAssaultAt` / `RateInterceptAt`, seen or not. Local fights keep `AddHostileStations` (seen/known). Trade-off: the AI knows an unscouted station's level.
- H3 `0214bd84e`: `RateInterceptAt` counts a station within max(`LOCAL_ENGAGEMENT_RADIUS`, hull radius + weapon range); shared `EnemyTeamAssaultStaging.GetStationReach`.
- H1, three commits:
  - `6f173ffd7`: snapshot fact `EnemyFleetAtBase` (hunt target, or the remembered fleet, at the base target); `EnemyAssaultBaseState.MustSpendFleetAtBase` 0.88 "Must spend: the enemy fleet shelters at its base, so the whole fleet assaults the base."; the two must-spend hunts are off while it is true; `PrefersHuntOverAssault` no longer swaps this assault back (both evidence battles were `DestroyEnemyFleet`). Gate text `fleetAtBase=`.
  - `fb807bb8c`: `EnemyTargetFinder.IsNearBase` → within max(`BASE_EXCLUSION_MARGIN` 900, station reach).
  - `7d54f009c`: `EnemyAssaultBaseState.MustSpendEndGame` 0.88, before the must-spend hunt in the rule order: `MustSpend && IsEndGame && HasEnemyBaseTarget && FleetAdvantage ≥ 1`, no `CanAssaultBase`. "Must spend in the end game: nothing is left to buy, so the whole fleet assaults the enemy base." Outside the end game the order stays fleet → zone → income → base.
  - Changed expectations: `EndGame_OpenAssaultGateBeatsTheMustSpendHunt` closed-gate case → `AssaultBase`; `Rules_AreScoredByWeight_AssaultBeforeHuntOnEqualWeight` allows two equal `AssaultBase` rules and checks `MustSpendEndGame` before the must-spend hunt.
  - Below the must-spend line with the fleet at base and no zone or raid target → `Hold` (was: last-resort hunt into the base).
- Verification: `EnemyAi` 1,285/1,285 after the last commit; recompile 0 errors.

#### Check battles (agent, 4 UltraHard AIs, Medium, 4×, 46 min, 0 console errors)
- `20261210_175810` (Empire + Rebellion vs Republic + Separatist; source `0214bd84e`): `mustSpend` + `fleetAtBase` in 1 row; hunts fought 1,000–1,500 from a station in 49/92 rows → reach refinement `fb807bb8c`. `assaultRaw` 0.12–0.85 for all AIs from the first second (H2). No station damaged.
- `20261210_181431` (Empire + Empire vs Republic + Republic; source `fb807bb8c`): sheltering assault 9 rows (`Player0`), 0 (`Player1`, 80 must-spend hunts, target at the other base or outside the reach). No station damaged; winners 16–19 held capitals, 275k–280k → end-game rule `7d54f009c`.
- `20261210_183115` (same lineup; source `7d54f009c`): winners `AssaultBase` 34 % / 35 % of main-force time (was 2–4 %): end-game assault 156 / 188 rows, sheltering assault 47 / 35. `Player2`'s station (entity 3) destroyed at ~2,235 s; its second station (entity 282, built 2,248 s) at 168k hull at 2,429 s, gone after. `Player3`'s station 1,361k of 1,620k hull at the end. Losses: winners 37 / 37 (in `AssaultBase` 7 / 9), losers 175 / 133. State switches 2.95 / 3.13 per AI-min PASS (was 4.5–5.2 FAIL).
- Not solved: the battle still ran 46 min without ending; winners ended with 512k–537k credits and 21–25 held capitals at 4–7 ships on the field (G6, field cap).
- Field capacity and price per ship (from `production-wait` rows): Executor 50 / 70,000; Viscount 50 / 80,500; Mandator 35 / 40,000; Xyston 25 / 20,000; Allegiance 20 / 15,000; Invincible 18 / 14,000; ISD I 10 / 7,000; Victory II 5 / 5,200. Field cap 120, purchase capacity 480.

### User battle 4 — `20261211_095512` (2026-12-11, player build, read only, no code)
- 1v1, human Republic (`Player0`) vs AI Separatist (`Player1`), Small map, `DestroyEnemyFleet`. Log 21–2,301 s (log time = battle time − 185 s); build has Run N (`fleetAtBase=` in the gate text).
- Player build log is reduced: no `_map.csv`, no `_ai_orders.csv`, samples every ~16 s, reason text ends at `withdraw=` (no pressure source, no order destination) → attacker kinds and positions are not in the log.
- User: after the human took the center, the AI only waited at its station. Wanted: wait a while, kill the attack fleet, then retake the center, flank, take other zones, assault the base, hit the fleet from behind.
- Zones: AI took the center at 315 s, human retook it at 456 s and kept it. Center then held by 21–30 human defenders and 10–11 platforms (`zoneAlloc`). Income: human 627–697, AI 459–529.
- AI main force time share: `DefendBase` 51 %, `Hold` 32 %, `RetreatValue` 7 %, `EngageLocal` 1 %, `RaidStructures` 1 %. No `HuntFleet`, `CaptureZone`, `AssaultBase`.
- `DefendBase` "Known attackers threaten the station" 311–580 s and 709–1,621 s (73 rows, ~20 min), `withdraw=stationPressure` in all, committed = every ship in 61/73 rows, `idleShips=0`.
  - After 700 s (57 rows): `localRaw` median 3.2 (≥ 2 in 43), `defenseAdvantage` median 6.24 (≥ 2 in all 57), `critical` in 8, fleet rating median 1.35.
  - Station (entity 2): shields gone by ~1,100 s, hull 1,573k (831 s) → 598k (1,551 s), destroyed ~1,625 s. Second station (entity 153) 2,592k → gone by ~2,050 s. AI ended with 0 ships and 116k credits (no station left to build at).
- Cause in code:
  - `EnemyStationPressureTracker`: any visible threat or sustained damage sets `HasPressure`; it clears after 30 s quiet.
  - `EnemyDefendBaseState.UnderAttack` scores 0.9 whenever `HasStationPressure` → beats every offensive rule. Detachment share = max(0.34, `BaseThreatRatio` × 1.5); `baseThreat` median 1.37 → the whole fleet.
  - Pressure also switches off `canAssault`, `mustSpend` and the armada answers.
  - `EnemyDefenseOrders` already sorties at `PRESS_ADVANTAGE` 1.5 (attack the attackers where they stand); with a 3–6× rating the station still bled for 13 min → the besiegers were not caught (cause not in this log).

#### Run O — J1, J2 (2026-12-11, user: "implement both")
- J1 `7654f2e0f`:
  - Fact `EnemyStationPressureTracker.DefenseHolds` (`NoteDefense(now)`, called by `EnemyFleetSituationAssessor.AssessStation`): pressure on, not critical, `DefenseAdvantage` ≥ `DEFENSE_HOLDS_ADVANTAGE` 2 for `DEFENSE_HOLDS_SECONDS` 60 without a dip. Ends on critical, advantage < `DEFENSE_BREAKS_ADVANTAGE` 1.5, or pressure off; re-arms after another 60 s.
  - `EnemyDefendBaseState.DetachmentShips(homeShips, adv)` = max(ceil(home × 2 / adv), ceil(home × 0.34)), capped at the home fleet, min 1. Advantage 6 → 12 ships keep 5; 3 → two thirds; 2 → all.
  - `EnemyShipTaskGroupPlanner.UpdateHomeGuard`: a home guard group (plain `EnemyShipTaskGroup`, `builder.IsHomeGuard`) takes the reserve ships nearest the station, never the flagship. It only grows while the defense holds; it dissolves into the reserve when the defense stops holding, on turtle / last stand, or when the detachment would be every ship. `EnemyAllocationPool.Collect` never pools guard ships.
  - Snapshot `StrikesBack` (main force, `DefenseHolds`, guard > 0) → `DefendBase.UnderAttack` scores 0 and has no entry bypass → the main force follows the normal rules (hunt, zones, raid). Snapshot `IsHomeGuard` → the guard defends with every ship through `ExecuteDefense` (sortie included).
  - Still blocked by pressure: base assault, must-spend, armada / human-push / zone-strike answers.
  - Telemetry: gate text `defenseHolds=`, `homeGuard=`, `released=` (player builds too); `stateSwitch` gains `strikesBack=` and "The station holds: the rest of the fleet strikes back." (Editor / dev only).
  - The 2026-12-07 rule "a station with money keeps every ship at home" now applies only while the defense does not hold.
- J2 `ba89b5983`: `stationPressure` row (also in compact / player logs): `on;ships;squadrons;structures;nearest;farthest;defenseTarget;cause;threat;defenseAdvantage;timeToLoss;critical;defenseHolds;homeGuard;released`. Written on pressure on, off, and at most every 30 s (`TryTakePressureRow`); counts come from `EnemyBaseThreatBuilder.Build`.
- Verification: recompile 0 errors; `EnemyAi` 1,306/1,306 (21 new). No existing expectation changed. No battle run.
- Why player-build logs are reduced: `AiTelemetryLog.IsCompact` is true outside `UNITY_EDITOR || DEVELOPMENT_BUILD` (only `_compactKinds`, samples every 15 s, context block skipped); `BattleMapTelemetry` and `ShipOrderTelemetry` are compiled only for Editor / development builds.
- Bomber siege (read): nothing targets a carrier that stands off. `EnemyBaseThreatBuilder` marks only hostiles whose weapons reach the station; against strikecraft only escorts intercept (`EnemyDefenseOrders.Interceptable`); `EnemyLocalThreatPicker` skips squadrons. With J1 the released main force hunts the closest known hostile ship, which can be that carrier.
- Open edges: pressure from damage alone with no known attacker → `DefenseAdvantage` is the maximum → the defense "holds" and two thirds leave with nothing to hunt; a lone flagship can be the only released ship; guard dissolves when the advantage falls back to 2.

#### Proposed (implemented above)
- J1 Strike back while the station holds: station pressure that is not critical, with `defenseAdvantage` ≥ 2 for 60 s → `DefendBase` keeps only the detachment the threat needs (min 0.34 of the fleet); the released ships follow the normal offensive rules (hunt the siege fleet and its supports, retake a zone, raid income). Pressure stops blocking those rules for them.
- J2 Player-build telemetry: one `stationPressure` row per change with the attacker kinds, count and distance, so the next log shows what besieged the station.
- Not proposed: retaking a center held by 30 defenders and 11 platforms head-on.

- Still failing gates (older items): engage-then-lose pulled back 2/3, 2/4, 1/6 (battle 1), 3/5, 3/8, 5/9, 2/8 (battle 2); early strike switches 12–78 per AI; state switches 4.49 / 4.68 per AI-min for the battle 2 winners (limit 4.3; 4× battles ran high before).
- `battle_gates.py` "home mine never" for battle 1 `Player0`: the log has `siteBuild kind=mine;started=True` at 52.9 s → tool reading, not verified.
- Losing side: `DefendBase` 43–52 % of main-force time, top loss cause (60, 72, 73 ships).

## Run Order
1. Run A: Step 1 (data) + Step 2.
2. Run B: Step 3.
3. Run C: Step 4 + Step 4b.
4. Run D: Step 5 + Step 6.
5. Run E: Step 7.

## Files
- `Assets/Settings/Data/AI/FleetJobs/{Empire,Rebellion,Republic,Separatist}FleetJobs.asset`, `Assets/Settings/Data/AI/FleetTemplatesData.asset`
- `Assets/Settings/Data/Ship/Republic/HeavyDreadnoughtShipData.asset`, `Assets/Settings/Data/Ship/Separatist/MunificentShipData.asset`
- `Battle/EnemyAi/Economy/FleetPlan/{FleetJob,FleetJobExtensions,FleetJobsData,FleetTemplatesData,EnemyFleetPlanModel,EnemyFleetPlanPicker}.cs`
- `Battle/EnemyAi/Economy/{EnemyShipPicker,EnemyProductionStrategy}.cs`, `Economy/Purchases/EnemySurplusPurchase.cs`
- `Battle/EnemyAi/Group/EnemyShipTaskGroup.cs`, `Battle/EnemyAi/Sensing/{EnemyLocalFightBuilder,EnemyStationPressureTracker}.cs`
- `Tools/BattleAudit/{fleet_report,battle_gates}.py`

## TODO
- [x] User 2026-12-09: D2a Sensor Jamming, D2b `Munificent`, D6 and D7 accepted; D3 changed to the money + income rule.
- [ ] User: confirm the wait values (30 s, 90 s from level 4) after the check battle.
- [x] User 2026-12-10: "Yes, start 1–4" → Run L done.
- [x] Battle 3 `20261210_134157` read: F2.1 and F6 hold; retreats 28 → 17 but 8 still enter at ≥ 0.8; F2.2 not exercised.
- [x] G1–G4 (Run M): `7fa9e7630`, `97918672b`, `96c764d7f`, `a6f6fcc83`, `5111413da`.
- [ ] User: battle check of Run M (attack start time with the human idle, staging share, no intercept into a hostile base).
- [ ] User: approve F1.2, G5 / F3.
- [x] Spectator check after Run M: battles `165856`, `171153` (section above).
- [x] H1–H3 (Run N): `6f173ffd7`, `fb807bb8c`, `7d54f009c`, `a8c2e1629`, `0214bd84e`; check battles `175810`, `181431`, `183115`.
- [ ] User: battle check of Run N (rich AI in the end game attacks the base; an unscouted base is not rushed).
- [ ] User: G6, field cap: winners end with 4–7 ships, 21–25 held capitals and 500k+ credits.
- [x] User battle 4 read (`20261211_095512`, 1v1, AI waits in `DefendBase`).
- [x] J1, J2 (Run O): `7654f2e0f`, `ba89b5983`.
- [ ] User: new player build, then a 1v1 check: AI under a slow siege sends part of its fleet out; `stationPressure` rows show what besieges the station.
- [ ] User: G6, is a 3–4 ship super-heavy fleet at the field cap wanted?
- [x] `Imperator` CapitalCarrier grade: Quality (user: with Venator II and Secutor).
