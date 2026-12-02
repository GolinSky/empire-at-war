---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 19 Battle UI — Inventory

Parent: [[TODOs/Refactoring/Clean_Architecture_Review/19_Battle_UI]].

- Method: whole-word grep over `Assets/Scripts` (2026-12-02), production files outside the type's own file; `T` = test files. Serena not used.
- Counts are inflated for names that are also namespaces (`ShipUi`, `CoreGameUi`, `EndGameUi`, `MiniMap`).
- Verdict: K keep, R rename, M move, S split, D delete. Target folders → main note `Proposal`.

## BaseSystem/Ui (13 files, 519 lines)

| Type | Kind | Lines | Purpose | Consumers (files / features) | Verdict |
|---|---|---|---|---|---|
| `BaseUi` | abstract MB | 50 | CanvasGroup show/hide, interaction | 48 / every screen; T 16 | K, M `Ui/Base`; add `Slot` (F1); drop virtual `SetParent` (1 override, self-call) |
| `UiController` | abstract | 63 | `CreateUi<T>`, cancel focus | 41 subclasses | K, M; one ctor (F4) |
| `IUiService` | iface | 11 | create screen + 3 HUD layout calls | 49 | K, S: layout → `IHudLayout` (F3) |
| `UiService` | MB | 63 | Addressable load + instantiate; HUD canvases | 6 (composition, Cinematic, CoreGame) | K, M |
| `IUiPlacement` | iface | 11 | parent per screen type; contextual slot; faction layout | 6 / CaptureSites, CoreGame, Faction, ShipUi | R members (F1) |
| `UiPlacement` | MB | 117 | `Type → Transform` map of 37 screens; 31 `using`s | 1 (UiService); T 3 | S: map → `UiSlot` (F1) |
| `UiContentLayout` | MB | 93 | faction/ship content panel geometry | 4 / CoreGame, Faction | K; `Corner` = `GridLayoutGroup.Corner` (lead refuted) |
| `UiCancelRouter` | class | 67 | Escape: popup layer → focused stack → `CancelUnhandled` | composition; T 9 | K, M `Ui/Base` (fixes Core → Input) |
| `IUiCancelRouter`, `IUiCancelHandler`, `IUiPopupCancelLayer` | iface | 15, 8, 8 | cancel contracts | 38 / 8 / 2 | K |
| `IHudVisibilityObserver` | iface | 4 | HUD hidden (cinematic) | 7 / Selection, Health, FocusFire, StructureIcons, Tooltip | K; owner decision (F11) |
| `IUiRoute` (`Navigation/`) | iface | 9 | menu route open/close | 10 / Menu, Saves | K, M `Ui/Base/Navigation` |

## Components/Ui (11 files, 624 lines) — shared widgets

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `TooltipHoverView` | MB | 67 | collects `TooltipTrigger` hovers for one screen | 29 / 16 features; T 6 | K, M `Ui/Base/Tooltip` |
| `TooltipTrigger` | MB | 62 | per-control hover key + anchor | 19; T 3 | K, M `Ui/Base/Tooltip` |
| `UiHighlight`, `IUiHighlight` | MB + iface | 162 + 8 | tutorial spotlight pulse | 4 / Faction, Reinforcement, ShipUi, TutorialUi | K, M `Ui/Base/Widgets`; iface 1 impl → D candidate (C6) |
| `HudButtonAttention` | MB | 55 | blinking attention state | 3 / CoreGame, Faction, SuperWeapon | K, M `Ui/Base/Widgets` |
| `HudFrame` | `MaskableGraphic` | 70 | frame mesh | 0 code / 15 prefab-or-asset refs | K, M |
| `SmoothVerticalScrollRect` | `ScrollRect` | 87 | eased wheel scroll | 0 code / 2 asset refs | K, M |
| `SafeAreaHelper` | MB | 50 | safe area; namespace `EmpireAtWar` | 0 code / 5 asset refs | K, M; fix namespace |
| `UiRejectBlink` | static | 25 | reject blink tween | 2 / Faction, SuperWeapon | K, M |
| `UiSfxMute` | MB | 8 | opt-out marker for click SFX | 1 (Audio) / **0 prefab refs** | K (documented feature; unused today) |
| `HeroCardPalette` | internal static | 30 | hero card colors | 2 / Faction, Reinforcement | K, M `Ui/Hud/Shared` (HUD-only) |

## Components/TeamColor (9 files, 414 lines) — unit rendering, not UI

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `UnitRenderStateComponent`, `IUnitRenderStateComponent` | MB + iface | 125 + 13 | per-renderer user value: team, highlight, hull damage, ion | 9–10 / BaseEntity, Ship, structures, UnitWreck, Player; T 10 | K, M `Battle/Entities/Shared/Rendering` |
| `UnitHighlight` | `[Flags]` enum | 13 | hover/selected/target bits | 3 / BaseEntity | K, M same |
| `UnitHullDamageSync`, `UnitIonStunSync` | plain | 35, 31 | health/ion → render state | 1 each (`EntityBindings`) | K, M same |
| `UnitOutlineRendererFeature` + `…RenderPass`, `UnitIonStunRendererFeature` + `…RenderPass` | URP feature/pass | 26 + 95, 26 + 50 | render passes | URP renderer assets | K, M `Platform/Graphics/Unit` (plan 21 confirms) |

## Entities/CoreGameUi (5 files, 675 lines)

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `CoreGameUi` | `BaseUi` | 194 | top/bottom HUD bar; hosts 3 sub-panels of other features | 12 (namespace inflates) | K, M `Ui/Hud/CoreGame`; dead params (F6) |
| `CoreGameUiController` | `UiController` | 422 | HUD bar + route registry + content layout + providers + tooltips + creates EndGame | 3 | S routes → `HudRoutes` (F7) |
| `ICoreGamePresenter` | iface | 15 | 5 view intents | 2 | K |
| `ICoreGameHudStatus` | iface | 10 | Faction/Reinforcement → HUD bar | 3 / Faction, Reinforcement | K; D `SetProductionStatus` (dead data) |
| `BattleOpponentLabels` | internal static | 34 | "Faction · Hard AI" text | 1 / **PauseMenu only** | M `Ui/Hud/Shared` |

## Entities/ShipUi (20 files, 1,948 lines)

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `ShipUiController` | `UiController` | 459 | selection cards: route, selection → model, abilities, targeting cancel, auto-power, groups, tooltips, destroy | composition | S tooltips (F8) |
| `ShipUi`, `ShipGroupUi` | `BaseUi` | 186, 188 | single card; group strip | ShipUiController; T 20 / 3 | K |
| `IShipUiPresenter` | iface | 22 | 6 intents | 3 | K |
| `ShipUiModel`, `IShipUiModelObserver` | `Model` + iface | 45 + 20 | selected type, pending ability casters | 2 / 5 | K; drop `IModelObserver` base; namespace `Models.ShipUi` → normalize |
| `ShipUiData` (`IShipIconProvider`) | `Data` | 26 + 13 | ship/squadron icons | 3 / 7 (ControlGroups, EndGame, Ship) | K; iface = boundary |
| `ShipUiEntry`, `ShipAutoPowerUiState` | struct | 24, 26 | group row data; auto-power toggle state + description text | 4 / 6 | K |
| `IAutoPowerToggleObserver` | iface | 10 | tutorial reads toggle | 3 / Tutorial | K (boundary) |
| `ShipSelectionGroupUi` | MB widget | 216 | one group card | 1 | K; > 200 lines (smell only) |
| `ShipAbilityBarUi`, `ShipAbilityButtonUi`, `ShipStateUi`, `ShipAutoPowerButtonUi`, `ShipDestroyMenuUi` | MB widgets | 102, 129, 120, 39, 49 | card parts | 1–2 | R suffix per naming rule (`…View`) |
| `ShipCardContextInput` | MB | 40 | right-click → destroy menu | 1 | K |
| `ShipUiTapTracker` | plain | 36 | double-tap; default clock `Time.unscaledTime` | 1 | K; inject `IUiClock` |
| `ShipDestroyFlow` | plain | 198 | destroy menu → confirm popup → `DestroyShipCommand`; **Mirror `NetworkClient`** | 2 | R `ShipDestroyConfirmation`; Mirror → `IMatchSession`/plan 17 port |

## Entities/EndGameUi (5 files, 314 lines)

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `EndGameUi` | `BaseUi` | 121 | result screen; outcome/mode text switches | 8 | K; text → controller (F9) |
| `EndGameUiController` | `UiController` | 76 | creates view in ctor; `new`-ed by CoreGame | 1 | K; register in DI (F7) |
| `IEndGamePresenter` | iface | 7 | `ReturnToMenu` | 2 | K |
| `EndGameLossCatalog` | class | 89 | loss → (name, icon, count); type special cases | 3 | K, M `Ui/Hud/EndGame` |
| `EndGameLossRow` | MB widget | 21 | one row | 1 | R `EndGameLossRowView` (rule) |

## Entities/MiniMap (28 files, 2,124 lines; namespaces `Entities.MiniMap`, `Models.MiniMap`, `Presenters.MiniMap`, `Views.MiniMap`)

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `MiniMapUi` | `BaseUi` | 323 | markers, alerts, input, fade, world↔map math | 6 / StructureIcons, CaptureSites | K; > 200 (input + 4 layers; one actor: HUD design) |
| `MiniMapUiController` | `UiController` | 263 | route, map load, camera mark, tooltips, input gate | 2 / StructureIcons reads `.View` | K; narrow `View` (F10) |
| `IMiniMapPresenter`, `IMiniMapInputObserver`, `IMiniMapTargetMarker` | iface | 10, 13, 12 | intents; tutorial/markers read input; hint marker | 2 / 4 / 2 | K (boundaries) |
| `IMiniMapOverlaySource` | iface | 11 | fog mask | 2; 1 impl, same feature | D candidate (C6) |
| `MiniMapData` (+ `IMiniMapModelObserver`) | `Data, IModel` | 96 | **runtime model inside a ScriptableObject** (cloned per battle) + icons | 13 | S `MiniMapModel` + `MiniMapData` (F10) |
| `MarkType` | enum | 24 | marker kinds incl. tactical marks by arithmetic | 15 / BaseEntity, MiningFacility, SceneContext | K, M; Battle stops naming it (F12) |
| `MiniMapMarker`, `MiniMapObstacle`, `MiniMapHazard`, `CameraMarkData`, `MiniMapAlertType` | plain / enum | 54, 26, 23, 20, 8 | model rows | 2–10 | K |
| `MiniMapMarkerCollection<T>` | plain | 42 | keyed marker set | 3 | K |
| `BaseMiniMapPresenter` | plain | 135 | station markers | composition | R `StationMiniMapMarks` |
| `CaptureSiteMiniMapPresenter` | plain | 101 | site markers | composition | R `CaptureSiteMiniMapMarks` |
| `ReinforcementZoneMiniMapPresenter` | plain | 80 | zone markers | composition | R `ReinforcementZoneMiniMapMarks` |
| `MiniMapUnitMarkerPresenter` | plain, **per entity** | 150 | unit marker + fog visibility | `EntityInstaller` | R `UnitMiniMapMarks`, rewrite battle-wide (F12) |
| `MiniMapAlertPresenter` | plain | 130 | combat pings (`Time.unscaledTime`) | composition | R `MiniMapAlerts`; `IUiClock` |
| `MiniMapFogMask` | plain | 111 | fog texture (`Time.deltaTime`) | composition | K |
| `MarkView`, `MiniMapAlertView`, `MiniMapTargetView`, `MiniMapMoveTargetView` | MB widgets | 113, 58, 24, 47 | marker/alert/target visuals | 1–3 | K (`View` = widget); R `MarkView` → `MiniMapMarkView` (optional) |
| `CameraFootprintView`, `MiniMapObstacleView`, `MiniMapHazardView` | `MaskableGraphic` | 73, 53, 114 | layer meshes | 1–2 | K |
| `IMiniMapPositionConvector` | iface | 10 | world → map for `MarkView` | 2; 1 impl, same feature | D candidate (C6) |

## Entities/Tooltip (25 files, 983 lines)

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `TooltipUi` | `BaseUi` | 87 | renders `TooltipContent` | 4 | K, M `Ui/Base/Tooltip` |
| `TooltipUiController` | `UiController` | 59 | model → view; unused cancel router | 1 | K, M |
| `TooltipHeaderView`, `TooltipStatRowView`, `TooltipRequirementRowView`, `TooltipMatchupRowView` | MB widgets | 29, 14, 17, 24 | rows | 1 each | K, M |
| `TooltipHoverSubscription` | plain | 30 | hover view ↔ requests | 23 / 15 features | K, M `Ui/Base/Tooltip` |
| `TooltipBindings` | static | 16 | key label text | 4 | K, M |
| `TooltipSettings` | `Data` | 20 | delay, offsets | 5 | K, M |
| `TooltipIconData`, `TooltipIconEntry` | `Data` + serializable | 36, 16 | icon key → sprite; runtime keys | 11 / 3 (Faction data) | K, M; `TooltipIconEntry` → `Core` `IconEntry` (plan 13) |
| `TooltipClock` | plain | 7 | `Time.unscaledDeltaTime` | 1 | R `UiClock` (F13) |
| `TooltipLifecyclePresenter` | plain | 18 | hide all when HUD hidden | composition | D: fold into `TooltipService.Tick` |
| `WorldTooltipPresenter` | plain | 121 | hover → entity/hardpoint/site/obstacle tooltip | composition | R `WorldTooltips`, M `Ui/Hud/UnitTooltips` |
| `EntityTooltipContent` | static | 31 | owner/order/modifier rows → `IEntityTooltipFacade` | 2 | K, M; absorbs 5 facades (F14) |
| `IEntityTooltipFacade` | facade iface | 11 | per-kind tooltip | 6 / 5 entity kinds | D (F14 option A) |
| `UnitTooltipContent`, `UnitStatRows`, `HealthTooltipStats`, `UnitMatchupResolver` | static | 62, 49, 19, 70 | unit tooltip format | 2–4 (incl. Ship, Squadron, structures facades) | K, M `Ui/Hud/UnitTooltips` |
| `UnitSheet`, `UnitSheetCatalog`, `IUnitSheetCatalog` | plain + iface | 33, 69, 9 | unit stats from data | 7 / 1 / 4 | K, M; iface D once facades leave Battle |
| `UnitRosterTooltips` | plain | 50 | roster unit tooltip | 5 / Faction, Reinforcement, ShipUi | K, M |
| `ShipAbilityTooltipContent` | static | 86 | switch over 8 settings types | 1 / ShipUi | K, M; see plan 11 open Q7 |

## Entities/BattleNotifications (4 files, 282 lines)

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `BattleNotificationUi` | `BaseUi` | 105 | card stack; subscribes feed observer | 3 | K, M `Ui/Hud/Notifications` |
| `BattleNotificationUiController` | `UiController` | 50 | creates view; ticks feed (`Time.unscaledDeltaTime`); battle state → feed | composition | K; `IUiClock` |
| `IBattleNotificationPresenter` | iface | 7 | `Dismiss` | 2 | K |
| `BattleNotificationCardView` | MB widget | 120 | one card + fade | 2 | K |

## Entities/Popups (9 files, 447 lines)

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `AcceptPopupUi`, `AcceptPopupUiController`, `IAcceptPopupPresenter` | `BaseUi` + `IPopupController` + iface | 69, 55, 9 | confirm popup | 2 / 1 / 2 | K, M `Ui/Base/Popups` |
| `PopupBlockerUi` | `BaseUi` | 8 | shared blocker | 2 | K, M `Ui/Base/Popups` |
| `SteamInvitePopupUi`, `SteamInvitePopupUiController` | `BaseUi` + ctrl | 17, 58 | Steam invite picker | Menu only | M `Ui/Menu/Online` |
| `PlanetSelectionPopupUi`, `PlanetSelectionPopupUiController`, `PlanetSelectionCardView` | `BaseUi` + ctrl + widget | 128, 58, 45 | planet picker; **static `GetPlanetName`** used by EndGame + Skirmish | 5 / Menu, EndGame | M `Ui/Menu/Skirmish`; names out (F15) |

## Entities/PerformanceOverlay (3 files, 172 lines)

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `PerformanceOverlayUi` | `BaseUi` | 62 | FPS/ping text | 3 | K, M `Ui/Hud/PerformanceOverlay` |
| `PerformanceOverlayUiController` | `UiController` | 65 | samples frames; unused cancel router | composition | K; `IUiClock` |
| `PerformanceOverlayModel` | plain | 45 | FPS window, ping | 3 | K; view takes concrete model (no observer) — acceptable inside feature (C6) |

## Services/Tooltip (17 files, 369 lines) — plain C#, stable

| Type | Kind | Lines | Consumers | Verdict |
|---|---|---|---|---|
| `ITooltipService`, `TooltipService` | iface + class | 11, 72 | 30 / composition | K, M `Ui/Base/Tooltip` |
| `TooltipModel`, `ITooltipModelObserver` | plain + iface | 48, 19 | 2 / 4 (Tutorial) | K, M |
| `TooltipContent`, `TooltipStat`, `TooltipIcon`, `TooltipRequirement` | content types | 50, 28, 12, 10 | 43 / 24 / 4 / 7 | K, M; `TooltipStat.Display` formats (color tag) — fine in Ui |
| `TooltipAnchor`, `TooltipAnchorKind`, `TooltipHandle`, `TooltipTiming` | structs/enum | 20, 4, 9, 11 | 34 / 5 / 4 / 2 | K, M |
| `ITooltipContentProvider`, `TooltipContentProvider`, `TooltipRequests` | iface + plain | 11, 19, 32 | 6 / 3 / 25 | K, M |
| `IWorldTooltipSource` | iface | 9 | 3 / CaptureSites | K (2 sources once sites move) |
| `ITooltipClock` | iface | 4 | 2 | R `IUiClock` |

## Services/BattleNotifications (14 files, 1,059 lines)

| Type | Kind | Lines | Purpose | Consumers | Verdict |
|---|---|---|---|---|---|
| `IBattleNotifications` | iface | 15 | post/hold a card | 15 / CaptureSites UI, ControlGroups, Faction UI, SuperWeapon UI, TacticalMarkers | K (Hud boundary) |
| `BattleNotificationFeed`, `IBattleNotificationFeedObserver`, `BattleNotification`, `BattleNotificationPriority` | UI model | 188, 11, 63, 12 | queue, grouping, mute, lifetimes | 2 / 2 / 3 / 18 | K, M `Ui/Hud/Notifications` |
| `ThreatNotifier` | notifier | 204 | 4 watches: structure attack/critical, own losses, enemy station level, enemy fleet sighted | composition | S (todo answers) |
| `EconomyNotifier` | notifier | 148 | production/research/station level cards; replicated path | 2 / **Networking** (`ClientPlayerEconomyFeedback`) | K, M; network port (F16) |
| `SuperWeaponNotifier` | notifier | 84 | incoming strike, weapon ready | composition | K; names from catalog |
| `MapNotifier` | notifier | 86 | zones gained/lost, hazard entered | composition | K |
| `CaptureSiteNotifier`, `SurvivalNotifier`, `GravityWellOrderNotifier`, `AbilityTargetingNotifier`, `BattleOutcomeNotifier` | notifiers | 65, 51, 52, 42, 38 | one source each | composition | K |

## Services/Popups (8 files, 234 lines) + Services/UiRouting (1 file, 32 lines)

| Type | Kind | Lines | Consumers | Verdict |
|---|---|---|---|---|
| `PopupService`, `IPopupService`, `IPopupController`, `PopupHandle` | core | 141, 9, 14, 9 | 1 / 6 / 5 / 12 | K, M `Ui/Base/Popups`; literal `LateDispose = 1` (plan 02) |
| `ConfirmPopupService`, `IConfirmPopupService`, `AcceptPopupContent`, `ConfirmPopupResult` | wrapper | 23, 10, 19, 9 | 1 / 9 / 11 / 12 | K, M |
| `ISkirmishUiRoute` file: `SkirmishUiRoutePosition`, `ISkirmishUiRoute`, `ISkirmishRouteNavigation` | enum + 2 iface in 1 file | 32 | 8 / CoreGame, Economy, Faction, MiniMap, Reinforcement, ShipUi, SuperWeapon | R `HudRoutePosition`, `IHudRoute`, `IHudRouteNavigation`; 3 files; M `Ui/Hud/CoreGame` |
