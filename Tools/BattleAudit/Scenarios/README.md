# Battle Scenarios

Repeatable scripted battles for ship avoidance telemetry. Each ship starts every scenario from a fixed line-up, so two runs start from the same geometry.

## Rules

- Agents need the user's go for every Play Mode run.
- The battle steps live in `Assets/Scripts/Composition/DevBattles` (Editor and development players only; compiled out of release builds). The files here drive them.
- Never edit a file here while `run_battle.sh` or `run_player.sh` runs.
- The runner freezes the enemy AI at runtime: `EnemyAiScheduler.UpdateState(BattleState.Paused)` after spawn and before every line-up and scenario (`battle.freezeEnemyAi`).
- Game speed: 4x through `BattleOrchestrator.ToggleSpeedUp()` (HUD toggle); never `Time.timeScale`.

## Files

- `run_battle.sh` — driver: preconditions → Play Mode → battle → line-ups and scenarios → `Finish` → leaves Play Mode.
- `run_player.sh` — the same battles in a built development player, height separation off and on; see `../README.md` → `Player-build trial`.
- `ScenarioRunner.cs` — Editor entries for `unity command script run`: `Ready`, `Clock`, `StartBattle`, `Prepare`, `AssignGroups`, `Lineup`, `Scenario`, `Finish`.
- `scenarios.json` — scripted battle: setup, groups, line-ups, steps S1..S9 + P1, P2.
- `dreadnoughts.json` — Separatist: G1 Lucrehulk, Malevolence, Invincible; G2 Recusant Dreadnought, Providence, Munificent. Map of `scenarios.json`; line-up gap 0.5 hull lengths, longer settle limits (18–30 u/s hulls).
- `spectator.json` — 4 AiUltraHard spectator battle, Medium, seed `-1914649481`, ≥ 1300 game s.
- `spectator_height.json` — the same battle with `battle.heightSeparation` true: `Prepare` sets `ShipNavigationService.IsHeightSeparationEnabled` (the cheat panel's height separation toggle; false when the field is absent). The manifest records it.
- `lineup.py` — prints line-up slots for a new line-up.
- `contact_seconds.py` — contact pair-seconds per step and battle totals from a manifest + telemetry.

## Run One Battle

Preconditions (the driver checks them and exits `2` otherwise):
- `unity command editor status --json` → `status` `ready`, `compiling` false, `playMode` `stopped`.
- `unity command scene list_open --json` → `MainMenuScene` open, not dirty.
- No modal dialog; no test run; no other session driving this Editor.

```bash
# from the project root
Tools/BattleAudit/Scenarios/run_battle.sh Tools/BattleAudit/Scenarios/scenarios.json            # → Logs/BattleScenarios/<yyyyMMdd_HHmmss>/
Tools/BattleAudit/Scenarios/run_battle.sh Tools/BattleAudit/Scenarios/spectator.json <outDir>
PYTHONDONTWRITEBYTECODE=1 python Tools/BattleAudit/Scenarios/contact_seconds.py <outDirA>,<outDirB>
```

- Scripted battle: ~7.5 min wall (~1650 game s). Spectator: ~6.5 min wall.
- Run it in the background and poll `<outDir>/run.log`; each Editor call returns within 2 min.
- Exit `0` done, `1` a step failed (Play Mode stopped), `2` Editor not ready (nothing started).

## Output

`<outDir>/` (default `Logs/BattleScenarios/<timestamp>/`, git-ignored):
- `run.log` — one line per call.
- `manifest.json`:
  - `telemetryStem` (`<stem>_avoidance*.csv` in `%USERPROFILE%/AppData/LocalLow/GolinSkyCompany/EmpireAtWar/BattleTelemetry/`), `mapFile`, `mapSeed`.
  - `groups` → entity ids in group order.
  - per step: `lineup`, `lineupShips` (slot, approach, `actualAtStart`, `distanceAtStart`), `lineupApi`, `lineupAllInPlace`, `startTime`/`endTime` (`Time.time`, same clock as telemetry `orderTime`), `endReason`, `orders` (time, entity ids, destination after order snap, API), `startPositions`, `finalPositions`.
  - attack order: `targetEntityId`; `destination` = where the target stood.
  - `receiverDestinations` (move, attackMove, attack): end of the first route each ship got after the order. No entry → the ship got no new route (already in range, or replaced by a newer order first).
  - order with empty `entityIds` → nothing was ordered; `api` says why (`skipped: the target is destroyed`).
  - `invulnerableStations`; `groups[].owner`; `firstSpawnId` (ships with lower ids are not part of the scenario).

## Steps

- Step = optional line-up, then orders, then settle.
- Line-up: each ship gets its own `IPlayerUnitOrders.IssueWaypointMove([ship], [approach, slot])`; ends when every ship is within `lineupSettle.slotTolerance` (5) of its slot and still for 3 s, or at 150 game s.
- Orders: HUD right-click path (`IPlayerUnitOrders`, `MovePace.Formation`); `at` = game seconds after the step start. See `Schema`.
- Settle: every ordered ship moves < 2.5 u/s for 3 s, ≥ 5 s after the last order, max 90 game s. Ships that hold in range and fire count as still.

### Schema

```json
"groups": [{"name": "G3", "owner": 1, "types": ["MC80Justice"]}],
"steps": [{
  "name": "A1", "lineup": "start", "minSeconds": 30, "maxSeconds": 240,
  "orders": [
    {"kind": "attack", "ships": "G1:0,G1:3,G2", "target": "enemyStation", "at": 0},
    {"kind": "attack", "ships": "G1", "target": "G3:0", "at": 20},
    {"kind": "stop", "ships": "G1:2", "at": 30}
  ]
}]
```

- `ships`: `"G1"` = group, `"G2:4"` = member 4 of `G2` (from 0), commas join several.
- `groups[].owner`: index in `battle.players`, default 0 = the human. Types must be in that player's faction. Spawns at that player's home zone. Needs `freezeEnemyAi` true and no `Closed`/`Spectator` slot.
- Line-up slots take ships of any owner. AI ships fly there with `IUnitOrderService.IssueWaypointMove` (the AI's own order path), never teleported.
- Step orders are for the human's ships only; another owner → the run fails.
- Order kinds:
  - `move`, `attackMove`: `to` [x, z] (order snap, y = first receiver's height).
  - `attack`: `target` = `"enemyStation"` or one enemy ship `"G3:0"`. `targetOwner` picks whose station; 0 or absent = first player on another team.
  - `attack` with `to` and no `target` = older spelling of `attackMove` (`scenarios.json` S7).
  - `stop`: HUD stop.
- `minSeconds`, `maxSeconds` on a step replace the `settle` values of the same name. Both count from the step's last order.
- Stations of all players take no damage in a battle with steps (`CombatModifiers`, damage taken × 0), so a lost station cannot end it. They still fire: ordered ships can die.
- `run_battle.sh` allows 110 s wall per call → about 440 game s at 4x for one line-up, and for one step (last `at` + `maxSeconds`). Stay ≤ 400.
- Enemy ships cross the map in their first line-up: raise `lineupSettle.maxSeconds` (it ends early once all stand in place).
- `ScenarioFileTests` (`Core`) checks every `*.json` in this folder.

| Step | Line-up | Orders |
|---|---|---|
| S1_single_ship | start | G2:4 → (-2100,-2300) |
| S2_group_straight_long | — (G1 still on `start`) | G1 → (-1000,-2000) |
| S3_group_behind_asteroids | S3 | G1 → (-1300,-4150) |
| P1_prep | start | G1 → (-2000,-3000); G2 → (-900,-3000) |
| S4_crossing_90deg | — (P1 is its setup) | G1 → (-900,-1900); G2 → (-2000,-1900) |
| S5_head_on | S5 | G1 → (-2000,-1900); G2 → (-900,-1900) |
| P2_prep_line_singles | — | G2:0..4 alone → x -1450, z -1500/-1700/-1900/-2100/-2300 |
| S6_through_standing_line | S6 (G1) | G1 → (-900,-1950) |
| S7_attack_move | S7 (G1) | G1 attack-move → (-1400,-2800) |
| S8_churn | S8 (G1) | G1 → 8 moves every 5 s: (-1800,-2700), (-1000,-2800), (-1900,-2400), (-1100,-2500), repeat |
| S9_tight_destination_on_line | S9 (G1) | G1 → (-1450,-1900) |

`dreadnoughts.json`:

| Step | Line-up | Orders |
|---|---|---|
| S1_dread_straight_long | start | G1 → (-1100,-2000) |
| S2_dread_crossing_90deg | crossing | G1 → (-900,-1900); G2 → (-2000,-1900) |
| S3_dread_head_on | headOn | G1 → (-2000,-1900); G2 → (-700,-1900) |
| S4_dread_through_standing | standing (G2 across the way) | G1 → (-700,-1900) |
| S5_dread_same_destination | headOn | G1 and G2 → (-1450,-1900) |
| S6_dread_churn | start | G1 → 8 moves every 10 s |

## Line-Up Spacing

- Free space between hulls ≥ 1.5 × the longer hull length (`2 × HullHalfLength`), side by side and front to back.
- Side pitch = `halfWidthA + halfWidthB + 1.5 × max(lengthA, lengthB)`; row pitch = max half-lengths of both rows + `1.5 × longest hull`.
- G1: two rows (ISDI, ISDII, Tector, Gladiator | VictoryI, Arquitens, Raider, Tartan). G2: ISDI, VictoryII | Arquitens, Tartan, Raider.
- Slots avoid asteroid fields (Large map seed `1618723564`), the own station and the standing G2 line.

## Add a Scenario

1. Pick destinations and groups; add the step to `steps` in `scenarios.json`.
2. Needs a fixed start → add a line-up: `python lineup.py <cx> <cz> <facingX> <facingZ> "<front types>|<back types>" [gapInHullLengths]`, paste the slots into `lineups` with `"ship": "G1:<i>"`, set the step's `lineup`.
3. Check slots against obstacles: in Play Mode, `MapObstacle.WorldBounds` of every `MapObstacle`.
4. New ship type → add its hull to `HULLS` in `lineup.py` and to a group's `types`.
