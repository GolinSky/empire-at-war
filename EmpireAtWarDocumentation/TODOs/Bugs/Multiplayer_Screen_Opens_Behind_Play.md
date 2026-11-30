---
category: Bugs
status: todo
created: 2026-11-30
tags:
  - bugs
  - ui
  - multiplayer
---
# Multiplayer Screen Opens Behind Play

## Goal

- Play → Multiplayer always shows the Multiplayer screen, also with a saved rejoin record.
- Explain or rule out the tester's "Backspace opens the next menu".

## Report (2026-11-30)

- One tester: Multiplayer button does nothing on click; "Backspace" then enters the next menu. Two other machines: no bug.
- Same tester: Battlefield 6 lost its keys after our game exit.

## Verified in Source (not reproduced)

- All menu screens → `defaultCanvas` (`UiPlacement.GetParent<TUi>`); `UiService.CreateUi` only instantiates → draw order = creation order.
- Normal order: `MainMenuUi` → `PlayUi` (first Play click) → `OnlineUi` (first Multiplayer click).
- `OnlineMatchService.OnBattleStart` saves `reconnect-session.dat` in `Application.persistentDataPath`; quitting keeps it (`LateDispose` comment).
- Next launch: `OnlineMatchService.Initialize` → `HasRecovery` → `OnlineRouteUiController.Initialize` calls `Open()` → `OnlineUi` created before `PlayUi`.
- Same early `Open()` when `LastError != None` (back from a battle the host left, invalid record).
- Result: `MainMenuUi` → `OnlineUi` → `PlayUi`. Multiplayer click shows `OnlineUi` under `PlayUi`.
- Record is cleared only by DISMISS (`DismissRecovery`) or a rejoin; Back keeps it → repeats every launch on that PC.
- Cancel = `<Keyboard>/escape` only (`EmpireAtWar.inputactions`, `CancelInput`). No Backspace binding in the project.

## Ruled Out: BF6 Key Loss

- No keyboard hooks, hotkeys, registry writes or native Windows calls in project code.
- All file writes → `AppData\LocalLow\GolinSkyCompany\EmpireAtWar`.
- Steam App ID `480` (Spacewar) → no shared Steam data with BF6.
- Cursor confinement only in exclusive fullscreen while focused; Windows drops it at process exit.
- No fix on our side.

## Open

- Backspace: unexplained. Needs the exact key and the tester's `Player.log`.
- Not checked: does `PlayUi` fully cover `OnlineUi` (opaque background)?
- Not checked: lobby screens and `ServerBrowserUi` created out of order the same way.

## Decision

- Chosen: `OnlineUi` moves to the top of its canvas on every `Open()`.
- Why: one line; fixes both early-open paths; no change to other screens.
- Avoid: reordering in shared `BaseUi.Show` → touches battle HUD order.
- Pending user decision: should the rejoin record expire (D1)?

## Implementation

1. Repro: join an online battle as client → Alt+F4 → relaunch → Back on the rejoin screen → Play → Multiplayer.
2. Test first: extend `OnlineRecoveryUiTests` → open with a recovery record, create `PlayUi`, open Multiplayer → `OnlineUi` is the last sibling. Must fail before the fix.
3. Fix: `OnlineRouteUiController.Open` → `_ui.transform.SetAsLastSibling()`.
4. Check `Route()` paths that show lobby screens and `ServerBrowserRouteUiController.Open` for the same order problem; fix only if confirmed.
5. Run `-TestName OnlineRecoveryUiTests`, `ServerBrowserRecoveryTests`, `MainMenuUiControllerLifecycleTests`.
6. User: ask the tester for `reconnect-session.dat` presence, the exact key, `Player.log`.

## Edge Cases

- Host-left return to menu → `OnlineUi` opens at once, then Back → Play → Multiplayer → same bug until restart.
- Invalid record → deleted on load, `LastError` set → early open once.
- Steam launch-arg join → `Route()` opens `OnlineUi` before `PlayUi`.

## Files

- `Assets/Scripts/Entities/MainMenu/Online/OnlineRouteUiController.cs`
- `Assets/Scripts/BaseSystem/Ui/UiPlacement.cs`, `UiService.cs`
- `Assets/Scripts/Services/Networking/Online/OnlineMatchService.cs`, `ReconnectSessionStore.cs`
- `Assets/Scripts/Tests/Editor/Ui/OnlineRecoveryUiTests.cs`

## TODO

- [ ] Reproduce (step 1)
- [ ] Failing test (step 2)
- [ ] Fix + sibling screens check (steps 3–4)
- [ ] Related tests green (step 5)
- [ ] D1: rejoin record expiry — user decision
- [ ] Tester data: record file, key, `Player.log`
- [ ] Unrelated, before release: replace Steam App ID `480`
