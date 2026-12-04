# W7 Brief

Source: [[TODOs/Refactoring/Clean_Architecture_Review/Q8_Todo_Review_Sweep - Lists]]. Paths under `Assets/Scripts`. Start after W6 12–17.

## 1. Goal
One home per rule whose two copies are identical; move statics and enum maps. Same behaviour.

## 2. Steps
1. `SpaceStation.HandleEnemyAdded` + `DefendPlatform.HandleEnemyAdded` → `IWeaponComponent.AddBaseTarget(IEntity)`; Serena insert_after_symbol + replace_symbol_body.
2. Pipeline check in `ProductionModel.CanQueueUnit` + `EnemyBuildQueue`, with `GetQueueLimit`, `MAX_ACTIVE_PIPELINES` → static `PurchaseLimits` (`Battle/Economy/Production`); Unity script create + replace_symbol_body.
3. `WeaponComponent.EstimateLoss` + `GetHullDamageMultiplier` → static class in `Battle/Health` (free name, H14), unchanged; Unity script create + replace_symbol_body. Done: `HealthLossEstimate` (`_damageMatrix` passed as a parameter).
4. `CombatModifiers.FIGHTER_COORDINATION_*` → `FighterCoordinationSettings`; `SENSOR_JAMMING_ACCURACY_MULTIPLIER` → `SensorJammingSettings`; `AddFighterCoordination(speed, accuracy)`, `AddSensorJamming(accuracy)`; values into `ShipAbilityCatalog.asset`; Serena replace_symbol_body + Unity script run.
5. `SkirmishModel.{MIN,MAX,DEFAULT}_STARTING_MONEY` → `EconomyData` fields + asset values; Serena + Unity script run.
6. Enum maps, one commit per enum: Q8 Lists `Enum → asset key sites`, `Enum conversions` (stale paths: Serena); replace_symbol_body.
7. Non-private statics, one commit per feature: Q8 Lists `Non-private statics…` (`PlayerFactionModel` = `ProductionModel`, `FactionUiController` = `ProductionUiController`); merge private statics only with identical bodies; Serena.

## 3. Decisions already made
- `UnitRequest.Id` strings, persisted enum ints and names unchanged.
- `FLEET_COMMAND_*` stay (test-only).
- `EstimateLoss` not merged with `HealthModel.ApplyDamage`.
- Intended human/AI differences stay outside `PurchaseLimits`.

## 4. Stop and ask only if
New dependency exception, unlisted behaviour change, missing symbol.

## 5. Tests at wave end
`Run-EditModeTests.ps1 -Category Combat,Health,Ships,Squadrons,Abilities,Economy,EnemyAi,Balance,Ui,BattleInput,Audio,Capture,Composition`; `-TestName DependencyDirectionTests`.

## 6. User checks at wave end
- Skirmish vs AI: stations, platforms fire at contacts; AI builds as before.
- Fighter Coordination, Sensor Jamming unchanged.
- Skirmish credits 5000–30000, default 12000

## Open
- `Ship`/`Squadron.HandleEnemyAdded` differ from step 1 and each other.
- Launch cap: no `HangarCapacity`; the 6 readers differ (`SquadronPool.CountPrewarm` ignores the cap).
- Purchase rules that differ: unique limit, structure counter, host-base gate, base-loss refund, `ForceUpgradeStation`.
- `DefendPlatform`/`MiningFacility`: construction pass-throughs + `HandleConstructionProgress` identical, no target type named; income argument and death order differ.
- Home of the `MarkType.TacticalLook` ↔ `TacticalMarkerType` map.
- Tutorial, Survival credits into `EconomyData` too?
- W9 Prep item 8: W7 step for ≈40 multi-type files and 35 null guards, or on touch only?
- ~~Step 5~~ answered 2026-12-03 (user: load `EconomyData`). Done `5a437ecb1`:
  - `EconomyData : IStartingMoneyData` (min/max/default fields).
  - `ProjectScope` registers `IStartingMoneyData` lazily via `Assets.Load<EconomyData>`; same `Model` Addressables group as `FactionCatalog`, no Addressables change.
  - `SkirmishModel`, `SkirmishLobbySetup` and `OnlineSkirmishLobbyUiController` take it by constructor; tests use `TestStartingMoney`.
- `ShipClass` labels exist twice and differ in casing: `UnitTooltipContent` ("Heavy cruiser", "Battlecruiser") vs `ProductionUi` ("Heavy Cruiser", "Battle Cruiser"). Which text wins?
- Step 7 rest (2026-12-03): ~60 non-private statics have callers in other production classes, so making them private breaks callers. They need a named static home per feature. Done here: own-class-only → `private`, own + tests → `internal` test hook. Candidate homes:
  - EnemyAi zone geometry: `EnemyShipTaskGroupPlanner.GetCentre/IsInZone/GetNeighbour/GetOpeningHome` (11+ callers).
  - EnemyAi objective scans: `EnemyZoneObjectiveCollector.Add*`/`IsArmedHostileStructure`.
  - EnemyAi purchase limits: `EnemyUnitLimitModel.GetPurchaseLimit/GetPurchaseCapacityLimit/GetCapacity`.
  - `BattlePerformanceCapture` statics (Editor callers).
  - `ReinforcementModel.UsesCapacity`, `ProductionModel.IsUniqueRequest`, `ResearchSave.CaptureAll/RestoreAll`, `LargeResearchTiles`, `AttackMoveEngagement`, `BattleMarkerProjection`, `ForceCompositionBuilder`, `NavMeshBuckets.Key`, and the remaining single pairs.
  - Named constructors and lookups stay (`UnitTypeId.Ship`, `UnitHealthSave.ForShip`, `OfflineSession.ForHuman`, `EnemyAiDifficultyProfile.Get`, …). `PlanetSelectionPopupUi.GetPlanetName` no longer exists.
  - Decide homes and names, or keep these on touch?
  - ~~Answered~~ 2026-12-03 (user: "name and move"). Done `0284e8e67` … `ccd0def79`, one commit per feature, bodies unchanged:
    - EnemyAi: `EnemyZoneGeometry`, `EnemyStructureScan`, `EnemyZoneRules`, `EnemyPurchaseMath`, `EnemyStrikeRules`, `EnemyFleetJobWeights`, `AllyAiMarkerRange`.
    - Economy: `PurchaseLimits` gained `UsesCapacity` and `IsUniqueRequest`; plus `PrefabSpawnBounds` and `ShipRequestRestore`.
    - `BattleSaveModes`.
    - Combat: `ShotVisualSizing`, `UnitCombatScaling`.
    - `AttackMoveRules`, `BattleMarkerSpacing`, `SquadronTargetRules`.
    - Map: `MapTeamLookup`, `SurvivalSiteCounts`; `SiteFacilityTypeExtensions.IsSatellite`.
    - Ui: `UiPanelLayout`, `LargeResearchTileLayout`, `DisplayRateText`.
    - `HintStateRules`.
    - Networking: `StationLevelStateKeys`, `NetworkLinkText`.
    - `Fsr3Support`, `HullDamageShaderGlobals`, `ShipAbilityAutoUseRules`.
    - Merged identical private copies: 17 `PlanarDistance` and 5 `PlanarDistanceSquared` (`EnemyZoneGeometry`), 3 Orders `IsAlive` (`OrderEntityStatus`).
  - Kept on purpose:
    - `TutorialAnchor.TryFindAll`: static registry of live anchors.
    - `NavMeshBuckets.Key`: Burst jobs, Q7 hot path.
    - `BattleRecordSnapshot.Capture/Apply`: the DTO's own serialize/restore pair.
    - `BattlePerformanceCapture` statics: static facade over the capture singleton; moving it is a redesign.
    - `ShotEffect.GetTravelTime`: protected, for subclasses.
    - Named constructors and lookups.
  - Not merged (bodies differ): 3 `PlanarDistanceSquared` copies use `x*x + z*z` (`EnemyForwardSpawnAnchors`, `EnemySquadronCaptureAssignments`, `EnemyStructurePlacementService`), and `EnemyZoneGeometry` keeps a private `DistanceSquared` of the same form. Same result, different text: merge?
- Not merged (bodies differ): `EnemyStrikeGroupRules.EffectiveDps` vs private `EnemyAttackTaskForce.EffectiveDps` (extra `targetKind`); `SquadronTargetSelector.IsAlive` (null check) vs the Orders `IsAlive`. Same body, different names: `AttackMoveEngagement.IsAlive` = `RadarScanService.IsDetectable` (Orders vs Vision); one shared helper?
- `EnemyForwardSpawnAnchors.Select` has no production caller (tests only): dead code?
- Editor tools keep their own `"ShipView"` suffix consts (`WeaponLoadoutBaker`, `ShipWreckBuilder`, `ShipReinforcementPreviewSync`, `WeaponPowerBeaconSetup`, `ShipHardPointValidator` uses `"ShipView.prefab"`): point them at `ShipAssets.VIEW_SUFFIX`?
