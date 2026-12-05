---
type: design-reference
system:
  - saves
  - persistence
design_state: implemented
verified: 2026-12-05
verification: Hangar bay and hardpoint fitting checked against
  BattleSaveValidator, HangarBayFit and HangarAirWing.Capture 2026-12-05;
  earlier sections inspected 2026-11-16.
---
# Save and Load

## Goal

- Current player save/load behavior and the state preserved by a battle save.
- Save format and compatibility checked 2026-11-16. UI and input snapshot dated 2026-10-20.

## Rules

### Supported modes and slots

- Player save controls support offline Skirmish and Survival. Online matches and Battle Simulation have no save controls.
- Save capture is permitted while Running or Paused; Loading, Ended and concurrent save writes are refused.
- Default F5 → quicksave; F9 → quickload for the current mode. Saved input rebinding may override these keys.
- Quicksave and autosave each overwrite one dedicated slot per mode; named slots are separate.
- Storage: `Application.persistentDataPath/Saves/<Skirmish|Survival>/<slot>.json`.
- Names `autosave` and `quicksave` are reserved. Named slots reject empty/whitespace names, padding, trailing dots and invalid filename characters.
- Save browser: Save As New requests a name; duplicate names are rejected case-insensitively; selecting an existing save overwrites that slot.
- Load browser has Skirmish/Survival mode tabs, newest-first entries, save date/battle duration, and remove actions.
- Unsupported versions remain identifiable but cannot load. Unreadable files are skipped from listing with a diagnostic.
- Save/load failures are shown as status text.

### Autosave

- Offline interval: 300 seconds of elapsed battle time; the clock advances only while Running.
- Time is scaled: 4× speed advances battle seconds faster; paused time does not advance the battle clock.
- A restored battle starts a fresh 300-second interval.
- Survival also requests autosave on WaveActive → Preparation, after waves 1–4.
- Final victory is not a between-wave autosave; Ended battles cannot be saved.
- If saving is unavailable or another save is in progress, the due autosave remains pending.
- A successful due-save dispatch schedules the next interval from the current elapsed time.

### Saved world and player state

- Battle setup: mode-specific options; Skirmish map seed preserves its generated layout.
- Header: format version, mode/slot, UTC save time, elapsed battle time and game speed.
- Camera position, rotation and target zoom height.
- Living ships/squadrons: stable entity ID, owner/type, position/rotation, health and current order.
- Ship health stores hull/shield/hardpoint fractions; squadron health stores per-member hull/shield values.
- Main and second stations, mining facilities and defense platforms: identity, owner/type, position and health; hangar state where present.
- Ability slot states/timers; hangar state and launched-squadron relationships.
- Per-player money, main and second station levels, completed research, production queue, built reserve, paid AI builds, AI ship-order count and superweapon state.
- Capture-site owner, state, capture progress, facility/construction state and operational facility link.
- Relay owner, capturing player, capture progress and contested flag.
- Victory model memory of which players' stations were already observed alive.
- Survival wave index/phase, preparation time, queued unspawned units, spawn count and settle delay.

### Restore behavior

- Loading rebuilds the mode setup, restores model/player state and entities, then reapplies relationships and orders.
- Original entity IDs reconnect order targets, hardpoints and hangar-owned squadrons.
- Camera pose, elapsed time and saved speed are restored.
- Restored ships use `ShipSpawnPose.Restored` instead of replaying hyperspace arrival.
- Active ability → Recovering for `remaining active time + full RecoveryDelay`; the active effect itself is not resumed.
- Orders restore destinations, offsets, hardpoint target and remaining waypoints.
- A missing restored target leaves the unit idle. A pending UseAbility order becomes None.
- An Attack Move order receives a new per-unit engagement; the original shared group engagement is not preserved.
- Survival restores the director queue instead of queuing the whole current wave again.

## Important Values

- New saves use format `6`. The loader accepts versions `4`–`6`.
- Version `4`/`5` hangar stocks migrate through per-ship tables (`HangarStockMigration`).
- Hangar bay changes do not break saves (2026-12-05, `HangarBayFit`):
  - `HangarSave.bays` records each bay's squadron type and starting stock. Older saves have none; the field needs no version bump.
  - Saved bays match current bays by squadron type in bay order, each used once; no bay types → match by position.
  - Matched bay keeps squadrons spent (`new stock − (saved stock − saved remaining)`, min 0); without saved stock → `min(remaining, new stock)`.
  - New bay → full stock. Removed bay → its launched squadron stays in battle without a bay. Hangar added → full; hangar removed → dropped.
- Ship hardpoint count changes do not break saves: saved fractions kept in prefab order, added hardpoints at `1.0`, extras dropped.
- Adjustments are committed only after every check passes. `BattleSaveValidator.Validate` returns one note per distinct change → `BattleSession.PendingLoadNotes` → one grouped Tactical HUD card when the battle runs + full list in the log.
- Ability-slot layouts outside the known migrations, squadron member counts and station hardpoints still fail validation.
- Files are written to a temporary file, then replaced/moved into the slot path.
- Capture happens before background file writing; Unity state is captured on the calling main-thread flow.
- `autosave.json` and `quicksave.json` are independent in Skirmish and Survival.

## Edge Cases

- Save state is not a complete simulation snapshot: live projectiles, VFX, selection/UI targeting, fog-grid/discovery presentation and active ability effects are not serialized.
- Unit save records do not preserve weapon reload, shield-regeneration delay or movement interpolation internals.
- Restoration uses current unit definitions. Unsupported ability-slot layouts and mismatched squadron member counts fail validation; ship hangar bays and hardpoints are fitted instead.
- Unit types retired from every faction roster still fail the load (no skip path; open design decision).
- A hardpoint inserted mid-list in a prefab shifts saved damage to the wrong hardpoint; hardpoints have no stable id.
- Saved game speed does not record a paused-state flag; do not assume loading returns to a paused battle.
- Quickload is refused while the battle is loading, ended or writing a save.
- Earlier plans record v1 and v2 save formats. Use the header and validator for current compatibility.
- [[GameDesign/Modes_And_Victory]], [[GameDesign/Economy]], [[GameDesign/Production_And_Research]], [[GameDesign/Capture_And_Structures]] define the restored systems.

## Files

- `Assets/Scripts/Platform/Saves/BattleSave.cs`; `Assets/Scripts/Platform/Saves/BattleSaveHeader.cs`; `Assets/Scripts/Platform/Saves/BattleSaveValidator.cs` — serialized state, version and compatibility.
- `Assets/Scripts/Platform/Saves/BattleSaveService.cs`; `Assets/Scripts/Platform/Saves/JsonBattleSaveRepository.cs` — capture, restrictions, storage.
- `Assets/Scripts/Platform/Saves/BattleSaveActions.cs`; `Assets/Scripts/Platform/Saves/BattleSaveSlot.cs` — player actions and names.
- `Assets/Scripts/Platform/Saves/AutosaveSchedule.cs`; `Assets/Scripts/Battle/Flow/BattleClock.cs`; `Assets/Scripts/Platform/Saves/SurvivalAutosave.cs`.
- `Assets/Scripts/Platform/Saves/UnitSaveService.cs`; `Assets/Scripts/Battle/Abilities/Saves/AbilitySlotSave.cs`; `Assets/Scripts/Battle/Orders/Saves/UnitOrderSave.cs`.
- `Assets/Scripts/Platform/Saves/BattleRestorer.cs`; `Assets/Scripts/Platform/Saves/BattleRestoreStep.cs`.
- `Assets/Scripts/Platform/Saves/PlayerSave.cs`; `Assets/Scripts/Battle/Map/CaptureSites/CaptureSiteSave.cs`; `Assets/Scripts/Battle/Map/Zones/ReinforcementZoneSave.cs`; `Assets/Scripts/Battle/Flow/Saves/SurvivalSave.cs`.
- `Assets/Scripts/Ui/Menu/Saves/SaveGameRouteUiController.cs`; `Assets/Scripts/Ui/Menu/Saves/LoadGameRouteUiController.cs`.
- `Assets/Prefabs/Ui/MainMenu/SaveBrowserUi.prefab`; `Assets/Settings/Input/EmpireAtWar.inputactions`.
- [[GameDesign/00_GameDesign]].
