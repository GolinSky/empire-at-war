---
category: Optimization
status: in-progress
created: 2026-12-24
tags:
  - plan
  - optimization
  - loading
  - addressables
  - prewarm
---
# Loading Speed and Prewarm Plan

## Goal

- Shorten the wait and remove visible freezes on 6 transitions:
  1. Process start → main menu usable
  2. Skirmish setup screen opened
  3. Start battle pressed → battle visible (`FadeOutAsync` starts)
  4. Battle visible → +5 s (no frame > 33 ms)
  5. Battle → main menu usable
  6. Second battle in the same session
- Bring bundle duplication back to 0 and keep it there.
- Have the battle's assets loaded before the player presses Start (menu prewarm), gated by memory.

## Status (2026-12-25)

- Table below: Windows PC (RTX 5070, `Cinematic`), state of 00:35. Mac check, second audit, fixes and the `Done when` state: `Mac check and second audit` below.
- Plan stays active: the Mac slow frame after the reveal is unexplained, blocking waits are not 0, the fixes of the afternoon are uncommitted.

Development player, 60 FPS game cap, 3 s on the setup screen, median of 3–6 runs, ms.

| Transition | Baseline | Now |
|---|---|---|
| Start → battle visible, 2 players, Small, first battle | 2,725 | **714** |
| Start → battle visible, 2 players, Small, later battles | 2,512 | **535** |
| Start → battle visible, 8 players, Large, first battle | 7,420 | **1,103** |
| Start → battle visible, 8 players, Large, later battles | 7,229 | **919** |
| Restart → battle visible, 2 players / 8 players | 1,182 / 2,400 (measured 2026-12-24, before reuse) | **695 / 1,674** (not measured again after the 25 December changes; expected lower) |
| Skirmish screen, first open | 152 | 81 |
| Reveal → +5 s, frames > 33 ms | 0 | 0 |
| Process start → menu usable | 5,704 | ~5,700 (unchanged) |
| Graphics memory, menu after launch | 975 MB | 707 MB |
| Graphics memory, Small battle at +5 s | 2,608 MB | 2,129 MB |
| Graphics memory, 8-player battle at +5 s | 4,871 MB | 4,368 MB |
| Duplicated assets in bundles | 127 / 216 MB | 0 |

- Commits: tooling `52d202917`, squadron budget `2d88ae7ee`, duplicates `eaaeb7d5f`, planet catalog `a88bafe54`, loading frame rate `213fde4c9`, menu preload `3c0ed7c2a`, one planet per battle `45eb78dba`, tutorial preload + picker warm-up `a5d110447`, exit crash `4b9c3ae2e`, restart reuse `425224a1a`, accuracy table `187308e7b`, unit build markers `312e1e68c`, squadrons in the battle `dadd6255b`, shot pools with the map `ad45aa4e7`.
- Tests: written and updated with every lever. Another session's EditMode run (19 categories, working tree up to the menu preload) had no failure in them. 2026-12-25: all fixtures of this plan pass on the tree with every change (`Core`, `GameFlow`, `Squadrons`, `Simulation` run by this session; `Composition`, `Ui`, `Map` and the rest read from another session's full run; details at the bottom of the 25 December results).
- Audit 2026-12-25 (three reviewers against live source): every checked item of step 0 and levers B, C, P1, U2, A, P2, R, Q, M is in the code. Gaps found and closed the same day (`e3b9c973a`): online lobby preload, `BattleRulesCatalog` and invite-popup warm-up (lever A section). Compile clean. Standard EditMode run 2026-12-25 on that tree: `Ui` 516/516, `Core` 249/249, explicit tests excluded.
- Open: measure the lobby preload (host on one PC, client needs a second PC or process); launch (~3.0 s engine start + ~1.8–2.2 s first render-pipeline creation, engine side); true cold-disk runs (need a PC restart); a player run with the Windows desktop locked; Battle Simulation start after `d42d0d234`.
- The exit crash seen in every run is fixed → [[Review/Bugs/Player_Exit_Crash]]: 0 crashes in 17 exits of build `20261224-231011` (restart runs).

### Mac check and second audit (2026-12-25, afternoon)

- Machine: MacBook Air M2 (Mac14,2), 8 GB, quality `Performant`, 1600×900 window, 60 FPS cap, 3 s on the setup screen. Editor open, ~9 of 10 GB swap in use → not comparable with the Windows rows; read off against on only.
- Build `Builds/LoadingAudit/20261225-132234-e3b9c973a`: StandaloneOSX, IL2CPP development, 11.8 min, 3.7 GB. No Addressables layout written → duplicate check not done on Mac.
- 25 of 25 player runs: exit code 0, no crash, no exception in `player.log`. Data: `Logs/LoadingAudit/mac-*`.
- Off = `--eaw-menu-prewarm 0 --eaw-squadron-budget-ms 0 --eaw-loading-frame-cap 60 --eaw-fleet-prewarm-late 0 --eaw-shots-with-map 0`; alternated with default, 3 runs × 2 battles. Median (min–max), ms.

| Start → battle visible | Levers off | Default |
|---|---|---|
| Small, first battle | 3,200 (3,200–3,223) | **968** (916–996) |
| Small, later battle | 2,950 (2,900–3,017) | **672** (661–711) |
| Worst, first battle | 8,095 (8,017–8,132) | **1,383** (1,374–1,573) |
| Worst, later battle | 7,883 (7,679–7,890) | **1,095** (1,041–1,357) |

| Other | Small | Worst |
|---|---|---|
| Restart → visible, default (8 restarts) | 630 (573–644) | 1,233 (1,064–1,456) |
| Skirmish first open, off / default | 132 / 149 | 132 / 133 |
| Launch → menu, off / default | 3,862 / 3,621 | 3,387 / 3,361 (some launches 5.5–5.8 s, cause not checked) |
| Graphics / system memory, setup screen, off → default, MB | 230 / 753 → 376 / 1,075 | 230 / 741 → 390 / 1,114 |
| Graphics / system memory, battle +5 s, MB | 888 / 1,858 | 1,223 / 2,622 |

- Blocking asset waits: Start → reveal 7 per battle (6–9 ms); restart 0; after reveal 0; first skirmish open 3 (88–120 ms).
- Frames, reveal → +5 s: many 33.2–33.4 ms frames (two 60 Hz frames) trip the 33 ms counter, on Worst with levers off too.
- **Open defect (Mac): one slow frame ~1.9–2.0 s after the reveal in the second Small battle**: 63, 44, 63 ms in 3 of 3 default runs; none with levers off; none in the restart runs. With lever M off: 68 ms in 1 of 3; lever Q off: 42 ms in 1 of 3 → neither alone explains it. Worst default: longest 45 ms in 2 of 6. Next: Profiler capture on a machine that is not swapping.
- `Run-LoadingAudit.ps1` picks target, output and executable by `$IsMacOS` (Windows path unchanged, not re-run on Windows). A Mac build rewrites 4 HUD font assets, the TMP fallback font and `RockyPack_Surface.mat`, and creates `Assets/AddressableAssetsData/OSX` + `link.xml` → restored / deleted after the build; diff in `Logs/LoadingAudit/mac-build-side-effects.patch`.
- `Tools/LoadingAudit/Profiling/record_battle_start.sh` calls `python`; this Mac has `python3` only. Not changed.

**Audit (Opus, read-only, HEAD `e3b9c973a`):** every lever marked done is in the source. Defects found and fixed the same day (uncommitted):

| Defect | Fix |
|---|---|
| Fleet prewarm (lever Q) ran on after its player scope closed (simulation restart, online AI takeover in the first seconds) → exception → `ExitSkirmish()` | `SquadronPool.LateDispose` sets `_isDisposed`, the prewarm loop stops quietly; `BattleOrchestrator.BeginSimulationRestart` cancels the startup token |
| Unexpected setup-screen preload failure: unobserved task, no log, set held | `BattleAssetPreloader.LoadRequestedAsync` logs any failure and releases the request |
| Failed battle load or scope build left the loading pacing (240 FPS, vSync off) on | `SceneLoader.LoadTargetScene` and `LateDispose` end it; `BattleScope.Awake` ends it when the scope build throws |
| Duplicate `<summary>` on `BattleAssetPreloader.Claim` | removed |

- After a simulation reset or an AI takeover the new scope's pool is empty and builds on demand (as before; nothing ever refilled it).
- Tests added: `SquadronPrewarm_PoolDisposedDuringAStepEndsItQuietlyAndLeavesOtherPoolsFilling`, `ProjectScope_ClosedDuringALoad_ReturnsTheGamesFramePacing` (`RealEntityCompositionTests`), `Simulation_RestartStopsTheInBattleStartupStepWithoutLeavingTheBattle` (`BattleOrchestratorTests`), `Request_ThatFailsIsLoggedAndReleased_AndTheSameBattleCanBeRequestedAgain` ×2 (`BattleAssetPreloaderTests`).
- Tests on the Mac after the fixes (standard EditMode, explicit excluded): `Squadrons` 289/289, `Core` 251/251, `Ui` 516/516, `GameFlow` 326/327, `RealEntityCompositionTests` 55/55 (382 s; the `Composition` category passed 56/56 before the fixes and hit the 4 min limit after), `BattleScopeTickOrderSnapshotTests` 3/3, `DependencyDirectionTests` 4/4. Before the fixes also `Simulation` 78/78, `Map` 196/196.
- The one failure is not this plan: `BattleSaveRepositoryTests.NamedSlot_RejectsInvalidOrReservedNames("a:b")`. `BattleSaveSlot.Named` uses `Path.GetInvalidFileNameChars()`, which has no `:` on macOS → a Mac player accepts a save name Windows rejects. No owner plan.
- Not covered by a test (Edit Mode cannot run them): pool resumed after a real frame wait, `LoadTargetScene` failure path, `BattleScope.Awake` failure path.
- Audit findings left open:
  - Steam invite accepted over an offline setup screen: `OnlineUi` is not warmed (only the two popups) → its synchronous load can wait for the battle set (T6). Leaving that lobby cancels the preload; the setup screen underneath requests it again only when a choice changes.
  - Not measured: Start pressed 0.5–1.2 s after the last choice (set mid-load); `-SetupWaitMs 800` tests it.
  - No fixture for `BattleStartupSequence` (Q/M order, end of pacing, restored save, client path).

**`Done when` (2026-12-25):**

| Line | State |
|---|---|
| Before/after pair per transition | Partly: launch unchanged, `BattleToMenu` has no "now" value, lobby not measured |
| 0 blocking waits, request → reveal and setup screen | Not met: 7 per first start (4–9 ms), 3 on the first skirmish open on Mac (88–120 ms) |
| No frame > 33 ms, reveal → +5 s | Met on Windows; not met on the Mac (defect above) |
| Memory, cycle 12 vs cycle 2 | Baseline build only; not repeated after A, R, P2, Q |
| Layout 0 / 0 / 0, guard in place | Met on Windows build `20261225-014831`; guard `UnitViewBundleOwnershipTests` |
| User confirms in game | Open |

### User checks (in game)

- [ ] Battle Simulation: press Restart within the first 3 s after the battle appears, several times → the battle restarts, no exit to the menu (fix of 2026-12-25).
- [ ] Online host: a client leaves in the first seconds of a battle and is replaced by AI → the match goes on.

- [ ] Skirmish: change factions and planet a few times on the setup screen, open the planet picker right after a change, press Start → no freeze in the menu, battle loads.
- [ ] Start a battle, exit to menu, start another with other factions.
- [ ] In a battle: pause menu → Restart Battle, twice; the battle restarts and plays normally.
- [ ] Quit the game from the menu and from a battle: no crash report (also in [[TODOs/User_Acceptance_Queue]]).
- [ ] Survival and tutorial start.
- [ ] Load a save from the menu (restore path loads every prefab up front, and builds every squadron behind the cover).
- [ ] Battle simulation start: fleets with carriers launch at once while the pool is still filling → look for a hitch in the first second.
- [ ] Skirmish, first 5 s after the battle appears: camera pan and selection feel smooth (squadrons for carriers are built one per frame then); first carrier launches its squadrons without a hitch.
- [ ] Online: host and client start, client waits at the start gate with normal frame pacing.
- [ ] Online lobby (new 2026-12-25): host and client change factions a few times, open the planet picker and the invite list → no freeze in the lobby; the battle starts for both.
- [ ] Skirmish setup: hover "Rules" right after a faction change → no freeze.
- [ ] Planets: three different planets look right in battle; superweapon origin works.
- [ ] Loading screen animation looks right at the higher loading frame rate (vertical sync is off while it shows).

## Scope

- This note owns: the Player baseline, the lever ranking, levers A, B, E, P, R, U and S.
- Owner plans keep their own work; this note links to them:
  - Lever C detail → [[TODOs/Optimization/Addressables_Bundle_Remediation_Plan|Addressables Bundle Remediation]] (`December 24 regression`).
  - Lever D → [[TODOs/Optimization/Battle_Start_Hitch_Plan|Battle Start Hitch Plan]].
  - Preload history and the cold first-spawn gate → [[TODOs/Optimization/Loading_Freeze_Plan|Loading Freeze Plan]].
  - Texture formats → [[TODOs/Optimization/Desktop_Asset_Compression_Plan|Desktop Asset Compression]].

## Decision

- Chosen order: capture tooling → Player baseline → rank → one lever per commit → matched runs → keep only gains above run-to-run spread.
  - Why: no Player number exists for any whole transition; the 20.7 → 5.7 → 3.7 s figures are Editor numbers.
  - Avoid: counting deduplication as a time gain. Smaller bundles are disk and memory savings until a capture shows time.
- The agent builds the player and runs every measurement from the command line. The user tests nothing by hand for numbers; in-game acceptance stays with the user.
- "Prewarm scene" = preload the battle's **assets** in the menu (lever A). Loading the battle **scene** asleep is lever S, ruled out unless the baseline shows otherwise.
  - Why: `Battle.unity` is 19 KB; its cost is scope build and spawning, which need the final `BattleDefinition`.
- Do not bring back: `Shader.WarmupAllShaders()` ([[Done/Bugs/Shader_Warmup_Keyword_Errors]]), bundle CRC, Single-mode target load, `Resources.UnloadUnusedAssets` per transition.

## Verified 2026-12-24 (source and layout)

- Reviewed the same day by a second model against live source; its corrections are applied below.

### Bundles: `buildlayout_2026.12.22.13.13.23.json`

- 19 groups, 20 bundles, 1,562 MB on disk. Predates the 23–24 December ships and `UnderworldUnitViews` (50 entries now) → make a fresh layout first.
- **127 duplicated assets / 216.2 MB** uncompressed (October: 0).
- 90 assets / 208.3 MB sit in `EmpireUnitViews` + `View`, all reachable from three wrecks in `View`: `ChimaeraWreckView`, `DevastatorWreckView`, `ArquitensImperialCruiserWreckView`.
- Cause: `Assets/Scripts/Editor/Rendering/ShipWreckBuilder.cs:210` → `settings.FindGroup("View")`. Import scripts move the wreck to the faction group afterwards (`Register`); these three were not moved.
- `View` holds 45 entries. `MandalorianKeldabe`, `InterceptorFrigate` and `IPV1` (ship, preview, wreck) are in all 5 faction rosters → `View` is their correct owner.
- Small sets: `Model`+`Ui` 9 / 1.8 MB, `Data`+`Model` 8 / 2.1 MB, `EmpireUnitViews`+`RepublicUnitViews`+`View` 1 / 2.8 MB, the rest < 1 MB each.
- `Ui` bundle: **176.9 MB** on disk, 400 MB uncompressed (October: 4.4 MB). 280 MB of it is planet art.
- Faction bundle contents, uncompressed: Empire 1,611 MB, Rebellion 638, Separatist 411, Republic 316, `View` 306. These are whole bundles, not what a preload loads.

### Planet art has two copies (new)

- `Assets/Settings/Data/Models/Map/MapGenerationSettings.asset` → `planetPrefabs`: hard refs to **57** planet prefabs (`PlanetScope`). Not an Addressables entry.
- Referenced by `Assets/Resources/ProjectContext.prefab`, `Assets/Prefabs/View/LifetimeScopes/SceneContext.prefab` (in `Battle.unity`), `SkirmishUi.prefab`, `PlanetSelectionPopupUi.prefab`.
- `ProjectSettings.asset` `preloadedAssets` → `VContainerSettings.asset` → `ProjectContext.prefab` → likely read at player start, before any C# runs. Not measured.
- Second copy in the `Ui` bundle (356 MB reachable from `SkirmishUi`, 280 MB planets). `MainMenuScope` borrows the project cache → once opened it stays loaded until quit, battles included.
- Only `PlanetFactory.Create` reads the prefabs. Both UI prefabs read `mapSettings.Profiles` only; planet previews are separate textures.

### Loading code

- `SceneLoader.LoadTargetScene` → `BattlePreloader.PrepareAsync` only after the loading scene shows its first frame.
- `SceneLoader.LoadScene` and `LateDispose` call `BattlePreloader.Dispose()`; `PrepareAsync` starts with `Dispose()` → a menu preload cannot survive today.
- `BattleAssetPreloader` is created by `ProjectAssetBootstrap`, not registered in the container.
- `BattleAssetPreload.LoadAsync`: 3 concurrent batches; restore and `BattleSimulation` add every deferred prefab.
- `SquadronPool.PrewarmAsync`: 1 squadron, then 1 frame, per player in turn. October Editor at a 60 FPS cap: 30 items / 30 frames / 140 ms of work.
- `ShotPoolPrewarmer.CompletePrewarmAsync`: 4 ms budget per frame (the pattern to copy).
- `BattleStartupSequence.RunAsync`: 4 plain `NextFrameAsync` waits (lines 66, 88, 89, 96); 3 exist so that `Start` runs first.
- `BattleAssetWarmup`: `MAX_IN_FLIGHT = 4`, starts on first `Running`.
- `CachedAssetService.Load` → `WaitForCompletion` on an unfinished handle; cache key `(type, key)`. `UiService.CreateUi` loads through it.
- `AssetLifetimeScope.OnDestroy` disposes the battle cache while the Single load of the loading scene runs (trap T1).
- Quality levels: `asyncUploadTimeSlice: 2`, `asyncUploadBufferSize: 16`; no script changes them.
- No code reads `SystemInfo.systemMemorySize` or `graphicsMemorySize`. No `Resources.UnloadUnusedAssets` call in `Assets/Scripts`.
- Scenario tooling: `--eaw-scenario` / `--eaw-out` start a battle through `IGameFlow.StartBattle` (no setup screen); `ScenarioBattleRunner` quits after its steps; `ScenarioBattleLauncher` throws when the menu loads a second time → a loading tour needs its own runner.
- `BattlePerformanceCapture` starts the `.raw` Profiler stream (~40 GB per battle) in every development player; `EAW_CAPTURE_DIR` only moves it.
- Disk: `D:\EawCaptures` exists; free C: 105 GB, D: 285 GB, F: 83 GB.

## Implementation

### Step 0: capture tooling (development builds only)

- [x] `Assets/Scripts/Platform/Diagnostics/Loading/`: `LoadingTransitionCapture`, `LoadingBuiltinRecorders`, `LoadingTransitionCsv`. Call sites `[Conditional("UNITY_EDITOR")]`/`[Conditional("DEVELOPMENT_BUILD")]`.
- [x] One CSV row per transition (`LaunchToMenu`, `SkirmishScreenOpen`, `MenuToBattle`, `BattleReveal`, `BattleToMenu`):
  - Checkpoints (ms after request): menu → loading Single load done, loading scene shown, preload batch 1 / 2 / 3 done, target scene activated, `BattleScope` configured, map loaded, shots prewarmed, stations spawned, squadrons prewarmed, start gate passed, fade-out started.
  - Costs: longest frame, bundle open, archive read, `Loading.ReadObject` (main and loading thread), `AwakeFromLoad`, `GC.Collect`, count and ms of blocking waits in `CachedAssetService.Load` (menu included), log message count.
  - Memory: system and graphics; before, after, peak.
  - `BattleReveal` row: frames > 33 ms from fade-out start to +5 s.
- [x] `LaunchToMenu` counts from process start: the run script records the start time; the player logs "menu usable" with a wall-clock stamp.
- [x] `run.json` per run: commit, build id, quality level, vSync, frame cap, scenario, switches.
- [x] Loading tour runner (`Assets/Game/DevBattles` since `17f81dda9`), active when `--eaw-loading-tour` is set; the scripted-battle launcher and runner stay out of that run:
  - Opens the real skirmish setup screen, applies the scenario's choices, waits `--eaw-setup-wait-ms`, presses Start, waits +10 s after reveal, returns to the menu; repeats; quits `0` done / `1` failed.
  - Forces vSync, frame cap and quality level for the run (not saved).
- [x] `Tools/LoadingAudit/compare.py` + `README.md`: median, range, delta per transition and metric.
- Verify: compile clean; the first Player tour writes a complete row per transition. No agent Play Mode run.
- Status 2026-12-24: written, compiled (Editor and development player scripts), and run: 16 of 16 Player tours wrote complete rows. EditMode tests added (`LoadingTransitionCsvTests`, `ScenarioArgumentsTests`, `LoadingTourScenarioTests`, `Core`); `Core` ran green on 2026-12-25, before the move to `Assets/Game`.
  - Not forced: the quality level. The saved one holds and `run.json` records it.
  - `commit` in `run.json` comes from the build stamp; the script writes the dirty flag to `build-info.json` in the build folder.

#### Player switches (development builds only, nothing saved)

| Argument | Effect |
|---|---|
| `--eaw-loading-tour <cycles>` | the tour above, `cycles` battles |
| `--eaw-scenario <json>` | battle setup of the tour (existing argument) |
| `--eaw-out <folder>` | `transitions.csv`, `run.json`, `player.log` copy (existing argument) |
| `--eaw-setup-wait-ms <ms>` | time on the setup screen before Start; `0` = Start mid-prewarm |
| `--eaw-frame-cap <fps>` | frame cap of the run; `0` = uncapped |
| `--eaw-battle-capture 0` | `BattlePerformanceCapture` off: no `.raw` stream, no hitch CSV sampling, no attribution |
| `--eaw-menu-prewarm 0\|1` | lever A off / on |
| `--eaw-squadron-budget-ms <ms>` | lever B budget; `0` = one squadron per frame (old behaviour) |
| `--eaw-loading-frame-cap <fps>` | lever U2: frame cap from Start to the reveal; `60` = old pacing |
| `--eaw-restarts <n>` / `--eaw-restart-reuse 0\|1` | lever R: Restart Battle n times per battle / reuse off, on |
| `--eaw-fleet-prewarm-late 0\|1` | lever Q off / on |
| `--eaw-shots-with-map 0\|1` | lever M off / on |
| `--eaw-upload-slice-ms <ms>`, `--eaw-upload-buffer-mb <MB>` | lever U (dropped): texture upload settings for the whole run, measuring only |

- Not built: `--eaw-graphics-memory-mb` (lever E was decided not needed).
- All arguments parse in `ScenarioArguments` (`Assets/Game/DevBattles`); full list in `Tools/LoadingAudit/README.md`.

#### Hands-free build and run

- [x] `Tools/LoadingAudit/Run-LoadingAudit.ps1 [-Build] -Scenario Small|Worst [-Runs 5] [-Cycles 2] [-PlayerArgs "..."]`. Exit `0` all runs done, `1` a run failed, `2` blocked (nothing started).
  1. Refuse (exit `2`) when: Editor not `ready`, Play Mode on, a build or test run active, an open scene dirty or untitled, free space on the build drive < 20 GB.
  2. `-Build`: `unity command build run --target StandaloneWindows64 --output-path Builds/LoadingAudit/<yyyyMMdd-HHmmss>-<commit>/EmpireAtWar.exe --options '["Development","DetailedBuildReport"]' --confirm true`, then poll `unity command build status --json` until `completed`. Content builds with the player (`m_BuildAddressablesWithPlayerBuild: 1`) → fresh layout each build.
  3. Build succeeded → copy the layout to the build folder, then delete every older folder in `Builds/LoadingAudit/` and `Builds/DevTrial`. A failed build deletes nothing.
  4. Per run: record the start time; start the newest player with `-screen-fullscreen 0 -screen-width 1600 -screen-height 900 -logFile <out>/player.log` + the switches; wait with a wall-clock limit; end only the process it started (by PID) when the player hangs in shutdown.
  5. `compare.py` on the new run folder prints the summary table. Base against candidate is a separate call: `compare.py <base> <candidate>`.
- [x] `Tools/BattleAudit/README.md` (`Player-build trial`) points at the newest `Builds/LoadingAudit/*` build instead of `Builds/DevTrial`.
- Runs longer than 2 min → the agent starts the script as a background task and reads the table when it exits.
- Verified 2026-12-24 by running it: build `20261224-190555-4881faadb` through the open Editor, `Builds/DevTrial` deleted on success, 16 tours started and ended by the script with no dialog or click.
- Tour runs register `DisabledAnalyticsService` (`ProjectScope`, development players): measurement battles report no match.
- Not verified: a player run while the Windows desktop is locked. The first remote run reports whether frames advanced.

#### Remote control (Claude app)

- Works without anyone at the PC when: the Unity Editor is open on this project and idle, the PC is awake and signed in, the session's permission mode lets build, player and delete commands run without a prompt.
- The agent requests keep-awake for the length of the run.
- No dialog, click or focus needed: build through the CLI bridge, player quits itself, results are files.
- The Editor is blocked for the build (~35 min). One player at a time; no Play Mode battle during a run.

#### Builds on disk

- Rule: one loading-audit build on disk. A new successful build removes the older ones.
- Switch levers (A, B, E, U, D pacing) compare inside one build, alternating off / on.
- Content levers (C, P) have no switch → compare the new build's runs with the stored CSV of the previous build; a gain must exceed the baseline's own run-to-run range. Weaker than alternating runs; stated in the result.
- Not touched without a yes: `Builds/CustomShaderBaseline` (5.7 GB), `Builds/MusicReplacementWindows` (3.9 GB).

### Step 1: Player baseline (done 2026-12-24)

- Build `Builds/LoadingAudit/20261224-190555-4881faadb` (commit `4881faadb` + uncommitted working tree), development IL2CPP. Quality `Cinematic`, 1600×900 window, vSync off, RTX 5070.
- Runs: Small 1 first-after-build + 6 warm, Worst 6 (5 warm + 1 labelled first), leak 1 × 12 battles, uncapped Small 2. All complete.
- Data: `Logs/LoadingAudit/{baseline-smoke,baseline,baseline-leak,baseline-uncapped}/`. Median (min–max), ms.

| Transition | Small, 60 FPS | Worst, 60 FPS | Small, uncapped |
|---|---|---|---|
| Process start → menu usable (warm) | 5,704 (5,664–6,125) | 5,623 (5,471–5,655) | 5,635 |
| ↳ longest frame | 2,715 | 2,711 | 2,708 |
| Process start → menu, first launch after the build | 12,046; one 6,977 frame | – | – |
| Skirmish screen open, first time | 152 (141–316); 1 blocking wait of 135 | 144 | 144 |
| Start → battle visible, battle 1 | **2,725** (2,707–2,822) | **7,420** (7,405–7,483) | 1,324 |
| Start → battle visible, battle 2+ | 2,512 (2,495–2,541) | 7,229 (7,212–7,241) | 1,128 |
| Reveal → +5 s: frames > 33 ms / longest | 0 / 17 | 0 / 17 | 0 / 9 |
| Battle → menu usable | 196 (190–200); one 130 frame | 326 (324–498); one 260 frame | 134 |

Start → battle visible, battle 1, by phase:

| Phase | Small | Worst | Small, uncapped |
|---|---|---|---|
| Menu → loading scene first frame | ~40 | ~40 | ~40 |
| Asset preload (3 batches) | 494 | 685 | 473 |
| Battle scene load + activation (scope build inside) | 567 | 580 | 297 |
| Map, shot prewarm, station spawn | 289 | 812 | 250 |
| **Squadron prewarm** | **1,275** (47 %) | **5,243** (71 %) | 278 |
| Start gate, reveal frame | ~65 | ~65 | – |

- Squadron prewarm is frame-bound: 1,275 ms ≈ 76 squadrons × 16.7 ms, 5,243 ms ≈ 314 squadrons; run-to-run range 1 ms. Uncapped it takes 278 ms → the work is ~270 ms on Small.
- Blocking waits between Start and reveal: 7 per battle, 4–7 ms in total.
- Memory, graphics / system, MB: menu after launch 975 / 673; Small battle at +5 s 2,608 / 1,243; **Worst battle at +5 s 4,871 / 1,668**; menu after a battle 1,252 / ~1,220.
- Leak run, 12 battles: menu after battle, system 1,229 (cycle 2) → 1,233 (cycle 12), cycles 2–4 span 1,210–1,229; graphics 1,252 every cycle. Start → visible 2,502–2,627. No growth.
- Graphics memory in the menu stays +277 MB after the first battle (975 → 1,252) and does not grow further. Owner not identified.

#### What the baseline changes

- **Lever B is first.** Removing the per-squadron frame wait saves ≈ 1.0 s of 2.7 s on Small and, if Worst's work scales with squadron count (≈ 1.1 s for 314), ≈ 4 s of 7.4 s.
- **Lever D is ruled out for now.** 0 frames > 33 ms from fade-out to +5 s in all 42 battles of the baseline; the warm-up reads 350–1,060 ms of objects on the loading thread without a slow frame. Caveat: one PC, idle battle, 5 s window.
- **Launch needs attribution before P1.** 2.7 s of the 5.7 s is one frame after the first scene load; the recorders see only ~45 ms of object reads and awakes in the whole transition. Candidates: the switch from saved exclusive fullscreen 2560×1440 to the run's 1600×900 window, shader work, the planet set. One Profiler-attributed launch decides.
- **Lever A attacks ≈ 0.5–0.7 s** (asset preload). After B that is ~30 % of Small's remaining wait.
- **Frame-bound waiting besides squadrons:** scene load + activation costs 567 ms capped vs 297 ms uncapped → ~270 ms more to find (lever U or scene-load pacing).
- **Lever E has a number:** an 8-player battle reaches 4.9 GB of graphics memory 5 s after the reveal.
- **Second battle** is already 0.2 s faster than the first; lever R could save the preload (0.5–0.7 s) on top.

#### Defects found by the runs

- Every player run ends with exit code `-1073741819` (access violation) after the tour finished and shutdown began: 16 of 16. Results are complete; the crash is in the player's shutdown. Fixed in `4b9c3ae2e` → [[Review/Bugs/Player_Exit_Crash]].
- `archive_read_ms` held a garbage value (−9.2e18) in 1 row of an uncapped run → fixed in `2d88ae7ee`: `LoadingTransitionRow.AddCost` drops negative samples. No bad value in the 1,644 rows written since.
- First launch after a build costs +6.3 s over a warm launch.

- True cold runs (first run after a PC restart, 3 per build) were not made; they need the user. Disk-read gains of C and P stay "not measurable warm" until then.

#### Lever results (build `20261224-194248-52d202917`, 2026-12-24)

Same build, switches only, 60 FPS cap unless stated. Median (min–max), ms. Data: `Logs/LoadingAudit/b2-*`.

**B, squadron prewarm budget: kept, default 8 ms.** Old (`--eaw-squadron-budget-ms 0`) and new alternated, 3 runs each.

| Start → battle visible | Old, 1 per frame | 8 ms budget | Gain |
|---|---|---|---|
| Small, battle 1 | 2,801 (2,783–2,815) | 1,764 (1,718–1,912) | −1,037 |
| Small, battle 2+ | 2,542 (2,515–2,562) | 1,535 (1,468–1,554) | −1,007 |
| Worst, battle 1 | 7,643 (7,484–7,670) | 3,288 (3,095–4,754) | −4,355 |
| Worst, battle 2+ | 7,234 (7,219–7,330) | 2,912 (2,898–3,204) | −4,322 |

- Squadron step alone: Small 1,276 → 248; Worst 5,246 → 1,016.
- Reveal → +5 s with 8 ms: 0 frames > 33 ms in 12 battles.
- Sweep, squadron step, 1 run each (Small / Worst): 4 ms 465 / 1,661; 12 ms 203 / 753; 16 ms 186 / 672; 25 ms 196 / 589. Above 8 ms the gain is ≤ 0.1 s Small, ≤ 0.4 s Worst.
- Not chosen: 12–25 ms. Their runs showed slow frames after the reveal (one 770 ms frame at 12 ms) while another session was compiling in the Editor; the old-behaviour runs of that period showed some too. Not attributable → re-test on a quiet machine before raising the default.
- The Worst 4,754 run had a 2,036 ms asset preload (684–801 otherwise): machine noise, not the squadron step.

**Loading frame cap: supported, becomes lever U2.** `--eaw-loading-frame-cap 0` (no cap from Start pressed to the reveal), 8 ms budget, 2 runs.

- Battle 2+: Small 1,196 (1,029–1,363) vs 1,535; Worst 2,448 (2,367–2,528) vs 2,912 → −0.34 s / −0.46 s.
- Scene load + activation 394 → 242 (Small), 418 → 301 (Worst); squadron step 233 → 172, 918 → 640.
- Battle 1 runs of this set were noisy (preload 472–2,263).

**U, texture upload slice 8 ms + 64 MB buffer: dropped.** Scene load + activation 394 → 251 (Small), 418 → 318 (Worst); total Small −0.19 s, Worst ±0. Same phase the uncapped frame rate already shortens; 2 runs.

**Launch attribution.** New checkpoints, 3 runs, ms after process start:

| Step | 1600×900 window arguments | Saved display mode (exclusive fullscreen 2560×1440) |
|---|---|---|
| Engine started (first C#) | 2,915 | 3,081 |
| First scene loaded | 2,933 | 3,099 |
| Root assets loaded (`ProjectAssetBootstrap`) | 5,157 | 5,371 |
| Project scope built | 5,238 | 5,454 |
| Settings applied, menu usable | 5,339 (5,287–5,404) | 5,559 (5,469–5,895) |

- The display mode is not the cost (0.2 s, inside the range).
- The "2.7 s longest frame" of the baseline is the engine's first frame (it ends at 3.4 s): startup, not a freeze in the menu.
- Launch = **~3.0 s before any game code** + **~2.2 s root asset bootstrap** + 0.2 s. The recorders show only ~45 ms of object reads and awakes in the bootstrap → next: checkpoint after Addressables init, the 5 longest frames with their times, shader recorders.
- P1 tests the first part: the planet set is reachable from `preloadedAssets`.

#### Lever results (build `20261224-202705-2d88ae7ee`, 2026-12-24)

Contains B, C, P1 and the loading frame rate. Data: `Logs/LoadingAudit/b3-*`.

**C, bundle ownership: kept.** Layout of this build: **0 duplicated assets** (126 / 215.6 MB before), bundles 1,659 → 1,449 MB. Detail → [[TODOs/Optimization/Addressables_Bundle_Remediation_Plan#December 24 regression|Addressables plan]].

**P1, planet catalog: kept for memory, not for time.**

- `Ui` bundle 177.0 → 33.4 MB. Graphics memory in the menu 975 → **707 MB** (−268 MB), in every run.
- Launch did not get faster: first game code at ~3,050 ms before and after; menu usable at ~5,700 ms.
- Side effect: the 57 planets now load with the battle scene (`sharedassets2.assets.resS` 743 MB) instead of at the player start. Battle scene load + activation at a 60 FPS cap: 577 → 847 ms (Small, battle 1), 394 → 657 ms (battle 2+), measured on quiet runs of the next build.
- → P2 (one planet per battle) now also removes ~0.3 s at 60 FPS and the 743 MB scene payload.

**U2, loading screens run at 240 FPS without vertical sync: kept.** `ILoadingFramePacing` on `GraphicsSettingsApplier`; `SceneLoader` begins it, a non-battle target and `BattleStartupSequence` (before the start gate) end it.

- The runs of this build (20:38–20:57) overlapped another session's EditMode test batches → discarded. Repeated on build `20261224-210402` with the machine quiet: 60 (`--eaw-loading-frame-cap 60`, the old pacing) and 240 alternated, 3 runs each, menu preload off.

| Start → battle visible | 60 FPS | 240 FPS (default) | Gain |
|---|---|---|---|
| Small, battle 1 | 1,985 (1,974–2,016) | 1,353 (1,348–1,365) | −632 |
| Small, battle 2+ | 1,701 (1,697–1,729) | 1,160 (1,139–1,160) | −541 |
| Worst, battle 1 | 3,391 (3,384–3,398) | 2,470 (2,437–2,476) | −921 |
| Worst, battle 2+ | 3,086 (3,065–3,094) | 2,270 (2,248–2,343) | −816 |

- Reveal → +5 s: 0 frames > 33 ms in 24 battles.
- 240, not uncapped: one noisy pair of uncapped runs was 0.1–0.3 s faster; not worth an empty loading screen rendering thousands of frames per second.
- P1 side effect confirmed on the quiet runs: scene load + activation at 60 FPS is 847 / 657 ms (Small) against 577 / 394 before P1; at 240 FPS it is 417 / 302.

#### Lever results (build `20261224-210402-4ac6ee4e9`, 2026-12-24)

Adds the menu preload (lever A). Machine quiet; ranges are ±10 ms. Data: `Logs/LoadingAudit/b4-*`.

**A, battle preload on the setup screen: kept.** `--eaw-menu-prewarm 0` and default alternated, 3 runs each, 3 s on the setup screen.

| Start → battle visible | Preload off | Preload on | Gain |
|---|---|---|---|
| Small, battle 1 | 1,356 (1,348–1,360) | 922 (916–926) | −434 |
| Small, battle 2+ | 1,151 (1,150–1,167) | 746 (744–747) | −405 |
| Worst, battle 1 | 2,436 (2,432–2,504) | 1,816 (1,807–1,818) | −620 |
| Worst, battle 2+ | 2,258 (2,251–2,274) | 1,662 (1,659–1,678) | −596 |

- Start pressed at once (`-SetupWaitMs 0`, request still in its 0.5 s settle wait): 1,357 / 2,445 with preload on vs 1,361 / 2,446 off → no gain, no penalty.
- Memory on the setup screen before Start, on − off: graphics **+318 MB** (Small) / **+358 MB** (Worst), system +159 / +194 MB. Peak during the load and memory at +5 s are identical (graphics 1,851 / 2,337 Small, 1,891 / 4,576 Worst).
- Reveal → +5 s: 0 frames > 33 ms in 24 battles. Blocking waits unchanged (7 per battle, 4–8 ms in total).
- Other effects visible in these runs: first open of the skirmish screen 152 → 70 ms (P1); graphics memory at +5 s 2,608 → 2,337 MB Small, 4,871 → 4,576 MB Worst (P1: one planet set instead of two).

**Where the wait stands** (60 FPS game cap, 3 s on the setup screen, median, ms):

| Start → battle visible | Baseline | Now |
|---|---|---|
| Small, battle 1 | 2,725 | **922** |
| Small, battle 2+ | 2,512 | **746** |
| Worst, battle 1 | 7,420 | **1,816** |
| Worst, battle 2+ | 7,229 | **1,662** |

- Remaining phases, Small / Worst, battle 1: scene load + activation 414 / 432, map + shots + stations 262 / 664, squadron prewarm 177 / 645, start gate + reveal ~65.

#### Lever results (build `20261224-215201`, commit `3c0ed7c2a` + P2, 2026-12-24)

**P2, one planet per battle: kept.** Compared with the stored runs of the previous build (menu preload on in both, machine quiet, 3 runs each).

| | Before P2 | After P2 |
|---|---|---|
| Start → battle visible, Small, battle 1 / 2+ | 922 / 746 | **865** (857–867) / **692** (691–695) |
| Start → battle visible, Worst, battle 1 / 2+ | 1,816 / 1,662 | **1,777** (1,770–1,791) / **1,613** (1,608–1,619) |
| Scene load + activation, Small, battle 1 / 2+ | 414 / 302 | 323 / 206 |
| Graphics memory at +5 s, Small / Worst | 2,337 / 4,576 MB | 2,129 / 4,368 MB (−208) |
| Graphics memory in the menu after 2 battles | 983 MB | 716 MB (−267) |

- The +277 MB that stayed in the menu after the first battle (baseline note) was the planet set of the battle scene. Gone.
- Layout `buildlayout_2026.12.24.21.52.02.json`: 79 bundles, 1,593 MB, **0 duplicated assets**. Player `sharedassets2.assets.resS` 743 → 463 MB. Bundles +144 MB, player data −280 MB.
- First layout with separate planet bundles had 30 shared assets duplicated (140.6 MB): sphere mesh, 3 planet shaders, cloud and generic surface textures and their materials → new packed-together group `SharedPlanetArt` (29) and `SharedVfx` (the SRP default lens flare).
- Reveal → +5 s: 0 frames > 33 ms in 12 battles; blocking waits unchanged (7, 4–8 ms).

**Where the wait stands** (60 FPS game cap, 3 s on the setup screen, median, ms): Small 2,725 → **865** (battle 1), 2,512 → **692** (later battles); Worst 7,420 → **1,777**, 7,229 → **1,613**.

**Launch attribution, second pass.** 5 longest frames of a launch, end:length in ms: `3598:2722 | 5748:2154 | 5990:174 | 6089:99`.

- Frame 1 (2.7 s, ends at 3.6 s) is engine startup.
- Frame 2 is a **2.15 s** main-thread block that ends when the first Addressables load (`AssetMappingData`, which also initializes Addressables) completes: 3,067 → 5,368 ms. The root preloads after it take 45 ms; the catalog is 211 KB; recorders show 23 ms of object reads and 3 ms of shader work in the whole launch.
- Profiler capture of a launch (300 frames, `D:\EawCaptures\LoadingAudit\launch.raw`, 46 MB), opened with `unity command diagnostics profiler_session`:
  - Frame 0: 3,596 ms, engine startup before the first player loop.
  - Frame 1: **1,800 ms, of which 1,761 ms is self time of `RenderPipelineManager.DoRenderLoop_Internal`** = the first creation of the render pipeline. Recording the render graph is 10 ms, Addressables' update 3 ms.
  - So the block is not Addressables and not asset loading: the first Addressables load only finishes in the same frame.
- Not attributed inside the pipeline creation (no markers there). Candidates: upscaler start (DLSS, FSR 3), volume and debug-panel setup of a development build. Next step: one launch with Deep Profile, and one in a release player to see what is development-only.
- Launch therefore stays at ~5.7 s: ~3.0 s engine startup + ~1.8–2.2 s render pipeline creation + ~0.3 s game startup. No lever of this plan changes it.

#### Lever results (build `20261225-001014-8fee10ef8`, 2026-12-25)

**Where the remaining wait was** (build `20261224-231011`, median of 3, ms since Start; step length in brackets):

| Step | Small | Worst |
|---|---|---|
| Battle scene load started | 85 | 75 |
| Battle scope configured | 239 (+154) | 237 (+162) |
| Scene activated (scope build, one frame) | 423 (+184) | 430 (+193) |
| Map loaded | 636 (+213) | 933 (+504) |
| Shot pools built | 672 (+36) | 1,056 (+123) |
| Stations spawned | 689 (+17) | 1,093 (+37) |
| Squadron pools built | 867 (+178) | 1,750 (+657) |
| Battle visible | 907 | 1,790 |

- Squadron pools: 77 squadrons (Small), 315 (Worst), ~2 ms each. Per player: 2 per buildable type + every hangar bay of every ship of the faction + the station's bay (3), capped at 12 per type.
- Map: the layout is generated on a worker thread while the main thread idles (~32 frames at 60 FPS in a capture), then built in ~6 frames.

**Q, squadrons for hangar ships are built in the battle: kept.** **M, shot pools while the map is generated: kept.** Same build, 3 alternating runs per setting, 2 battles per run. a = old order (`--eaw-fleet-prewarm-late 0 --eaw-shots-with-map 0`), b = Q, c = Q + M (default).

| Start → battle visible, ms | a | b | c |
|---|---|---|---|
| Small, first battle | 882 (878–923) | 746 (704–748) | **714** (698–724) |
| Small, later battle | 685 (676–694) | 557 (535–564) | **535** (521–538) |
| Worst, first battle | 1,760 (1,724–1,811) | 1,211 (1,206–1,292) | **1,103** (1,093–1,118) |
| Worst, later battle | 1,582 (1,576–1,639) | 1,026 (1,019–1,030) | **919** (917–933) |

| Reveal → +5 s, 6 battles per setting | a | b | c |
|---|---|---|---|
| Frames > 33 ms, Small / Worst | 0 / 0 | 0 / 0 | 0 / 0 |
| Longest frame, median (max), Small | 17.8 (19.8) | 19.6 (28.7) | 18.2 (19.9) |
| Longest frame, median (max), Worst | 18.6 (21.1) | 19.6 (25.1) | 20.0 (23.2) |
| Managed allocations, Small / Worst | 4 / 9 MB | 22 / 77 MB | 22 / 77 MB |
| Garbage collection, Small / Worst | 0 / 0 ms | 9 / 24 ms | 11 / 24 ms |
| Blocking asset waits | 0 | 0 | 0 |

- Memory after the reveal is the same in all three (graphics 2,110 MB Small, 4,344–4,349 MB Worst).
- Setting a equals the previous build (885 / 1,780) → the planets-as-data and weapons-as-data commits did not change loading. Layout `buildlayout_2026.12.25.00.10.16.json`: 79 bundles, 1,592 MB, 0 duplicated assets; `Ui` bundle 32.2 MB; menu graphics memory after launch 693 MB.
- Worst builds ~290 squadrons in the battle: one per frame at 60 FPS ≈ 4.8 s. A squadron spawned before its pool is filled is built on demand, as it always was when a pool ran out.
- Not measured: a slow CPU. There one squadron per frame costs a larger share of a 16.7 ms frame for those seconds.

**Where a squadron's ~2 ms goes** (Profiler capture of an 8-player start, 315 squadrons, markers added in `312e1e68c`):

| Step | ms | Share |
|---|---|---|
| `EntityScope.Build` without Install (container build, object creation, injection, `Initialize`) | 398 | 68% |
| `EntityScope.Instantiate` (prefab) | 121 | 21% |
| `EntityScope.Install` (registrations) | 61 | 10% |
| `EntityScope.Activate` | 13 | 2% |

Allocation call stacks (2-player start, 77 squadrons): **4,785 managed allocations and 294 KB per squadron**; 69% inside `LifetimeScope.Build`.

| Allocations per squadron | Where |
|---|---|
| ~500 | `DamageMatrixData.CopyAccuracy`: the accuracy table rebuilt for every unit, `Enum.GetValues` per damage type → **fixed** (`187308e7b`, one table per asset) |
| 344 | `List<T>` growth (registration and resolve lists) |
| 310 | `FixedTypeObjectKeyHashtable` (the container's registry) |
| 301 + 216 | `Registry.TryFallbackToSingleElementCollection` + `CollectionInstanceProvider` (resolving `IReadOnlyList<T>` of lifecycle callbacks) |
| 292 + 292 + 98 + 97 | `ScopedContainer` shared-instance table: `ConcurrentDictionary` growth, one `Lazy` per singleton |
| 272 | `TypeAnalyzer.CheckCircularDependency`, run on every container build |
| 271 | `LayerService.Apply` to all children (`Component.gameObject` + `Transform.GetChild` wrappers), from `RadarComponent.Initialize` |
| ~400 | reflection: `Activator.CreateInstance`, `ConstructorInfo.Invoke`, binder, `GetGenericArguments` |

- After the accuracy fix (same trace on build `20261225-001014`): **4,300 allocations and 264 KB per squadron** (−485, −30 KB); `CopyAccuracy` and `Enum.GetValues` are gone from the list.
- The squadron step in setting a: 161 ms Small / 632 ms Worst, against 178 / 657 before the accuracy fix (other commits in between, so read it as "no slower, a little faster").
- Tools: `Tools/LoadingAudit/Profiling` (`record_battle_start.sh`, `DumpAllocStacks.cs`, `allocation_report.py`), README section `Profiler capture of a battle start`.

**Tests (2026-12-25, tree at `9c51621ee`, standard EditMode, explicit tests excluded):**

- Run by this session 00:58–01:00: `Core` 246/246, `GameFlow` 314/314, `Squadrons` 288/288, `Simulation` 78/78.
- Read from the result files of another session's full run 00:48–00:57: `Composition` 53/53 (the 5 rewritten `SquadronPrewarm_*` tests included), `Ui`, `Map`, `Audio`, `Networking`, `Navigation`, `Economy`, `EnemyAi` with no failure in a fixture of this plan (`BattleScopeTickOrderSnapshotTests`, `LoadingFramePacingTests`, `PopupServiceTests`, `PlanetObstaclePresentationTests`, `EntityFactoryLifecycleTests`, `MenuFactionAudioTests`, `SurvivalUiPrefabTests`).
- That session's total: 7,121 of 7,141 pass. The 20 failures are outside this plan: planets and weapons as data (`PlanetCatalogTests.MapSettings_PullNoPlanetPrefabsOrMenuPictures`, `WeaponTaxonomyTests` ×2, `StationLevelComponentTests` ×5, others) and 5 known Health prefab ones.
- `PlanetCatalogTests.MapSettings_PullNoPlanetPrefabsOrMenuPictures` failed on decoration textures the map settings reference directly. `c07272478` narrowed the test to the gallery pictures; the reference stays: `MapGenerationSettings` → `PlanetCatalog` → `PlanetDefinition.decorations` (17 of 57 planets) → 3 `PlanetDecorationSet` assets → 6 prefabs, 12 textures, reachable at project start. Memory cost not measured; no plan owns it → listed under `Next candidates`.
- Squadron prewarm tests use the pool's two public steps (no reflection); 4 startup stubs got the new method.

**Check after `d42d0d234`** (optional battle parts: `BattlePreloadKey` gained the defend-platform and mining-site flags; Battle Simulation loads neither). Build `20261225-014831-d42d0d234`, 2 tours × 2 battles per scenario, 01:48–01:56.

| | Before (`8fee10ef8` build) | After |
|---|---|---|
| Start → battle visible, Small, first / later | 714 / 535 | 715–717 / 527–549 |
| Start → battle visible, Worst, first / later | 1,103 / 919 | 1,084–1,108 / 907–932 |
| Blocking loads while starting / after the reveal | 7 (4–6 ms) / 0 | 7 (4–6 ms) / 0 |
| Frames > 33 ms, reveal → +5 s | 0 | 0 in 8 battles |
| Graphics memory at +5 s, Small / Worst | 2,110 / 4,344 MB | 2,110 / 4,338–4,349 MB |
| Layout | 79 bundles, 1,592 MB, 0 duplicated | same |

- `GameFlow` 324/324 and `Core` 249/249 on that commit (this session, 01:22).
- Not checked: Battle Simulation start (the mode whose asset set changed).

### Step 2: rank, then one lever per commit

Ranked from the 2026-12-24 Player baseline. Done since: B, C, P1, U2 (loading frame rate), A, P2, R, Q, M. E decided not needed. Open: launch (render pipeline creation, engine-side), measuring the online lobby preload, the Mac slow frame after the reveal, true cold-disk runs, and the candidates under `Next candidates (2026-12-25)`.

| # | Lever | Attacks (measured) | Expected gain | Memory | Risk |
|---|---|---|---|---|---|
| 1 | B: prewarm by time budget | squadron prewarm 1,275 ms Small / 5,243 ms Worst at 60 FPS | ≈ −1.0 s Small, ≈ −4 s Worst | 0 | Low |
| 2 | L: launch attribution, then P1 | 2,715 ms frame in a 5,704 ms launch | up to −2.7 s; cause unknown | P1: −1 planet set, to confirm | Low (measure), Low–medium (P1) |
| 3 | U: upload slice / scene-load pacing | ~270 ms of frame-bound waiting in scene load + activation | ≤ −0.27 s | 0 | Low |
| 4 | A + E: battle preload in the menu, memory gate | asset preload 494 ms Small / 685 ms Worst | ≈ −0.5 to −0.7 s | + battle set in the menu; Worst battle is 4.9 GB graphics | Medium–high |
| 5 | C: bundle ownership | 216 MB duplicated | disk and memory; time not measurable warm | −208 MB when Empire wrecks load | Low |
| 6 | R: keep the last battle's assets | preload on battle 2+ (≈ 0.5–0.7 s) | transition 6 | same gate as A | Medium |
| 7 | P2: one planet per battle | 57 planets loaded with the battle scene | part of the 567 ms scene load, memory | −56 planets in battle | Medium |
| 8 | Skirmish screen open | one 135 ms blocking wait, first open only | −0.13 s, once per session | 0 | Low |
| – | D: warm-up pacing | 0 frames > 33 ms in 42 battles | ruled out by the baseline | – | – |
| – | F: `GraphicsStateCollection` | no slow frame after reveal | not supported by the baseline | – | – |
| – | S: battle scene asleep | scene load + activation 297 ms uncapped, scope build inside | not supported: the scope needs the final battle | – | – |

#### P1: planets out of the root and the menu

- [x] `planetPrefabs` moved from `MapGenerationSettings` into `PlanetCatalog` (now `Battle/Map/Planets/PlanetCatalog.cs`, asset `Assets/Settings/Data/Models/Map/PlanetCatalog.asset`, 57 rows), referenced only by `BattleScope` on `SceneContext.prefab`. Migrated by an Editor script through `SerializedObject`; the settings asset reserialized.
- [x] `PlanetFactory` takes the catalog; `MapGenerationSettings` keeps `Profiles` and the rest. `DependencyExceptions.txt` lost its `MapGenerationSettings -> PlanetScope` line.
- Tests updated (`PlanetCatalogTests`, `PlanetObstaclePresentationTests`, `EntityFactoryLifecycleTests`), tools updated (`Tools/PlanetTextures`). Not run.
- Shape since `125ed0260` (planets as data): `MapGenerationSettings` references `PlanetCatalog` again; the catalog holds `PlanetDefinition[]` and each definition holds its prefab as `AssetReferenceGameObject`, so no planet prefab is pulled.
- Result expected: no planet in `preloadedAssets` reach, none in the `Ui` bundle. The battle scene still loads all 57 (one copy) until P2.
- Files: `MapGenerationSettings` class and asset, `PlanetFactory`, battle scope registration, `SceneContext.prefab`.
- Tests to review: map generation fixtures (`Map`), `RealEntityCompositionTests`, save restore of the planet choice.
- Verify: fresh layout shows 0 planet assets in `Ui`; `LaunchToMenu` and `SkirmishScreenOpen` rows; memory on the skirmish screen.

#### C: bundle duplication back to 0

- Detail and checkboxes → [[TODOs/Optimization/Addressables_Bundle_Remediation_Plan#December 24 regression|Addressables plan, December 24 regression]].
- Summary: fresh layout → move the three Empire wrecks → `ShipWreckBuilder` uses the source view's group → EditMode ownership guard → rebuild, 0 / 0 / 0.

#### B: squadron prewarm spends a time budget

- [x] `SquadronPool.PrewarmAsync(FrameBudget, …)` yields only when the frame's budget is used; `BattleStartupSequence` shares one `FrameBudget` (`Core/Timing`) across all players' pools.
- [x] `CreatePrewarmed` stays one item per step (`RealEntityCompositionTests` drives it).
- [x] Budget 8 ms (`SQUADRON_PREWARM_BUDGET_MILLISECONDS`); `--eaw-squadron-budget-ms` overrides it in development players. Result above.
- Tests: `FrameBudgetTests` added, `RealEntityCompositionTests` call updated; not run.
- Keep: stow in the creation frame; authority-only; order after restore and station spawn; the 3 `Start`-ordering waits in `BattleStartupSequence`.
- Files: `Battle/Entities/Squadrons/SquadronPool.cs`, `ISquadronPrewarmer`, `Battle/Flow/BattleStartupSequence.cs`.
- Tests to review: squadron prewarm cases in `RealEntityCompositionTests`, `BattleScopeTickOrderSnapshotTests`.
- Verify: `squadrons prewarmed − stations spawned` at 60 FPS and uncapped; longest frame of the prewarm window and of the frame after it.

#### U: texture upload slice while loading

- Dropped 2026-12-24 (result above): total Small −0.19 s, Worst ±0, the same phase U2 already shortens. The measuring switch stays; no default behaviour changed.
- Files: `Platform/Scenes/SceneLoader.cs` or `Platform/Graphics`.

#### A: battle preload starts in the menu (done 2026-12-24, result above)

- [x] `IBattlePrewarm` (`Battle/Flow/Startup`: `Request(BattleDefinition)`, `Cancel()`); `BattleAssetPreloader` implements it; `ProjectScope` registers it.
- [x] `BattlePreloadKey` = mode, faction set, human and hosted players' factions, `restoresSave`. Same key → `PrepareAsync` awaits the running request and reuses its assets.
- [x] One asset set at a time: a request for other assets releases the previous set first.
- [x] Ownership: `SceneLoader.LoadScene(Battle)` calls `Claim`; from then on `Request` and `Cancel` do nothing, so the menu scope closing cannot kill the preload. The request owns its cancellation token.
- [x] A request loads after the choices rest for 0.5 s; `Claim` and `PrepareAsync` skip the rest of that wait.
- [x] Callers: skirmish and survival setup screens (`Open` and every model change request; `Close` cancels).
- [x] Off switch for measuring: `--eaw-menu-prewarm 0` (development players).
- [x] Tests in `BattleAssetPreloaderTests`: reuse after Start with the menu cancelling, same key loads nothing more, other key releases first, cancel and a start for other assets release. Core category ran green in another session's run of the working tree.
- [x] Tutorial setup screen wired the same way (not covered by the tours).
- [x] Online lobby screens (2026-12-25, `e3b9c973a`; compile clean, `Ui` 516/516 and `Core` 249/249 pass, not measured):
  - `OnlineSkirmishLobbyUiController.Sync` → `Request(_model.CreateBattle())` when `CanStart`; `Hide` → `Cancel`. Runs on host and clients.
  - `OnlineSurvivalLobbyUiController.Sync` → `OnlineLineup.TryFit(...)` like `OnlineMatchService.TryStartSurvival`, request only when it fits (an AI ally that gives up its slot changes the key).
  - Start order read from source: `IsInBattle` is set before the start, `Route` returns while in battle, `Claim` runs in the same call → `Hide` cannot release the claimed set.
  - First `Show` loads what the lobby opens later with a synchronous load: `PlanetSelectionPopupUi`, `SteamInvitePopupUi`, `BattleRulesCatalog` (skirmish); `SteamInvitePopupUi` (survival).
  - Cost: every lobby member holds the battle set while waiting (+320 to +360 MB graphics, measured offline); any faction change reloads it after 0.5 s.
  - Tests in `PopupServiceTests` (`Ui`): `SkirmishLobby_PreloadsTheHostsBattleOnceItCanStartAndFollowsChanges`, `SurvivalLobby_PreloadsTheLineupFittedToTheMembers`, `SurvivalLobby_LineupDoesNotFit_RequestsNoPreload`, `LobbyHide_CancelsThePreload`.
  - Not verified: timing and client behaviour (two PCs, or two processes on one PC over 127.0.0.1; no tour drives the lobby).
- [x] Trap T6: the skirmish screen loads `PlanetSelectionPopupUi` and `BattleRulesCatalog` (first "Rules" tooltip hover) when it first opens, so neither starts a synchronous load while battle assets load. First open of the skirmish screen 72 → 81 ms (before the catalog was added). Faction sounds are direct references (no load).
  - `ProjectAssetBootstrap.BeginProjectPreloads` preloads `AcceptPopupUi` and `PopupBlockerUi` at launch (2026-12-25): a Steam invite can open over the skirmish, survival, tutorial and lobby screens. Launch cost of the two prefabs not measured.
- Phase 2 (`DeferredPrefabKeys` on the setup screen): dropped 2026-12-25. 0 frames > 33 ms after the reveal in every measured battle; it would add menu memory and needs a second load task beside `CachedAssetService`'s one pending list. Reopen if a reveal hitch is measured.
- Failure paths: a failed request is logged and dropped, the loading screen loads again and reports the failure; a cancelled or replaced request frees its handles.

#### E: memory gate for every prewarm (decided 2026-12-24: not needed in this form)

- The preloader holds one set and releases before loading another → the menu never holds more than the battle is about to load; peak and battle memory are unchanged (measured).
- Cost while the setup screen is open: graphics +318 to +358 MB, system +159 to +194 MB.
- A machine-memory rule would only matter for a player who opens the setup screen and never starts. Add it with measured thresholds if a low-memory report appears; no thresholds were invented.

#### R: Restart keeps the battle's assets (done 2026-12-24)

- [x] `BattleScope.ReleaseOwnedAssets` offers its asset cache to `BattleAssetPreloader.TryKeep` when it closes. The preloader keeps it when a battle with the same preload key is starting (`Claim` ran first) and nothing else is prepared; otherwise the scope releases it as before.
- [x] `PrepareAsync` then finds the set ready and only checks the planet.
- A battle that restored a save is kept as a plain start: it holds every prefab a new battle needs.
- Exit to the menu, another battle or a save load from the pause menu release as before (no claim, or another key).
- Measured, build with reuse off (`--eaw-restart-reuse 0`) and on alternated, 3 runs × 2 restarts each (`-Restarts 2`):

| Restart → battle visible | Reuse off | Reuse on | Gain |
|---|---|---|---|
| Small | 1,182 (1,163–1,197) | **695** (684–720) | −487 |
| Worst | 2,400 (2,379–2,444) | **1,674** (1,637–1,717) | −726 |

- Blocking waits 7 → 0. Longest frame 132 → 106 ms (Small), 258 → 174 ms (Worst).
- Cost: graphics memory peak during the restart +261 MB (2,129 → 2,390 Small, 4,368 → 4,629 Worst); at +5 s it is the same as without reuse.
- Reveal → +5 s: 0 frames > 33 ms in 17 of 18 reveals; one Worst reveal had 2 frames (longest 49 ms). Reuse off: 0 in 18.
- Tests: `Restart_KeepsTheClosingBattlesAssetsForTheNewBattle`, `ClosingBattle_IsNotKeptWithoutAStartingBattleOrForOtherAssets` (`BattleAssetPreloaderTests`). Not run.
- Tour: `-Restarts <n>` / `--eaw-restarts <n>` presses Restart Battle n times per battle; rows `BattleRestart`.

#### P2: one planet per battle (done 2026-12-24, result above)

- [x] `PlanetCatalog` moved to `Battle/Map/Planets`; rows are `AssetReferenceGameObject`; `GetPrefabKey(PlanetType)` returns the GUID. Asset is an Addressables entry in `Model`, address `PlanetCatalog`, loaded with the battle's shared data.
  - Since `125ed0260`: the reference sits on `PlanetDefinition.prefab` (`Get(type).PrefabKey`); the catalog is no Addressables entry, `ProjectScope` registers it from the map settings.
- [x] Group `Planets`: 57 planet prefabs, pack separately (one bundle per planet), schemas copied from `View` (CRC off). Group `SharedPlanetArt`: the art several planets share, packed together.
- [x] The planet is not part of `BattlePreloadKey`: `BattleAssetPreloader.PrepareAsync` loads the map's planet (`BattleAssetPreload.LoadPlanetAsync`) after the asset set, also when it reuses a setup-screen request. Changing the planet on the setup screen reloads nothing.
- [x] `PlanetFactory` reads the prefab from the battle's asset service. `BattleScope` lost its `planets` field.
- Tests updated (`PlanetCatalogTests`, `PlanetObstaclePresentationTests`, `EntityFactoryLifecycleTests`, `BattleAssetPreloaderTests`; helper `PlanetTestAssets`), tools updated (`Tools/PlanetTextures`). Not run after this change.
- A new planet needs: its prefab entry in `Planets`, its row in `PlanetCatalog`; art shared with other planets goes to `SharedPlanetArt`. Check with `python Tools/AddressablesAudit/check_layout.py`.
- Saves and online lobbies still carry `PlanetType`; nothing changed there.

#### Q: squadrons for hangar ships are built in the battle (done 2026-12-25, result above)

- [x] `ISquadronPrewarmer`: `PrewarmStationAsync` (the station's hangar bay, 3 per player) + `PrewarmFleetAsync` (everything else; builds only what is missing, so a second call builds nothing).
- [x] `BattleStartupSequence.RunAsync` runs the station step for every player behind the cover. `FinishInBattleAsync` runs the fleet step, budget 1 ms per frame shared by all players ≈ one squadron per frame.
- [x] `BattleOrchestrator` sets `Running`, releases the loading input lock, then awaits `FinishInBattleAsync`. Cancelled with the startup token on exit, restart and scene close.
- Restored save → both steps behind the cover: its hangar ships exist and relaunch at once.
- Online client: builds nothing ahead, as before (only the authority allocates entity ids).
- Edge: battle simulation, scripted scenario and tutorial spawn ships at the start → their first launches can outrun the pool and build on demand; the pool then still fills to its full count (up to twice the squadrons of a type for that battle).
- Edge: a failure in the fleet step logs the exception and exits the battle, like a failure while loading.
- Switch: `--eaw-fleet-prewarm-late 0`.

#### M: shot pools while the map layout is generated (done 2026-12-25, result above)

- [x] `BattleStartupSequence`: starts `LoadMapAsync`, runs `ShotPoolPrewarmer.PrewarmRosterAsync` on the main thread, then awaits the map. The shot roster needs data assets only, not the map.
- `map_loaded_ms` can now be later than `shots_prewarmed_ms` in the CSV.
- Switch: `--eaw-shots-with-map 0`.

#### Next candidates (2026-12-25, not started)

| Candidate | Expected | Risk / cost |
|---|---|---|
| Start the map layout generation when the battle scope is built, not one frame after scene activation | Worst ~190 ms, Small ~100 ms | Worker reads `MapGenerationSettings` while the main thread builds the scope and runs every `Initialize`; `DictionaryWrapper` builds its dictionary on first read → a data race unless every wrapper the generator reads is built first. Needs an audit of the generator's reads |
| Cheaper unit container (68% of a unit's build time): VContainer source generator instead of reflection injection, fewer per-scope collections | unknown; applies to every unit spawn in a battle, not only loading | Package-level change for all injection; needs a download of the generator and a full test run. User decision |
| `LayerService.Apply` on every squadron `Initialize` (271 allocations per squadron) | small | Bake layers in the prefabs or apply once per pooled view |
| Dev builds only: `OrderedLifecycleCoordinator.Attribution` builds a string per lifecycle callback per unit | none in release | Makes development-player numbers a little worse than release |
| Battle scope build is one 190–235 ms frame (11 scopes built in `AssetLifetimeScope.Awake`) | ~0 total, shorter longest frame | Cannot be split without changing scope ownership |
| Planet decoration art out of project start (`PlanetDecorationSet.entries[].Prefab` → `AssetReferenceGameObject`; 6 prefabs, 12 textures) | unknown, measure memory first | 6 Addressables entries, a load beside `LoadPlanetAsync`, generator and `MapDecorationSpot.Spawn` changes |

- Audit 2026-12-25: all rows still not started. Cheap parts: cache the attribution id per `(Type, method)` in `OrderedLifecycleCoordinator` (~6 lines, dev builds); `RadarComponent.Initialize` skips the layer walk when the root is already on the Unit layer (removes the repeat walk at launch, not the 271 allocations at build).

#### D: warm-up after the reveal

- Owner: [[TODOs/Optimization/Battle_Start_Hitch_Plan|Battle Start Hitch Plan]], fixes A–D there. Re-rank after lever A phase 2.

#### F: shader and pipeline-state stalls

- Only if the `BattleReveal` rows show first-use shader compilation. Check the Unity 6000.4 `GraphicsStateCollection` documentation before proposing.

#### S: battle scene loaded asleep

- Only if `target scene activated − target load start` exceeds 100 ms in the Player baseline.
- Blockers: a scene held at `allowSceneActivation = false` blocks the async queue; `BattleScope` needs the final `BattleDefinition`.

## Traps (check before the lever that touches them)

- **T1** Bundle unload + synchronous load during scene activation = permanent hang. `AssetLifetimeScope.OnDestroy` releases battle handles during the Single load of the loading scene → confirm nothing in `Loading.unity` calls `CachedAssetService.Load` on an uncached key then.
- **T2** Preload completes before the target scene load starts (async queue). Keep that order.
- **T3** Preloading with another type, or by address instead of GUID, misses the cache.
- **T4** Additive unload can leave scene-embedded meshes → check growth, cycle 12 vs cycle 2.
- **T5** A load started inside an Addressables callback and awaited → `Reentering the Update method`. Continue on the next frame.
- **T6** `WaitForCompletion` on one asset completes **all** active asset loads (Addressables `SynchronousAddressables.md`). `UiService.CreateUi` loads synchronously → the first open of a menu screen during a prewarm can block on the whole battle set.
- **T7** The menu → loading Single load runs the unused-asset sweep and a blocking GC (369 ms Editor frame, 282 ms `GC.Collect`). Lever A adds loaded objects just before it → watch that checkpoint.

## Per-lever procedure

1. One behaviour change, one commit. A prewarm ships with an off switch.
2. `unity recompile --json`; review the listed tests. Tests run only on request.
3. Same Player scenario through `Run-LoadingAudit.ps1`. Report median, range, longest frame, memory peak.
4. Gain ≤ spread → revert and record the result here.
5. Update this note and the owner plan with the numbers.

## Done when

- Every transition has a Player before/after pair from the same scenario.
- 0 blocking asset waits between battle request and reveal, and on the setup screen.
- No frame > 33 ms from fade-out start to +5 s: Small and Worst scenarios, baseline quality level, 60 FPS cap, this PC.
- Memory: cycle 12 ≤ cycle 2 + the spread of cycles 2–4 (system and graphics).
- Layout: duplicated assets / objects / payload = 0 / 0 / 0; ownership guard in place.
- User confirms in game: save restore, survival, battle simulation, online host and client starts.

## Files

- Evidence: `Library/com.unity.addressables/BuildReports/buildlayout_2026.12.22.13.13.23.json`.
- Guides: [[AssetPipeline/Guides/ADDRESSABLES_BUNDLE_GUIDE]], [[Rules/BATTLE_PERFORMANCE_GUIDELINES]].
- Build and run: `Tools/BattleAudit/README.md` (`Player-build trial`), `Tools/BattleAudit/Scenarios/run_player.sh`, `Assets/Game/DevBattles/{ScenarioBattleLauncher,ScenarioBattleRunner,LoadingTourRunner}.cs`.
- Backlog: [[TODOs/TODOs]]
