---
category: Refactoring
status: review
created: 2026-12-02
tags:
  - clean-architecture
  - module-review
---
# 12 Orders, Input, Selection, Camera — module review

Parent: [[TODOs/Refactoring/Clean_Architecture_Review]]. Analysis only; no source edits, no tests run. Inventory: [[TODOs/Refactoring/Clean_Architecture_Review/12_Orders_Input_Selection - Inventory]].

## Scope

- `Services/UnitOrders`, `PlayerCommands`, `Input`, `Selection`, `Camera`, `ControlGroups`, `TacticalMarkers`.
- `Components/Selection`, `Entities/UnitActions`, `UnitOrderFeedback`, `ControlGroups`, `CinematicCamera`, `FocusFireCounter`, `TacticalMarkers`.
- 155 files, 163 types, 10,676 lines + `GameInputActions.cs` 2,402 (generated; excluded).

## First-pass leads (verdicts)

| Lead | Verdict | Evidence |
|---|---|---|
| Chain is one-way `Input → PlayerCommands → UnitOrders → facades` | **Refuted** | back-edges: `PointerGestures` (Input) → `UnitActionTargetingModel`, `SuperWeaponTargetingModel`, `IShipAbilityTargeting`; `UnitOrderService`/`UnitOrderCommand` → `Entities/UnitActions.UnitActionId` (UI folder); `SelectionService` → `Components/Selection/Marquee` → `Ui.Base` (F1–F5) |
| `GameInputActions` generated, exclude | **Confirmed** | 2,402 lines; 10 prod readers, all in `Services/Input`, `Camera/CameraInput`, `Selection/SelectionInput`, `UnitOrders/UnitOrderInput` |
| Big files 708 / 492 / 416 / 381 | **Confirmed** | 707, 491, 415, 381 (`wc -l`) |
| Commands are plain data (D3) | **Confirmed** | all 9 command structs: ids, primitives, enums, `Vector3`, arrays. Exceptions: static factories taking live objects (`Create(IEntity…)`, `From(UnitRequest)`) — conversion helpers, not state |
| `Entities/UnitActions` old MVC triplet | **Confirmed** | namespaces `.Ui`, `.Controller`, `.Model`; `UnitActionsPresenter : UiController` |
| `CinematicCameraPresenter` non-UI presenter | **Confirmed** | `: UiController`, creates no UI; uses base only for Escape focus and `UiService.SetHudVisible` |
| `MarqueeSelectionPresenter` presenter in Components | **Confirmed** | + `View` (IMGUI) + `Model` in `Components/Selection/Marquee` |
| `UiCancelRouter` (base) → `Services/Input` | **Confirmed** | `BaseSystem/Ui/UiCancelRouter.cs:3,13` uses `ICancelInput` |
| Markers ↔ Enemy AI both ways | **Confirmed, changed** | not markers ↔ AI but **AI code living in markers**: `AllyAiMarkerSource/Emitter/Objective` import `Services.Enemy` + `Entities.EnemyFaction`; AI uses concrete `AllyAiMarkerSource` (`is` casts ×3) and builds fake `TacticalMarker`s (F9) |
| No stances; idle units never self-move | **Confirmed respected** | no stance type in scope; no order issued from idle in scope |

## Command chain

Hops: class → interface → data. `[N]` = only online.

### (a) Human move / attack

1. Device → `GameInputActions.Battle.Command` → `PointerGestures.Tick` (`IPointerGestures.WorldCommandPressed/WorldCommanded`, `Vector2` screen, `CommandClickCount`). Armed-mode left-click cancel also decided here.
2. → `PlayerOrderInputHandler.HandleCommand` (`IPlayerOrderInputHandler`): reads `ISelectionService.PlayerSelectionContext` (live `IEntity` list), `ISelectionQuery.TryFindAt/CollectAt` (marker/hull pick), `IHardPointHoverObserver`, `UnitActionTargetingModel.Pending`, `ICameraService.GetWorldPoint`, capture-site/area snaps.
3. → `IPlayerUnitOrders` (`PlayerUnitOrders`): `IssueMove/IssueAttack/...` (live entities) → `UnitOrderCommand.Create` (ids, `UnitActionId`, `Vector3`, `MovePace`).
4. → `IPlayerCommandSink.Submit(UnitOrderCommand)`:
   - offline / host: `AuthorityCommandSink` (resolve ids via `IEntityLocator`, keep `Owner == Issuer`).
   - `[N]` client: `NetworkCommandSink` → `PlayerCommandMessage` (Mirror, byte-cast enums) → host `HostCommandReceiver` (drops issuer ≠ connection slot) → `AuthorityCommandSink`.
5. → `IUnitOrderService.Issue*` (`UnitOrderService`): id sort, focus-fire split, slots (`FormationModel`), pace clusters → per-unit facade.
6. → `IMoveFacade.MoveTo` / `IAttackFacade.Attack` / `IHardPointAttackFacade` / `IFocusFireFacade` (stations) → `ShipOrderRunner` / `Squadron` (plan 09: `SquadronOrderRunner`).
7. Feedback: `UnitOrderService.OrderIssued(UnitOrder)` → `UnitOrderFeedbackUiController`, `UnitHighlightService`, `HardPointOverlayPresenter`, `GravityWellOrderNotifier`; `[N]` host `HostCombatEventSender` → `OrderFeedbackMessage` → client `ClientCombatEventReceiver` → concrete `UnitOrderService.PublishReplicaFeedback`.

### (b) Ability cast

`ShipUi` button → `IShipAbilityTargeting.Press` (`ShipAbilityService`, pending casters) → RMB: `PlayerOrderInputHandler` → `SubmitTarget(IEntity)` → `IPlayerCommandSink.Submit(ShipAbilityCommand)` (ids, `ShipAbilityId`, `Cancel`, `Automatic`) → `AuthorityCommandSink` (owned casters) → `PlayerCommandHandlers.Abilities` → `IShipAbilityCommandHandler.Execute` → `ShipAbilityService` → in range `Activate`, else `IShipAbilityCastFacade` → runner (plan 11 flow 3–5).

### (c) Production purchase

`FactionUiController` / `SuperWeaponPresenter` → `PurchaseUnitCommand.From(owner, UnitRequest)` (kind/key/tier) → sink → `AuthorityCommandSink` → `PlayerCommandHandlers.GetProduction(issuer)` → `HumanProductionCommandHandler` → `UnitRequestKey.ToRequest` → `IFactionService.TryPurchaseUnit` (plan 13; unlock level not checked here — plan 13 F6). Cancel: `ShipBuildUiController` / `OrbitalConstructionCancellation` → `CancelPurchaseCommand(string RequestId)`.

### (d) Same order by the enemy AI

`EnemyTaskForceExecutor` / `EnemyUnitCommander` / `EnemyPatrolShipController` → `AiOrderDeduplicator : IUnitOrderService` (decorator) → `UnitOrderService` (hop 5). No command object, no sink, no ownership check (runs on authority only). Joins the human chain at hop 5.

### (e) Online client order reaching the host

Hops 1–3 on the client; hop 4 `NetworkCommandSink` (`LastReceivedTick` stamped) → Mirror reliable → `HostCommandReceiver.Receive` → issuer check → `HostCommandReceiver.Apply(_authority, message)` → same `AuthorityCommandSink` → hops 5–7 on host → order feedback relayed back. The client never runs `UnitOrderService.Issue*`.

### Authority paths and bypasses

- **One authority path for humans** (local, host, client): `IPlayerCommandSink → AuthorityCommandSink`. **One shared order use case** below it: `IUnitOrderService` (humans, ship AI, Survival, Simulation, Tutorial).
- Not one path overall. Bypasses (Confirmed by grep, call sites):

| Actor | Path | Skips | File |
|---|---|---|---|
| AI squadrons | `ISquadron.AttackMoveTo/Guard/Hunt`, `IAttackFacade.Attack` direct | `UnitOrderService`: focus-fire split, pace, id sort, `OrderIssued` | `Services/Enemy/EnemySquadronCommander.cs:476–565,1118–1120` |
| AI abilities | `AutoPowerDecider` → `ShipAbilityService.TryActivate` | sink (by design: authority) | `Services/Enemy/EnemyShipAbilityController.cs:47` |
| AI purchases / super weapons | `EnemyFactionController`, `EnemySuperWeaponController` → `EconomyModel.TrySpend` | sink, `FactionService`, wallet (plan 13) | plan 13 |
| AI markers | `AllyAiMarkerEmitter.Emit` → `TacticalMarkerRegistry.TryPlace` | sink (authority) | `Services/TacticalMarkers/AllyAiMarkerEmitter.cs:178` |
| Cheats | `CheatService` mutates models / factories | sink, wallet (plan 11 F15) | plan 11 |
| Abilities issuing orders | `IAttackFacade.Attack` | focus-fire split (documented exemption) | `AssaultAbility.cs:25`, `ConcentrateFireAbility.cs:43,57`, `LuckyShotAbility.cs:71` |
| Save restore | `UnitOrderSave.Apply` → facades | use case (restore, expected) | `Services/Saves/UnitOrderSave.cs:61–87` |
| Carrier launch | `Entity.HandleSquadronLaunched` → `squadron.Guard` | use case (plan 03/09) | `Entities/BaseEntity/Entity.cs:82` |
| Client replica display | `ClientCombatEventReceiver` → facades | none (presentation of host order) | `Services/Networking/ClientCombatEventReceiver.cs:71–75` |

- `IPlayerCommandSink` doc states the AI bypass on purpose ("AI players keep calling services directly"). Rules duplicated in both paths are plan 13's list; in this scope only `IssueAttack` focus-fire split is skipped by AI squadrons.

### Diagram (text; Unity diagram not generated)

```
Platform/Input  PointerGestures ──(gestures)──► Orders/PlayerInput PlayerOrderInputHandler ──► Orders/Commands PlayerUnitOrders
      ▲  └─(armed-mode state)◄── UnitActionTargetingModel / SuperWeaponTargetingModel / IShipAbilityTargeting   (back-edge F3)
      │                                                                               │ UnitOrderCommand (ids)
      │                                     ┌─ AuthorityCommandSink ◄── HostCommandReceiver ◄── Mirror ◄── NetworkCommandSink
      │                                     ▼
EnemyAi ──► AiOrderDeduplicator ──► IUnitOrderService (UnitOrderService) ──► order facades ──► ShipOrderRunner / Squadron
EnemySquadronCommander ───────────────────────────────────────────────► squadron facades (bypass)
```

## Contracts

### Exposed

| Contract | Members | Impl | Consumers (prod files) | Verdict |
|---|---|---|---|---|
| `IUnitOrderService` | 14 `Issue*` + `OrderIssued` | 2 (`UnitOrderService`, `AiOrderDeduplicator`) | 19: Tutorial 6, Enemy 5, BattleService 2, Health overlay, Notifications, Highlight, sink | K; `AttackIssued`, `PublishReplicaFeedback` only on concrete class (networking uses concrete) |
| `IPlayerUnitOrders` | 9 `Issue*` | 1 | `PlayerOrderInputHandler`, `UnitActionsPresenter`, MiniMap (via handler) | K (boundary HUD → Orders) |
| `IPlayerCommandSink` | 9 `Submit` | 2 | 14 (UI 6, services 4, networking 2) | K |
| `I*CommandHandler` (6) | 1–2 each | 1 each | `PlayerCommandHandlers` | K (D2 ports, owned by Commands) |
| `IFocusFireSlots` / `IFocusFireClaim` / `IFocusFireCaps` / `IFocusFireCounts` | see inventory | 1 / 1 / 1 / 2 | ship states, Squadron, Enemy, HUD | K; `IFocusFireCaps` C6 candidate |
| `ISelectionService : IService, INotifier<ISelectionSubject>` | 2 contexts, `RemoveSelectable`, `SelectEntity`, `SelectEntities`, `SelectCurrentUnitsByType`, observers | 1 | 22: ShipUi, CoreGameUi, Heroes, ControlGroups, Tutorial 6, Audio, Notifications 2, Cheats, Faction, UnitActions, FocusFireCounter, cursor, input | K, drop `IService`; ISP ok (commands used by 4 HUD files + control groups; 17 read `PlayerSelectionContext` only) |
| `ISelectionSubject` | same 2 contexts + `UpdatedScope`, `IsPruningSelection` | 1 (`SelectionService`) | 11 observers | K; duplicates 2 members of `ISelectionService` → fold into a `SelectionChange` payload? (Open Q8) |
| `ISelectionContext` | 8 | 1 | 11 | K; D `SelectionFacade` (0 readers) |
| `ISelectionQuery` | 8 | 1 | 6: cursor/input, hover, MarkerInput, overlays 2 | K (boundary to HUD overlays), own file |
| `IHoveredEntityObserver` | `CanHover`, `TryGetHovered`, `TryGetHardPoint` | 1 | 5: cursor, FocusFireCounter, WorldTooltip, CaptureSiteTooltip | K |
| `ICameraService : IService` | 17 | 1 | 33 (Audio 3, HUD ~12, Saves 2, Map, Fog, Ship, Squadron, …) | K, drop `IService`; optional split (F12) |
| `IInputLock` | `Acquire`, `AcquireBattle`, `IsLocked`, `LockChanged` | 1 | 16 | K |
| `ICancelInput` | `CancelPressed` | 1 | `UiCancelRouter` | K; base → up resolved once `UiCancelRouter` leaves `BaseSystem` (plan 19) |
| `IInputBindings` | 11 | 1 | 10 (settings, tooltips, HUD) | K |
| `IPointerInput` / `IPointerGestures` / `IUiHitTest` | raw / gestures / UI hit | 1 each | 18 / 6 / 7 | K |
| `ITacticalMarkerObserver` | markers, `Time`, 3 events | 1 | 5 (HUD 3, networking) | K |
| `IFocusFireCounts` | `CountHolders` | 2 | FocusFireCounter | K |

### Consumed

| Contract | Owner | Used by | Note |
|---|---|---|---|
| order facades (`IMoveFacade`…`IRetreatFacade`, 14) | Orders (after plan 03 move) | `UnitOrderService`, `UnitActionsPresenter`, cursor | agree with plan 03 |
| `IEntitySelectionFacade` (`ISelectionFacade`), `IEntityHighlightFacade` | Orders/Selection | Selection, ControlGroups, hover | agree |
| `IEntityLocator.TryGetEntity(RaycastHit)` | BaseEntity | `SelectionQuery.cs:170` only | moves into `SelectionQuery` (decided); see F6 |
| `IBattleMarkerLayer`, `IBattleMarker` | `Components/Squadrons/Icon` (plan 09 → `Ui/Hud`) | `SelectionQuery`, `UnitOrderFeedbackUiController` | **conflict** with dependency rule (F5) |
| `IHardPointHoverObserver` | Health overlays (plan 08 → `Battle/Orders`) | `PlayerOrderInputHandler`, `UnitHoverService` | agree |
| `IShipAbilityTargeting`, `SuperWeaponTargetingModel` | Abilities | `PointerGestures`, input handler, cursor, feedback, cinematic, UnitActions | 3 parallel "armed" states (F4) |
| `IMapObstacleContactProvider`, `FormationModel`, `ShipAvoidancePlanner` | Navigation | `UnitOrderService`, `PaceClusterMergeService` | ok (Orders → Navigation) |
| `IHudVisibilityObserver` | `Ui.Base` | `UnitHoverService`, `MarqueeSelectionPresenter`, FocusFireCounter | Battle → Ui for hover (F5) |
| `IMapModelObserver`, `INotifier<BattleState>` | Map, Flow | `CameraService`, `TacticalMarkerRegistry`, cinematic | Platform/Camera → Battle (cycle, F12) |

## UI/MVC conformance

| Group | What it is | Today | Proposal |
|---|---|---|---|
| `Entities/UnitActions` | HUD screen (action buttons) | `Ui/` + `Controller/` + `Model/` namespaces; `UnitActionsPresenter : UiController`; `UnitActionsView` is a **child panel of `CoreGameUi`**, not a `BaseUi` | `Ui/Hud/UnitActions`: `UnitActionsUiController`, `UnitActionsUi` (keeps MonoBehaviour panel), `IUnitActionsUi`, `IUnitActionsUiProvider`, `UnitActionButton`. `UnitActionId` + targeting model leave (they are order vocabulary/state, F2, F4) |
| `Entities/CinematicCamera` | camera mode (battle presentation), not a screen | `Controller/` + `Model/`; `UiController` base for Escape + HUD hide; `CinematicCameraModel` = one bool | `CinematicCameraMode : IUiCancelHandler` (inject `IUiCancelRouter`, `IUiService`) or keep base; fold model into mode (`ICinematicCameraState.IsActive`); `CinematicShotSequencer → CinematicShotPicker`; data + solver from `Services/Camera` join it |
| `Components/Selection/Marquee` | HUD overlay + input | presenter/view/model triplet; presenter raises `Completed` that `SelectionService` (Battle) subscribes to | `Ui/Hud/Selection`: `MarqueeSelectionUi` (IMGUI MonoBehaviour), `MarqueeSelectionUiController` (drag → model → `ISelectionService.SelectInside(rectangle)`), `MarqueeSelectionModel` K (owns drag state). Inverts Battle → Ui edge |
| `Entities/TacticalMarkers` | HUD (radial + world markers + minimap marks) | `MarkerInputController : UiController` (is the radial's controller), `WorldMarkerController` (pool, not a UiController), `WorldMarkerView`, `MiniMapMarkerPresenter` | `Ui/Hud/TacticalMarkers`: `MarkerRadialUiController`, `MarkerRadialUi`, `MarkerRadialModel` K, `WorldMarkerLayer`, `WorldMarker`, `MiniMapTacticalMarks` |
| `Entities/ControlGroups` | HUD strip | conforms (`ControlGroupUi` + `ControlGroupUiController`); `ControlGroupSlotView` row widget | `Ui/Hud/ControlGroups` + `ControlGroupAssignment` (ex `…Flow`, popup + notifications) |
| `Entities/FocusFireCounter` | HUD label | conforms | `Ui/Hud/FocusFireCounter` |
| `Entities/UnitOrderFeedback` | HUD cursor + pulses | conforms | `Ui/Hud/OrderFeedback` + `OrderCursorService`/`OrderCursor` from `Services/UnitOrders` |

- No new models proposed. Models kept: `MarkerRadialModel`, `MarqueeSelectionModel` (screen state). Model removed: `CinematicCameraModel` (one bool mirrored by the mode itself).

## Findings

| # | Rule | File / evidence | Finding |
|---|---|---|---|
| F1 | D1, C4 (chain not one-way) | `Services/Input/PointerGestures.cs:2–5,42–43,109–119` | Platform/Input names `Entities.SuperWeapons`, `Entities.UnitActions.Model`, `Services.ShipAbilities` to apply the armed-mode rule ("world left-click cancels, never selects") |
| F2 | D1 (Battle → Ui folder), P9 | `UnitOrderService.cs:11,697`; `UnitOrder.cs:5`; `UnitOrderCommand.cs:4`; `AuthorityCommandSink.cs:6`; `PlayerCommandSerialization.cs:99` | order verb `UnitActionId` lives in `Entities/UnitActions` (HUD); used by orders, network wire, tutorial (23 files). Implicit enum values, sent as `byte` |
| F3 | A3 (one rule, many copies) | `PointerGestures.cs:109`, `PlayerOrderInputHandler.cs:118,159,282`, `OrderCursorService.cs:56`, `CinematicCameraPresenter.cs:132–134`, `UnitActionsPresenter.cs:173,234`, `SuperWeaponPresenter` | "one armed target mode at a time" (unit action, ability, super weapon) re-checked/cancelled in 6+ classes; commits `ef0a9bb4e`, `2325f1ec5` touched 4–10 files across Input, UnitOrders, SuperWeapon, ShipAbilities, UnitOrderFeedback for one behaviour change (C8 Common Closure fails) |
| F4 | S1 | `PlayerOrderInputHandler.cs:187–203` | super weapon + ability target submission inside the unit-order input handler |
| F5 | D1 (Battle → Ui after planned moves) | `SelectionQuery.cs:6,48,87–138,333–338` (`IBattleMarkerLayer`, `IBattleMarker`); `UnitHoverService.cs:6,26` + `MarqueeSelectionPresenter.cs:3` (`Ui.Base.IHudVisibilityObserver`); `SelectionService.cs:3,27,79` (marquee presenter) | Selection (tree: `Battle/Orders`) names HUD types. Plan 09 moves the marker layer to `Ui/Hud` → violation unless Selection owns the picking port |
| F6 | AGENTS explicit binding (decided exception) | `Entities/BaseEntity/EntityMediator.cs:67–75`; caller `SelectionQuery.cs:170` | raycast → entity: only production `GetComponentInParent`; `Collider` overload 0 prod callers (plan 03). Lands in `SelectionQuery` as one private documented method |
| F7 | S3 (type special case) | `SelectionQuery.cs:319,370` `command is ISelectionPositionProvider`; `:381` `TryGetFacade(out ShipMarqueeHull)` by concrete class | facade capability by cast. Fix: `ISelectionFacade.WorldPosition` (or `TryGetScreenAnchor`) — both impls have a position |
| F8 | A3 (duplicated rules) | `UnitOrderService.cs:599`, `PlayerOrderInputHandler.cs:332–339,350`, `UnitActionsPresenter.cs:192,223–230`, `OrderCursorService.cs:85`, `FocusFireSlots.cs:39` | "living = `!IsDestroyed && HasUnits`" ×6; "living selection snapshot" ×2 identical; "which facade answers which action" ×3 (`UnitActionsPresenter.HasReceiver`, `OrderCursorService.HasAttacker` — adds `IHardPointAttackFacade`, `UnitOrderService.Collect<T>`) |
| F9 | D1 (Battle → EnemyAi), S3 | `Services/TacticalMarkers/AllyAiMarkerSource.cs:4–13`, `AllyAiMarkerEmitter.cs:4–14`, `AllyAiMarkerObjective.cs:3`; `Services/Enemy/EnemySquadronCommander.cs:417`, `EnemyStrategicContextBuilder.cs:524,2162` (`is AllyAiMarkerSource`), `:945,1145,1235` (`new TacticalMarker(...)` as internal request objects) | allied-AI logic sits in the markers feature; AI special-cases the concrete source and reuses the marker class as its own request DTO |
| F10 | AGENTS naming (user: no `Flow`/`Sequence`) | `Services/ControlGroups/ControlGroupAssignmentFlow.cs`, `Entities/CinematicCamera/Model/CinematicShotSequencer.cs` | rejected role words |
| F11 | X2/AGENTS (device reads outside Input) | `Entities/TacticalMarkers/MarkerInputController.cs:18,57–58,77–96` (`FindAction("Battle/PlaceMarker")` by string); out of scope: `CaptureSiteBuildUiController`, `CheatView`, `SuperWeaponPresenter`, `HintInputFormatter`, `UiClickListener`, `ReinforcementDeployInput`, `BattleSaveInput` | 8 prod files outside `Services/Input` read `UnityEngine.InputSystem` |
| F12 | S4, C4 | `Services/Camera/CameraService.cs:16–44,268–277,320–323` | 17-member interface: ~28 consumers use projection only; rig members (`MoveTo`, `SetPose`, `RestorePose`, `SetCullingMask`, `ZoomTargetHeight`) used by 8. Camera (Platform) names `Entities.Map`, `Controllers.Game.BattleState` → Battle ↔ Platform cycle. `CinematicShotSolver` (Services/Camera) ↔ `Entities/CinematicCamera` cycle |
| F13 | S1, 200-line check | `UnitOrderService.cs` (707), `SelectionService.cs` (491) | see `Big classes` |
| F14 | dead code | `ISelectionContext.SelectionFacade` (0 readers); `MarqueeSelectionUtility` (tests only); `SelectionType.Terrain` (never assigned; 1 read `SelectionSfx.cs:60`); `IMoveFacade.MoveTo(Vector2)` (plan 05, Serena 0 callers) → only reason for `ICameraService` in `ShipOrderRunner.cs:30,210` and `Squadron.cs:69,322` (text-confirmed) | delete |
| F15 | leftover diagnostics | `SelectionService.cs:377–384,467–474`, `SelectionModel.cs:19–27` "TEMPORARY selection-cost probe. Remove after the investigation." | investigation closed by `7d5ef526b` (2026-11-20, "cut select-all FPS drop") — Likely; remove |
| F16 | dead base types (batch-1 decision) | `SelectionService : Service`, `ISelectionService : IService`, `ICameraService : IService` + `CameraService.Id`, `ISelectionComponent : IComponent`, `ISelectionModelObserver : IModelObserver` | drop bases |
| F17 | AGENTS one type per file | `SelectionQuery.cs` (2), `SelectionComponent.cs` (3), `SelectionModel.cs` (2), `MarqueeSelectionModel.cs` (3), `MarqueeSelectionPresenter.cs` (2), `MarqueeSelectionView.cs` (2), `CameraService.cs` (2) | split |
| F18 | X9, main F7 (namespace ≠ folder) | `Services/Selection/*` 12 of 14 in `EmpireAtWar.Services.Battle`; `SelectionComponent`/`SharedSelectionData` in `Components.Ship.Selection`; `SelectionModel` in `Models.Selection`; cinematic `.Controller`/`.Model`; unit actions `.Ui`/`.Controller`/`.Model` | fix with moves |
| F19 | Code Simplicity (one source of truth) | `UnitOrderCommand.NO_TARGET = 0`, `HostCombatEventSender.NO_TARGET = 0`, `TacticalMarkerTarget.NO_TARGET = -1`, `CinematicCameraPresenter.NO_TARGET = -1`, literal `-1` in `AllyAiMarkerEmitter.cs:176`, `MarkerInputController.cs:104` | 2 sentinel values for "no entity" (ids start at 1, `UniqueIdGenerator.cs:43`) → one `EntityIds.None` |
| F20 | C2 decision (pure C# imports container) | unused `using VContainer;` in `PlayerOrderInputHandler`, `SelectionService`, `SelectionInput`, `UnitOrderInput`, `CancelInput`, `InputLockService`, `PointerGestures`, `PointerInput`, `ControlGroupInput`, `CameraInput`, `MarqueeSelectionPresenter`, `UnitActionsPresenter`, `UnitOrderFeedbackUiController`, `CinematicCameraPresenter` (Likely unused — `IInitializable` etc. come from `EmpireAtWar.Lifecycle`; not compiled to confirm) | delete usings |
| F21 | D1 (if ControlGroups stay in Battle) | `ControlGroupAssignmentFlow.cs:5,7` (`Services.Popups`, `BattleNotifications`) | popup UX inside Battle feature → `Ui/Hud/ControlGroups` |
| F22 | S3 (`GameMode` switch in HUD) | `ControlGroupUiController.cs:47–50` | per-mode pixel offsets; plan 02/04 `GameMode` decision applies |

### Big classes (member groups, line ranges)

| Class | Groups | Actors | Verdict |
|---|---|---|---|
| `UnitOrderService` 707 | ctor/fields 20–63; move 65–98; attack entry 100–131; **focus-fire split** 133–219 (`SplitFocusFire`, `AttackerOffsets`, `IssueOverflow`, `OverflowPoint`); attack slot arc 221–285; attack issue 287–326; **pace clusters** 328–402 (3 near-identical `Create*Clusters` + `BuildClusters`); attack-move 404–446 + **layout memory/rows/hold** 624–695; stop/guard/waypoint/hunt/retreat 448–565; helpers 567–622; publish 697–705 | one use case, three rule owners: group slots (navigation/formation), focus fire (combat design), pace (movement tuning) | **S**: `FocusFireSplit` (~90, `Orders/FocusFire`), `OrderPaceClusters` (~60 after merging 3 copies, A3 true duplicate), `AttackMoveLayout` (~85: reuse memory, rows, hold-past-slot). Service ≈ 420 |
| `SelectionService` 491 | ctor/lifecycle 49–100; commands 102–160; **pointer press/click/toggle/cycle/double-click** 162–332; marquee 334–342; hotkeys 344–371; state replace/clear/death subscriptions/prune 373–459; observers 461–489; probes 377–384, 467–474 | player click UX (H) vs selection state for every reader (HUD, groups, tutorial) | **S**: `SelectionService` (state, commands incl. new `Toggle`, `SelectInside`, observers ≈ 240) + `WorldSelectionInput` (gestures, repeat/cycle/double-click, hotkeys ≈ 200) |
| `SelectionQuery` 415 | marker pick 77–154; hull raycast + depth rank 156–258; collections 260–325; marquee 327–383; candidate structs 385–413 | one (picking rules) | K; split file; private raycast resolve (F6); port for markers (F5) |
| `PlayerOrderInputHandler` 381 | lifecycle 84–99; waypoints 101–112, 143–146; minimap move 114–141; press capture 148–154; decision tree 156–276; attack-move 279–300; snaps 302–323; helpers 325–379 | one (human RMB intent) | K; −~25 lines by moving ability/super-weapon branch to `OrderTargeting` (F3, F4) |
| `UnitOrderFeedbackUiController` 235 | cursor 92–95, 134–139; target pulse 103–172; order events 176–209; waypoints 218–233 | one (HUD) | K |
| `UnitActionsPresenter` 251 | lifecycle 62–88; tooltip copy 90–121; selection/battle observers 123–139; actions 141–175; availability 177–221; snapshot 223–230; targeting focus 232–249 | one (HUD) | K + rename; capability rule → Orders (F8); tooltip copy may become `UnitActionTooltipContent` (like `ShipAbilityTooltipContent`) |
| `CinematicCameraPresenter` 351 | lifecycle/enter/exit 107–158, 313–349; pose update 160–221; shot start/anchor 223–269; candidates/activity 271–311 | one (spectator camera) | K + rename + move |

### SRP + Common Closure (C8, `git log -10`)

| Group | Recent changes | One group per change? | Actors |
|---|---|---|---|
| `UnitOrderService` | stable slots `b73a68332`, turn-back `a18cdc906`, attack-move rows `b336a6976`/`504d831f3`, focus fire `34a2eef6e`, pace `4cc4c5a3e`/`9a2144253` | No: focus fire touched 25 files (ships, squadrons, AI, orders) — expected cross-feature rule; pace/rows touched ship states too | 3 rule owners → split F13 |
| `PlayerOrderInputHandler` + `PointerGestures` + `OrderCursorService` | `ef0a9bb4e` (10 files, 5 folders), `2325f1ec5` (4 files), `bfa1b6806`, `012594726` | No: armed-mode behaviour spreads over Input, UnitOrders, ShipAbilities, SuperWeapon, UnitOrderFeedback | one actor (H) split across 5 folders → F3 `OrderTargeting` |
| `SelectionService` + `SelectionQuery` | shift-click `985740b59`, shortcuts `3f7bc643b`, control groups `71e73fb92`, markers `fc89dff38`, station picking `c00a2ec68` | Mostly yes | H only |
| `Services/PlayerCommands` | pace `4cc4c5a3e`, reinforcement facing `93a93d867`, destroy ship `30e6162ea`, markers `6cfd960c1` | Yes per feature (each adds a command + handler) | N/H boundary hub; accepted |
| `Services/TacticalMarkers` | 6 commits incl. AI plan `529094e87`, ship class rework `87d46f8b5` | No: AI changes edit marker folder | AI + markers → F9 |
| Cinematic camera | `cf3a95d6e` wip, facades move, save pose `a0165e3db` | Yes | one |
| `CameraService` | zoom/pan tuning ×5 | Yes | one (camera feel) |

## Proposal

### Target placement (approved tree; namespaces = `EmpireAtWar.<Folder path with dots>`)

| Folder | Types |
|---|---|
| `Battle/Orders` | `IUnitOrderService`, `UnitOrderService`, `UnitOrder`, `UnitOrderAction` (ex `UnitActionId`), `UnitOrderSettings`, new `FocusFireSplit`… see FocusFire, new `OrderPaceClusters`, new `AttackMoveLayout`, `PaceClusterMergeService`; plan 03 types (`UnitOrderModel`, `UnitOrderType`, `MovePace`, `AttackMoveEngagement`, `PaceCluster*`, 14 order facades); new `UnitOrderActions` static (`CanReceive(IEntity)`, F8) |
| `Battle/Orders/FocusFire` | `IFocusFireSlots`, `FocusFireSlots`, `IFocusFireClaim`, `FocusFireClaim`, `IFocusFireCaps`, `FocusFireCaps`, `FocusFireCap`, `IFocusFireCounts`, `LocalFocusFireCounts`, `FocusFireSplit` |
| `Battle/Orders/Commands` | `IPlayerCommandSink`, `AuthorityCommandSink`, `PlayerCommandHandlers`, 9 commands, 6 handler ports, `IPlayerUnitOrders`, `PlayerUnitOrders` |
| `Battle/Orders/PlayerInput` | `PlayerOrderInputHandler`, `IPlayerOrderInputHandler`, `PendingOrder` (ex `UnitActionTargetingModel`), new `OrderTargeting` (+ `IOrderTargeting`) owning the three armed modes, implements `Platform/Input.IPointerModeGate` |
| `Battle/Orders/Selection` | `ISelectionService`, `SelectionService`, new `WorldSelectionInput`, `ISelectionSubject`, `ISelectionContext`, `SelectionContext`, `SelectionEntry`, `SelectionScope`, `SelectionType`, `ISelectionQuery`, `SelectionQuery`, new port `ISelectableMarkers` (+ `ISelectableMarker`; implemented by `Ui/Hud/BattleMarkers`), `ShipMarqueeHullFacade`, `MarqueeRectangle`, `MarqueePoint`, `IHoveredEntityObserver`, `UnitHoverService`, `SelectionComponent`, `ISelectionComponent`, `SelectionModel`, `ISelectionModelObserver`, `SharedSelectionData`, `ISelectionPositionProvider` (or fold into facade, F7); plan 03: selection/highlight facades, `UnitHighlightService` |
| `Battle/Orders/ControlGroups` | `ControlGroupModel`, `ControlGroupService` |
| `Battle/Orders/TacticalMarkers` | `TacticalMarkerRegistry`, `ITacticalMarkerObserver`, `TacticalMarker`, `TacticalMarkerType`, `TacticalMarkerState`, `TacticalMarkerReply`, `TacticalMarkerReplyStatus`, `TacticalMarkerReplies`, `TacticalMarkerSettings`, `TacticalMarkerStyle`, `TacticalMarkerTarget`, `TacticalMarkerTargets`, `MarkerResolutionWatcher` |
| `EnemyAi/Markers` | `AllyAiMarkerSource`, `AllyAiMarkerEmitter`, `AllyAiMarkerObjective`, `AllyAiMarkerDecision` (EnemyAi → Orders allowed; markers lose all EnemyAi names) |
| `Battle/Economy` | `HumanProductionCommandHandler` |
| `Battle/Abilities/SuperWeapons` | `HumanSuperWeaponCommandHandler` |
| `Platform/Input` | all of `Services/Input`; `SelectionHotkeys`/`ISelectionHotkeys` (ex `SelectionInput`/`ISelectionInput`); `WaypointModifierInput`/`IWaypointModifierInput` (ex `UnitOrderInput`); `CameraInput`, `ICameraInput`; new `IPointerModeGate`; new `TacticalMarkerInput` (B hold, F11); `ReinforcementDeployInput` (plan 13 asked: Platform/Input, device read) |
| `Platform/Camera` | `ICameraService` (or `ICameraView` + `ICameraRig`), `CameraService`, `CameraData`, `CameraZoom`, `CameraPanBoost`, `CameraFrustumProjection`, `CameraViewportExtensions` |
| `Ui/Hud/UnitActions` | `UnitActionsUiController`, `UnitActionsUi`, `IUnitActionsUi`, `IUnitActionsUiProvider`, `UnitActionButton` |
| `Ui/Hud/OrderFeedback` | `UnitOrderFeedbackUiController`, `UnitOrderFeedbackUi`, `OrderCursorService` (iface deleted), `OrderCursor` |
| `Ui/Hud/Selection` | `MarqueeSelectionUiController`, `MarqueeSelectionUi`, `MarqueeSelectionModel` |
| `Ui/Hud/ControlGroups` | `ControlGroupUiController`, `ControlGroupUi`, `ControlGroupSlotView` (or `…Ui`), `ControlGroupIconSelector`, `ControlGroupIconPriority`, `ControlGroupAssignment` |
| `Ui/Hud/FocusFireCounter` | `FocusFireCounterUiController`, `FocusFireCounterUi` |
| `Ui/Hud/TacticalMarkers` | `MarkerRadialUiController`, `MarkerRadialUi`, `MarkerRadialModel`, `WorldMarkerLayer`, `WorldMarker`, `MiniMapTacticalMarks` |
| `Ui/Hud/CinematicCamera` (Open Q2) | `CinematicCameraMode`, `ICinematicCameraMode`, `ICinematicCameraState`, `ICinematicReturnPose`, `CinematicCameraData`, `CinematicClassProfile`, `CinematicShotSolver`, `CinematicShotPicker`, `CinematicInterestScorer`, `CinematicActivityTracker`, `CinematicCandidate`, `CinematicSelection`, `CinematicShot`, `CinematicShotType` |

### Rename map

- `UnitActionId → UnitOrderAction` (add explicit values `= 0…7`; wire format unchanged).
- `UnitActionTargetingModel → PendingOrder`.
- `UnitActionsPresenter → UnitActionsUiController`; `UnitActionsView → UnitActionsUi`; `IUnitActionsView → IUnitActionsUi`; `IUnitActionsViewProvider → IUnitActionsUiProvider`.
- `CinematicCameraPresenter → CinematicCameraMode`; `ICinematicCameraController → ICinematicCameraMode`; `ICinematicCameraModelObserver → ICinematicCameraState`; `CinematicShotSequencer → CinematicShotPicker`.
- `MarqueeSelectionPresenter → MarqueeSelectionUiController`; `MarqueeSelectionView → MarqueeSelectionUi`; `IMarqueeSelectionView → IMarqueeSelectionUi`; delete `IMarqueeSelectionPresenter` (inverted, F5).
- `MarkerInputController → MarkerRadialUiController`; `WorldMarkerController → WorldMarkerLayer`; `WorldMarkerView → WorldMarker`; `MiniMapMarkerPresenter → MiniMapTacticalMarks`.
- `ControlGroupAssignmentFlow → ControlGroupAssignment`.
- `SelectionInput → SelectionHotkeys`, `ISelectionInput → ISelectionHotkeys`; `UnitOrderInput → WaypointModifierInput`, `IUnitOrderInput → IWaypointModifierInput`.
- `ShipMarqueeHull → ShipMarqueeHullFacade` (audit).
- Names checked with Grep 2026-12-02, 0 existing uses: `UnitOrderAction`, `PendingOrder`, `OrderTargeting`, `IPointerModeGate`, `WorldSelectionInput`, `ISelectableMarkers`, `FocusFireSplit`, `OrderPaceClusters`, `AttackMoveLayout` (exists as private nested class in `UnitOrderService` — becomes the extracted class), `CinematicCameraMode`, `CinematicShotPicker`, `WorldMarkerLayer`, `ControlGroupAssignment`, `SelectionHotkeys`, `WaypointModifierInput`.

### Splits and merges (actor named)

1. `UnitOrderService` → + `FocusFireSplit` (combat design rule), `OrderPaceClusters` (movement tuning; merges 3 copies), `AttackMoveLayout` (formation design). Same actor per piece; service keeps orchestration.
2. `SelectionService` → `SelectionService` (selection state for all readers) + `WorldSelectionInput` (H click UX). New commands: `Toggle(SelectionEntry)`, `SelectInside(MarqueeRectangle)`.
3. New `OrderTargeting` (H armed modes): owns `PendingOrder`, wraps `IShipAbilityTargeting` picker (plan 11 `ShipAbilityTargetPicker`) and `SuperWeaponTargetingModel`; `IsArmed`, `CancelAll`, `TrySubmitTarget(IEntity)`. Implements `IPointerModeGate` for `PointerGestures`. Replaces the checks in F3.
4. Merge `CinematicCameraModel` into `CinematicCameraMode` (one bool).
5. No merge of `UnitOrderAction` with `UnitOrderType` (A5: command verb with `Stop` vs unit state with `None`/`UseAbility`; different actors).

### Interfaces

- Add: `IPointerModeGate` (Platform/Input, D2), `ISelectableMarkers`/`ISelectableMarker` (Orders/Selection, D2; impl in `Ui/Hud/BattleMarkers`), `IOrderTargeting` (2+ consumers outside the feature).
- Delete (C6 / dead): `IOrderCursorService`, `IMarqueeSelectionPresenter`, `ISelectionContext.SelectionFacade`, `IService`/`IComponent`/`IModelObserver` bases, `MarqueeSelectionUtility`, `SelectionType.Terrain`, `IMoveFacade.MoveTo(Vector2)` + `ICameraService` from `ShipOrderRunner`/`Squadron`.
- Candidates (ask): `IPointerOverUi` (1 impl, 1 consumer), `IFocusFireCaps` (1 impl).
- Optional: split `ICameraService` → `ICameraView` (projection, ~28 consumers) + `ICameraRig` (pose/move, 8).
- Camera ↔ Battle cycle: `CameraService` takes bounds via `ICameraBounds` (Platform-owned, Map implements) and movability via a call from the battle orchestrator instead of observing `BattleState`. Low priority (not a forbidden edge).

### Dependency-test seeds (Battle names Ui / Networking / EnemyAi) in scope

| Edge | Today | Fixed by |
|---|---|---|
| Orders → `Entities.UnitActions` (HUD) | `UnitActionId`, targeting model in 9 Battle files | rename/move F2, F4 |
| `Services/TacticalMarkers` → `Services.Enemy`, `Entities.EnemyFaction` | 3 files | move to `EnemyAi/Markers` |
| `SelectionQuery` → `Components.Squadrons.Icon` (→ `Ui/Hud`) | marker picking | `ISelectableMarkers` port |
| `UnitHoverService` → `Ui.Base.IHudVisibilityObserver` | hover gate | inject a `Func`-free port: `IWorldInputGate` owned by Selection, or move `IHudVisibilityObserver` to Core (plan 19 decides) |
| `SelectionService` → marquee presenter | `Completed` event | inversion (`SelectInside`) |
| `PlayerOrderInputHandler`, `UnitHoverService` → `Components.Ship.Health.HardPointOverlay` | `IHardPointHoverObserver` | plan 08 move to Orders |
| `ControlGroupAssignmentFlow` → Popups, Notifications | popup | move to `Ui/Hud/ControlGroups` |
| Networking | none in scope (`NetworkCommandSink` lives in Networking) | — |

### Order of work (proposed)

1. Behaviour-neutral: dead code (F14), probes (F15), bases (F16), file splits (F17), usings (F20), sentinel (F19).
2. Moves + renames (F2, F9, F10, F18, conformance table).
3. Ports and inversions (F1, F5, marquee).
4. `OrderTargeting` (F3, F4) together with plan 11 `ShipAbilityTargetPicker`.
5. `UnitOrderService` and `SelectionService` splits (F13).

### Affected tests (do not run; categories `BattleInput`, `Navigation`, `Abilities`, `EnemyAi`, `Networking`, `Ui`, `Health`, `GameFlow`, `Audio`, `Squadrons`, `Capture`, `Economy`, `Map`, `Simulation`, `Core`, `Composition`)

- `BattleInput`: `PlayerOrderInputHandlerTests`, `PointerGesturesTests`, `UnitOrderServiceTests`, `UnitActionsPresenterTests`, `SelectionQueryTests`, `SelectionInputTests`, `SelectionMarkerTests`, `UnitHoverServiceTests`, `MarqueeSelectionUtilityTests` (delete with utility), `PlayerCommandSinkTests`, `FocusFireSlotsTests`, `FocusFireSettingsTests`, `InputLockServiceTests`, `InputBindingServiceTests`, `ControlGroupInputTests`, `ControlGroupAssignmentFlowTests`, `CameraNavigationTests`, `CameraPanBoostTests`, `CameraZoomTests`, `CinematicCameraModelTests`, `MarkerRadialModelTests`, `TacticalMarkerRegistryTests`, `ModalRouteInputTests`, `PointerOverUiTests`, `BattleInputPrefabTests`, `UnitHighlightSettingsTests`.
- Others: `Abilities/ShipAbilityServiceTests`, `SuperWeaponTests`; `Audio/FactionAnnouncementTests`, `ShipSfxBudgetTests`, `SuperWeaponAudioTests`, `WorldMarkerAudioRoutingTests`; `EnemyAi/AiOrderDeduplicatorTests`, `EnemyDecisionSchedulingTests`, `EnemyUnitCommanderTests`; `Networking/NetworkTickReplicationTests`, `ReconnectOrderBaselineTests`, `TacticalMarkerNetworkingTests`; `Ui/ControlGroupPreviewTests`, `GravityWellOrderNotifierTests`, `ShipDestroyFlowTests`, `StructureStatusIconPresenterTests`, `UnitActionsPrefabTests`; `Health/HardPointOverlayPresenterTests`, `HealthOverlayAnchorTests`; `Navigation/PaceClusterBuilderTests`, `ShipPursuitTests`; `Squadrons/SquadronIconPrefabTests`, `SquadronPrefabVisualsTests`, `SquadronTargetSelectorTests`; `Capture/ReinforcementZonesSystemTests`; `Economy/FactionServiceStationLossTests`; `GameFlow/AutosaveScheduleTests`, `BattleSaveServiceTests`; `Map/BattleMapLoaderHazardTests`; `Simulation/SimulationGameplayTests`; `Core/RealEntityCompositionTests`, `SerializedReferenceTests`; support `Support/UnlimitedFocusFireSlots`.
- Prefab/serialized: renamed MonoBehaviours (`UnitActionsView`, `MarqueeSelectionView` (runtime-added), `WorldMarkerView`, `ControlGroupSlotView`) need `.meta` GUID-preserving moves; `SerializedReferenceTests`, `UnitActionsPrefabTests`, `BattleInputPrefabTests`.

## Risks

- `UnitActionId` is sent as `byte` (`PlayerCommandSerialization.cs:99`) and has implicit values: any reorder during the rename breaks online play between builds → add explicit values first.
- Moving `UnitActionsView`, `WorldMarkerView`, `ControlGroupSlotView` (prefab components) must keep script GUIDs (Unity-aware move).
- `TacticalMarkerSettings`, `UnitOrderSettings`, `CameraData`, `CinematicCameraData` are ScriptableObjects; namespace change is safe for assets (class GUID), but `[SerializeReference]` is not used here — Likely no `[MovedFrom]` needed (not verified per asset).
- `OrderTargeting` touches the armed-mode behaviour fixed in 4 recent commits (left-click cancel, Escape, RMB invalid target); needs `BattleInput` + in-game check.
- `SelectionService` split changes observer notification order; HUD (`ShipUiController`, `SelectionSfx`) depends on `UpdatedScope`/`IsPruningSelection`.
- Lifecycle orders `ORDER_INPUT_INITIALIZE`, `HUD_PRESENTERS_INITIALIZE` (plan 02) on `PlayerOrderInputHandler`, `UnitActionsPresenter`.

## Open questions

1. **Player-control adapters:** keep `PlayerOrderInputHandler`, `WorldSelectionInput`, `UnitHoverService` in `Battle/Orders` with ports (recommended; they hold game rules: what a click orders), or move them to `Ui/Hud`? Cursor, feedback, marquee drawing, radial, action panel go to `Ui/Hud` either way.
2. **Cinematic camera home:** `Ui/Hud/CinematicCamera` (recommended: presentation of battle, hides HUD, reads entities/fog) or `Platform/Camera/Cinematic` (Platform would name Battle)?
3. **AI squadrons bypass `IUnitOrderService`** (`EnemySquadronCommander`): intended? Going through the use case adds focus-fire split, pace and `OrderIssued` for AI squadrons (behaviour change).
4. **Host hardening** of client commands (Possible defect 1): fix in this refactor or in plan 17?
5. `ISelectionSubject` duplicates two `ISelectionService` members: keep, or replace with a `SelectionChange` payload (scope + pruning)?
6. Remove the TEMPORARY selection profiler probes now (F15)?
7. AI marker code uses `Time.time`, markers use `BattleClock` — one time source for marker AI?
8. `ControlGroupSlotView`: keep `*View` for row widgets (plan 19 decides) or `ControlGroupSlotUi`?

## todo answers

- `grep -rniE "todo" ` over the 14 scope folders (working tree, 2026-12-02): **0 matches**. No `todo:review` in scope; none to answer.
- Closest equivalents answered above: "TEMPORARY selection-cost probe … Remove after the investigation" (`SelectionService.cs:378,468`, `SelectionModel.cs:19`) → F15, Open Q6.

## Possible defects (code reading only; nothing reproduced)

1. **Host trusts client command shape.** `PlayerCommandSerialization.cs:99` casts any byte to `UnitActionId`; `AuthorityCommandSink.cs:72–73` throws `ArgumentOutOfRangeException` on unknown values; `Submit(BuildSiteFacilityCommand)` throws `InvalidOperationException` when capture sites are off (`PlayerCommandHandlers.cs:52`); `UnitOrderCommand` with `WaypointMove` and `Waypoints == null` → `NullReferenceException` in `UnitOrderService.cs:503`. A modified client can raise exceptions inside the host's Mirror handler. Effect (log, disconnect, or worse) depends on Mirror's handler policy — not verified.
2. `AuthorityCommandSink.Submit(UnitOrderCommand)` and `ShipAbilityCommand` have no battle-state check; `DestroyShipCommand` has one (`:115`). Orders may be accepted while `Ended`/`Loading`. Likely harmless.
3. `ShipAbilityCommand.Automatic` is client-controlled and forwarded to `Execute(..., automatic)`. Impact of a forged `Automatic = true` not traced.
4. Cinematic camera keeps following a target that becomes hidden by fog: fog is checked only when a shot starts (`CinematicCameraPresenter.cs:283`), not in `UpdateAnchor` (`:245–269`). Up to `MaxShotDuration` of hidden enemy movement shown.
5. `AllyAiMarkerEmitter.cs:120,161,170`, `AllyAiMarkerSource.cs:249` read `Time.time` for intel confidence while marker timing uses `BattleClock`; after save restore the two clocks differ. Effect depends on how `HostileIntelModel` stamps sightings — not traced.
6. `UnitOrderService.IssueGuard(receivers, friendly, offsets)` calls `IssueGuard(receivers, friendly)`, which calls back with computed offsets (`:470,487`). Terminates only if `FormationModel` places every slot outside `friendRadius + guardRadius`; a friendly with `NavigationRadius == 0` puts one slot at the centre (`FormationModel.cs:183`) → endless recursion. Likely unreachable (structures and ships have a radius).

## Not verified

- Serena not used; all counts are whole-word `grep -rlw` file counts (registrations included). `IMoveFacade.MoveTo(Vector2)` relies on plan 05's Serena result plus my text check.
- No compile: "unused `using VContainer`" (F20) is a reading guess.
- No diagram rendered (`diagram_generate` needs the Unity Editor); text diagram only.
- Mirror exception behaviour for defect 1; runtime effect of defects 2–6.
- Plan 02's `ORDER_INPUT_INITIALIZE` question: `PlayerOrderInputHandler` only subscribes to events raised in `PointerGestures.Tick`, so subscription before the first tick suffices → order Likely removable; not tested.
- Whether `IHudVisibilityObserver` should move to Core (plan 19).
