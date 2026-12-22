---
category: Bugs
status: superseded
created: 2026-12-22
agent: 545483ad
superseded_by: TODOs/Bugs/Ship_Overlap_Fix_Plan
---
# Ship Overlap Fix Plan (agent 545483ad)

> **Superseded 2026-12-22** by [[TODOs/Bugs/Ship_Overlap_Fix_Plan]] (combined, verified). Kept as evidence and for the `Height Trial 2026-12-22` record; corrections to this note are listed there.

> One agent session's audit and proposal, 2026-12-22. Another agent got the same prompt: its plan is a separate note. Steps here are labelled `Q1…Q7` to avoid a clash. Nothing built, no Unity tests run, no Play Mode.

## Goal

- Find what is wrong in [[TODOs/Features/Ship_Speed_Planning_SIPP]] as built, from the battles played after the last navigation commit (`913818a30`, 2026-12-16 22:24).
- Overlap under 25 pair-seconds per 1,000 ship-seconds; plan cost p95 ≤ 2 ms.

## Evidence

- Logs: `%USERPROFILE%/AppData/LocalLow/GolinSkyCompany/EmpireAtWar/BattleTelemetry/Loading_<id>_*`.
- Tool: `Tools/BattleAudit/ship_hull_overlap.py` (exact contact log) + a session script (scratch, not in the repository).
- No battle has a `_avoidance_height.csv`, and every contact row has offset 0 → **height separation was off in all of them** (cheat toggle, default off).

| Battle | Length | Overlap per 1,000 | Both flying / one / both standing | Other-height share | planMs p95 / p99 / max |
|---|---|---|---|---|---|
| `20261216_223401` | 1,108 s | 73.9 | 42 / 33 / 25 % | 46 % | 3.07 / 6.64 / 21.9 |
| `20261216_233152` | 1,009 s | 158.0 | 33 / 32 / 35 % | 30 % | 2.27 / 6.18 / 23.7 |
| `20261217_201709` | 1,260 s | 98.4 | 22 / 36 / 42 % | 40 % | 2.24 / 7.31 / 31.9 |
| `20261217_213556` | 1,724 s | 41.0 | 39 / 31 / 30 % | 4 % | 1.57 / 3.01 / 7.9 |
| `20261219_143100` | 1,014 s | 55.1 | 38 / 19 / 43 % | 25 % | 3.43 / 5.99 / 15.8 |
| `20261219_152829` | 1,423 s | 65.4 | 67 / 9 / 23 % | 12 % | 5.07 / 15.54 / 25.8 |
| `20261219_163532` | 571 s | 32.6 | 38 / 18 / 44 % | 23 % | 2.23 / 3.20 / 20.3 |

- Reference: 36.7–45.5 per 1,000 on 2026-12-15 (toggle off); 2.8 and 7.6 with the toggle on (same seed).
- No battle meets the overlap target. One of seven meets the plan-cost target.

## Issues

1. **The measured fix is not in play.** Height separation (HS3) cut contact 39.0 → 7.6 / 2.8 per 1,000 on 2026-12-15, then stopped at HS3: default off, HS4–HS6 open. All seven battles ran on the speed planner alone.
2. **Neighbouring height tiers overlap.** Contact between ships on different base heights is 23–46 % of contact in five battles (7 % on 2026-12-15).
   - Pairs: Lucrehulk (−241) × Malevolence (−341) 50–680 s per battle; Lucrehulk × Invincible (−154) 22–644 s; Lucrehulk × DHOmni 525 s; Acclamator (65) × Victory (38) 114–484 s; Acclamator × Arquitens (80) 297 s; Acclamator × Pelta 105 s.
   - Not traced: span depth per pair (hull bottom/top against the tier gap in `ShipHeightTiersData`).
3. **Columns of one order overlap the whole flight.** `152829`: mates off lanes, same heading, equal speed = 2,824 s of 5,624 (50 %). `143100`: 455 s (15 %).
   - Wave at 1,332–1,339 s: Player0, one Attack order, routes 3,700–4,500 long. Destinations 120–140 apart for capital hulls (Resolute × VenatorII, Imperator × Tector, Victory × Victory): each pair overlaps 105–118 s.
   - Known mechanism: `ShipReservationTable.BuildBlocked` skips hulls that overlap now → an overlapped pair never separates. T7 lanes do not cover Attack on a target.
   - Not traced: where group Attack approach points are spaced (move slots got per-unit sizes in `ee38b16c0`).
4. **Spawned touching.** Episodes that start < 15 s after either ship spawned: 8–21 % of contact (883 s in `201709`, 981 s in `152829`). Open item of the SIPP plan, never fixed.
5. **The planner rates half the colliding pairs free.** Both ships `Free` is the largest flying bucket in every battle (172–817 s; 22–47 % of both-flying contact). Hold rows: 74–85 % are repeats without a new search (O1 `NearbyKey` has no positions).
6. **Standing overlap is not from refused stops.** Both standing = 23–44 % of contact, but stop rows with `clear=0` are only 1–9 % (`enter:hold` 49 of 1,059; `stop:enemyInRange` 0 of 782). The stop gate says clear while hull boxes overlap.
   - Last rows of the pair at such contact: `attackMove`, `facing`, `turn`, `kept`. Likely, not verified: turn in place after the stop sweeps the neighbour; clearance by navigation circle against hull-box contact.
7. **Dreadnought-class hulls.** In the three dreadnought-heavy battles (`223401`, `233152`, `201709`) 76–84 % of contact involves one (type list assumed by the session, not read from `IgnoresMapObstacles`). Longest pairs: Lucrehulk × Lucrehulk 249–272 s, Secutor × Secutor 269 s, enemy Mandator × Mandator 136 s. G1 (destination and stop clearance for them) was rejected 2026-12-14 and never built.
8. **Plan cost over the gate.** p95 2.2–5.1 ms in six of seven battles. `152829`: 247 ticks > 10 ms, up to 92 planning ships; first tick 19.5 ms.
9. **Turning.** `turn:reverse` 254–376 rows per battle; plans with a pivot 4–31 % (958 of 3,106 in `223401`); `preserve=1` rebuilds 51–61 % of plans. Owner: route follower and attack-move legs, not the planner.
10. **Housekeeping.**
    - `ShipAvoidanceCoordinator.ComparePriority` comment still says "with aging" (removed in `346be5935`).
    - `ShipAvoidanceCoordinator` is 880 lines (rule: evaluate at 200).
    - SIPP plan: F5b, G1–G4, PB1–PB5 still listed open although rejected or void; Rules 5–6 stale.
    - Tests written for F1–F5 and HS1–HS3 have no recorded run.

## Fix Plan (order = measured gain ÷ size)

1. **Q1 Finish the height trial** (issues 1, 5; largest measured gain). Owner note: [[TODOs/Features/Ship_Height_Separation]].
   - HS4 (standing ships keep an offset, save/restore), then HS5 on the gate, then default on.
   - Needs the user's go for trial battles (Play Mode) or a user battle with the cheat toggle on.
2. **Q2 Tier overlap** (issue 2). Check first: per type pair, span depth from hull bottom/top and tier height.
   - Depth small against the tier gap → move the tier in `ShipHeightTiersData` (data only).
   - Depth large (thick hulls) → leave to Q1; add the pairs to the HS5 report.
   - Test: adjacent-tier span depth per type pair stays under a limit read from the data, no pinned heights.
3. **Q3 Group Attack spacing** (issue 3). Trace the approach-point picker for a group Attack; space points by each unit's own hull (as `ee38b16c0` did for Move). Check: `152829` wave replay → no mate pair closer than the sum of half-widths at the destination.
   - Not proposed: slowing the rear ship (G2, rejected).
4. **Q4 Spawn spacing** (issue 4). Trace the spawn point picker for reinforcement waves; a spawn spot must clear standing and arriving hull boxes. Check: contact in the first 15 s after spawn → 0.
5. **Q5 Standing overlap** (issue 6). Telemetry first: on a both-standing contact tick log both stop reasons, `clear`, yaw rate, and the registry verdict for each pose. Then fix what it shows (hull-box clearance at stops, or facing turns that sweep a neighbour).
6. **Q6 Plan cost** (issue 8). Profile `152829`-size waves with the `ShipAvoidanceCoordinator` markers. Candidates: spread first-tick searches over ticks; add positions (coarse cell) to `NearbyKey` so a repeat ends when ships close in. Target p95 ≤ 2 ms at 90 planning ships.
7. **Q7 Housekeeping** (issue 10). Fix the stale comment; mark rejected items in the SIPP plan's TODO; run `Navigation`, `Ships`, `BattleInput` once on user request; ask before splitting the coordinator.

## Needs A User Decision

- Q1: go for the height trial battles, or play one battle with the toggle on.
- Issue 7: dreadnought destinations and stops stay as they are (G1 rejected) unless reopened.
- Issue 9: turning is outside this plan; open its own plan if wanted.

## Not Verified

- Type list for "dreadnought-class" (issue 7).
- Causes in issues 2, 3, 4 and 6 beyond the log numbers: marked "not traced".
- Battles differ in fleets and seeds: compare rates, not totals.

## TODO

- [ ] Q1 height trial: partial run 2026-12-22 (spectator 3.9 / 3.2 on vs 39.8 off; plan cost p95 fails). **Skipped for now by the user**; resume on the user's word, measured on a player build
- [ ] Q2 tier span depth check → data change or hand to Q1
- [ ] Q3 group Attack approach-point spacing
- [ ] Q4 spawn spacing
- [ ] Q5 standing-contact telemetry, then fix
- [ ] Q6 plan cost profile and fix
- [ ] Q7 housekeeping


## Height Trial 2026-12-22 (Q1, partial, paused by the user)

- Run by an Opus subagent on user request; Play Mode authorized for this run. The user stopped it during the 4th battle.
- **User decision 2026-12-22: skip for now.** Reason: spectator matches in the Editor are less precise than player builds. Resume only on the user's word.
- **Resumed by the user later on 2026-12-22** (target: no overlap). Steps H1–H4 in [[TODOs/Bugs/Ship_Overlap_Fix_Plan]]; measure on a player build.
- Source `ee80e3af0`. No game code changed, no Unity tests run. Numbers are the subagent's; not rechecked by the session.

### Runs

- Done: spectator on ×2, spectator off ×1 (seed −1914649481, 4 `AiUltraHard`, ~1,330 game s).
- Partial: scripted on #1 (seed 1618723564; S1–S5, P1, P2 done; S6 cut; S7–S9 not run).
- Not run: spectator off #2, scripted on #2–#3, scripted off #1–#3 (~50 min).

### Spectator

| Value | On `20261222_110003` | On `20261222_110621` | Off `20261222_111229` |
|---|---|---|---|
| Ship-seconds | 56,180 | 62,701 | 56,184 |
| Contact pair-seconds | 218.0 | 203.1 | 2,235.5 |
| Per 1,000 ship-seconds | **3.9** | **3.2** | **39.8** |
| Both flying / one flying / both standing | 35.1 / 48.3 / 134.6 | 33.4 / 50.5 / 119.1 | 624.1 / 967.1 / 644.4 |
| Different base heights, pair-seconds | 21.1 | 23.9 | 77.8 |
| Episodes, median length | 86, 0.77 s | 91, 0.78 s | 246, 4.58 s |
| `planMs` p50 / p95 / p99 / max | 1.41 / 3.09 / 4.21 / 40.79 | 1.27 / 4.25 / 5.81 / 13.16 | 0.57 / 1.88 / 3.30 / 10.30 |
| Assignments (late share) | 266 (14.7 %) | 311 (12.2 %) | – |
| Unresolved (`noSide`) | 4.3 % | 5.2 % | – |
| Shift median / p90 / max | 24.6 / 68.0 / 180.4 | 25.4 / 62.1 / 215.2 | – |
| Largest shift with `extended` rows | 360.7 | 238.9 | – |
| Off base median / p90 / max | 4.2 / 19.4 / 154 s | 5.5 / 21.6 / 284 s | – |
| Released shifts off base > 30 s | 14 | 19 | – |

### Scripted on #1 (partial, `20261222_111839`)

- Pair-seconds: S1 0, S2 0, S3 0, S4 crossing 0, S5 head-on 0.6, P1 0.2, P2 0. S1–S5 total 0.6 (toggle off on 2026-12-15: 33.8 and 49.7 for S1–S9, all in S1–S5).
- 29 assignments, 0 late, 0 unresolved. `planMs` 0.42 / 0.98 / 1.73 / 17.25.
- S3's line-up was not in place within 150 s → its start differs from the baseline. S4 has no line-up of its own.

### Gate

| Row | On | Off | Result |
|---|---|---|---|
| Spectator < 15 per 1,000 | 3.9, 3.2 | 39.8 | pass |
| Scripted total < 20 pair-seconds | 0.6 (S1–S5 only) | not run | not decided |
| Different-height contact not higher | 21.1, 23.9 | 77.8 | pass (one off run) |
| Plan cost p95 ≤ 2 ms | 3.09, 4.25 | 1.88 | **fail** |
| Unresolved < 10 % | 4.3 %, 5.2 % | – | pass |
| Avoidance stops, arrival time | not measurable from the logs | – | not decided |

- Plan-cost caveat: a second Unity Editor (another project) was open and building a player during the runs; its load was not measured. The 2026-12-15 toggle-on runs also failed (3.90 and 4.57 ms).

### Looked Wrong

- Shifts > 150 units: DHOmni −180 then −361 (partner Tector), Tector −267 and −215, Devastator +217, Dauntless +175, Diamond +165 / −168 / −178, Munificent −151 then −239.
- Off base > 120 s: AcclamatorAssault 154 s, Resolute 284 s; scripted Tector 133 s, ISDII 153 s.
- Shifts with no release row at the end: 2 and 5; most ships' order logs end within ~20 s (probably destroyed; guess).
- Unrelated: `MissingReferenceException` at `EnemyDefenseOrders.cs:116` (`ExecuteDefense` reads a destroyed Transform), once in on #1.
- Console buffer (2,000 entries) filled in three runs → early errors may be missing.

### Corrections For [[TODOs/Features/Ship_Height_Separation]]

- Its first-look row "Between different base heights" (380 / 128 / 100) is by live height: `ship_hull_overlap.py` compares `yA` and `yB` with the offset included. By base height: 379.8 / 28.3 / 60.6. Gate result unchanged.
- The tool's shift max leaves out `extended` rows: `Loading_20261215_192536` largest shift is 388, not 259.

### Files

- Added: `Tools/BattleAudit/Scenarios/scenarios_height.json` (`scenarios.json` + `battle.heightSeparation`; uncommitted).
- Run outputs: `Logs/BattleScenarios/hs5_*` (gitignored).

### To Resume (user's word only)

- Measure on a player build, not Editor spectator runs (user, 2026-12-22). The runner is Editor-only today → needs a way to run the same line-ups and write the telemetry in a development build.
- Left of the Editor set: scripted on ×3, scripted off ×3, spectator off ×1; close other Editors for a clean plan cost.
