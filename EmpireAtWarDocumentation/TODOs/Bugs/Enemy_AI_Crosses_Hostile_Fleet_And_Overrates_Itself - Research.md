---
category: Bugs
status: todo
created: 2026-12-22
---
# Enemy AI Crosses the Hostile Fleet and Overrates Itself — Research

Plan: [[TODOs/Bugs/Enemy_AI_Crosses_Hostile_Fleet_And_Overrates_Itself]].

## Log
- Folder: `%USERPROFILE%/AppData/LocalLow/GolinSkyCompany/EmpireAtWar/BattleTelemetry`
- `Loading_20261222_182615_ai.csv` (19,386 rows), `Loading_20261222_182615_ai_orders.csv` (24,691 rows), `Battle_20261222_182621_map.csv`
- Source revision `e28a34671` (dirty). Map Bestine, Medium, seed 1029393157.
- Difficulty: UltraHard inferred (0.5 s decisions, retreat line 0.5).

## Setup
| Player | Side | Controller | Station |
|---|---|---|---|
| `Player0` | Empire, Team0 | Human | (2087 2190) |
| `Player2` | Empire, Team0 | AI | (-853 2903) |
| `Player1` | Rebellion, Team1 | AI | (-2087 -2190) |
| `Player3` | Rebellion, Team1 | AI | (853 -2903) |

## Timeline (fleet center, ships seen in the order log)
| Minute | Human + ally | `Player1` | `Player3` |
|---|---|---|---|
| 2–5 | 2–8 + 2–12 at center | 2–11, Hold / Raid / Retreat | 2–12, Hold |
| 6–9 | 15–20 + 14–16 near (-570 -200) | 10–16, Raid / Hold / Engage | 14–19, Raid / Retreat |
| 10–13 | 14–18 + 15–19 near (-500 -700) | 8–16, Engage / Raid / Retreat; minute 12: 9 lost | 15–16, Defend / Engage / Raid |
| 14–17 | 12–14 + 15–16 near (-150 -900) | 7–10, Defend | 10–17, Raid / Retreat; minute 14: 7 lost |
| 18–25 | 10–13 + 9–14 near (-600 -1650) | 5–16 at home, Defend / Engage | 7–15 at home, Defend |

- Enemy ships known to each Rebel AI: 25–33 from minute 7.
- `Player1` minute 12 → 13 → 14: center (-152 -1239) → (860 -1233) → (-236 -1539): east to its ally, then back west, both times past the hostile body.

## Losses by last ship order (main session)
| | `Player1` (65) | `Player3` (64) |
|---|---|---|
| `Attack` on a ship | 26 | 21 |
| `Attack` on a structure or squadron | 10 | 8 |
| `AttackMove` | 21 | 18 |
| `Retreat` (moving, not firing back as a group) | 7 | 15 |
| Other | 1 | 2 |

- By group state: `Player1` EngageLocal 22, DefendBase 16, Hold 8, RetreatValue 8, CaptureZone 6, Raid 4. `Player3` DefendBase 16, RetreatValue 15, Raid 12, EngageLocal 9, Hold 6, CaptureZone 5.
- Where: `Player1` 42 near its own zone, 10 center, 8 near `Player3`'s zone. `Player3` 40 near its own zone, 18 center.
- Subagent: 77 stationary, 27 on `Retreat`, 25 moving on other orders; 44 of 204 per-ship `Retreat` orders had ≥ 3 hostile ships within 900 u of the line, 16 of those ships died within 45 s.

## State switches, main group
| | `Player1` | `Player3` |
|---|---|---|
| Switches | 67 | 110 |
| Raid ↔ Engage | 8 | 23 |
| Engage → Defend (`defend` bypass) | 7 | 10 |
| Forced retreat (`losingFight` / `disengage`) | 6 | 12 |
| Median stay EngageLocal | 12.4 s | 8.2 s |
| Median stay RaidStructures | 27.8 s | 8.0 s |
| Median stay DefendBase | 23.8 s | 4.4 s |

- `stateSwitchHeld` rows: 17 each → the 8 s hold rarely blocks; it sets the flip period.
- AI orders: `issued` 2,360; `cancel` 2,062; `kept=engaged` 2,064; `kept=dwell` 730.

## Trade correction (derived)
- Method: `fleetRaw / visibleAdvantage` on `sample` and `decision` rows with `unseenInvestment=0`; median per 2 minutes.
- `Player3`: 1.00 (min 0–4), 0.78–0.99 (6–10), 2.00 (12), 1.65 (14), 1.96–2.00 (16–24).
- `Player1`: 1.00, 0.50–0.63 (4–6), 2.00 (10–12), 0.50–0.87 (14–24).
- `Player2` (ally AI): 2.00 from minute 6.
- Few rows per window (1–25).

## Local rating swings (`localRating`, `Player3` group 1)
| Time | Raw | Own / hostile units | Origin | At |
|---|---|---|---|---|
| 848.3 | 1.848 | 48 / 89 | fight | (486 -993) |
| 858.6 | 0.063 | 14 / 40 | death | (550 -396) |
| 882.8 | 1.288 | 47 / 92 | fight | (149 -1712) |
| 903.9 | 0.109 | 3 / 20 | death | (1123 -342) |
| 904.4 | 1.633 | 47 / 85 | fight | (638 -1774) |

- `death` origins sit 600–1,400 u from the body: ships die away from the group.

## Code read
- `EnemyGroupStateMachine`: forced entries (Retreat, then EngageLocal) → Defend bypass → latch → `MIN_STATE_SECONDS` 8 → best score + `HYSTERESIS` 0.05.
- `EnemyRetreatState.MustEnter`: `Disengage` (outmatched, `LocalRaw ≤ RetreatAdvantage`) or `LosingFight` (`raw < 1` and `raw × 2 ≤ startRaw`). `Execute` issues `IssueRetreat` to one shared anchor.
- `EnemyTradeLedger`: correction = actual / predicted exchange, clamp 0.5–2, fade 240 s, prior 5,000 credits.
- `CombatMatchup.Advantage` = √(own survival time / hostile survival time); ratios only.
- `UnitCombatProfileFactory`: hull DPS = hit DPS × `GetDamageMultiplier`; no structure scale.

## Compared with the Opus subagent
- Same on both: F1, F2, F5, churn numbers.
- Subagent only: real trade correction (F3, re-checked here), late losing-fight detection (F4, code re-checked), older-battle comparison, detour coverage.
- Main session only: per-minute fleet positions, state stay times, rating origin jumps, two AIs fighting separately (F6).
- Corrected: the main session first read `tradeCorrection=1.00` as real; it is a dropped telemetry field.
- Subagent scripts: `%TEMP%/claude/s/333882160573/scratchpad/opus` (session scratch, may be gone).

## Existing plans checked
| Plan | Overlap |
|---|---|
| [[TODOs/Bugs/Enemy_AI_Audit_Fixes]] | Telemetry drops `tradeCorrection` (open) → S0 |
| [[TODOs/Bugs/Enemy_AI_Battle_Review_2026-11-30]] | G6 transit through hostiles, N2 transit never fights back (open) → S3 |
| [[TODOs/Bugs/Enemy_AI_Support_Job_Cheap_Grade_Saving_And_Assault_Reset]] | F3 switches inside 8 s (open, "recount"); withdraw point fallback (open, log only); 60 s fight-start window |
| [[TODOs/Bugs/Enemy_AI_Decision_Churn_And_Fleet_Focus]] | F2 hostile fleet ignored; hopeless ally defense (open) → F6 |
| [[TODOs/Bugs/Enemy_AI_Battle_Review_2026-11-29]] | F6 capture gate under a local threat (done) → model for S1 |
| [[Review/Features/Enemy_AI_Hit_And_Run]] | `FindWithdrawPoint`, `IsCutOff`, `WITHDRAW_BLOCK_REACH` 500 |
