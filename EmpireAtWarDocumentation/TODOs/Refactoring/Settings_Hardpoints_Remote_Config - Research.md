---
category: Refactoring
status: todo
created: 2026-12-14
---
# Settings, Hardpoint Data and Remote Config — Research

Source snapshot 2026-12-14 (`main` @ `0421b50ec`). Plan: [[TODOs/Refactoring/Settings_Hardpoints_Remote_Config]].

## Player Settings (`Platform/Settings`, 22 files, 1054 lines)

- Root `SettingsData` (74 lines): 9 sections — Display 7, Graphics 7, Audio 5, Camera 4, Input 2, Gameplay 3, Privacy 2, Lobby 2 (`int[8]`, value+1), Diagnostics 2 fields. `CURRENT_SCHEMA_VERSION = 2`.
- Defaults = C# field initializers; Graphics defaults differ under `#if UNITY_STANDALONE_OSX` (0.77/Fsr1 vs 1/Bilinear).
- `SettingsService` (265): `Saved` + `Draft`, Apply / Keep / Revert display, Reset, monitor preview; one-time PlayerPrefs import (`QualityPreset`, `InputBindingOverrides`).
- Persistence: `JsonSettingsRepository` → `persistentDataPath/settings.json`, `JsonUtility`, `.tmp` + `File.Replace`, `.bak`, `.corrupt`.
- Appliers (registration order, `ProjectScope.cs:111-123`): Display (233, also `IDisplayOptions`), Graphics (149), Audio, AnalyticsConsent, Diagnostics, `InputBindingService` (366).
- Readers of `Saved.X.Y`: `PlayerAutoPowerService:50`, `CameraAntiAliasing:37`, `ControlGroupInput:28`, `SettingsHintVisibility:15`, `PerformanceOverlayUiController:30`, `ShipUiController:376,388`, `MainMenuUiController:60`, `OnlineSkirmishLobbyUiController:200`, `SkirmishRouteUiController:126`. Only camera has a narrow interface.
- `SavedChanged` single event, no section info.
- Separate JSON stores: battle saves, hint progress, center nebula bag.

### Problems

- `FromJson` sets `schemaVersion = CURRENT` (line 47) → no migration ever runs.
- `Sanitize()` only on Display, Graphics, Audio, Camera.
- `applier is IDisplayOptions` at `SettingsService` lines 123, 147, 183, 250.
- `GraphicsSettingsApplier.cs:95` writes `Upscaler = Bilinear` → service re-saves.
- Lobby slots + consent = app state inside preferences.
- "Settings" names both player prefs and designer assets (`MapGenerationSettings`, `HullDamageSettings`, `TooltipSettings`, `UnitOrderSettings`, `TacticalMarkerSettings`, `EnemyHitAndRunSettings`).

## Designer Data (`Assets/Settings/Data`, ~489 assets)

- Base `Core/Data : ScriptableObject`; values `[field: SerializeField] { get; private set; }` → read-only at runtime.
- Load path 1: Addressables by type name (`AssetRegistrations.RegisterShared<T>`, `BattleDataRegistrations`). `ShipData` via GUID in `ShipsData`.
- Load path 2: `[SerializeField]` on scopes — `ProjectScope` (`MapGenerationSettings`, `HardPointHealthSettings`), `BattleScope.cs:48-73` (9 assets + `HullBlastLimits`), `MainMenuScope`.
- Loose root assets: `AssetMappingData`, `UnitOrderSettings`, `VContainerSettings`; `Data/HardPointHealthSettings`; empty `Balance/Presets/`.
- Remote-tunable candidates: `EconomyData`, `FactionData` (price, build time, counts), `ShipData`/`SquadronData`, `WeaponsData`, `DamageMatrixData`, `HardPointHealthSettings`, `EnemyHitAndRunSettings` (4 difficulties × 8 floats), `SurvivalWaveData`, `ReinforcementData`, `StationLevelData`, `MatchupRules`.
- No runtime override layer exists. Cheats (`CheatService` 192) act on world state, not data.

## Hardpoint Data

### Where values live

| Value | Location | Match key |
|---|---|---|
| type, unlockLevel, healthWeight, healthOverride (structures) | `HardPoint` on prefab | — |
| WeaponType, Min/MaxYaw, mainBattery | `WeaponHardPoint` on prefab | — |
| range, reload, interceptChance | `MissileInterceptorHardPoint` on prefab | — |
| weapon stats | `WeaponsData` → `GetProfile(WeaponType, faction)` | enum |
| ship hardpoint HP | none stored; `HardPointHealthBudget.Calculate` | `ShipUnits` index |
| structure hardpoint HP | `EntityComponentData.hardPointHealth` | `HardPointType` |
| budget ratio 1.35 / structure 2, type weights, class minimums | `HardPointHealthSettings` | enum int index |
| weapon loadout cache | `ShipData.weaponLoadout` (baked) | enum |

- Ship HP formula: `max(classMin, hull × ratio × typeWeight × healthWeight / Σweights)`; locked mounts → 0; budget mode hull multiplier = 1 (`HealthModel.cs:139`).
- `ShipData.UsesHullHardPointBudget => true`, `HardPointHealth => Array.Empty` (lines 70-71).

### Parallel lists on each prefab

- `HealthComponent.ShipUnits` (master order, damage by index), `WeaponComponent.hardPoints`, `EntityBindings.Injectables`, `HangarComponent` refs, engine glow `engineHardPointIndex`.
- Sync tools: `ShipHardPointRegistry` (195), `ShipHardPointValidator` (100, finds ShipData by path convention), `HardPointPlacementWindow` (286), `WeaponLoadoutBaker`.
- Guards: `ShipPrefabCharacterizationTests`, `ShipAssetIntegrityTests` (total HP ≥ hull × 1.35), `WeaponLoadoutBakeTests`.

### Balance Editor Compare tab

- `BalanceCompareView` (252), `BalanceCompareSummary` (292), `BalanceHardpointsPopup` (69), `BalanceDpsEstimator` (125), `BalancePrefabBindings` (146), `BalanceUnitAdapter` (168).
- Card: hull/shields, regen, mobility, economy, radar, Base DPS, DPS vs class, ion vs shields, **View hardpoints (N)**.
- Popup (ships only): total HP, HP/hull, per mount → GameObject name, "Computed health (level 1)", Health weight, Weapon type or type label. No arcs, mainBattery, unlock level, per-mount DPS.
- `Mounts` = `ShipUnits` + `WeaponComponent.hardPoints` concatenated → `.Distinct()` (`BalanceCompareSummary.cs:120`, `BalancePrefabBindings.cs:41,84`).

### Problems

- DPS sums locked mounts and ignores arcs; health treats locked mounts as absent.
- Hardpoints buried in popup; no type for weapon rows; no per-level view.
- `HardPoint.Id` serialized but unused at runtime → misleading.
- Same `HardPoint` fields mean different things on ships vs structures.
- Loadout derivation duplicated (`WeaponLoadoutBaker.DeriveLoadout`, `BalanceDerivedData.Rebuild`).
- Reordering `HardPointType` / `ShipClass` silently misassigns weights.
- Terms ShipUnits / hardpoints / mounts / Injectables name the same objects.

## Unity Remote Config (docs via Context7, 2026-12-14)

- Packages: `com.unity.remote-config` (+ Authentication). Project has `com.unity.services.core`, `com.unity.services.analytics`.
- Boot: `UnityServices.InitializeAsync()` → `AuthenticationService.Instance.SignInAnonymouslyAsync()` → `RemoteConfigService.Instance.FetchConfigsAsync(new userAttributes(), new appAttributes())`.
- `FetchCompleted(ConfigResponse)`; `requestOrigin` = `Default` (no fetch, no cache), `Cached` (previous session), `Remote` (fresh).
- Read: `appConfig.GetInt/GetFloat/GetBool/GetString/GetJson(key, default)`; `HasKey`; `assignmentId` for Game Overrides/A-B.
- Options: `SetEnvironmentID`, `SetCustomUserID`, `filterAttributes.key[]`, custom `configType`.
- Values edited in Unity Dashboard (Remote Config settings + Game Overrides by audience / percentage).
