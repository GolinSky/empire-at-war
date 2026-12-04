# W6 Brief

Step n = §n of [[Clean_Architecture_Refactor_Waves - W6 Prep - Classes]]. Tool: Unity `script create` + Serena `replace_symbol_body`.

## 1. Goal
Split 17 classes, same behaviour; one commit each, tests inside.

## 2. Steps
1. PerformanceAnalyticsSampler +BattleHitchMonitor
2. ThreatNotifier → StructureAttackNotifier, UnitLossNotifier, EnemyContactNotifier
3. SkirmishUi +SkirmishScreenText
4. SettingsRouteUiController +DisplayChangeConfirmation, SettingsTooltips
5. HangarComponent +HangarAirWing
6. UnitOrderService +FocusFireSplit, OrderPaceClusters, AttackMoveLayout
7. CaptureSitesSystem +CaptureSiteBuildSelection
8. ShipOrderRunner +ShipOrderPace, FireRangePoint in ShipEngagement
9. Squadron +SquadronOrderRunner, SquadronPace
10. ReinforcementService → ReinforcementDeployment, ReinforcementDragPlacement
11. EnemyFactionController → EnemyProductionService, EnemyDeploymentService, EnemyDeploymentRules
12. EnemyProductionStrategy
13. EnemyTaskForceExecutor
14. EnemySquadronCommander
15. EnemyStrategicContextBuilder ×11
16. WeaponComponent +WeaponTargets, WeaponCandidateTable, WeaponReach
17. OnlineMatchService +OnlineTransport, ReconnectClient, ReconnectHost

Paths now: 1 Platform/Analytics; 2 Ui/Hud; 3–4 Ui/Menu; 12–15 EnemyAi/Strategy; 17 Platform/Networking.

## 3. Decisions already made
- Out: SimulationResetService, MarkerInputController, UnitMiniMapMarks.
- FindReplacement stays; SquadronOrderFacade calls Squadron.
- 10: tooltip already moved to UI.
- 11: IStationIncomeProvider.

## 4. Stop and ask only if
New dependency exception, behaviour change, missing symbol.

## 5. Tests at wave end
`Run-EditModeTests.ps1 -Category Combat,Ships,Squadrons,Navigation,Balance,EnemyAi,Economy,GameFlow,BattleInput,Capture,Networking,Audio,Ui,Core,Composition`; `-TestName DependencyDirectionTests`.

## 6. User checks at wave end
- BattleAudit before 11 and at end.
- One skirmish vs AI.
- Two-PC session.

## Open
- W5 not closed: boxes open, exceptions stale, EntityFeatureBindings.cs uncommitted.
