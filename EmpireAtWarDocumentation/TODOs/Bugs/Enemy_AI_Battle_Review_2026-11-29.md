---
category: Bugs
status: in-progress
created: 2026-11-29
---
# Enemy AI Battle Review 2026-11-29 (Empire vs Rebels)

## Goal
- Fix the AI and ship faults found in the 17:10 battle log.
- Interdictor with gravity well on: never moves, rotates and shoots when a target is in range (user 2026-11-29).
- AI builds defense and repair platforms through the whole match, not only at the fleet cap (user 2026-11-29).
- Allied AI answers a pressured station fast and with enough ships (user 2026-11-29).

## Status
- 2026-11-29: plan created from telemetry. No code changed, no tests run. Fixes are proposals; code sites read, causes for F4–F8 not traced to the line.
- 2026-11-29 implementation: F1–F8 code done except items below. Compile clean. Tests: `EnemyAi` 861/861; fixtures `ShipPursuitTests` 102, `NavigateStateTests` 2, `ShipStopTests` 3, `ShipEngineGlowSyncTests` 7, `InterdictorGravityWellTests` 2, `SuperWeaponTests` 29 — all pass. Not run: full suite, `Composition`, Play Mode.
- Decisions (user 2026-11-29): D1 accepted with ships first if poor; D2 yes; D3 here; scope F1–F8 in one pass.
- Open: F9 preload (no Player capture), F8 "replace weak ships", F7 `settle:refused` investigation, in-game acceptance of every finding.

## Done 2026-11-29
- [x] F1 `IShipMovement.IsAnchored`; `AttackTargetState` anchored → hold + `LookAtTarget`, no approach/stall legs; `AttackMoveState` skips move retries while anchored; `AiOrderDeduplicator` drops Move/AttackMove/Guard/WaypointMove/Hunt for anchored ships (Attack, Stop, Retreat pass). `RejectWhileAnchored` unchanged.
  - Not done: anchored hull faces the ordered target, not the nearest contact in reach; turrets still auto-target contacts in reach.
- [x] F2 station ring `1 + level/2` from level 2 (≥4 at cap from level 4); non-centre zone limit 2 from level 4. `firstPlatformsOnly` = ships compete for money AND (fleet below minimum OR money < ship + platform) → D1 "ships first if poor". Repair rule: one per started group of 2 armed → first armed platform gets one. `Evaluate` unchanged (Defense already ranks before ships while `CanBuildDefense`).
- [x] F3 `TryGetDefenseAssignment(..., answering)`: answer under way holds while the request is fresh (ends on request stale, own pressure, idle release). `EnemyShipTaskGroup.AllyDefenseRequester`; planner recall `allyDefense` pulls every zone force not on a held zone under attack. D2: `IEnemyAiStateProvider.TryGetAllyDefenseLanding` → finished ships land on the ally's rear rings (`home` = requester).
  - F3.4 no change: request already sent from first station pressure (`AssessStation`).
- [x] F4.2 critical + nothing arrives in time + no timely counter/squadron → quickest paid ship anyway (`criticalLateDefender` row).
  - F4.1 dropped: telemetry shows all 62 home-defense blocked rows were tier A; every ship landed at tier B after 4 s (`deployment … tier=B;heldSeconds=4.0`). No deadlock; 66 undeployed population was still building (eta 118–153 s).
- [x] F5 stationless AI buys no assault capital (`CanLandShip` = own station or not assault capital). Removed now-unused `CAPITAL_REFUND_PAUSE_SECONDS` / `EnemyFactionModel.LastCapitalRefundAt`.
- [x] F6 `EngageLocal ↔ GuardSite` always waits `MIN_STATE_SECONDS` (8 s); new `CaptureZone` under a local threat needs `LocalAdvantage ≥ RetreatAdvantage × CAPTURE_LOCAL_MARGIN (2)`; `EnemyAdvantageSmoother` bridges local-threat gaps < `LOCAL_THREAT_GRACE_SECONDS (3)`.
- [x] F7 `AiOrderDeduplicator.RUNNING_POINT_SHARE = 0.25`: a running move keeps its point for a shift ≤ 25 % of remaining distance. Telemetry: 4390/4566 AttackMove reissues moved ≥ 50 (median 510) → most spam is real retargeting; expect ~15 % cut here plus F6 flips.
- [x] F8 superweapon `MAX_SPEND_SHARE` ignored at the unit cap (`IsWithinSpendShare`); cap platforms via F2 limits.
- [x] F9 `SelectionPerfProbe` removed with its 4 call sites.
  - F9 preload not changed: `BattleAssetPreload` required batch + `BattleAssetWarmup` deferred (4 in flight after `Running`) already exist → [[TODOs/Optimization/Loading_Freeze_Plan]]. Editor ADB reads are not Player evidence; the 608 s `loading_read` needs a Development Player capture (owner: Loading_Freeze_Plan "cold first-spawn check").

## Acceptance (user, in-game)
- Interdictor with well on: no movement, turns and fires at targets in reach.
- AI places platforms through the match; Rebels still build ships first when poor.
- Ally answers a pressured station with its whole fleet and lands reinforcements there.
- Fewer state flips / orders per ship-minute in the next telemetry.
- Related: [[TODOs/Bugs/Enemy_AI_Audit_Fixes]] (P1, A2, X2), [[TODOs/Bugs/Enemy_AI_Station_Push_And_Ally_Assault]], [[TODOs/Bugs/Enemy_AI_Base_Defense_And_Consistency]], [[Review/Bugs/Enemy_AI_Rebuild_And_Reserve]].

## Evidence
- Battle: 2026-11-29 17:10–17:43, Skirmish, Medium, `Full`, Alderaan, seed `-48974990`, UltraHard, Editor, revision `9cc7d6515` (dirty). Unfinished at ~1880 s.
- Players: `Player0` human Empire, `Player2` AI Empire vs `Player1`, `Player3` AI Rebellion.
- Files: `%USERPROFILE%/AppData/LocalLow/GolinSkyCompany/EmpireAtWar/BattleTelemetry/Loading_20261129_171025_{ai,ai_orders,squadrons,autopower}.csv`, `Battle_20261129_171133.csv`, `Battle_20261129_171028_map.csv`.
- FPS: `BattleCaptures/fps_history_editor.csv`, `Hitches/hitch_7f53a50816434aff92e1767f942964f6.csv` (run `7f53a508…`).
- `Editor.log`: 0 errors, 0 exceptions during the match.
- Ships built / lost: P0 47/43, P1 141/131, P2 90/82, P3 156/152. Final income: Empire 795 each, P1 340, P3 305.

## Findings and proposed fixes

### F1 Interdictor loops while anchored (user rule)
- Evidence: `Player2` Interdictors → 200 `leg:stallRetry` rows (2 per second) + 37 `AttackMove refused: anchored by gravity well`. Ship 713 at 1395–1420 s: position fixed, target 560–860 away, reach 380, never fires.
- Cause: `ShipOrderRunner.RejectWhileAnchored` refuses move orders, but `Attack` is accepted. `AttackTargetState.RetryStalledMove` then plans an approach every retry; `ShipMoveComponent.MoveToPosition` returns early on `IsAnchored`.
- `ShipMoveComponent.LookAtTarget` does not check `IsAnchored` → rotation already works once the state reaches `HoldAndLookAtTarget`.
- Fix:
  1. `AttackTargetState`: anchored → skip every approach and stall retry. Target in reach → `HoldAndLookAtTarget`. Target out of reach → hold, face the nearest contact in weapons reach, weapons auto-target.
  2. `AttackMoveState` / idle: anchored ship keeps turning toward its engaged contact.
  3. `EnemyTaskForceExecutor`: skip move-type orders for an anchored ship (no order, no `rejected` row).
  4. Keep `RejectWhileAnchored` for the human; no change.
- Tests: anchored + target out of reach → 0 `MoveToPosition` calls, no stall counter growth; anchored + target in reach → `LookAtTarget` called, weapon target set.

### F2 AI builds almost no platforms until the fleet cap (user report)
- Evidence, whole match: `Player1` 2 `Xq6` (127 s, 147 s); `Player3` 1 `Xq6` (124 s). Rebels: 0 repair platforms, 0 big platforms.
- `Player2`: `Xq6` ×2 + `Xq6Repair` by 205 s, then nothing until the cap → `GolanIII` 771 s, `Empress` 927 s, `Xq6` / `Xq6Repair` 1805–1876 s.
- Cause: `EnemyProductionStrategy` ~line 298: `firstPlatformsOnly = hasShipOption ? !shipBlockedByCapacity : …`. While any ship fits the cap, only first platforms are allowed. Rebels never reach the cap (income 305–557) → never past the first platform.
- `EnemyProductionDecisionModel.Evaluate`: Defense runs before ships only while `DefensePlatformCount < DefensePlatformTarget`; otherwise after every ship option.
- `EnemyRepairPlatformRule`: repair platform needs 2 armed platforms → `Player3` (1 armed) can never build one.
- Fix:
  1. Platform target grows with faction level and held zones, independent of the cap (proposal: station ring 1 + level/2; each held zone 1, 2 from level 4).
  2. Below target → Defense ranks before ships once the minimum fleet exists and no station is critical.
  3. Repair platform: allowed after the first armed platform at the station; keep 1 per 2 armed elsewhere.
  4. Keep `platformsBlockedByPressure`.
- Decision needed: D1.

### F3 Allied AI helps too late and too little (user report)
- Evidence: `Player3` station pressured 957 s, dead ~1039 s.
- `Player1`: 953 s `Hold` "Answering an allied station" with 6 of 17 ships; 11 stay in `EngageLocal`.
- 1010 s (57 s later): `allyDefense nearestAttacker=999` → still ~1000 from the attackers.
- 1017–1020 s: `Hold → EngageLocal → DefendBase` at its own station ("No recent station pressure") → help dropped 20 s before the station fell.
- Stations are 3283 apart.
- Fix:
  1. Ally answer takes the whole main group plus free capture groups, not a strike subset.
  2. Answering state holds until the requester's pressure ends or the responder's own station is pressured; `EngageLocal` on the way must not end it.
  3. Reserve ships of the responder deploy at the requester's station (reinforcement landing) instead of flying 3000+.
  4. Request earlier: on `defendHome=True`, not on critical.
- Code: `EnemyShipTaskGroup.cs:100`, `EnemyStrategicContextBuilder.cs:924-935` (`_allyDefenseMarker`).

### F4 Station dies while paid ships wait in reserve
- Evidence: `Player3` 962–1038 s: 117 `deploymentBlocked` rows (`homeDefense=True;tier=A`), live 57/120, paid 123/240 → ~66 population undeployed.
- Money 3k → 23k in 1007–1038 s with 71 `production-wait critical=True … no affordable combat unit can arrive before station loss`. 20k spent within 2 s after the station died.
- Cause, likely: home-defense landing search fails near a station under attack (`EnemyFactionController` ~476–503); critical production only accepts units that "arrive in time" (`EnemyProductionStrategy.cs:310-314`).
- Fix:
  1. Critical station + blocked landing → widen the search (rear ring, allied station, nearest held zone) after 3 s instead of holding.
  2. Critical + nothing arrives in time → buy the best affordable defender anyway; a late ship beats a dead station with 20k banked.
- Overlaps audit P1 → [[TODOs/Bugs/Enemy_AI_Audit_Fixes]]; fix there, verify here.

### F5 Stationless AI buys capitals it cannot land
- Evidence: `Player3` 1400–1826 s: 92 `spawnAttempt … points=0;found=False` (65 `MC80Justice`), 3 `capitalRefunded reason=noStationNoBody`.
- Fix: no production station and no landing body → production filters to units that can land at an allied station or a held zone; capitals excluded until a landing point exists.
- Code: `EnemyFactionController.cs:770-800`, `:900-912`.

### F6 Groups flip state within seconds
- Evidence: 161 of 360 `stateSwitch` rows have `heldSeconds < 10`; 248 under 30.
- `EngageLocal ↔ GuardSite`: 26 of 46 switches under 10 s.
- New capture groups (`from=none → CaptureZone`) retreat after 4–12 s (`Player2` groups 21, 22, 16 at 1437–1461 s) → sent to zones they cannot hold.
- `localRaw` jumps between real values (0.3–1.3) and sentinels (50, 100) in consecutive seconds.
- Fix:
  1. Minimum hold for `EngageLocal`/`GuardSite` pair; switch only on a score gap.
  2. Capture group creation requires the zone advantage that `RetreatValue` uses → no group that disengages on arrival.
  3. Smooth across the sentinel: no-hostile samples must not reset `localSmoothed`.
- Overlaps audit A2.

### F7 Order spam
- Evidence: AI ships get 5.9–7.2 orders per ship-minute (human 0.67). Median gap between two `AttackMove` orders 5.2 s. `settle:refused` 1412 rows (`Player1` 716, `Player2` 640).
- Fix: executor reissues `AttackMove` only when the destination moved more than a threshold or the engagement changed; investigate `settle:refused` (requested vs planned 30–170 apart) before changing it.

### F8 Empire AI cannot spend at the cap
- Evidence: `Player2` 307k unspent at the end; live 111–120/120 and reserve 239/240 full from ~800 s with 8 capitals. Superweapon `SpentShare` 0.11. `Empress` deferred 6 times (`noSafeCandidate`).
- Fix: at the cap, surplus goes to platforms (F2 targets), superweapons on cooldown and replacing weak ships; no change to the cap itself.

### F9 Performance (Editor, Cinematic)
- Average 68.8 FPS; ~52 FPS at 500–960 s. 36 frames over 50 ms; worst 280 ms (608 s), 202 ms; dominant `loading_read` → assets loaded mid-battle.
- Memory 1850 → 3811 MB; +640 MB at 600–660 s.
- Fix: preload unit and platform prefabs of both factions before the battle starts; confirm in a Development player before any change.
- `SelectionPerfProbe` wrote 1992 `[SelectionPerf]` log lines → disable or remove the probe.

### Notes, no fix proposed
- `raidSkip reason=noBombers`: 59 rows across the three AIs.
- `idleUnderFire` 9 rows; `MC80bRemonda` 570 twice.
- Wasted damage on structures: `Executor` 1.5M raw. Not verified as abnormal.

## Decisions
- D1: platform targets per level and per held zone (F2 proposal), and whether platforms may delay ships for poor AIs (Rebels had 1–5k banked all match).
- D2: F3.3, may an AI land reserve ships at an ally's station?
- D3: F9, in scope here or a separate Optimization plan.

## Order
1. F1 Interdictor (small, isolated).
2. F2 platforms + F8 cap spending.
3. F3 ally help + F4 critical station.
4. F5, F6, F7.
5. F9.

## Tests
- Categories: `Navigation` (F1), `EnemyAi` (F2–F8), `Abilities` (gravity well).
- Read `Rules/TEST_GUIDELINES` first. No tuned values pinned.

## Files
- `Assets/Scripts/Entities/Ship/StateMachine/AttackTargetState.cs`
- `Assets/Scripts/Entities/Ship/Orders/ShipOrderRunner.cs`
- `Assets/Scripts/Components/Ship/Movement/ShipMoveComponent.cs`
- `Assets/Scripts/Services/Enemy/EnemyProductionStrategy.cs`
- `Assets/Scripts/Entities/EnemyFaction/Models/EnemyProductionDecisionModel.cs`
- `Assets/Scripts/Entities/EnemyFaction/Models/EnemyRepairPlatformRule.cs`
- `Assets/Scripts/Entities/EnemyFaction/Controllers/EnemyFactionController.cs`
- `Assets/Scripts/Services/Enemy/EnemyStrategicContextBuilder.cs`, `EnemyShipTaskGroup.cs`, `EnemyStructurePlacementService.cs`
