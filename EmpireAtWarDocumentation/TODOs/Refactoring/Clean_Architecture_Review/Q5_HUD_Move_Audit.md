---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - follow-up
  - HUD
---
# Q5 HUD Move Audit

Parent: [[TODOs/Refactoring/Clean_Architecture_Review]] → [[TODOs/Refactoring/Clean_Architecture_Review#HUD proposal audit (2026-12-02)|HUD proposal audit]]. Analysis only: no source, prefab or asset edits; no tests run. Source read 2026-12-02; `file:line` = `Assets/Scripts/…`.

## Summary

- **Audited: 156 types** that plans 04, 05, 08–14, 20 send to `Ui/…` (+ 6 mixed groups inside plan 19's own scope: minimap, tooltips, notifications).
- **Verdicts:** Stay 113 · Move to Ui 21 · Split 5 · Rename only 17.
  - Stay = owner and code unchanged. 67 of them are working screens/widgets (`XUi`, `XUiController`, row views); they relocate with the approved tree into `Ui/Hud/<Area>` with **no code change**. 46 are input, selection, placement or authority code that stays in its Battle feature.
  - Move to Ui = owner changes to Ui: 15 approved overlay types + `OrbitalConstructionCancellation`, `CaptureSiteTooltipSource`, `PlayerDisplayNames`, 3 tutorial anchor types.
- **Before → after:** ~150 types into 26 `Ui/Hud` folders → 21 owner moves + 84 unchanged screens (67 Stay + 17 Rename) into **11** `Ui/Hud` folders; **48 types kept out of Ui** (43 Stay + 5 split pieces that plans had sent there).
- Rule used: **P** presentation only · **I** input/interaction (pointer, hit test, click → order/selection/placement) · **G** gameplay rule, authority, geometry · **M** mixed. Default Stay; a move needs a concrete problem fixed.

### Five main corrections

1. **Battle markers stay in Battle.** Layer, projection, clustering and Burst job = one shared unit-presentation feature (not a `BaseUi`); picking members go to a Selection-owned interface. No `Ui/Hud/BattleMarkers`, no `ISquadronMarker` port (plans 05, 09, 10, 12). → Question 1.
2. **Reinforcement drag stays in Battle.** Drag = I (pointer → slots → `DeployReinforcementCommand`); facing, snapping, deploy keys and `SpawnAreaOverlay` grid snapping are G. Authority `Deploy` stays in Battle. Resolves plan 13's contradiction (`:223,:252` Battle vs `:259` "both sides in `Ui/Hud`"). Only the hazard tooltip (`ReinforcementService.cs:161–167`) crosses to Ui.
3. **`CaptureSiteBuildSelection` stays in Battle** (world click + `IsSelectable` + submit). Split it out of `CaptureSitesSystem` inside `Battle/Map/CaptureSites`; only the build screen and tooltip source are Ui (plan 14 F1 reversed in placement, kept as split).
4. **Order cursor, control-group assignment and tactical marker picking stay with Orders.** `OrderCursorService` mirrors click rules and calls `CanIssueAttackMove` (`OrderCursorService.cs:15,65`); `ControlGroupAssignmentFlow` is key input + assignment rules; `MarkerInputController` world picking (`:102–146`) splits out (plan 12 reversed for 3 of its moves).
5. **Hardpoint overlay moves as approved, its picking contract does not.** `IHardPointHoverObserver` → Orders (consumers `PlayerOrderInputHandler.cs:356`, `UnitHoverService.cs:57`); hit testing stays in the overlay because the hit area is the displayed marker.

## Verdict table

Columns: type(s) · class · deciding evidence · verdict · reason. "Tree" = screen relocates with the approved tree, code unchanged.

### Markers and selection (plans 05, 09, 10, 12)

| Type(s) | Cls | Evidence | Verdict | Reason |
|---|---|---|---|---|
| `BattleMarkerLayer` | P | scene MonoBehaviour, own `Canvas` (`BattleMarkerLayer.cs:13,54`); schedules grouping job (`:191`) | Stay (Battle, Q1) | not a `BaseUi`; units register into it |
| `BattleMarker` | M | draw `Display` sets `ScreenRect` (`BattleMarker.cs:169–201`); hit methods `:209–213` | Stay; hit methods → `SelectionQuery` | picking rule belongs to Selection |
| `BattleMarkerProjection` | P | `Draw`, hull obstacles, cluster placement (`:55–112`) | Stay | placement + drawing |
| `IBattleMarker` | M | read members `EntityId, IsShown, ScreenRect, DrawOrder` + `PlayAttackMark` + 2 hit methods (`IBattleMarker.cs`) | **Split** | picking part → Selection `ISelectableMarker` |
| `IBattleMarkerLayer` | M | `Markers` read by `SelectionQuery.cs:87,117,333` and feedback; rest = registration | **Split** | `Markers` → Selection `ISelectableMarkers` |
| `IBattleHull` | P | crowding input only (`BattleMarkerProjection.cs:70–95`) | Stay | — |
| `SquadronIconGrouping`, `SquadronGroupingJob`, `SquadronClusterPlacement`, `…State`, `…Layout`, `SquadronMarkerAnchor`, `ScreenSpring`, `SquadronFrameMeshEffect` (8) | P | `[BurstCompile] IJob` (`SquadronGroupingJob.cs:15–16`) | Stay | CPU rule: job untouched |
| `SquadronIconComponent` | P | `MonoComponent` on squadron prefab; visibility = friendly ∨ (¬cloak ∧ ¬fog ∧ vision) (`:95–100`); `Squadron.cs:301` calls `AdvanceAnchor` | Stay (Squadrons) | unit visual = entity component |
| `ShipBattleMarker` | P | per-ship registrar (`:154–166`) | Stay (Ships) | unit visual |
| `ShipHullObstacle` | P | registers hull box; geometry from `ShipSpawnClearance.GetLocalHullBounds` (`:90`) | Stay (Ships) | geometry owner = ShipSpawning (G) |
| `StationHullObstacle` | P | hull = `BoxCollider` (`:27–28`) | Stay (SpaceStation) | same |
| `MarqueeSelectionPresenter` + `IMarqueeSelectionPresenter` | I | drag gestures → rectangle → `Completed` (`:37–94`); `SelectionService.cs:79,334` consumes | **Rename only** → `MarqueeDragInput` | non-UI class named Presenter |
| `MarqueeSelectionView` + `IMarqueeSelectionView` | P | IMGUI box (`:33–58`) | Stay | 61 lines; moving it makes the input class name Ui |
| `MarqueeSelectionModel` (+ `MarqueeRectangle`, `MarqueePoint`) | I/G | drag state; rectangle = selection query vocabulary (`IBattleMarker.OverlapsMarquee`, `SelectionQuery:333`) | Stay (Selection) | — |

### Reinforcement and production (plans 05, 13)

| Type(s) | Cls | Evidence | Verdict | Reason |
|---|---|---|---|---|
| `SpawnAreaOverlay` | M | texture draw (`:180–232`) P; `GetPlacementPosition` snap (`:153–159`), `GetPlacementSpacing` (`:170`) G | Stay (Reinforcement) | snapping decides submitted slots |
| `ISpawnAreaOverlay` | M | consumer `ReinforcementService.cs:45,80` only | Stay | — |
| `ReinforcementService` → proposed `ReinforcementDragPlacement` | M | see member table | **Split inside Battle** (optional) | 2 actors (local drag, authority); neither is Ui |
| `ReinforcementFacing`, `IReinforcementDeployInput`, `ReinforcementDeployInput` | I/G | cursor → yaw (`ReinforcementService.cs:385`); Shift/RMB/Q/E/R keys | Stay | input + placement rule |
| `ReinforcementUi`, `ReinforcementUiController`, `IReinforcementPresenter`, `IReinforcementPanelObserver`, `SpawnShipUi`, `IReinforcementVisitor`, `ISpawnShipUi` (7) | P | `BaseUi`/`UiController`; card drag starts `TrySpawnReinforcement` | Stay (tree) | working screen |
| `FactionUi`, `FactionUiController`, `IFactionPresenter` | M | `FactionUiController.cs:155–161` unlock rule only in presenter (G) | **Rename only** → `ProductionUi*` (approved) | rule → `ProductionModel` is plan 13 F6 behaviour wave, not a move |
| `FactionUnitUi`, `FactionTypeFilterButton`, `FactionProductionMenus`, `IFactionProductionMenusProvider`, `ResearchBuffIcon`, `ResearchTooltipContent`, `ShipBuildUi`, `ShipBuildUiController`, `IShipBuildPresenter`, `IBuildQueueCancelObserver`, `BuildPipelineView`, `PipelineView`, `LargeResearchTiles` (13) | P | widgets + queue screen; `ShipBuildUiController` submits commands from buttons | Stay (tree) | — |
| new `ProductionTooltips`, `ProductionTutorialMarks` | P | marks pick "first shown in panel order" (`FactionUi.cs:507–578`) | Stay (no extraction) | needs view order; optional in-folder split for the 588-line view |
| `EconomyUi`, `EconomyUiController` | P | credits + income tooltip | Stay (tree) | — |
| `HeroUi`, `HeroIconUi`, `HeroUiController`, `IHeroPresenter`, `HeroCardPalette` (5) | P | click → select/focus hero (UI button) | Stay (tree) | — |

### Capture sites (plan 14)

| Type(s) | Cls | Evidence | Verdict | Reason |
|---|---|---|---|---|
| `CaptureSiteBuildUi`, `CaptureSiteBuildUiController`, `ICaptureSiteBuildPresenter`, `SiteFacilityOptionView` (4) | P | click-outside closes panel (`CaptureSiteBuildUiController.cs:77–78`) = UI dismissal | Stay (tree) | — |
| `CaptureSiteTooltipSource` | P | formats content (`:39–53`); picking via `CaptureSitePointerQuery` (Battle) | **Move to Ui** | removes Battle → `Services.Tooltip`; registration `CaptureSitesModule.cs:34` |
| `ICaptureSiteBuildSelection` | M | `SelectionScreenPosition` (`CaptureSitesSystem.cs:78`) P; rest I/G | Stay (Battle) | consumers build UI + Tutorial |
| proposed `CaptureSiteBuildSelection` | I/G | `HandleWorldClicked` ray pick + `IsSelectable` (`:299–309`), `BuildSelected` submit (`:323–328`), cancel focus (`:288,308,319`) | **Split inside Battle** | `CaptureSitesSystem` has 7 groups (plan 14 F1); none is Ui |

### Control groups and super weapons (plans 11, 12)

| Type(s) | Cls | Evidence | Verdict | Reason |
|---|---|---|---|---|
| `ControlGroupAssignmentFlow` | M | see member table | Stay (Orders) | key input + assignment rules → Question 2 |
| `ControlGroupUi`, `ControlGroupUiController`, `ControlGroupSlotView`, `ControlGroupIconSelector`, `ControlGroupIconPriority` (5) | P | preview strip | Stay (tree) | — |
| `SuperWeaponPresenter` | M→P | `UiController`; validity read from Battle `CanTarget` (`:291`); submits `Fire`/`Purchase` (`:281,299`) | **Rename only** → `SuperWeaponUiController` | rules stay in Battle already |
| `SuperWeaponsView`, `ISuperWeaponsView`, `ISuperWeaponsViewProvider`, `SuperWeaponButton` (4) | P | child panel, not `BaseUi` | Stay (keep `View`) | plan 11 `…Ui` rename contradicts plan 19 suffix rule |
| new `SuperWeaponTooltipContent` | P | names switch `SuperWeaponPresenter.cs:217–222` | Stay (no split) | use `SuperWeaponCatalog` `DisplayName` (data exists) |
| `OrbitalConstructionCancellation` | P | confirm popup → `CancelPurchaseCommand` (`:56–84`); callers only `ShipBuildUiController`, `SuperWeaponPresenter` | **Move to Ui** | only UI callers; removes Battle → Popups; `HumanPlayerScope.cs:95` |

### Minimap (plan 19 scope)

| Type(s) | Cls | Evidence | Verdict | Reason |
|---|---|---|---|---|
| 28 MiniMap types | P | screen, marks, fog mask reads Vision | Stay (tree) | already UI |
| `MiniMapData` | M | runtime markers inside a `Data` asset cloned per battle (plan 19 F10) | Split (plan 19, kept) | real state in an asset |
| `MiniMapUnitMarkerPresenter` | P | per-entity, registered by `EntityInstaller.cs:25`; visibility from vision/cloak/footprints | Split → battle-wide (plan 19, kept) | plan 19 risk answered: respawn re-adds (`Entity.cs:78,80` → `EntityMediator.cs:42`) |
| `MiniMapMarkerPresenter` (tactical) | P | marks from tactical service | **Rename only** → `MiniMapTacticalMarks` | non-UI Presenter name |

### Tooltips (plan 19 scope)

| Type(s) | Cls | Evidence | Verdict | Reason |
|---|---|---|---|---|
| `Services/Tooltip` (17) | P | generic core | Stay (tree → `Ui/Base/Tooltip`) | — |
| `UnitMatchupResolver` | P | reads `MatchupRules` (Battle data, also AI) → icons | Stay | no rule owned |
| `UnitSheetCatalog` | P | derives regen/s, squadron totals for display (`:41–51`) | Stay | display formula only |
| 5 `*TooltipFacade` | P | pure formatting in Battle (`ShipTooltipFacade.cs:25–31`) | plan 19 Q4 (A = delete) | confirms P; no new finding |

### Notifications (plan 19 scope)

| Type(s) | Cls | Evidence | Verdict | Reason |
|---|---|---|---|---|
| `Services/BattleNotifications` (14) + 4 UI | P | when/what to tell; fog checks read Vision | Stay (tree → `Ui/Hud/Notifications`) | presentation policy |
| `GravityWellOrderNotifier` | M | copies `ShipOrderRunner` refusal list (`:47–48`) | fix, no move | Orders exposes `IsMovement()` |
| "high value unit" | P | `ThreatNotifier.cs:138` = `MapNotifier.cs:72` (plan 19 cited `:304`) | one helper | duplicate |
| "enemy fleet approaching" 20 s | P | `ThreatNotifier.cs:25` and `FactionAnnouncementService.cs:32,275` (audio), both `Time.unscaledTime` | **new finding** | same quiet period twice (text + voice) |

### Overlays (plans 08, 10)

| Type(s) | Cls | Evidence | Verdict | Reason |
|---|---|---|---|---|
| `HealthOverlayPresenter`, `HealthOverlayView`, `IHealthOverlayView` | P | hover via `ISelectionQuery.TryFindAt` (`:99–107`), positions bar (`:58–97`) | **Move to Ui** + rename (approved) | battle-wide HUD registered in `SkirmishServiceRegistrations.cs:74`, not a Health component |
| `HardPointOverlayPresenter` | M | see member table | **Move to Ui** + rename | approved; picking result exposed via Orders port |
| `HardPointOverlayModel` | M | presentation state + implements `IHardPointHoverObserver` (`:46–62`) | **Move to Ui** | hit area = displayed marker |
| `HardPointOverlayView`, `IHardPointOverlayView`, `HardPointOverlayData`, `…Entry`, `HardPointMarkerData`, `…Layout`, `HardPointMarkerView`, `HardPointIconImage`, `HardPointTargetRing`, `IHardPointOverlayLayout` (10) | P | widgets; view built in code (`SkirmishScope.cs:186–188`) | **Move to Ui** | — |
| `IHardPointHoverObserver` | I | consumers `PlayerOrderInputHandler.cs:356`, `UnitHoverService.cs:57` | Stay → Orders (plan 08) | picking contract follows consumer |
| `StructureStatusIcon*` (7) | P | world + minimap icons; already UI | **Rename only** → `SiteStatusIcon*` (approved) | — |

### Orders feedback and cursor (plan 12)

| Type(s) | Cls | Evidence | Verdict | Reason |
|---|---|---|---|---|
| `UnitOrderFeedbackUi`, `UnitOrderFeedbackUiController` | P | reads order events; marker lookup (`:120–131`); `PlayAttackMark` (`:155,161`) | Stay (tree) | — |
| `OrderCursorService`, `IOrderCursorService`, `OrderCursor` | G/I | "mirrors what `PlayerOrderInputHandler` does" (`:15`); `CanIssueAttackMove` (`:65`); reserve preview state (`:48–50`) | **Stay (Orders)** | click rules must stay beside the click handler |
| `UnitActionsPresenter` | P | `UiController` for action panel | **Rename only** → `UnitActionsUiController` | — |
| `UnitActionsView`, `IUnitActionsView`, `IUnitActionsViewProvider`, `UnitActionButton` | P | child panel of `CoreGameUi`, not `BaseUi` | Stay (keep `View`) | plan 12 `…Ui` rename contradicts suffix rule |
| `UnitActionId`, `UnitActionTargetingModel` | G | order vocabulary, wire byte (plan 12 F2) | Stay → Orders (plan 12) | already out of Ui |
| `FocusFireCounterUi`, `…UiController` | P | label | Stay (tree) | — |
| `MarkerInputController` | M | see member table | **Split** | world pick → Battle `TacticalMarkerTargetPicker` |
| `MarkerRadialUi`, `MarkerRadialModel`, `WorldMarkerController`, `WorldMarkerView` | P | radial + world mark pool | Stay (tree) | — |
| Cinematic camera (14) | G | user decision | Stay (camera feature) | decided; HUD button triggers it |

### Menu and flow HUDs (plans 04, 20)

| Type(s) | Cls | Evidence | Verdict | Reason |
|---|---|---|---|---|
| `PauseMenuRouteUiController` | P | screen controller; pause routing is plan 04 "investigate pause" | **Rename only** → `PauseMenuUiController` | routing unchanged |
| `PauseMenuUi`, `IPauseMenuPresenter`, `IPauseMenuRoute`, `SimulationHudUi*` (3), `SurvivalHudUi*` (3), `BattleDuration`, `FadeUi`, `FadeUiController` (12) | P | `BaseUi`/`UiController`; `BattleDuration` = `H:MM:SS` | Stay (tree) | — |
| `TutorialAnchor`, `TutorialAnchorId`, `TutorialAnchorTracker` | P | HUD views mark anchors; Tutorial observes HUD (plan 20 F13 cycle) | **Move to Ui/Base/Anchors** (plan 20) | removes Hud ↔ Tutorial cycle; class names, GUIDs, enum values kept |
| `PlayerDisplayNames` | P | names `OnlineMatchService` (`:10`); consumers all Ui after dead path deletion | **Move to Ui/Hud/Shared** | removes Battle → Networking; `SkirmishScope.cs:192`; test `CaptureSiteTests` |

### Working screens: real deviations only

- `FactionUiController.cs:155–161`: unlock rule exists only in the presenter; authority never checks it (plan 13 F6). Behaviour wave.
- `GravityWellOrderNotifier.cs:47–48`: copied Orders rule (above).
- `SuperWeaponPresenter.cs:217–222` + `SuperWeaponNotifier` switch: weapon names duplicated; catalog data exists.
- 20 s fleet quiet period duplicated in notifier and audio (above).
- `CaptureSiteBuildUiController.cs:36` null cancel router; `CoreGameUiController` `new EndGameUiController` (plan 19 F4, F7).
- Doc: `Rules/UI_CODE_BUILD_GUIDE:54` still says colocate screens under `Entities/<Feature>/` → update in phase 8.
- All other screens: no concrete problem → no change.

## Mixed types by member

### `IBattleMarker` / `IBattleMarkerLayer` / `BattleMarker`

| Member | Cls | Owner |
|---|---|---|
| `Markers`, `EntityId`, `IsSquadron`, `IsShown`, `ScreenRect`, `DrawOrder` (read) | I contract | Selection: `ISelectableMarkers { IReadOnlyList<ISelectableMarker> Markers }` |
| `ContainsScreenPoint`, `OverlapsMarquee` (`BattleMarker.cs:209–213`) | I rule | `SelectionQuery` (rect math on `ScreenRect`) |
| `CreateShipMarker`, `Attach`, `Register/Unregister`, `InvalidateMembership`, `RegisterHull/UnregisterHull`, `PlayAttackMark`, `Display`, `Hide` | P | marker feature |
- Keep displayed-rect semantics pinned by `SelectionQueryTests.cs:239` (displaced rect, concealed) and `:288` (ship over squadron priority).
- `UnitOrderFeedbackUiController` keeps `IBattleMarkerLayer` (uses `PlayAttackMark`).

### `ReinforcementService`

| Member | Cls | Owner |
|---|---|---|
| `TrySpawnReinforcement` (`:196`), `LateTick` preview (`:139–160`), `Interrupt` drop + submit (`:274–320`), pin, `UpdateFacing` (`:385`), `TryCancel` | I | Battle `ReinforcementDragPlacement` |
| hazard tooltip (`:161–167`) | P | Ui: `ReinforcementUiController` shows it from an exposed `BlockingHazard` |
| `Deploy` revalidates every slot, consumes only spawned (`:326–368`), `Add` (`:170`), reserve lookup, `CapacityRejected`/`PlacementRejected` | G | Battle `ReinforcementDeployment` |
- `OrderCursorService.cs:48–50` reads `IsTrySpawning`/`CanDeployPreview` from `ReinforcementModel` → keep these on the model or expose them from the drag class.

### `CaptureSitesSystem` (build selection part)

| Member | Cls | Owner |
|---|---|---|
| `HandleWorldClicked` (`:299–309`), `IsSelectable`, auto-clear (`:264`), `BuildSelected` (`:323–328`), `TryCancel` (`:288`) | I/G | Battle `CaptureSiteBuildSelection` |
| `CanAfford` (`:79`) | G read | Battle |
| `SelectionScreenPosition` (`:78`) | P | optional: `CaptureSiteBuildUiController` computes it from `SelectedSite.FacilityPosition` |
| `TryStartConstruction` (`:330+`) | G | `CaptureSitesSystem` |

### `ControlGroupAssignmentFlow`

| Member | Cls | Owner |
|---|---|---|
| `HandleSlot` (`:59–106`): key slot, battle-state gate, recall vs assign | I/G | Orders/ControlGroups |
| `Complete`, `Commit`, removed-candidate rule (`:108–139,162–165`) | G | Orders/ControlGroups |
| `ShowAccept` popup (`:97–99`), `Notify` text (`:68,76,132,137,159–160`) | P | Ui contracts (Question 2) |

### `MarkerInputController`

| Member | Cls | Owner |
|---|---|---|
| `TryPick` (`:102–123`), `SnapMiniMap` vision-gated snap (`:125–146`) | I | Battle `TacticalMarkerTargetPicker` (returns point + target id) |
| `Tick` hold timing, radial open/select (`:73–98`), `HandleCancel` (`:147`) | P/UI input | `MarkerRadialUiController` |
| `PlaceMarkerCommand` submit (`:99`) | UI command | controller (button-like submit) |

### `HardPointOverlayPresenter` / `HardPointOverlayModel`

| Member | Cls | Owner |
|---|---|---|
| `UpdateInspection` (`:105–138`), `FindMarkerAt` (`:307`), `IsSameHeightOverlap` (`:321`) | I on displayed markers | overlay (Ui) |
| `TryGetHovered`, `TryGetAttackTarget` cycling (`Model:46–62`) | I contract | interface → Orders; impl stays in model |
| `Render`, fading, layout, `TryGetMarkerTop` (`:140–306`) | P | overlay |
| `HandleOrderIssued` (`:364`), `IsTargetStillValid` (`:341`) | P | overlay (highlight state) |

### `HealthOverlayPresenter`

| Member | Cls | Owner |
|---|---|---|
| `GetHoveredEntity` (`:99–107`) | reads Selection query, owns no rule | overlay |
| `Tick` positioning, `SetTarget`, `UpdateValues` | P | overlay |

### `SpawnAreaOverlay`

| Member | Cls | Owner |
|---|---|---|
| `Redraw` texture, `Show`/`Hide` renderer | P | Reinforcement (stays with snap) |
| `GetPlacementPosition`, `GetPlacementSpacing`, grid build from vision/blockers/reachability | G | Reinforcement |

## Battle → Ui references

| File | Names | Smallest fix (no logic into Ui) |
|---|---|---|
| `EntityInstaller.cs`, `DynamicEntityInstaller.cs`, `MiningFacilityInstaller.cs` | minimap presenter, `MarkType` | battle-wide `UnitMiniMapMarks` (plan 19); behaviour wave |
| 5 `*TooltipFacade.cs` | tooltip types | plan 19 option A (delete; Ui builds from facades) |
| `CaptureSite.cs`, `CaptureSiteComponent.cs`, `ICaptureSiteComponent.cs` | tooltip trigger | delete dead path (plan 14 F2) |
| `CaptureSitesSystem.cs` | `IUiCancelRouter/Handler`, `ITooltipService` | tooltip/name forward goes with dead path; cancel: see last row |
| `CaptureSiteTooltipSource.cs` | `IWorldTooltipSource`, `TooltipContent` | Move to Ui |
| `ReinforcementService.cs` | cancel router, tooltip types | hazard tooltip → `ReinforcementUiController`; cancel: last row |
| `FactionData.cs`, `StationLevelData.cs` | `TooltipIconEntry` | `Core` `IconEntry` (plan 13) |
| `UnitHoverService.cs`, `MarqueeSelectionPresenter.cs` | `IHudVisibilityObserver` | interface → `Core` (plan 19) |
| `Components/Health/Overlays/*` | `IHudVisibilityObserver` | files move to Ui (approved) |
| `ControlGroupAssignmentFlow.cs` | `IConfirmPopupService`, `IBattleNotifications` | Question 2 (recommend listed exception) |
| `OrbitalConstructionCancellation.cs` | `IConfirmPopupService` | Move to Ui |
| `SelectionQuery`, `ShipBattleMarker`, `ShipHullObstacle`, `StationHullObstacle`, `SpaceStation` | marker types | 0 edges if markers stay in Battle (Q1 B); Selection gets its own read interface |
| `ClientPlayerEconomyFeedback.cs` (Platform) | `EconomyNotifier` | Economy-owned event (plan 19 F16) |
| cancel focus (2 files above) | `IUiCancelRouter`, `IUiCancelHandler` | move the 2 interface declarations next to `ICancelInput` (`Platform/Input`); `UiCancelRouter` impl stays `Ui/Base`. Alternative: listed exception |

- Result: 27 files → 1 listed exception (`ControlGroupAssignmentFlow`) if Q1 = B and Q2 = A; 0 with Q2 = B.

## Resulting Ui folders

| Folder | Contents |
|---|---|
| `Ui/Base` (+ `Navigation`, `Popups`, `Tooltip`, `Widgets`, `Fade`, `Anchors`) | as plan 19; anchors per plan 20 |
| `Ui/Hud/CoreGame` | HUD bar, routes |
| `Ui/Hud/ShipSelection` | `Entities/ShipUi` |
| `Ui/Hud/Map` | MiniMap, `SiteStatusIcon*`, capture-site build panel + `CaptureSiteTooltipSource` |
| `Ui/Hud/UnitOverlays` | health + hardpoint overlays |
| `Ui/Hud/Orders` | unit actions, order feedback, control-group strip, focus fire counter, marker radial + world marks |
| `Ui/Hud/Economy` | production, build queue, super weapon screen + `OrbitalConstructionCancellation`, credits, reinforcement panel, heroes, `HeroCardPalette` |
| `Ui/Hud/Flow` | end game, pause menu, simulation/survival HUD, `BattleDuration` |
| `Ui/Hud/Notifications` | feed + notifiers |
| `Ui/Hud/UnitTooltips` | unit tooltip content |
| `Ui/Hud/PerformanceOverlay` | 3 types |
| `Ui/Hud/Shared` | `BattleOpponentLabels`, `PlayerDisplayNames` |
- 26 → **11** `Ui/Hud` folders. Grouping follows the review modules (12, 13, 14, 04) so one module's HUD changes stay in one folder.
- Prefab impact for all Stay/Move: Unity-aware moves keep `.meta` GUIDs; serialized field names unchanged.
- Addressables: only `FactionUi → ProductionUi` changes a key (`BattleAssetPreload.cs:40` + `AssetGroups/Ui.asset` address). Renamed controllers, `View` widgets and overlays are not loaded by type name.

### Impact of Move and Split items

| Item | Problem fixed | Registration | Tests |
|---|---|---|---|
| Health/hardpoint overlays | HUD filed as Health component | `SkirmishServiceRegistrations.cs:74`, `SkirmishScope.cs:184–190` (type names only; GameObject built in code) | `HardPointOverlayPresenterTests`, `PlayerOrderInputHandlerTests`, `UnitHoverServiceTests` |
| `OrbitalConstructionCancellation` | Battle → Popups; only UI callers | `HumanPlayerScope.cs:95` | `SuperWeaponTests` |
| `CaptureSiteTooltipSource` | Battle → Tooltip | `CaptureSitesModule.cs:34` | `CaptureSiteTests` |
| `PlayerDisplayNames` | Battle → Networking | `SkirmishScope.cs:192` | `CaptureSiteTests` |
| Tutorial anchors | Hud ↔ Tutorial cycle | none (MonoBehaviour on 13 prefabs) | none found by name grep |
| Marker interfaces split | Selection named Squadrons icon types | layer also `.As<ISelectableMarkers>()` | `SelectionQueryTests`, `BattleMarkerProjectionTests` |
| `TacticalMarkerTargetPicker` | world pick inside a `UiController` | `SkirmishScope.cs:278` + picker | `PointerGesturesTests` |
| Reinforcement split | 454 lines, 2 actors | player scope | `ReinforcementInteractionTests`, `PlayerCoreInstallerTests`, `RealEntityCompositionTests` |
| `CaptureSiteBuildSelection` split | 7-group scene MonoBehaviour | `CaptureSitesModule` | `CaptureSiteBuildUiTests`, `CaptureSiteTests` |

## Questions for the user

### 1. Battle marker layer home

**Today**
- `BattleMarkerLayer` is a scene MonoBehaviour with its own `Canvas` (`BattleMarkerLayer.cs:13,54`), filed under `Components/Squadron/Icon`; it draws ship and squadron markers.
- Units register into it: `ShipBattleMarker.cs:159`, `SquadronIconComponent.cs:50` (on the squadron prefab), `ShipHullObstacle.cs:92`, `StationHullObstacle.cs:34`; `Squadron.cs:301` moves the anchor.
- Selection clicks and box-selects on the displayed marker rectangles (`SelectionQuery.cs:87–138,333–338`).
- Clustering runs a Burst job (`SquadronGroupingJob.cs:15–16`).

**Why it matters**
- In `Ui/Hud`, 5 Battle files would name Ui; plans 09/12 add 3 ports (`ISquadronMarker`, Battle-owned layer port, `ISelectableMarkers`).
- In Battle, nothing crosses; Selection still gets its own read interface.

**Options**
- **A — keep in `Components/Squadron/Icon`.** Benefit: 0 changes. Cost: ships, stations and Selection keep importing a Squadrons namespace. Move only.
- **B — `Battle/Entities/Shared/Markers`; Selection owns `ISelectableMarkers`/`ISelectableMarker`; hit math moves into `SelectionQuery`.** Benefit: correct owner, 0 Battle → Ui edges, 0 new ports for units. Cost: namespace move of a Burst type (check `[BurstCompile]` discovery), 2 interfaces. Risk: low. Move only.
- **C — `Ui/Hud/BattleMarkers` + 3 Battle-owned ports (plans 09, 12).** Benefit: all screen-space drawing under `Ui`. Cost: 3 ports, prefab component (`SquadronIconComponent`) driven through a port, `Squadron` calls Ui via interface. Risk: medium. Move only, more types.

**Recommendation:** B.

**Decision needed:** Keep the marker layer in Battle as shared unit presentation (B)?

### 2. Control-group "Replace squad?" popup

**Today**
- `ControlGroupAssignmentFlow` turns Ctrl+digit into recall/assign (`:59–106`) and applies the assignment rules (`:108–139`).
- It opens a confirm popup (`:97–99`) and posts 5 player messages (`:68,76,132,137`) through Ui contracts.
- After `OrbitalConstructionCancellation` moves, it is the only Battle file naming Popups and Notifications.

**Why it matters:** moving the class to Ui (plan 12) would put key input and assignment rules in Ui — the pattern you rejected. Leaving it keeps one exception in the dependency test.

**Options**
- **A — keep as is; list it as a dependency-test exception.** Benefit: 0 code change. Cost: 1 permanent exception. Move only.
- **B — Battle-owned `IControlGroupPrompts { ConfirmReplace(slot, oldCount, newCount, Action<bool>), Report(slot, reason) }`, implemented by `ControlGroupUiController`; message text moves to Ui.** Benefit: 0 exceptions; text with other HUD copy. Cost: +1 interface, ~40 lines moved; version/lock handling stays in Battle. Risk: async callback order must match today (`ControlGroupAssignmentFlowTests`). Behaviour change risk small.
- **C — move the class to `Ui/Hud` (plan 12).** Rejected premise; listed for completeness.

**Recommendation:** A now; B only if the exception list must reach zero.

**Decision needed:** Accept `ControlGroupAssignmentFlow` → popup/notifications as a listed exception?

## Still unknown

- Burst discovery after a namespace move of `SquadronGroupingJob` (Q1 B/C) — needs a compile check.
- `IHealthTooltipObserver` reachable from `IEntity` without a new facade (plan 19 tooltip option A) — not traced.
- `TryGetAttackTarget` cycling is an order-targeting rule inside the Ui-side model; kept there because it uses the displayed overlap set. Move to Orders only if a second consumer appears.
- Overlay rename to `*UiController`: they do not derive `UiController` and have no prefab; rename only, no base-class change — confirm the name is still wanted.
- Whether `DeployReinforcementCommand` should also re-snap positions on the host; today snapping is local (`SpawnAreaOverlay.cs:153–159`), the host checks validity only (`ReinforcementService.cs:347`).
- Prefab GUID and serialized-field checks not run (no Unity Editor); tutorial-anchor tests not found by name grep.
- Reusable guidance: none extracted yet; the P/I/G rule and "picking contract follows its consumer" belong in `AGENTS.md` Architecture table in phase 8.
