---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - follow-up
  - todo-review
---
# Q8 Todo review sweep — lists

Parent: [[TODOs/Refactoring/Clean_Architecture_Review/Q8_Todo_Review_Sweep]]. Generated 2026-12-02 by a throwaway regex lexer over `Assets/Scripts` (no `Tests/`, `Editor/`). Counts are approximate; file paths relative to `Assets/Scripts`.

## Enum → asset key sites (group b)

- Concatenated keys: `Components/ViewComponents/Weapon/ShotPoolPrewarmer.cs:211`, `Entities/Faction/Ui/FactionUiController.cs:174`, `Entities/MainMenu/Simulation/SimulationSetupUiController.cs:103`, `Entities/MiningFacility/MiningFacilityFactory.cs:45,50`, `Entities/Ship/ShipFactory.cs:46`, `Entities/SpaceStation/SpaceStationFactory.cs:48`, `Entities/Squadron/SquadronFactory.cs:41,43`, `Entities/Tooltip/UnitSheetCatalog.cs:48`, `Services/Enemy/UnitCombatProfileCatalog.cs:192,198`, `Services/Repository/BattleAssetPreload.cs:59,63,71,72,94,105`, `Services/Saves/BattleSaveValidator.cs:250,296,334,344`, `Services/ShipSpawning/ShipSpawnClearance.cs:146`.
- Switch tables: `Entities/DefendPlatform/DefendPlatformAssets.cs:7–25`, `Entities/MiningFacility/MiningFacilityAssets.cs:9–12`.
- Folder: `Services/Saves/JsonBattleSaveRepository.cs:88`.
- String ledger ids (`UnitRequest.Id = key.ToString()`, `Entities/Faction/Controller/Requests/UnitRequest.cs:25`): `Services/Enemy/EnemyProductionStrategy.cs:1581,1582,1598,1599,1795,1796,1860,1885`, `Services/Enemy/EnemySuperWeaponController.cs:108,125,142,152`, `Services/Reinforcement/DefendPlatformReinforcementPlacement.cs:52`, `Services/Reinforcement/MiningFacilityReinforcementPlacement.cs:52`, `Services/Saves/ReinforcementSaveSource.cs:105,112`.

## Static methods in non-static types

### Per folder (methods; private / non-private)

| Folder | Total | private | public+internal+protected |
|---|---|---|---|
| `Services/Enemy` | 78 | 54 | 24 |
| `Services/Saves` | 49 | 18 | 31 |
| `Entities/EnemyFaction` | 40 | 23 | 17 |
| `Entities/Map` | 37 | 34 | 3 |
| `Services/Networking` | 24 | 14 | 10 |
| `Components/ViewComponents` | 17 | 11 | 6 |
| `Services/Timing` | 16 | 6 | 10 |
| `Services/ShipAbilities` | 15 | 13 | 2 |
| `Entities/Faction` | 14 | 6 | 8 |
| `Components/Weapon` | 13 | 12 | 1 |
| `Entities/MainMenu` | 13 | 12 | 1 |
| `Services/ShipNavigation` | 13 | 10 | 3 |
| `Services/Tutorial` | 10 | 8 | 2 |
| `Services/VContainer` | 10 | 8 | 2 |
| `Components/Squadron` | 9 | 4 | 5 |
| `Services/UnitOrders` | 9 | 9 | 0 |
| `Components/Ship` | 8 | 3 | 5 |
| `Components/Ui` | 7 | 7 | 0 |
| `Entities/BaseEntity` | 7 | 5 | 2 |
| `Services/Graphics` | 7 | 6 | 1 |
| `Components/Health` | 6 | 4 | 2 |
| `Services/BattleNotifications` | 6 | 6 | 0 |
| `Services/Selection` | 6 | 5 | 1 |
| `Services/Settings` | 6 | 5 | 1 |
| `Entities/Game` | 5 | 0 | 5 |
| `Entities/Units` | 5 | 3 | 2 |
| `Services/BattleService` | 5 | 5 | 0 |
| `Components/Environment` | 4 | 2 | 2 |
| `Entities/Planet` | 4 | 4 | 0 |
| `Entities/Squadron` | 4 | 2 | 2 |

### Top 30 types

| Methods | Type | File | Access split |
|---|---|---|---|
| 15 | `BattlePerformanceCapture` | `Services/Timing/BattlePerformanceCapture.cs` | internal 7, private 5, public 3 |
| 12 | `BattleSaveValidator` | `Services/Saves/BattleSaveValidator.cs` | private 11, public 1 |
| 10 | `EnemyDefenseStrategy` | `Entities/EnemyFaction/Models/EnemyDefenseStrategy.cs` | private 8, public 2 |
| 10 | `EnemyTaskForceExecutor` | `Services/Enemy/EnemyTaskForceExecutor.cs` | private 9, public 1 |
| 9 | `EnemyStrategicContextBuilder` | `Services/Enemy/EnemyStrategicContextBuilder.cs` | internal 1, private 7, public 1 |
| 8 | `WeaponComponent` | `Components/Weapon/WeaponComponent.cs` | internal 1, private 7 |
| 8 | `EnemyShipTaskGroupPlanner` | `Services/Enemy/EnemyShipTaskGroupPlanner.cs` | internal 4, private 3, public 1 |
| 8 | `EnemyZoneObjectiveCollector` | `Services/Enemy/EnemyZoneObjectiveCollector.cs` | private 3, public 5 |
| 8 | `UnitOrderService` | `Services/UnitOrders/UnitOrderService.cs` | private 8 |
| 7 | `EnemyForwardSpawnAnchors` | `Services/Enemy/EnemyForwardSpawnAnchors.cs` | private 6, public 1 |
| 5 | `AttackMoveEngagement` | `Entities/BaseEntity/Orders/AttackMoveEngagement.cs` | private 3, public 2 |
| 5 | `EnemyZoneAllocator` | `Entities/EnemyFaction/Models/Objectives/EnemyZoneAllocator.cs` | private 4, public 1 |
| 5 | `MapLayoutGenerator` | `Entities/Map/Generation/MapLayoutGenerator.cs` | private 5 |
| 5 | `EnemySquadronCommander` | `Services/Enemy/EnemySquadronCommander.cs` | private 5 |
| 5 | `DisplaySettingsApplier` | `Services/Graphics/DisplaySettingsApplier.cs` | private 5 |
| 5 | `OrderedLifecycleCoordinator` | `Services/VContainer/Lifecycle/OrderedLifecycleCoordinator.cs` | private 5 |
| 4 | `BattleMarkerProjection` | `Components/Squadron/Icon/BattleMarkerProjection.cs` | private 1, public 3 |
| 4 | `HudFrame` | `Components/Ui/HudFrame.cs` | private 4 |
| 4 | `EnemyUnitLimitModel` | `Entities/EnemyFaction/Models/EnemyUnitLimitModel.cs` | private 1, public 3 |
| 4 | `EnemyZoneCaution` | `Entities/EnemyFaction/Models/Objectives/EnemyZoneCaution.cs` | private 2, public 2 |
| 4 | `PlayerFactionModel` | `Entities/Faction/Model/PlayerFactionModel.cs` | internal 2, private 1, public 1 |
| 4 | `FactionUi` | `Entities/Faction/Ui/FactionUi.cs` | private 4 |
| 4 | `HazardPlacer` | `Entities/Map/Generation/HazardPlacer.cs` | private 4 |
| 4 | `PlanetComponent` | `Entities/Planet/PlanetComponent.cs` | private 4 |
| 4 | `AiOrderDeduplicator` | `Services/Enemy/AiOrderDeduplicator.cs` | private 3, public 1 |
| 4 | `EnemyProductionStrategy` | `Services/Enemy/EnemyProductionStrategy.cs` | private 2, public 2 |
| 4 | `TeamAiCooperation` | `Services/Enemy/TeamAiCooperation.cs` | private 4 |
| 4 | `UnitRequestSave` | `Services/Saves/UnitRequestSave.cs` | internal 2, private 1, public 1 |
| 4 | `ShipNavigationService` | `Services/ShipNavigation/ShipNavigationService.cs` | internal 1, private 3 |
| 3 | `HazardCloudView` | `Components/Environment/HazardCloudView.cs` | private 1, public 2 |

### Non-private statics that the decided rule would move (not Create/From/Parse), by file

- `BaseSystem/Ui/UiContentLayout.cs` — SetPanelLayout:29 (public)
- `Components/Health/Overlays/HardPoints/HardPointMarkerData.cs` — GetEmphasisScale:20 (internal)
- `Components/Ship/Movement/ShipRoutePiece.cs` — Line:25 (public), Arc:32 (public)
- `Components/Ship/Movement/ShipSpawnPose.cs` — Restored:24 (public), HyperspaceFacing:27 (public)
- `Components/Ship/WeaponPowerBeacons/WeaponPowerBeaconComponent.cs` — EncodeUserValue:54 (public)
- `Components/Squadron/Flight/FighterKinematics.cs` — RotateTowards:65 (public), GetYaw:79 (public)
- `Components/Squadron/Icon/BattleMarkerProjection.cs` — Pitch:30 (public), JoinPixels:31 (public), LeavePixels:32 (public)
- `Components/TeamColor/UnitRenderStateComponent.cs` — GetHullDamageLevel:66 (public)
- `Components/ViewComponents/Health/Shield.cs` — PackPlanes:134 (internal)
- `Components/ViewComponents/Health/WeaponHardPoint.cs` — ExpectedShotsInFlight:263 (internal), ExpectedShotsInFlight:265 (internal)
- `Components/ViewComponents/Weapon/ShotEffect.cs` — GetTravelTime:97 (protected)
- `Components/ViewComponents/Weapon/ShotEffectPool.cs` — GetImpactSize:62 (internal)
- `Components/ViewComponents/Weapon/ShotPoolPrewarmer.cs` — BuildStock:225 (internal)
- `Components/Weapon/WeaponComponent.cs` — CollectFacingTargets:636 (internal)
- `Entities/BaseEntity/Orders/AttackMoveEngagement.cs` — TransitBlocks:70 (public), ShipFacingRank:122 (public)
- `Entities/EnemyFaction/Models/Combat/EnemyStrikeCycleModel.cs` — CanBreakContact:125 (public)
- `Entities/EnemyFaction/Models/Combat/EnemyStrikeGroupRules.cs` — IsStrikeTargetClass:74 (public), EffectiveDps:78 (public)
- `Entities/EnemyFaction/Models/Combat/EnemyTaskForceSelectionModel.cs` — IsReady:63 (public)
- `Entities/EnemyFaction/Models/Combat/UnitStrengthMark.cs` — SpeedFactor:49 (public)
- `Entities/EnemyFaction/Models/EnemyAiDifficultyProfile.cs` — Get:77 (public)
- `Entities/EnemyFaction/Models/EnemyDefenseStrategy.cs` — CanTakeRepairSatellite:128 (public), CountArmed:133 (public)
- `Entities/EnemyFaction/Models/EnemyUnitLimitModel.cs` — GetPurchaseLimit:67 (public), GetPurchaseCapacityLimit:71 (public), GetCapacity:81 (public)
- `Entities/EnemyFaction/Models/FleetPlan/EnemyFleetPlanModel.cs` — PreferFightersOverScreen:249 (public)
- `Entities/EnemyFaction/Models/Objectives/EnemyZoneAllocator.cs` — IsCleared:94 (public)
- `Entities/EnemyFaction/Models/Objectives/EnemyZoneCaution.cs` — GetLevel:94 (public), SelectPlan:110 (public)
- `Entities/EnemyFaction/Models/Objectives/EnemyZoneEvaluator.cs` — GetTier:112 (public)
- `Entities/Faction/Controller/Requests/UnitLimitKey.cs` — For:24 (public)
- `Entities/Faction/Model/PlayerFactionModel.cs` — GetQueueLimit:133 (internal), GetQueueLimit:137 (internal), IsUniqueRequest:315 (public)
- `Entities/Faction/Ui/LargeResearchTiles.cs` — Place:55 (internal), FormatTier:63 (internal)
- `Entities/Game/BattleSetupSave.cs` — Supports:19 (public)
- `Entities/MainMenu/Settings/SettingsDisplayEditor.cs` — FormatRate:145 (public)
- `Entities/Map/Generation/MainLineBlocker.cs` — IsBlocked:132 (public)
- `Entities/Map/Generation/MainZonePlacer.cs` — GetNearestTeam:72 (internal)
- `Entities/Map/Generation/SurvivalLayoutGenerator.cs` — GetSiteCount:23 (internal)
- `Entities/Players/OfflineSession.cs` — ForHuman:12 (public)
- `Entities/Popups/PlanetSelectionPopupUi.cs` — GetPlanetName:80 (public)
- `Entities/Reinforcement/ReinforcementModel.cs` — UsesCapacity:91 (public)
- `Entities/Squadron/SquadronPilot.cs` — GetRadius:183 (public)
- `Entities/Squadron/SquadronTargetSelector.cs` — IsAlive:121 (public)
- `Entities/TutorialUi/TutorialAnchor.cs` — TryFindAll:72 (public)
- `Entities/Units/UnitTypeId.cs` — Ship:31 (public), Squadron:33 (public)
- `Services/Analytics/BattleFpsHistory.cs` — EnsureSchema:75 (internal)
- `Services/CaptureSites/CaptureSiteTooltipSource.cs` — BuildContent:39 (internal)
- `Services/CaptureSites/SiteFacilityBuilder.cs` — IsSatellite:68 (public)
- `Services/Enemy/AiOrderDeduplicator.cs` — IsTowardFight:370 (public)
- `Services/Enemy/EnemyForwardSpawnAnchors.cs` — Select:112 (public)
- `Services/Enemy/EnemyPatrolShipController.cs` — CanPatrol:103 (public)
- `Services/Enemy/EnemyProductionStrategy.cs` — SelectShipReserve:684 (public), FitsAfterOneLoss:689 (public)
- `Services/Enemy/EnemyShipTaskGroup.cs` — IsStrikeState:220 (public), IsLastStandState:225 (public)
- `Services/Enemy/EnemyShipTaskGroupPlanner.cs` — IsStallProgress:511 (public), GetCentre:664 (internal), GetNeighbour:671 (internal), IsInZone:687 (internal), GetOpeningHome:690 (internal)
- `Services/Enemy/EnemyStrategicContextBuilder.cs` — IsRouteThrough:2906 (internal), CanThreatenStation:3925 (public)
- `Services/Enemy/EnemySuperWeaponController.cs` — IsWithinSpendShare:161 (internal)
- `Services/Enemy/EnemyTaskForceExecutor.cs` — GetStrikeLimit:1217 (public)
- `Services/Enemy/EnemyZoneObjectiveCollector.cs` — AddArmedStructures:294 (public), AddAlliedArmedStructures:314 (public), AddHostileRepairSources:333 (public), AddAlliedRepairSources:349 (public), IsArmedHostileStructure:408 (public)
- `Services/Enemy/ForceCompositionBuilder.cs` — GetShieldRegen:164 (public), GetOffenseScale:210 (public)
- `Services/Enemy/HostileArmadaTracker.cs` — IsArmada:80 (public)
- `Services/Graphics/Fsr3Upscaler.cs` — IsSupported:34 (public)
- `Services/Networking/BattleRecordSnapshot.cs` — Capture:21 (public), Apply:29 (public)
- `Services/Networking/Diagnostics/NetworkStatsFiles.cs` — Open:39 (public)
- `Services/Networking/Diagnostics/SteamLinkAggregate.cs` — FormatLink:71 (public)
- `Services/Networking/EntityMotion.cs` — Lerp:48 (public)
- `Services/Networking/HostCommandReceiver.cs` — IssuerOf:42 (public), Apply:56 (public)
- `Services/Networking/Messages/ShipAbilityEventMessage.cs` — Capture:18 (public)
- `Services/Networking/States/StationLevelReplicatedState.cs` — KeyFor:28 (public)
- `Services/Player/HullDamageService.cs` — Upload:43 (public), UploadQuality:66 (public)
- `Services/Radar/RadarScanService.cs` — BuildEligibility:331 (internal)
- `Services/Reinforcement/StructureSpawnClearance.cs` — GetSpawnBounds:42 (public)
- `Services/Saves/AbilitySlotSave.cs` — Ready:26 (internal)
- `Services/Saves/BattleSaveSlot.cs` — Named:26 (public)
- `Services/Saves/BattleSaveValidator.cs` — ValidateControlGroups:126 (public)
- `Services/Saves/ResearchSave.cs` — CaptureAll:21 (public), RestoreAll:27 (public)
- `Services/Saves/UnitHealthSave.cs` — ForShip:25 (public), ForSquadron:28 (public)
- `Services/Saves/UnitRequestSave.cs` — CanRestoreShip:44 (internal), RestoreShipRequest:47 (internal)
- `Services/Selection/SelectionContext.cs` — ForProduction:43 (public)
- `Services/ShipAbilities/PlayerAutoPowerService.cs` — HasAutoUseRule:78 (internal)
- `Services/ShipAbilities/ShipAbilityAutoUse.cs` — HasRule:15 (public)
- `Services/ShipNavigation/NavMeshBuckets.cs` — Key:23 (public)
- `Services/ShipNavigation/ShipNavigationService.cs` — IsSwappedBehindTheBow:632 (internal)
- `Services/TacticalMarkers/AllyAiMarkerSource.cs` — Near:252 (public)
- `Services/Timing/BattlePerformanceCapture.cs` — RecordCombatWorkload:210 (internal), StartHitchMonitoring:215 (internal), TryObserveHitchFrame:233 (internal), InterruptHitchWindow:248 (internal), StopHitchMonitoring:255 (internal), StartCapture:268 (public), StartCapture:273 (public), StopCapture:279 (public), StopCapture:281 (internal), CaptureMetadata:617 (internal)
- `Services/Tutorial/HintStates.cs` — IsEnteredByStep:90 (public)
- `Services/VContainer/Scopes/Players/HumanPlayerScope.cs` — RegisterPlayerServices:67 (public), RegisterLocalPlayerServices:91 (public)
- `Services/Versioning/BuildInfo.cs` — LoadCurrent:44 (public)

### Classified sample (40)

| Class | Access | Method | File:line |
|---|---|---|---|
| pure_helper | private | `ReinforcementZoneMiniMapPresenter.RefreshMarker` | `Entities/MiniMap/Presenter/ReinforcementZoneMiniMapPresenter.cs:70` |
| pure_helper | public | `EnemyTaskForceSelectionModel.IsReady` | `Entities/EnemyFaction/Models/Combat/EnemyTaskForceSelectionModel.cs:63` |
| pure_helper | private | `SurvivalWaveComposer.AddSquadron` | `Services/BattleService/SurvivalWaveComposer.cs:62` |
| pure_helper | private | `BattleSaveValidator.ValidateHangar` | `Services/Saves/BattleSaveValidator.cs:441` |
| pure_helper | public | `UnitRenderStateComponent.GetHullDamageLevel` | `Components/TeamColor/UnitRenderStateComponent.cs:66` |
| pure_helper | internal | `WeaponHardPoint.ExpectedShotsInFlight` | `Components/ViewComponents/Health/WeaponHardPoint.cs:265` |
| pure_helper | private | `EconomyModule.ConfigureAi` | `Services/VContainer/Battle/Modules/EconomyModule.cs:69` |
| pure_helper | private | `EnemyZoneObjectiveCollector.PlanarDistance` | `Services/Enemy/EnemyZoneObjectiveCollector.cs:485` |
| pure_helper | private | `UnitWreckView.Apply` | `Components/ViewComponents/Wreck/UnitWreckView.cs:158` |
| pure_helper | private | `MatchupRules.Add` | `Entities/Units/Matchups/MatchupRules.cs:60` |
| pure_helper | private | `NetworkPingSource.TryGetSlowestClientMs` | `Services/Networking/Diagnostics/NetworkPingSource.cs:34` |
| pure_helper | private | `HudFrame.Polygon` | `Components/Ui/HudFrame.cs:60` |
| pure_helper | private | `EnemyTaskForceExecutor.IsWholeFleetAssault` | `Services/Enemy/EnemyTaskForceExecutor.cs:427` |
| pure_helper | private | `EnemyZoneEvaluator.GetRequiredScale` | `Entities/EnemyFaction/Models/Objectives/EnemyZoneEvaluator.cs:59` |
| pure_helper | public | `BattleMarkerProjection.Pitch` | `Components/Squadron/Icon/BattleMarkerProjection.cs:30` |
| pure_helper | internal | `ShotEffectPool.GetImpactSize` | `Components/ViewComponents/Weapon/ShotEffectPool.cs:62` |
| factory | public | `UnitOrderCommand.Create` | `Services/PlayerCommands/UnitOrderCommand.cs:38` |
| factory | public | `ShipAbilityCommand.Create` | `Services/PlayerCommands/ShipAbilityCommand.cs:29` |
| factory | public | `RadarContact.FromBounds` | `Components/Radar/RadarContact.cs:28` |
| factory | private | `AdditionalZonePlacer.CreateArchetypeCandidate` | `Entities/Map/Generation/AdditionalZonePlacer.cs:212` |
| factory | private | `UnitOutlineRenderPass.CreateRendererList` | `Components/TeamColor/UnitOutlineRenderPass.cs:80` |
| factory | private | `CaptureSiteSave.FromPlayer` | `Services/Saves/CaptureSiteSave.cs:40` |
| factory | public | `BuildInfo.FromJson` | `Services/Versioning/BuildInfo.cs:39` |
| factory | private | `HealthOverlayView.CreateImage` | `Components/Health/Overlays/Health/HealthOverlayView.cs:143` |
| engine_or_io | public | `BuildInfo.LoadCurrent` | `Services/Versioning/BuildInfo.cs:44` |
| engine_or_io | private | `MapLayoutView.YieldWhenSliceSpent` | `Entities/Map/MapLayoutView.cs:140` |
| engine_or_io | private | `BaseFactory.DestroyObject` | `Services/Factory/BaseFactory.cs:65` |
| engine_or_io | private | `NebulaImpostor.DestroyOwned` | `Components/Environment/NebulaImpostor.cs:124` |
| engine_or_io | private | `ViewPool.DestroyView` | `Services/Pooling/ViewPool.cs:66` |
| engine_or_io | private | `ShipSpawnPoints.SampleSectorAngle` | `Services/ShipSpawning/ShipSpawnPoints.cs:306` |
| mapping | private | `UnitCombatProfileCatalog.SuperlaserMultiplier` | `Services/Enemy/UnitCombatProfileCatalog.cs:119` |
| mapping | private | `FactionUi.MatchesCategory` | `Entities/Faction/Ui/FactionUi.cs:495` |
| mapping | public | `PlanetSelectionPopupUi.GetPlanetName` | `Entities/Popups/PlanetSelectionPopupUi.cs:80` |
| mapping | public | `HostCommandReceiver.IssuerOf` | `Services/Networking/HostCommandReceiver.cs:42` |
| mapping | private | `BattleOutcomeNotifier.Text` | `Services/BattleNotifications/BattleOutcomeNotifier.cs:27` |
| mapping | private | `TutorialSetupModel.ToOccupant` | `Entities/MainMenu/Tutorial/TutorialSetupModel.cs:86` |
| global_state | internal | `BattlePerformanceCapture.InterruptHitchWindow` | `Services/Timing/BattlePerformanceCapture.cs:248` |
| global_state | internal | `BattlePerformanceCapture.StopHitchMonitoring` | `Services/Timing/BattlePerformanceCapture.cs:255` |
| global_state | internal | `BattlePerformanceCapture.TryObserveHitchFrame` | `Services/Timing/BattlePerformanceCapture.cs:233` |
| global_state | private | `BattlePerformanceCapture.GetOrCreateInstance` | `Services/Timing/BattlePerformanceCapture.cs:289` |

- Excluded Burst/job helpers (14): `FogFadeJob.Step`, `FogRevealJob.Distance`, `NavMeshEscapeJob.CanConnect`, `ShipSpacingJob.Advance`, `ShipSpacingJob.CoincidentDirection`, `ShipSpacingJob.HashOccupant`, `ShipSpacingJob.SlideGoal`, `WeaponFacingSweepJob.GetTurn`, `WeaponFacingSweepJob.KeepsTargetAhead`, `WeaponTargetSelectionJob.GetPassCount`, `WeaponTargetSelectionJob.IsPreferred`, `WeaponTargetSelectionJob.MatchesDoomedTier`, `WeaponTargetSelectionJob.MatchesPass`, `WeaponTargetSelectionJob.MatchesPreference`
- Static mutable fields in non-static types (6): `MatchNebula._previousVariant` (Components/Environment/MatchNebula.cs:13), `EnemyShipTaskGroup._nextGroupId` (Services/Enemy/EnemyShipTaskGroup.cs:20), `ShipTangentFailureSnapshot._captureIndex` (Services/ShipNavigation/ShipTangentFailureSnapshot.cs:13), `BattleBuiltinRecorders._dumped` (Services/Timing/BattleBuiltinRecorders.cs:37), `BattlePerformanceCapture._instance` (Services/Timing/BattlePerformanceCapture.cs:177), `BattlePerformanceCapture._reportWrite` (Services/Timing/BattlePerformanceCapture.cs:180)

## Unbraced control statements

### Per folder

| Folder | Bodies | same line | next line |
|---|---|---|---|
| `Services/Enemy` | 1376 | 925 | 451 |
| `Services/Networking` | 393 | 298 | 95 |
| `Entities/EnemyFaction` | 342 | 242 | 100 |
| `Entities/Map` | 319 | 126 | 193 |
| `Components/Weapon` | 276 | 216 | 60 |
| `Services/ShipNavigation` | 239 | 182 | 57 |
| `Services/Tutorial` | 229 | 161 | 68 |
| `Services/ShipAbilities` | 218 | 159 | 59 |
| `Entities/MainMenu` | 186 | 160 | 26 |
| `Components/ViewComponents` | 177 | 154 | 23 |
| `Services/Audio` | 163 | 136 | 27 |
| `Entities/Ship` | 161 | 113 | 48 |
| `Services/Saves` | 155 | 48 | 107 |
| `Services/UnitOrders` | 144 | 95 | 49 |
| `Components/Ship` | 128 | 96 | 32 |
| `Entities/Faction` | 117 | 73 | 44 |
| `Entities/ShipUi` | 113 | 57 | 56 |
| `Components/Squadron` | 101 | 81 | 20 |
| `Services/TacticalMarkers` | 93 | 72 | 21 |
| `Entities/Squadron` | 87 | 72 | 15 |
| `Components/Health` | 75 | 55 | 20 |
| `Entities/BaseEntity` | 74 | 66 | 8 |
| `Services/VContainer` | 64 | 32 | 32 |
| `Services/BattleNotifications` | 62 | 47 | 15 |
| `Entities/MiniMap` | 61 | 52 | 9 |
| `Entities/Tooltip` | 57 | 42 | 15 |
| `Components/Environment` | 52 | 38 | 14 |
| `Entities/SuperWeapon` | 51 | 40 | 11 |
| `Services/Timing` | 50 | 38 | 12 |
| `Services/Input` | 49 | 28 | 21 |

### Top 30 files

| Bodies | same line | File |
|---|---|---|
| 304 | 216 | `Services/Enemy/EnemyStrategicContextBuilder.cs` |
| 150 | 96 | `Services/Enemy/EnemyTaskForceExecutor.cs` |
| 125 | 79 | `Services/Enemy/EnemySquadronCommander.cs` |
| 113 | 86 | `Components/Weapon/WeaponComponent.cs` |
| 113 | 59 | `Services/Enemy/EnemyProductionStrategy.cs` |
| 89 | 58 | `Services/Enemy/EnemyShipTaskGroupPlanner.cs` |
| 78 | 63 | `Services/Networking/Online/OnlineMatchService.cs` |
| 69 | 49 | `Services/UnitOrders/UnitOrderService.cs` |
| 64 | 9 | `Services/Saves/BattleSaveValidator.cs` |
| 59 | 44 | `Entities/EnemyFaction/Models/Objectives/EnemyZoneAllocator.cs` |
| 59 | 51 | `Entities/Squadron/Squadron.cs` |
| 56 | 39 | `Services/Enemy/EnemySquadronCaptureAssignments.cs` |
| 54 | 32 | `Services/Enemy/EnemyStructurePlacementService.cs` |
| 50 | 35 | `Services/Tutorial/HintService.cs` |
| 49 | 39 | `Services/Enemy/AiOrderDeduplicator.cs` |
| 48 | 39 | `Services/ShipAbilities/ShipAbilityService.cs` |
| 47 | 26 | `Entities/EnemyFaction/Controllers/EnemyFactionController.cs` |
| 44 | 36 | `Services/Audio/FactionAnnouncementService.cs` |
| 44 | 33 | `Services/Enemy/EnemyZoneObjectiveCollector.cs` |
| 43 | 40 | `Services/Audio/ShipSfxService.cs` |
| 41 | 27 | `Entities/Ship/Orders/ShipOrderRunner.cs` |
| 37 | 35 | `Entities/BaseEntity/Orders/PaceCluster.cs` |
| 37 | 20 | `Services/UnitOrders/PlayerOrderInputHandler.cs` |
| 36 | 18 | `Entities/ShipUi/ShipUiController.cs` |
| 36 | 28 | `Entities/SuperWeapon/Controller/SuperWeaponPresenter.cs` |
| 35 | 17 | `Services/Enemy/EnemyRecoveryAnchor.cs` |
| 35 | 23 | `Services/Enemy/EnemySiteConstructionController.cs` |
| 34 | 26 | `Components/Ship/Movement/ShipMoveComponent.cs` |
| 33 | 23 | `Components/Health/HealthModel.cs` |
| 33 | 25 | `Entities/EnemyFaction/Models/EnemyDefenseStrategy.cs` |

## Member order deviations

### Top 30 files (count of late state members)

| Late members | File | Rules broken |
|---|---|---|
| 164 | `Services/Enemy/EnemyStrategicContextBuilder.cs` | const_after_fields, field_after_method |
| 75 | `Services/Enemy/EnemyTaskForceExecutor.cs` | const_after_fields, field_after_method |
| 36 | `Entities/MainMenu/Skirmish/SkirmishUi.cs` | const_after_fields, serialized_after_state |
| 34 | `Entities/MainMenu/Settings/SettingsUi.cs` | serialized_after_state |
| 26 | `Entities/Faction/Ui/FactionUi.cs` | field_after_method, serialized_after_state |
| 24 | `Services/Networking/Online/OnlineMatchService.cs` | field_after_method |
| 23 | `Entities/CoreGameUi/CoreGameUi.cs` | field_after_method, serialized_after_state |
| 21 | `Entities/EnemyFaction/Controllers/EnemyFactionController.cs` | field_after_method |
| 19 | `Services/Enemy/EnemyProductionStrategy.cs` | const_after_fields, field_after_method |
| 19 | `Services/Enemy/TeamAiCooperation.cs` | const_after_fields, field_after_method, serialized_after_state |
| 18 | `Services/Networking/Diagnostics/NetworkStatsCollector.cs` | field_after_method |
| 18 | `Services/VContainer/Lifecycle/OrderedLifecycleCoordinator.cs` | field_after_method |
| 17 | `Components/ViewComponents/Wreck/UnitWreckView.cs` | const_after_fields |
| 16 | `Components/Hangar/HangarComponent.cs` | field_after_method, serialized_after_state |
| 16 | `Components/Weapon/TargetSelectionCapture.cs` | field_after_method |
| 16 | `Entities/MiniMap/MiniMapUiController.cs` | field_after_method |
| 15 | `Services/ShipAbilities/Abilities/IonPulse/IonPulseAbility.cs` | field_after_method |
| 14 | `Entities/ShipUi/ShipSelectionGroupUi.cs` | serialized_after_state |
| 12 | `Entities/ShipUi/ShipUi.cs` | serialized_after_state |
| 12 | `Services/Enemy/EnemySquadronCommander.cs` | const_after_fields, field_after_method |
| 12 | `Services/Radar/RadarScanService.cs` | field_after_method |
| 12 | `Services/ShipNavigation/ShipSpacingCoordinator.cs` | serialized_after_state |
| 11 | `Services/Enemy/EnemyStructurePlacementService.cs` | const_after_fields, field_after_method |
| 11 | `Services/ShipAbilities/Abilities/Superlaser/SuperlaserSettings.cs` | field_after_method |
| 11 | `Services/ShipAbilities/AutoPowerCombatSnapshot.cs` | field_after_method |
| 10 | `Entities/BaseEntity/Orders/AttackMoveEngagement.cs` | const_after_fields, field_after_method |
| 10 | `Entities/Faction/Ui/FactionUnitUi.cs` | serialized_after_state |
| 10 | `Services/Enemy/EnemyShipTaskGroupPlanner.cs` | field_after_method |
| 9 | `Entities/Reinforcement/ReinforcementUi.cs` | serialized_after_state |
| 9 | `Services/Enemy/ShipOrderTelemetry.cs` | field_after_method |

### `[SerializeField]` declared after private state (58 files)

`DamageMatrixData.cs`, `FogVisibilityComponent.cs`, `HangarComponent.cs`, `HealthComponent.cs`, `ShipMoveComponent.cs`, `SquadronFlightComponent.cs`, `SquadronHealthComponent.cs`, `SafeAreaHelper.cs`, `TooltipTrigger.cs`, `HardPoint.cs`, `IonStunView.cs`, `MissileInterceptorHardPoint.cs`, `Shield.cs`, `WeaponHardPoint.cs`, `DrawCircle.cs`, `FighterHardPoint.cs`, `BeamShot.cs`, `IonPulseShot.cs`, `MissileShot.cs`, `MuzzleFlashView.cs`, `ShotEffect.cs`, `WeaponComponent.cs`, `CaptureSiteComponent.cs`, `CoreGameUi.cs`, `DefendPlatform.cs`, `EconomyUi.cs`, `EnemyZoneCaution.cs`, `FactionUi.cs`, `FactionUnitUi.cs`, `ShipBuildUi.cs`, `MainMenuUi.cs`, `SettingsUi.cs`, `SkirmishUi.cs`, `MapLayoutView.cs`, `PauseMenuUi.cs`, `MarkView.cs`, `MiniMapObstacleView.cs`, `MiningFacility.cs`, `PlanetSuperWeaponOrigin.cs`, `AcceptPopupUi.cs`, `ReinforcementUi.cs`, `SpawnShipUi.cs`, `UnitSpawnView.cs`, `ReinforcementZoneComponent.cs`, `Ship.cs`, `ShipAbilityBarUi.cs`, `ShipAbilityButtonUi.cs`, `ShipGroupUi.cs`, `ShipSelectionGroupUi.cs`, `ShipUi.cs`, `SpaceStation.cs`, `Squadron.cs`, `CameraService.cs`, `TeamAiCooperation.cs`, `ReinforcementZonesSystem.cs`, `FieldRepairService.cs`, `ShipNavigationCache.cs`, `ShipSpacingCoordinator.cs`

### Per folder (files with a state-order flag)

| Folder | Files |
|---|---|
| `Services/Enemy` | 20 |
| `Components/ViewComponents` | 15 |
| `Services/ShipAbilities` | 8 |
| `Entities/MainMenu` | 7 |
| `Components/Weapon` | 6 |
| `Entities/Ship` | 6 |
| `Services/Networking` | 6 |
| `Entities/EnemyFaction` | 5 |
| `Entities/ShipUi` | 5 |
| `Entities/Faction` | 4 |
| `Entities/MiniMap` | 4 |
| `Entities/Reinforcement` | 3 |
| `Services/ShipNavigation` | 3 |
| `Components/Health` | 2 |
| `Components/Ship` | 2 |
| `Components/Squadron` | 2 |
| `Components/Ui` | 2 |
| `Entities/Capture` | 2 |
| `Entities/CoreGameUi` | 2 |
| `Entities/Map` | 2 |
## Enum conversions (raw hits by kind)

### switch_enum_to_enum (20)

- `Entities/CaptureSites/SiteFacilityTypeExtensions.cs`: 10, 11, 12, 13, 14, 15
- `Entities/MainMenu/Skirmish/SkirmishModel.cs`: 258, 259, 260
- `Entities/MainMenu/Tutorial/TutorialSetupModel.cs`: 88, 89, 90, 91
- `Entities/MiniMap/Presenter/MiniMapUnitMarkerPresenter.cs`: 110, 111, 112
- `Services/Audio/SelectionSfx.cs`: 65, 66
- `Services/UnitOrders/OrderCursorService.cs`: 66, 72

### enum_concat (12)

- `Entities/DefendPlatform/DefendPlatformAssets.cs`: 13, 25
- `Entities/Ship/Orders/ShipOrderRunner.cs`: 586
- `Entities/Ship/ShipFactory.cs`: 46
- `Entities/SpaceStation/SpaceStationFactory.cs`: 48
- `Entities/Squadron/SquadronFactory.cs`: 41, 43
- `Services/Repository/BattleAssetPreload.cs`: 63, 94
- `Services/Saves/BattleSaveValidator.cs`: 296, 334, 344

### switch_enum_to_string (106)

- `Entities/CaptureSites/CaptureSiteComponent.cs`: 155, 156, 163, 164, 169, 172
- `Entities/DefendPlatform/DefendPlatformAssets.cs`: 7, 8, 9, 10, 19, 20, 21, 22
- `Entities/EndGameUi/EndGameUi.cs`: 59, 60, 61
- `Entities/Faction/Ui/FactionUi.cs`: 434, 435, 436
- `Entities/Faction/Ui/ResearchTooltipContent.cs`: 45, 46, 61, 62, 63, 64, 65, 66, 67
- `Entities/MainMenu/Online/OnlineErrorText.cs`: 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25
- `Entities/MainMenu/Settings/SettingsDisplayEditor.cs`: 48, 49
- `Entities/MiniMap/MiniMapUiController.cs`: 194, 195, 196, 197, 198, 199, 200, 201, 202, 203, 210, 211
- `Entities/MiningFacility/MiningFacilityAssets.cs`: 9, 10, 11, 12
- `Entities/Popups/PlanetSelectionPopupUi.cs`: 82, 83, 84, 85, 86
- `Entities/ReinforcementZones/ReinforcementZoneComponent.cs`: 108, 109, 116, 117, 118
- `Entities/Saves/SaveBrowserUi.cs`: 187, 188
- `Entities/TacticalMarkers/WorldMarkerController.cs`: 77, 78, 79
- `Entities/Tooltip/UnitTooltipContent.cs`: 46, 47, 48, 54, 55, 56, 57, 58
- `Entities/UnitActions/Controller/UnitActionsPresenter.cs`: 103, 104, 105, 106, 107, 108, 109, 110
- `Services/Analytics/UgsAnalyticsService.cs`: 122, 123, 124
- `Services/BattleNotifications/BattleOutcomeNotifier.cs`: 31, 32, 33
- `Services/BattleNotifications/SuperWeaponNotifier.cs`: 77, 78, 79
- `Services/Graphics/GraphicsUpscalerSupport.cs`: 63, 64, 65, 66

### enum_ToString (67)

- `Components/Hangar/HangarComponent.cs`: 244, 272
- `Entities/CoreGameUi/BattleOpponentLabels.cs`: 30
- `Entities/Faction/Model/FactionDisplayNames.cs`: 8
- `Entities/Faction/Ui/FactionUi.cs`: 437
- `Entities/Game/SurvivalHudUi.cs`: 44
- `Entities/MainMenu/Simulation/SimulationSetupUiController.cs`: 26, 36
- `Entities/Map/BattleMapTelemetry.cs`: 36, 37, 38, 39, 41, 42
- `Entities/MiniMap/MiniMapUiController.cs`: 206
- `Entities/Popups/PlanetSelectionPopupUi.cs`: 87
- `Entities/Saves/SaveBrowserUi.cs`: 164
- `Entities/Squadron/Squadron.cs`: 885
- `Entities/Tooltip/UnitTooltipContent.cs`: 49, 59
- `Entities/UnitActions/Controller/UnitActionsPresenter.cs`: 115
- `Services/Analytics/UgsAnalyticsService.cs`: 35, 36, 37, 38, 39, 40, 53, 55, 56, 72, 74
- `Services/CaptureSites/CaptureSitesSystem.cs`: 280
- `Services/Diagnostics/UnityCrashContext.cs`: 34, 35, 36, 37, 44
- `Services/Enemy/EnemyAiTelemetry.cs`: 171, 213
- `Services/Enemy/EnemyProductionStrategy.cs`: 1581, 1582, 1598, 1599, 1795, 1796, 1860, 1885
- `Services/Enemy/EnemySuperWeaponController.cs`: 108, 125, 142, 152
- `Services/Networking/Diagnostics/HostShipSpeedStats.cs`: 41, 43
- `Services/Networking/Diagnostics/NetworkStatsCollector.cs`: 86
- `Services/Networking/Diagnostics/NetworkStatsFiles.cs`: 136
- `Services/Networking/Online/OnlineMatchService.cs`: 292, 309
- `Services/Reinforcement/DefendPlatformReinforcementPlacement.cs`: 52
- `Services/Reinforcement/MiningFacilityReinforcementPlacement.cs`: 52
- `Services/Saves/JsonBattleSaveRepository.cs`: 88
- `Services/Saves/ReinforcementSaveSource.cs`: 105, 112
- `Services/ShipAbilities/AutoPowerTelemetry.cs`: 94, 97
- `Services/Tooltip/TooltipStat.cs`: 15

### enum_api_Parse (3)

- `Entities/SuperWeapon/Controller/SuperWeaponPresenter.cs`: 202
- `Entities/UnitActions/Controller/UnitActionsPresenter.cs`: 92
- `Services/Settings/DisplaySettingsData.cs`: 21

### enum_api_TryParse (1)

- `Services/Settings/DisplaySettingsData.cs`: 66

### enum_api_GetNames (2)

- `Entities/MainMenu/Skirmish/SkirmishUi.cs`: 218
- `Entities/MainMenu/Survival/SurvivalUi.cs`: 63

### nameof_enum_member (2)

- `Services/Settings/DisplaySettingsData.cs`: 10, 68

### cast_to_enum (95)

- `Components/Ship/EngineGlow/EngineGlowUserValue.cs`: 31
- `Entities/CaptureSites/CaptureSiteBuildUiController.cs`: 118
- `Entities/CinematicCamera/Model/CinematicShotSequencer.cs`: 51, 55
- `Entities/Faction/Controller/Requests/UnitRequestKey.cs`: 42, 43, 46, 48, 50, 52
- `Entities/Game/BattleUnitLoss.cs`: 24, 25, 26, 29, 30
- `Entities/Game/SurvivalWaveEntry.cs`: 15
- `Entities/MainMenu/Online/OnlineSkirmishLobbyUiController.cs`: 187, 199, 206, 207, 208, 226, 228, 230, 282
- `Entities/MainMenu/Online/OnlineSurvivalLobbyUiController.cs`: 155, 244
- `Entities/MainMenu/Settings/SettingsDraftEditor.cs`: 103
- `Entities/MainMenu/Skirmish/SkirmishLobbySeating.cs`: 90, 91
- `Entities/MainMenu/Skirmish/SkirmishModel.cs`: 162, 163, 164
- `Entities/MainMenu/Skirmish/SkirmishRouteUiController.cs`: 120, 128, 138, 139, 155, 160, 165
- `Entities/MainMenu/Skirmish/SkirmishUi.cs`: 336
- `Entities/MainMenu/Survival/SurvivalModel.cs`: 43, 44, 45, 46, 47
- `Entities/MainMenu/Survival/SurvivalRouteUiController.cs`: 65, 67
- `Entities/MainMenu/Tutorial/TutorialRouteUiController.cs`: 82
- `Entities/MiniMap/Ui/MarkView.cs`: 69
- `Entities/Popups/PlanetSelectionPopupUi.cs`: 120
- `Entities/ShipUi/ShipUiController.cs`: 441
- `Entities/TacticalMarkers/MarkerInputController.cs`: 99
- `Entities/TacticalMarkers/MarkerRadialUi.cs`: 29, 59
- `Entities/TacticalMarkers/MiniMapMarkerPresenter.cs`: 28
- `Entities/Units/UnitTypeId.cs`: 18, 22, 41
- `Services/Enemy/EnemyProductionStrategy.cs`: 1554
- `Services/Networking/Messages/PlayerCommandSerialization.cs`: 54, 83, 99, 100, 111, 130, 140, 153, 166
- `Services/Networking/Online/ReconnectSessionStore.cs`: 77
- `Services/Saves/BattleSaveValidator.cs`: 498, 499, 500, 501, 503, 504, 505, 506, 507, 508, 510, 511
- `Services/Saves/StructureSave.cs`: 30, 31, 32
- `Services/Saves/UnitRequestSave.cs`: 41
- `Services/Settings/DisplaySettingsData.cs`: 21

- Not listed: 76 log/exception interpolations, 51 `Enum.IsDefined`/`GetValues` (group e).
