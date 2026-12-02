---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 19 Battle UI — MVP Conformance

Parent: [[TODOs/Refactoring/Clean_Architecture_Review/19_Battle_UI]]. Rule set: `AGENTS.md` **UI: Model-View-Presenter** + [[Rules/UI_CODE_BUILD_GUIDE]]. Source read 2026-12-02; no tests run.

## Screens in scope

| Screen | View (lines) | Controller (lines) | Presenter iface | Model / observer | Deviations |
|---|---|---|---|---|---|
| Core HUD bar | `CoreGameUi` 194 | `CoreGameUiController` 422 | `ICoreGamePresenter` (5) | none; reads `INotifier<BattleState>`, `INotifier<GameSpeed>`, selection | controller implements 10 interfaces (routes, 3 sub-view providers, HUD status); `new EndGameUiController(...)` inside `Initialize`; dead params `SetHudStatus(faction, level, selectionCount)`, `SetMode(label)`, `ActivateRoute(position)`; view formats `"{current} / {max}"`; prefab hosts 3 panels of other features (`UnitActionsView`, `SuperWeaponsView`, `FactionProductionMenus`) driven by other controllers |
| Ship card | `ShipUi` 186 | `ShipUiController` 459 | `IShipUiPresenter` (6) | `ShipUiModel` → `IShipUiModelObserver` | view also reads `IHealthModelObserver` and concrete `CombatModifiers` (battle state, not the screen observer); `ShipAbilityButtonUi` aggregates slots and formats `"TARGET"`/`"{n}s"`; controller holds auto-power eligibility rule and tooltip copy |
| Ship group strip | `ShipGroupUi` 188 | same | `IShipUiPresenter` | same | per-group actions passed as `Action` callbacks (acceptable); widget `ShipSelectionGroupUi` 216 lines |
| End of battle | `EndGameUi` 121 | `EndGameUiController` 76 | `IEndGamePresenter` (1) | none | `CreateUi` in the constructor, not `Initialize`; created with `new` by CoreGame (not DI); outcome/reason/mode text switches in the view; uses `PlanetSelectionPopupUi.GetPlanetName` (Hud → Menu popup view) |
| Minimap | `MiniMapUi` 323 | `MiniMapUiController` 263 | `IMiniMapPresenter` (2) | `MiniMapData` (ScriptableObject clone) → `IMiniMapModelObserver` | model is a `Data` asset with runtime state; observer derives dead `IModelObserver`; controller exposes `View`, view exposes `StructureIconParent` to `StructureStatusIconPresenter`; marker tooltip text switch in controller (fine); 4 namespace roots |
| Tooltip | `TooltipUi` 87 | `TooltipUiController` 59 | none (passive) | `TooltipModel` → `ITooltipModelObserver` | controller, not view, subscribes to the model (guide default is the view; acceptable: lazy view creation); unused `IUiCancelRouter` |
| Notifications | `BattleNotificationUi` 105 | `BattleNotificationUiController` 50 | `IBattleNotificationPresenter` (1) | `BattleNotificationFeed` → `IBattleNotificationFeedObserver` | conforms; feed lives in `Services/`; clock read directly (`Time.unscaledDeltaTime`) |
| Performance overlay | `PerformanceOverlayUi` 62 | `PerformanceOverlayUiController` 65 | none (passive) | `PerformanceOverlayModel` (concrete, no observer, not `: Model`) | unused `IUiCancelRouter`; otherwise conforms |
| Confirm popup | `AcceptPopupUi` 69 | `AcceptPopupUiController` 55 (`IPopupController`) | `IAcceptPopupPresenter` (3) | none | conforms to [[Architecture/POPUP_SYSTEM]] (popup controllers do not extend `UiController` by design) |
| Popup blocker | `PopupBlockerUi` 8 | `PopupService` | none | none | conforms |
| Steam invite popup | `SteamInvitePopupUi` 17 | `SteamInvitePopupUiController` 58 | `ISteamInvitePresenter` on `SteamInvitePresenter` (menu) | none | menu-only screen filed under battle-neutral `Entities/Popups` |
| Planet picker popup | `PlanetSelectionPopupUi` 128 | `PlanetSelectionPopupUiController` 58 | none: view events `PlanetSelected`, `CloseRequested` | `ISkirmishModelObserver` | allowed shared-view-event pattern; view holds static display-name table used by 3 other screens |

## Cross-cutting deviations

| Rule | Evidence | Count |
|---|---|---|
| Controller injects `IUiCancelRouter` but never calls `Focus()` | `EconomyUiController`, `EndGameUiController`, `FactionUiController`, `ShipBuildUiController`, `FadeUiController`, `SimulationHudUiController`, `SurvivalHudUiController`, `MainMenuUiController`, `MiniMapUiController`, `PerformanceOverlayUiController`, `ReinforcementUiController`, `TooltipUiController`, `UnitOrderFeedbackUiController` | 13 of 33 |
| Controller has no router (null `_cancelRouter`) | 6 × `base(uiService)`, `CaptureSiteBuildUiController` `base(uiService, null)`, `LoadingUiController` parameterless | 8; none calls `Focus()` today |
| `UiController` subclass not named `XUiController` | `CinematicCameraPresenter`, `SuperWeaponPresenter`, `UnitActionsPresenter`, `MarkerInputController`, `TutorialSetupHintsController` | 5 (plans 11, 12, 20 own the renames) |
| Non-UiController `*Presenter` classes | in scope: `BaseMiniMapPresenter`, `CaptureSiteMiniMapPresenter`, `ReinforcementZoneMiniMapPresenter`, `MiniMapUnitMarkerPresenter`, `MiniMapAlertPresenter`, `WorldTooltipPresenter`, `TooltipLifecyclePresenter`; elsewhere 14 more (overlays, cheats, hazards, marquee, structure icons, tactical marks, impact, Steam) | 21 production |
| `UnityEvent` in models | none found in scope | 0 |
| View calls a service | none in scope (`BattleNotificationUi` resolves icons from `TooltipIconData` data asset — fine) | 0 |
