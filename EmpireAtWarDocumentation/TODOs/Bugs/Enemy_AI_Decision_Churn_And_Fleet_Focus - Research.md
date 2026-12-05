---
category: Bugs
status: todo
created: 2026-12-05
---
# Enemy AI Decision Churn and Fleet Focus - Research

Plan: [[TODOs/Bugs/Enemy_AI_Decision_Churn_And_Fleet_Focus]]

## Current Flow (2026-12-05 source)
1. `EnemyAiScheduler`: one cycle per AI player per `DecisionInterval` (Easy 4 s, Medium 2.5 s, Hard 1.25 s, UltraHard 0.5 s); 2 ms frame budget; `MarkDirty` pulls it earlier (`EnemyAiScheduler.cs:123-139`).
2. `EnemyUnitCommander.BeginDecisionCycle` → `EnemyShipTaskGroupPlanner.Reconcile`: reserve (main force) + one zone group per zone.
3. Per group `EnemyShipTaskGroup.Evaluate`: `EnemyStrategicContextBuilder.Build` → `EnemyStrategicDecisionModel.Evaluate` (22 weighted rules, highest score wins) → main force overrides: ally marker → ally defense → armada response → ally zone strike → `EnemyTaskForceExecutor`.
4. `FinishDecisionCycle` → `EnemyZoneAllocator.Allocate`: sent forces keep their zone; free ships are assigned.
5. Orders pass `AiOrderDeduplicator` (same-point filter, 8 s dwell, keeps a fighting ship) → `IUnitOrderService`.
- Rule ladder: Defend 0.9 → must-spend 0.88–0.85 → Assault 0.76 → Assault/Hunt press 0.75 → Capture 0.7/0.6 → EngageLocal 0.55 → Assault/Hunt 0.5 → Hunt 0.3 → Raid → Guard → Hold.
- `ResponseCurve.AtLeast`: ramp from 75% to 100% of threshold; most rule terms are `When(bool)` gates.

## Log Analysis Method (corrected 2026-12-05)
- Files: `%USERPROFILE%/AppData/LocalLow/GolinSkyCompany/EmpireAtWar/BattleTelemetry/Loading_20261204_193353_ai.csv` + `_ai_orders.csv` (Player1 Rebellion, Player2 Empire, Player3 Rebellion; 24.6 min; difficulty not logged).
- `_ai_orders.csv` row kinds:
  - `issued` = an order reached the ship (`ShipOrderRunner.cs:356`). `issuer=executor` → AI; `issuer=dedup` → the filter's own repair resend; empty issuer → another source (not the AI executor).
  - `kept` = the AI asked, `AiOrderDeduplicator` refused: `kept=dwell` (8 s order dwell) or `kept=engaged` (ship is fighting).
  - `cancel` = a running order was replaced.
  - `attackMove`, `attackLeg`, `attackHold`, `plan`, `turn`, `settle` = ship-internal state steps. Never count them as orders.
- First analysis error: it merged `issued` + `attackMove` → 5,838 "orders", median 4.9 s, 32% < 2 s. 5,233 of those rows were `attackMove` steps.
- Order churn metric: `issued` + `issuer=executor`; rows < 0.05 s apart per ship merged; goal key = order + targetId + destination on a 300-unit grid; ship life = first to last row of that ship.
- Baseline (2026-12-04 19:33):

| Metric | Value |
|---|---|
| Executor orders / ships | 3,494 / 371 |
| Orders per ship-minute | 4.7 |
| Median gap per ship | 8.3 s |
| Gap < 2 s / < 5 s / < 15 s | 14% / 29% / 74% |
| Same goal as previous order | 5% |
| Order type changed | 31% |
| A→B→A | 9% |
| `kept` rows: dwell / engaged | 5,767 / 1,797 |
| `cancel` rows | 3,541 |
| AttackMove destination shift, consecutive | median 570; 28% < 300; 30% > 1000 |
| Executor orders per 5 min | 888, 938, 892, 534, 242 |

- By order type (executor): AttackMove 2,423 (median gap 7.7 s), Attack 801 (18.5 s), Guard 226 (13.7 s).
- `_ai.csv`: `stateSwitch` 44 / 48 / 62 per player; `stateSwitchHeld` 7 / 17 / 12; `objectiveSwitch` 27 / 80 / 70 (capture and patrol domains only); `armadaResponse` 34 / 23 / 25; `allyDefense` 36 / 0 / 19.
- `zoneAlloc` rows are written on any text change (defender counts) → overstate churn; not a churn metric.
- Limits: `kept` rows repeat every cycle while the AI keeps asking → count attempts, not distinct wishes. No objective id per order → a ship following a moving target cannot be told from a re-target. P0 adds `objectiveSwitch` rows for hunt, raid, strike, gather.

## Baselines (`Tools/BattleAudit/ai_order_churn.py`, run 2026-12-05)
- Command: `python Tools/BattleAudit/ai_order_churn.py <old>_ai_orders.csv <new>_ai_orders.csv [--min-minutes 5]` → one table row per battle. Tests: `python Tools/BattleAudit/test_ai_order_churn.py` (8 pass).
- Columns: `kept …/ship-min` = refused attempts per AI ship-minute; `state switches` skip a group's first state; `early switches` = `objectiveSwitch` with `cause=better` and `heldSeconds < 10`.
- All battles: 3 AIs. Compare battles of similar length: short battles have few fights.

### Current code (both logs present)
| battle | min | ships | orders/ship-min | median gap s | <2 s | <5 s | A-B-A | kept dwell/ship-min | kept engaged/ship-min | state sw/AI-min | objective sw/AI-min | early | by domain |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 20261204_102031 | 38.6 | 435 | 4.69 | 8.1 | 16% | 33% | 12% | 6.13 | 5.45 | 3.52 | 6.02 | 0 | anchor:7 capture:196 patrol:495 |
| 20261204_165131 | 39.5 | 477 | 4.38 | 8.4 | 15% | 27% | 8% | 8.38 | 2.95 | 4.34 | 4.45 | 0 | capture:288 patrol:240 |
| **20261204_193353** (primary) | 24.6 | 371 | 4.67 | 8.3 | 14% | 28% | 9% | 7.71 | 2.40 | 1.92 | 2.40 | 0 | anchor:4 capture:58 patrol:115 |
| 20261204_144313 | 6.5 | 56 | 3.47 | 10.1 | 13% | 26% | 6% | 3.49 | 1.45 | 3.53 | 6.65 | 0 | anchor:4 capture:28 patrol:98 |
| 20261205_113447 | 7.0 | 47 | 5.33 | 8.2 | 14% | 28% | 6% | 7.15 | 2.00 | 2.39 | 7.40 | 0 | anchor:16 capture:4 patrol:135 |
| 20261205_122012 | 5.1 | 33 | 4.62 | 9.9 | 9% | 24% | 4% | 5.52 | 0.81 | 3.44 | 7.40 | 0 | anchor:4 capture:32 patrol:78 |
- Long-battle range (≥ 20 min, 3 battles): orders 4.4–4.7 per ship-minute; median gap 8.1–8.4 s; < 2 s 14–16%; kept dwell 6.1–8.4; kept engaged 2.4–5.5; state switches 1.9–4.3 per AI-minute.
- State-switch rate varies 2× between battles of the same code → a small change there is noise.
- `early` = 0 everywhere: where `EnemyTargetCommitment` is used, no target is dropped for a better one before 10 s.
- Switch causes in the three long battles: `invalid:*` dominates (capture `ownedOrRemoved` 44–227, patrol `visited` 64–248, patrol `unsafe` 30–240); `better` only 8–34 per domain. → Covered domains switch because the target ended, not because of scoring.
  - Consequence for hunt: its target ends when it leaves vision → expect `invalid` switches there; commitment alone will not stop them, remembered fleets (P3 step 1) will.

### Older code (orders log only; ≥ 10 min)
| Period | Battles | orders/ship-min | median gap s | <2 s | kept dwell |
|---|---|---|---|---|---|
| 2026-11-26 → 11-30 17:32 (before the 8 s order dwell) | 14 | 4.9–7.6 | 3.7–6.5 | 22–33% | none logged |
| 2026-11-30 18:56 → 12-01 (dwell in place) | 9 | 3.6–5.0 | 6.9–9.5 | 11–21% | 3.8–8.3 |
| 2026-12-01 19:07 (outlier) | 1 | 7.58 | 1.5 | 53% | 4.86 |
- The 8 s dwell cut orders by about a quarter and moved the median gap onto the dwell. The AI's wish to re-order did not drop: refusals appear at 4–8 per ship-minute.

## After P1: battle `Loading_20261205_132426` (31.8 min, 3 AIs; Team0 = Player0 human + Player2, Team1 = Player1 + Player3)
- Script vs 19:33: orders/ship-min 4.43 (4.67); <2 s 12% (14%); kept dwell/ship-min 8.66 (7.71); state sw/AI-min 3.10 (1.92).
- Pass marks: kept dwell ≤ 3.5 → fail; <2 s < 10% → fail; early = 0 → fail (strike 516, gather 58; hunt/raid/capture/patrol 0); state ≤ 4.3 → pass.
- Switches by domain: strike 1978 (1241 `invalid:dead`, 709 `better`, median hold 6.1 s); hunt 639 (195 `better` after ≥ 10 s, 170 destroyed, 126 removed, 117 notVisible); raid 274 (101 `defended`, 94 `none`; median hold 3.1 s → raid target flickers with `IsDefended`); gather 110 (107 `better`, median 8.7 s).
- Order churn is mostly strike targets dying and the group target moving; commitment on hunt/raid did not reduce orders.
- **Capture blocked (first half)**: a zone force assigned to a zone its team already holds gets `_selectedArea = FindZoneArea(AssignedZoneId)`; with no open site there every candidate is `otherZone` (`EnemyCapturePlanner.cs:224-238`). Player2: 8–18 ships at its own centre 2.4–12.8 min (`captureBlocked ranked=12 otherZone=12`), force fell 18 → 1 at 5.6–8.2 min. Player1: 9–14 ships at zone:2 held by ally Player3 (4.3–5.6 min, again 13.5–16.5). Why the allocator sends them there: not yet read (zone:0 had 14–23 hostile defenders → likely held-under-attack).
- **Zone verdict flip**: same zone alternates Go/Assemble each evaluation near advantage 1.0 (no hysteresis at the commit line).
- **Strength swings, cause open**: Player2 1-ship group, zone:2 (5 defenders, 5 statics) advantage 45.5 → 0.12 → 45.5 → 0.09 within 2 s (8.1–8.2 min). `decision` localRaw 11.9 ↔ 97.8 within seconds (15.1–15.5 min; rows carry no group id, may mix groups). Suspects: `OwnSupport` (own wings within 2× zone radius, allied repair sources), `AddUnscoutedShare`.
- Opening, all battles since 12-03 (`behind` flag at the first allocation → home mine capture s): Player1 always `behind=False`, first ship → center, home mine 149 / 193 / never / 583 / 272 / 140. Player2 was `behind=True` in every earlier battle (own-side tier first) → home mine 69–104; 13:24 `behind=False` → center first, 168. Wing plan identical in good and bad battles (group A → center, group B one wing per outer mine zone; the home mine is never a wing target). Not caused by P1 changes or any commit; the early home mine depended on the `behind` flag.
- Center fight 5.8–8.2 min (Player2): center group 17 → 1 ships vs 5–24 hostiles; main force grew 1 → 11 ships meanwhile and never joined. Armada response re-pointed every few seconds between two armadas east and west of the center: (1628 −478) → (0 0) → (1219 −186) → (−1718 446) → (−1041 167) → (−931 −96), intercept ↔ hold (`mobile` 1.06–2.09 around `RequiredAttackRatio`). New ships rallied to those points (deployment rows). Cause in `EnemyTeamRequestPlanner` armada pick (`:195-290`) not yet read in detail.
- Held ships: Player2 held 11–24 finished ships from 12 min to the end; end-game assault gate counts held capitals (`EnemyStrategicContextBuilder.cs:896`, by design 2026-11-27).

## Existing Mechanisms (source, 2026-12-05)
- Commitment: `EnemyTargetCommitment` (`MIN_TARGET_SECONDS` 10, `SWITCH_MARGIN` 0.2; keeps the current target while valid unless the candidate beats it by 20% after 10 s). Users: `EnemyCapturePlanner.cs:65`, `EnemyPatrolService.cs:159`, `EnemyRecoveryAnchor.cs:38`. Tests: `EnemyDecisionStabilityTests`.
- Other holds, each with its own constant: state 8 s + 0.05 bonus (`EnemyStrategicDecisionModel.cs:14-15`); armada answer 15 s (`EnemyTeamRequestPlanner.cs:29`); order dwell 8 s and attack reissue 10 s (`AiOrderDeduplicator.cs:37,43`); garrison 60 s (`EnemyZoneAllocator.cs:33`).
- Hunt target: `EnemyTargetFinder.FleetTarget` kept only while visible and ion-safe (`:250-260`); no margin, no minimum time.
- Fleet memory: `HostileIntelModel` sightings (position, hull, shields, age ≤ 240 s) → `IntelConfidence` (1.0 to 20 s, 0.5 at 90 s, 0 at 240 s) → `TeamAiPicture.Refresh` keeps sightings with confidence > 0 → `HostileArmadaTracker` clusters ships within 1000 (centre, strength, velocity, continuity within 1500).
  - Armada strength adds every sighting at full last-seen strength (`TeamAiPicture.AddArmadaShip`).
  - An armada matters only through `ThreatensAsset` (own station, held zone, zone lost < 120 s).
- Team layer: `TeamAiCooperation` holds reservations, strikes (`Force`, `FocusEnemy`, `Center`, `Available`), defense requests, zone strikes, team assaults (lead/flank, staging, final leg). `STALE_SECONDS` 10.
- Group steps: `EnemyStrikeCycleModel` hit-and-run phases with `MinPhaseSeconds`, `ReactionDelaySeconds`; executor memory in `EnemyTaskForceMemory`.
- No influence/threat map: only `EnemyRouteSafety` (route and ion cost).

## Architecture Crosscheck (external review, pasted by user 2026-12-05)
### Claims
- No ready-made RTS commander AI for Unity. Current 22-rule table already is a utility AI; missing: commitment, enemy-fleet memory, one team planner.
- Options reviewed: Utility Intelligence (paid, runtime editor), Wise Feline (paid), Unity Behavior (BT graph), crashkonijn GOAP (free, per-agent action chains), Fluid HTN (free, code-only HTN). All per-agent; none solve grouping, threat memory, ally coordination.
- Layering: utility for "what should this group do"; small FSM per group to execute a committed task; BT for unit-level scripts; skip GOAP.
- Multi-agent standard: hierarchy with shared goals. Original Empire at War AI: plans + "freestore" for units no plan needs.
- Recommended shape: team layer per alliance (shared objectives incl. remembered fleets; one leader per joint op; one urgency-sorted help queue) → group layer = existing table scoring those objectives → commitment until done/failed/beaten by clear margin.
- Common mistakes listed: state-only stickiness, re-plan on every event, no memory, counting unreachable help, absolute constants, per-agent copies of shared facts, constants tuned per battle log.
- Sources cited by the review: gamedeveloper.com (Total War AI part 3), spacesector.com (4X AI overview), aet-sweaw-modding.readthedocs.io (FoC Lua scripts), bugnet.io (utility AI oscillation).

### Assessment (second review, 2026-12-05)
- "Missing: commitment, fleet memory, team planner" is overstated. All three exist (see `Existing Mechanisms`); the gaps are coverage and wiring.
  - Commitment: class exists → not applied to hunt, raid, strike targets.
  - Fleet memory: clusters exist → hunt does not read them; strength not faded.
  - Team object: exists → human-ally facts are still per AI (two bugs).
- "State-only stickiness" is wrong for capture, patrol, recovery (target commitment in place). True for hunt and raid.
- "Re-plan on every event" confirmed (`EnemyUnitCommander.cs:276-277`).
- Hunt competing on score needs the remembered-fleet target first (P3 order).
- Weight profiles per phase do not fix absolute caps/radii → P4 stays separate; P5 deferred.
- Score curves instead of `When(bool)` gates: large retune; needs the P0 metric first.

## External Options (checked 2026-12-05)
| Option | What it is | Fit |
|---|---|---|
| Fluid HTN (`ptrefall/fluid-hierarchical-task-network`, MIT, C#) | Hand-written task tree → ordered step list for one agent | Per-context planner; no squad, team, shared state or allocation. Re-plans when `ctx.IsDirty`; rejects only an identical plan; no time or margin commitment. Use only for scripted multi-step operations per group. Maintenance activity not verified |
| crashkonijn GOAP v3 (free; 3.1.x, Dec 2025) | Per-agent action-chain search, Job System | Built for many simple agents; wrong level |
| Unity Behavior (`com.unity.behavior` 1.0.16) | Behaviour-tree graph | Team reportedly cut Feb 2025; Unity: bug fixes and stability only. Unit-level scripts |
| Utility Intelligence, Wise Feline (paid) | Utility scoring + editor; Wise Feline adds influence maps | Scoring already exists here; port of 22 rules for an editor |
| OpenRA `SquadManagerBotModule` (C#, GPL → read only) | Squads + per-squad state machine, fuzzy attack-or-flee | Target kept while valid; no enemy memory; no ally coordination → less than this codebase |
| `yaddEC/RTS_AI` (Unity, dual-utility) | Student project | Not reviewed (not indexed) |
- Result: no package covers group assignment, fleet memory or ally coordination. Nothing to adopt as a framework.
- Techniques worth taking:
  - Inertia: minimum commit time + switch margin on every choice (standard utility-AI oscillation fix) → `EnemyTargetCommitment` everywhere (P1).
  - Influence/threat map: one grid of hostile strength fading with sighting age → candidate for P4 radii and P3 fleet memory.
  - Team-wide assignment: score every group–objective pair once per team, assign once → candidate after P3.
  - Dual-utility reasoning (Kevin Dill, Game AI Pro 2 ch. 3): priority bands + weighted choice inside a band; the 0.9/0.88/0.76 ladder is a hand-made version. Reference only.
- Not found: design notes for Beyond All Reason's AI.
- Sources: discussions.unity.com/t/an-update-on-behavior/1598451 · gameranx.com (Behavior team cut, Feb 2025) · deepwiki.com/ptrefall/fluid-hierarchical-task-network · deepwiki.com/OpenRA/OpenRA · assetstore.unity.com/packages/tools/behavior-ai/goap-v3-302434 · github.com/nooparmygames/WiseFelineUnityBuildingBlocks · gameaipro.com · bugnet.io/blog/how-to-fix-utility-ai-oscillating-between-actions
