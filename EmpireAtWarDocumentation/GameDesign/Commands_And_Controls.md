---
type: design-reference
system:
  - commands
  - controls
  - selection
design_state: implemented
verified: 2026-10-20
verification: source-and-assets
---
# Commands and Controls

## Goal

- Current player selection, orders and default keyboard/mouse bindings.
- Bindings below come from the project input asset and generated `GameInputActions`; saved player rebinding can override them.

## Rules

### Selection

- Left-click selects an entity; own selection and other-player inspection use separate contexts.
- Input beginning over UI does not start world selection.
- Mouse drag starts at a distance of at least 5 screen pixels; releasing applies the selection rectangle.
- Marquee selects local-player entities whose projected positions fall inside it; objects behind the camera are excluded.
- If a marquee contains ships/squadrons, select those units only. Select structures only when no unit is inside.
- Double-click a local unit → select matching unit type on screen, for the same owner. This covers ships and squadrons.
- Slow repeated clicks in the same spot cycle overlapping entities. Battle marker hits precede hull hits in the query. Fixed ship markers take priority over overlapping squadron cells.
- Point selection, hover and marquee use the displayed marker hit rectangle. A pressed marker retains its entity through release while its slot moves; release drops a concealed, destroyed or replaced marker.
- Shift + left-click a local unit → adds it to the selection; Shift + click on a selected unit → removes it. Key is rebindable (`Add To Selection`, `Battle/AddToSelection`). Shift + click on empty space, enemies or structures keeps the selection; with no unit selection (nothing or a structure selected) it acts as a plain click. No overlap cycling or double-click type select while held; box drag still replaces.
- Ctrl+A selects local units on screen; Ctrl+Shift+A selects all living local units. Neither shortcut selects structures.
- Selection replacement removes prior entries; removed entities are removed from selection.
- Enemy selection/raycast hits hidden by fog are excluded; visibility rules are in [[GameDesign/Visibility]].

### Orders

- Right-click release on empty space → Move. Right-click a hostile entity → Attack.
- Hover a visible hull to reveal its hardpoints at default zoom. Marker size follows hull size and zoom, with a minimum for readability.
- A hovered hardpoint marker wins over the hull hit; receivers supporting hardpoint targeting attack that hardpoint. The targeted marker is 25% larger than its normal size.
- Receivers without hardpoint targeting, such as squadrons, fall back to attacking the whole target.
- Orders apply to living locally selected receivers that expose the corresponding command capability.
- Move, Attack Move and Guard use compact size-aware destination slots; ordinary movement preserves each receiver's height.
- Right-click on another entity or an obstacle does not place an empty-space movement/waypoint target.
- Attack Move engages threats on the route; Guard follows a friendly/allied target and returns after engagements.
- Stop clears the current order and stops movement. Hunt seeks enemies automatically. Retreat navigates toward the station-side retreat destination.
- Guard cannot target the receiver itself.
- Action buttons are available only when at least one selected receiver supports that action; battle end disables them.
- Move is the default right-click order and has no action-panel button.
- Each ship has one current order; `ShipOrderRunner` coordinates order/state transitions.
- Focus fire cap (2026-11-25, [[Done/Features/Focus_Fire_Cap_Plan]]): a target accepts a limited number of main attackers per team, by `ShipClass` (`UnitOrderSettings` → Focus Fire). Ships and squadrons count apart; allies share; hero +1; structures unlimited.
  - Attack over the cap → holders keep slots, nearest others fill the rest, overflow attack-moves to the target (`UnitOrderService.SplitFocusFire`). Order feedback shows the overflow as Attack Move.
  - Exempt: Attack Move, stations, abilities, superweapons. Guns still fire at a capped target through base targeting.
  - Idle/Guard/Hunt ships, squadrons and kill replacements prefer a target with a free slot; a lone target is still attacked, without a slot.
  - AI fills `ceil(cap × EnemyAiDifficultyProfile.FocusFireScale)` slots, carriers first; the rest attack-move.
  - Counter `SHIPS n/cap  SQD n/cap` under the hovered hostile or the selection's attack target (`FocusFireCounterUiController`); local team only; online clients use host counts (`HostFocusFireSender` → `ReplicatedFocusFireCounts`).

### Waypoints and targeting

- Hold Alt and right-click empty positions to place waypoints; releasing Alt submits the route.
- Alternatively choose Waypoint Move, right-click successive positions, then press the same command button again to submit.
- Escape cancels a pending command target; selecting a new local selection cancels pending targeting.
- Armed mode exits (every mode: Attack, Guard, Attack Move, Waypoint Move, ability, orbital weapon), 2026-11-25:
  - World left-click → cancels; it never selects in the same press. Left-click on HUD → no cancel.
  - Right-click: valid target → order; ineligible unit of the right side (ability on an ineligible enemy, orbital on an invalid unit) → stays armed + "Invalid target"; anything else → cancel.
  - Waypoint Move left-click discards placed points (finish with the button or Alt release).
- Cursor (`OrderCursorService`): armed mode → its action icon beside the pointer, also over empty space; `Invalid` only where a click keeps the mode armed. Over HUD → normal cursor.
- Target markers (`UnitOrderFeedbackUiController`): Attack reticle, Guard shield, ability icon (`IShipAbilityTargeting.TargetAccepted`), orbital icon (`SuperWeaponTargetingModel.TargetAccepted`), Attack Move ripple + icon at the point. Local UI only.
- Attack/Guard/Attack Move buttons enter target selection. Stop/Hunt/Retreat execute immediately.
- Ability targeting cancels order targeting; command targeting cancels ability targeting.
- Group waypoints retain formation offsets relative to the first point.
- [[GameDesign/Abilities_And_Superweapons]] describes ability targeting; [[GameDesign/Combat]] describes engagement.

## Important Values

| Default input | Action |
|---|---|
| Left mouse | Select / drag selection |
| Right mouse release | Context order / submit command target |
| Ctrl+A | Select on-screen local units |
| Ctrl+Shift+A | Select all local units |
| Shift + left-click | Add / remove unit in selection (rebindable: `Add To Selection`) |
| Alt + right-click; release Alt | Queue then submit waypoints |
| W/A/S/D or arrow keys | Camera pan |
| Q / E | Camera pan left / right |
| R / F; mouse wheel | Camera zoom axis; wheel zoom |
| Middle-mouse drag | Camera drag pan |
| Escape | Cancel focused UI/targeting flow |
| F5 / F9 | Quicksave / quickload in supported battle modes |

- Camera edge-scroll band: 16 px; enabled by the saved Edge Scrolling preference and only while focused with a known pointer position.
- Ctrl+A/Ctrl+Shift+A suppress the camera's A-key movement while those selection shortcuts are pressed.
- Order settings: Guard follow radius 40 world units; Guard chase distance 240; Hunt retarget interval 1 s; station retreat clearance 150 world units.
- Pause and 1×/4× speed are UI actions; the current input asset does not bind Space, A, S or G to pause/attack/stop/guard.

## Edge Cases

- This is the clone's binding set. External EaW/RaW controls in reference notes do not define these bindings.
- A repeated click is not always a double-click: slow repeats cycle overlaps; actual double-click selects matching type.
- Allied units can be Guard targets; the player orders their own selection rather than taking command of allied units.
- Default bindings and serialized order values were read on 2026-10-20. No interactive input or movement test ran for this note.
- Save restrictions: [[GameDesign/Save_And_Load]]. Mode-specific controls: [[GameDesign/Modes_And_Victory]].

## Files

- `Assets/Settings/Input/EmpireAtWar.inputactions`; `Assets/Scripts/Platform/Input/GameInputActions.cs` — default bindings.
- `Assets/Scripts/Platform/Input/PointerGestures.cs`, `Assets/Scripts/Platform/Input/MouseDragState.cs` — click/drag and command events.
- `Assets/Scripts/Battle/Orders/Selection/SelectionService.cs`, `Assets/Scripts/Battle/Orders/Selection/SelectionQuery.cs`, `Assets/Scripts/Battle/Orders/Selection/SelectionInput.cs`.
- `Assets/Scripts/Platform/Camera/CameraInput.cs` — camera controls and edge scrolling.
- `Assets/Scripts/Battle/Orders/PlayerOrderInputHandler.cs`, `Assets/Scripts/Battle/Orders/UnitOrderService.cs`.
- `Assets/Scripts/Ui/Hud/Orders/Controller/UnitActionsUiController.cs` — command availability and targeting.
- `Assets/Scripts/Battle/Entities/Ships/Orders/ShipOrderRunner.cs` — ship order lifecycle.
- `Assets/Settings/UnitOrderSettings.asset` — Guard/Hunt/retreat values.
- [[GameDesign/00_GameDesign]].
