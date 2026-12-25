# Test inventory

Static source inventory: **2026-12-04** (after refactor wave W8). No tests were run.

Writing rules (no tuned-value assertions, relational patterns): vault `Rules/TEST_GUIDELINES`.

## Scope and counts

- `Assets/Scripts/Tests/Editor`: **442 fixture source files** named `*Tests.cs`; compiled into the predefined Editor assembly (no local `.asmdef`).
- `Assets/Scripts/Tests`: **503 C# files** total, including support classes, benchmark implementations, and fixture wrappers.
- Benchmark coverage: two abstract test bases, instantiated by four concrete Editor/player fixture wrappers in two separate assemblies.
- Tooling coverage: eight Python test modules and three PowerShell regression scripts.
- Counts describe source files, not discovered/runnable NUnit cases. Parameterized fixtures, `[TestCase]`, `[TestCaseSource]`, `[Values]`, inheritance, and explicit selection change runtime counts.
- Source scan found no `[Ignore]`, `Assert.Ignore`, or `Assert.Inconclusive` in the project test tree. Benchmark setup uses `Assume.That(BurstCompiler.IsEnabled, ...)`, which can prevent benchmark execution when Burst is disabled.

### Added by the Clean Architecture refactor (W0–W8, 2026-12-02 … 2026-12-04)

- `Core`: `DependencyDirectionTests` (W0-a, module rules R1–R7 + `DependencyExceptions.txt`), `UiLoadKeyAddressablesTests`, `ClassNameDataAssetAddressablesTests`, `MirrorMessageIdSnapshotTests`, `ShipAbilityCatalogSerializeReferenceTests` (W0-b rename safety), `TelemetryLogTests` (W2).
- `Composition`: `BattleScopeTickOrderSnapshotTests` (W0-c; Battle, Survival and Simulation order snapshots added in W5).
- `Ships`: `ShipPrefabCharacterizationTests` (W0-c).
- W8-d0 lock-in tests (unit and structure death handlers) were added inside `Core/RealEntityCompositionTests.cs` (`Composition`), not as a new file.
- Same period, feature work outside the refactor: `EnemyAi/FleetPlanSavingTests`.

### Added by the Underworld import (2026-12-22)

- `Combat`: `WeaponSalvoPairTests`, `WeaponBlastTests`. `Ships`: `AggressorSuperweaponTests`.

## Fixture categories

Counts are fixture source files carrying a category on the class or on one of its tests. A file can belong to multiple categories or provide multiple fixture instances; totals are not additive. Folder names do not always match categories.

| Category | Fixture files |
|---|---:|
| `Abilities` | 21 |
| `Audio` | 15 |
| `Balance` | 13 |
| `BattleInput` | 37 |
| `Capture` | 12 |
| `Combat` | 34 |
| `Composition` | 2 |
| `Core` | 35 |
| `Economy` | 16 |
| `EditorPlayMode` | 6 |
| `EnemyAi` | 47 |
| `GameFlow` | 21 |
| `Health` | 15 |
| `Map` | 20 |
| `MapExhaustive` | 2 |
| `MapGeneration` | 4 |
| `MapSpaceDust` | 1 |
| `MusicReplacement` | 2 |
| `Navigation` | 31 |
| `NavigationExhaustive` | 1 |
| `Networking` | 18 |
| `Ships` | 47 |
| `Simulation` | 7 |
| `Squadrons` | 24 |
| `Ui` | 46 |
| `Vision` | 7 |

## Explicit suites

- `Navigation/ShipTangentCapturedGeometryTests.cs`: `Battle7145_…` and `Battle10694_…` (~11 s each) are explicit; they run in the explicit `Navigation` sweep.
- `GameFlow/BattleOutcomeServiceTests.Profile_Collection`: the 500 and 1000 cases are explicit; the 100 case runs normally.
- `Benchmarks/Editor/EditorBranchVariantBenchmarks.cs`: explicit; category `Performance`.
- `Core/RealEntityCompositionTests.cs` is not explicit but has its own `Composition` category so `Core` runs stay short.

- `Map/MapLayoutGeneratorTests.cs`: quick `MapGeneration` and exhaustive `MapExhaustive` fixture instances; both explicit.
- `Map/MapArchetypeGenerationTests.cs`: quick `MapGeneration` and exhaustive `MapExhaustive` fixture instances; both explicit.
- `Navigation/ShipArchetypeRouteSweepTests.cs`: quick `Navigation` and exhaustive `NavigationExhaustive` fixture instances; both explicit.
- `EditorPlayMode` (explicit): tests that `yield return new EnterPlayMode()` from EditMode. Each Play Mode entry reloads the domain mid-run, so standard runs exclude them; `Tools/Tests/Run-EditModeTests.ps1` runs them as a separate second pass.
  - Whole fixtures: `Audio/AudioSettingsApplierTests.cs`, `Map/BattleMapLoaderHazardTests.cs`.
  - Single tests: `MusicServiceTests.Tick_AdvancesBetweenStreamedBattleTracks`, `LoadingUiIsolationTests.LoadingCircleRotatesWhileGameTimeIsPaused`, `SkirmishUiPrefabTests.OccupantPopup_RosterChangeRejectsOldChoicesAndPreservesFreshKick`, `SteamInviteUiPrefabTests.FriendPicker_CoveringCollapsesDropdownImmediatelyAndPreservesSelection`.
- `MapGeneration` also appears on a non-explicit fixture; category membership alone does not imply an explicit test.
- Follow `AGENTS.md` for execution authorization and exact category selection. Inventory does not authorize running tests.

## Editor fixture files

All paths below are relative to `Assets/Scripts/Tests/Editor/`.

### Abilities (20)

- [AbilityTargetClaimsTests.cs](../../Assets/Scripts/Tests/Editor/Abilities/AbilityTargetClaimsTests.cs)
- [AbilityTargetCoordinatorTests.cs](../../Assets/Scripts/Tests/Editor/Abilities/AbilityTargetCoordinatorTests.cs)
- [AutoPowerRulesTests.cs](../../Assets/Scripts/Tests/Editor/Abilities/AutoPowerRulesTests.cs)
- [BeamColorDataTests.cs](../../Assets/Scripts/Tests/Editor/Abilities/BeamColorDataTests.cs)
- [CheatPresenterTests.cs](../../Assets/Scripts/Tests/Editor/Abilities/CheatPresenterTests.cs)
- [CheatServiceTests.cs](../../Assets/Scripts/Tests/Editor/Abilities/CheatServiceTests.cs)
- [HarmonicBombTests.cs](../../Assets/Scripts/Tests/Editor/Abilities/HarmonicBombTests.cs)
- [IonPulseTargetPriorityTests.cs](../../Assets/Scripts/Tests/Editor/Abilities/IonPulseTargetPriorityTests.cs)
- [PowerToMainBatteriesTests.cs](../../Assets/Scripts/Tests/Editor/Abilities/PowerToMainBatteriesTests.cs)
- [ShieldAbilityMigrationTests.cs](../../Assets/Scripts/Tests/Editor/Abilities/ShieldAbilityMigrationTests.cs)
- [ShipAbilityAudioTransitionTests.cs](../../Assets/Scripts/Tests/Editor/Abilities/ShipAbilityAudioTransitionTests.cs)
- [ShipAbilityCatalogTests.cs](../../Assets/Scripts/Tests/Editor/Abilities/ShipAbilityCatalogTests.cs)
- [ShipAbilityFactoryTests.cs](../../Assets/Scripts/Tests/Editor/Abilities/ShipAbilityFactoryTests.cs)
- [ShipAbilityPerformanceTests.cs](../../Assets/Scripts/Tests/Editor/Abilities/ShipAbilityPerformanceTests.cs)
- [ShipAbilityServiceTests.cs](../../Assets/Scripts/Tests/Editor/Abilities/ShipAbilityServiceTests.cs)
- [ShipAbilitySubsystemAvailabilityTests.cs](../../Assets/Scripts/Tests/Editor/Abilities/ShipAbilitySubsystemAvailabilityTests.cs)
- [ShipAbilitySymmetryTests.cs](../../Assets/Scripts/Tests/Editor/Abilities/ShipAbilitySymmetryTests.cs)
- [SuperWeaponTests.cs](../../Assets/Scripts/Tests/Editor/Abilities/SuperWeaponTests.cs)
- [SuperlaserTargetRuleTests.cs](../../Assets/Scripts/Tests/Editor/Abilities/SuperlaserTargetRuleTests.cs)
- [TractorBeamSettingsTests.cs](../../Assets/Scripts/Tests/Editor/Abilities/TractorBeamSettingsTests.cs)

### AloImport (1)

- [AloEditorOperationTests.cs](../../Assets/Scripts/Tests/Editor/AloImport/AloEditorOperationTests.cs)

### Audio (15)

- [AudioSettingsApplierTests.cs](../../Assets/Scripts/Tests/Editor/Audio/AudioSettingsApplierTests.cs)
- [FactionAnnouncementTests.cs](../../Assets/Scripts/Tests/Editor/Audio/FactionAnnouncementTests.cs)
- [FactionAudioAssetTests.cs](../../Assets/Scripts/Tests/Editor/Audio/FactionAudioAssetTests.cs)
- [FactionAudioDomainEventTests.cs](../../Assets/Scripts/Tests/Editor/Audio/FactionAudioDomainEventTests.cs)
- [HardPointDamageAudioTests.cs](../../Assets/Scripts/Tests/Editor/Audio/HardPointDamageAudioTests.cs)
- [MenuFactionAudioTests.cs](../../Assets/Scripts/Tests/Editor/Audio/MenuFactionAudioTests.cs)
- [MusicReplacementAssetTests.cs](../../Assets/Scripts/Tests/Editor/Audio/MusicReplacementAssetTests.cs)
- [MusicServiceTests.cs](../../Assets/Scripts/Tests/Editor/Audio/MusicServiceTests.cs)
- [ShipAmbienceJobTests.cs](../../Assets/Scripts/Tests/Editor/Audio/ShipAmbienceJobTests.cs)
- [ShipEngineAudioModelTests.cs](../../Assets/Scripts/Tests/Editor/Audio/ShipEngineAudioModelTests.cs)
- [ShipSfxBudgetTests.cs](../../Assets/Scripts/Tests/Editor/Audio/ShipSfxBudgetTests.cs)
- [ShipSfxDataCoverageTests.cs](../../Assets/Scripts/Tests/Editor/Audio/ShipSfxDataCoverageTests.cs)
- [ShipShieldAudioStateTests.cs](../../Assets/Scripts/Tests/Editor/Audio/ShipShieldAudioStateTests.cs)
- [SuperWeaponAudioTests.cs](../../Assets/Scripts/Tests/Editor/Audio/SuperWeaponAudioTests.cs)
- [WorldMarkerAudioRoutingTests.cs](../../Assets/Scripts/Tests/Editor/Audio/WorldMarkerAudioRoutingTests.cs)

### Balance (13)

- [BalanceCompareOrderTests.cs](../../Assets/Scripts/Tests/Editor/Balance/BalanceCompareOrderTests.cs)
- [BalanceCompareSelectionTests.cs](../../Assets/Scripts/Tests/Editor/Balance/BalanceCompareSelectionTests.cs)
- [BalanceCompareTests.cs](../../Assets/Scripts/Tests/Editor/Balance/BalanceCompareTests.cs)
- [BalanceDpsEstimatorTests.cs](../../Assets/Scripts/Tests/Editor/Balance/BalanceDpsEstimatorTests.cs)
- [BalanceDraftTests.cs](../../Assets/Scripts/Tests/Editor/Balance/BalanceDraftTests.cs)
- [BalanceDraftUsageTests.cs](../../Assets/Scripts/Tests/Editor/Balance/BalanceDraftUsageTests.cs)
- [BalanceHardpointsPopupTests.cs](../../Assets/Scripts/Tests/Editor/Balance/BalanceHardpointsPopupTests.cs)
- [BalanceInventoryTests.cs](../../Assets/Scripts/Tests/Editor/Balance/BalanceInventoryTests.cs)
- [BalanceLayoutTests.cs](../../Assets/Scripts/Tests/Editor/Balance/BalanceLayoutTests.cs)
- [BalancePersistenceTests.cs](../../Assets/Scripts/Tests/Editor/Balance/BalancePersistenceTests.cs)
- [BalancePrefabTests.cs](../../Assets/Scripts/Tests/Editor/Balance/BalancePrefabTests.cs)
- [BalanceSharedMountTests.cs](../../Assets/Scripts/Tests/Editor/Balance/BalanceSharedMountTests.cs)
- [BalanceShieldRegenTiersViewTests.cs](../../Assets/Scripts/Tests/Editor/Balance/BalanceShieldRegenTiersViewTests.cs)

### BattleInput (33)

- [BattleInputPrefabTests.cs](../../Assets/Scripts/Tests/Editor/BattleInput/BattleInputPrefabTests.cs)
- [CameraInputBindingsTests.cs](../../Assets/Scripts/Tests/Editor/BattleInput/CameraInputBindingsTests.cs)
- [CameraNavigationTests.cs](../../Assets/Scripts/Tests/Editor/BattleInput/CameraNavigationTests.cs)
- [CameraPanBoostTests.cs](../../Assets/Scripts/Tests/Editor/BattleInput/CameraPanBoostTests.cs)
- [CameraZoomTests.cs](../../Assets/Scripts/Tests/Editor/BattleInput/CameraZoomTests.cs)
- [CinemaCameraLayerTests.cs](../../Assets/Scripts/Tests/Editor/BattleInput/CinemaCameraLayerTests.cs)
- [CinematicCameraModelTests.cs](../../Assets/Scripts/Tests/Editor/BattleInput/CinematicCameraModelTests.cs)
- [ControlGroupAssignmentFlowTests.cs](../../Assets/Scripts/Tests/Editor/BattleInput/ControlGroupAssignmentFlowTests.cs)
- [ControlGroupInputTests.cs](../../Assets/Scripts/Tests/Editor/BattleInput/ControlGroupInputTests.cs)
- [ControlGroupModelTests.cs](../../Assets/Scripts/Tests/Editor/BattleInput/ControlGroupModelTests.cs)
- [FocusFireSettingsTests.cs](../../Assets/Scripts/Tests/Editor/BattleInput/FocusFireSettingsTests.cs)
- [FocusFireSlotsTests.cs](../../Assets/Scripts/Tests/Editor/BattleInput/FocusFireSlotsTests.cs)
- [HighlightFacadeTests.cs](../../Assets/Scripts/Tests/Editor/BattleInput/HighlightFacadeTests.cs)
- [InputBindingServiceTests.cs](../../Assets/Scripts/Tests/Editor/BattleInput/InputBindingServiceTests.cs)
- [InputLockServiceTests.cs](../../Assets/Scripts/Tests/Editor/BattleInput/InputLockServiceTests.cs)
- [MarkerRadialModelTests.cs](../../Assets/Scripts/Tests/Editor/BattleInput/MarkerRadialModelTests.cs)
- [ModalRouteInputTests.cs](../../Assets/Scripts/Tests/Editor/BattleInput/ModalRouteInputTests.cs)
- [PauseMenuUiPrefabTests.cs](../../Assets/Scripts/Tests/Editor/BattleInput/PauseMenuUiPrefabTests.cs)
- [PlayerCommandSinkTests.cs](../../Assets/Scripts/Tests/Editor/BattleInput/PlayerCommandSinkTests.cs)
- [PlayerOrderInputHandlerTests.cs](../../Assets/Scripts/Tests/Editor/BattleInput/PlayerOrderInputHandlerTests.cs)
- [PointerGesturesTests.cs](../../Assets/Scripts/Tests/Editor/BattleInput/PointerGesturesTests.cs)
- [PointerOverUiTests.cs](../../Assets/Scripts/Tests/Editor/BattleInput/PointerOverUiTests.cs)
- [SelectionInputTests.cs](../../Assets/Scripts/Tests/Editor/BattleInput/SelectionInputTests.cs)
- [SelectionMarkerTests.cs](../../Assets/Scripts/Tests/Editor/BattleInput/SelectionMarkerTests.cs)
- [SelectionQueryTests.cs](../../Assets/Scripts/Tests/Editor/BattleInput/SelectionQueryTests.cs)
- [ShipSelectionReuseTests.cs](../../Assets/Scripts/Tests/Editor/BattleInput/ShipSelectionReuseTests.cs)
- [TacticalMarkerRegistryTests.cs](../../Assets/Scripts/Tests/Editor/BattleInput/TacticalMarkerRegistryTests.cs)
- [UiCancelRouterTests.cs](../../Assets/Scripts/Tests/Editor/BattleInput/UiCancelRouterTests.cs)
- [UnitActionsUiControllerTests.cs](../../Assets/Scripts/Tests/Editor/BattleInput/UnitActionsUiControllerTests.cs)
- [UnitHighlightSettingsTests.cs](../../Assets/Scripts/Tests/Editor/BattleInput/UnitHighlightSettingsTests.cs)
- [UnitHoverServiceTests.cs](../../Assets/Scripts/Tests/Editor/BattleInput/UnitHoverServiceTests.cs)
- [UnitOrderModelTests.cs](../../Assets/Scripts/Tests/Editor/BattleInput/UnitOrderModelTests.cs)
- [UnitOrderServiceTests.cs](../../Assets/Scripts/Tests/Editor/BattleInput/UnitOrderServiceTests.cs)

### BattleSimulator (5)

- [BattleBindingTests.cs](../../Assets/Scripts/Tests/Editor/BattleSimulator/BattleBindingTests.cs)
- [BattleRuleParityTests.cs](../../Assets/Scripts/Tests/Editor/BattleSimulator/BattleRuleParityTests.cs)
- [BattleSimulationTests.cs](../../Assets/Scripts/Tests/Editor/BattleSimulator/BattleSimulationTests.cs)
- [BattleSummaryTests.cs](../../Assets/Scripts/Tests/Editor/BattleSimulator/BattleSummaryTests.cs)
- [BattleWorkflowTests.cs](../../Assets/Scripts/Tests/Editor/BattleSimulator/BattleWorkflowTests.cs)

### Capture (11)

- [CaptureControlTests.cs](../../Assets/Scripts/Tests/Editor/Capture/CaptureControlTests.cs)
- [CaptureRingViewTests.cs](../../Assets/Scripts/Tests/Editor/Capture/CaptureRingViewTests.cs)
- [CaptureSiteBuildUiTests.cs](../../Assets/Scripts/Tests/Editor/Capture/CaptureSiteBuildUiTests.cs)
- [CaptureSiteModelTests.cs](../../Assets/Scripts/Tests/Editor/Capture/CaptureSiteModelTests.cs)
- [CaptureSiteTests.cs](../../Assets/Scripts/Tests/Editor/Capture/CaptureSiteTests.cs)
- [CaptureStrengthBuilderTests.cs](../../Assets/Scripts/Tests/Editor/Capture/CaptureStrengthBuilderTests.cs)
- [CaptureStrengthSamplerTests.cs](../../Assets/Scripts/Tests/Editor/Capture/CaptureStrengthSamplerTests.cs)
- [DefenseSatelliteContractTests.cs](../../Assets/Scripts/Tests/Editor/Capture/DefenseSatelliteContractTests.cs)
- [ReinforcementZoneModelTests.cs](../../Assets/Scripts/Tests/Editor/Capture/ReinforcementZoneModelTests.cs)
- [ReinforcementZonesSystemTests.cs](../../Assets/Scripts/Tests/Editor/Capture/ReinforcementZonesSystemTests.cs)
- [TargetSelectionCaptureTests.cs](../../Assets/Scripts/Tests/Editor/Capture/TargetSelectionCaptureTests.cs)

### Combat (33)

- [AttackMoveEngagementTests.cs](../../Assets/Scripts/Tests/Editor/Combat/AttackMoveEngagementTests.cs)
- [AttackSequenceStateTests.cs](../../Assets/Scripts/Tests/Editor/Combat/AttackSequenceStateTests.cs)
- [BeamVisualsTests.cs](../../Assets/Scripts/Tests/Editor/Combat/BeamVisualsTests.cs)
- [BoltFlightSchedulingTests.cs](../../Assets/Scripts/Tests/Editor/Combat/BoltFlightSchedulingTests.cs)
- [BoltParticleSimulationTests.cs](../../Assets/Scripts/Tests/Editor/Combat/BoltParticleSimulationTests.cs)
- [BomberTorpedoDamageTests.cs](../../Assets/Scripts/Tests/Editor/Combat/BomberTorpedoDamageTests.cs)
- [CombatAttackCoordinatorDueTests.cs](../../Assets/Scripts/Tests/Editor/Combat/CombatAttackCoordinatorDueTests.cs)
- [CombatAttackCoordinatorSelectionTests.cs](../../Assets/Scripts/Tests/Editor/Combat/CombatAttackCoordinatorSelectionTests.cs)
- [CombatMatchupTests.cs](../../Assets/Scripts/Tests/Editor/Combat/CombatMatchupTests.cs)
- [CombatModifiersTests.cs](../../Assets/Scripts/Tests/Editor/Combat/CombatModifiersTests.cs)
- [FactionDamageScaleTests.cs](../../Assets/Scripts/Tests/Editor/Combat/FactionDamageScaleTests.cs)
- [FullSalvoModifierTests.cs](../../Assets/Scripts/Tests/Editor/Combat/FullSalvoModifierTests.cs)
- [HitAccumulatorTests.cs](../../Assets/Scripts/Tests/Editor/Combat/HitAccumulatorTests.cs)
- [IncomingMissileTests.cs](../../Assets/Scripts/Tests/Editor/Combat/IncomingMissileTests.cs)
- [ModelMuzzleFlashTests.cs](../../Assets/Scripts/Tests/Editor/Combat/ModelMuzzleFlashTests.cs)
- [OverkillTargetingTests.cs](../../Assets/Scripts/Tests/Editor/Combat/OverkillTargetingTests.cs)
- [ShieldBoostFadeTests.cs](../../Assets/Scripts/Tests/Editor/Combat/ShieldBoostFadeTests.cs)
- [ShieldImpactBufferTests.cs](../../Assets/Scripts/Tests/Editor/Combat/ShieldImpactBufferTests.cs)
- [ShieldSurfaceClipParityTests.cs](../../Assets/Scripts/Tests/Editor/Combat/ShieldSurfaceClipParityTests.cs)
- [ShotEffectPoolLifecycleTests.cs](../../Assets/Scripts/Tests/Editor/Combat/ShotEffectPoolLifecycleTests.cs)
- [TargetOriginCaptureTests.cs](../../Assets/Scripts/Tests/Editor/Combat/TargetOriginCaptureTests.cs)
- [WeaponBlastTests.cs](../../Assets/Scripts/Tests/Editor/Combat/WeaponBlastTests.cs)
- [WeaponCadenceTests.cs](../../Assets/Scripts/Tests/Editor/Combat/WeaponCadenceTests.cs)
- [WeaponCandidateTests.cs](../../Assets/Scripts/Tests/Editor/Combat/WeaponCandidateTests.cs)
- [WeaponFacingSolverTests.cs](../../Assets/Scripts/Tests/Editor/Combat/WeaponFacingSolverTests.cs)
- [WeaponFiringRevealTests.cs](../../Assets/Scripts/Tests/Editor/Combat/WeaponFiringRevealTests.cs)
- [WeaponLoadoutBakeTests.cs](../../Assets/Scripts/Tests/Editor/Combat/WeaponLoadoutBakeTests.cs)
- [WeaponRangeTests.cs](../../Assets/Scripts/Tests/Editor/Combat/WeaponRangeTests.cs)
- [WeaponSalvoPairTests.cs](../../Assets/Scripts/Tests/Editor/Combat/WeaponSalvoPairTests.cs)
- [WeaponTargetSelectionDistanceParityTests.cs](../../Assets/Scripts/Tests/Editor/Combat/WeaponTargetSelectionDistanceParityTests.cs)
- [WeaponTargetSelectionJobTests.cs](../../Assets/Scripts/Tests/Editor/Combat/WeaponTargetSelectionJobTests.cs)
- [WeaponTaxonomyTests.cs](../../Assets/Scripts/Tests/Editor/Combat/WeaponTaxonomyTests.cs)
- [WeaponTurnRateTests.cs](../../Assets/Scripts/Tests/Editor/Combat/WeaponTurnRateTests.cs)

### Core (37)

- [AddressableHandleLoaderTests.cs](../../Assets/Scripts/Tests/Editor/Core/AddressableHandleLoaderTests.cs)
- [AssetMappingContextMenuTests.cs](../../Assets/Scripts/Tests/Editor/Core/AssetMappingContextMenuTests.cs)
- [AuditSharedOperationsTests.cs](../../Assets/Scripts/Tests/Editor/Core/AuditSharedOperationsTests.cs)
- [BattleAssetPreloaderTests.cs](../../Assets/Scripts/Tests/Editor/Core/BattleAssetPreloaderTests.cs)
- [BattleMemorySnapshotExporterTests.cs](../../Assets/Scripts/Tests/Editor/Core/BattleMemorySnapshotExporterTests.cs)
- [BattlePerformanceCaptureReportTests.cs](../../Assets/Scripts/Tests/Editor/Core/BattlePerformanceCaptureReportTests.cs)
- [BattleScopeTickOrderSnapshotTests.cs](../../Assets/Scripts/Tests/Editor/Core/BattleScopeTickOrderSnapshotTests.cs)
- [BattleSystemAttributionTests.cs](../../Assets/Scripts/Tests/Editor/Core/BattleSystemAttributionTests.cs)
- [BuildInfoTests.cs](../../Assets/Scripts/Tests/Editor/Core/BuildInfoTests.cs)
- [CachedAssetServiceTests.cs](../../Assets/Scripts/Tests/Editor/Core/CachedAssetServiceTests.cs)
- [ClassNameDataAssetAddressablesTests.cs](../../Assets/Scripts/Tests/Editor/Core/ClassNameDataAssetAddressablesTests.cs)
- [ContentCreationTests.cs](../../Assets/Scripts/Tests/Editor/Core/ContentCreationTests.cs)
- [ContentValidatorTests.cs](../../Assets/Scripts/Tests/Editor/Core/ContentValidatorTests.cs)
- [DependencyDirectionTests.cs](../../Assets/Scripts/Tests/Editor/Core/DependencyDirectionTests.cs)
- [DiagramToolingTests.cs](../../Assets/Scripts/Tests/Editor/Core/DiagramToolingTests.cs)
- [EntityBindingsTests.cs](../../Assets/Scripts/Tests/Editor/Core/EntityBindingsTests.cs)
- [EntityComponentLifecycleTests.cs](../../Assets/Scripts/Tests/Editor/Core/EntityComponentLifecycleTests.cs)
- [EntityFactoryLifecycleTests.cs](../../Assets/Scripts/Tests/Editor/Core/EntityFactoryLifecycleTests.cs)
- [EntityLocatorTests.cs](../../Assets/Scripts/Tests/Editor/Core/EntityLocatorTests.cs)
- [EntityOwnershipLifecycleTests.cs](../../Assets/Scripts/Tests/Editor/Core/EntityOwnershipLifecycleTests.cs)
- [FactionCatalogIdentityTests.cs](../../Assets/Scripts/Tests/Editor/Core/FactionCatalogIdentityTests.cs)
- [LifecycleContractTests.cs](../../Assets/Scripts/Tests/Editor/Core/LifecycleContractTests.cs)
- [MetallicSmoothnessPackerTests.cs](../../Assets/Scripts/Tests/Editor/Core/MetallicSmoothnessPackerTests.cs)
- [MirrorMessageIdSnapshotTests.cs](../../Assets/Scripts/Tests/Editor/Core/MirrorMessageIdSnapshotTests.cs)
- [PipelineViewLifecycleTests.cs](../../Assets/Scripts/Tests/Editor/Core/PipelineViewLifecycleTests.cs)
- [PlayerCoreInstallerTests.cs](../../Assets/Scripts/Tests/Editor/Core/PlayerCoreInstallerTests.cs)
- [PostTickLifecycleTests.cs](../../Assets/Scripts/Tests/Editor/Core/PostTickLifecycleTests.cs)
- [RealEntityCompositionTests.cs](../../Assets/Scripts/Tests/Editor/Core/RealEntityCompositionTests.cs)
- [SceneDataTests.cs](../../Assets/Scripts/Tests/Editor/Core/SceneDataTests.cs)
- [SerializedReferenceTests.cs](../../Assets/Scripts/Tests/Editor/Core/SerializedReferenceTests.cs)
- [ShipAbilityCatalogSerializeReferenceTests.cs](../../Assets/Scripts/Tests/Editor/Core/ShipAbilityCatalogSerializeReferenceTests.cs)
- [ShipClassExtensionsTests.cs](../../Assets/Scripts/Tests/Editor/Core/ShipClassExtensionsTests.cs)
- [SlowTickServiceTests.cs](../../Assets/Scripts/Tests/Editor/Core/SlowTickServiceTests.cs)
- [TelemetryLogTests.cs](../../Assets/Scripts/Tests/Editor/Core/TelemetryLogTests.cs)
- [TestCategoryCoverageTests.cs](../../Assets/Scripts/Tests/Editor/Core/TestCategoryCoverageTests.cs)
- [UiLoadKeyAddressablesTests.cs](../../Assets/Scripts/Tests/Editor/Core/UiLoadKeyAddressablesTests.cs)
- [UniqueIdGeneratorTests.cs](../../Assets/Scripts/Tests/Editor/Core/UniqueIdGeneratorTests.cs)
- [UnitCatalogParityTests.cs](../../Assets/Scripts/Tests/Editor/Core/UnitCatalogParityTests.cs)
- [UtilityGeometryTests.cs](../../Assets/Scripts/Tests/Editor/Core/UtilityGeometryTests.cs)
- [VContainerCompositionTests.cs](../../Assets/Scripts/Tests/Editor/Core/VContainerCompositionTests.cs)

### Economy (15)

- [DockShipPurchaseTests.cs](../../Assets/Scripts/Tests/Editor/Economy/DockShipPurchaseTests.cs)
- [DockShopUiTests.cs](../../Assets/Scripts/Tests/Editor/Economy/DockShopUiTests.cs)
- [EconomyModelTests.cs](../../Assets/Scripts/Tests/Editor/Economy/EconomyModelTests.cs)
- [EconomyTuningTests.cs](../../Assets/Scripts/Tests/Editor/Economy/EconomyTuningTests.cs)
- [FactionUnitAvailabilityTests.cs](../../Assets/Scripts/Tests/Editor/Economy/FactionUnitAvailabilityTests.cs)
- [PlayerFactionProductionTests.cs](../../Assets/Scripts/Tests/Editor/Economy/PlayerFactionProductionTests.cs)
- [ProductionAccessTests.cs](../../Assets/Scripts/Tests/Editor/Economy/ProductionAccessTests.cs)
- [ProductionServiceStationLossTests.cs](../../Assets/Scripts/Tests/Editor/Economy/ProductionServiceStationLossTests.cs)
- [ReinforcementDeployableCountTests.cs](../../Assets/Scripts/Tests/Editor/Economy/ReinforcementDeployableCountTests.cs)
- [ReinforcementFacingTests.cs](../../Assets/Scripts/Tests/Editor/Economy/ReinforcementFacingTests.cs)
- [ReinforcementInteractionTests.cs](../../Assets/Scripts/Tests/Editor/Economy/ReinforcementInteractionTests.cs)
- [ReinforcementPreviewRotationTests.cs](../../Assets/Scripts/Tests/Editor/Economy/ReinforcementPreviewRotationTests.cs)
- [ReinforcementSpawnRuleTests.cs](../../Assets/Scripts/Tests/Editor/Economy/ReinforcementSpawnRuleTests.cs)
- [ShipReinforcementUiPrefabTests.cs](../../Assets/Scripts/Tests/Editor/Economy/ShipReinforcementUiPrefabTests.cs)
- [UnitSpawnViewTests.cs](../../Assets/Scripts/Tests/Editor/Economy/UnitSpawnViewTests.cs)

### EnemyAi (45)

- [AiOrderDeduplicatorTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/AiOrderDeduplicatorTests.cs)
- [AllyAiMarkerDecisionTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/AllyAiMarkerDecisionTests.cs)
- [AllyAiMarkerObjectiveTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/AllyAiMarkerObjectiveTests.cs)
- [EnemyAllySiegeLatchTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/EnemyAllySiegeLatchTests.cs)
- [EnemyDecisionSchedulingTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/EnemyDecisionSchedulingTests.cs)
- [EnemyDecisionStabilityTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/EnemyDecisionStabilityTests.cs)
- [EnemyDefenseStrategyTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/EnemyDefenseStrategyTests.cs)
- [EnemyFactionControllerLifecycleTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/EnemyFactionControllerLifecycleTests.cs)
- [EnemyFleetPlanModelTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/EnemyFleetPlanModelTests.cs)
- [EnemyForwardSpawnAnchorsTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/EnemyForwardSpawnAnchorsTests.cs)
- [EnemyGroupRulesTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/EnemyGroupRulesTests.cs)
- [EnemyOrderRulesTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/EnemyOrderRulesTests.cs)
- [EnemyPatrolMemoryTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/EnemyPatrolMemoryTests.cs)
- [EnemyProductionDecisionModelTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/EnemyProductionDecisionModelTests.cs)
- [EnemyRecoveryAnchorTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/EnemyRecoveryAnchorTests.cs)
- [EnemyRecoveryLatchTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/EnemyRecoveryLatchTests.cs)
- [EnemyRepairPlatformRuleTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/EnemyRepairPlatformRuleTests.cs)
- [EnemyShipAbilityControllerTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/EnemyShipAbilityControllerTests.cs)
- [EnemySpotFacilityTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/EnemySpotFacilityTests.cs)
- [EnemySquadronCaptureAssignmentsTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/EnemySquadronCaptureAssignmentsTests.cs)
- [EnemyStationPressureTrackerTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/EnemyStationPressureTrackerTests.cs)
- [EnemyStrategicDecisionModelTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/EnemyStrategicDecisionModelTests.cs)
- [EnemyStrengthAndSpendRuleTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/EnemyStrengthAndSpendRuleTests.cs)
- [EnemyStrengthRatingTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/EnemyStrengthRatingTests.cs)
- [EnemyStrikeCycleModelTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/EnemyStrikeCycleModelTests.cs)
- [EnemyStrikeFallbackPointTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/EnemyStrikeFallbackPointTests.cs)
- [EnemyStrikeGroupRulesTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/EnemyStrikeGroupRulesTests.cs)
- [EnemyStructurePlacementServiceTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/EnemyStructurePlacementServiceTests.cs)
- [EnemyTaskForceSelectionModelTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/EnemyTaskForceSelectionModelTests.cs)
- [EnemyUnitCommanderTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/EnemyUnitCommanderTests.cs)
- [EnemyUnitLimitModelTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/EnemyUnitLimitModelTests.cs)
- [EnemyZoneAllocatorTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/EnemyZoneAllocatorTests.cs)
- [EnemyZoneCautionTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/EnemyZoneCautionTests.cs)
- [EnemyZoneEvaluatorTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/EnemyZoneEvaluatorTests.cs)
- [FleetJobsDataTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/FleetJobsDataTests.cs)
- [FleetPlanSavingTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/FleetPlanSavingTests.cs)
- [ForceCompositionBuilderTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/ForceCompositionBuilderTests.cs)
- [HostileArmadaTrackerTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/HostileArmadaTrackerTests.cs)
- [HostileIntelModelTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/HostileIntelModelTests.cs)
- [MatchupRulesPreferenceTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/MatchupRulesPreferenceTests.cs)
- [RetiredShipRosterTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/RetiredShipRosterTests.cs)
- [TeamAiCooperationTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/TeamAiCooperationTests.cs)
- [TeamAiPictureLostZoneTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/TeamAiPictureLostZoneTests.cs)
- [TeamAssaultPlanTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/TeamAssaultPlanTests.cs)
- [WithdrawRouteTests.cs](../../Assets/Scripts/Tests/Editor/EnemyAi/WithdrawRouteTests.cs)

### GameFlow (21)

- [AutosaveScheduleTests.cs](../../Assets/Scripts/Tests/Editor/GameFlow/AutosaveScheduleTests.cs)
- [BattleDefinitionTests.cs](../../Assets/Scripts/Tests/Editor/GameFlow/BattleDefinitionTests.cs)
- [BattleOrchestratorTests.cs](../../Assets/Scripts/Tests/Editor/GameFlow/BattleOrchestratorTests.cs)
- [BattleOutcomeServiceTests.cs](../../Assets/Scripts/Tests/Editor/GameFlow/BattleOutcomeServiceTests.cs)
- [BattleSaveRepositoryTests.cs](../../Assets/Scripts/Tests/Editor/GameFlow/BattleSaveRepositoryTests.cs)
- [BattleSaveServiceTests.cs](../../Assets/Scripts/Tests/Editor/GameFlow/BattleSaveServiceTests.cs)
- [BattleSetupSaveTests.cs](../../Assets/Scripts/Tests/Editor/GameFlow/BattleSetupSaveTests.cs)
- [ControlGroupSaveTests.cs](../../Assets/Scripts/Tests/Editor/GameFlow/ControlGroupSaveTests.cs)
- [EliminationOutcomeRuleTests.cs](../../Assets/Scripts/Tests/Editor/GameFlow/EliminationOutcomeRuleTests.cs)
- [GameFlowTests.cs](../../Assets/Scripts/Tests/Editor/GameFlow/GameFlowTests.cs)
- [HangarSaveFormatTests.cs](../../Assets/Scripts/Tests/Editor/GameFlow/HangarSaveFormatTests.cs)
- [JsonSettingsRepositoryTests.cs](../../Assets/Scripts/Tests/Editor/GameFlow/JsonSettingsRepositoryTests.cs)
- [MatchSessionTests.cs](../../Assets/Scripts/Tests/Editor/GameFlow/MatchSessionTests.cs)
- [OnlineBattleLifetimeTests.cs](../../Assets/Scripts/Tests/Editor/GameFlow/OnlineBattleLifetimeTests.cs)
- [PlayerSaveTests.cs](../../Assets/Scripts/Tests/Editor/GameFlow/PlayerSaveTests.cs)
- [SkirmishModelTests.cs](../../Assets/Scripts/Tests/Editor/GameFlow/SkirmishModelTests.cs)
- [SurvivalCoopTests.cs](../../Assets/Scripts/Tests/Editor/GameFlow/SurvivalCoopTests.cs)
- [SurvivalGameplayTests.cs](../../Assets/Scripts/Tests/Editor/GameFlow/SurvivalGameplayTests.cs)
- [SurvivalSpawnTests.cs](../../Assets/Scripts/Tests/Editor/GameFlow/SurvivalSpawnTests.cs)
- [UnitSaveFormatTests.cs](../../Assets/Scripts/Tests/Editor/GameFlow/UnitSaveFormatTests.cs)
- [UnitSaveTests.cs](../../Assets/Scripts/Tests/Editor/GameFlow/UnitSaveTests.cs)

### Health (15)

- [FieldRepairServiceTests.cs](../../Assets/Scripts/Tests/Editor/Health/FieldRepairServiceTests.cs)
- [HardPointDestructionVfxPrefabTests.cs](../../Assets/Scripts/Tests/Editor/Health/HardPointDestructionVfxPrefabTests.cs)
- [HardPointExplosionPoolTests.cs](../../Assets/Scripts/Tests/Editor/Health/HardPointExplosionPoolTests.cs)
- [HardPointMarkerLayoutTests.cs](../../Assets/Scripts/Tests/Editor/Health/HardPointMarkerLayoutTests.cs)
- [HardPointMarkerViewTests.cs](../../Assets/Scripts/Tests/Editor/Health/HardPointMarkerViewTests.cs)
- [HardPointOverlayPresenterTests.cs](../../Assets/Scripts/Tests/Editor/Health/HardPointOverlayPresenterTests.cs)
- [HealthModelTests.cs](../../Assets/Scripts/Tests/Editor/Health/HealthModelTests.cs)
- [HealthOverlayAnchorTests.cs](../../Assets/Scripts/Tests/Editor/Health/HealthOverlayAnchorTests.cs)
- [HullScorchBlastPoolTests.cs](../../Assets/Scripts/Tests/Editor/Health/HullScorchBlastPoolTests.cs)
- [RepairServiceTests.cs](../../Assets/Scripts/Tests/Editor/Health/RepairServiceTests.cs)
- [ShieldComponentBoostTests.cs](../../Assets/Scripts/Tests/Editor/Health/ShieldComponentBoostTests.cs)
- [ShipExplosionPrefabTests.cs](../../Assets/Scripts/Tests/Editor/Health/ShipExplosionPrefabTests.cs)
- [UnitWreckAssetDependencyTests.cs](../../Assets/Scripts/Tests/Editor/Health/UnitWreckAssetDependencyTests.cs)
- [WreckCutPlanTests.cs](../../Assets/Scripts/Tests/Editor/Health/WreckCutPlanTests.cs)
- [WreckMaterialSyncTests.cs](../../Assets/Scripts/Tests/Editor/Health/WreckMaterialSyncTests.cs)

### Map (21)

- [AsteroidFieldHeightTests.cs](../../Assets/Scripts/Tests/Editor/Map/AsteroidFieldHeightTests.cs)
- [BattleMapLoaderHazardTests.cs](../../Assets/Scripts/Tests/Editor/Map/BattleMapLoaderHazardTests.cs)
- [CrowdedRosterRelayTests.cs](../../Assets/Scripts/Tests/Editor/Map/CrowdedRosterRelayTests.cs)
- [DecorAsteroidBuilderTests.cs](../../Assets/Scripts/Tests/Editor/Map/DecorAsteroidBuilderTests.cs)
- [DecorAsteroidOcclusionTests.cs](../../Assets/Scripts/Tests/Editor/Map/DecorAsteroidOcclusionTests.cs)
- [DockPlacerTests.cs](../../Assets/Scripts/Tests/Editor/Map/DockPlacerTests.cs)
- [HazardHeightTests.cs](../../Assets/Scripts/Tests/Editor/Map/HazardHeightTests.cs)
- [HazardServiceTests.cs](../../Assets/Scripts/Tests/Editor/Map/HazardServiceTests.cs)
- [HazardZoneTests.cs](../../Assets/Scripts/Tests/Editor/Map/HazardZoneTests.cs)
- [MapArchetypeGenerationTests.cs](../../Assets/Scripts/Tests/Editor/Map/MapArchetypeGenerationTests.cs)
- [MapArchetypeRuleTests.cs](../../Assets/Scripts/Tests/Editor/Map/MapArchetypeRuleTests.cs)
- [MapDecorationTests.cs](../../Assets/Scripts/Tests/Editor/Map/MapDecorationTests.cs)
- [MapLayoutGeneratorTests.cs](../../Assets/Scripts/Tests/Editor/Map/MapLayoutGeneratorTests.cs)
- [MapPlanetRosterTests.cs](../../Assets/Scripts/Tests/Editor/Map/MapPlanetRosterTests.cs)
- [MapSpaceDustTests.cs](../../Assets/Scripts/Tests/Editor/Map/MapSpaceDustTests.cs)
- [MapStationSlotTests.cs](../../Assets/Scripts/Tests/Editor/Map/MapStationSlotTests.cs)
- [MatchNebulaTests.cs](../../Assets/Scripts/Tests/Editor/Map/MatchNebulaTests.cs)
- [PlanetAtmosphereTests.cs](../../Assets/Scripts/Tests/Editor/Map/PlanetAtmosphereTests.cs)
- [PlanetCatalogTests.cs](../../Assets/Scripts/Tests/Editor/Map/PlanetCatalogTests.cs)
- [PlanetObstaclePresentationTests.cs](../../Assets/Scripts/Tests/Editor/Map/PlanetObstaclePresentationTests.cs)
- [SpaceHazardPresentationTests.cs](../../Assets/Scripts/Tests/Editor/Map/SpaceHazardPresentationTests.cs)
- [StationAreaClearanceTests.cs](../../Assets/Scripts/Tests/Editor/Map/StationAreaClearanceTests.cs)

### Navigation (31)

- [BattleAreaServiceTests.cs](../../Assets/Scripts/Tests/Editor/Navigation/BattleAreaServiceTests.cs)
- [BattleFormationModelTests.cs](../../Assets/Scripts/Tests/Editor/Navigation/BattleFormationModelTests.cs)
- [FleetCohesionTests.cs](../../Assets/Scripts/Tests/Editor/Navigation/FleetCohesionTests.cs)
- [FormationModelTests.cs](../../Assets/Scripts/Tests/Editor/Navigation/FormationModelTests.cs)
- [NavigateStateTests.cs](../../Assets/Scripts/Tests/Editor/Navigation/NavigateStateTests.cs)
- [NavigationGridCellsTests.cs](../../Assets/Scripts/Tests/Editor/Navigation/NavigationGridCellsTests.cs)
- [NavigationOptimizationParityTests.cs](../../Assets/Scripts/Tests/Editor/Navigation/NavigationOptimizationParityTests.cs)
- [PaceClusterBuilderTests.cs](../../Assets/Scripts/Tests/Editor/Navigation/PaceClusterBuilderTests.cs)
- [PaceClusterTests.cs](../../Assets/Scripts/Tests/Editor/Navigation/PaceClusterTests.cs)
- [ShipArchetypeRouteSweepTests.cs](../../Assets/Scripts/Tests/Editor/Navigation/ShipArchetypeRouteSweepTests.cs)
- [ShipAvoidancePlannerTests.cs](../../Assets/Scripts/Tests/Editor/Navigation/ShipAvoidancePlannerTests.cs)
- [ShipDestinationRegistryTests.cs](../../Assets/Scripts/Tests/Editor/Navigation/ShipDestinationRegistryTests.cs)
- [ShipHeightTierTests.cs](../../Assets/Scripts/Tests/Editor/Navigation/ShipHeightTierTests.cs)
- [ShipHullFootprintTests.cs](../../Assets/Scripts/Tests/Editor/Navigation/ShipHullFootprintTests.cs)
- [ShipMoveModelTests.cs](../../Assets/Scripts/Tests/Editor/Navigation/ShipMoveModelTests.cs)
- [ShipNavMeshTests.cs](../../Assets/Scripts/Tests/Editor/Navigation/ShipNavMeshTests.cs)
- [ShipNavigationServiceTests.cs](../../Assets/Scripts/Tests/Editor/Navigation/ShipNavigationServiceTests.cs)
- [ShipPursuitFollowerTests.cs](../../Assets/Scripts/Tests/Editor/Navigation/ShipPursuitFollowerTests.cs)
- [ShipPursuitTests.cs](../../Assets/Scripts/Tests/Editor/Navigation/ShipPursuitTests.cs)
- [ShipRotationKinematicsTests.cs](../../Assets/Scripts/Tests/Editor/Navigation/ShipRotationKinematicsTests.cs)
- [ShipRouteTests.cs](../../Assets/Scripts/Tests/Editor/Navigation/ShipRouteTests.cs)
- [ShipSpawnClearanceGridTests.cs](../../Assets/Scripts/Tests/Editor/Navigation/ShipSpawnClearanceGridTests.cs)
- [ShipStopTests.cs](../../Assets/Scripts/Tests/Editor/Navigation/ShipStopTests.cs)
- [ShipTangentCapturedGeometryTests.cs](../../Assets/Scripts/Tests/Editor/Navigation/ShipTangentCapturedGeometryTests.cs)
- [ShipTangentFailureSnapshotTests.cs](../../Assets/Scripts/Tests/Editor/Navigation/ShipTangentFailureSnapshotTests.cs)
- [ShipTangentRouteBuilderTests.cs](../../Assets/Scripts/Tests/Editor/Navigation/ShipTangentRouteBuilderTests.cs)
- [SpawnAreaGridModelTests.cs](../../Assets/Scripts/Tests/Editor/Navigation/SpawnAreaGridModelTests.cs)
- [SpawnFacingServiceTests.cs](../../Assets/Scripts/Tests/Editor/Navigation/SpawnFacingServiceTests.cs)
- [VelocitySmoothingTests.cs](../../Assets/Scripts/Tests/Editor/Navigation/VelocitySmoothingTests.cs)

### Networking (14)

- [HostVisionRevealSenderTests.cs](../../Assets/Scripts/Tests/Editor/Networking/HostVisionRevealSenderTests.cs)
- [NetworkDiagnosticsTests.cs](../../Assets/Scripts/Tests/Editor/Networking/NetworkDiagnosticsTests.cs)
- [NetworkTickReplicationTests.cs](../../Assets/Scripts/Tests/Editor/Networking/NetworkTickReplicationTests.cs)
- [OnlineLobbyModeTests.cs](../../Assets/Scripts/Tests/Editor/Networking/OnlineLobbyModeTests.cs)
- [OnlineMatchRecoveryTests.cs](../../Assets/Scripts/Tests/Editor/Networking/OnlineMatchRecoveryTests.cs)
- [OnlineReconnectTests.cs](../../Assets/Scripts/Tests/Editor/Networking/OnlineReconnectTests.cs)
- [ReconnectOrderBaselineTests.cs](../../Assets/Scripts/Tests/Editor/Networking/ReconnectOrderBaselineTests.cs)
- [ReconnectSessionStoreTests.cs](../../Assets/Scripts/Tests/Editor/Networking/ReconnectSessionStoreTests.cs)
- [ReplicatedFocusFireCountsTests.cs](../../Assets/Scripts/Tests/Editor/Networking/ReplicatedFocusFireCountsTests.cs)
- [SteamPlatformLifecycleTests.cs](../../Assets/Scripts/Tests/Editor/Networking/SteamPlatformLifecycleTests.cs)
- [SuperWeaponCooldownReplicationTests.cs](../../Assets/Scripts/Tests/Editor/Networking/SuperWeaponCooldownReplicationTests.cs)
- [TacticalMarkerNetworkingTests.cs](../../Assets/Scripts/Tests/Editor/Networking/TacticalMarkerNetworkingTests.cs)
- [TacticalMarkerRepliesTests.cs](../../Assets/Scripts/Tests/Editor/Networking/TacticalMarkerRepliesTests.cs)
- [VisionRevealReplicationTests.cs](../../Assets/Scripts/Tests/Editor/Networking/VisionRevealReplicationTests.cs)

### Ships (45)

- [AggressorSuperweaponTests.cs](../../Assets/Scripts/Tests/Editor/Ships/AggressorSuperweaponTests.cs)
- [AllegianceShipTests.cs](../../Assets/Scripts/Tests/Editor/Ships/AllegianceShipTests.cs)
- [CarrierDeploymentTests.cs](../../Assets/Scripts/Tests/Editor/Ships/CarrierDeploymentTests.cs)
- [CisStationImportTests.cs](../../Assets/Scripts/Tests/Editor/Ships/CisStationImportTests.cs)
- [CorvetteLoadoutTests.cs](../../Assets/Scripts/Tests/Editor/Ships/CorvetteLoadoutTests.cs)
- [DefendPlatformTests.cs](../../Assets/Scripts/Tests/Editor/Ships/DefendPlatformTests.cs)
- [EmpireHeroCapitalTests.cs](../../Assets/Scripts/Tests/Editor/Ships/EmpireHeroCapitalTests.cs)
- [EmpressDefensePlatformCombatTests.cs](../../Assets/Scripts/Tests/Editor/Ships/EmpressDefensePlatformCombatTests.cs)
- [EngineGlowUserValueTests.cs](../../Assets/Scripts/Tests/Editor/Ships/EngineGlowUserValueTests.cs)
- [ExecutorShipTests.cs](../../Assets/Scripts/Tests/Editor/Ships/ExecutorShipTests.cs)
- [ForwardLandingTests.cs](../../Assets/Scripts/Tests/Editor/Ships/ForwardLandingTests.cs)
- [ForwardMainBatteryTests.cs](../../Assets/Scripts/Tests/Editor/Ships/ForwardMainBatteryTests.cs)
- [ForwardSpawnRingTests.cs](../../Assets/Scripts/Tests/Editor/Ships/ForwardSpawnRingTests.cs)
- [HardPointPlacementToolTests.cs](../../Assets/Scripts/Tests/Editor/Ships/HardPointPlacementToolTests.cs)
- [ISDIIShipTests.cs](../../Assets/Scripts/Tests/Editor/Ships/ISDIIShipTests.cs)
- [InterdictorGravityWellTests.cs](../../Assets/Scripts/Tests/Editor/Ships/InterdictorGravityWellTests.cs)
- [MC30cPrefabTests.cs](../../Assets/Scripts/Tests/Editor/Ships/MC30cPrefabTests.cs)
- [ProcursatorShipTests.cs](../../Assets/Scripts/Tests/Editor/Ships/ProcursatorShipTests.cs)
- [RaiderCorvetteTests.cs](../../Assets/Scripts/Tests/Editor/Ships/RaiderCorvetteTests.cs)
- [RebellionHeroCruiserTests.cs](../../Assets/Scripts/Tests/Editor/Ships/RebellionHeroCruiserTests.cs)
- [ResurgentShipTests.cs](../../Assets/Scripts/Tests/Editor/Ships/ResurgentShipTests.cs)
- [SeparatistHeroCapitalTests.cs](../../Assets/Scripts/Tests/Editor/Ships/SeparatistHeroCapitalTests.cs)
- [ShipAssetIntegrityTests.cs](../../Assets/Scripts/Tests/Editor/Ships/ShipAssetIntegrityTests.cs)
- [ShipBattleMarkerAssetTests.cs](../../Assets/Scripts/Tests/Editor/Ships/ShipBattleMarkerAssetTests.cs)
- [ShipEngineGlowComponentTests.cs](../../Assets/Scripts/Tests/Editor/Ships/ShipEngineGlowComponentTests.cs)
- [ShipEngineGlowPrefabTests.cs](../../Assets/Scripts/Tests/Editor/Ships/ShipEngineGlowPrefabTests.cs)
- [ShipEngineGlowSyncTests.cs](../../Assets/Scripts/Tests/Editor/Ships/ShipEngineGlowSyncTests.cs)
- [ShipEngineHardpointTests.cs](../../Assets/Scripts/Tests/Editor/Ships/ShipEngineHardpointTests.cs)
- [ShipEnginePlumePrefabTests.cs](../../Assets/Scripts/Tests/Editor/Ships/ShipEnginePlumePrefabTests.cs)
- [ShipPickHullTests.cs](../../Assets/Scripts/Tests/Editor/Ships/ShipPickHullTests.cs)
- [ShipPrefabCharacterizationTests.cs](../../Assets/Scripts/Tests/Editor/Ships/ShipPrefabCharacterizationTests.cs)
- [ShipReinforcementPreviewSizeTests.cs](../../Assets/Scripts/Tests/Editor/Ships/ShipReinforcementPreviewSizeTests.cs)
- [ShipRoleValidationTests.cs](../../Assets/Scripts/Tests/Editor/Ships/ShipRoleValidationTests.cs)
- [ShipSpawnPointsTests.cs](../../Assets/Scripts/Tests/Editor/Ships/ShipSpawnPointsTests.cs)
- [ShipSystemHardpointTests.cs](../../Assets/Scripts/Tests/Editor/Ships/ShipSystemHardpointTests.cs)
- [TartanTests.cs](../../Assets/Scripts/Tests/Editor/Ships/TartanTests.cs)
- [TitanShipTests.cs](../../Assets/Scripts/Tests/Editor/Ships/TitanShipTests.cs)
- [UnitHelperMeshTests.cs](../../Assets/Scripts/Tests/Editor/Ships/UnitHelperMeshTests.cs)
- [UnitHullDamageSyncTests.cs](../../Assets/Scripts/Tests/Editor/Ships/UnitHullDamageSyncTests.cs)
- [UnitHullScorchBlastsTests.cs](../../Assets/Scripts/Tests/Editor/Ships/UnitHullScorchBlastsTests.cs)
- [UnitIonStunSyncTests.cs](../../Assets/Scripts/Tests/Editor/Ships/UnitIonStunSyncTests.cs)
- [UnitMuzzleBlastsTests.cs](../../Assets/Scripts/Tests/Editor/Ships/UnitMuzzleBlastsTests.cs)
- [UnitRenderStateComponentTests.cs](../../Assets/Scripts/Tests/Editor/Ships/UnitRenderStateComponentTests.cs)
- [WeaponPowerBeaconComponentTests.cs](../../Assets/Scripts/Tests/Editor/Ships/WeaponPowerBeaconComponentTests.cs)
- [WeaponPowerBeaconPrefabTests.cs](../../Assets/Scripts/Tests/Editor/Ships/WeaponPowerBeaconPrefabTests.cs)
- [XystonShipTests.cs](../../Assets/Scripts/Tests/Editor/Ships/XystonShipTests.cs)

### Simulation (2)

- [SimulationGameplayTests.cs](../../Assets/Scripts/Tests/Editor/Simulation/SimulationGameplayTests.cs)
- [SimulationMapNavigationTests.cs](../../Assets/Scripts/Tests/Editor/Simulation/SimulationMapNavigationTests.cs)

### Squadrons (22)

- [BattleMarkerProjectionTests.cs](../../Assets/Scripts/Tests/Editor/Squadrons/BattleMarkerProjectionTests.cs)
- [DarthVaderSquadronTests.cs](../../Assets/Scripts/Tests/Editor/Squadrons/DarthVaderSquadronTests.cs)
- [FighterCoordinationModifierTests.cs](../../Assets/Scripts/Tests/Editor/Squadrons/FighterCoordinationModifierTests.cs)
- [FighterExplosionPoolTests.cs](../../Assets/Scripts/Tests/Editor/Squadrons/FighterExplosionPoolTests.cs)
- [FighterFlightTests.cs](../../Assets/Scripts/Tests/Editor/Squadrons/FighterFlightTests.cs)
- [FighterHardPointTests.cs](../../Assets/Scripts/Tests/Editor/Squadrons/FighterHardPointTests.cs)
- [FighterPoseBatchTests.cs](../../Assets/Scripts/Tests/Editor/Squadrons/FighterPoseBatchTests.cs)
- [HangarModelTests.cs](../../Assets/Scripts/Tests/Editor/Squadrons/HangarModelTests.cs)
- [LukeRedSquadronTests.cs](../../Assets/Scripts/Tests/Editor/Squadrons/LukeRedSquadronTests.cs)
- [QuasarFireHangarTests.cs](../../Assets/Scripts/Tests/Editor/Squadrons/QuasarFireHangarTests.cs)
- [SeparatistGinivexHeroTests.cs](../../Assets/Scripts/Tests/Editor/Squadrons/SeparatistGinivexHeroTests.cs)
- [SquadronClusterLayoutTests.cs](../../Assets/Scripts/Tests/Editor/Squadrons/SquadronClusterLayoutTests.cs)
- [SquadronClusterPlacementTests.cs](../../Assets/Scripts/Tests/Editor/Squadrons/SquadronClusterPlacementTests.cs)
- [SquadronHealthModelTests.cs](../../Assets/Scripts/Tests/Editor/Squadrons/SquadronHealthModelTests.cs)
- [SquadronIconGroupingTests.cs](../../Assets/Scripts/Tests/Editor/Squadrons/SquadronIconGroupingTests.cs)
- [SquadronIconPrefabTests.cs](../../Assets/Scripts/Tests/Editor/Squadrons/SquadronIconPrefabTests.cs)
- [SquadronLauncherTests.cs](../../Assets/Scripts/Tests/Editor/Squadrons/SquadronLauncherTests.cs)
- [SquadronMarkerAnchorTests.cs](../../Assets/Scripts/Tests/Editor/Squadrons/SquadronMarkerAnchorTests.cs)
- [SquadronOrderTimingTests.cs](../../Assets/Scripts/Tests/Editor/Squadrons/SquadronOrderTimingTests.cs)
- [SquadronPrefabVisualsTests.cs](../../Assets/Scripts/Tests/Editor/Squadrons/SquadronPrefabVisualsTests.cs)
- [SquadronReplicaAnchorTests.cs](../../Assets/Scripts/Tests/Editor/Squadrons/SquadronReplicaAnchorTests.cs)
- [SquadronTargetSelectorTests.cs](../../Assets/Scripts/Tests/Editor/Squadrons/SquadronTargetSelectorTests.cs)

### Ui (45)

- [BattleNotificationFeedTests.cs](../../Assets/Scripts/Tests/Editor/Ui/BattleNotificationFeedTests.cs)
- [CaptureSiteNotifierTests.cs](../../Assets/Scripts/Tests/Editor/Ui/CaptureSiteNotifierTests.cs)
- [ControlGroupPreviewTests.cs](../../Assets/Scripts/Tests/Editor/Ui/ControlGroupPreviewTests.cs)
- [DisplayConfirmationCountdownTests.cs](../../Assets/Scripts/Tests/Editor/Ui/DisplayConfirmationCountdownTests.cs)
- [EndGameLossCatalogTests.cs](../../Assets/Scripts/Tests/Editor/Ui/EndGameLossCatalogTests.cs)
- [EndGameUiLifecycleTests.cs](../../Assets/Scripts/Tests/Editor/Ui/EndGameUiLifecycleTests.cs)
- [FadeUiControllerTests.cs](../../Assets/Scripts/Tests/Editor/Ui/FadeUiControllerTests.cs)
- [FocusFireCounterUiTests.cs](../../Assets/Scripts/Tests/Editor/Ui/FocusFireCounterUiTests.cs)
- [GravityWellOrderNotifierTests.cs](../../Assets/Scripts/Tests/Editor/Ui/GravityWellOrderNotifierTests.cs)
- [HeroUiControllerLifecycleTests.cs](../../Assets/Scripts/Tests/Editor/Ui/HeroUiControllerLifecycleTests.cs)
- [LoadingUiIsolationTests.cs](../../Assets/Scripts/Tests/Editor/Ui/LoadingUiIsolationTests.cs)
- [LobbySettingsDataTests.cs](../../Assets/Scripts/Tests/Editor/Ui/LobbySettingsDataTests.cs)
- [MPImageMeshTests.cs](../../Assets/Scripts/Tests/Editor/Ui/MPImageMeshTests.cs)
- [MainMenuUiControllerLifecycleTests.cs](../../Assets/Scripts/Tests/Editor/Ui/MainMenuUiControllerLifecycleTests.cs)
- [MarkerNotificationTests.cs](../../Assets/Scripts/Tests/Editor/Ui/MarkerNotificationTests.cs)
- [MiniMapCombatAlertTests.cs](../../Assets/Scripts/Tests/Editor/Ui/MiniMapCombatAlertTests.cs)
- [MiniMapUiLifecycleTests.cs](../../Assets/Scripts/Tests/Editor/Ui/MiniMapUiLifecycleTests.cs)
- [MiniMapUnitMarkerVisibilityTests.cs](../../Assets/Scripts/Tests/Editor/Ui/MiniMapUnitMarkerVisibilityTests.cs)
- [OnlineRecoveryUiTests.cs](../../Assets/Scripts/Tests/Editor/Ui/OnlineRecoveryUiTests.cs)
- [PlanetSelectionTests.cs](../../Assets/Scripts/Tests/Editor/Ui/PlanetSelectionTests.cs)
- [PlacementControlsUiTests.cs](../../Assets/Scripts/Tests/Editor/Ui/PlacementControlsUiTests.cs)
- [PopupServiceTests.cs](../../Assets/Scripts/Tests/Editor/Ui/PopupServiceTests.cs)
- [ServerBrowserRecoveryTests.cs](../../Assets/Scripts/Tests/Editor/Ui/ServerBrowserRecoveryTests.cs)
- [SettingsDataTests.cs](../../Assets/Scripts/Tests/Editor/Ui/SettingsDataTests.cs)
- [SettingsDraftEditorTests.cs](../../Assets/Scripts/Tests/Editor/Ui/SettingsDraftEditorTests.cs)
- [SettingsServiceTests.cs](../../Assets/Scripts/Tests/Editor/Ui/SettingsServiceTests.cs)
- [SettingsUiPrefabTests.cs](../../Assets/Scripts/Tests/Editor/Ui/SettingsUiPrefabTests.cs)
- [ShipAutoPowerUiTests.cs](../../Assets/Scripts/Tests/Editor/Ui/ShipAutoPowerUiTests.cs)
- [ShipDestroyFlowTests.cs](../../Assets/Scripts/Tests/Editor/Ui/ShipDestroyFlowTests.cs)
- [SiteStatusIconModelTests.cs](../../Assets/Scripts/Tests/Editor/Ui/SiteStatusIconModelTests.cs)
- [SiteStatusIconPresenterTests.cs](../../Assets/Scripts/Tests/Editor/Ui/SiteStatusIconPresenterTests.cs)
- [SiteStatusIconSourcesTests.cs](../../Assets/Scripts/Tests/Editor/Ui/SiteStatusIconSourcesTests.cs)
- [SiteStatusIconViewTests.cs](../../Assets/Scripts/Tests/Editor/Ui/SiteStatusIconViewTests.cs)
- [SkirmishUiPrefabTests.cs](../../Assets/Scripts/Tests/Editor/Ui/SkirmishUiPrefabTests.cs)
- [SliderInteractionTests.cs](../../Assets/Scripts/Tests/Editor/Ui/SliderInteractionTests.cs)
- [StationLevelComponentTests.cs](../../Assets/Scripts/Tests/Editor/Ui/StationLevelComponentTests.cs)
- [SteamInviteUiPrefabTests.cs](../../Assets/Scripts/Tests/Editor/Ui/SteamInviteUiPrefabTests.cs)
- [SurvivalUiPrefabTests.cs](../../Assets/Scripts/Tests/Editor/Ui/SurvivalUiPrefabTests.cs)
- [TeamColorViewPrefabTests.cs](../../Assets/Scripts/Tests/Editor/Ui/TeamColorViewPrefabTests.cs)
- [TooltipPrefabTests.cs](../../Assets/Scripts/Tests/Editor/Ui/TooltipPrefabTests.cs)
- [TooltipServiceTests.cs](../../Assets/Scripts/Tests/Editor/Ui/TooltipServiceTests.cs)
- [TooltipTriggerTests.cs](../../Assets/Scripts/Tests/Editor/Ui/TooltipTriggerTests.cs)
- [UiCanvasArchitectureTests.cs](../../Assets/Scripts/Tests/Editor/Ui/UiCanvasArchitectureTests.cs)
- [UiPrefabScaleTests.cs](../../Assets/Scripts/Tests/Editor/Ui/UiPrefabScaleTests.cs)
- [UnitActionsPrefabTests.cs](../../Assets/Scripts/Tests/Editor/Ui/UnitActionsPrefabTests.cs)
- [UnitMatchupResolverTests.cs](../../Assets/Scripts/Tests/Editor/Ui/UnitMatchupResolverTests.cs)
- [UnitOrderFeedbackUiTests.cs](../../Assets/Scripts/Tests/Editor/Ui/UnitOrderFeedbackUiTests.cs)

### Vision (7)

- [FogDetectionEventTests.cs](../../Assets/Scripts/Tests/Editor/Vision/FogDetectionEventTests.cs)
- [FogVisibilityGridModelTests.cs](../../Assets/Scripts/Tests/Editor/Vision/FogVisibilityGridModelTests.cs)
- [FogVisibilityModelTests.cs](../../Assets/Scripts/Tests/Editor/Vision/FogVisibilityModelTests.cs)
- [RadarDetectionParityTests.cs](../../Assets/Scripts/Tests/Editor/Vision/RadarDetectionParityTests.cs)
- [RadarScanServiceTests.cs](../../Assets/Scripts/Tests/Editor/Vision/RadarScanServiceTests.cs)
- [VisionHullGeometryTests.cs](../../Assets/Scripts/Tests/Editor/Vision/VisionHullGeometryTests.cs)
- [VisionServiceTests.cs](../../Assets/Scripts/Tests/Editor/Vision/VisionServiceTests.cs)

## Benchmark fixtures and assemblies

- [EmpireAtWar.Tests.Benchmarks.asmdef](../../Assets/Scripts/Tests/Benchmarks/EmpireAtWar.Tests.Benchmarks.asmdef): player-compatible, `UNITY_INCLUDE_TESTS`, not auto-referenced.
- [EmpireAtWar.Tests.Benchmarks.Editor.asmdef](../../Assets/Scripts/Tests/Benchmarks/Editor/EmpireAtWar.Tests.Benchmarks.Editor.asmdef): Editor-only, `UNITY_INCLUDE_TESTS`, not auto-referenced.
- [BranchVariantParityTests.cs](../../Assets/Scripts/Tests/Benchmarks/BranchVariantParityTests.cs): abstract correctness tests for radar detection and target filtering.
- [BranchVariantBenchmarks.cs](../../Assets/Scripts/Tests/Benchmarks/BranchVariantBenchmarks.cs): abstract performance tests for the same kernels; requires Burst.
- [EditorBranchVariantParityTests.cs](../../Assets/Scripts/Tests/Benchmarks/Editor/EditorBranchVariantParityTests.cs): Editor correctness fixture.
- [EditorBranchVariantBenchmarks.cs](../../Assets/Scripts/Tests/Benchmarks/Editor/EditorBranchVariantBenchmarks.cs): Editor performance fixture.
- [PlayerBranchVariantParityTests.cs](../../Assets/Scripts/Tests/Benchmarks/PlayerBranchVariantParityTests.cs): player correctness fixture.
- [PlayerBranchVariantBenchmarks.cs](../../Assets/Scripts/Tests/Benchmarks/PlayerBranchVariantBenchmarks.cs): player performance fixture.
- Benchmark fixtures have no feature categories and are outside the main predefined Editor assembly category-coverage check.

## Tooling test files

- [Tools/AloImport/tests/test_converter.py](../../Tools/AloImport/tests/test_converter.py): 6 Python test method declarations.
- [Tools/AloImport/tests/test_jobs.py](../../Tools/AloImport/tests/test_jobs.py): 12 Python test method declarations.
- [Tools/AloImport/tests/test_recipe.py](../../Tools/AloImport/tests/test_recipe.py): 12 Python test method declarations.
- [Tools/AloImport/tests/test_source_audit.py](../../Tools/AloImport/tests/test_source_audit.py): 5 Python test method declarations.
- [Tools/BattleAudit/test_battle_attribution.py](../../Tools/BattleAudit/test_battle_attribution.py): 9 Python test method declarations.
- [Tools/BattleAudit/test_group_splits.py](../../Tools/BattleAudit/test_group_splits.py): 3 Python test method declarations.
- [Tools/BattleAudit/test_squadron_summary.py](../../Tools/BattleAudit/test_squadron_summary.py): 2 Python test method declarations.
- [Tools/Serena/tests/test_csharp_adapter.py](../../Tools/Serena/tests/test_csharp_adapter.py): 4 Python test method declarations.
- [Test-AssertPackagePins.ps1](Test-AssertPackagePins.ps1): standalone PowerShell regression script.
- [Test-AssertTestResults.ps1](Test-AssertTestResults.ps1): standalone PowerShell regression script.
- [Test-PrepareSnapshot.ps1](Test-PrepareSnapshot.ps1): standalone PowerShell regression script.

## Boundaries

- No additional NUnit/Unity test-bearing C# sources were found under `Assets` outside `Assets/Scripts/Tests`.
- `Packages/manifest.json` includes Unity Test Framework and Performance Testing dependencies. Downloaded package tests and third-party/vendor internals are not project-owned fixtures; package discovery depends on the installed dependency state and runner configuration.
- `Tools/Blender/**/Evidence/*Tests.json` and similar JSON files are captured evidence, not executable test suites. `Tools/Blender/Allegiance/CaptureTests.cs` is an evidence-capture script, not an NUnit fixture.
- `Tools/Jenkins/Assert-TestResults.ps1` validates a report; the regression suite for it is `Test-AssertTestResults.ps1`.
- See [README.md](README.md) and the live Jenkins pipeline/scripts for CI selection. This inventory alone does not establish what a Jenkins run selected.
