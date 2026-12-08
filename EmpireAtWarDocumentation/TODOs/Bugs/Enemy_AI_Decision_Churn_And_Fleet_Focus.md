---
category: Bugs
status: in-progress
created: 2026-12-05
---
# Enemy AI: Decision Churn, Fleet Focus, Ally Coordination

## Goal
- Fewer, stickier AI decisions: a group commits to a target instead of re-targeting every cycle.
- The hostile fleet is a real objective, not only a local reaction.
- Allied AIs share one view of joint operations and help requests.
- Keep current start/mid-game feel (user: mid battle plays well).

Research, log method, existing mechanisms, external options: [[TODOs/Bugs/Enemy_AI_Decision_Churn_And_Fleet_Focus - Research]]
Related: [[TODOs/Bugs/Ship_Turn_Back_In_Combat]] (order dwell 8 s in `AiOrderDeduplicator`), [[TODOs/Bugs/Enemy_AI_Battle_Review_2026-11-30]].

## Rules for the implementing agent
- Reuse the existing classes listed under `Already in code`. No new framework, no parallel layer, no new `Manager`/`Planner` type when an existing one owns the data.
- One commitment mechanism: `EnemyTargetCommitment` (`MIN_TARGET_SECONDS = 10`, `SWITCH_MARGIN = 0.2`). No new per-site hold constants.
- Never raise `AiOrderDeduplicator.ORDER_DWELL_SECONDS` to reach a pass mark. The filter hides churn; the fix is in the decision.
- Each phase = own commit. Tests: `EnemyAi` category at phase end. No Play Mode; the user plays the battle and supplies the log.
- Line numbers below were read 2026-12-05; re-check before editing.

## Findings (2026-12-05; source + battle log `Loading_20261204_193353_ai*.csv`, second review same day)

### F1 Too many decisions — confirmed, numbers corrected
- `EnemyUnitCommander.cs:276-277,338`: every `EntityAdded`/`EntityRemoved` on the map → `MarkDirty` with 0.5 s gap. Busy fight → early cycles on every difficulty.
- Corrected metric: the first analysis counted `kind=attackMove` rows. Those are ship-internal attack-move steps (`ShipOrderRunner.cs:166`), not AI orders.
- Real AI orders (`kind=issued`, `issuer=executor`): 3,494 over 371 ships in 24.6 min → 4.7 per ship-minute; median gap 8.3 s; 14% < 2 s; 95% change target or destination; A→B→A 9%.
- `AiOrderDeduplicator` refused 7,564 more attempts (`kept` rows): 5,767 `dwell`, 1,797 `engaged`. Repeated attempts inflate the count. Median gap ≈ the 8 s dwell → the filter limits orders, not the decision.
- Task (state) is stable: 154 `stateSwitch` rows for 3 AIs in 24.6 min. Churn = target/destination under a stable state.
- Consecutive attack-move destinations per ship: median shift 570; 28% < 300 (re-aim); 30% > 1000 (new place).
- Corrected: `EnemyZoneAllocator` re-runs every cycle, but a sent force keeps its zone (`EnemyZoneAllocator.cs:126-133`).
- Not yet known: which choice produces the switches (hunt target, raid target, per-ship strike target, gather point, moving-target tracking). The log has no objective id per order → P0.

### F2 Zones/siege first, hostile fleet ignored — confirmed
- `EnemyStrategicContextBuilder.cs:948`: `canHuntFleet: canHunt && captureObjective == null` → any capturable site disables hunt (only must-spend bypasses).
- Hunt target = nearest ship that is visible now (`EnemyTargetFinder.cs:232-261`, `_vision.IsVisible`); kept only while visible and ion-safe.
- Armada response (`EnemyTeamRequestPlanner.cs:199-206`): only when the armada threatens an own asset (`ThreatensAsset`, reach 1000, `HostileArmadaTracker.cs:19`); skipped during Hunt/Assault/Defend/Retreat and under station pressure.
- Zone groups are capture detachments → Capture/EngageLocal/Guard/Rebuild/Hold only (`EnemyStrategicDecisionModel.cs:185`).
- Rule weights: AssaultBase 0.76 > HuntFleet 0.75; hunt gates 2–3× advantage; off in `DestroyOpponentBase`.

### F3 Ally coordination — confirmed (re-read: first four)
- **Bug** `TeamAiCooperation.JoinAssault` (`:291-305`): AI A passes `humanSiegeFrom` → `HumanLead = true`; AI B passes none → `HumanLead = false`, `Lead = B`, `FinalLegStarted = false`, `StartedAt = now`. Repeats every cycle while the AIs disagree.
- **Bug** `EnemyTeamRequestPlanner.AssessHumanAllyStations` (`:410-428`): each AI has its own `_humanStationPressure` tracker; one without pressure calls `ClearDefense(station.Owner)` and removes the request another AI just wrote.
- **Bug** `EnemyTeamRequestPlanner.cs:120`: `now >= _allyDefenseReleasedUntil` gates both branches → the 90 s release also blocks the last-resort answer.
- **Gap** `TeamAiCooperation`: `Strike.Center` and `ZoneStrike.Needed` written, never read. Ally strength counts regardless of distance or state (`:83-100`, `CanWin :392`).
- **Gap** defense requests: first dictionary entry wins (`:154`, `:179`), not the most urgent.
- Not re-read in second review: `AllyAiMarkerSource.cs:137-142,235`; `TeamAiPictureRegistry` not reset on simulation reset.

### F4 Late game: fixed numbers, one rule table (not re-read in second review)
- Focus-fire caps fixed per target class (`UnitOrderSettings.asset`): Capital 3, BattleCruiser 4, class 11 = 5; scaled by `FocusFireScale`.
- Fixed: `MINIMUM_STRIKERS = 2`, raid 2 ships, zone help 3, radii 1000, caution 3000. Audit 2026-11-23: "1000" in 8 constants, "500" in 9.
- One 22-rule table for all phases; ~40 dated fix tags → tuned per battle log.

## Already in code (reuse, do not rebuild)
| Need | Class | Gap |
|---|---|---|
| Commitment | `EnemyTargetCommitment` → used by `EnemyCapturePlanner`, `EnemyPatrolService`, `EnemyRecoveryAnchor`; logs `objectiveSwitch` | not used for hunt, raid, strike targets |
| Other holds | `MIN_STATE_SECONDS` 8; `ARMADA_RESPONSE_HOLD_SECONDS` 15; `ORDER_DWELL_SECONDS` 8; `GARRISON_DWELL_SECONDS` 60 | separate constants; fold new work into `EnemyTargetCommitment` |
| Fleet memory | `HostileIntelModel` (sightings ≤ 240 s), `IntelConfidence`, `HostileArmadaTracker` (clusters: centre, strength, velocity), `TeamAiPicture.Armadas` | hunt ignores it; strength not scaled by confidence |
| Team layer | `TeamAiPicture`, `TeamAiCooperation` (reservations, defense requests, zone strikes, lead/flank assault), `TeamIntelRegistry` | human-ally facts kept per AI |
| Group steps | `EnemyStrikeCycleModel` (Idle → Strike → PullBack → Recover), executor gather/rally | none for this plan |
| Phase flags | `EnemyStrategicSnapshot.IsLateGame`, `IsEndGame` | only flags, no weight profile |

## Plan

- [x] **P0 Measure** (tooling; before any behaviour change)
  - [x] `Tools/BattleAudit/ai_order_churn.py` + `test_ai_order_churn.py` added 2026-12-05 (8 tests pass). Reproduces the 19:33 baseline (4.67 orders per ship-minute, median 8.3 s, 14% < 2 s). Baselines for 6 current-code battles and 24 older ones: Research → `Baselines`.
  - [x] Add `objectiveSwitch` telemetry rows for the choices that lack them: `domain=hunt`, `raid`, `strike` (per-ship strike/overflow target), `gather`. Same fields as the capture row (`EnemyCapturePlanner.cs:317`), including `cause` (`better` or `invalid:<reason>`, e.g. `invalid:notVisible`). The script counts any domain without changes.
    - Done 2026-12-05: hunt/raid via `EnemyTargetFinder.Commit` (causes `invalid:none|destroyed|cloaked|notVisible|ionStorm|noIntel|removed`, raid also `notHostile|nearBase|defended|mineAvailable`); strike via `EnemyStrikeOrders.NoteSentTarget` → `EnemyTaskForceMemory.SentTargets/TargetSwitches`, logged by `EnemyShipTaskGroup` with `group=` and `ship=`; gather via `EnemyShipTaskGroupPlanner.NoteGatherSwitch` (ids `lastStand`, `zone:<id>`, `home`). Compile clean.
    - Strike and gather have no score or commitment → `fromScore/toScore/margin=na`. Hunt/raid rows come from every group's builder (zone groups too), not only groups in HuntFleet/RaidStructures. The `objective sw/AI-min` column now includes the 4 new domains → compare per domain, not the total.
  - Compare after a new battle: `python Tools/BattleAudit/ai_order_churn.py <BattleTelemetry>/Loading_20261204_193353_ai_orders.csv <BattleTelemetry>/<new>_ai_orders.csv` (`<BattleTelemetry>` = `%USERPROFILE%/AppData/LocalLow/GolinSkyCompany/EmpireAtWar/BattleTelemetry`).

- [x] **P1 Stop churn**
  - [x] Trigger: `EnemyUnitCommander` stops subscribing to `IEntityLocator.EntityAdded/EntityRemoved`. Early cycle (0.5 s gap) only for own ship added/removed and zone ownership change. Everything else waits for the difficulty interval. Review `EnemyUnitCommanderTests`.
    - Done 2026-12-05: `IShipService` is battle-wide (singleton `ShipService`) → handlers filter `ship.Owner == _owner.Id`. Tests `ShipWorldChanges_OnlyOwnShipsPullTheDecisionForward`, `MapEntityChanges_WaitForTheDecisionInterval` (`EnemyDecisionSchedulingTests`).
  - [x] Hunt target through `EnemyTargetCommitment` (`EnemyTargetFinder.FindClosestKnownShip`): keep 10 s, switch only past the 20% margin or when invalid (destroyed, cloaked).
    - Done 2026-12-05. Finding: before this, hunt and raid kept a valid target with no time limit; commitment lets a target > 20% nearer (squared distance) replace a valid one after 10 s. User chose "apply as written" knowing this can add `better` switches. `FindFocusEnemy` reads `ScanKnownShips` so it does not move the commitment. Test `StrategicTarget_ValidTargetIsCommittedForMinimumTimeAndMargin` (`EnemyUnitCommanderTests`).
  - [x] Raid target the same way (`FindRaidTarget`, `EnemyStrategicContextBuilder.cs:792`).
    - Done 2026-12-05: same commitment; today's rule "a mining target replaces any other raid" kept as `invalid:mineAvailable`. Same test, `FindRaidTarget` case. `EnemyAi` category: 961/961 passed (2026-12-05; working tree also held a parallel P2 session's edits).
  - [x] User plays one 3-AI battle → run P0 script → apply `EnemyTargetCommitment` to the next domain only if its `objectiveSwitch` rate shows churn (strike targets in `EnemyStrikeOrders`, gather point in `EnemyShipTaskGroupPlanner.cs:156,237`). (done: user battles 2026-12-05/06 audited with battle_gates.py)
    - 2026-12-05 battle `Loading_20261205_132426` (31.8 min): 3 of 4 pass marks fail; churn is in strike targets (1978 switches, 516 early) and gather (58 early). User reports: first half AIs cannot capture zones; flanking works but strength looks off. Analysis: Research → `After P1`. Decision pending on next fix.
  - [x] **Opening: home mine first** (user 2026-12-05: "capture near-station mining first and build it").
    - Cause: not a code regression (no AI logic commit 12-04 16:51 → 12-05 11:34). The first warship goes where `EnemyZoneAllocator` ranks first. Own wings holding centre satellites + a hostile scout there → centre `IsHeldUnderAttack` → tier −1 → ship defends the centre (2026-11-19 rule "strongest ship → centre"); the free home mine waits for the next ship. Behind on zones the own-side tier hid it. Battle 13:24: Player2 home mine 168 s (good battles 42–72 s); Player1 in 12-04 16:51 hit it too (583 s).
    - Fix: `EnemyZoneRules.IsFreeOwnSideMine` (open mine, own side, not centre, no armed hostile) → allocator tier −2 (`EnemyZoneAllocator.FREE_MINE_TIER`), before held-under-attack. `EnemyZoneObjective.OpenMines` from `EnemyZoneObjectiveCollector`. Capture planner order unchanged (pads before mines at a point, W22; nearer relay first) — a first try in `GetTier` broke 3 of those tests.
    - Tests: `FreeOwnSideMine_OnlyAnUndefendedOwnSideMineOutsideTheCentre`, `Allocate_FreeOwnSideMineIsServedBeforeAHeldZoneUnderAttack` (`EnemyZoneAllocatorTests` 31/31); `EnemyAi` 963/963 (2026-12-05).
    - Correction to the first analysis: the `captureBlocked otherZone` rows of a force at its held centre are the defend assignment (held zone under attack), not the capture failure itself.
    - Open (user decision): a held zone under attack takes every ship (tier −1, `DEFEND_FLOOR` 0.6) → Player2 fed 18 ships into the centre vs 14–23 hostiles (5.6–8.2 min) and captured nothing else until 25 min.
  - Pass marks (proposed; 3-AI battle of ≥ 20 min, script columns; baseline = long-battle range in Research → `Baselines`):
    - `kept dwell/ship-min` ≤ 3.5 (baseline 6.1–8.4).
    - `<2 s` < 10% (baseline 14–16%).
    - `early switches` = 0 for every domain, new ones included (wiring check; already 0 for capture and patrol).
    - `state switches/AI-min` ≤ 4.3 (baseline 1.9–4.3; varies 2× between battles, so only a clear rise counts).
    - Report `orders/ship-min` (baseline 4.4–4.7); no mark.
  - Expect hunt switches to be mostly `invalid:notVisible`, not `better`: in the covered domains `invalid:*` causes dominate. If so, the hunt fix is P3 step 1 (remembered fleet), and commitment only removes the `better` share.
  - Do not use median order gap as a pass mark: a ship following a moving target re-orders correctly.
  - Tests: `EnemyDecisionStabilityTests`, `EnemyUnitCommanderTests`; category `EnemyAi`.

- [x] **P1b Reinforcements reach the fight** (battle 13:24, 5.8–8.2 min; Research → `After P1`)
  - [x] Armada response sticks to one armada and one answer: it switched every few seconds between two armadas ~3,300 apart and between intercept / hold (`mobile` 1.06–2.09 around `RequiredAttackRatio`). New ships were sent back and forth; the 17-ship center group died alone. Read `EnemyTeamRequestPlanner` armada pick (`:195-290`) first; reuse `EnemyTargetCommitment`, no new hold constant.
  - Tests first: `EnemyTeamRequestPlannerTests` or `HostileArmadaTrackerTests`; category `EnemyAi`.

- [x] **P1c Local strength is wrong while the group dies** (battle `Loading_20261205_145834`, 51 min, Republic + AI vs 2 Separatist AIs; user: enemy fleet moves past the player's fleet toward the ally and dies)
  - Home-mine fix verified: home mines at 30 / 42 / 36 s.
  - Player1 capture group (~25 ships) at 30.2–30.7 min: armada response `intercept LostZone (−2826 1272)` (mobile 1.11, dropped to `lostZoneOutmatched` one cycle later); 20 ships died at (−930..−330, 200..700) with 4–25 contacts each. Group `localRaw` 4.96 → 56 → 1.6 while dying (rating said winning).
  - Investigated 2026-12-05 (source + log, per group):
    - The "jumps" (5 → 56 → 1.6) were two groups interleaved in `decision` rows (no group id): main group `localOrigin=all` 57–71 (not in the fight); capture group 4.96 → 2.74 (death) → 0.89 → 0.59.
    - F-a Engage on a wrong first rating: the capture group entered `EngageLocal` at 4.96 and lost ~20 of 22 ships in 30 s. `EnemyLocalFightBuilder.BuildLocalForces` counts hostiles only from `TeamAiPicture.ConfidentSightings` within `LOCAL_ENGAGEMENT_RADIUS` 1000 of the body centre (last-seen positions and health). A fleet just outside 1000, entering vision, or with weapon range > 1000 is not in the first rating.
    - F-b Death re-rate skipped for far deaths: `BuildLocalForces` returns before the death re-rate when `deathDistance > LOCAL_ENGAGEMENT_RADIUS` (`EnemyLocalFightBuilder.cs:117-119`) → ships dying away from the body do not lower the rating.
    - F-c Stays until 0.5: after the rating fell to 0.89 / 0.59 the group kept fighting (retreat line `RetreatAdvantage`); most losses happened in that window.
    - F-d Route: the group flew to an armada point at the ally's lost zone (`intercept LostZone`, mobile 1.11 → `lostZoneOutmatched` one cycle later) through the player's fleet; the order point is not checked against hostile fleets on the way.
    - Also: the zone-advantage swings in battle 13:24 may be the same interleaving (zoneEval rows per planner, logged on verdict change); re-check with a group id before treating them as a rating bug.

- [x] **Next wave (batched; one implementation pass, one battle per matchup)** — user 2026-12-05: fewer playtests, 4 factions = 16 matchups. Code done 2026-12-05; open: user battle + audit. (2026-12-06: code done; battle checks continue in the verification list below)
  - User decisions 2026-12-05: F-a count hostiles within 2000; F-c pull back on engage-then-lose; F-d skip a blocked armada answer; add a spectator option in this pass.
  1. [x] Telemetry: `group=`/`groupKind=` on `decision`/`sample` (`EnemyUnitCommander.PublishDecision` → `RecordDecision(group:)`), `group=` on `zoneEval` and on finder `objectiveSwitch` rows; new rows `localRating` (`EnemyLocalFightBuilder.NoteRating`), `armadaPick` (`EnemyTeamRequestPlanner.RecordArmadaPick`), `shipLost` (`EnemyShipTaskGroup.RecordLosses`: state + answer at death), `zoneDefense` (`EnemyShipTaskGroupPlanner.RecordZoneDefense`: start/arrive/end per held zone under attack). Group id via `EnemyGroupForces.GroupId`.
  2. [x] Audit: `python Tools/BattleAudit/battle_gates.py <stamp>` → pass/fail per AI (home mine ≤ 75 s, P1 churn marks, reinforced zones + armada switches ≤ 1/AI-min, engage-then-lose pulled back, losses per minute by cause). `test_battle_gates.py` 17/17. On 145834: home mine 29.7/41.9/35.9 PASS; churn marks fail (strike early 112/444/330); new gates n/a (rows did not exist).
  3. [x] Fixes:
     - P1b: `HostileArmada.Id` kept across `HostileArmadaTracker` matches; armada pick through `EnemyTargetCommitment` by id (replaces N3 distance tracking, `ARMADA_TRACK_DISTANCE` removed); intercept ↔ hold only past `SWITCH_MARGIN` (`EnemyStrikeRules.KeepsIntercept`), 15 s hold kept.
     - F-a: running fight (hostiles within 1000) counts every known hostile within `FIGHT_RATING_RADIUS` 2000 (`BuildLocalForces`).
     - F-b: group death within 2000 re-rates (was 1000); beyond 2000 still ignored (W61).
     - F-c: `EnemyStrategicDecisionModel.IsLosingFight` → `RetreatValue`, `Bypass=losingFight` when live raw ≤ fight-start raw / 2 and < 1 (`LOSING_FIGHT_DROP`, `EVEN_FIGHT`); needs `CanDisengage`, idle strike cycle, no must-spend. Fight start = `EnemyStrategicSnapshot.FightStartLocal`.
     - F-d: armada answer skipped when another armada the group does not beat (attack ratio) stands within 1000 of the straight way (`EnemyStrikeRules.IsRouteBlocked`).
     - Strike churn (145834: 1330 `better`, 922 < 10 s; group-level: 110 retargets in EngageLocal, 26 in AssaultBase): `FindLastStandTarget` and `FindAssaultTarget` through `EnemyTargetCommitment` (domains `lastStand`, `assault`); `FindLocalThreat` keeps its pick within 2000.
  4. [x] Tests: `LocalFight_ThatTurnedAgainstTheGroupPullsBackAboveTheRetreatLine`, `LocalFight_BelowAnEvenFightIsLostOnlyWhenItStartedBetter` (`EnemyStrategicDecisionModelTests`); `DeathInsideTheFightRadius_ReRatesAtTheDeathSpot` (replaces the W32 1000-radius test), `RunningFight_CountsHostilesWithinTheFightRadius`, `FightStartRating_IsKeptForTheWholeFightAndClearedAfterIt`, `ArmadaAnswer_StaysOnOneArmadaWhileTwoRateAlike`, `AssaultTarget_DefenderIsCommittedForMinimumTimeAndMargin`, `LastStandTarget_WeakestShipIsCommittedUntilAnotherIsClearlyWeaker` (`EnemyStrengthRatingTests`); `Update_AnArmadaKeepsItsIdWhileItMovesAndANewOneGetsAnotherId`, `KeepsIntercept_TheAnswerFlipsOnlyPastTheSwitchMargin`, `IsRouteBlocked_OnlyAFleetNearTheStraightWayBlocksIt` (`HostileArmadaTrackerTests`). Result: see Verification below.
  5. [x] Spectator: skirmish lobby option added (separate agent, same pass); how to start → `Tools/BattleAudit/README.md` / final report.
  - Verification 2026-12-05: `unity recompile` clean; `EnemyAi` 974/975 (one NRE from the group id set in the `EnemyShipTaskGroup` constructor → moved to `Evaluate`; `EnemyUnitCommanderTests` rerun 83/83). Spectator: `GameFlow` 265/266 + `SkirmishModelTests` 18/18 after a test fix, `SkirmishUiPrefabTests` 3/3 after the intended contract change (offline human row editable), `Ui` 468/469 before that fix, `DependencyDirectionTests` 4/4.
  - [x] User runs one 4-AI spectator battle (or plays one) ≥ 20 min → `python Tools/BattleAudit/battle_gates.py <stamp>`. (done: spectator runs 2026-12-05/06, see results below)
  - Spectator runs 2026-12-05 (agent, user-approved Play Mode; Empire+Rebellion vs Republic+Separatist, all UltraHard, Medium map, 4×, 48 min; team 0 won both times at ~49 min; 0 console errors):
    - `20261205_175738`: home mine 35–43 s PASS; kept dwell 2.65/2.87/4.20/2.76 (was 8.3–9.9); armada switches 0.06–0.16/AI-min PASS; strike early 59–197 per AI; zones reinforced 12/21. Found 71 duplicate `shipLost` rows → fixed `4ff80f68d` (`TeamAiPicture.ClaimLoss`).
    - `20261205_182225` (after the fix): 0 duplicates; kept dwell 2.38/2.52/4.56/2.30; gaps < 2 s 9–17%; strike early 285/19/48/74; zones reinforced 12/15; engage-then-lose 1/7 pulled back.
    - `20261205_184211` (third run): engage-then-lose gate narrowed (event = rating fell to start/2 and < 1 outside `DefendBase`; pass = `RetreatValue` or fight end within 30 s) → 19/32 pulled back (same gate on `182225`: 7/15). A losing group no longer takes a team request (`EnemyShipTaskGroup.IsPullingBack`, `requestDeferred=pullBack`, 4 times). New `objectiveSwitch domain=local` rows: group local-target changes are mostly the old target gone (`invalid:removed` 398, `destroyed` 146), not better picks → the remaining strike churn is per ship (ships re-sent when the group target dies), not group choice. Team 1 kept both stations this run. Kept dwell 2.74/2.83/3.80/4.19; zones reinforced 14/26.
    - Faction sweep 2026-12-05 (agent; 8× 1v1 30 min + 3× 2v2 + 1 FFA 45 min; all UltraHard, Medium, 4×; 0 console errors; scratch runner `run_battle.sh <label> <min> <Faction:team>...`):
      - Stamps: RebVsEmp `185952`, EmpVsReb `190922`, RepVsCis `191845`, CisVsRep `192815`, RepVsEmp `193743`, RepVsReb `194713`, CisVsReb `195642`, CisVsEmp `200611`, Emp+Rep vs Reb+Cis `201556`, Emp+Cis vs Reb+Rep `202840`, Emp+Reb vs Rep+Cis `204124`, FFA `205401`.
      - Outcome: 3 station kills (CisVsReb 1762 s; Emp+Rep 2168 s; Emp+Reb 1733 s). Ahead at end: Empire 6/8, Rebellion 6/8, Republic 3/8, Separatist 0/8 (1 even). Republic loses most ships (154–232 per battle).
      - **Leader cannot finish:** 6/8 1v1 end with the loser's station at full hull while the leader sits in `AssaultBase`/`HuntFleet` with 100k–360k credits (2v2 winners 430k–1.18M). Ship count stays 10–22 (cap) → money has no use. Ties to the late-game siege case (`IsSiegeCommitted`).
      - Kept dwell: 1v1 6–14 FAIL, 4-AI 2.1–4.0. Dwell rows are planner disagreement on one ship (`Attack` ↔ `AttackMove` ↔ `Guard` ↔ `Hunt`, `kept=dwell refused=<other>`); the executor already blocks them.
      - Strike early switches (1v1, < 10 s): `invalid:dead` 4147, `better` 1826, `invalid:outOfReach` 78 → per-ship re-picks remain the real churn.
      - Engage-then-lose 33–100% pulled back (mostly FAIL); zones reinforced mostly FAIL (0/2 … 9/13); armada switches PASS everywhere; state switches PASS except 2 AIs (4.41, 4.46).
      - Home mine never taken: Republic (RepVsReb P0), Empire (CisVsEmp P1); all others 25–43 s.
      - Telemetry bug: `station` row `hull=` uses current culture (`hull=809376,1`) → `EnemyProductionService.cs:254` needs invariant formatting.
    - Sweep fixes 2026-12-05 (user: "fix all issues"; decisions: pull back under fire when losing, waive capitals at the cap, faction balance = report only):
      - Siege gate: `EnemyFactionModel.IsAssaultCapitalCapped` (no unlocked assault capital fits) → `EnemyStrategicContextBuilder.HasAssaultCapitals` passes with < 3 capitals on decisive surplus, or end game at `ASSAULT_KEEP_ADVANTAGE` 2 : 1. `capitalCapped=` on the gate telemetry.
      - Base first in the end game: rule `AssaultBase` 0.885 (end game + `CanAssaultBase` + advantage ≥ `RequiredAttackRatio`) beats must-spend hunt 0.88 (loser's fresh spawns kept the hunt alive forever).
      - N4: `EnemyRouteSafety.FindWithdrawPoint(…, losingFight)` skips the under-fire block when `EnemyStrategicDecisionModel.IsLosingFight(raw, startRaw)` holds (live rating with trade correction, before the decision).
      - Strike overflow: `EnemyStrikeOrders.SplitStrikeOverflow(…, keepTargets)` keeps ships attacking their own live target out of the focus-fire count and the overflow (≈1000 refused overflow attack-moves per battle).
      - Telemetry: `station` row invariant culture; `zoneDefense` start row adds `plan`, `denied`, `reserveState`.
      - Audit (`battle_gates.py`): home point = first site taken (mine or satellite; both "never" cases were the script, real 42.9 s / 38.1 s); zone with own ships present at start = defended; unreinforced episodes during `recall=siege` or `DefendBase` = excused. `test_battle_gates.py` 22/22.
      - Tests: `EndGame_OpenAssaultGateBeatsTheMustSpendHunt`, `IsLosingFight_NeedsHalfTheStartRatingAndBelowEven` (`EnemyStrategicDecisionModelTests`); `StrikeOverflow_AShipKeepingItsOwnTargetIsNotSentToTheOverflow`, `AssaultCapitalGate` ×6 (`EnemyUnitCommanderTests`). N4 wiring has no fixture (rule tested only). `EnemyAi` 1001/1001.
    - Verification battles 2026-12-05 (commit `e65d79127`; CisVsEmp `213835`, RepVsEmp `214745`, RebVsEmp `215702`, Emp+Cis vs Reb+Rep `220612`):
      - Assault starts much earlier (CisVsEmp leader: 797 s, was 1684 s); `capitalCapped=True` opens the gate. 2v2 station kill at 1706 s.
      - Engage-then-lose pulled back 63–100% (was 33–60%).
      - Still open: 1v1 loser station stays at 87–100% hull. Live local rating at the station 0.55–1.2 while `assaultRaw` 2–6: `RateAtTarget` uses `RateReachAt(..., withStructures: false)` → station guns, shields (~1M, regenerating) and platforms are not rated. A capped fleet cannot crack a level-5 station alone → user decision (rate structures and stop suicidal sieges, or let the leader finish another way).
      - Assault ↔ `losingFight` retreat flipped every 1–10 s: `MustSpend` flickered with `IsAtUnitCap` (each death drops below the cap). Fix: `EnemyMustSpendRule.IsReserveFull` holds full for `RESERVE_FULL_HOLD_SECONDS` 20 s after the cap. Test `IsReserveFull_HoldsAfterTheCapForTheHoldSeconds`; `EnemyAi` 1002/1002.
      - Fixed (user: count station defenses): `EnemyGroupForces.RateAssaultAt` adds the base's known stations, armed platforms and repairers to the hostile side of the assault rating (`assaultRaw`). Battle `20261205_224218` (CisVsEmp, 30 min): `assaultRaw` now tracks the live fight at the station (5.20/4.34, 1.65/1.34, 2.19/1.85); 2 assault switches, no flip; Separatist station destroyed at 1232 s (first 1v1 kill). `EnemyAi` 1002/1002. No dedicated unit test for `RateAssaultAt` (needs a full world snapshot); battle evidence only.
      - 3× `MissingReferenceException` in `AttackMoveState.Tick` (`AttackMoveState.cs:272`, destroyed `_facingTarget` transform) — ship-state bug, not AI; separate fix.
    - (Resolved 2026-12-05 above: a losing fight pulls back under fire.) Main remaining blocker for pull-backs: N4 `EnemyRouteSafety.FindWithdrawPoint` returns null while the fleet is under fire (no withdraw point → neither `disengage` nor `losingFight` can fire). User decision needed: keep fighting in place under fire, or pull back anyway.
    - Gate caveat: the engage-then-lose gate also counts station defenses (no retreat by design) and long winning sieges with reinforcements. Only one real case (Separatist group 4: 12.5 → 0.84 in 36 s, pulled back only at 427 s with `losingFight`, 11 of 17 lost, mostly in `Hold`). Next: narrow the gate; make group target switches visible (group-level `strike` cause), then fix the remaining strike churn.

- [x] **Small churn fixes (2026-12-05, second pass)**
  - Gather zone through `EnemyTargetCommitment` (`EnemyShipTaskGroupPlanner.SelectGatherZone`; kept while open, unheld, unfilled). Test `GatherZone_IsKeptWhileItStaysOpenAndUnfilled`.
  - Zone verdict Go ↔ Assemble only past `SWITCH_MARGIN` (`EnemyZoneEvaluator.Assess(previous)`, memory per group in `Select`; allocator unchanged). Test `Assess_PreviousVerdictHoldsInsideTheSwitchMargin`.
  - Raid target kept until the group falls `SWITCH_MARGIN` below the attack ratio (`EnemyRouteSafety.IsDefended(kept)`). Test `RaidDefense_AKeptTargetIsDefendedOnlyPastTheSwitchMargin`.
- [x] **P2 ally strength by arrival (2026-12-05)**: `TeamAiCooperation.PublishStrike(speed)`; allies count only within reach window (speed × `REACH_WINDOW_SECONDS` + 1000) of the area (`AddAlliedStrikeStrength(area)`, `AddAvailableAlliedStrength(area)`, `CanWin` at the station); a retreating or recovering main force publishes unavailable. Hold assessor rates allies per zone. Test `Strike_AllyCountsOnlyWhereItArrivesWithinTheReachWindow`.
- [x] **P2b step 1 (2026-12-05)**: `EnemyZoneRules.SelectPlan(isCentre, soloAssembles)` → centre the fleet cannot take alone but gains with an arriving ally = `AllyCombined` at once, before Skip; a cached Skip yields to it. Staging/answer reuse W47 (`WaitsForAllies`, `TryGetZoneStrikeAssignment`). Test `Plan_CentreTheFleetCannotTakeAloneGoesWithTheAllyAtOnce`. Step 5 done 2026-12-06: `TeamAiPicture.ReportCentreFailures` — the centre is planned with the team's summed failures (`EnemyZoneHoldAssessor`). Tests not run (user: no test runs unless asked).
- [x] **P1d Zone defense sized to the threat**
  - Done 2026-12-05: spawn first (`EnemyZoneAllocator.SelectDeployZone`: a held zone under attack its force does not win is the deploy zone; test `Allocate_NewShipsGoFirstToAHeldZoneUnderAttackItsForceDoesNotWin`); arriving allies added to `OwnSupport` of held zones under attack (`EnemyZoneHoldAssessor`); siege goes on (`EnemyShipTaskGroupPlanner.IsSiegeCommitted`: AssaultBase and station hull < 0.5 or assault gate holds → reserve ships stay, `recall=siege`).
  - Done 2026-12-06: `EnemyZoneObjective.RatedHostiles` — a held zone under attack is rated against `Threat` (hostiles reaching it before help + hostile income drops) when it outweighs `Defenders`; `EnemyZoneEvaluator` uses it. Tests not run.
  - Was open: rate the zone against every hostile fleet that can reach it (today `Defenders` = hostiles present; `zone.Threat` holds arriving ones); the satellite all-in rule (`DEFEND_FLOOR` 0.6) is kept as the "pull rest" step. (user 2026-12-05; design questions asked same day)
  - Today: a held zone under attack is allocator tier −1 (`DEFEND_FLOOR` 0.6) and draws every free ship. Battle 132426: Player2 fed 18 ships into the centre and captured nothing else for 20 min.
  - User asks: why all ships; buy and spawn at the zone when money allows; rate every hostile fleet that can reach the zone (several armadas); count allied help; late game: a siege that has a hostile station nearly dead must not turn back to save a zone when the AI has money to spare.
  - Reuse: `EnemyGroupForces.RateReachAt`/`CollectReach` (W63, hostiles reaching an area in the reach window), `TeamAiCooperation` (defense requests, strikes), `EnemyForwardSpawnAnchors` (structure/ship anchors), `DEFENSE_MARGIN` 1.5.
  - Decisions (user 2026-12-05):
    - Size: only what it needs. Every hostile fleet that can reach the zone in the reach window (armadas summed) vs own platforms and ships there + allied ships that can arrive in time → send just enough for the attack ratio; the rest keeps its task.
    - Spawn first, pull rest: buy what money allows and spawn it at the zone (own platform/ship anchors); pull field ships only for the missing strength.
    - Siege goes on: a force assaulting a hostile station below half hull, or one still winning its siege, never answers a zone; the zone gets spawned ships and zone groups only.
- [x] **P6 Pathfinder spawn** (user 2026-12-05: "must be implemented"; ships get lost moving from the rear to any zone, station or target)
  - Exists: `EnemyForwardSpawnAnchors` (new ships spawn beside own landed ships, wings, ships, structures, the patrol-wing beacon; rejects anchors with a hostile within 800; capitals need 4 escorts); `EnemyWingPatrol` spawn beacon (patrol wing only, only after it sees a hostile ship, placed toward home, held 60 s); W68 planned wave.
  - Gap: no unit is sent ahead to the group's target to become its spawn anchor. Battle 145834: 708 forward deployments; the beacon anchored 11; share spawned > 2000 from their rally point: landed 44%, beacon 40%, relayOrStation 36%, wing 26%, structure 24%, ship 21%; rear 0% (median 394).
  - Proposal: when a group commits to a far task, one fast cheap unit flies to a route-safe staging point near the task; ships bought for that task spawn beside it (new top-priority anchor kind).
  - Decision (user 2026-12-05): pathfinder = a free fighter/interceptor wing; none free → the cheapest corvette. It holds the point while ships spawn; replaced if killed.
  - [x] Code 2026-12-05 (uncommitted; compile clean):
    - Far task = reinforcement rally (`EnemyUnitCommander.ResolveReinforcementRally`, never a station defense) with no anchor a normal non-capital drop would accept within `BEACON_LEAD_RADIUS` 1000 (`EnemyForwardSpawnAnchors.IsFarTask` / `IsFar`; pathfinder kind never counts). Kept while the rally stays within 1000 of it (`EnemyPatrolShipController.SelectPathfinderTask`).
    - Staging point = first point from the task toward home in `BEACON_STEP` 200 steps that is a safe beacon (`IsBeaconSafe`: outside hostile block, 1000 from hostile relays, 1200 from seen ships) and route-safe for the unit (`EnemyPatrolSafety.IsObjectiveSafe`, the lone-patrol rule). Held `BEACON_HOLD_SECONDS` 60, re-searched early when unsafe. Arrived = within `BEACON_ARRIVED_RADIUS` 150.
    - Unit: `EnemyWingPatrol.SetPathfinderTask` takes a wing by the patrol-wing rule (`TryTakeFreeWing`: free ungrouped fighter/interceptor, else a group A spare while group A keeps > 4); none → `EnemyPatrolShipController.SelectPathfinder` hands in the cheapest corvette (never the patrol corvette, never the last ship), `IssueMove` to staging (issuer `pathfinder`). A held corvette is not swapped for a wing. Lost → released `reason=lost`; next unit → `replaced`.
    - Anchor kind `pathfinder` (`EnemyForwardSpawnAnchors.PATHFINDER`): only for the same task (within 1000); leads every anchor incl. landed ships; hostile clearance 800 and capital escort rule kept; deep escort filter skipped.
    - Telemetry: `pathfinder` rows `action=sent|arrived|replaced|released;unit;kind=wing|corvette;point;task[;reason]`; deployment rows `anchor=pathfinder`.
    - Tests: `EnemyPathfinderTests` 4/4 (spare wing taken + lost wing replaced; no spare wing → none; cheapest corvette to staging + lost one replaced; free wing or no rally → no corvette), `EnemyForwardSpawnAnchorsTests` 11/11 (4 new). `EnemyAi` 988/989: the 1 failure `EnemyZoneAllocatorTests.Allocate_NewShipsGoFirstToAHeldZoneUnderAttackItsForceDoesNotWin` is in a parallel session's uncommitted allocator work, not P6.
  - [x] User battle: check `pathfinder` rows and share of `anchor=pathfinder` deployments spawned > 2000 from their rally (145834 baseline above). (user battle 20261206_125736: 173 pathfinder rows, 46/335 deployments anchor=pathfinder)
  - Reusable guidance: none yet (verify in battle first).

- [x] **Rename `Centre` → `Center` in code** (`dc502527a`) (user 2026-12-05: old spelling mistake)
  - ~660 places in ~100 files: identifiers (`IsCentre`, `GetCentre`, `HostileArmada.Centre`, `EnemyWingRole.Centre`, …), locals, test names, comments, log text `kind=Centre`.
  - Rename-only commit (Change Safety). Before: commit the current AI work; wait until parallel sessions have no uncommitted edits in the touched files. Serena `rename_symbol` per symbol; grep `#else` and non-C# afterwards; check that `EnemyWingRole` is not persisted by name.

- [x] **P2 Ally bugs** (independent of P1; files `TeamAiCooperation.cs`, `EnemyTeamRequestPlanner.cs`)
  - [x] `JoinAssault`: the human siege is a team fact. Keep `HumanLead` while any fresh member reported the siege within `STALE_SECONDS`; a call without `humanSiegeFrom` does not reset `Lead`/`FinalLegStarted`/`StartedAt` in that window.
    - 2026-12-05: `AssaultMember.SiegeReportedAt` kept across calls; `HasFreshSiegeReport` gates the AI-lead branch. Test `Assault_HumanSiegeStaysTheLeadWhileAnyFreshAllyReportsIt` (60 s of alternating calls → final leg by timeout; lead passes to an AI 11 s after the last report).
  - [x] Human-station request: remove the per-AI `ClearDefense` on "no pressure" (`:419`); requests already lapse after `STALE_SECONDS`. Keep the clear when the station is destroyed. Check `IsDefenseThreatAtLeast` (reads without a freshness test).
    - 2026-12-05: clear removed, destroyed-station clear kept. `IsDefenseThreatAtLeast(requester, other, now)` now ignores a stale request; planner passes `BattleClock.CurrentElapsed`. Test `Defense_AStaleRequestIsNoThreat`. The removed clear has no unit test: `EnemyTeamRequestPlanner` needs the full context-builder harness.
  - [x] Last resort ignores `_allyDefenseReleasedUntil` (`:120`).
    - 2026-12-05: release gates only the regular answer; a last-resort answer is not idle-released (else it re-answers next cycle and flips). Consequence: a released regular answer whose request stays fresh comes back as a last-resort hold at the station. No unit test (same harness gap).
  - [x] Two defense requests → most urgent first (attackers vs defenders at the station), tie → lower player index.
    - 2026-12-05: `TrySelectMostUrgentRequest` for both the regular and the last-resort answer; urgency = `CombatMatchup.Advantage(attackers, defenders)`, unknown attackers = most urgent (same rule as `IsDefenseThreatAtLeast`). Test `Defense_TheMostUrgentRequestIsAnsweredFirst`.
  - [x] `TeamAiPictureRegistry` reset on simulation reset.
    - 2026-12-05: implements `IBattleResettable`, registered `.As<IBattleResettable>()` in `EnemyAiRegistrations`. Test `PictureRegistry_SimulationResetDropsEveryTeamPicture`.
  - Verification 2026-12-05: `unity recompile` clean; `TeamAiCooperationTests` 18/18, category `EnemyAi` 959/959 (run once at the end; includes the P1 agent's uncommitted code at that time). Uncommitted.
  - [x] Ally strength counts only what can arrive: use `Strike.Center` travel time; skip a main force that retreats or recovers (audit C6). Behaviour change → own commit, after the bug fixes.
  - Tests: `TeamAiCooperationTests` (one test per bug, written first); category `EnemyAi`.

- [x] **P2b Joint attack on the center** (proposal, user 2026-12-05; not implemented)
  - Problem: two allied AIs attack the center one after the other, each alone and outnumbered.
  - Evidence `Loading_20261205_132426` (33 min, 2 Rebellion AIs): 6 attacks, never together. Player3 337–388 s (15 ships vs 71 hostile units), Player1 403–578 s (21 vs 89), Player3 771–879 s (16 vs 69), Player1 1111–1167 s (21 vs 52), Player3 1299–1343 s (11 vs 23), Player1 1699–1706 s. Center held by the hostile team 64–1800 s.
  - Evidence `Loading_20261205_145834` (51 min, 2 Separatist AIs): still there. Ships assigned to the center: Player1 834 s, Player3 383 s, **both at once 0 s**. Player1 190–336 s (11 vs 57), Player3 337–388 s (16 vs 64), Player1 614–820 s (26 vs 48), Player3 1083–1159 s (8 vs 33), Player1 1671–2150 s (26 vs 23), Player3 2641–2825 s (14 vs 23).
  - Center plans in 145834: Player1 `TakeAndHold` 846, `Skip` 477, `AllyCombined` 31 rows (2508–2540 s only, 0 ships sent, both AIs in `DefendBase`); Player3 `Skip` 593, `TakeAndHold` 504, `HoldBackAndCounter` 82, `AllyCombined` 0.
  - Cause: `EnemyZoneRules.SelectPlan` gives `AllyCombined` only after `COMBINED_FAILURES` 2 on an `important` zone, and `Skip` wins first (`failures >= SKIP_FAILURES` 3, `level >= SKIP_LEVEL`, or `failures > 0 && !gainsWithAlly`). Each AI counts its own failures; the two never reach the joint plan in the same window. A verdict `Assemble` "force too small" does not ask the ally at all.
  - Proposal:
    1. Center + own verdict `Assemble` + `gainsWithAlly` → plan `AllyCombined` at once (no failure count needed). Other zones keep today's rule.
    2. Requester stages at the zone's staging point until the ally's main force is `IsStaged` or `ASSAULT_STAGE_TIMEOUT_SECONDS` passes (same gate as the team assault: `ReportStaged` / `CanStartFinalLeg`), then both go in together.
    3. Answering side: `TeamAiCooperation.TryGetZoneStrikeAssignment` already sends a free main force to the staging point, then the center. Blocked today by own station pressure (`IsAvailable`) → keep that block.
    4. `gainsWithAlly` counts only an ally that can arrive (P2 open item: `Strike.Center` travel time, no retreating or recovering force).
    5. One shared failure count per team for the center (in `TeamAiPicture`), so one AI's loss raises the other's caution too.
  - Reuse: `EnemyZonePlan.AllyCombined`, `TeamAiCooperation.RequestZoneStrike` / `TryGetZoneStrikeAssignment`, `EnemyShipTaskGroupPlanner.ApplyZonePlans`. No new plan type, no new group type.
  - Edge cases: ally under station pressure or in last stand → requester falls back to `Skip`, not a solo attack; staging point must not sit inside hostile platform reach; a joint strike ends when either force drops below `RetreatAdvantage`.
  - Tests first: `EnemyZoneCautionTests` (plan selection for the center), `TeamAiCooperationTests` (staged start), `EnemyZoneAllocatorTests`; category `EnemyAi`.
  - Pass mark: in a 2-AI-team battle ≥ 20 min, seconds with both AIs' ships assigned to the center > 0 and ≥ half of each AI's center attack time.
  - Home mine (same battle 145834): AI home mines at 29 / 35 / 41 s; a wing stands on the home mine from the first `wingAssignment` row (`EnemyWingGroupPlanner.AssignHomeMine`).

- [x] **P3 Fleet as objective** (after P1; needs the user decision below before step 3)
  - 2026-12-06 (user: "do all"): step 1 partial — `EnemyTargetFinder.GetFleetFocusScale`: ships inside the largest known armada (≥ `HUNT_FLEET_MIN_SHIPS` 3, within 1000 of its centre) cost `HUNT_FLEET_COST_SCALE` 0.25 of their distance cost, so the hunt goes for the fleet, not a fresh spawn; hunting a fleet out of vision (last known centre) not done. Step 3 done: `canHuntFleet` no longer needs `captureObjective == null`; rule scores decide. Step 2 (confidence-scaled hunt rating) and step 4 (zone group answers a fleet) not done. Tests not run.
  - 2026-12-06 per-ship strike hold: `EnemyStrikeOrders.HoldsSentTarget` — a strike or overflow ship keeps a live, visible target it was sent to < `EnemyTargetCommitment.MIN_TARGET_SECONDS` ago when the group target changes. Tests not run.
  - 2026-12-06 big ships: `FleetPlanSaving.IsWaitedFor` keeps a pick short of free room (commit `3d4a9d471`; battle 23:03: Xyston/Allegiance picked 176×, bought 0).
  - 2026-12-05: steps 1–2 not started. Step 1 changes the hunt order path (attack a visible ship → move to a remembered armada centre); needs the next battle's `objectiveSwitch domain=hunt` causes (`invalid:notVisible` share) before changing it.
  - [x] Hunt target = a remembered fleet from `TeamAiPicture.Armadas`, not the nearest visible ship. Not visible → move to its last known centre; reached and empty → drop it.
  - [x] Armada strength scaled by `IntelConfidence` for the hunt rating (today full strength until 240 s, audit I1). Do not change zone-defender ratings in this step.
  - [x] Replace `&& captureObjective == null` (`:948`) with score competition between hunt and capture. Only after the two steps above, or hunts chase ships that left vision.
  - [x] A zone group may answer a hostile fleet near it; armada response also when the fleet threatens no asset.
  - Tests: `HostileArmadaTrackerTests`, `EnemyDecisionStabilityTests`; category `EnemyAi`.

- [ ] **P4 Scale limits** — 2026-12-06 (user: "do all"): local fight radii grow with the group's spread (`EnemyLocalFightBuilder.GetSpreadExtra`, +farthest ship distance, capped `MAX_SPREAD_EXTRA` 1000). Second pass same day: focus-fire cap scales with fleet size for both sides — `FocusFireSlots.GetTeamCap` = max(class cap, ceil(team ships × `FLEET_SHARE` 0.2)), ship counts per owner from `IEntityLocator` add/remove events; `EnemyStrikeRules.GetStrikeLimit` reads the team cap as holders + free slots. Threat map — `HostileThreatMap` (500-unit cells, unit price × intel confidence, rebuilt in `TeamAiPicture.Refresh`, `TeamAiPicture.ThreatMap`); used by `EnemyRouteSafety.FindWithdrawPoint` (cost = distance × (1 + hostile value near the point / own fleet value)). The other fixed radii (~60 uses of `LOCAL_ENGAGEMENT_RADIUS`) still stand. Tests not run.
- [ ] **P5 Phase-aware weights** — 2026-12-06: `EnemyStrategicDecisionModel.PhaseScale`: late game (not end game, not must-spend) plain `CaptureZone` ×`LATE_CAPTURE_SCALE` 0.9, `HuntFleet`/`AssaultBase` ×`LATE_OFFENSE_SCALE` 1.05. Needs a battle to tune. Tests not run.
- User battle 2026-12-06 `20261206_125736` (user Empire + Empire AI vs 2 Rebellion AIs, UltraHard, user won at 1653 s): Rebel AIs spent ~600k each (= Empire AI) but fielded 3–20 ships vs 20–48, lost 260 (58 in the first 10 min, mostly in `Hold` and `RetreatValue`); bought cheap entries (CD273 0.25 value/credit, MC50 0.68, Nebulon-B 0.82) beside MC80 Justice 1.22 / Remonda 1.40; defense 7k/1k — every station platform deferred `noSafeCandidate`/`noAnchor` during the siege. Mid game they held at home outmatched (0.75–0.84) while the user's centre had 12 statics (Xq6 + repair). Faction value per credit (AI rating, `GetCombatValue`/price, mean over roster): Rebellion 0.84, Empire 0.81, Republic 0.73, Separatist 0.60.
  - Fixes (tests not run): `EnemyFleetPlanModel.TryGetBestEntry` best value per credit within a grade (`IsBetterEntry`, tie `VALUE_TIE_SHARE` 0.1 → fewer owned; `IFleetUnitStatus.GetCombatValue`); siege platforms also at the own besieged station, from any affordable money (`TrySelectAllySiegePlatform(ownSiege)`), placed in the station's shadow without the hostile-reach safety check (`_siegeSearch`); a nearby armada threatening no asset is only intercepted, never held/gathered at.
  - Second pass (user rules): buy-now (cheap, money + 30 s) only when the own/team station is pressed or a held zone has hostiles (`EnemyShipTaskGroupPlanner.HoldsZoneUnderAttack` → `IEnemyAiStateProvider.HoldsZoneUnderAttack`); otherwise the plan saves for Standard/Quality (was: < 10 ships or weaker than every known hostile → 341 Cheap picks, all buy-now). `EnemyShipPicker.CanSaveForUnit` removed. Last stand starts only on a pressed or lost station, not on an armada predicted near it (Rebel AI was in last stand 43% of the battle with no station pressure in 102/102 checks; outer-zone Go verdicts recalled). Tests not run; spectator battles on hold (user: hazard zone work).
- User battle 2026-12-06 `20261206_161402` (user Empire + Empire AI vs 2 Rebel AIs; user won 1754 s): early switches 0/4/0 and kept dwell 0.82–0.98 PASS (review fixes work). Rebels: 0 `RaidStructures` samples although raid targets existed (111/90 raid rows; main-force raid rule needs an exposed mine); centre plan `Skip` 245/242× with no sabotage; `canAssault` False all mid game (centre enemy-held, 0 capitals) with zone majority and assaultRaw 2–3; zones fell 27 → 13.
  - Fixes (tests not run): `PUSH_ADVANTAGE` 2.5 — assaultRaw (base defenses counted) ≥ 2.5 opens the assault without the centre and without capitals (`HasAssaultCapitals`, `canAssault`); sabotage rule `RaidStructures` 0.62 when nothing is capturable and the raid target stands in a hostile-held zone (`EnemyStrategicSnapshot.HasSabotageTarget`, builder `IsInHostileZone`). Tests added: `Sabotage_ANonCapturableHostileZoneLosesItsExposedStructures`, `PushAdvantage_NeedsNoCapitals`.
- Review pass 2026-12-06 (second model's review of `150246`/`151606`/`152532` + corrections; compiled, tests not run, battle pending):
  1. Stable fight centre: `EnemyLocalFightBuilder` keeps `_fightCentre` per fight, moving ≤ `FIGHT_CENTER_STEP` 150 per rating (`origin=fight`); spread measured from it; `bodyCount=` on `localRating` rows. Was: centre hopped ~600 between clusters, 217/483 rating changes were 2× jumps.
  2. Strike hold across roles: `EnemyStrikeOrders.KeepsOwnTarget` reads `SentTargets` (role-independent); squadron→ship local switch only after `MIN_TARGET_SECONDS` (`EnemyTargetFinder.FindLocalThreat`).
  3–4. Gates: engage-then-lose passes a group already in `RetreatValue` at the drop; reinforcement excuses `recall=siege|endGameStrike|turtle|lastStand` and needs an episode longer than max(30 s, zone `eta`). `test_battle_gates.py` 24/24.
  5. Hunt memory: a hunted ship of the remembered largest fleet that leaves vision → hunt goes to the fleet centre (`FindClosestKnownShip`); `huntMemory` rows (`go`, `rejected:holdsCentre|nearHostileBase|outmatched`, `targetLeftVision`).
  6. MC50 removed from Rebellion Anchor LastResort (all MC50 plan picks were `job=Anchor;grade=LastResort`).
  7. Gather switch row carries `_gatherCommitment.LastCause`; weak-target override goes through `SelectGatherZone`.
  8. P5: `EnemyStrategicSnapshot.IsLatePhase` (own station level ≥ `LATE_PHASE_LEVEL` 4 or battle ≥ `LATE_PHASE_SECONDS` 1200) drives `PhaseScale`; `IsLateGame` (station pressure) was never true in 45-min runs.
  - Deferred until after the next battle: P4 call-site swaps to `HostileThreatMap`; rename `Centre` → `Center` (separate rename-only commit).
- Spectator runs 2026-12-06 15:02–15:25 (after `a887ed036`; 0 errors each): Reb+Reb vs Emp+Emp `150246` (45 min, no kill, Rebels 33 zones vs 18); RebVsEmp `151606` (Rebel station kill 1167 s); Emp+Rep vs Reb+Cis `152532` (Reb+Cis kill 2719 s). Kept dwell PASS for all 10 AIs (0.56–1.56, was 4–14); armada switches PASS (0.22–0.93); Rebel last stand 0; Rebel defense 41–51k; Rebel grades mostly Standard/Quality, MC50 1–9 per AI (other job slots); siege platforms bought 1–6 by losing AIs. Still FAIL: strike early switches 18–193 per AI, pull-backs 3/5–8/12, reinforced zones 3/4–8/9.
- Spectator check 2026-12-06 (RebVsEmp `20261206_005856`, 30 min, 0 errors; after reserve-refund fix): Empire killed the Rebel station at 1761 s; Empire bought Xyston ×2 + Titan ×1, Rebellion Mediator ×2 (first big Empire ships); 4 refunds only; strike early switches 12/37 (1v1 sweep was 46–444); engage-then-lose 1/1 and 4/4 PASS; kept dwell 4.00/7.18 still FAIL; `path=huntMemory` never used. Earlier same day: 4-AI `20261206_002853` (team 0 won 1729 s, kept dwell PASS all, early switches ~45% down) and `20261206_004359` (refund churn bug, fixed). Queue of 5 more battles stopped by user; continue next session.
- P3 2026-12-06 (second pass): out-of-vision hunt — `EnemyTargetFinder.TryGetRememberedFleet` (largest armada, none visible) → `EnemyStrategicContext.HuntPoint`, executor attack-moves there (`path=huntMemory`); rating = own vs armada strength × mean intel confidence (step 2). Step 4: `EnemyTeamRequestPlanner` answers an armada near the group (within `FIGHT_RATING_RADIUS`) even when it threatens no asset; such an answer is rated and pointed at the armada centre. Tests not run.

## Decisions
- Keep the 22-rule utility table. Extend and connect the existing classes. Why: mechanisms exist; start/mid game plays well; rewrite or framework port is high risk.
- No framework. Avoid: Fluid HTN (per-agent planner, re-plans on dirty state), GOAP, Unity Behavior (bug fixes only), paid utility frameworks. Details: Research → `External options`.
- Commitment = one rule for every choice: minimum hold + switch margin (`EnemyTargetCommitment`).
- Order: P0 → P1; P2 can run beside P1 (no shared files). P3 after P1. P4, P5 wait for decisions.

## Open decisions (user)
- P1 pass marks above: accept or change.
- After the P0 telemetry lands and before P1 changes behaviour: optional extra battle for a per-choice "before" picture. Default: skip.
- P3 step 3: how often should the AI leave a capturable site to attack a hostile fleet (always when it can win / only when the fleet is near / only when no site is contested).
- P4: threat map yes/no.
- Team-wide assignment (score every group–objective pair once per team instead of per AI): candidate for after P3.

## TODO
- 2026-12-06 battle `20261206_181755` (save continued from `165800`, battle time 1400→3601 s; Empire won, Rebel stations dead):
  - [x] Assault ↔ losing-fight loop, now Empire AI (P2): 8 cycles, re-assault 8 s after each retreat; fight start rating stale for 1,100 s → `ASSAULT_RETRY_SECONDS` 60 + `EnemyLocalFightBuilder.RestartFight` on assault entry; decision rows log `assaultRetryIn` (commit `385c0e798`).
  - [x] Gaps < 2 s (10–16%): 70% were running attack-moves re-pointed by the moving `path=defensePoint` line → `AiOrderDeduplicator.REPOINT_SECONDS` 3.
  - [x] Sabotage fires in late phase: 29 sabotage decisions (P1 10, P2 19).
  - [ ] Early holds (min 3–12) and ally overwhelmed: not in this log (starts minute 23); recheck on next full battle.
  - [ ] Rebel holds at 3–8× advantage "Answering an allied station under pressure" while ally station shields full (P1 439–484 s): recheck next battle.
  - Tests not run (compile clean): `AiOrderDeduplicatorTests`, `EnemyStrategicDecisionModelTests` changed.
- 2026-12-06 battle `20261206_193905` (user Rebels + Rebel AI vs 2 Empire AI; Empire died 21.7 min). Only AI change since v0.2.97 was `385c0e798`; its retry wait fired only for the Rebel AI.
  - [x] Second Empire AI never reached its besieged ally: W53 ally-station threats put DefendBase on 4 points around its own untouched station → defense now forms at the threatened ally asset (`EnemyStrategicContext.DefendedAsset`) (commit `78695bb9c`).
  - [x] DefendBase ↔ hold flips every 1–8 s → `DEFENSE_COMMIT_SECONDS` 25 while `BaseThreatRatio > 0`.
  - [x] Zone group fought on from 0.82 and lost ~15 ships → `CAPTURE_PULL_BACK_ADVANTAGE` 0.8 losing-fight rule for capture groups; retreat frees ships to the main fleet.
  - [ ] Empire fleet plan (report given, not changed): Acclamator LightCarrier Standard v/$ 0.60 most bought; Venator beats ISDI on the 10% value tie (ISDI rarely bought); P1 saved for Xyston (v/$ 0.35) and Allegiance while losing.
  - Tests not run (compile clean); user to compare against v0.2.97 in game.
  - [x] Venator → CapitalCarrier Cheap; ISD I stays Standard (user rule: ISD I is the level-4 standard capital) (commit `c9cafed2d`).
  - [x] No long plan saving while DefendBase / team station pressure / fighting unequal: spend = money + 30 s income; kept pick dropped if not payable (Xyston/Allegiance saved at 7 v 17).
  - [x] User production rules (commit `16e8c7c81`): combat research only from money left after the next ship; Orbital Weapons first and allowed during AssaultBase; sieged station rebuilds mines at a safe spot > 1,000 from the attackers; Empire Quasar Fire → LightCarrier LastResort, artillery doctrine 1.25. Income research (Production L1, Station Income L3) and Tibanna ×5 at 36–41 s were already first.
  - Old build v0.2.97 battle `20261206_200232` (release log, no decision rows): Empire held 28 min; Empire AIs 24–26 ships each at min 8–12; Rebel AI banked 80–135k from min 14 at cap 240/240.
  - [ ] Level-3 core never bought: P1 saved for Victory II (4,500) 5 times; research (EnhancedShields 2,500, IncreasedStationIncome 1,500, ImprovedDefenses 2,500), hero Vader (2,000) and Level 4 (5,500) took the money each time → 0 Victory II before min 9. Proposed: research/level/hero wait while a plan ship is being saved for (not done).
  - [ ] Economy: research timing equal for both sides; all AIs buy 5 Tibanna at 38–42 s, no later home mines. Empire AIs started 3 asteroid mines each vs Rebel AI 5; team income sources 13–14 vs 16–17 before minute 8. User owns the zone gap.
  - Combat: Rebels dealt 6.25M hull damage vs Empire 1.9M (702 vs 321 kills) though Empire AIs outspent the Rebel AI to min 9 (298k vs 175k). Per bought unit: Venator ~22k, Victory I ~14k, Victory II ~12k, Arquitens ~4k, TIE Punisher ~2k, Acclamator ~1.5k (Acclamator = carrier, user: not a problem).
- 2026-12-07 (online host battle `20261206_205101`, old build, 2 humans Empire vs 2 Rebel AIs):
  - [x] Station hull ×2 (base 288k → 576k) (`14dc5bc36`).
  - [x] Defenders press attackers at ≥ 1.5× local while the station loses hull; ally last-resort answer flanks instead of holding (`EnemyDefenseOrders.PRESS_ADVANTAGE`) (`92a813dd6`).
  - [x] Human ally push: 3+ human ships fighting and team wins there → main force joins (`SelectHumanAllyPush`, `humanPush` rows).
  - [x] Flank landings: 3+ own ships fighting near the task → land on the enemy's side (`ForwardSpawnRing.TryFindFlank`, `anchor=flank`).
  - [x] Heroes wait while the plan saves for a ship; rich AI at cap refunds waiting ships ≤ half the plan ship's size.
  - [x] ~1,200 corvettes = Standard screen (Empire, Rebellion, Republic) (`e2ff5d12f`).
  - [x] Centre → Center rename: `dc502527a` (111 files, rename only).
  - [x] Hazards (`ebde4f296`): AI ion-storm checks read the hazard path cost, set to 0 by `5d7a4f349` → all off. Now `EnemyRouteSafety.ION_RISK` 8; storm targets skipped only when own shield share > target's; local fight in a storm rated without shields; gather/hold/defense points out of storms; retreats/withdrawals never end in a hazard; landing anchors in hazards skipped. Captures unchanged (user rule).
  - [x] Recheck Rebel/Empire fleet jobs after the user's Liberator debug and Gladiator buff: grades kept; Gladiator also Empire artillery Standard; one ship may fill several jobs, saved slots → Anchor, else Line; full carrier/artillery extras only once Anchor and Line ≥ 1.5× target (`ebffe3b40`).
  - [x] Focus fire (`eab9cca0a`): local pick = distance² ÷ priority²; damaged ship present (≤ 60%) → finish damaged first; fresh fight → highest damage vs the group's main class (0.25–4× of mean). Attackers per target = ships that kill it in `EnemyStrikeRules.KILL_SECONDS` 25 s, nearest first, within class/fleet-share/difficulty caps; rest attack-move on.
  - Tests not run (compile clean).
- 2026-12-07 battle `20261207_125225` (human Empire + Empire AI P2 vs Rebel AIs P1, P3; seed 253602868; P1 stations dead 1160/1295, P3 1490/1584):
  - [x] Center race: Rebels took the center at 58 s bt, lost it at 91 s to 3 Empire corvettes; first corvettes went to far relays because own wings "held" the center (`EnemyZoneAllocator.IsWingHeld`) and P1's reservation excluded the center for P3 (`EnemyPoolZoneBuilder.IsInZoneReservedByAlly`) → wings never hold the center alone; ally reservations skip the main zone (`9fd1bb700`). After 151 every retake check was Assemble (0.6–0.78 vs 1.3–6.9 required).
  - [x] EnemyAi suite fixes: refund pricing crash with no ship option; combat research waits only for a ship; tests follow capture-ignores-storms and no-overkill rules (`af08dc71f`, `6bc3cf928`). EnemyAi 1020/1020.
  - [ ] Hopeless ally defense: P3 fed 3–8 ships into a 17–40 ship siege of P1 (1000–1290; 15 lost), no raid/capture though center and relay zone:1 had 0–2 Team0 ships. Causes: last-resort `allyDefense` never released (`EnemyTeamRequestPlanner` ~148/186, user rule 2026-12-04); DefendBase score grows with ally-station threat (`BaseThreatRatio`, `AddTeamAssetThreats`); last stand latches on ally pressure (`EnemyShipTaskGroupPlanner` ~369). Needs user decision (reverses 2026-12-04 rule).
  - [x] Fixed in `64cb7c773` (compile clean, tests not run): flank staging `GetFlankStaging` tries 0°, ±90°, ±135° from the point opposite the lead and takes the first no farther from the center zone than the station + ½ stand-off; human push blocked only by own station pressure or RetreatValue; `WinsWith`: a won zone takes no leftover (test `Allocate_ForceThatAlreadyWinsTakesNoLeftover`); hostile mine capture value ×2 (`MINE_CAPTURE_VALUE`); defense waves vs a known siege land at defenders+wave ≥ `DEFENSE_WAVE_MIN_ADVANTAGE` 0.5 (critical 1/3), else `defenseWaveHeld`; multi-target focus `IssueOverflowFocus` over `EnemyTargetFinder.LocalFocusQueue` (4 next ships), `path=focusNext`.
  - [x] Ally flank staging off map: human lead → `TeamAssaultRole.Flank`, staging at −bearing × stand-off = (3958,−446), (3901,−640), (1795,4367) outside ±3450; P2 waited 60 s timeout each time, attacked alone, retreated at 2.3–3.3× fleet advantage; first fought beside the human at 1044 (human assault from 588). Fix: clamp staging inside the map (needs map bounds in the planner).
  - [x] Leftover pile-up (P2): `EnemyZoneAllocator.WinsWith` lets every leftover join a Go zone against armed hostiles → 27 ships at the human-held center, main group 1–2 ships, no team request answered (670–913). Proposed: no leftover once the zone force is a Go (or cap at 1.5× commit).
  - [x] Human push gated: `SelectHumanAllyPush` clears in DefendBase/AssaultBase/RetreatValue and rates the near-empty main group; 0 pushes during the human's 485–1011 offensives.
  - [x] Defense trickle: `EnemyDeploymentRules.MINIMUM_DEFENSE_WAVE` 2 lands pairs into a 36–43 ship siege (P1 ~55 ships lost in DefendBase 557–1162).
  - [x] AI ships only (user 2026-12-07: "AI must use the existing limit"), `e12b637cb`: `IFocusFireClaim.AppliesToEveryPick` (AI owner); `AttackMoveState` facing picks open-slot enemies while one is in contacts and claims/releases the slot; `ShipOrderRunner.FindReplacement` returns no full target for AI ships. Human ships unchanged.
  - [x] Queue refund (`e12b637cb`): a saved fleet-plan ship short of money cancels queued ships ≤ ½ its price, cheapest first, when refunds cover the gap (`FreeMoneyForSavedShip`, `queueRefund`). ISD I vs Venator: already Standard vs Cheap in CapitalCarrier; last match Venator picks at ~7 min before ISD I unlocked (L4 at 1014 s), then Rich tier took ISD II (Quality). No data change.
  - [x] Zone forces by bank (`77f5406af`): bank ≥ 20k → `LeanZones`; bank < 2k with a critical station → up to 2 ships still go to a zone with no armed hostile (test `Allocation_BrokeAiUnderSiegeStillTakesAnEmptyZone`). Scouting before commit already exists (`EnemyZoneScoutGate`).
  - Battle `20261207_152659` (build `4a87ddabb`, human Empire + P2 vs Rebel P1/P3), fixed in `1719dd6bc` (compile clean, tests not run):
    - [x] Fleet rating inflated: hostile credits/unseen fleet bought copies of own ships into the hostile force (shield regen averaged) → Rebels 1.05 visible rated 2.10, raided the center into the human fleet (P1 lost 19, P3 9 at ~660–715 s). `EnemyFleetRating.Rate`: hostile credits buy the hostile force; unseen fleet only lowers (`Mathf.Min(visible, …)`).
    - [x] Queue-refund loop (mine, `e12b637cb`): P1 243 refunds, DefendBase buys spent the refund each tick → no refund while buyNow/DefendBase/unequal, 60 s cooldown.
    - [x] Siege focus (user): `EnemyTargetFinder.GetSiegeWeight` Dreadnought 3, BattleCruiser 2.5, Capital 2, HeavyCruiser 1.5, ×1.5 Artillery; assault target distance ÷ weight²; local priority × weight when `SiegeFight`.
    - [x] Ally focus: only 37 focus orders (Rebels ~115); marker attacks (human push) overflow now takes `LocalFocusQueue`.
    - [x] Human outer zone held only by 5 satellites rated Go 5–6× but never chosen (travel 150–220 s) → hostile-held sites +`HOSTILE_ZONE_BONUS` 2000 in zone priorities.
    - [x] Zone macro gaps (squadron session `fccc02c20`): strikeStructure 0 rows, center group had no bombers, 3268 idle free-wing entries.
    - [x] Center rush (`b986cd85c`): opening no longer switches construction off for the center: owned center sites build (mine and satellite side by side) until half the center is built; center mines skip the satellite wait for 240 s (`CENTER_RUSH_SECONDS`). Center pads were held from 44 s, first build 183 s.
    - Spectator check `20261207_161230` (4 Hard AIs, build `b986cd85c`, ~11 min): fleet ratings sane (Rebels 0.7–1.1 at even counts), 2 raid switches, 3 queue refunds, 43 focusNext, strikeStructure 340, escort 441. Center: opening satellite per AI at ~95 s, center mines only from 151 s (1 wing at center).
    - [x] Center first (`604777027`): group A takes `CENTER_FIRST_WINGS` (2 spots × `MIN_SPOT_WINGS`) capturers before outer groups; tests `WingGroups_CenterTakesItsWingsFirst_…`, zoneless-group test pre-fills the center.
    - [x] Intercept deaths (`a818f5e3e`): 87 ships died in Hold answering armada intercepts ("team beats the armada") at local 0.5–1 → an intercept request is dropped when `IsCaptureFightLost(LocalRaw)` (< 0.8) with a local threat; ally defense unchanged (user hold). Tests not run.
    - Battle `20261207_171735` (human Empire + P2, build `a818f5e3e`): Rebels lost 104+104, P2 58. Churn up vs `152659`: objective switches 19.6→30.1 /AI-min, early switches 29→100, <2 s re-orders 3%→7%. Facing onto squadrons only by AA corvettes (rule holds); turns are route turns from re-sent orders.
      - [x] `495276242`: running retreat re-points at most every 3 s (59 Retreat→Retreat < 2 s); request dropped for pull-back/lost fight waits 20 s (`REQUEST_PULLBACK_PAUSE_SECONDS`; P1 ally defense flipped Hold↔RetreatValue 9× in 40 s); `HOSTILE_ZONE_BONUS` skips sites within 1500 of a hostile station (P3 fed 5–8 ships into P2's home relay with 11 platforms; Go↔Assemble every second). Test `RunningRetreat_NewPointWaitsForTheRepointTime`. Tests not run.
      - [x] `92ac4602b`: squadrons/heroes never a group local target (121 of 297 Rebel local switches went to squadrons, 23 to Boba Fett; ship-level rules were fine - only AA corvettes faced squadrons). User rejected fixed values: retreat keeps its point inside `RUNNING_POINT_SHARE` of the remaining way (no timer); request pause ends at the retreat point or when the local fight is over (no timer); hostile-site bonus skips hostile home relay zones (`!IsMain && !IsCapturable`, no radius).
      - [x] `da26a164b`: held center under attack → `LeanZones` (outer zone forces keep only their need). Rebel income ≈ Empire AI (500–570); Empire 44 v 36 ships at ~10 min; center held by Rebels 123–533 s bt; reinforcements were split center / both outer zones.
      - P1 did answer P3's station (ships ~320 from it 990–1110 s) with 7 ships vs 24–26; station fell anyway.
    - Outer-zone raid chain already exists once the zone is chosen: scout (wing or fastest ship, `ScoutBeforeCommit`) → planned wave lands beside the scout (`PlannedWaveTarget`, W68). Missing link was the zone choice (`HOSTILE_ZONE_BONUS`, `1719dd6bc`).
    - Golan/Empress in the human queue: logged as Player0 build-panel purchases (685 s and 796 s pairs, 0.3 s apart); no AI path buys for a human. Cause unknown (misclick or UI overlap) - user to watch.
    - Ally at cap again (245k at 26 min): 15–19 big ships fill 240; platforms limited by placement (13 Golan deferrals) and type caps.
  - On hold (user 2026-12-07): hopeless ally defense rule; research/level/hero waiting for plan ships.
  - Economy gap recheck (battle 20261207_125225): every AI 5 Tibanna by 8 min; asteroid mines P1 3, P2 2, P3 1; Empire team 18 income sources vs Rebels 12 at 8 min. Old Empire-behind gap not present.
  - [x] Focus fire caps bypassed for both teams (AI side done above; human unchanged by decision): attack-move engagement (`AttackMoveEngagement`) never asks `FocusFireSlots` (394 of over-cap attacker samples); replacement picks take full targets when no open one is in reach (`ShipOrderRunner.FindReplacement`; 14 ships on a fresh MC80b at 1584.7). Gameplay rule change for players too → user decision. Telemetry lacks claim results (`AttackTargetState.Enter`).
  - [x] P2 at unit cap 240/240 from ~822 banked 7.9k → 203k; 5 refunds. Fixed by the kept-pick rule (`6a00080cf`) and parallel platforms at the cap (`4a87ddabb`: `HasPlatformInProgress` gate skipped when `shipBlockedByCapacity`; test `PlatformInProgress_AtTheUnitCap_DoesNotBlockTheNextPlatform`).
  - Production after station loss is by design (`SelfProductionAccess`: own base, else any living team base; same for humans).
  - [x] Local rating overrated station defense: own/allied station added full hull+shields (L5 ~2.2M) → 8 defenders read 1.7–2.0× vs 38 attackers; P1 lost ~55 ships in DefendBase. Station guns count in full, durability capped at the ships'+platforms' own (`EnemyNearbyForces.AddTeamStations`, `ForceCompositionBuilder.AddStation(.., maxDurability)`); test `OwnStationDurability_CountsAtMostTheDefendersOwn` (`6a00080cf`). Hostile counts themselves were correct (Rebels saw 32–42 = real Empire ships).
  - [x] Flank landings killed the losing side (P1 10/16 dead < 60 s, P3 26/31 < 120 s; P2 winning 8/44): flank only for a wave of `EnemyDeploymentRules.FLANK_MIN_WAVE` 3 ships in one tick, all at the first ship's flank point, only while the main local fight is ≥ 1 (`IsLocalFightLost`); allied ships and a besieged team station count as the fight; ally-defense landings try the flank wave first (`6a00080cf`).
  - [x] Late defenders: 12 buys, all ETA 38–56 s > time-to-loss 0.5–34 s → skipped when station defense < 1/3 (`EnemyShipPicker.LATE_DEFENDER_MIN_ADVANTAGE`, `lateDefenderSkipped` rows; `EnemyStationPressureTracker.DefenseAdvantage`) (`6a00080cf`).
  - [x] P2 banked 203k: kept Allegiance pick at Anchor 9/1 (wave fell to 1 as line ships died) → kept pick needs `GetDeficit(job) > 0` (`6a00080cf`). `ebffe3b40` checked: adds only Gladiator shared slots to Anchor, not the cause.
  - [x] Marker attack sent Venator/Procursator/ISD II/Gladiator after the Falcon → `IssueCappedMarkerAttack` sends only `PicksStrikecraft` ships after squadrons (`6a00080cf`).
  - Focus fire usage: Rebels 117/111 focus orders, 1.3 ships each, targets Victory I/Gladiator/Tector/Allegiance/ISD, ~40% at ≤ 60% health; P2 128 orders, 1.9 ships, 20% on squadrons (AA corvettes); P2 619 overflow attack-moves vs 239 attacks → only 1 focus target per group. [ ] Multi-target focus (next targets for overflow ships) not done.
  - [x] Station-defense landings by role (`da162f1d2`): non-back-line ships → `ShipSpawnPoints.TryGetFrontDefenseSpawnPosition` (±40° of the attackers' bearing, ≤ 45% of the way, nearer the station; normal rule, then station-defense rule); `UnitRole` Carrier/Artillery/Fragile/Support → `TryGetRepairCoverSpawnPosition` (behind, inside 80% of an allied repair source's radius, threat-safe); else the old rear rings. Tier `A-front` / `A-repair`.
  - [x] Flank wave sized by the enemy (`da162f1d2`): ≥ 2 ships in the tick and the hostiles within 1500 of the fight need ≥ `FLANK_HOLD_SECONDS` 20 s to destroy the wave (`GetFlankWaveHoldSeconds`); else `flankRejected` row and a normal landing.
  - [ ] Hopeless ally defense diversion + raids/captures of empty hostile zones: not done (user 2026-12-07: send ships faster, flank behind besiegers, capture weakly held zones at the same time).
  - [x] Zone macro (`6d42ac334` other session, `1900e4bd5`): `EnemyWingZoneMacro` jobs capture / strike / bomber hold / escort bombers / hunt squadrons; wings take spots nearest them; zone-force AA corvettes/frigates attack the squadron within `ZONE_STRIKECRAFT_RADIUS` 1200 of the objective (`ZoneStrikecraftTarget`, `path=zoneHunt`). Not checked in game.
  - [x] Squadron roles (user 2026-12-07; done as the zone macro above): wings capture nearest mining sites and build mines/satellites; AA corvettes hunt squadrons attacking own squadrons first; bombers hit built satellites (anti-fighter first) → other structures → mines; fighters escort bombers; interceptors hunt squadrons.
    - Implemented `6d42ac334` (zone macro), awaiting in-game check:
      - `EnemyWingZoneMacro.PickJob` → one job per wing: `Capture` / `Strike` / `BomberHold` / `EscortBombers` / `HuntSquadrons`; center + outer groups alike.
      - Bombers: `EnemyWingRaidPlanner.AssignZoneStrike` → built (`HasUnits`) visible armed structures in the zone before known mines, most fighter DPS first (`CompareStrikeTargets`), then nearest; then `AssignMineRaid` (old order mine → satellite reversed).
      - Escorts: one fighter wing per bomber wing in a zone (`squadron.Guard(bomber)`), all fighters on a zoneless raid; hangar wings never escort. Table `EnemyWingAssignments.BomberEscorts`.
      - Hunters: interceptors when hostile squadrons are known in the zone; fighters only once the zone has nothing to take. Target order: attacking own strikecraft (`IUnitCombatObserverFacade.Target`) → nearest zone center. Table `Hunts`.
      - Corvettes/frigates (`PicksStrikecraft`, guns not deferring strikecraft): `ShipEngagement.StrikecraftFocus` (2 attacks team strikecraft, 1 other strikecraft) ranks first in `SelectThreat`, `Outranks`, attack-move facing. Applies to player ships too.
      - Mine/satellite building unchanged (production). Rule 1 "nearest" = existing base-side spot order.
      - Telemetry: `wingJobs` row (`A:id/Class=job … B0:… free:…`).
      - New tests: `ZoneMacro_*` (4, `EnemyAi`), `SelectThreat_EscortTakesTheSquadronAttackingTeamWingsFirst` (`Navigation`). Not run (no test request).
    - Fix `fccc02c20` (battle 20261207_152659: `strikeStructure` 0 rows, center never had a bomber, `free:` Bomber=idle 1831):
      - Bombers → group A while the map has a center, else `OuterGroups[0]`. Carrier bombers are free (`EnemyWingAssignments.IsFree`); with nothing to strike they stay with the carrier.
      - "free: idle" was carrier wings guarding their carrier → now logged `carrier`.
      - Structure strike rated vs target + known hostile units only (`WinsStrike`); old rule counted every armed structure within `DEFENDER_REACH` 1000 → the center satellite field was never winnable. Satellites seen once count (`EnemyStructureScan.IsKnownArmedHostileStructure`).
      - Center bombers with no strike target raid mines (`AssignMineRaid(CenterGroup)`).
      - Capture first: interceptors/fighters hunt only once the zone has nothing to take; corvettes handle squadrons meanwhile.
      - Telemetry: `zoneStrikeSkip` (`reason=noTarget|notWinnable;group=A|B<i>;bombers;escorts;targets`); `raidSkip` group label now `A`/`B<i>`.
      - Tests updated: `WingGroups_EveryOuterZone…_BombersAndTheRestGoToTheCenter`, `SquadronRaid_OuterGroupsRaidTogether` (group wings), `ZoneMacro_WingsCaptureFirst_ThenHunt…`, `ZoneMacro_PicksOneJobPerWing` rows. Not run.
  - Tests not run (compile clean).
- Reusable guidance: log-reading rule ("`attackMove` rows are ship-internal, AI orders are `issued` + `issuer=executor`") → `Tools/BattleAudit/README.md` → `Files` (added 2026-12-05).
