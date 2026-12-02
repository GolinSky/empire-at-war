---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - follow-up
  - todo-review
---
# Q8 Todo review sweep and project-wide checks

Parent: [[TODOs/Refactoring/Clean_Architecture_Review]]. Lists: [[TODOs/Refactoring/Clean_Architecture_Review/Q8_Todo_Review_Sweep - Lists]]. Analysis only; no source edited. Scans: throwaway Python lexer over `Assets/Scripts` without `Tests/` and `Editor/` (2,127 files, 2,289 types), working tree 2026-12-02.

## Summary

- **28 marker lines** (27 markers; `ProjectScope:74` spans 3 comment lines). 21 added in `de0bf56a4` (2026-12-02 "add review comments"); 7 older (`IHealthFacade:8` 2025-05-08, `ShipType:3` 2026-10-02, `EnemyFactionController:39` 2026-10-03, `ISettingsService:8,17,18` 2026-11-03, `LifecycleOrders:3` 2026-11-04). None uncommitted.
- Verdicts: **17 valid**, **6 partly valid**, **5 not valid**.
- 27 already answered in module notes (01, 02, 03/08, 13, 16 A, 18, 19). New: `BattleLossTracker:47`.
- Disagreements with module notes: 2 — `BattleNotificationFeed:174` (plan 19 keeps `private static`, the marker asks to move it → Question 1); `ProjectScope:74` (plan 02 "keep the copy" is superseded by the Q1 `BattleSession` decision). Refinements: 4 (`EconomyNotifier:145`, `ProjectScope:151`, `BattleFpsHistory:74`, `ISettingsService:18`).
- Part B:
  - Static methods in non-static types: **526** (private 356, public 135, internal 34, protected 1) in 278 types; 14 Burst job helpers excluded. Decided rule moves **127**; the markers' rule moves **470**.
  - Enum conversions with meaning: parallel enums **6 maps / 7 files**; enum → asset key or folder **15 files / ~30 sites** + string ledger ids 6 files; enum → player text **16 switch files + 12 raw `ToString`/`GetNames` sites**; wire/save/telemetry ~40 int casts + ~35 name strings.
  - Unbraced bodies: **6,931** (same line 4,799; next line 2,132) in 827 files; braced 4,207. No brace or order rule in `.editorconfig`.
  - Member order: 147 files break state order (field after a method 71 files; `[SerializeField]` after private state 58; const after fields 32 types). Public method after a private one: 321 of 1,684 types.

## Markers

Format: comment → code → ask → **Answer** → **Change** (kind, plan) → module note.

### 01 Foundation

**`BaseSystem/IGameCommand.cs:10`** — `//todo: review is it good name for this interface ?`
- Code: `StartBattle(BattleDefinition)`, `LoadBattle(BattleSave)`, `ExitGame()`; impls `GameController`, `OnlineHostGameCommand`; 4 consumers.
- **Answer:** valid. Not a command object; it is the game's top-level navigation port.
- **Change:** `IGameCommand → IGameFlow`, `OnlineHostGameCommand → OnlineHostGameFlow`, move to `Battle/Flow`. Rename + move, plan 01/04. Module note F4: "no; `IGameFlow`" — approved. Agree.

**`BaseSystem/Patterns/Visitor/IVisitor.cs:3`** — `//todo:review - do we need that gof pattern`
- Code: `IVisitor<T>.Handle(T)`; one user `IReinforcementVisitor : IVisitor<ISpawnShipUi>` (`Entities/Reinforcement/IReinforcementVisitor.cs:14`).
- **Answer:** valid. No double dispatch, no element hierarchy → not Visitor; a row-click callback.
- **Change:** delete `IVisitor<T>` + folder; rename `IReinforcementVisitor` (plan 01 proposes `ISpawnShipRowHost`, `Handle → Select`). Delete + rename, plan 01/13. Module note F3: "delete" — approved. Agree.

**`Services/Analytics/BattleFpsHistory.cs:74`** — `//todo: review - why static method in non static class - maybe move to static helper or method ext ?`
- Code: `internal static void EnsureSchema(string path)` `:75–96`; upgrades the CSV header; no instance state; `internal` only because `BattlePerformanceCaptureReportTests:112,116` call it.
- **Answer:** partly valid. `static` is correct C#; it is a test hook plus a schema rule of this file's CSV.
- **Change:** under decided rule: keep. Under the markers' rule: `BattleFpsHistorySchema.EnsureCurrent(path)` static class beside it. Style, plan 01. Module note: "static is correct". Agree; outcome depends on Question 1.

**`Services/Analytics/BattleFpsHistory.cs:98`** — same comment.
- Code: `private static string Quote(string)` `:99`. Same body in `Services/Timing/BattlePerformanceCaptureReport.cs:133`; a third variant with JSON escaping in `Editor/BattleProfilerDecoder.cs:101`.
- **Answer:** valid, for a different reason: duplicated rule.
- **Change:** one `internal static class CsvText { Quote }` in `Platform/Diagnostics/Performance` once both files move there. Move, plan 01. Module note agrees.

**`Services/Analytics/DisabledAnalyticsService.cs:5`** — `//todo: review -  empty blank class - check how people handle it differently without spawning empty classes`
- Code: 7 empty methods; registered under `#if UNITY_EDITOR && !ANALYTICS_EDITOR` (`ProjectScope.cs:137–141`).
- **Answer:** not valid. This is the Null Object pattern, the usual answer. Alternatives: optional injection + `?.` (breaks the no-silent-null rule), `#if` at every call site (spreads build flags), consent gate inside `UgsAnalyticsService` (still initialises UGS in Editor).
- **Change:** keep; drop `: Service` base (dead base types). Style, plan 01. Module note: "Null Object; keep" — agree.

### 02 Composition

**`Services/VContainer/Lifecycle/LifecycleOrders.cs:3`** — `//todo: trying to control order is bad - refactor contracts so it must work with order control`
- **Answer:** partly valid. Plan 02 audit: 8 of 21 constants can go by contracts (lazy view/source creation, `IPostTickable`); 12 encode teardown ownership or the late-tick frame pipeline; `ORDER_INPUT_INITIALIZE` unknown.
- **Change:** decided: investigate the whole class during implementation; keep orders until each dependency is verified. Behaviour change per constant, plan 02. Agree.

**`Services/VContainer/Scopes/AssetLifetimeScope.cs:11`** — `//todo: review - check if _ownedAssets used in all inheritors`
- Code: `OwnAssets` callers: `ProjectScope.cs:62`, `SkirmishScope.cs:136` (+2 test scopes). 6 other inheritors borrow `Parent.Assets` (`:29`).
- **Answer:** not valid. By design only the two cache owners set it; `OnDestroy:45` releases it.
- **Change:** leave; delete the todo. Plan 02 agrees.

**`AssetLifetimeScope.cs:34`** — `//todo: review - we have template method pattern here but no one inherit it - just in case …`
- **Answer:** not valid. `OwnAssets` is a protected helper with 2 callers, not a template method.
- **Change:** leave. Plan 02 agrees.

**`Services/VContainer/Scopes/ProjectScope.cs:54`** — `//todo: review async for awake is bad practive as awake is event function`
- Code: `protected override async void Awake()` `:55–94`; `autoRun = false`, awaits Addressables init + preload, then `Build()`.
- **Answer:** partly valid. Unity ignores the returned task, so `async void` is the only way to await in `Awake`; exceptions after the first `await` reach Unity's log via the main-thread context (rethrow at `:92`). The pattern is deliberate: the container must not build before preload.
- **Change:** optional, cosmetic: `Awake` stays sync and calls `private async void BootAsync()` holding the same body. Style, plan 02. Module note: "cosmetic" — agree.

**`ProjectScope.cs:70`** — `//todo: review "MusicSource" -magic string + BeginPreload with GameObject but not specific type - no addressables key (asset mapping)`
- Code: `assets.BeginPreload<GameObject>("MusicSource")`; consumer `MusicService.SOURCE_PATH = "MusicSource"` (`MusicService.cs:23,54`, `LoadComponent<AudioSource>`).
- **Answer:** valid for the string (2 copies). `GameObject` is required: `CachedAssetService` caches by `(Type, key)`; `LoadComponent` → `Load<GameObject>`.
- **Change:** `public const string MusicService.SOURCE_KEY`, read by `ProjectScope`; or the source prefab as an `AssetReference` on `MusicAudioData` (one key less). Rename, plan 02/21. Agree.

**`ProjectScope.cs:74–76`** — `//todo:why GameData instantiated here //- even if BattlePreloader needed it - //we need find another way to do it - not mix dependency injection and monobehaviour instantiation`
- Code: `GameData = Instantiate(assets.Load<GameData>(nameof(GameData)))`; read at `:79` for battle preload; destroyed `:166–167`.
- **Answer:** valid. `GameData` is a field-less `ScriptableObject` holding session state; the copy only stops runtime writes reaching the asset.
- **Change:** decided (Q1): plain `BattleSession` class in project scope (`new BattleSession()`); delete the asset, the `Instantiate` and the destroy. Behaviour-neutral replace, plan 04/02. **Disagree** with plan 02 ("keep the copy") — superseded.

**`ProjectScope.cs:85`** — `//todo: review - investigate do we need handle this specific exception - and why we have it empty`
- Code: `catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }`; token = `destroyCancellationToken`.
- **Answer:** partly valid. Needed: it fires only when the scope is destroyed mid-boot; `OnDestroy` (`:158–170`) and base `OnDestroy` already dispose preloader, loader and owned assets. Without it, quitting during boot logs a false error.
- **Change:** keep; replace the todo with a one-line reason. Style, plan 02. Agree.

**`ProjectScope.cs:102`** — `// todo: review - why using static helpers here . what's the point`
- Code: `AssetRegistrations.RegisterShared<SceneData>(builder, Assets)`; static class, 1 line (`builder.RegisterInstance(assets.Load<T>(typeof(T).Name)).AsImplementedInterfaces().AsSelf()`), 24 call sites in 10 files.
- **Answer:** valid on call shape. The helper is fine; the static-call form reads unlike the rest of the builder chain.
- **Change:** extension `builder.RegisterAsset<T>(IAssetService assets)` in the same static class (rename class `AssetRegistrationExtensions`). Rename, plan 02. Agree.

**`ProjectScope.cs:147`** — `//todo:review we AssetMappingData but still use nameof for type`
- Code: `assets.BeginPreload<FactionCatalog>(nameof(FactionCatalog))` ×3; `AssetMappingData.GetAssetKey` maps a logical key → GUID and falls back to the key.
- **Answer:** valid. The type name is the logical key, so the `nameof` repeats the type argument.
- **Change:** overload `BeginPreload<T>()` using `typeof(T).Name`, same convention as `RegisterShared`. Rename, plan 02. Agree.

**`ProjectScope.cs:151`** — `//todo:review - why BeginPreload use GameObject type - why not specific impl`
- Code: `BeginPreload<GameObject>(nameof(UiService|MainMenuUi|FadeUi|TooltipUi))`.
- **Answer:** valid on readability; the `GameObject` type is required by the cache key (as at `:70`).
- **Change:** `BeginPreloadPrefab<TComponent>() where TComponent : Component` = `BeginPreload<GameObject>(typeof(TComponent).Name)` → `assets.BeginPreloadPrefab<MainMenuUi>()`. Typed and cache-safe. Rename, plan 02. **Refines** plan 02 (it stopped at "GameObject is required").

### 03 Entity Core / 08 Health

**`Entities/BaseEntity/EntityFacades/IHealthFacade.cs:8`** — `// todo: add HasCommand<T>: bool`
- Code: interface has only `ApplyDamage`; 39 production files call `TryGetFacade(out T _)` as a presence check.
- **Answer:** valid need, wrong file. "Command" is the legacy facade name.
- **Change:** `public static bool HasFacade<TFacade>(this IEntity entity) where TFacade : IEntityFacade` in a static class beside `IEntity`; delete the todo. Facade audit also renames `IHealthFacade → IDamageableFacade`. Add, plan 03. Module notes 03 F10 and 08 agree.

### 04 Game Flow

**`Services/BattleService/BattleLossTracker.cs:47`** — `// todo review   iterate dictionary  is slow - not a bug if invoked only on a start or end of lifetime`
- Code: `LateDispose()` `:43–50`: `foreach (var subscription in _subscriptions) subscription.Key.HealthModel.OnDestroy -= subscription.Value;`.
- **Answer:** not valid. `Dictionary<,>` `foreach` uses a struct enumerator (no allocation); O(n) once per battle scope teardown. No module note answered it.
- **Change:** leave; delete the todo. Separate decided change: loss identity via `IStructureKindFacade.TypeId` (Q2). Plan 04.

### 13 Economy

**`Entities/Faction/Model/ShipType.cs:3`** — `//todo: not scalable - refactor`
- **Answer:** valid. 81 values; each new ship edits the enum + ~6 files.
- **Change:** this refactor only moves `ShipType` to `Battle/Entities/Shared`; [[TODOs/Refactoring/Faction_Scalability]] phase 2 replaces it with `ShipDefinition` assets keeping today's ints as stable ids (saves, commands). Move, plan 13. Module notes 13 and 05 agree.

### 16 Enemy AI

**`Entities/EnemyFaction/Controllers/EnemyFactionController.cs:39`** — `//todo: why we have here spawn logic`
- **Answer:** valid. History only (AI rounds 2–9); ~470 of 1,148 lines land ships, launch squadrons, place structures.
- **Change:** split into `EnemyProductionService` (buy/queue/refund) + `EnemyDeploymentService` (~430) + static pure `EnemyDeploymentRules` (~90); structure creation → `EnemyStructurePlacementService`. Split, move only — the Q4 decision forbids AI business-logic changes, so keep check order exactly. Plan 16. Module note 16 A agrees.

### 18 Persistence

**`Services/Settings/ISettingsService.cs:8`** — `//todo: check if saving operation run async`
- **Answer:** not valid as a problem. `JsonSettingsRepository.Save` is sync on the main thread; a few KB with temp write + `File.Replace`. Save must finish before `Saved` is promoted.
- **Change:** none; delete the todo. Plan 18 agrees.

**`ISettingsService.cs:17`** — `SettingsData Saved { get; } // todo: don't share data - share behaviour`
- **Answer:** valid. 9 readers each read one value.
- **Change:** delete `Saved`; add `IGameplayPreferences { AutoPowerAbilities, ShowHints, ShowFps, ControlGroupModifier }` (like `ICameraPreferences`) + `HasAnsweredUsageConsent`, `GetLobbyOccupant(slot, online)`. Behaviour-neutral, plan 18. Agree.

**`ISettingsService.cs:18`** — `SettingsData Draft { get; } // todo: don't share data - share behaviour`
- **Answer:** partly valid. The draft is the settings screen's edit buffer; its sections already hold behaviour (clamping setters). 4 readers, all the settings screen.
- **Change:** keep the data; split `ISettingsDraft` (draft + apply/revert/discard) from `ISettingsService` so other code cannot see it. Plan 18 lists the split as optional; **recommend doing it** — it is the part of the marker that is cheap.

### 19 Battle UI (notifications)

**`Services/BattleNotifications/BattleNotificationFeed.cs:174`** — `//todo:review - static method in non static class . use ext method or static helper`
- Code: `private static float Lifetime(BattleNotificationPriority)` `:175–186`, 5-arm switch over constants, 1 caller.
- **Answer:** depends on Question 1. Under the decided rule it stays; under the markers' rule it becomes `BattleNotificationPriorityExtensions.Lifetime(this BattleNotificationPriority)`.
- **Change:** see Question 1. Style, plan 19. **Disagreement:** plan 19 says keep `private static`; the user's own marker asks to move it.

**`Services/BattleNotifications/EconomyNotifier.cs:145`** — `//todo: review - static method in non static class`
- Code: `private static bool IsUnit(UnitRequest r) => r is ShipUnitRequest || r is SquadronUnitRequest;` (`:146`, callers `:93,100`).
- **Answer:** valid; the root issue is the type test, not `static`.
- **Change:** add `public abstract UnitRequestKind Kind { get; }` to `UnitRequest` (enum already exists and is the wire vocabulary); notifier tests `request.Kind is UnitRequestKind.Ship or UnitRequestKind.Squadron`; `UnitRequestKey.From` (`:24–37`) drops its type switch. Behaviour-neutral, plan 13/19. **Refines** plan 19 (`IsFleetUnit`).

**`Services/BattleNotifications/SuperWeaponNotifier.cs:76`** — `//todo: review - this is core game logic - no magic string … must be in superweapon data`
- Code: `WeaponName(SuperWeaponType)` `:72–81`, 3 literals.
- **Answer:** valid. `SuperWeaponCatalog.Get(type)` returns `FactionData` for any faction; asset `Settings/Data/Factions/Shared/SuperWeaponCatalog.asset:20,37,54` holds the same 3 names. Comment `:71` ("enum name stands in") is outdated.
- **Change:** `_superWeapons.Get(type).DisplayName`; delete switch + comment. Same text → no visible change. Plan 19/11. Agree. Side note: `FactionData` carries both `displayName` and `Name` (`FactionData.cs:10,26`), equal in this asset — two fields for one vocabulary.

**`Services/BattleNotifications/ThreatNotifier.cs:162`** — `//todo: review why we're using Time.unscaledTime - use ITimer`
- Code: `:158` and `:162` measure the 20 s `FLEET_QUIET_PERIOD` with `Time.unscaledTime`.
- **Answer:** valid. Counts paused time and shrinks with game speed; untestable.
- **Change:** decided: `BattleClock` battle time (not `ITimer`, which is a countdown), together with `FactionAnnouncementService.cs:32,275`. **Behaviour change**, own wave. Plan 19. Agree.

**`ThreatNotifier.cs:177`** — `//todo: review class in class - depth complication`
- Code: `private sealed class Subscription` `:178–202`: 10 public fields for 4 unrelated watches.
- **Answer:** valid.
- **Change:** split by watch: `StructureAttackNotifier`, `UnitLossNotifier`, `EnemyContactNotifier`; each holds one `Dictionary<IEntity, (facade, handler)>`; no nested type. Split, plan 19. Agree. Same pattern: `MiniMapAlertPresenter.HealthWatch`.

**`ThreatNotifier.cs:180`** — `//todo: review - mixed order of class state`
- **Answer:** valid; also public mutable fields on a class. Disappears with the split. Style, plan 19. Agree.

## Implicit user rules

Derived from the markers; candidates for phase 8.

1. No static methods in instance classes; use an extension method or a static helper class — `BattleFpsHistory:74,98`, `BattleNotificationFeed:174`, `EconomyNotifier:145`.
2. Helpers read like the API they extend; prefer extension methods over `Helper.Do(builder, …)` — `ProjectScope:102`.
3. No magic strings: keys and display text come from data or one owned constant — `SuperWeaponNotifier:76`, `ProjectScope:70`.
4. Load and register by type, not `GameObject` + string — `ProjectScope:70,147,151`.
5. Gameplay timing uses the game's clock, never `UnityEngine.Time` — `ThreatNotifier:162`.
6. No nested classes — `ThreatNotifier:177`.
7. Fixed member order; braces on every body — `ThreatNotifier:180`, braces added in the same commit, `temp refactor notes`.
8. No speculative patterns or base hooks; a pattern needs a current use — `IVisitor:3`, `AssetLifetimeScope:11,34`, `DisabledAnalyticsService:5`.
9. A name states the role — `IGameCommand:10`, `HasCommand` naming.
10. Interfaces share behaviour, not data documents — `ISettingsService:17,18`.
11. Composition roots register; they do not create runtime state or mix DI with instantiation — `ProjectScope:74`.
12. Unity event functions stay simple and synchronous — `ProjectScope:54`.
13. No empty catch without a stated reason — `ProjectScope:85`.
14. One responsibility per class; spawning is not production — `EnemyFactionController:39`.
15. No reliance on execution order — `LifecycleOrders:3`.
16. Enum vocabularies that grow with content belong in data — `ShipType:3`.
17. Hot-path cost is checked, but one-off teardown is acceptable — `BattleLossTracker:47`.

## Static methods

- Scope: `static` methods declared directly in non-static classes and structs. Excluded: static classes (extension classes included), operators, `Main`, 14 helpers in `[BurstCompile]` job structs.
- Found **526** in 278 types / 277 files (classes 496, structs 30): private 356, public 135, internal 34, protected 1.
- Classification (heuristic over all 526; sample of 40 checked by hand, in Lists):
  - pure helper 429 (314 private);
  - factory `Create/From/Parse/TryParse/New` 56; plus 16 named constructors returning their own type (`ShipRoutePiece.Line/Arc`, `UnitTypeId.Ship/Squadron`, `UnitHealthSave.ForShip`, `BattleSaveSlot.Named`, …);
  - engine/IO calls 19 (`Destroy`, `File`);
  - enum mapping switch 16;
  - hidden global state 6 — all `BattlePerformanceCapture` (static facade over `_instance`, dev-only).
- Must stay static (CPU rule): `NavMeshBuckets.Key`, called from 3 Burst jobs; the 14 excluded job helpers.
- Static mutable fields in instance types: 6 (`MatchNebula._previousVariant`, `EnemyShipTaskGroup._nextGroupId`, `ShipTangentFailureSnapshot._captureIndex`, `BattleBuiltinRecorders._dumped`, `BattlePerformanceCapture._instance`, `_reportWrite`).
- Top folders: `Services/Enemy` 78, `Services/Saves` 49, `Entities/EnemyFaction` 40, `Entities/Map` 37, `Services/Networking` 24. Top types: `BattlePerformanceCapture` 15, `BattleSaveValidator` 12, `EnemyDefenseStrategy` 10, `EnemyTaskForceExecutor` 10.

| Rule | Moves | Files |
|---|---|---|
| A — decided (Q6): private static allowed; public only `Create/From/Parse` | 127 (public 92, internal 34, protected 1) | 83 |
| A′ — A + named constructors returning own type + `internal` test hooks allowed | ~100 | ~70 |
| B — markers: no static method in an instance class (factories allowed) | 470 | 246 |

- Under A′ the 4 marked methods: `Lifetime` stays; `IsUnit` disappears (`Kind`); `Quote` → `CsvText`; `EnsureSchema` stays (test hook).

## Enum conversions

Scan: `switch` arms and switch expressions, casts, `Enum.*` API, `nameof(Enum.X)`, `ToString()`/concatenation/interpolation on enum-typed names, `Dictionary<Enum, Enum|string>`. 136 production enums. Full file:line lists in Lists.

| Group | Count | Worst cases |
|---|---|---|
| (a) parallel enums | 6 maps, 7 files | `MarkType ↔ TacticalMarkerType` by offset arithmetic (`MarkView.cs:69`, `MiniMapMarkerPresenter.cs:28`) — breaks silently on reorder; `SkirmishSlotOccupant ↔ EnemyAiDifficulty` mapped twice (`SkirmishModel.cs:258–260`, `TutorialSetupModel.cs:86–91`); `SiteFacilityType → DefendPlatformType` same names, different ints (`SiteFacilityTypeExtensions.cs:8–16`); `SelectionType → MarkType` (`MiniMapUnitMarkerPresenter.cs:110–112`), `→ UiSelectSfx` (`SelectionSfx.cs:65–66`) |
| (b) enum → asset key / folder | 15 files, ~30 sites; + 6 files / 16 sites string ledger ids | convention `<ShipType>ShipView`, `<SquadronType>SquadronData/View`, `<FactionType>SpaceStationView` repeated in factories, `BattleAssetPreload`, `BattleSaveValidator`, `ShipSpawnClearance`, `UnitSheetCatalog`, `UnitCombatProfileCatalog`, `ShotPoolPrewarmer`, `FactionUiController`, `SimulationSetupUiController`; switch tables `DefendPlatformAssets.cs:7–25`, `MiningFacilityAssets.cs:9–12`; save folder `JsonBattleSaveRepository.cs:88` (`mode.ToString()`, plan 18); `UnitRequest.Id = key.ToString()` (`UnitRequest.cs:25`) used as reservation keys (`EnemyProductionStrategy`, `EnemySuperWeaponController`, reinforcement placements, `ReinforcementSaveSource`) |
| (c) enum → player text | 16 switch files (~100 arms) + 12 raw `ToString`/`GetNames` | `ShipClass` labels twice and inconsistent: `FactionUi.cs:432–437` "Battle Cruiser", "Heavy Cruiser" vs `UnitTooltipContent.cs:44–50` "Battlecruiser", "Heavy cruiser"; `BattleOutcome` text twice (`EndGameUi.cs:59–61`, `BattleOutcomeNotifier.cs:31–33`); super weapon names (`SuperWeaponNotifier.cs:77–79`, data exists); `PlanetSelectionPopupUi.cs:80–87`; raw enum names shown to players: `SkirmishUi.cs:218`, `SurvivalUi.cs:63` (`Enum.GetNames`), `BattleOpponentLabels.cs:30`, `SurvivalHudUi.cs:44`, `SaveBrowserUi.cs:164`, `UnitActionsPresenter.cs:115` |
| (d) wire / save / telemetry | ~40 int casts in 12 files; ~35 name strings | ints: `PlayerCommandSerialization` 9, `UnitRequestKey` 6, `BattleSaveValidator` 7, `BattleUnitLoss` 5, `StructureSave` 3, menu snapshots 10 → stable-id rule (Q6). Names: `DisplaySettingsData.windowMode` saved as enum name (`:10,21,66–68`, falls back to Borderless); analytics/crash values `UgsAnalyticsService` 11 + 3 win/loss literals, `UnityCrashContext` 5, `BattleMapTelemetry` 6, CSV telemetry ~10; Steam lobby `mode` string shown in other players' browser (`OnlineMatchService.cs:292,309`) |
| (e) harmless | ~76 log/exception interpolations; ~25 menu dropdown index casts; `OrderCursorService.cs:66–72`; 51 `IsDefined`/`GetValues` | dropdown casts are safe while options are built from the same enum |

- Cross-check plan 18: the save folder (`Saves/<GameMode name>/`) and `GameMode` checks are group (b) and (d); renaming a `GameMode` member orphans existing saves.
- Cross-check plan 10: platform/mining address switches → catalogs (decided) cover 2 of the (b) files.
- **Recommended rule:** an enum value is an id. It never becomes an asset key, a file/folder name or player text through `ToString`, concatenation or a switch scattered over callers. Text and addresses come from one mapping per enum: a data catalog where one exists (`SuperWeaponCatalog`, `FactionData.Name`), else one `XLabels`/`XAssetKeys` static class. Parallel enums get one explicit map beside the owner enum; no offset arithmetic. Persisted and wire forms use explicit ints. Enum names in telemetry are allowed and documented as rename-sensitive.

## Braces

- 11,138 `if/else/for/foreach/while` bodies: braced 4,207 (38%), **unbraced 6,931**.
  - same line 4,799 (`if` 4,239, `foreach` 242, `else` 174, `for` 115, `while` 29);
  - next line 2,132 (`if` 1,222, `foreach` 566, `for` 276, `else` 55, `while` 13).
- 827 of 2,127 production files. Top folders: `Services/Enemy` 1,376, `Services/Networking` 393, `Entities/EnemyFaction` 342, `Entities/Map` 319, `Components/Weapon` 276. Top file: `EnemyStrategicContextBuilder.cs` 304.
- Fix cost: mechanical. Rider Code Cleanup "add braces" or `dotnet format style` with `csharp_prefer_braces = true` (IDE0011). About +18.7k lines (+3 per same-line, +2 per next-line body). No logic change; compile + related tests verify.
- Enforcement today: none. `.editorconfig` holds formatting + const naming only; no `Directory.Build.props`, no shared Rider `.DotSettings` (only `.user`), no `csc.rsp` analyzers. Likely, not verified: Unity's compiler does not run IDE0011, so an `.editorconfig` rule warns only in the IDE; a source-scan EditMode test (like `TestCategoryCoverageTests`) would enforce it in CI.
- Timing: see Question 3. Every refactor wave edits these files; a formatting change mixed into a move commit breaks git rename detection and buries the real diff.

## Member order

- Order used by well-kept files (`HealthModel`, `BattleNotificationFeed`, `SelectionService`, `EconomyModel`, `CloakComponent`, `EndGameUi`):
  1. `const` → `static readonly`;
  2. `[SerializeField]` fields, grouped by `[Header]`;
  3. injected dependencies (`readonly` in plain C#; `[Inject]`-assigned in MonoBehaviours);
  4. other `readonly` collections → mutable state;
  5. events → properties (public first);
  6. constructor / `Construct` → lifecycle (`Initialize`, `Tick`, `Release`/`Dispose`) → public methods → private methods.
- Deviations (1,684 classes/structs with members):
  - field declared after the first method/ctor: 72 types / 71 files (70 sandwiched between methods);
  - `[SerializeField]` after private state: 61 types / 58 files (e.g. `ShipMoveComponent.cs:72–88` interleaves 6 serialized fields with state);
  - `const`/`static readonly` after instance fields: 32 types;
  - ctor after a method: 70; events after methods: 14; public property after methods: 153;
  - public method after a private method: 321 types (19%; often "helper below caller").
- 147 files break the state order. Worst: `EnemyStrategicContextBuilder.cs` (116 fields after methods; 4,028 lines, 2 types), `EnemyTaskForceExecutor.cs`, `SkirmishUi.cs`, `SettingsUi.cs`, `FactionUi.cs`.
- Inspector: moving a non-serialized field changes nothing. Moving a serialized field changes display order only; Unity serializes by field name, so data survives. Never split a `[Header]` group or reorder inside it (AGENTS Serialized Field Naming). 21 files use `[Header]` (72 attributes).
- Proposed written rule: the 6 steps above; `[Header]` groups keep their order and members and count as one block in step 2; nested types last (or none, rule 6 above). Apply when a file is touched, not as a big bang. See Question 4.

## Analytics

- Reviewed in [[TODOs/Refactoring/Clean_Architecture_Review/01_Foundation]] (F6–F8, inventory) and [[TODOs/Refactoring/Clean_Architecture_Review/18_Persistence]] (disk writers).
- Found: `IAnalyticsService` + UGS adapter + Null Object + 6 plain-data DTOs (C4 confirmed) + trackers → `Platform/Analytics`. `PerformanceAnalyticsSampler` serves 3 actors. Timing ↔ Analytics ↔ Combat cycle via `BattlePerformanceCapture` reading `CombatAttackCoordinator` thresholds. 4 static mutable holders in dev-only capture (accepted).
- Decided: `Platform/Diagnostics` approved; split sampler → UGS sampler + dev-only `BattleHitchMonitor`; delete the `[Squadrons]` log; `FrameTimeHistogram`, `BattleFpsHistory`, capture → `Platform/Diagnostics/Performance`; telemetry kept in dev and release with one Diagnostics settings group (logs, telemetry toggles, default on); drop `: Service`.
- Open: `CombatAttackCoordinator` pushes thresholds once (fix 2 of F6) — needs synthesis; telemetry sink `Platform/Diagnostics/Telemetry` (plan 18); `AutoPowerTelemetry` IO errors and unpruned `NetworkStatsFiles` (defects, not scheduled).
- Added by this sweep: `UgsAnalyticsService.cs:35–74` sends enum names as event values (11 sites) → renaming a `GameMode`, `MapType`, `PlanetType`, `FactionType` member changes dashboards silently (enum group d). `Quote` exists 3× (`BattleFpsHistory`, `BattlePerformanceCaptureReport`, Editor `BattleProfilerDecoder` with different escaping). `EnsureSchema` is `internal` only for tests.

## Audio

- Reviewed in [[TODOs/Refactoring/Clean_Architecture_Review/21_Audio_Graphics]]; decisions in [[TODOs/Refactoring/Clean_Architecture_Review/Q6_Platform_Menu_AI_Questions]].
- Found: 43 play/refuse rules; 4 per-unit cooldowns live in `AudioShipComponent`/`ShipShieldAudioState`; unit code resolves sound data (`ShipSfxData`, profiles); `SuperWeaponFireService` and `WorldMarkerController` own `AudioSource`s; `FactionAnnouncementService` 335 lines, 13 deps; voice channel owned by 2 services; `GraphicsUpscalerSupport` static holder; ambience desync after one failed transform lookup.
- Decided: the 4 cooldowns move into `ShipSfxService` keeping **game time**; cue API (`ShipCue`); orbital shots through the world sound service; marker ping stays UI feedback; no ship destruction sound (never existed — ignore); `MusicService` Addressables streaming stays a documented exception; `"MusicSource"` → one constant owned by `MusicService`.
- Open (plan 21 questions): "only the selected unit speaks" stays in the dialog component or moves; voice/announcer channel split. Not scheduled: ambience freeze fix (resolve transform at `Add`).
- Sweep numbers for audio: 2 private statics, 163 unbraced bodies, 0 state-order breaks; no markers in `Services/Audio`.

## Questions for the user

### 1. Static methods in instance classes

- **Today:** 526 static methods in 278 non-static types (private 356, non-private 170). Decided rule (Q6) moves 127 in 83 files; your markers' rule moves 470 in 246 files.
- **Why it matters:** your markers on `BattleNotificationFeed:174` and `EconomyNotifier:145` ask to move even private helpers; the recorded decision allows them. Reviewers and the phase 8 rule need one answer.
- **Options:**
  - A — keep as is, no rule: 0 files.
  - B — decided rule, clarified: private static allowed; non-private static only for factories (`Create/From/Parse` and named constructors returning their own type) and `internal` test hooks: ~100 methods, ~70 files.
  - C — your markers' rule: every static method leaves an instance class (extension or static helper class); factories and Burst helpers excepted: 470 methods, 246 files, ~150 new static classes.
- **Recommendation:** B. Private pure helpers sit next to their only caller; C creates many one-method classes (against Code Simplicity) and touches 246 files for no behaviour gain.
- **Decision needed:** B or C?

### 2. Enum → text, asset key and parallel enums

- **Today:** 16 files switch enums to player text (2 duplicated and inconsistent), 12 sites show raw enum names; 15 files build asset keys from enum names; 6 parallel-enum maps, 2 by offset arithmetic.
- **Why it matters:** renaming an enum member silently breaks prefabs, save folders, dashboards and UI text; duplicated labels already disagree.
- **Options:**
  - A — keep as is: 0 files.
  - B — the recommended rule above: one mapping per enum (catalog where data exists, else one `XLabels`/`XAssetKeys` class); explicit map for parallel enums: ~35 files.
  - C — all labels into ScriptableObject catalogs (designer-editable, localisation-ready): ~35 files + ~10 new assets and tests.
- **Recommendation:** B now; C only when localisation starts. Ship/squadron address convention stays until Faction_Scalability phase 2 replaces it with asset references.
- **Decision needed:** approve rule B?

### 3. Braces: when to run the formatting change

- **Today:** 6,931 unbraced bodies in 827 files; no enforcement.
- **Why it matters:** a repo-wide format conflicts with every open branch and every refactor wave touching the same lines.
- **Options:**
  - A — no rule: 0 files.
  - B — rule + one formatting-only commit **before wave 1** (after the dependency test lands); add the commit to `.git-blame-ignore-revs`: 827 files once.
  - C — rule + one formatting commit after the last wave: 827 files, but every wave diff mixes styles until then.
  - D — rule for touched code only: no big commit; mixed style for months.
- **Recommendation:** B. The script tree is clean now (no uncommitted `.cs`); later moves then compare formatted to formatted, so git rename detection works; every agent writes braced code from wave 1. Reorder members in the same commit? No — reordering needs judgment around `[Header]` groups.
- **Decision needed:** B, C or D?

### 4. Member order rule

- **Today:** 147 files break state order; 321 types place a public method after a private one.
- **Why it matters:** the rule goes into AGENTS.md; method placement decides whether 321 types are "wrong".
- **Options:**
  - A — no rule: 0 files.
  - B — state order (steps 1–5 above) + methods: ctor/`Construct` → lifecycle → public → private; apply when a file is touched: 147 + 321 types over time.
  - C — B, but private helpers may sit below their first caller (stepdown): 147 files.
- **Recommendation:** C. State order is what your marker flags; forcing all private methods down separates helpers from their callers in large classes.
- **Decision needed:** B or C?

## Not verified

- Scans are a regex lexer, not Roslyn: counts may be off by a few percent (attributes, `#if` blocks blanked, nested lambdas). Static classification beyond the 40-sample is heuristic.
- Enum group counts are approximate; type inference for `ToString` uses declared names only.
- Unity compiler handling of `.editorconfig` IDE rules (IDE0011) not tested.
- Whether `UnitRequest.Id` strings travel on the wire (command messages carry ints per `PlayerCommandSerialization`; Id use on the wire not checked).
- Whether an Addressables address `"MusicSource"` has an `AssetMappingData` entry.
- No Serena reference counts; no tests or Unity commands run.
