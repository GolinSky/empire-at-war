---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 19 Battle UI and UI base — module review

Parent: [[TODOs/Refactoring/Clean_Architecture_Review]]. Analysis only; no source edits, no tests run. Read: [[Rules/UI_CODE_BUILD_GUIDE]], [[Architecture/UI_REFACTORING_PLAYBOOK]], [[Architecture/POPUP_SYSTEM]]. Visual work stays in [[TODOs/Refactoring/RTS_UI_Refresh_Plan]].

- Companions: [[TODOs/Refactoring/Clean_Architecture_Review/19_Battle_UI - Inventory]] (every type), [[TODOs/Refactoring/Clean_Architecture_Review/19_Battle_UI - MVP Conformance]] (screen table).
- Method: full source read of the 172 files (2026-12-02); whole-word grep for references (Serena not used); `git log -15` per group. Facts below are confirmed by source unless marked *Likely* or *Not verified*.

## Scope

- `BaseSystem/Ui` (incl. `Navigation`), `Components/Ui`, `Components/TeamColor`.
- `Entities/CoreGameUi`, `ShipUi`, `EndGameUi`, `MiniMap`, `Tooltip`, `BattleNotifications`, `Popups`, `PerformanceOverlay`; `Services/Tooltip`, `BattleNotifications`, `Popups`, `UiRouting`.
- Measured: 172 files / 10,215 lines. Largest: `ShipUiController` 459, `CoreGameUiController` 422, `MiniMapUi` 323, `MiniMapUiController` 263, `ShipSelectionGroupUi` 216, `ThreatNotifier` 204.

## First-pass leads

| Lead | Verdict | Evidence |
|---|---|---|
| `UiPlacement` imports 30+ UI namespaces, maps `Type → Transform` | **Confirmed** | 31 `using`s, 37 map entries, 13 parents (`UiPlacement.cs:3–33,72–111`). 4 of the last 15 `BaseSystem/Ui` commits are feature additions (`12c789661` focus fire, `22d8c6b68` perf overlay, `71e73fb92` control groups, `6cfd960c1` tactical markers) |
| `UiCancelRouter` depends on `Services/Input`; `UiContentLayout` `Corner` owner | **Confirmed** / **Refuted** | `ICancelInput` (`UiCancelRouter.cs:3,13`); `Corner` = `GridLayoutGroup.Corner` (`UiContentLayout.cs:74`) |
| `IUiService` mixes creation with HUD layout | **Confirmed** | 3 layout members, 1 caller each: `CoreGameUiController:299,308`, `CinematicCameraPresenter:135,339`; 8 test fakes stub them |
| MiniMap 4 namespace roots; per-entity marker presenter in `EntityInstaller` | **Confirmed** | `Entities.MiniMap`, `Models.MiniMap`, `Presenters.MiniMap`, `Views.MiniMap`; `EntityInstaller.cs:25–26` |
| Tooltip split; content builders know every feature | **Changed** | `Services/Tooltip` = generic, pure core (Unity only in `IWorldTooltipSource.Ray`). `Entities/Tooltip` mixes generic view (`TooltipUi`, rows, settings) with battle unit content. Feature knowledge sits in 5 entity tooltip facades (Battle) + `ShipAbilityTooltipContent` (8 settings types) |
| Presenters outside UI | **Confirmed**, wider | 21 production `*Presenter` classes not deriving `UiController`; 7 in scope |
| `Services/Popups` is the only service naming `BaseUi`/`IUiService` | **Changed** | Popups is UI infrastructure, not a battle service. Real battle services importing `Ui.Base`: `CaptureSitesSystem`, `ReinforcementService`, `UnitHoverService` |
| Big files | **Confirmed** | 459 / 422 / 323 |
| `Components/TeamColor` is unit rendering | **Confirmed** | consumers: `EntityBindings`, Ship, structures, `UnitWreck`, `Services/Player`; 0 UI consumers |
| Views hold no rules/formatting (C5) | **Partly refuted** | text switches in `EndGameUi`, aggregation + `"TARGET"` in `ShipAbilityButtonUi`, static planet names in `PlanetSelectionPopupUi` (F9, F15) |

## UI base

### How a screen lives

```text
Composition registers XUiController (scope) → Initialize / Activate(route)
  → CreateUi<XUi>()  → UiService: IAssetService.LoadComponent<XUi>(typeof(XUi).Name)
                       → Instantiate under UiPlacement.GetParent<XUi>()
  → view.AssignPresenter(this) → SetModel/SetData → view.Initialize() → Show()
Show/Hide   → BaseUi.SetVisibility: CanvasGroup alpha + interactable + blocksRaycasts
Focus       → UiController.Focus() → IUiCancelRouter.Focus(this) (stack, last wins)
Escape      → ICancelInput.CancelPressed → UiCancelRouter: popup layer → focused stack (top first)
              → HandleCancel() → else CancelUnhandled (pause menu)
HUD hidden  → IUiService.SetHudVisible (only CinematicCameraPresenter) → canvases off; IHudVisibilityObserver
Dispose     → LateDispose / OnDestroy → view.Dispose(); controllers Unfocus()
```

- Placement slots used directly by features (outside `GetParent<T>`): `ContextualSlot` (`CoreGameUiController:116–117`, `ShipDestroyFlow:55`), `FactionLayout` (`FactionUiController:237`), `GetParent<MiniMapUi>()` as a slot (`CaptureSiteBuildUiController:51`).
- Content layout is spread over 3 classes: `UiService.SetContentLayout/Visible`, `UiContentLayout.SetLayout/SetPanelLayout`, `CoreGameUi.SetContentLayout/Visible`; `CoreGameUiController:294–308` computes the same booleans twice.

### `UiController` constructors (fail-fast check)

| Constructor | Users | Calls `Focus()` |
|---|---|---|
| `()` | `LoadingUiController` (uses no base member) | no |
| `(IUiService)` | `BattleNotificationUiController`, `ControlGroupUiController`, `FocusFireCounterUiController`, `HeroUiController`, `TutorialSetupHintsController`, `HintUiController` (6) | no |
| `(IUiService, null)` | `CaptureSiteBuildUiController:36` | no |
| `(IUiService, IUiCancelRouter)` | 33 | 20 do; 13 never do (list in MVP note) |

- Total 41 subclasses. Today `_cancelRouter` is never null at `Focus()`: no null-router subclass calls it. The hazard is silent: one future `Focus()` in those 8 classes → `NullReferenceException` far from the cause (AGENTS "Avoid Silent Null References").
- `UiController.IsFocused` is public; 0 external readers.

## MVP conformance

- Table: [[TODOs/Refactoring/Clean_Architecture_Review/19_Battle_UI - MVP Conformance]].
- Summary: structure conforms on 12 of 12 screens (view + controller; models only where state is owned). Deviations: formatting in 3 views, 1 controller created with `new`, 1 view created in a constructor, 13 unused router injections, 1 ScriptableObject used as runtime model, 2 views reaching into other features' views.
- User decision C5 respected: no model is proposed for stateless screens.

## Naming rule

### Pair: controller class + view-facing interface

| Option | Class / interface | Renames | Note |
|---|---|---|---|
| **A (recommended)** | `XUiController` / `IXPresenter` | 0 pair renames | already prescribed by `AGENTS.md` and [[Rules/UI_CODE_BUILD_GUIDE]]; word = role: the view calls a *presenter* contract, the class owns lifecycle |
| B | `XPresenter : UiController` / `IXPresenter` | 36 classes + docs + tests | "Presenter" class name collides with 21 non-UI `*Presenter` cleanups |
| C | `XUiController` / `IXUiController` | 28 interfaces | the view would hold a "controller" |
| D | `XUiController` / `IXUiActions` | 28 interfaces | new word |

- Fix only the misnamed: 5 `UiController` subclasses (`CinematicCameraPresenter`, `SuperWeaponPresenter`, `UnitActionsPresenter`, `MarkerInputController`, `TutorialSetupHintsController`; renames owned by plans 11, 12, 20) and 21 non-UI `*Presenter` classes (in scope: rename map below).
- Census: 28 `IXPresenter` interfaces (brief said 27; `ISteamInvitePresenter` and `IMarqueeSelectionPresenter` have non-`UiController` implementers), 36 `XUiController : UiController`.

### Suffix rule (proposal)

| Thing | Suffix | Examples |
|---|---|---|
| Screen: `BaseUi`, prefab, Addressable key = class name | `XUi` | `MiniMapUi`, `EndGameUi` |
| Screen owner (`UiController`) or popup owner (`IPopupController`) | `XUiController` | `AcceptPopupUiController` |
| View-facing intents | `IXPresenter` | `IShipUiPresenter` |
| UI sub-widget: MonoBehaviour/Graphic inside a screen prefab, not `BaseUi` | `XView` | `TooltipStatRowView`, `MarkView`, `BattleNotificationCardView` |
| Plain class feeding a screen model (no view) | noun of what it produces | `StationMiniMapMarks`, `WorldTooltips`, `MiniMapAlerts` |
| World-space effect | `XVfx` (plan 07) | — |

- Row widgets are UI → `View` is allowed by `AGENTS.md` (the ban covers non-UI classes). `View` = widget, `Ui` = screen keeps the two apart.
- Renames this implies: 7 MonoBehaviour widgets named `…Ui` (`ShipAbilityBarUi`, `ShipAbilityButtonUi`, `ShipAutoPowerButtonUi`, `ShipDestroyMenuUi`, `ShipSelectionGroupUi`, `ShipStateUi` in scope; `FactionUnitUi`, `HeroIconUi`, `SimulationFleetRowUi`, `SpawnShipUi` outside) → `…View`; `EndGameLossRow` → `EndGameLossRowView`. Widgets are not Addressable keys → file + class rename only.
- `IXPresenter` interfaces (C6): **keep all 28** as a stated exception. Why: `AGENTS.md` prescribes them; controllers implement 5–10 interfaces (`CoreGameUiController` 10) and the view must see only its intents; tests fake them (`UnitActionsPresenterTests`). They sit on the prefab ↔ plain-class seam.

## Tooltip

- Owner: Ui. `TooltipContent`, `TooltipStat`, `TooltipIcon`, `TooltipRequirement`, `TooltipAnchor*`, service, model → `Ui/Base/Tooltip` (menus use them too: 30 `ITooltipService` consumers incl. `MainMenu`).
- Battle produces no tooltip type. It exposes facts through facades/data it already owns; `Ui/Hud/UnitTooltips` formats.
- **Recommended (option A):** delete `IEntityTooltipFacade` + `ShipTooltipFacade`, `SquadronTooltipFacade`, `SpaceStationTooltipFacade`, `DefendPlatformTooltipFacade`, `MiningFacilityTooltipFacade` and their 5 installer lines. `EntityTooltipContent` builds per capability from existing facades: `IUnitTypeFacade` (unit sheet + matchups), `ISquadronMembersFacade`, `IStationLevelFacade`, `IDefendPlatformTypeFacade`, `IMiningFacilityFacade`. Removes 6 types and 5 Battle → Ui files. Same pattern as `ThreatNotifier` and `SuperWeaponNotifier`.
- Option B: keep polymorphism; Battle owns `IUnitDescriptionFacade` returning plain `UnitDescription` (title, text, icon key, rows); Ui formats. +2 types, Battle keeps player text.
- **Disagreement:** plan 03 audit keeps `IEntityTooltipFacade` ("polymorphic over 5 kinds"). Plan 19 recommends A: only one caller, the polymorphism exists to reach UI code from entity scopes.
- `ShipAbilityTooltipContent` (plan 11 open Q7): keep the stat switch in Ui (Ui may name Battle settings; text stays out of Battle). Agree with plan 11 only for `IShipAbilityEffectRadius` (game fact with 2 consumers: tooltip + AI).
- Other tooltip leaks owned by other plans: `CaptureSite` dead tooltip path + `CaptureSiteTooltipSource` (plan 14), `ReinforcementService` hazard tooltip (plan 13 split), `TooltipIconEntry` in `FactionData`/`StationLevelData` → `Core` `IconEntry` (plan 13).
- `TooltipLifecyclePresenter` (18 lines) → fold into `TooltipService.Tick` (`IHudVisibilityObserver` is registered in every scope by `UiService`). *Likely* safe in menus (HUD always visible there); not verified by test.

## Notifications

- Whole `Services/BattleNotifications` is presentation: the feed is a UI model (queue, grouping, mute, lifetimes); notifiers translate Battle events into player text. Home: `Ui/Hud/Notifications`, namespace `EmpireAtWar.Ui.Hud.Notifications`.
- Callers of `IBattleNotifications` are all HUD after other plans' moves: `CaptureSiteBuildUiController`, `FactionUiController`, `SuperWeaponPresenter`, `WorldMarkerController`, `ControlGroupAssignmentFlow`.
- Rules vs presentation:

| Notifier | Holds | Verdict |
|---|---|---|
| `ThreatNotifier` | thresholds `CRITICAL_HULL 0.25`, rearm `0.5`, `FLEET_QUIET_PERIOD 20 s`; "high value" = hero or Capital/BattleCruiser/Dreadnought | presentation policy (when to tell); keep in Ui. "High value" duplicated in `MapNotifier:304` → one helper |
| `GravityWellOrderNotifier` | movement action list `:164–166` | **copies `ShipOrderRunner` refusal rule** (comment says so) → Orders exposes `UnitActionId.IsMovement()`; notifier calls it |
| `SuperWeaponNotifier` | weapon names switch `:73–79` | magic strings; data exists (todo answer) |
| `EconomyNotifier` | unlock list `MAX_LISTED_UNLOCKS 3`; type test `IsUnit` | presentation; type test = S3 (todo answer) |
| `CaptureSiteNotifier`, `MapNotifier`, `SurvivalNotifier`, `AbilityTargetingNotifier`, `BattleOutcomeNotifier` | text only | K |

- Display names: unit/site/weapon names come from data (`FactionData.Name`, `CaptureSiteData.GetCost().Name`, `SpaceHazardData.DisplayName`) except the super weapon switch and `"Station"`/`"Mining facility"` literals.
- Time: feed lifetimes advance by `Time.unscaledDeltaTime` in `BattleNotificationUiController:40` (intended: cards expire while paused); `ThreatNotifier:158,162` uses `Time.unscaledTime` for a gameplay-time rule (todo answer).
- Static methods in instance classes: `BattleNotificationFeed.Lifetime`, `EconomyNotifier.IsUnit`, `SuperWeaponNotifier.WeaponName`, `BattleOutcomeNotifier.Text`, `MapNotifier.Effect`, `GravityWellOrderNotifier.IsMovement` (6).
- Nested classes: `ThreatNotifier.Subscription` (10 public fields, 4 unrelated watches). `MiniMapAlertPresenter.HealthWatch` same pattern.
- Network: `ClientPlayerEconomyFeedback` (Platform/Networking) names concrete `EconomyNotifier.ShowReplicated` → after the move Platform names a Ui class (F16).

## Popups

- Matches [[Architecture/POPUP_SYSTEM]]: core stack + blocker + Escape layer via `IUiPopupCancelLayer`; popup controllers implement `IPopupController` only; wrapper `ConfirmPopupService`.
- Cycle: `Services/Popups` names `Entities.Popups` (`PopupBlockerUi`, `AcceptPopupUiController`) and `Entities/Popups` names `Services.Popups` (C4).
- Home: core + Confirm wrapper + `AcceptPopupUi*` + `PopupBlockerUi` → `Ui/Base/Popups` (one folder, cycle gone). `SteamInvitePopup*` → `Ui/Menu/Online`; `PlanetSelectionPopup*` + `PlanetSelectionCardView` → `Ui/Menu/Skirmish`.
- Battle callers of `IConfirmPopupService` (`OrbitalConstructionCancellation`, `ControlGroupAssignmentFlow`, `ShipDestroyFlow`) all move to `Ui/Hud` per plans 11, 12 and this plan → no Battle → Popups edge left.
- `PopupService` `[LifecycleOrder(LateDispose = 1)]` literal → plan 02.

## Components/TeamColor and Components/Ui

- `UnitRenderStateComponent`, `IUnitRenderStateComponent`, `UnitHighlight`, `UnitHullDamageSync`, `UnitIonStunSync` → `Battle/Entities/Shared/Rendering` (unit parts registered by `EntityBindings`; namespace `EmpireAtWar.Battle.Entities.Rendering`).
- `UnitOutlineRendererFeature/RenderPass`, `UnitIonStunRendererFeature/RenderPass` → `Platform/Graphics/Unit` (URP pipeline code; plan 21 to confirm).
- `Components/Ui` = shared widgets → `Ui/Base/Widgets`; tooltip triggers → `Ui/Base/Tooltip`; `HeroCardPalette` → `Ui/Hud/Shared` (Faction + Reinforcement HUD only).
- No "palette types" exist in `Components/TeamColor` (brief assumption); team palette lives in `Services/Player` (`IPlayerColors`).

## Incoming HUD

| Source plan | Types | Target |
|---|---|---|
| 04 | `PauseMenuUi`, `PauseMenuRouteUiController` → `PauseMenuUiController`, `IPauseMenuPresenter` | `Ui/Hud/PauseMenu` |
| 04 | `SimulationHudUi*`, `SurvivalHudUi*`, `BattleDuration` | `Ui/Hud/ModeHud`; `BattleDuration` → `Ui/Hud/Shared` |
| 04 | `FadeUi`, `FadeUiController` | `Ui/Base/Fade` |
| 05, 09, 10 | `BattleMarkerLayer`, `BattleMarker`, `BattleMarkerProjection`, `SquadronIcon*`, `SquadronCluster*`, `ScreenSpring`, `SquadronFrameMeshEffect`, `SquadronIconComponent`, `ShipBattleMarker`, `ShipHullObstacle`, `StationHullObstacle` | `Ui/Hud/BattleMarkers` |
| 08 | `HealthOverlayUi*`, `HardPointOverlayUi*`, `HardPointOverlayModel`, `HardPointMarker*`, `HardPointIconImage`, `HardPointTargetRing`, `HardPointOverlayData/Entry` | `Ui/Hud/UnitOverlays` |
| 10 | `StructureStatusIcon*` (7) | `Ui/Hud/StructureStatusIcons` (plan 10 Q5: rename `SiteStatusIcon*`) |
| 11 | `SuperWeaponUiController`, `SuperWeaponsUi`, `SuperWeaponButton`, `SuperWeaponTooltipContent`, `OrbitalConstructionCancellation` | `Ui/Hud/SuperWeapons` |
| 12 | `UnitActionsUiController/Ui`, `UnitActionButton` | `Ui/Hud/UnitActions` |
| 12 | `UnitOrderFeedbackUi*`, `OrderCursorService`, `OrderCursor` | `Ui/Hud/OrderFeedback` |
| 12 | `MarqueeSelectionUi*`, `MarqueeSelectionModel` | `Ui/Hud/Selection` |
| 12 | `ControlGroupUi*`, `ControlGroupSlotView`, `ControlGroupAssignment` | `Ui/Hud/ControlGroups` |
| 12 | `FocusFireCounterUi*` | `Ui/Hud/FocusFireCounter` |
| 12 | `MarkerRadialUi*`, `MarkerRadialModel`, `WorldMarkerLayer`, `WorldMarker`, `MiniMapTacticalMarks` | `Ui/Hud/TacticalMarkers` |
| 12 (open Q2) | `CinematicCameraMode` + 13 cinematic types | `Ui/Hud/CinematicCamera` |
| 13 | `ProductionUi*` (ex `FactionUi*`), `ShipBuildUi*`, `EconomyUi*`, `ReinforcementUi*`, `ReinforcementDragPlacement`, `SpawnAreaOverlay`, `HeroUi*` | `Ui/Hud/Production`, `/Economy`, `/Reinforcement`, `/Heroes` |
| 14 | `CaptureSiteBuildUi*`, `SiteFacilityOptionView`, `CaptureSiteTooltipSource`, `CaptureSiteBuildSelection` | `Ui/Hud/CaptureSites` |
| 03 vs 17 | `PlayerDisplayNames` | `Ui/Hud/Shared` (see below) |
| 19 | `CoreGameUi*` + `HudRoute*`, `ShipUi*`, `EndGame*`, MiniMap (28), unit tooltips, notifications (18), `PerformanceOverlay*`, `BattleOpponentLabels`, `HeroCardPalette` | `Ui/Hud/CoreGame`, `/ShipSelection`, `/EndGame`, `/MiniMap`, `/UnitTooltips`, `/Notifications`, `/PerformanceOverlay`, `/Shared` |

- Coherent result: 26 `Ui/Hud/<Feature>` folders (incl. `Shared`), all namespace `EmpireAtWar.Ui.Hud.<Feature>`; `Ui/Base` = `Base` (screen, controller, service, placement, cancel), `Navigation`, `Popups`, `Tooltip`, `Widgets`, `Fade`.
- `PlayerDisplayNames`: after plan 14 removes the dead `CaptureSite` tooltip path and `CaptureSiteTooltipSource` + `ThreatNotifier` move to Ui, every consumer is Ui (`MiniMapUiController`, `WorldTooltipPresenter`, `WorldMarkerController`, `CaptureSitesSystem` only forwards it to `CaptureSite`). → `Ui/Hud/Shared`; plan 17's `IOnlinePlayerNames` is then unnecessary (Ui may name Platform). Plan 17's concern holds only if the dead path stays.
- Rule for what a Battle feature exposes to its HUD:
  1. Ui/Hud reads and commands Battle through Battle's own types (models, observers, facades, services). No new interface for that direction.
  2. When Battle must call the HUD, Battle owns the interface; Ui/Hud implements it (`ISelectableMarkers` plan 12, `ISquadronMarker` plan 09).
  3. Entity installers register no HUD type. HUD tracks units battle-wide through `IEntityLocator.EntityAdded/EntityRemoved` (already used by `MiniMapAlertPresenter`, `ThreatNotifier`).
  4. Battle data assets carry no Ui type; display names and icon keys as plain data are fine.
  5. Between two Ui/Hud features: a narrow interface at the boundary (`ICoreGameHudStatus`, `IHudRouteNavigation`, `IMiniMapTargetMarker`), never a concrete `XUi`/`.View`.

## Contracts

| Contract | Owner → users | Verdict |
|---|---|---|
| `IUiService.CreateUi<T>` | Ui/Base → 41 controllers + popups | K |
| `IUiService.SetHudVisible/SetContentLayout/SetContentVisible` | Ui/Base → Cinematic, CoreGame | S → `IHudLayout` (F3) |
| `IUiPlacement` | Ui/Base → CoreGame, Faction, ShipDestroy, CaptureSiteBuild | R: `Transform GetSlot(UiSlot)` + `UiContentLayout FactionLayout` (F1) |
| `IUiCancelRouter`, `IUiCancelHandler`, `IUiPopupCancelLayer` | Ui/Base → 38 / 8 / 2; Battle users `CaptureSitesSystem`, `ReinforcementService` leave via plans 13, 14 | K |
| `IHudVisibilityObserver` | Ui/Base → Selection (Battle), overlays, FocusFire, StructureIcons, Tooltip | M `Core` (F11) |
| `ITooltipService`, `TooltipContent` + parts, `TooltipRequests` | Ui/Base → 30 / 43 / 25 files | K; Battle users removed by plans 10, 13, 14 + F14 |
| `IEntityTooltipFacade` | Tooltip → 5 entity kinds | D (F14) |
| `IPopupService`, `IConfirmPopupService`, `PopupHandle` | Ui/Base → Menu, ShipUi, ControlGroups, SuperWeapons | K |
| `IHudRouteNavigation` (ex `ISkirmishRouteNavigation`) | CoreGame → 7 HUD controllers | K, R |
| `ICoreGameHudStatus` | CoreGame → Faction, Reinforcement | K; D `SetProductionStatus` |
| `IMiniMapTargetMarker`, `IMiniMapInputObserver` | MiniMap → TutorialUi, TacticalMarkers, Tutorial | K |
| `IBattleNotifications` | Notifications → 5 HUD features | K |
| `IShipIconProvider` (`ShipUiData`) | ShipUi → ControlGroups, EndGame, Ship editor | K |
| `MarkType` + `MiniMapData` | MiniMap → BaseEntity, MiningFacility, DynamicEntityInstaller, TacticalMarkers | Battle users leave (F12) |
| Consumed by this module | `IEntityLocator` + facades, `ISelectionService`, `IVisionService`, `ILocalPlayer`, `BattleDefinition`, `FactionCatalog`, `ShipAbilityService` (concrete), `IAssetService`, `ICancelInput`, `ICameraService`, `IPointerInput`, `ISettingsService`, `IMatchSession`, Mirror `NetworkClient` (leak) | Ui → Battle/Platform allowed; Mirror leak → plan 17 port |

## Findings

| # | Rule | File | Evidence |
|---|---|---|---|
| F1 | D1, C5, common closure | `BaseSystem/Ui/UiPlacement.cs:3–33,72–111` | base layer names 37 screens of Menu + Hud; each new screen edits the base (4 commits in last 15) |
| F2 | D1 (Core → Platform) | `BaseSystem/Ui/UiCancelRouter.cs:3` | `ICancelInput`; solved by moving the file to `Ui/Base` (Ui may name Platform) |
| F3 | S4 | `BaseSystem/Ui/IUiService.cs:7–9` | 3 HUD-layout members on the creation interface, 1 caller each; 8 test fakes stub them |
| F4 | AGENTS fail-fast, S3 | `BaseSystem/Ui/UiController.cs:15–28`; `CaptureSiteBuildUiController.cs:36` | 3 constructors; 8 subclasses run with null router; explicit `null` passed |
| F5 | AGENTS naming | 5 `UiController` subclasses + 21 `*Presenter` + 10 widgets named `…Ui` | mixed suffixes |
| F6 | dead code | `CoreGameUi.cs:100,137`; `CoreGameUiController.cs:57–59,71,345–349,394`; `ICoreGameHudStatus.cs:5` | `SetHudStatus(faction, level, selectionCount)` ignores 3 params; `SetMode(label)` ignores label; `SetProductionStatus` stores values nobody reads; `ActivateRoute(position)` ignores position; `UiController.IsFocused` public with 0 readers; `BaseUi.SetParent` virtual only for `ShipGroupUi` self-call (`ShipGroupUi.cs:42,139`) |
| F7 | S1, X5 | `CoreGameUiController.cs` (422) | 4 member groups: HUD bar intents (~60), route registry `ISkirmishRouteNavigation` (~100), content layout by selection (~50), providers + HUD status (~30); `new EndGameUiController(...)` at `:130` |
| F8 | S1, D1 | `ShipUiController.cs` (459); `ShipDestroyFlow.cs:10,61,119,193` | tooltip copy `:420–457`, auto-power rule `:370–399`, abilities, groups; `ShipDestroyFlow` uses Mirror `NetworkClient` |
| F9 | C5 decision (no formatting in views) | `EndGameUi.cs:57–78`; `ShipAbilityButtonUi.cs:90–125`; `CoreGameUi.cs:153` | outcome/reason/mode text switches; slot aggregation + `"TARGET"`; `"{current} / {max}"` |
| F10 | F7 (namespaces), S1, D1 | `MiniMap/Model/MiniMapData.cs:32`; `MiniMapUiController.cs:54`; `MiniMapUi.cs:65`; `StructureStatusIconPresenter.cs:20,61–62,136` | runtime model inside a `Data` asset (cloned per battle `SkirmishScope:263`); concrete `View` + `StructureIconParent` read by another feature; 4 namespace roots |
| F11 | D1 (Battle → Ui) | `Services/Selection/UnitHoverService.cs:17,25` | Battle hover gate reads `Ui.Base.IHudVisibilityObserver` |
| F12 | D1 (Battle → Ui), CCP | `Entities/BaseEntity/EntityInstaller.cs:4–5,25–26`; `DynamicEntityInstaller.cs:21`; `MiningFacilityInstaller.cs:23–24`; `TacticalMarkers/MiniMapMarkerPresenter.cs:28` | every entity scope registers a minimap presenter; `MarkType` override in Battle installers; tactical marks map by `MarkType.TacticalLook + (int)type` (order coupling) |
| F13 | decision "one time entry point", D7 | 14 `Time.*` reads in scope; `ThreatNotifier.cs:158,162` | 0 `Time.timeScale` writers in scope. Plain classes read engine time: `ThreatNotifier`, `MiniMapAlertPresenter:85`, `BattleNotificationUiController:40`, `PerformanceOverlayUiController:50`, `ShipUiTapTracker:16`, `TooltipClock:6` |
| F14 | D1, S2 | 5 `*TooltipFacade.cs`; `ShipAbilityTooltipContent.cs:204–230` | Battle implements Ui-owned facade and names `Entities.Tooltip`/`Services.Tooltip`; superlaser balance commit `578f1b9ec` edited the tooltip |
| F15 | common closure | `Popups/PlanetSelectionPopupUi.cs:80`; used by `EndGameUi.cs:75`, `SkirmishUi.cs:262`, `PlanetSelectionCardView.cs:24` | planet display names in a popup view; Hud → Menu edge |
| F16 | D1/D2 (Platform → Ui) | `Services/Networking/ClientPlayerEconomyFeedback.cs:20,56` | names concrete `EconomyNotifier` |
| F17 | duplicated rule (A4 inverse: same rule, two places) | `ThreatNotifier.cs:138`, `MapNotifier.cs:304`; `GravityWellOrderNotifier.cs:163–166` | "high value unit" twice; `ShipOrderRunner` refusal list copied |
| F18 | AGENTS one type per file | `UiRouting/ISkirmishUiRoute.cs` (3 types); `MiniMap/Model/MiniMapData.cs` (2) | — |
| F19 | C4 cycle | `Services/Popups` ↔ `Entities/Popups` | see Popups |
| F20 | S3 | `EndGameLossCatalog.cs:128,137,143,146` | `Delta7`, `BattleAsteroid`, `AsteroidMiner`, `BattleMiner` special cases (owners: plans 10, 13) |

### SRP + Common Closure (C8)

| Group | Member groups | Last changes (git) | One change stays inside? | Actors | Split |
|---|---|---|---|---|---|
| ShipUi (controller + 2 screens + 8 widgets + model + destroy) | route/selection, abilities/targeting, auto-power, groups, tooltips, destroy | `15e7b9115` auto-power, `2a932b5ec` tooltips, `7d5ef526b` perf, `22e445031` double-tap, `30e6162ea` destroy, `fd7896e36` AI review | Yes for the folder; tooltip commits also touch `Entities/Tooltip` | HUD design; tooltip copy | `ShipSelectionTooltips` (~45 lines out); controller ≈ 410. Auto-power optional, same actor |
| CoreGameUi | HUD bar, route registry, content layout, providers | `95a0dce3d`, `ccc5c2e8d`, `51bb5ecd1` tooltips; `63980fb63` menus; `57b0d069d` duration; `31ee990e5` alert | Route registry changes only when a panel is added; bar changes are visual | HUD design; HUD navigation | `HudRoutes : IHudRouteNavigation` (~100 lines) → controller ≈ 300; `EndGameUiController` registered in DI |
| MiniMap (28) | screen, model, mark sources, fog, alerts, widgets | `876428154`, `220a12fef` fog, `c79731bbf`/`b5b46684e` site markers, `e35feafc0` status icons | Yes; marker changes touch only mark sources | HUD design (+ fog/vision rules read) | no split; `MiniMapData` → `MiniMapModel` + `MiniMapData`; namespaces unified |
| Tooltip (Services + Entities) | core service/model/content; generic view; battle unit content | `2a932b5ec` unify unit tooltips, `578f1b9ec` superlaser, `6fe3bfe5c` asteroids, `51bb5ecd1` copy | No: balance and ability changes edit the tooltip; core untouched since `2a932b5ec` | generic UI; battle text | split by folder: `Ui/Base/Tooltip` vs `Ui/Hud/UnitTooltips` (moves only) |
| Notifications | feed; 9 notifiers | `1e706a4c8` names, `bcc99b021` gravity well, `87d46f8b5` ship classes, `cf7ade1e9` super weapons | Yes, one notifier per source | HUD text | `ThreatNotifier` split (todo answers) |
| `UiPlacement` | 13 slots + 37-screen map | 4 feature commits | No | every screen | F1 |

## Proposal

### Folders and namespaces

| Target | Namespace | Types |
|---|---|---|
| `Ui/Base` | `EmpireAtWar.Ui.Base` | `BaseUi`, `UiController`, `IUiService`, `UiService`, `IHudLayout` *(new iface)*, `IUiPlacement`, `UiPlacement`, `UiSlot` *(new enum)*, `UiContentLayout`, `UiCancelRouter` + 3 ifaces, `IUiClock`/`UiClock` (ex `ITooltipClock`/`TooltipClock`) |
| `Ui/Base/Navigation` | `EmpireAtWar.Ui.Base` | `IUiRoute` |
| `Ui/Base/Popups` | `EmpireAtWar.Ui.Base.Popups` | `PopupService`, `IPopupService`, `IPopupController`, `PopupHandle`, `ConfirmPopupService`, `IConfirmPopupService`, `AcceptPopupContent`, `ConfirmPopupResult`, `AcceptPopupUi`, `AcceptPopupUiController`, `IAcceptPopupPresenter`, `PopupBlockerUi` |
| `Ui/Base/Tooltip` | `EmpireAtWar.Ui.Base.Tooltip` | all of `Services/Tooltip`; `TooltipUi`, `TooltipUiController`, 4 row views, `TooltipHoverSubscription`, `TooltipBindings`, `TooltipSettings`, `TooltipIconData`, `TooltipHoverView`, `TooltipTrigger` |
| `Ui/Base/Widgets` | `EmpireAtWar.Ui.Base.Widgets` | `HudButtonAttention`, `HudFrame`, `UiHighlight`, `IUiHighlight`, `SmoothVerticalScrollRect`, `UiRejectBlink`, `UiSfxMute`, `SafeAreaHelper` |
| `Core` | per plan 01 | `IHudVisibilityObserver` |
| `Ui/Hud/CoreGame` | `EmpireAtWar.Ui.Hud.CoreGame` | `CoreGameUi`, `CoreGameUiController`, `ICoreGamePresenter`, `ICoreGameHudStatus`, `HudRoutes` *(new, split)*, `HudRoutePosition`, `IHudRoute`, `IHudRouteNavigation` |
| `Ui/Hud/ShipSelection` | `EmpireAtWar.Ui.Hud.ShipSelection` | all of `Entities/ShipUi` + `ShipSelectionTooltips` *(new, split)* |
| `Ui/Hud/EndGame` | `EmpireAtWar.Ui.Hud.EndGame` | 5 EndGame types |
| `Ui/Hud/MiniMap` | `EmpireAtWar.Ui.Hud.MiniMap` | 28 MiniMap types + `MiniMapModel` *(new, split)* |
| `Ui/Hud/UnitTooltips` | `EmpireAtWar.Ui.Hud.UnitTooltips` | `EntityTooltipContent`, `UnitTooltipContent`, `UnitStatRows`, `HealthTooltipStats`, `UnitMatchupResolver`, `UnitSheet`, `UnitSheetCatalog`, `UnitRosterTooltips`, `ShipAbilityTooltipContent`, `WorldTooltips` |
| `Ui/Hud/Notifications` | `EmpireAtWar.Ui.Hud.Notifications` | 14 service files + 4 UI files |
| `Ui/Hud/PerformanceOverlay` | `EmpireAtWar.Ui.Hud.PerformanceOverlay` | 3 types |
| `Ui/Hud/Shared` | `EmpireAtWar.Ui.Hud` | `BattleOpponentLabels`, `HeroCardPalette`, `BattleDuration` (plan 04), `PlayerDisplayNames` |
| `Ui/Menu/Online`, `Ui/Menu/Skirmish` | per plan 20 | `SteamInvitePopupUi*`; `PlanetSelectionPopup*`, `PlanetSelectionCardView` |
| `Battle/Entities/Shared/Rendering` | `EmpireAtWar.Battle.Entities.Rendering` | `UnitRenderStateComponent`, `IUnitRenderStateComponent`, `UnitHighlight`, `UnitHullDamageSync`, `UnitIonStunSync` |
| `Platform/Graphics/Unit` | plan 21 | 4 renderer feature/pass types |

### UI base changes

1. **Placement (F1), recommended:** `BaseUi` gets `public virtual UiSlot Slot => UiSlot.Default;` 27 screens override it; `UiService.CreateUi<T>` reads `prefab.Slot` → `IUiPlacement.GetSlot(UiSlot)`. `UiPlacement` keeps its 13 serialized slot fields and drops the 37-entry map and 31 `using`s. Edits: 27 view files (1 line each), 0 prefab/scene edits, `UiCanvasArchitectureTests` mapping assertions. `CaptureSiteBuildUiController` uses `GetSlot(UiSlot.MiniMap)`; `ContextualSlot` becomes `GetSlot(UiSlot.Contextual)`.
   - Alternative: move the map to `Composition` (`UiRegistrations` builds `Dictionary<Type, UiSlot>`): 1 file, but every new screen still edits a central list.
2. **`IUiService` split (F3):** `IUiService { CreateUi<T> }` + `IHudLayout { SetHudVisible, SetContentLayout, SetContentVisible }`, both on `UiService` (no new class). Callers: `CoreGameUiController`, `CinematicCameraPresenter`. 8 test fakes lose 3 stubs.
3. **`UiController` (F4):** one constructor `(IUiService, IUiCancelRouter)`; 7 subclasses add the router argument (6 `base(uiService)` + `CaptureSiteBuildUiController`). `LoadingUiController` stops deriving `UiController` (uses no base member). `IsFocused` → private.
4. **`UiCancelRouter`** moves with `Ui/Base` → Core no longer names Input; no code change.
5. **`IHudVisibilityObserver` → `Core`** (one-line interface, 0 dependencies): Battle `UnitHoverService` and Ui both name Core; no new type. Alternative: Selection-owned gate implemented by `UiService` (+1 type).
6. **Clock (F13):** `ITooltipClock`/`TooltipClock` → `IUiClock`/`UiClock` (unscaled) in `Ui/Base`; inject into `TooltipService`, `BattleNotificationUiController`, `PerformanceOverlayUiController`, `MiniMapAlerts`, `ShipUiTapTracker` (drop its `?? Time.unscaledTime` default). Gameplay-time reads use `BattleClock` (`ThreatNotifier`). MonoBehaviour animations (`UiHighlight`, `MiniMapAlertView`, `MiniMapTargetView`, `BattleNotificationCardView`, `SmoothVerticalScrollRect`) keep `Time.unscaledDeltaTime`.

### Rename map

| Old | New |
|---|---|
| `ShipDestroyFlow` | `ShipDestroyConfirmation` |
| `ISkirmishUiRoute` / `ISkirmishRouteNavigation` / `SkirmishUiRoutePosition` | `IHudRoute` / `IHudRouteNavigation` / `HudRoutePosition` (3 files) |
| `BaseMiniMapPresenter` | `StationMiniMapMarks` |
| `CaptureSiteMiniMapPresenter` | `CaptureSiteMiniMapMarks` |
| `ReinforcementZoneMiniMapPresenter` | `ReinforcementZoneMiniMapMarks` |
| `MiniMapUnitMarkerPresenter` | `UnitMiniMapMarks` (battle-wide) |
| `MiniMapAlertPresenter` | `MiniMapAlerts` |
| `WorldTooltipPresenter` | `WorldTooltips` |
| `TooltipLifecyclePresenter` | deleted (folded into `TooltipService`) |
| `ITooltipClock` / `TooltipClock` | `IUiClock` / `UiClock` |
| `ShipAbilityBarUi`, `ShipAbilityButtonUi`, `ShipAutoPowerButtonUi`, `ShipDestroyMenuUi`, `ShipSelectionGroupUi`, `ShipStateUi` | `…View` |
| `EndGameLossRow` | `EndGameLossRowView` |
| `MarkView` (optional) | `MiniMapMarkView` |
| namespaces `Models.ShipUi`, `Models.MiniMap`, `Presenters.MiniMap`, `Views.MiniMap`, `Entities.*` in scope | `EmpireAtWar.Ui.Hud.<Feature>` / `EmpireAtWar.Ui.Base.*` |

### Splits (actor named)

- `CoreGameUiController` → + `HudRoutes` (HUD navigation actor: adding a panel). Register `EndGameUiController` in `SkirmishScope` instead of `new`.
- `ShipUiController` → + `ShipSelectionTooltips` (tooltip copy actor).
- `MiniMapData` → `MiniMapData` (serialized icons, `MarkView` prefab, status icon artwork; unchanged asset) + `MiniMapModel` (markers, obstacles, hazards, alerts, camera mark, `IsInputBlocked`). Ends the per-battle `Object.Instantiate` clone.
- `ThreatNotifier` → `StructureAttackNotifier` (attack + hull critical), `UnitLossNotifier`, `EnemyContactNotifier` (fleet sighted + enemy station level). Each keeps one `Dictionary<IEntity, …>`; no nested class.
- `MiniMapUnitMarkerPresenter` (per entity) → `UnitMiniMapMarks` (one per battle; `EntityAdded/Removed`; mark kind from `IUnitTypeFacade`/structure facades). Removes `EntityInstaller` registration and the `MarkType` parameter from 3 Battle installers.

### Interfaces

- Add: `IHudLayout` (S4), `UiSlot` enum; `IMiniMapIconLayer` on `MiniMapUiController` for `StructureStatusIconPresenter` (replaces `.View` + `StructureIconParent`).
- Move: `IHudVisibilityObserver` → Core.
- Delete: `IEntityTooltipFacade` (F14), `IUnitSheetCatalog` (all consumers Ui after F14), `IMiniMapOverlaySource` and `IMiniMapPositionConvector` (1 impl, same feature; C6), `IModelObserver` base on `IMiniMapModelObserver`/`IShipUiModelObserver` (plan 01 deletes the type).
- Keep: 28 `IXPresenter` (stated exception), `ICoreGameHudStatus`, `IHudRouteNavigation`, `IMiniMapTargetMarker`, `IMiniMapInputObserver`, `IAutoPowerToggleObserver`, `IShipIconProvider`, `IBattleNotifications`, popup contracts — all cross a feature boundary.

### Dead code (0 readers, grep)

- `CoreGameUi.SetHudStatus` params `faction`, `level`, `selectionCount`; `ICoreGameHudStatus.SetProductionStatus` + `_factionName`, `_stationLevel`; `CoreGameUi.SetMode` param `label`; `CoreGameUiController.ActivateRoute` param `position`.
- `BaseUi.SetParent` virtual (ShipGroupUi caches its parent in `Initialize` instead).
- `SuperWeaponNotifier.WeaponName` switch (replaced by catalog data).

### Prefab and asset impact

- Moving MonoBehaviour files keeps `.meta` GUIDs; use Unity-aware moves.
- **Screen class names are Addressable keys** (`typeof(TUi).Name`): this plan renames no `XUi` screen. Any later screen rename (plan 13 `FactionUi → ProductionUi`) must rename the address too.
- Widget renames (`…Ui → …View`): file + class rename; serialized field names unchanged; no address.
- `UiSlot` option A: 0 prefab edits. `MiniMapData` split: asset fields stay → 0 asset edits. `MarkType` values are serialized dictionary keys → keep numeric values.
- `TooltipIconEntry → IconEntry`: plain `[Serializable]` field type rename; field names unchanged → no data loss (*Likely*; verify one `FactionData` asset after the change).

### Tests affected (do not run here)

- `Ui`: `UiCanvasArchitectureTests`, `PopupServiceTests`, `TooltipServiceTests`, `TooltipPrefabTests`, `BattleNotificationFeedTests`, `MiniMapUiLifecycleTests`, `MiniMapUnitMarkerVisibilityTests`, `MiniMapCombatAlertTests`, `ShipDestroyFlowTests`, `ShipAutoPowerUiTests`, `EndGameLossCatalogTests`, `StructureStatusIconPresenterTests`, `StructureStatusIconViewTests`, `FadeUiControllerTests`, `HeroUiControllerLifecycleTests`, `MainMenuUiControllerLifecycleTests`, `ServerBrowserRecoveryTests`, `LoadingUiIsolationTests`, `MarkerNotificationTests`, `ControlGroupPreviewTests`, `SteamInviteUiPrefabTests`, `TeamColorViewPrefabTests`, `UnitActionsPrefabTests`.
- `BattleInput`: `UiCancelRouterTests`, `ModalRouteInputTests`, `UnitActionsPresenterTests`, `UnitHoverServiceTests`, `PointerGesturesTests`, `PlayerOrderInputHandlerTests`.
- `Ships`: `UnitRenderStateComponentTests` + ship prefab fixtures naming `ShipUi`/render state; `Composition`: `RealEntityCompositionTests` (minimap registration, tooltip facades); `Abilities`: `ShipAbilityServiceTests`, `SuperWeaponTests` (route navigation fakes); `Economy`: `FactionUnitAvailabilityTests`, `ReinforcementInteractionTests`; `Core`: `AuditSharedOperationsTests`, `BattleAssetPreloaderTests`.

### Battle → Ui references (measurable target)

| File | Ui type named | Fix | Owner |
|---|---|---|---|
| `Entities/BaseEntity/EntityInstaller.cs` | `MiniMapUnitMarkerPresenter`, `MarkType` | `UnitMiniMapMarks` battle-wide | 19 |
| `Services/SceneContext/DynamicEntityInstallers/DynamicEntityInstaller.cs`, `Entities/MiningFacility/MiningFacilityInstaller.cs` | `MarkType` | drop override; mark kind from facade | 19 |
| `Ship/Squadron/SpaceStation/DefendPlatform/MiningFacility *TooltipFacade.cs` (5) | `IEntityTooltipFacade`, `TooltipContent`, `UnitTooltipContent`, `UnitStatRows`, `HealthTooltipStats`, `IUnitSheetCatalog` | F14 | 19 + 03 |
| `Entities/CaptureSites/CaptureSite.cs`, `CaptureSiteComponent.cs`, `ICaptureSiteComponent.cs` | `ITooltipService`, `TooltipRequests`, `TooltipHoverView` | delete dead path | 14 |
| `Services/CaptureSites/CaptureSitesSystem.cs` | `IUiCancelRouter`, `IUiCancelHandler`, `ITooltipService` | build-selection split | 14 |
| `Services/CaptureSites/CaptureSiteTooltipSource.cs` | `IWorldTooltipSource`, `TooltipContent` | move to `Ui/Hud/CaptureSites` | 14 |
| `Services/Reinforcement/ReinforcementService.cs` | `IUiCancelRouter`, `IUiCancelHandler`, `TooltipRequests`, `TooltipContent`, `TooltipAnchor` | drag split | 13 |
| `Entities/Faction/Model/FactionData.cs`, `StationLevelData.cs` | `TooltipIconEntry` | `Core` `IconEntry` | 13 |
| `Services/Selection/UnitHoverService.cs` | `IHudVisibilityObserver` | interface → Core | 19 |
| `Components/Selection/Marquee/MarqueeSelectionPresenter.cs`, `Components/Health/Overlays/*` | `IHudVisibilityObserver` | move to `Ui/Hud` | 12, 08 |
| `Services/ControlGroups/ControlGroupAssignmentFlow.cs` | `IConfirmPopupService`, `IBattleNotifications` | move to `Ui/Hud/ControlGroups` | 12 |
| `Services/SuperWeapons/OrbitalConstructionCancellation.cs` | `IConfirmPopupService` | move to `Ui/Hud/SuperWeapons` | 11 |
| `SelectionQuery`, `ShipBattleMarker`, `ShipHullObstacle`, `StationHullObstacle`, `SpaceStation` | `IBattleMarkerLayer`, `IBattleMarker`, `IBattleHull` | Battle-owned picking/marker ports | 09, 12 |
| `Services/Networking/ClientPlayerEconomyFeedback.cs` (Platform) | `EconomyNotifier` | event port owned by Economy (F16) | 13, 17 |

- Count today: 26 Battle files (5 of them name marker types that become Ui only after plan 09's move) + 1 Platform file. After all listed plans: 0. The dependency test should start with this list as its exception set.

## Risks

- `UiCanvasArchitectureTests` asserts the placement tree and mapping; option A changes how it reads slots.
- Namespace moves rewrite `m_EditorClassIdentifier` in many assets on next save (churn, not breakage). `[SerializeReference]` is not used by types in scope (*Likely*; grep found none).
- `HudRoutes` split must keep the "route registered before/after view exists" order (`CoreGameUiController:137–147,209–212`); MiniMap registers its route only after the map loads (`MiniMapUiController:138`).
- `UnitMiniMapMarks` battle-wide must keep pooled respawn behaviour (`IRespawnable`/`IDespawnable` today) → subscribe to pooled entity events, not only `EntityAdded`. *Not verified* that `EntityAdded/Removed` fire on pool respawn.
- `ThreatNotifier` on `BattleClock` changes how soon "Enemy fleet approaching" repeats at 2× speed or after a pause (player-visible).
- Option A tooltip: `EntityTooltipContent` needs `IHealthTooltipObserver` per entity; today it is injected into each facade. *Not verified* that it is reachable from `IEntity` without a new facade.

## Open questions

1. Naming pair: keep `XUiController` + `IXPresenter` (recommended, 0 renames) or pick B/C/D?
2. Sub-widget suffix: `View` (recommended) or `Ui`/`Widget`? Decides plan 12 Q8 (`ControlGroupSlotView`).
3. Placement: per-screen `UiSlot` property (recommended) or composition-owned map?
4. Tooltip facades: option A (delete, Ui builds from facades; recommended) or B (Battle-owned description facade; plan 03 keeps current)?
5. `IHudVisibilityObserver`: Core (recommended) or Selection-owned gate?
6. `PlayerDisplayNames`: `Ui/Hud/Shared` (plan 03 + this plan) or `Battle/Players` (plan 17)?
7. "Enemy fleet approaching" quiet period: battle seconds (recommended) or real seconds?
8. Planet display names (F15): planet data (`Battle/Map`) or `Ui/Base` helper?
9. `ThreatNotifier` split into 3 notifiers, or keep one class with per-watch dictionaries?
10. Static private helpers: accept `private static` pure functions (recommended) or ban them project-wide?

## todo answers

| Location | Note | Answer |
|---|---|---|
| `Services/BattleNotifications/BattleNotificationFeed.cs:174` | "static method in non static class. use ext method or static helper" | Keep `private static`. It is a pure priority → seconds map with one caller; an extension class adds a type for one call (Code Simplicity, C6). If the lifetimes become designer data, move the 5 constants into a `BattleNotificationSettings` `Data` asset instead. Rule proposal: private static pure helpers allowed; public static helpers live in static classes. |
| `Services/BattleNotifications/EconomyNotifier.cs:145` | "static method in non static class" | The static is not the problem; the type test is (S3, checklist 10). 34 production `is ShipUnitRequest`/`is SquadronUnitRequest` tests exist. Fix: `UnitRequest` exposes what callers ask (`bool IsFleetUnit` or `UnitTypeId? UnitType`), owned by plan 13 / [[TODOs/Refactoring/Faction_Scalability]]. Then `IsUnit` disappears. |
| `Services/BattleNotifications/SuperWeaponNotifier.cs:76` | "core game logic - no magic string … display name must be in superweapon data" | Agree; the data already exists. `SuperWeaponCatalog.Get(type)` returns `FactionData` for all 3 weapons regardless of faction; asset `SuperWeaponCatalog.asset` holds `displayName` "Ion Cannon", "Hypervelocity Gun", "Plasma Cannon". Replace `WeaponName(type)` with `_superWeapons.Get(type).DisplayName`; delete the switch and the outdated comment at `:72`. Matches plan 11 F11 (`DisplayName` in data). |
| `Services/BattleNotifications/ThreatNotifier.cs:162` | "why Time.unscaledTime - use ITimer" | `Time.unscaledTime` counts paused real time, and at 2× speed the 20 s quiet period is 40 battle seconds of fighting → inconsistent with game time; also untestable. `ITimer` (ScriptUtils countdown) fits a cooldown, not "seconds since the last enemy left". Use `BattleClock.Elapsed` (battle seconds, frozen while paused, already injected in HUD code). This is the "one time entry point" for battle-time rules. |
| `Services/BattleNotifications/ThreatNotifier.cs:177` | "class in class - depth complication" | Agree. `Subscription` is a 10-field bag for 4 unrelated watches. Split the notifier by watch (`StructureAttackNotifier`, `UnitLossNotifier`, `EnemyContactNotifier`); each needs one `Dictionary<IEntity, (facade, handler)>` → no nested type. Same pattern applies to `MiniMapAlertPresenter.HealthWatch`. |
| `Services/BattleNotifications/ThreatNotifier.cs:180` | "mixed order of class state" | Caused by the bag above; disappears with the split. If kept, order fields by watch (facade then handler), state flags last. |

- The same 4 files also gained braces around single-line `if` bodies (uncommitted). *Likely* a style preference; no rule in `AGENTS.md` yet → candidate for phase 8.

## Possible defects

- `ThreatNotifier.cs:158,162`: quiet period measured in real time (counts pause, shrinks with game speed). Code read only; design intent unknown.
- `ShipDestroyFlow.cs:60–61,118–119`: subscribes to static `NetworkClient.OnDisconnectedEvent` when `IsRemoteClient` at `Initialize`, unsubscribes only if `IsRemoteClient` at `Dispose`. If session state changes in between, the handler stays on a static event. Low impact (`Invalidate` returns early on a disposed flow). Code read only.
- Refuted while reviewing: `ShipGroupUi._viewport` null in `LateUpdate` — `Initialize` calls `SetParent(transform.parent)` (`ShipGroupUi.cs:42`).

## Not verified

- No Serena reference counts; all counts are whole-word grep (namespace names inflate `ShipUi`, `CoreGameUi`, `EndGameUi`, `MiniMap`).
- No diagram (needs the Unity Editor: `unity command diagram_generate`).
- Prefab use of widgets beyond the GUID spot check (`HudFrame` 15, `SafeAreaHelper` 5, `SmoothVerticalScrollRect` 2, `UiSfxMute` 0 references).
- Incoming HUD type lists are copied from plans 04, 05, 08–14 and not re-read in source.
- Whether `EntityAdded/EntityRemoved` fire on pooled respawn (risk for `UnitMiniMapMarks`).
- `TooltipLifecyclePresenter` fold-in behaviour in menu scopes.
