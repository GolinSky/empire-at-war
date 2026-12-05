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

- [ ] **P0 Measure** (tooling; before any behaviour change)
  - [x] `Tools/BattleAudit/ai_order_churn.py` + `test_ai_order_churn.py` added 2026-12-05 (8 tests pass). Reproduces the 19:33 baseline (4.67 orders per ship-minute, median 8.3 s, 14% < 2 s). Baselines for 6 current-code battles and 24 older ones: Research → `Baselines`.
  - [x] Add `objectiveSwitch` telemetry rows for the choices that lack them: `domain=hunt`, `raid`, `strike` (per-ship strike/overflow target), `gather`. Same fields as the capture row (`EnemyCapturePlanner.cs:317`), including `cause` (`better` or `invalid:<reason>`, e.g. `invalid:notVisible`). The script counts any domain without changes.
    - Done 2026-12-05: hunt/raid via `EnemyTargetFinder.Commit` (causes `invalid:none|destroyed|cloaked|notVisible|ionStorm|noIntel|removed`, raid also `notHostile|nearBase|defended|mineAvailable`); strike via `EnemyStrikeOrders.NoteSentTarget` → `EnemyTaskForceMemory.SentTargets/TargetSwitches`, logged by `EnemyShipTaskGroup` with `group=` and `ship=`; gather via `EnemyShipTaskGroupPlanner.NoteGatherSwitch` (ids `lastStand`, `zone:<id>`, `home`). Compile clean.
    - Strike and gather have no score or commitment → `fromScore/toScore/margin=na`. Hunt/raid rows come from every group's builder (zone groups too), not only groups in HuntFleet/RaidStructures. The `objective sw/AI-min` column now includes the 4 new domains → compare per domain, not the total.
  - Compare after a new battle: `python Tools/BattleAudit/ai_order_churn.py <BattleTelemetry>/Loading_20261204_193353_ai_orders.csv <BattleTelemetry>/<new>_ai_orders.csv` (`<BattleTelemetry>` = `%USERPROFILE%/AppData/LocalLow/GolinSkyCompany/EmpireAtWar/BattleTelemetry`).

- [ ] **P1 Stop churn**
  - [x] Trigger: `EnemyUnitCommander` stops subscribing to `IEntityLocator.EntityAdded/EntityRemoved`. Early cycle (0.5 s gap) only for own ship added/removed and zone ownership change. Everything else waits for the difficulty interval. Review `EnemyUnitCommanderTests`.
    - Done 2026-12-05: `IShipService` is battle-wide (singleton `ShipService`) → handlers filter `ship.Owner == _owner.Id`. Tests `ShipWorldChanges_OnlyOwnShipsPullTheDecisionForward`, `MapEntityChanges_WaitForTheDecisionInterval` (`EnemyDecisionSchedulingTests`).
  - [x] Hunt target through `EnemyTargetCommitment` (`EnemyTargetFinder.FindClosestKnownShip`): keep 10 s, switch only past the 20% margin or when invalid (destroyed, cloaked).
    - Done 2026-12-05. Finding: before this, hunt and raid kept a valid target with no time limit; commitment lets a target > 20% nearer (squared distance) replace a valid one after 10 s. User chose "apply as written" knowing this can add `better` switches. `FindFocusEnemy` reads `ScanKnownShips` so it does not move the commitment. Test `StrategicTarget_ValidTargetIsCommittedForMinimumTimeAndMargin` (`EnemyUnitCommanderTests`).
  - [x] Raid target the same way (`FindRaidTarget`, `EnemyStrategicContextBuilder.cs:792`).
    - Done 2026-12-05: same commitment; today's rule "a mining target replaces any other raid" kept as `invalid:mineAvailable`. Same test, `FindRaidTarget` case. `EnemyAi` category: 961/961 passed (2026-12-05; working tree also held a parallel P2 session's edits).
  - [ ] User plays one 3-AI battle → run P0 script → apply `EnemyTargetCommitment` to the next domain only if its `objectiveSwitch` rate shows churn (strike targets in `EnemyStrikeOrders`, gather point in `EnemyShipTaskGroupPlanner.cs:156,237`).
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

- [ ] **P1b Reinforcements reach the fight** (battle 13:24, 5.8–8.2 min; Research → `After P1`)
  - [ ] Armada response sticks to one armada and one answer: it switched every few seconds between two armadas ~3,300 apart and between intercept / hold (`mobile` 1.06–2.09 around `RequiredAttackRatio`). New ships were sent back and forth; the 17-ship center group died alone. Read `EnemyTeamRequestPlanner` armada pick (`:195-290`) first; reuse `EnemyTargetCommitment`, no new hold constant.
  - Tests first: `EnemyTeamRequestPlannerTests` or `HostileArmadaTrackerTests`; category `EnemyAi`.

- [ ] **P1c Local strength is wrong while the group dies** (battle `Loading_20261205_145834`, 51 min, Republic + AI vs 2 Separatist AIs; user: enemy fleet moves past the player's fleet toward the ally and dies)
  - Home-mine fix verified: home mines at 30 / 42 / 36 s.
  - Player1 capture group (~25 ships) at 30.2–30.7 min: armada response `intercept LostZone (−2826 1272)` (mobile 1.11, dropped to `lostZoneOutmatched` one cycle later); 20 ships died at (−930..−330, 200..700) with 4–25 contacts each. Group `localRaw` 4.96 → 56 → 1.6 while dying (rating said winning).
  - Investigated 2026-12-05 (source + log, per group):
    - The "jumps" (5 → 56 → 1.6) were two groups interleaved in `decision` rows (no group id): main group `localOrigin=all` 57–71 (not in the fight); capture group 4.96 → 2.74 (death) → 0.89 → 0.59.
    - F-a Engage on a wrong first rating: the capture group entered `EngageLocal` at 4.96 and lost ~20 of 22 ships in 30 s. `EnemyLocalFightBuilder.BuildLocalForces` counts hostiles only from `TeamAiPicture.ConfidentSightings` within `LOCAL_ENGAGEMENT_RADIUS` 1000 of the body centre (last-seen positions and health). A fleet just outside 1000, entering vision, or with weapon range > 1000 is not in the first rating.
    - F-b Death re-rate skipped for far deaths: `BuildLocalForces` returns before the death re-rate when `deathDistance > LOCAL_ENGAGEMENT_RADIUS` (`EnemyLocalFightBuilder.cs:117-119`) → ships dying away from the body do not lower the rating.
    - F-c Stays until 0.5: after the rating fell to 0.89 / 0.59 the group kept fighting (retreat line `RetreatAdvantage`); most losses happened in that window.
    - F-d Route: the group flew to an armada point at the ally's lost zone (`intercept LostZone`, mobile 1.11 → `lostZoneOutmatched` one cycle later) through the player's fleet; the order point is not checked against hostile fleets on the way.
    - Also: the zone-advantage swings in battle 13:24 may be the same interleaving (zoneEval rows per planner, logged on verdict change); re-check with a group id before treating them as a rating bug.

- [ ] **Next wave (batched; one implementation pass, one battle per matchup)** — user 2026-12-05: fewer playtests, 4 factions = 16 matchups.
  1. Telemetry first: `group=` on `decision` / `zoneEval` rows; a `localRating` row on fight start and on each ≥ 2× change (own/hostile count + value, origin source, nearest hostile not counted within 2000, oldest sighting age); `armadaPick` row with armada id, point, kept/switched cause.
  2. Audit script: extend `Tools/BattleAudit` with one command that prints the pass marks per AI (home mine time, P1 churn marks, P1b reinforcement arrival, P1c engage-then-lose events, ships lost per minute by cause) so one battle answers every gate.
  3. Fixes P1b (armada answer commitment), P1c F-a…F-d, and strike-target commitment if the 145834 log shows strike churn (`objectiveSwitch domain=strike` early count).
  4. EditMode scenario tests for each fix (no Play Mode); `EnemyAi` category once at the end.
  5. Ask the user for an AI-vs-AI spectator run instead of a played battle if the game supports it (`CoreGameUi.SetMode(spectator)` exists; verify a 4-AI skirmish setup).

- [ ] **Rename `Centre` → `Center` in code** (user 2026-12-05: old spelling mistake)
  - ~660 places in ~100 files: identifiers (`IsCentre`, `GetCentre`, `HostileArmada.Centre`, `EnemyWingRole.Centre`, …), locals, test names, comments, log text `kind=Centre`.
  - Rename-only commit (Change Safety). Before: commit the current AI work; wait until parallel sessions have no uncommitted edits in the touched files. Serena `rename_symbol` per symbol; grep `#else` and non-C# afterwards; check that `EnemyWingRole` is not persisted by name.

- [ ] **P2 Ally bugs** (independent of P1; files `TeamAiCooperation.cs`, `EnemyTeamRequestPlanner.cs`)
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
  - [ ] Ally strength counts only what can arrive: use `Strike.Center` travel time; skip a main force that retreats or recovers (audit C6). Behaviour change → own commit, after the bug fixes.
  - Tests: `TeamAiCooperationTests` (one test per bug, written first); category `EnemyAi`.

- [ ] **P2b Joint attack on the center** (proposal, user 2026-12-05; not implemented)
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

- [ ] **P3 Fleet as objective** (after P1; needs the user decision below before step 3)
  - [ ] Hunt target = a remembered fleet from `TeamAiPicture.Armadas`, not the nearest visible ship. Not visible → move to its last known centre; reached and empty → drop it.
  - [ ] Armada strength scaled by `IntelConfidence` for the hunt rating (today full strength until 240 s, audit I1). Do not change zone-defender ratings in this step.
  - [ ] Replace `&& captureObjective == null` (`:948`) with score competition between hunt and capture. Only after the two steps above, or hunts chase ships that left vision.
  - [ ] A zone group may answer a hostile fleet near it; armada response also when the fleet threatens no asset.
  - Tests: `HostileArmadaTrackerTests`, `EnemyDecisionStabilityTests`; category `EnemyAi`.

- [ ] **P4 Scale limits**: focus-fire caps and radii as ratios of fleet size/spread. Candidate technique: one threat map (grid of hostile strength, fading with sighting age) replacing the separate 1000/500 radii. Needs user decision.
- [ ] **P5 Phase-aware weights**: deferred. Decide after P1–P4 are measured; highest retuning risk.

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
- Reusable guidance: log-reading rule ("`attackMove` rows are ship-internal, AI orders are `issued` + `issuer=executor`") → `Tools/BattleAudit/README.md` → `Files` (added 2026-12-05).
