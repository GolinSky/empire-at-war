---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 16 Enemy AI — module review (merged index)

Parent: [[TODOs/Refactoring/Clean_Architecture_Review]]. Analysis only. Reviewed 2026-12-02 by two agents; this note merges their results. Full detail:

- [[TODOs/Refactoring/Clean_Architecture_Review/16_Enemy_AI - A EnemyFaction]] — `Entities/EnemyFaction` (73 files, 6.1 k lines): decision models, `EnemyFactionController`.
- [[TODOs/Refactoring/Clean_Architecture_Review/16_Enemy_AI - B Services]] — `Services/Enemy` (72 files, 18.2 k lines); inventory: [[TODOs/Refactoring/Clean_Architecture_Review/16_Enemy_AI - B Services Inventory]].

## First-pass lead verdicts

- "Near-leaf module" → **Refuted.** 20 non-AI files name half A types; 19 name half B types (8 are Battle → EnemyAi edges).
- "The folder split has no rule" → **Changed.** 71 of 72 half A files are pure decision code (no `Time`, `Random`, `Debug`, `VContainer`; time is a `now` parameter). `EnemyFactionController` is the one misfiled class. Still one module: 18 of the last 20 half A commits also touched `Services/Enemy`.
- Oversized files → **Confirmed**; split plans with line ranges are in note B.
- User todo "why we have here spawn logic" → **Answered** (below).

## Agreed by both halves

- One `Battle/EnemyAi` folder, one namespace, laid out **by concern** (fleet plan, zones, strike, production, deployment, intel, team cooperation), not by pipeline stage. Why: commits follow a concern.
- One small vocabulary (11 words, note A); pipeline stage shows in the class suffix. No `Director`, `Flow`, `Sequence`, `Orchestrator`.
- `AllyAiMarker*` (4 classes in `Services/TacticalMarkers`) is AI code → `EnemyAi/Markers` (also plan 12).
- Force-rating types (`ForceComposition`, `CombatMatchup`, `UnitCombatProfile`, `IShipClassMatchups`) → `Battle/Combat/Rating` (plan 11). Needs a split first: `ForceCompositionBuilder` depends on `AiWorldSnapshot` and `HostileIntelModel` (note B).

## Key findings

- **`EnemyFactionController` (1,148 lines):** ~470 lines are ship/squadron landing (6 landing modes, 5 time fallback tiers) and structure placement through 4 concrete factories. History, not design. Proposed: `EnemyProductionService` (~380), `EnemyDeploymentService` (~430), `EnemyDeploymentRules` (pure, ~90); structure creation → placement service.
- **Duplicated human rules:** plan 13's R1–R8 and R12 are copied in the controller; R9–R11 diverge; AI has a 2× reserve-capacity cap the human lacks.
- **`EnemyFactionModel` is a hidden message board:** 5 writers of its level + 9 flags. Proposed: level → station-level model shared with the human; flags → `EnemyProductionStatus`.
- **`EnemyStrategicContextBuilder` (4,028 lines) is not a builder:** it writes `TeamAiCooperation`, team intel and trackers; player and group state shared through a copy constructor and `_root`. Proposed 10 classes (note B), first `EnemyFleetSituation`, `EnemyTeamRequestPlanner`.
- **How the AI acts:** same path as the human only for ship orders (`IUnitOrderService`, not `IPlayerCommandSink`). Separate paths: wing orders (`ISquadron` / `IAttackFacade` direct, focus-fire cap reimplemented), super weapons (copies the human handler, spends on `EconomyModel`), scuttle (`PrecisionStrike` damage, not the destroy facade), site construction, purchases.
- **How the AI senses:** `AiWorldSnapshot` is the full world with no fog; fog is checked by hand in 29 places. Reads hidden attackers of its own station on purpose (commit `136268bb2`) → contradicts [[Architecture/Enemy_AI_Objectives]]. Capture/zone presence and hostile mine income are read with no fog.
- **Scheduling:** 4 periodic workers run outside the scheduler budget (site construction, super weapons, abilities, intel scan); 3 clocks in use.
- **Release logging:** 5 `Debug.Log` calls (`EnemyProductionStrategy.cs:543,1311`, `EnemySuperWeaponController.cs:153,186`, `EnemyUnitCommander.cs:747`); `EnemyEconomyDebugView` is created disabled and never enabled.
- **Battle → EnemyAi leaks to fix:** `EnemyAiTelemetry` written by `EconomyService`, `CaptureSitesSystem`, `ReinforcementZonesSystem`; `PlacementThreatSnapshot` in `IShipSpawnPoints`; ship order telemetry; `SimulationResetService` clears `TeamIntelRegistry`; `HostedFactionLevel` writes `EnemyFactionModel`; `FactionDefinition` holds `FleetJobsData`.

## Possible defects (code read only unless stated)

- **`EnemyAiScheduler.cs:236–244` (pattern confirmed by main agent source read):** `RunUnit()` throws → `DueTime` is not advanced → the item sorts first again next frame → every later unit is skipped → all AI workers of all players stall. Same replay pattern as `TargetSelectionBatch` ([[Rules/RUNTIME_STATE_SAFETY]]).
- `EnemyUnitCommander.cs:597–606` rebuilds `LastSnapshot` without `strengthRatio`, `mustSpend`, `isLateGame`, `tradeCorrection` (+3) → `IsFightingUnequal` never sees them; AI CSV prints constant values.
- AI finished-but-held ships do not count as pending reserve for the "destroy the fleet" victory.
- At station level 1 the level-up always comes first → an AI with 0 ships and too little money buys nothing.
- Ally-siege platform loses its siege role after one failed position search.
- Smaller replay patterns: `EnemyShipAbilityController.cs:83–94`, `EnemySquadronCommander.Command:248`, `_awayFrom` in `EnemyStructurePlacementService`.

## Open questions (user)

1. Should the AI buy and land through the human production path, or keep its own queue and share only `PurchaseLimits`?
2. Should AI wing orders go through `IUnitOrderService`? Changes behaviour.
3. Forward landing: AI-only privilege or a rule for both sides?
4. `Enemy*` prefix → `Ai*`? The same classes run allied AI.
5. Station attacker reveal through fog: keep the code and fix the vault note, or follow the vault rule?
6. One clock (`BattleClock`) for the AI?
7. Does a test fake count as a second implementation under C6? Decides 5 interfaces.
8. AI station level in a level model shared with the human?

## Not verified

- Counts are whole-word grep; no Serena; no diagram.
- Which `Tools/BattleAudit` scripts parse the AI CSV beyond `group_splits.py` (matters for telemetry moves).
- How `EnemyProductionStrategy` overrides affect the level-1 defect.

## Refactor order

- Note B `Proposal` gives a behaviour-preserving step order. Near-leaf status is refuted, so the Battle → EnemyAi leaks above must be cut before the module can move as one unit.
