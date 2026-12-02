---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 20 Menu and Tutorial — Inventory

Parent: [[TODOs/Refactoring/Clean_Architecture_Review/20_Menu_Tutorial]]. Source read 2026-12-02 (all 194 files). Lines = `wc -l`. Consumers: whole-word grep over `Assets/Scripts` without `Tests` (no Serena). Verdict: K keep, R rename, M move, S split, D delete. Target paths use the approved tree; `Tutorial/` is a proposal (open question 1).

## Entities/MainMenu — root, Main, Play, SinglePlayer

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `MainMenuOrchestrator` | class, `IInitializable` | 40 | menu scene entry: opens Main; reopens Play → SinglePlayer → LoadGame on `GameData.PendingLoadError` | `MainMenuScope`, 1 test | K name (entry point); M `Ui/Menu`; drop `= null` defaults (F14) |
| `MainMenuUi` | `BaseUi` | 69 | 3 buttons, version text | controller, `UiPlacement`, `ProjectScope` preload | M `Ui/Menu/Main` |
| `MainMenuUiController` | `UiController`, `IMainMenuPresenter` | 114 | open Play/Settings, quit, consent popup, tooltips | orchestrator, scope | M |
| `IMainMenuPresenter` | iface | 11 | view intents | view | K (UI rule) |
| `IPlayRoute`, `ISinglePlayerRoute` | iface `: IUiRoute`, empty | 8 / 8 | route handle | 3–4 prod, 1 test each | K or D (open question 4) |
| `PlayUi`, `PlayRouteUiController`, `IPlayPresenter` | view / controller / iface | 43 / 66 / 11 | Play menu | scope | M `Ui/Menu/Play` |
| `SinglePlayerUi`, `SinglePlayerRouteUiController`, `ISinglePlayerPresenter` | view / controller / iface | 41 / 61 / 10 | Skirmish / Survival / Load | scope | M `Ui/Menu/SinglePlayer` |

## Skirmish

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `SkirmishModel` | `Model`, `ISkirmishModelObserver` | 266 | 8 rows, map/victory/money/super weapons, `CanStart`, online seating state, `CreateBattle` | Skirmish + online lobby controllers, **`OnlineMatchService`** (Platform), `SkirmishModelTests` | K; pure C# confirmed |
| `ISkirmishModelObserver` | iface | 39 | read side | 2 impls (`SkirmishModel`, `TutorialSetupModel`), `SkirmishUi`, `PlanetSelectionPopup*` | K (2 impls) |
| `ISkirmishPresenter` | iface | 26 | 11 intents | 3 impls (offline, online, tutorial), planet popup | K; tutorial throws on 7 of 11 (F5) |
| `ISkirmishRoute` | iface | 8 | route | 3 prod, 1 test | K/D (Q4) |
| `ISkirmishAvatarSource` | iface | 10 | Steam avatar lookup for rows | 1 impl (online lobby) | K; D if presenter passes avatars in row state |
| `SkirmishRouteUiController` | controller | 196 | offline setup; restores saved AI rows | scope | M `Ui/Menu/Skirmish` |
| `SkirmishUi` | `BaseUi` | 412 | shared setup screen for offline, online, tutorial | 3 controllers, popup | S: text/row-state rules → `SkirmishScreenText` (F3) |
| `SkirmishSlotRowView` | MonoBehaviour widget | 184 | one row; TMP dropdown race guards | `SkirmishUi` | K; widget suffix per plan 19 rule |
| `SkirmishColorPaletteView`, `SkirmishColorSwatch` | widgets | 135 / 30 | colour palette popover | `SkirmishUi` | K |
| `SkirmishSlotSetup` | class | 41 | mutable row | model, seating, OnlineMatchService | K |
| `SkirmishSlotOccupant` | enum, explicit 0–6 | 15 | row occupant; saved as int in settings lobby choices | 8 files | K; never renumber |
| `SkirmishSlotRowState` | struct (`Texture`) | 33 | row render state | view, row | K |
| `SkirmishSlotColors` | static | 29 | unique-colour swap rule | 2 models | K |
| `SkirmishLobbySeating` | static | 105 | online seat rules + snapshot copy | `SkirmishModel` | M `Ui/Menu/Online`; becomes the `ILobbySeating` impl (plan 17) |
| `SkirmishLobbySeat` | struct | 20 | member as seen by setup | model, **OnlineMatchService** | K; replaced by Lobby-owned `LobbySeat` (plan 17) |
| `SkirmishLobbySnapshot`, `SkirmishLobbySlotSnapshot` | `[Serializable]` DTO | 16 / 18 | setup JSON on the wire | online controller, OnlineMatchService | K; add `ToJson`/`FromJson` (F7); fields stay |
| `SkirmishPlanetPicker` | class | 32 | opens planet popup | 2 controllers | K |

## Survival, Simulation, Tutorial setup

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `SurvivalModel` (menu) | plain class | 52 | setup choices, `CreateBattle`, lobby snapshot | 2 controllers, view | **R `SurvivalSetupModel`** (collides with `Entities.Game.SurvivalModel`, needs alias in `MainMenuScope:22`) |
| `ISurvivalPresenter` | iface | 16 | 8 intents | 2 impls | K |
| `ISurvivalRoute` | iface, **not** `: IUiRoute` | 8 | route | 3 | K/D (Q4); align base |
| `SurvivalRouteUiController`, `SurvivalUi` | controller / view | 93 / 148 | offline Survival setup | scope | M `Ui/Menu/Survival` |
| `SurvivalLobbyMemberState`, `SurvivalLobbyMemberView`, `SurvivalLobbySnapshot` | struct / widget / DTO | 21 / 32 / 16 | online co-op lobby chips, wire setup | online controller | K |
| `ISimulationRoute` | iface (`Open` only, not `IUiRoute`) | 4 | setup screen route | `SimulationHudUiController` (battle HUD) | K (cross-feature) |
| `ISimulationSetupPresenter` | iface | 18 | 12 intents | 1 | K |
| `SimulationSetupUi`, `SimulationFleetRowUi` | view / widget | 125 / 19 | AI-vs-AI setup | controller | M `Ui/Menu/Simulation` |
| `SimulationSetupUiController` | controller, `ISimulationRoute` | 124 | edits `SimulationDraft`; loads `ShipData`/`SquadronData` for class filter | `MainMenuScope`, `SimulationMode` | M; R `SimulationSetupRouteUiController` (guide) optional |
| `SimulationMenuLauncher` | `ISimulationLauncher` | 13 | draft → `SimulationPreset` → `IGameCommand` | `MainMenuScope` | M `Ui/Menu/Simulation` |
| `SimulationBattleLauncher` | `ISimulationLauncher`, `ISimulationSetupPause` | 34 | restart simulation in battle; pause via toggles | `SimulationMode` only | **M `Battle/Flow/Simulation`** (plan 04 F20 agrees) |
| `ITutorialRoute` | iface | 8 | route | 4 | K/D (Q4) |
| `TutorialRouteUiController` | controller, `ISkirmishPresenter` | 145 | tutorial setup on `SkirmishUi` | scope | M `Ui/Menu/Tutorial` |
| `TutorialSetupModel` | `Model`, `ISkirmishModelObserver` | 95 | faction + colour; fixed rest from `TutorialPreset` | route | K; pure C# |
| `TutorialSetupHint` | struct | 19 | one setup coach card | hints controller | K |
| `TutorialSetupHintsController` | `UiController`, `IHintPresenter`, `ILateTickable` | 121 | 3 setup coach cards on `HintUi` | route, scope | K; name per plan 19 rule |

## Online, ServerBrowser

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `OnlineRouteUiController` | controller | 186 | Multiplayer screen + routing into lobby screens; opens itself at launch | scope | M `Ui/Menu/Online` |
| `OnlineUi`, `IOnlinePresenter` | view / iface | 113 / 14 | host Steam/LAN, browser, invite, recovery | controller | M |
| `IOnlineRoute` | iface | 8 | route | 3 | K/D (Q4) |
| `IOnlineLobbyScreen` | iface | 12 | `Show`/`Hide` | 2 impls | K |
| `IOnlineSkirmishLobbyScreen`, `IOnlineSurvivalLobbyScreen` | empty iface | 6 / 6 | DI key only | 1 impl each | **D** (inject the concrete controllers; C6) |
| `OnlineSkirmishLobbyUiController` | controller | 338 | online Skirmish lobby on `SkirmishUi`; JSON publish/apply | scope | M; S: JSON → snapshot (F7) |
| `OnlineSurvivalLobbyUiController` | controller | 246 | online Survival lobby on `SurvivalUi` | scope | M; same |
| `OnlineErrorText` | static | 29 | `OnlineError` → text | 3 controllers | K (UI text) |
| `LobbyModeSwitchView` | widget | 50 | host Skirmish/Survival switch | 2 views | K |
| `ISteamPopupService`, `SteamPopupService` | iface / wrapper | 12 / 46 | Steam popup wrapper ([[Architecture/POPUP_SYSTEM]]) | 4 controllers | K |
| `ISteamInvitePresenter`, `SteamInvitePresenter`, `SteamInviteView` | iface / class / widget | 9 / 77 / 90 | invite picker content | `Entities/Popups/SteamInvitePopupUi*` (plan 19) | M with popup to `Ui/Menu/Online/Invite`; legacy names (F16) |
| `IServerBrowserRoute`, `IServerBrowserPresenter` | iface | 8 / 10 | route / intents | 3 / 1 | K/D (Q4) / K |
| `ServerBrowserRouteUiController`, `ServerBrowserUi`, `ServerBrowserRowView`, `ServerBrowserRowState` | controller / view / widget / struct | 140 / 73 / 41 / 16 | Steam lobby list + join by IP | scope | M `Ui/Menu/ServerBrowser` |

## Settings

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `SettingsRouteUiController` | controller, `ITickable` | 452 | intents, apply/discard/defaults, display Keep/Revert, prompts, tooltips | `MainMenuScope`, **`SkirmishScope`** (pause menu) | S (F9) |
| `ISettingsPresenter` | iface | 65 | 31 intents, 1:1 with controls | 1 | K |
| `ISettingsRoute` | iface | 8 | route | 4 incl. `PauseMenuRouteUiController` | K (cross-feature) |
| `SettingsModel`, `ISettingsModelObserver` | `Model` / iface | 151 / 45 | render state of draft + busy/status/prompt | editors, view | K (real state; pure C#) |
| `SettingsDraftEditor` | class | 261 | row edits → `ISettingsService.Draft`; draft → model labels | controller | S: rules → Platform/Settings (plan 18) |
| `SettingsDisplayEditor` | class (`Vector2Int`, `RefreshRate`, `DisplayInfo`) | 148 | display choices; size/Hz normalisation rules | draft editor | S: rules → Platform/Settings |
| `KeyBindingEditor` | class | 139 | rebind flow, conflict prompts | controller | K |
| `DisplayConfirmationCountdown` | class | 50 | 15 s Keep/Revert timer | controller, test | K |
| `SettingsPrompt`, `SettingsPromptKind`, `SettingsPromptAction`, `SettingsChoice`, `KeyBindingRowState` | value types / enums | 23 / 11 / 14 / 21 / 14 | render state | settings | K |
| `SettingsUi` | `BaseUi` | 292 | rows; macOS-only row rule (`:195`) | controller | K; platform rule → presenter/model |
| `SettingsDropdownRow`, `SettingsSliderRow`, `SettingsToggleRow`, `SettingsCategoryTab`, `KeyBindingRow`, `SettingsPromptView` | widgets | 64 / 45 / 40 / 36 / 61 / 51 | row controls | `SettingsUi` | K |

## Entities/TutorialUi

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `HintUi` | `BaseUi` | 193 | coach card, spotlight, world marker, demo, preview | 2 controllers, `UiPlacement` | M `Tutorial/Card` |
| `HintUiController` | `UiController`, `IHintPresenter`, `ILateTickable` | 147 | `IHintService` → card; minimap target; turn off hints | `HintRegistrations` | M `Tutorial/Card` |
| `IHintPresenter` | iface | 9 | Dismiss / TurnOff | 2 impls | K |
| `HintSpotlightView`, `HintWorldMarkerView`, `HintDragSelectDemoView`, `HintElementPreviewView`, `HintInputGlyph` | widgets | 55 / 61 / 56 / 49 / 46 | card parts | `HintUi` | M with card; `HintElementPreviewView` uses `GetComponentsInChildren` on a copied object (documented exception) |
| `HintInputFormatter`, `HintInputPrompt` | static / struct | 70 / 16 | input glyph labels from `InputActionAsset` | card | M with card |
| `TutorialAnchor` | MonoBehaviour, **static `ACTIVE` list** | 82 | marks HUD element; runtime `Mark`/`Unmark` | 13 prefabs, `FactionUi`, `ReinforcementUi`, `ShipAbilityBarUi`, tracker | **M `Ui/Base/Anchors`** (anchor contract owned by UI); keep class name + GUID |
| `TutorialAnchorTracker` | class | 62 | find/measure/highlight anchors | 2 controllers | M with anchors |
| `HintCheatPresenter` | class | 29 | cheat tab: restart hints | `HintRegistrations` | **M `Platform/Diagnostics/Cheats`**, R `HintCheatsController` (plan 11) |

## Services/Tutorial — engine

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `HintService` | class, `IHintService`, `ITickable` | 429 | lesson queues, step run, fix steps, pacing, persistence call | card, cheats | K (one actor); M `Tutorial/Hints` |
| `IHintService` | iface | 31 | card read side + Dismiss/Restart | 2 (card, cheats) | K (cheats cross feature) |
| `HintConditionFactory` | class, 23 ctor deps + `IObjectResolver` | 267 | `HintConditionId` → condition | service | K; drop resolver (F11) |
| `HintStates` | class + `IObjectResolver` | 173 | prerequisite / skip states | service, factory | K; drop resolver |
| `HintTargets` | class + `IObjectResolver` | 285 | world target positions | service, 4 conditions | K; drop resolver |
| `HintTrack`, `HintLesson`, `HintDefinition` | ScriptableObjects | 31 / 26 / 75 | authored content (ids persisted) | engine, Editor `TacticalMarkerAssetBuilder`, `HintProgressMenu` | K; field names frozen |
| `HintRequirement` | struct | 17 | state + fix step | definition | K |
| `HintConditionId` (89 explicit), `HintStateId` (19), `HintTargetId` (13), `HintDemo` (2), `TutorialAnchorId` (38) | enums, explicit values | 109 / 39 / 30 / 10 / 53 | authored ids serialized as int | engine; `TutorialAnchorId` also 3 HUD views + 13 prefabs | K; never renumber; `TutorialAnchorId` M `Ui/Base/Anchors` |
| `HintProgress` | `[Serializable]` | 34 | done ids + JSON | repos, service, director | K |
| `IHintProgressRepository` | iface | 15 | progress gateway | 2 impls; `SettingsRouteUiController`, `ProjectScope` | K |
| `JsonHintProgressRepository` | class (File IO) | 65 | file store | `ProjectScope` | M `Platform/Saves` (plan 18 decides) |
| `IHintVisibility`, `SettingsHintVisibility` | iface / class | 8 / 17 | show-hints gate | 2 impls | K |
| `LocalUnitDamageTracker` | class | 77 | local damage → combat quiet | service | K |
| `ScoutUnits`, `ResearchGroup` | class / static | 28 / 11 | scout and research classification | conditions, states | K |
| Condition contracts: `IHintCondition`, `IPolledHintCondition`, `IHintTextSource`, `IHintWorldTarget` | iface | 10 / 8 / 11 / 10 | latch / poll / text / target | 51 condition classes | K |
| 51 condition classes (`AbilityUsed` … `UnitQueued` `HintCondition`, incl. `Immediate`, `Never`) + `CaptureSiteStage`, `LocalUnitKind` | classes / enums | 11–84 each, ~2.0 k total | one battle fact each | factory only | K; M `Tutorial/Hints/Conditions`; all subscriptions balanced (checked) |

## Services/Tutorial/Guided

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `TutorialMode` | `IBattleMode` | 24 | tutorial battle registrations | `BattleModes` | **M `Composition/Battle/Modes`** (plan 02) |
| `GuidedTutorialRegistrations` | static | 24 | player-scope registrations | `HumanPlayerScope` | M `Composition/Registrations` |
| `TutorialDirector` | class, `ITickable` | 173 | spawns scripted groups, attack orders, money floor, build speed | registrations | K behaviour; `Director` is a rejected word → synthesis names it with the other mode runners |
| `TutorialScript`, `TutorialEnemyGroup`, `TutorialFactionUnits` | SO / `[Serializable]` | 28 / 33 / 19 | guided content | director, registrations | K |
| `TutorialHintProgress` | `IHintProgressRepository` | 26 | in-memory progress + `Changed` | director | K |
| `AlwaysOnHintVisibility` | `IHintVisibility` | 8 | tutorial ignores setting | registrations | K |

## Outside scope, read for contracts

- `BaseSystem/Ui/Navigation/IUiRoute` (2 members, 0 direct consumers), `Services/UiRouting/ISkirmishUiRoute` (battle HUD panel routing, 7 HUD controllers + `CoreGameUiController`; not a menu type).
- `Entities/Game`: `SimulationDraft`, `SimulationModel` (battle), `SurvivalModel` (battle), `ISimulationLauncher`, `ISimulationSetupPause`, `TutorialPreset`, `SkirmishPreset`, `SurvivalPreset`, `MatchRules` (`Entities/Players`).
