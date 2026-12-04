# W8 Brief — 2 of 2

Part 1: [[TODOs/Refactoring/Clean_Architecture_Refactor_Waves - W8 Brief - 1]].

## 2. Steps (continued)
- **h — ready.** `ShipSfxService` cooldowns (`_cooldowns`, `_voiceReadyAt`) on unscaled time → game time; `SuperWeaponFireService.FireShot` plays on its own `AudioSource` → through `IWorldSfxService`. Accept: ship sounds and orbital shots sound as before, also at 2× speed.
- **i — ready.** Logs and telemetry: compile-time only → Diagnostics settings group with toggles, default on. Accept: toggles in settings; off stops the files.
- **j — ready.** 33 messages in `EmpireAtWar.Services.Networking(.Online).Messages` → new namespaces once; `OnlineMatchService.LOBBY_PROTOCOL_VERSION` 4 → 5 + app version bump; `MirrorMessageIdSnapshotTests` snapshot updated. Accept (two-PC): new builds meet; old build cannot see the lobby.
- **k — done 2026-12-04** (`d9039f144`, `a0ff08eab`; user accepted the pursuit trial, [[TODOs/Refactoring/Unit_Behaviour_And_Group_Navigation]] step 5). Arc tracking (`ShipMoveComponent.usePursuitFollower` off path in `ShipMovementTweenPlayer`) deleted. Accept: ships move as with pursuit on.
- **l — ready.** `AllyAiMarkerEmitter`, `AllyAiMarkerSource` intel and threat checks on `Time.time` → `BattleClock` (intervals already are). Accept: AI ally markers keep their rhythm after pause and load.
- **m — ready.** Launch screen: online join / rejoin / host-left chosen in `OnlineRouteUiController.Initialize`/`Route` → `MainMenuOrchestrator`. Accept: Steam join, rejoin and host-left each open the right screen.
- **o — ready.** Per-entity `MiniMapUnitMarkerPresenter` (from `EntityInstaller`) → one battle-wide `UnitMiniMapMarks`; removes `DependencyExceptions.txt` lines 19, 20, 35. Accept: every unit and structure mark shows, moves and disappears on the minimap.

## 3. Decisions already made
- W8-d: Option A, facade event; station timing unchanged.
- W8-j: protocol and app version bump in the same release.
- Not scheduled: online quicksave, ship destruction sound.

## 4. Stop and ask only if
New dependency exception, behaviour change not in the step, symbol not found.

## 5. Tests at wave end
`Run-EditModeTests.ps1 -Category Economy,Capture,EnemyAi,GameFlow,Abilities,Ships,Navigation,BattleInput,Ui,Audio,Networking,Core,Composition`; `-TestName DependencyDirectionTests`.

## 6. User checks at wave end
- One skirmish vs AI: b, d, e, g, h, i, l, m, o.
- One survival: c, f.
- One two-PC session: c, d, f, j.
- After the pursuit trial: k.

## Open
- Answered 2026-12-03 (user):
  - W7 gate: start W8 although W7 stays open; a parallel W7 session moves cross-class statics into named home classes (e.g. `EnemyZoneGeometry`) → expect those files to move under W8.
  - W8-b: every hard-coded AI level-2 check (incl. `EnemyFleetPlanPicker`, wing patrol) moves into data (an SO); values unchanged.
  - W8-i: option B, two toggles ("Write battle log files", "Detailed console logs"), default on.
  - W8-j: mirror the folders → `EmpireAtWar.Platform.Networking.Messages`, `EmpireAtWar.Platform.Networking.Online.Messages`.
