---
category: Bugs
status: in-progress
created: 2026-11-30
tags:
  - multiplayer
  - networking
  - movement
---
# Multiplayer Slow Ships

Related → [[TODOs/Bugs/Multiplayer_Connection_Analysis]], [[TODOs/Features/Multiplayer_Plan]].

## Goal

- Explain why some or all ships move slowly in online 3 humans vs 3 AI.
- Answer: does ship speed depend on multiplayer sync?
- Status 2026-11-30: investigated from source + client log. Cause **not confirmed**; no log records ship speed.
- Status 2026-11-30 (later): Phase 1 speed telemetry implemented and tested. Next: Phase 2 online match.

## Answer: speed does not depend on sync

- Host simulates all movement. `ShipMoveModel.Speed = min(Data.Speed × engine coefficient × CombatModifiers.SpeedMultiplier, SpeedCap)`. No network input.
- Client runs no ship movement. `ClientReplicationReceiver.LateTick` sets each pose from host keyframes (`ClientReplicaBuffer.TrySample`).
- Client speed on screen = host speed × client timeline rate. Mirror changes that rate by ≤ 2–4% (`catchupSpeed` / `slowdownSpeed`).
- Sync can make motion jerky or late; it cannot make a ship slower over seconds.
- Exception 1: host FPS < 3 → `Time.deltaTime` clamps at `Maximum Allowed Timestep` 0.333 s → whole simulation slows.
- Exception 2: `MatchStateMessage` copies host `Time.timeScale` to clients (pause, Fast ×4).

## Evidence (client, 2026-11-29 23:56, build `0.1.89`)

Source: `BattleTelemetry/Loading_20261129_235646_Client_net.csv` (2813 rows), `Player.log`. User = client, 3 humans, `Outcome=PlayerVictory`.

| Measure | Mean | Worst |
|---|---|---|
| `host_tick_rate` | 19.9–20.0 Hz | min 19.6 (0 only at start/end) |
| `host_fps` | 123 | min 67 |
| Client `fps` | 136 | min 68 |
| `timeline_delay_ms` | 117 | p05 89.5 |
| `underruns_s` | 0 | 1 total (match end) |
| `lost_chunks_s` | 0 | 0 |
| `rtt_ms` | 83 | 101 |
| `reliable_lag_max_ms` | −17 | 27 |
| `entities` / `squadrons` | 295 / 102 | 399 / 147 |
| `squadron_drift_mean_m` | 17.6 | 42 (was 1 500–2 000 before the 2026-11-23 fix) |
| `corrections_s` (ships) | 110 | 260; `correction_mean_m` p50 0.7, p95 13 |

- → Sync was healthy all match. Host never dropped below 67 FPS → exception 1 ruled out.
- `Player.log` (client) holds only `[Squadrons]` analytics lines. No movement data.
- No host log of this match on this machine. Client writes no `_autopower.csv` / `_ai_orders.csv`.
- → "Slow ships" is unmeasured. Causes below are from source.

## Candidates (host simulation, source-verified)

1. **Group pace** (`PaceCluster`, `ShipOrderRunner.UpdatePace`). A group order moves every ship at the slowest member's speed; a ship ahead by > 150 m gets pace × 0.8.
   - Ships link when speeds differ ≤ 2.5× (`LINK_SPEED_RATIO`) and distance ≤ 600 m. Ship speeds are 25–55 → a 55 ship grouped with a 25 ship flies 20–25.
   - Same offline. Larger mixed fleets in 3v3 make it visible. "Some ships slow" fits.
2. **Auto power abilities** (`PlayerAutoPowerService` → `AutoPowerDecider`). Default on (`autoPowerAbilities: true`). Power roles carry `speedMultiplier` 0.25, 0.5, 0.55 (`ShipAbilityCatalog.asset`).
   - Online difference: each client decides for its own ships on replica data (shields at 4 Hz, 150 ms old poses, `AutoPowerCombatSnapshot`) and sends a request to the host.
   - To check: client decisions differ from host-side decisions → abilities start earlier, more often, or stop late.
   - "All ships slow in a fight" fits.
3. **Engine hardpoints destroyed** → `Ship.cs:327` lerps to `Data.MinMoveCoefficient`. Same offline; longer 3v3 fights → more damaged engines.
4. **Enemy effects**: tractor beam (`TractorBeamSettings.SpeedMultiplier`), ion pulse / ion shot (speed 0), super weapon (`SuperWeaponData.asset` `speedMultiplier: 0.001`). UltraHard AI uses them.
5. **Stop-and-rotate**: `_isTurningToRoute` holds speed 0; `Tangent route build failed … turns in place` (160 lines in the 2026-11-22 host log).
6. Client only, visual: ship keyframes carry speed in 0.5 m/s steps and a whole-°/s turn rate; corrections blend over the next keyframe. Jerk, not slowness.

Ruled out from source:

- Pace clusters never merge across orders or players (`PaceClusterMergeService`: `a.OrderId != b.OrderId`).
- `MovePace` survives the network (`PlayerCommandSerialization` writes `command.Pace`).
- Keyframe speed range: byte × 0.5 = 127.5 m/s max; top ship speed 55 × 2 (ability) = 110.

## Implementation

### Phase 1 — Measure speed (done 2026-11-30)

1. [x] Host `<stem>_speed.csv`, created with the first slow ship; 1 row/s per moving ship below 70% of `Data.Speed`: `time_s, entity, owner, class, data_speed, engine_coefficient, speed_multiplier, speed_cap (empty = uncapped), top_speed, current_speed, order, active_abilities, is_turning_to_route, ion_disabled, anchored, causes`.
   - `pace_members` dropped: it lives in `ShipOrderRunner`; `speed_cap < data × engine × multiplier` already proves pace.
2. [x] Host `_net.csv` columns: `ships_moving, ships_slow, slow_by_pace, slow_by_ability, slow_by_engine, slow_by_enemy_effect, slow_by_turn, slow_other` (a ship counts under every cause that holds).
3. [x] Client `_net.csv` columns: `ships_speed_measured, ship_speed_ratio_mean, ship_speed_ratio_min` = shown hull distance ÷ (mean keyframe speed × window). Only ships ≥ 5 m/s and turning ≤ 3°/s count.
4. [x] `_autopower.csv` now written in every build (was Editor/development only → release clients and hosts wrote none).

Cause rules (`SlowShipClassifier`):

- Speed multiplier < 1 + own ability active → `Ability`; with none active → `EnemyEffect`. Ion disabled / anchored → `EnemyEffect`.
- Engine coefficient < 1 → `Engine`; pace cap < own speed → `Pace`; `IsTurningToRoute` → `Turn`; none → `Other` (accelerating, braking, route profile).
- Limit: an own slowing ability plus an enemy tractor beam reads as `Ability` only.

Files: `IShipSpeedFacade` + `ShipSpeedSample` (implemented by `ShipMoveComponent`), `HostShipSpeedStats`, `ClientShipSpeedRatio`, `SlowShipClassifier`, `SlowShipCause`, `SlowShipSample`, `NetworkStatsFiles.WriteSlowShip`, `INetworkRoleStats.Collect(…, slowShips, …)`, `AutoPowerTelemetry`.

Verification: compile clean; `NetworkDiagnosticsTests` 21/21 passed (7 new). Not played online.

### Phase 2 — Reproduce

1. Online 3v3, user hosts once and joins once. Collect `_speed.csv`, `_net.csv`, `Player.log` from the host.
2. Note the time and ship when it looks slow.

### Phase 3 — Fix by cause

| Measured cause | Fix |
|---|---|
| Pace | Tighten `LINK_SPEED_RATIO` (2.5 → ≈ 1.5) or show the pace cap in the ship tooltip |
| Auto power on clients | Decide auto power on the host for every human player; clients send only the toggle |
| Engine damage | Design, show a "engines damaged" status |
| Enemy effect | Design, show the effect on the ship |
| Stop-and-rotate | Fix the tangent-route fallback (ship-movement plan) |
| Client ratio < 0.95 | Movement approach B (every tick, interpolate) from the connection analysis |

## Edge Cases

- Slow ship seen on the host screen → never networking.
- Ship arriving from hyperspace reports no pace speed (`PaceSpeed` = ∞) → not a slow ship.
- `host_tick_rate` 0 rows = battle not begun or ended → exclude.

## TODO

- [ ] User: were you host or client; own ships or everyone's; while travelling or in a fight; one group order or separate ships?
- [x] User: approve Phase 1 telemetry (2026-11-30, "execute").
- [x] Phase 1: speed telemetry (host + client).
- [ ] Phase 2: 3v3 match on a build with Phase 1; send host `_speed.csv`, `_net.csv`, `_autopower.csv`, `Player.log` and client `_net.csv`, `_autopower.csv`.
- [ ] Phase 3: fix the measured cause.
- [ ] Check candidate 2 from source: compare `AutoPowerCombatSnapshot` inputs on a client replica vs host.
