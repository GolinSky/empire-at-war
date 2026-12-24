---
category: Features
status: in-progress
created: 2026-12-22
updated: 2026-12-24
---
# Skirmish Classic Ruleset

## Goal
- Skirmish gets a second ruleset, **Classic**: fleet capacity 90 (tunable in data; 60 until 2026-12-24), no battlecruisers, no dreadnoughts, no Fortification III.
- Same screen, same battle scene, same saves and online flow as Skirmish. Reuse the Super Weapons option path.
- AI plays under the same rules with no special-case code.

## Decision
- **Classic = a ruleset of Skirmish, not a `GameMode`.**
  - Why: `GameMode` picks the composition mode, save folder and HUD preload (~15 production switch sites). Classic differs in two rule values.
  - Avoid: `GameMode.SkirmishClassic`; a fifth entry in `BattleModes`.
- **The id travels, the values live in data.** `BattleDefinition.Ruleset` (`BattleRuleset { Standard = 0, Classic = 1 }`) → `BattleRulesCatalog.Get(ruleset)` → `BattleRules`.
  - Why: the cap gets one owner (today `ReinforcementData.MaxUnitCapacity`); "60" changes in an asset; old saves default to `0` = Standard.
  - Avoid: a `BattleFeatures.HeavyShips` flag. `SimulationPreset`, the survival wave attacker and the tutorial opponent use `BattleFeatures.None` → a positive flag strips their heavy ships; a negative flag fights `player.Features & features` (`BattleDefinition.cs:29`).
  - Avoid: raw cap and class list in save and lobby (no caller needs custom values).
- **Ship ban sits in `FactionRoster`.** `Ships` becomes a filtered copy when the rules ban classes. Production UI, unlock notifier, announcer and the enemy AI already read the roster.
  - Why: the AI buys only from `roster.Ships` (`EnemyFactionModel.ShipFactionData`); no KeyNotFound path and no stall found (static reading).
  - Avoid: mutating `FactionDefinition.Ships` (shared; `FactionCatalog`, `UnitCombatProfileCatalog`, tooltips, `ShipFactory` need all ships).
- Filter by `ShipData.ShipClass`, never by name: Republic `HeavyDreadnought` = HeavyCruiser (stays); Separatist `RecusantDreadnought` = BattleCruiser (banned); Republic `Praetor` = Dreadnought.
- Diagram: `Logs/Diagrams/skirmish_classic_ruleset/skirmish_classic_ruleset.png` (source `.puml` beside it).

## Current State (verified 2026-12-22)
- Setup: `SkirmishModel` → `SkirmishPreset.Create(players, planet, size, victoryCondition, startingMoney, superWeapons, mapSeed)` → `BattleDefinitionBuilder` → `BattleDefinition`.
- Online lobby: `SkirmishLobbySnapshot` JSON. Host re-seats through `SkirmishLobbySetup.Seat`: FromJson → `ApplyLobby` → `CaptureLobby` → JSON. A field missing on either side resets silently.
- Online start, restart, reconnect: `BattleSetupSave` JSON (`BattleStartMessage.SetupJson`, `OnlineMatchService.cs:469/490/718/809`) → `SkirmishSetupSave.Rebuild()`. The client derives cap and roster from the definition.
- Load: `GameFlow.LoadBattle` calls `Setup.Rebuild()` before `BattleSaveValidator.Validate(save, definition)` → ruleset known before rosters.
- Cap: `ReinforcementData.MaxUnitCapacity` = 120 (`Assets/Settings/Data/Reinforcement/ReinforcementData.asset:942`).
  - Humans: `ReinforcementModel` (its only use of `ReinforcementData`). HUD, tooltip, `EconomyAnnouncer` read the model.
  - AI: `EnemyDeploymentService`, `EnemyProductionService`, `EnemyProductionStrategy` (injected); `EnemyPurchaseRules`, `EnemyShipPicker`, `EnemyFleetPlanPicker` (handed on). All six use `ReinforcementData` only for the cap.
  - Tests set the backing field by reflection: 66 lines in 4 files.
- `FactionRoster.Ships => Definition.Ships`; `ResearchLines` also a passthrough. Registered in `HumanPlayerScope.RegisterPlayerServices` and `AiPlayerScope` (`.WithParameter(faction).WithParameter(features)`); built by hand in `BattleSaveValidator.cs:68` without features (existing gap).
- `LOBBY_PROTOCOL_VERSION` = 7. `BattleSaveHeader.CURRENT_VERSION` = 6.

## Banned Ships (17)
| Faction | Ships (population) |
|---|---|
| Empire | Executor (50), Titan (30), Xyston (25), Resurgent (25), Allegiance (20) |
| Rebellion | Viscount Dreadnought (50), Home One (30, **hero**), Viscount Prototype (25), MC80 Independence (20), Mediator (15, level 4) |
| Republic | Mandator (35), Praetor (30), Secutor (20) |
| Separatist | Malevolence (25), Invincible (20), Lucrehulk (15), Recusant Dreadnought (15) |

- All unlock at station level 5 except Mediator.
- Largest remaining population cost: 14 (DH-Omni); most capitals 8–10.
- Level 5 ships left: Empire ISD II; Rebellion Nebula, MC80b Remonda; Republic Venator II, Rothana, Imperator; **Separatist none**.
- AI fleet jobs after the ban: SuperHeavy empty (target 0); every faction keeps Anchor, CapitalCarrier and Artillery ships at Standard grade.

## Implementation
One commit per phase. Compile once per phase (`unity recompile --json`); run the listed categories at phase end. Read `Rules/CODE_RULES` before C#, `Rules/TEST_GUIDELINES` before tests.

### Phase 1 — Cap moves to rules (refactor, no behaviour change)
1. [x] `Battle/Flow/BattleRuleset.cs`: `Standard = 0`, `Classic = 1` (persisted ints; never reuse).
2. [x] `Battle/Flow/BattleRules.cs`: `[Serializable]`, public constructor, `MaxUnitCapacity`, `BannedShipClasses`, `BansShips`, `Allows(ShipClass)`.
3. [x] `Battle/Flow/BattleRulesCatalog.cs` (`Data`, same shape as `SuperWeaponCatalog`): `Get(BattleRuleset)`. Asset loaded by class name; read `AssetPipeline/Guides/ADDRESSABLES_BUNDLE_GUIDE` first. Entries: Standard 120 / none; Classic 60 / BattleCruiser, Dreadnought.
4. [x] `BattleDefinition.Ruleset` + `BattleDefinitionBuilder.Ruleset` (default Standard).
5. [x] Register the catalog beside `ReinforcementData` (`BattleDataRegistrations.cs:27`); battle scope registers `catalog.Get(battle.Ruleset)`; preload beside `BattleAssetPreload.cs:159`.
6. [x] `ReinforcementModel(BattleRules)`; the six AI classes take `BattleRules` instead of `ReinforcementData`.
7. [x] Remove `ReinforcementData.MaxUnitCapacity`; reserialize the asset (Unity Asset Persistence steps).
8. [x] Tests: replace the 66 reflection lines with `new BattleRules(cap, none)`; ~10 `new ReinforcementModel(...)` sites; `BattleAssetPreloaderTests` key list.
- Verify: `Economy`, `EnemyAi`, `Audio`, `Core`, `Composition`; `-TestName DependencyDirectionTests`. `BattleScopeTickOrderSnapshotTests` unchanged.

### Phase 2 — Ruleset travels (plumbing, nothing selects Classic yet)
1. [x] `SkirmishPreset.Create(..., BattleRuleset ruleset, ...)` as a **required** parameter → compiler finds every caller: `SkirmishModel.CreateBattle`, `SkirmishSetupSave.Rebuild`, `SkirmishPreset.Default`, `ScenarioBattleLauncher.cs:70`, tests.
2. [x] `SkirmishSetupSave.ruleset` in `From` and `Rebuild`. Missing field → Standard. No save version bump.
3. [x] `SkirmishModel.Ruleset`, `SelectRuleset`, `CaptureLobby`, `ApplyLobby`; `SkirmishLobbySnapshot.ruleset` (int); `ISkirmishModelObserver.Ruleset`; `TutorialSetupModel` returns Standard.
4. [x] `LOBBY_PROTOCOL_VERSION` 7 → 8.
5. [x] `BattleMapTelemetry.cs:40-41`: add a `ruleset` field after mode and features (added at the end; check `Tools/BattleAudit` parsers).
6. [x] Tests: `BattleSetupSaveTests` round trip + old JSON without the field; `SkirmishModelTests` capture/apply; `OnlineLobbyModeTests` **through `SkirmishLobbySetup.Seat`**; `OnlineMatchRecoveryTests` protocol constant.
- Verify: `GameFlow`, `Networking`, `Core`.

### Phase 3 — Ship ban
1. [x] Separate bug-fix commit first: `BattleSaveValidator` passes each player's features to its roster.
2. [x] `FactionRoster` takes `BattleRules`, `IAssetService`, `ShipsData` (same seam as `ShipSpawnClearance`). `rules.BansShips` → `Ships` = new dictionary of allowed ships; otherwise the definition's dictionary (no lookups).
3. [x] `BattleSaveValidator` builds rosters with `catalog.Get(definition.Ruleset)`, `_assets`, `shipsData`.
4. [x] `PlayerCoreInstallerTests` registers `ShipsData`.
5. [x] Keep throwing indexers as they are (`UnitRequestKey.cs:43`, `ShipRequestRestore.cs:16`, `ProductionModel.cs:196`, `EnemyPurchaseRules.cs:125`): same contract as a disabled superweapon.
6. [x] Tests (wiring only, no pinned numbers):
   - Classic roster of each faction holds no ship whose `ShipData.ShipClass` is banned; Standard roster equals the definition.
   - Validator rejects a banned ship in a Classic save.
   - Per faction, levels 2–5, Classic roster: the AI fleet plan returns a pick, never a banned class; SuperHeavy target is 0.
- Verify: `Economy`, `EnemyAi`, `GameFlow`, `Composition`.

### Phase 4 — Menu
Read `UI_UX_GUIDELINES` and `UI_CODE_BUILD_GUIDE` first.
1. [x] `SkirmishUi.rulesetDropdown`: copy `victoryConditionDropdown` (`SetData<TEnum>` + labels in `SkirmishScreenText`); interactable by `CanEditSettings`. Prefab `Prefabs/Ui/MainMenu/SkirmishUi.prefab` through the Unity API.
2. [x] `ISkirmishPresenter.SelectRuleset`: `SkirmishRouteUiController`, `OnlineSkirmishLobbyUiController`, `TutorialRouteUiController` (locked, like Super Weapons), `SkirmishPresenterStub`.
3. [x] Tooltip in both switches (`SkirmishRouteUiController.HandleTooltipHover:175-191`, `OnlineSkirmishLobbyUiController:302+`). Text built from `BattleRulesCatalog` (capacity + banned class labels from `UnitLabels`) → never out of date. Menu loads the catalog through `IAssetService` (precedent `SimulationSetupUiController.cs:103`).
4. [x] HUD capacity, tooltip and cap-reached line need no change (they read `ReinforcementModel`).
5. [x] Tests: `SkirmishUiPrefabTests` binding list.
- Verify: `Ui`, `GameFlow`. → Classic playable. User gate: in-game check.

### Phase 5 — Research trim
- Weapons, Shields and Engines tier III has tier II's multiplier and only adds classes 5 and 11 → paid no-op under the ban; the AI buys it too.
1. [x] Roster `ResearchLines` becomes a per-roster dictionary when the rules ban classes: drop trailing tiers with the previous tier's multiplier whose added classes are all banned. Build new line data; never edit the shared asset.
2. [x] Validator uses the same rosters (`Tier <= line.Tiers.Length`).
3. [x] Tests: Classic roster offers no tier whose only gain is a banned class; Standard unchanged.
- Verify: `Economy`, `EnemyAi`, `GameFlow`.

### Phase 6 — After the first playtest, only if needed
- [ ] AI field share: `EnemyFieldCapacityRule` keeps 25 % of the field for ships of 20+ population (`FIELD_SHARE` 0.75, `FLAGSHIP_CAPACITY` 20). No such ship exists in Classic → the AI fields 45 of 60 outside home defense. Candidate: reserve only when the roster offers a ship of that size. Needs telemetry row, rule test, `battle_gates.py` before/after ([[Rules/ENEMY_AI_CHANGE_RULES]] rule 9).
- [ ] `FleetTemplatesData`: a Rich wave ≈ 119 population vs a field of 45–60. Data-only tuning.
- [ ] `MINIMUM_ASSAULT_CAPITALS` = 3 (`EnemyFactionModel.cs:16`) = 24–30 population, over half the field → watch for late or rare assaults.
- [ ] Preload: skip banned ships' views, previews and wrecks (`BattleAssetPreload.cs:76/118/135`, `ShotPoolPrewarmer.cs:193`). Never skip `ShipData` (`:46`): the roster reads the class from it.
- [ ] `match_started` analytics (`UgsAnalyticsService.cs:33-47`): add the ruleset.
- [ ] Main-menu "Skirmish Classic" entry that opens the setup screen with Classic selected.

## Progress (2026-12-22)
- Phases 1–5 implemented and committed on `main`. Phase 6 not started (waits for a playtest).
- Commits: `a4dbef4e3` cap → `BattleRules`; `5b56c7d67` ruleset plumbing, protocol 8; `347103f3c` validator passes player features; `b7e34a4d8` ship ban; `4ecf97f8f` Rules dropdown + prefab; `22c1c63e6` research trim.
- Verification: `unity recompile` 0 errors after each wave (`347103f3c` compiled with the next wave). Setup screen rendered to `Logs/MapArchetypes/skirmish-ui.png`: Rules row aligned, nothing clipped. **No Unity tests run.**
- Asset: `Assets/Settings/Data/Battles/BattleRulesCatalog.asset`, Addressables group `Model`, address `BattleRulesCatalog`. Standard 120 / none; Classic 60 / BattleCruiser, Dreadnought.
- Deviations from the steps above:
  - `BattleAssetPreloaderTests` has no expected key list → unchanged in Phase 1.
  - Research trim rule (Phase 5): drop the last tier while it differs from the previous tier for at least one class and every class that differs is banned. Tiers with effects equal to the previous tier stay: Orbital Weapons II/III have no effects and work by tier count (`SuperWeaponFireService.cs:133`). Removed under Classic, all four factions: Improved Weapons III, Enhanced Shields III, Enhanced Engines III.
  - Setup screen: map preview frame 288 → 234 high to make room for the Rules row. `ISkirmishPresenter.SelectRuleset` takes the enum.
  - AI fleet-plan test drives `EnemyFleetPlanModel` with the `TestFleetUnits` fake; `EnemyFleetPlanPicker` and fallback pickers are not covered.
  - Serena was down (port 9122 refused) → edits by targeted text edits and text search; the compile is the reference check.
- Test run 2026-12-22 (EditMode, quick, explicit off, at `22c1c63e6`), all passed: `Economy` 168/168, `GameFlow` 282/282, `Networking` 141/141, `Audio` 140/140, `Abilities` 335/335, `EnemyAi` 1333/1333, `Ui` 480/480, `Core` 199/199 (includes `DependencyDirectionTests`), `Composition` 52/52. Not run: `Map`, explicit and `EditorPlayMode` tests.
- Remaining before `Review/`:
  - Owner decisions (Open Questions) and Phase 6 after a playtest.
  - User in-game gates: Classic battle shows 90 capacity, no Fortification III and no battlecruiser/dreadnought cards; AI builds and attacks; Rules tooltip and open dropdown; online lobby host switch reaches the client; Standard battle unchanged.
- Found, not fixed: `Tools/BattleBuilder/PreviewMapArchetypeUi.cs` calls `new SkirmishModel()`, which no longer exists (stale tool); starting-money slider label says `$10,000` while `$12 000` is selectable.

## First Playtest and Tuning (2026-12-24)
- Telemetry: `Loading_20261223_204629` (28 min) and `Loading_20261224_112133` (18 min; same map seed, looks like the same match resumed). Medium, 2v2, human + 3 AI, cap 60.
  - No AI main station's hull fell below 99 %.
  - The two Empire AIs lost 62 ships in the 18 min, yet their logged live population was 52–60 of 60 after the first minutes (43 at the start); purchase capacity ~240/240; bank ends at 389k and 496k.
- Cause: fleets were halved, stations were not. Level 5 + Fortification III = 2,592k hull + 1,613k shields, regen 2,280/s.
- Calculated time to kill that station (best Rebellion fleet, every gun firing, no defenders):

| Setup | Minutes |
|---|---|
| Classic 60 | 8.8 |
| Classic 90 | 5.7 |
| Classic 90, Fortification II | ~3.6 |
| Standard 120 | 3.5 |

- Decision (user): cap 60 → 90; Fortification III removed in Classic; AI reserve unchanged.
- Implementation: `BattleRules.researchTierLimits` (`ResearchTierLimit`: line + last tier); Classic = `FortifiedStructures` 2. `ResearchLineData.TrimFor(type, rules)` applies the limit, then the banned-class trim. Applies to human and AI.
- Existing Classic saves with Fortification III load at Fortification II (`BattleSaveValidator`: more tiers than the line has is valid). A save made while Fortification III is in production is rejected.
- Verification: `unity recompile` 0 errors; Editor check of all 5 factions: Classic Fortification 2/3, Standard 3/3. New tests in `FactionRosterTests` and `ResearchLineTrimTests` **not run**.
- Next playtest: do stations fall? If enemies still refill too fast → AI reserve in Classic is the next candidate.

## Edge Cases
- Old save or lobby JSON without `ruleset` → Standard.
- Restart, reconnect, AI takeover of a leaver → same battle scope and definition → same rules.
- Classic and Standard share save slots → a Classic autosave replaces a Standard one (same as any other setting).
- Host changes the ruleset after members readied → ready ticks stay (`PublishSetup`, same as Super Weapons today).
- Classic cap lowered later below a save's fielded population → over cap; nothing deploys until losses.
- Cheat panel lists every faction's ships (`CheatPresenter.cs:130-158`) → a cheated banned ship fails save validation and throws on an online client's reserve state. Existing limit for foreign-faction ships; not in scope.
- Tutorial reuses the setup screen → dropdown locked.
- Loading a Classic save builds rosters in the menu → loads every `ShipData` of the factions; possible short hitch (not measured).

## Open Questions (owner)
| Question | Default in this plan |
|---|---|
| Cap number | Decided 2026-12-24: 90, in `BattleRulesCatalog` (was 60) |
| AI paid reserve (`RESERVE_FLEETS` 3) in Classic | Decided 2026-12-24: unchanged |
| Home One (Rebellion's only hero ship, class BattleCruiser) | Banned with its class |
| Separatist level 5 unlocks no unit | Accepted: station + research only |
| AI fields 75 % or 100 % of the cap in Classic | Decide after the first playtest (Phase 6) |
| Dropdown on the setup screen vs separate main-menu entry | Dropdown; menu entry in Phase 6 |
| Classic turns Super Weapons off | No; the toggle stays independent |

## Second Opinion (Opus 5.6, 2026-12-22)
- Agreed: ruleset id on `BattleDefinition`, values in data, filter in `FactionRoster`.
- Taken: required `SkirmishPreset.Create` parameter; test the lobby through `Seat`; telemetry field in Phase 2; `IAssetService` + `ShipsData` seam; validator features as its own commit; split plumbing from the ban; cheat list change dropped; AI field share moved behind a playtest.
- Not taken: one asset per ruleset instead of a catalog (2 types vs 3). Why: shared data loads by class name (`RegisterShared<T>`, `ClassNameDataAssetAddressablesTests`); `SuperWeaponCatalog` is the same shape.

## Files
- New: `Battle/Flow/BattleRuleset.cs`, `BattleRules.cs`, `BattleRulesCatalog.cs`; `BattleRulesCatalog.asset`.
- Changed: `BattleDefinition`, `BattleDefinitionBuilder`, `SkirmishPreset`, `SkirmishSetupSave`, `SkirmishModel`, `ISkirmishModelObserver`, `ISkirmishPresenter`, `SkirmishUi` (+ prefab), `SkirmishScreenText`, `SkirmishRouteUiController`, `OnlineSkirmishLobbyUiController`, `TutorialSetupModel`, `TutorialRouteUiController`, `SkirmishLobbySnapshot`, `OnlineMatchService`, `FactionRoster`, `ReinforcementModel`, `ReinforcementData` (+ asset), `BattleSaveValidator`, `BattleDataRegistrations`, `BattleAssetPreload`, `BattleMapTelemetry`, `ScenarioBattleLauncher`, six `EnemyAi/Economy` classes.
