---
category: Bugs
status: todo
created: 2026-12-22
---
# Ship Overlap Fix Plan (combined)

> Merges [[TODOs/Bugs/Ship_Overlap_Fix_Plan_d8cb86ea]] (`X1–X6`) and [[TODOs/Bugs/Ship_Overlap_Fix_Plan_545483ad]] (`Q1–Q7`). Both stay as evidence; run only this plan. Steps here are `M1–M8`. Nothing built.
> Verified 2026-12-22 three ways: this session (source), Opus 5.6 subagent A (source), Opus 5.6 subagent B (telemetry recompute). No Unity tests, no Play Mode.

## Goal

- **User, 2026-12-22: ships must not overlap at all, dreadnoughts included.** Target → 0; the old gates (< 25 SIPP, < 15 height trial) are milestones only.
- Unit: pair-seconds of hull contact per 1,000 ship-seconds. 25 ≈ a ship spends 5 % of its life inside another hull; 15 ≈ 3 %; now 67.3 ≈ 13 %; height trial on 3.2–3.9 ≈ 0.7 %.
- No avoidance stops. Plan cost p95 ≤ 2 ms.

## Evidence Quality (new, changes both plans)

- Overlap per 1,000, 9 battles: 93.6 / 73.9 / 158.0 / 98.4 / 19.5 / 41.0 / 55.1 / 65.4 / 32.6; all 67.3. Recomputed by B: match.
- **At least 6 of the 9 battles are two loaded saves.** `212533`, `223401`, `233152`, `201709` start with the same ships (first row entity 876, Lucrehulk; pair 755/877 206 apart). `152829`, `163532` share a second save (first row entity 501).
  - "Dreadnoughts are 59–75 % of overlap in 4 of 9 battles" = one save played four times.
  - Restored ships skip landing reservation and clearance: `ShipMoveComponent.cs:319` (`_spawnPose.IsRestored`). A pair saved overlapping loads overlapping.
- Height separation was off in all nine (offset 0 in every contact row; `IsHeightSeparationEnabled` defaults false).
- Next measurement: fresh battles, not a reloaded save.

## Verified Causes (share of pair-seconds, 9 battles; categories overlap, do not add)

| # | Cause | Share | Source check | Data check |
|---|---|---|---|---|
| C1 | A ship had no safe timing (`Blocked`) when contact began, flies on by design | 65–73 % | confirmed | reproduced |
| C2 | Both ships ignore the map (14 types) | 41 %; 47 % without the `152829` wave | 14 assets confirmed | reproduced |
| C3 | Both standing | 32 %; 56 % of it is C2 pairs | — | reproduced |
| C4 | Ships on different base heights whose hull spans still overlap | 26 %; ~60 % of it is C2 pairs | 105 type pairs overlap (A) | reproduced |
| C5 | Contact going on after a map-ignoring ship noted a stop | ≤ 25 % (upper bound) | short-cut confirmed | reproduced |
| C6 | Mates of one order, same heading, off lanes | 25.5 %; ~15 % without the wave | Attack has no lanes | reproduced |
| C7 | Contact starting < 12 s after spawn | 12 % | landings do test hull boxes (A) | reproduced |
| C8 | Both already standing when contact begins (turn in place) | 10 % | turning ships do not plan (A) | reproduced |

- C1 detail: `Blocked` at the first contact tick, `Free` later. 71 % of Free+Free time lies in contacts that began `Blocked`. Reason: `ShipReservationTable.BuildBlocked` skips any hull the ship overlaps now (`ShipReservationTable.cs:143`, deliberate: lets it fly out). "The planner rates colliding pairs free" (545483ad issue 5) is a later symptom, not a missed detection.
- C5 code: `ShipNavigationService.CanStopAt` → `return true` (`:697`), `TryFindStopSpot` → `return false` (`:708`) for `IgnoresMapObstacles`. Their stop rows always log `clear=1`.
- C6 and d8cb86ea cause 5 (mass Attack order, `152829`) are the same overlap: 3,148 of 5,624 pair-seconds (not 2,965).

## Corrections To The Source Plans

- d8cb86ea "26 % of map-ignoring stops touch a hull vs 6 %": numbers right, reading weak. Those ships are in contact 23 % of their life (others 7.5 %); 273 of the 291 were already touching 1.2 s before the stop. The stop continues an overlap, it rarely starts one.
- d8cb86ea `arrived` 88 of 156 on a hull (56 % vs 23 % background): holds, the stronger evidence → M2.
- d8cb86ea cause 4 "start fleets spawn touching": wrong. Loaded save (above).
- d8cb86ea "62.8 overall" and "45.5 without the mass spawn": not reproducible (B gets ~60.4 and 28.8–30.5).
- d8cb86ea "Lucrehulk 1216 / 1227, 261 s": Secutor × Secutor.
- 545483ad issue 6 "standing overlap is not from refused stops": evidence void. `stop:enemyInRange` is logged only after `CanStopHere()` passed (`AttackMoveState.cs:215–223`) → can never show `clear=0`; map-ignoring ships always log `clear=1`.
- 545483ad issue 6 mechanism: confirmed in part. Stop gate compares navigation circles (`ShipDestinationRegistry.HasStopClearance` → `FormationLayout.HasClearance`), contact is measured on hull boxes. Circle < hull half-diagonal for wide hulls: Lucrehulk 174 vs 221, Victory 48 vs 54, Acclamator 47 vs 51. The gate also ignores a later-registered hull still flying (`:116`).
- 545483ad Q3 "space Attack points by hull": already done (`UnitOrderService.cs:193–199`, A). Real limits: the arc is squeezed into 120° (`ATTACK_ARC_HALF_DEGREES = 60`), ships hold on entering range and not at their slot, Attack sets no formation → no lanes.
- 545483ad Q4 "spawn spot must clear hull boxes": landings already do (`ShipSpawnClearance`, A). Gaps: restored saves, hulls that fly in later.
- 545483ad "both `Free` is the largest flying bucket in every battle": false for `152829`.
- 545483ad Q6 / d8cb86ea X6 "positions in `NearbyKey`" and "retry on a timer": more searches, no new option. Dropped.
- HS4 is partly built (A): a ship that stops while shifted keeps its offset. Missing: new shifts for standing ships, swept circle for a turning hull, save/restore.

## Decision

- **Chosen:** M1, M2 (stop and destination defects of the 14 map-ignoring types) → height separation H1–H4 → M3–M8 for what the trial leaves.
- **Why:** target 0 needs a second dimension for C1 (flying, no safe timing); height separation is the only measured cure. M1 and M2 are small and hold with or without it.
- **Expected:** not simulated. M1 + M2 act on C5 (≤ 25 %). Height on measured 3.2–3.9 per 1,000, not 0 → the rest goes to M3–M5.
- **Avoid:** tuning the speed search (G2–G4, rejected 2026-12-14); moving height tiers wholesale (`ShipHeightTierTests`, every ship of a tier moves).

## Implementation (one commit per step, compile once per step, tests on request)

1. **M1 Map-ignoring ships stop only on a free spot** (= X1; the stop half of G1, rejected 2026-12-14 → needs the user's yes).
   - Remove the `IgnoresMapObstacles` short-cut from `CanStopAt` and `TryFindStopSpot`; `IsPositionClear` unchanged; asteroids and stations stay ignored (`HasStopClearance` tests ships only).
   - Cap the search reach: 6 rings × navigation radius = Lucrehulk 1,044, Malevolence 1,722 units; no map clamp today.
   - Circle gate refuses free stops for long thin hulls (Invincible: radius 107, half-width 20, A) → do M3 for these ships in the same step or right after.
   - Verify: `ShipNavigationServiceTests` (refused on a hull, spot ahead, obstacles still ignored), `ShipPursuitTests`.
2. **M2 Destination test uses the whole own hull** (= X2).
   - `IsOnAnotherHull`: own `ShipHullBox` at the destination against the other box (`ShipHullBox.Overlaps`), not a point padded by `HullHalfWidth`.
   - Heading: exact in `PullBackOffHulls` (origin → destination); approximate in `TowardOverSlots` (route is built after the check).
   - Does not cover the later turn toward a target (C8).
   - Verify: a 254 × 71 hull sent beside a parked hull ends clear; short hulls keep today's result.
3. **M3 Stop gate on hull boxes** (from Q5; after M1 so the log tells the truth for all types).
   - First telemetry on a both-standing contact tick: both stop reasons, `clear`, yaw rate, gate verdict.
   - Then: box test in `HasStopClearance` for the standing hull, and decide the later-registered flying hull rule (`:116`).
4. **M4 Group Attack approach** (replaces Q3 and the lanes half of X6; C6).
   - Trace `UnitOrderService` Attack slots: second rank or wider arc when the 120° arc is full; ships fly to their slot instead of holding on entering range (`AttackTargetState.UpdateMoveState`).
   - Lanes for Attack need a formation point and form only when the group path bends (`ShipGroupLane`).
   - Check: `152829` wave → no mate pair closer than the sum of half-widths at the hold point.
5. **M5 Loaded saves** (replaces X5, Q4; C7 in part).
   - Find how pair 755/877 came to overlap before the save (not known).
   - Decide: separate overlapping hulls on restore, or leave it to the height offset saved by HS4. Idle ships never move on their own → no planar fix for a standing pair.
6. **M6 Plan cost** (= Q6 without the key change). Profile a `152829`-size wave (62 ships, 9.1 ms average, 247 ticks > 10 ms); spread first-tick searches over ticks. Target p95 ≤ 2 ms at 90 planning ships.
7. **M7 Tier gaps, data only** (= Q2, narrowed). Fix only pairs ~5 units deep: Lucrehulk × Invincible 5.2, Acclamator × Victory 2.9 / Victory II 5.1. Malevolence (26.5), Arquitens (9.9), Pelta (8.5, fully inside) stay for the height trial. Check `ShipHeightTierTests` first.
8. **M8 Housekeeping** (= Q7). Stale "with aging" comment (`ShipAvoidanceCoordinator.cs:515`); mark rejected items in the SIPP plan; ask before splitting the 880-line coordinator.

## Height Separation (X3, X4, Q1): resumed by the user 2026-12-22

- Paused and resumed the same day ("Resume height trial"): required for target 0. Owner note: [[TODOs/Features/Ship_Height_Separation]].
- Trial so far (Editor spectator): 3.9 / 3.2 on vs 39.8 off; plan cost p95 3.09 / 4.25 ms fails. Details: [[TODOs/Bugs/Ship_Overlap_Fix_Plan_545483ad]] → `Height Trial 2026-12-22`.
- Order: after M1 and M2 (small, hold either way), before M3–M8.

1. **H1 Cost of the height pass** (= X4 first half). `MeasureConflicts` runs over all ships per yielding ship. `ShipPlanningGrid` filters by overlapping height span, but the pass must see ships at other heights → span-free neighbour query. Target p95 ≤ 2 ms.
2. **H2 Standing ships** (= X3, rest of HS4). New shifts for standing ships (`CanYield = entry.Plans` today), swept circle for a turning hull (covers C8), save and restore the offset (covers M5's standing pairs).
3. **H3 Trial on a player build** (HS5; user 2026-12-22: Editor spectator runs are not precise enough). The scenario runner is Editor-only → first a way to run the same line-ups and write telemetry in a development build. Add one dreadnought-heavy line-up (Lucrehulk, Malevolence, Secutor) and fresh battles, no reloaded saves.
4. **H4 Decide** (HS6): on by default; user looks at 150–360 unit slides of the largest hulls and ships off base > 120 s.

## Built 2026-12-22 (user: "do all the plan", Opus 5.6 subagents in three waves)

- Verification: `unity recompile` 0 errors after each wave. EditMode after wave 3: `Navigation` 590/590, `BattleInput` 515/515, `Core` 177/177, `Composition` 52/52; after wave 2 also `GameFlow` 271/271, `Map` 158/158. No Play Mode. No battle measured yet.

### What changed against the plan

- **M4 revised.** Trace: the `152829` wave overlapped en route (ships still 2,960–3,360 units from the target, 0 hold events). Cause: routes ignore flying mates (`CollectShipBlockers`, `ShipRerouteWatch`, rule T0) → mates funnel round the same corner and merge. Off-lane mates in the other 8 battles: AttackMove 3,655, Attack 912, Retreat 455, Guard 242 pair-s.
  - Built: a mate with a route is a route blocker unless both fly group lanes; a mate ahead flying the same way (≤ 30°, equal or higher speed) counts only if hulls would touch; mates predicted at route speed. Attack orders note a formation (standoff points, centroid as point); none when slots are closer than hull radii or behind the target.
  - Reverses T0 "mates are no obstacles". Arc width and hold point: not changed (1.8 % of that overlap).
  - Limit: a 62-ship wave squeezed into the 120° arc probably still gets no lanes. AttackMove with explicit destinations gets no formation.
- **M5.** Pair 755/877 are enemies that fly apart after 28–168 s; overlap present at load = 3.7 % of contact. No position nudge at load.
- **M7 full, corrected values** (tier field → height): `deep` −445 → −395, `lowest` −315 → −265, `lowMid` −123 → −73, `mid` −69 → −19, `highMid` −18 → 32, `high` 18 → 68, `highest` 59 → 109; `low` unchanged −154. Adjacent gaps ≥ 2 units.
  - 24 pairs left: Viscount Dreadnought (11), Diamond (7), Wavecrest (5), Executor × Mandator. Allow-list in `ShipHeightTierTests`, only shrinks.
  - Side effects: stations sit at −40, not on a tier → NebulonB and Endurance fly over Separatist stations; Resurgent, MC80 Independence, Secutor pass under Rebellion ones; Heavy Dreadnought and Lupus go around Empire ones. Gap under Victory II for squadrons 6.3 → 0.3.
- **H2 rule change.** The smaller hull always yields, flying or standing (was: flying yields to standing). Equal hulls → lower entity id. Anchored and ion-disabled ships keep their height. Turning in place (≥ 1°/s) = circle of the half-diagonal.
- **H2 reversed 2026-12-22 (`9e546e595`), user in-game check failed.** Seen: idle ships slide up and down; a shift looks like a lift. Rule now: only flying ships yield (`CanYield = climbRate > 0 && State.IsFlying`); a standing ship keeps the height it has and returns once it flies.
  - Dive path: `ShipMoveModel.DiveRate` = clamp(`DIVE_SLOPE` 0.25 × speed, 0.25 × `ClimbRate`, `ClimbRate`); step × (current speed ÷ speed) → 0 while standing. Separation plans with `DiveRate`, so the look-ahead is longer.
  - Visual: `ShipHullBank` pitches the hull body along the measured flight path (max 20°, smooth 1 s); clients too.
  - Not measured: contact totals with the slower dive; saved standing overlaps stay overlapped; a ship that stops shifted stays shifted.
  - Tests passed: `ShipMoveModelTests` 15, `ShipAvoidanceScenarioTests` 11, `ShipBlockerRouteTests` 11, `UnitSaveTests` 11, `ShipHeightSeparationTests` 31.
- **M3.** `HasStopClearance`: own hull box + `STOP_HULL_MARGIN` 10 against boxes where ships stand and at active slots; pending slots and unknown headings = half-diagonal circle. `fliesOn` rule kept. Move-order slots (`HasClearance`) still use circles.
- **M1.** `MAX_STOP_SPOT_REACH` 800; ring step = min(radius, 800 ÷ 6); spots stay inside the map.
- **M6.** `MAX_SEARCHES_PER_TICK` 10, longest owed first; a waiting ship keeps its plan or flies free; CSV columns `searches`, `searchesOwed`. Estimate ~3.5 ms per tick at 80 ships in the Editor (was ~10): above the 2 ms target.
- **H3.** Runner logic moved to `Composition/DevBattles`; Editor `ScenarioRunner.cs` wraps it. Player args `--eaw-scenario <json> --eaw-out <dir>`. `run_player.sh`, `dreadnoughts.json`. Recipe: `Tools/BattleAudit/README.md` → `Player-build trial`.

### Trial on the player build, 2026-12-22 (development build of `7b38cef01`, all steps in)

- Runs: `Logs/BattleScenarios/h3a_dreadnoughts_*`, `h3b_scenarios_*`, `h3b_spectator_*`; one run each, off and on. Reference from the same morning before this work (`ee80e3af0`, Editor): `hs5_spectator_off1`, `hs5_spectator_on1`.

| Battle | Toggle | Pair-seconds | Per 1,000 | Plan cost p50 / p95 / p99 / max ms |
|---|---|---|---|---|
| Spectator, seed −1914649481, before (Editor) | off | 2,235.5 | 39.8 | 0.57 / 1.88 / 3.30 / 10.3 |
| Spectator, after (player) | off | 1,763.2 | 27.4 | 0.23 / 0.99 / 1.70 / 66.3 |
| Spectator, before (Editor) | on | 218.0 | 3.9 | 1.41 / 3.09 / 4.21 / 40.8 |
| Spectator, after (player) | on | **36.2** | **0.7** | 0.26 / 0.73 / 1.45 / 132.7 |
| Scripted S1–S9 (13 ships), after | off | 598.5 battle, 224.8 in steps | 29.7 | 0.09 / 0.54 / 1.21 / 9.9 |
| Scripted S1–S9, after | on | 2.7 battle, 1.0 in steps | 0.1 | 0.20 / 0.61 / 1.06 / 8.0 |
| Dreadnoughts (6 ships), after | off | 10.9 | 1.1 | 0.02 / 0.06 / 0.09 / 2.8 |
| Dreadnoughts, after | on | 2.9 | 0.3 | 0.07 / 0.11 / 0.17 / 1.9 |

- Gate with the toggle on: spectator < 15 ✓ (0.7), scripted steps < 20 ✓ (1.0), plan cost p95 ≤ 2 ms ✓ (0.73), unresolved < 10 % ✓ (5.3 %; scripted 0 %). Target 0: not reached (36 pair-seconds left in 1,300 s; 37 episodes).
- Spectator on, height pass: 286 assignments, 16 late, 16 no free side; shift median 35, p90 58, max 129; 18 shifts off base > 30 s, longest 256 s.
- Before/after differs in build type (Editor vs player) and, for plan cost, in machine load → the plan-cost drop is not all from H1/M6.
- Single-tick spikes: 66 ms (off) and 133 ms (on). Not traced.
- Search cap: up to 24–27 ships owed a search in one tick in the spectator battles.

**Open: scripted line-ups with the toggle off got worse.** Steps total 224.8 vs 33.8 / 49.7 on 2026-12-15 (Editor).
- Mostly mates of one group; Tector 97 is in nearly every worst pair. S2 straight 14.1 (was 0), S3 behind asteroids 72.5 (22.5 / 29.9), S8 churn 75.2 (0).
- Not a clean comparison: the 2026-12-15 runs predate `ee38b16c0` (group move packs slots by each unit's size → destinations visibly closer); Editor vs player; runner rewritten.
- Suspects: tighter slots (`ee38b16c0`), M4 (mates as route blockers), runner or build. No toggle-off scripted run exists between `ee38b16c0` and today's work.
- Next: one scripted toggle-off run on a build without `8bec80c36` (M4) to split the suspects.

**Trial tooling faults**
- The player hangs or crashes in its own shutdown after the battle is written (exit 139, or a window "not responding"). `run_player.sh` now ends it 30 s after the shutdown line; the manifest decides the result.
- A development build streams a raw Profiler log per battle: 21–42 GB. First run filled drive C (4 GB free, 81 GB deleted with the user's yes). Now `EAW_CAPTURE_DIR` (`7b38cef01`), set to `D:\EawCaptures` on the user's PC; 119 GB there from this trial.

### Scripted scenario sets in the Editor, 2026-12-22 (user: check in the Editor with dozens of scenarios, not exe builds)

- User directions: all ships attack a station; ships crossing routes; a ship moving behind a forward-facing ship; the same with the idle ship then moving across; more common and edge cases.
- Files (`Tools/BattleAudit/Scenarios`, commit `156f337fa`): `attack.json` (P0 + A1–A11), `crossing.json` (C01–C15), `standing.json` (T1–T14); 40 steps beside `scenarios.json` (9) and `dreadnoughts.json` (6).
- Runner: order kinds `attack` (`target` `enemyStation` or `G3:0`), `stop`; groups with `owner` (enemy-owned idle ships, moved by `IUnitOrderService.IssueWaypointMove`); comma-joined `ships`; step `minSeconds` / `maxSeconds`. Scenario ships and stations take no damage (`CombatStatModifier` damage × 0).
- Runs: `Logs/BattleScenarios/e1_<set>_<off|on>`, one each, Editor, map seed 1618723564.

| Set | Steps total off | Steps total on | Battle total off / on (per 1,000) | Plan cost p95 off / on, ms |
|---|---|---|---|---|
| standing | 178.5 | 1.7 | 1,121.6 / 1.7 (55.2 / 0.09) | 0.57 / 0.78 |
| crossing | 510.7 | 0.2 | 964.3 / 5.0 (32.0 / 0.17) | 0.81 / 0.95 |
| attack | 530.1 | 0.2 | 2,641.1 / 34.8 (61.3 / 0.82) | 0.93 / 1.20 |

- Toggle off, clean steps (0): T1, T2 (user's two cases), T3, T6, T7; C03, C08, C09, C12, C13, C15; A1, A2, A6–A9.
- Toggle off, worst steps: P0 transit 353.7 (ISDII / Chimaera 181), C14 same corner opposite ways 163.4, C04 groups 90° 116.5, A10 station one side 95.8, C06 column × column 75.7, C01 corridor head-on 61.6, T9 five to one point 37.4, A4 behind own line 32.6, A5 crossing traffic 31.3, T14 dreadnoughts park beside 28.0.
- Toggle on, steps with contact left: T10 leader stops 0.8, T5 through standing ship 0.4, T12 columns nose to tail 0.4, C10 overtaking 0.2, A10 station one side 0.2. Attack battle outside steps: 34.6 pair-seconds (line-up flights; not traced).
- Run health: no skipped orders. Line-ups not all in place at the step start: C06 (both), C01 (on), P0, A4, A5, A8, A10 (both) → those starts differ between runs. Steps ended by the time cap: crossing 1, attack 3–4.
- One run each: single samples.

### Risks to watch in the trial

- M3: ships stop closer together → a 90° turn to face a target can sweep the neighbour (C8) while height separation is off.
- H2: a small standing ship with no free side stays overlapped (`noSide` rows).
- M4: wider group routes, more rebuilds, up to 61 more moving blockers per plan.
- M6: after a mass order the last ships fly unplanned up to ~1.6 s.
- Online client joining while ships are shifted; loading a save taken mid-shift: not tested in a battle.

### User looks in game

- Top tier (corvettes, NebulonB, Arquitens) +29; Malevolence tier −54; Lucrehulk tier −24; fighters under Victory II and Munificent.
- Dreadnoughts stopping beside other ships; idle ships sliding in height as larger ships pass (toggle on); neighbours of a turning dreadnought.

## Needs A User Decision

- M1: approved 2026-12-22 ("dreadnoughts and other ships must have no contact issues"). Share it can touch: ≤ 25 %.
- Height trial: resumed 2026-12-22 (target 0 is out of reach with M1–M7 alone: C1 = 65–73 %).

## Not Verified

- Gain of any step: none simulated.
- A's claims not rechecked by this session: Attack slot sizing lines, `ShipSpawnClearance`, Invincible radius, 105 overlapping tier pairs, Praetor/Rothana collider ≈ ⅔ of the baked hull.
- Which of `211719`, `213556`, `143100` are fresh battles.

## TODO

- [x] User decides M1 and the gate (2026-12-22: M1 approved, target 0)
- [x] User decides: resume the height trial (2026-12-22: resumed)
- [x] M1 stop gate for map-ignoring ships, capped reach (`553e5fb8b`)
- [x] M2 destination test with the own hull box (`553e5fb8b`)
- [x] H1 height pass cost: built (`85203bfac`); in-game p95 not measured
- [x] H2 standing ships: new shifts, turning hull, save/restore (`5d77d778d`); standing shifts removed again in `9e546e595`
- [x] User in-game look at the dive: passed 2026-12-22 ("i don't see an issues"), Editor match `Loading_20261222_210521`
  - Contact: 11.5 pair-s per 1,000 ship-s (831 pair-s, 80 pairs, 107 episodes); 59.1 % both standing, 21.6 % both flying
  - Height: 226 assignments, 8.8 % late, 8.1 % no side; shift median 46, max 160.8; standing ships with a height change between samples: 0
  - Plan time: p50 0.96 ms, p99 3.2 ms, max 129 ms (one tick)
  - `Editor.log`: no exception from game code
- [ ] Editor scenario rerun (standing, crossing, attack) with the dive: contact totals not measured
- [x] H3 runner for development builds (`9ea835ffb`)
- [x] H3 trial battles on the player build, off vs on (2026-12-22: gate passed with the toggle on; one run each)
- [x] Scripted scenario sets (attack, crossing, standing; 40 steps) written and run in the Editor, off and on (2026-12-22)
- [x] H4 height separation on by default (user, 2026-12-22 "then do it"; `ShipAvoidanceCoordinator.IsHeightSeparationEnabled = true`, cheat toggle starts on). Tests after: `Navigation` 590/590, `Abilities` 329/329, `Composition` 52/52, `Ships` 722/723
- [x] `ProcursatorShipTests.AllWeaponsAndSystems_AreUniqueTargetableAndHaveHealth` (`Ships`): stale since `ade637e3e` (2026-12-19, structure damage scale 0.2 on hard points); test now reads `GetStructureDamageScale`; fixture 5/5
- [ ] User looks in game with height separation on (slides, idle ships sliding, online client, save mid-shift)
- [ ] Attack set: line-ups that do not settle (P0, A4, A5, A8, A10); contact outside steps with the toggle on (34.6)
- [ ] Toggle off: worst steps listed in `Scripted scenario sets` (corner funnel C14, group crossings C04 / C06, station attack A10)
- [ ] Scripted line-ups with the toggle off: 224.8 vs 33.8 / 49.7; split suspects (`ee38b16c0`, M4, runner)
- [ ] Trace single-tick plan spikes (66 and 133 ms)
- [x] M3 stop gate on hull boxes (`405afe222`); standing-contact telemetry not added
- [x] M4 revised: mates route around each other; Attack formation (`8bec80c36`)
- [x] M5 no planar resolve: offset restored from saved Y, H2 separates loaded pairs (`5d77d778d`)
- [x] M6 search cap 10 per tick (`f7fa2ee6b`); tune on the player build
- [x] M7 full tier change, 105 → 24 pairs (`2424b00d9`); user look
- [x] M8 stale comments (`85203bfac`, `405afe222`); SIPP plan TODO clean-up and coordinator split not done
- [ ] User looks in game (list in `Built 2026-12-22`)
