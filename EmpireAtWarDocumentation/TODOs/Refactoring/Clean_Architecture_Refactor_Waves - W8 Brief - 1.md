# W8 Brief — 1 of 2

Paths under `Assets/Scripts`. Start after W7. Part 2: [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves - W8 Brief - 2]].
Per step: one commit, compile only; add its acceptance line to `TODOs/User_Acceptance_Queue.md`.

## 1. Goal
Land the approved behaviour changes one per commit; the user accepts them in one pass.

## 2. Steps (W8-a, W8-n dropped)
- **b — ready.** Second station: human reads `FactionData.AvailableLevel` (data 1), AI hard-codes level 2 (`EnemyProductionService.CanQueue`, `EnemyProductionStrategy.TryBuySecondStation`/`GetSecondStationReserve` or their W6-12 successors) → both need main level 2, read from data. Accept: human cannot buy a second station at level 1, can at 2; AI the same.
- **c — ready.** Survival defeat: every peer runs `SurvivalOutcomeRule.Evaluate` → host decides, clients receive it. Accept (two-PC): client sees defeat only when the host does.
- **d — ready.** Death events → one facade event; factories return `IEntity` ([[TODOs/Refactoring/Clean_Architecture_Refactor_Waves - W8-d Prep]]):
  - d0: 6 Composition lock-in tests (prep note list).
  - d1: new `IUnitDestroyedFacade`, raised where `Ship.OnRelease`, `MiningFacility.OnRelease`, `DefendPlatform.OnRelease`, `SpaceStation.Destroyed` fire.
  - d2 ships (4 sites), d3 mining facilities + platforms (14), d4 stations (3): subscribers through the facade; `ShipFactory`, `MiningFacilityFactory`, `DefendPlatformFactory`, `SpaceStationFactory` → `IEntity`; `PlayerFactoryLookup.SpawnRestored*`, `BattleRestoreContext`, `EnemyDeploymentService.Track`/`Adopt*`/`_platforms` → `IEntity`; old events deleted. Same cases, same order.
  - Accept: lose ship / mine / platform / second station → capacity, slot, site and upgrade refund return as today, also after load and AI takeover.
- **e — ready.** Pause menu: `PauseMenuUiController` pushes `UserNotifierState` to observers (`BattleOrchestrator.UpdateState`, `MatchAnalyticsTracker`) → calls the battle directly; abandon analytics kept. Accept: pause, resume, restart, exit to menu work offline and online.
- **f — ready.** `Time.timeScale` writers `BattleOrchestrator`, `GameFlow.LoadBattle`, `ClientReplicationReceiver.LateTick`, `HostLeftBattleExit.Exit` → only `BattleOrchestrator`. Accept (two-PC): pause, host-left exit and client catch-up keep game speed right.
- **g — ready.** "Enemy fleet approaching" quiet period (`FLEET_QUIET_PERIOD`) in `EnemyContactNotifier` and `FactionAnnouncementService` runs on `Time.unscaledTime` → `BattleClock`. Accept: no repeat during pause; same 20 s spacing in play.
