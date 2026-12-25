# Loading Audit

Measures the waits a player sees, in a development player started from the command line. Nothing is clicked by hand.

## Run

```powershell
pwsh -File Tools/LoadingAudit/Run-LoadingAudit.ps1 -Build -Scenario Small -RunName baseline   # build (5-7 min incremental), 1 first + 5 warm runs
pwsh -File Tools/LoadingAudit/Run-LoadingAudit.ps1 -Scenario Worst -RunName baseline          # newest build, 1 first + 5 warm runs
pwsh -File Tools/LoadingAudit/Run-LoadingAudit.ps1 -Scenario Small -Runs 1 -Cycles 12 -RunName baseline-leak
pwsh -File Tools/LoadingAudit/Run-LoadingAudit.ps1 -Scenario Small -Runs 2 -FrameCap 0 -RunName baseline-uncapped
python Tools/LoadingAudit/compare.py Logs/LoadingAudit/baseline                               # summary of one run set
python Tools/LoadingAudit/compare.py Logs/LoadingAudit/baseline Logs/LoadingAudit/candidate   # base against candidate
```

- Exit: `0` all runs done, `1` the build or a run failed, `2` blocked, nothing started.
- macOS: the same script builds `StandaloneOSX` and runs `EmpireAtWar.app`; it needs `pwsh` and `python3`. `run.json` can show the display's resolution: the 1600×900 window arrives after it is written, `player.log` shows the last surface size.
- `-Build` needs the Editor open on this project: ready, no Play Mode, no build or test run, no dirty or untitled scene, 20 GB free. The Editor is blocked during the build.
- A successful build deletes every older folder in `Builds/LoadingAudit` and `Builds/DevTrial`. A failed build deletes nothing.
- Other options: `-Runs 5` (warm runs), `-Cycles 2` (battles per run), `-Restarts 0` (Restart Battle presses per battle), `-FrameCap 60`, `-SetupWaitMs 3000` (`0` = Start pressed at once), `-KeepDisplay` (start in the saved display mode instead of a 1600×900 window), `-PlayerArgs "..."` (split at spaces; wins over the script's switches).
- `-PlayerArgs` that starts with a single dash needs a leading space, or PowerShell reads it as a parameter: `-PlayerArgs " -profiler-enable ..."`.
- Old against new in one build: alternate two run names, one run each (`-Runs 1 -RunName sq0-1 -PlayerArgs "--eaw-squadron-budget-ms 0"`, then `-RunName sq8-1`, …), and read the groups from the CSVs.
- Scenarios: `Scenarios/small.json`, `Scenarios/worst.json` (`battle` block of the `Tools/BattleAudit/Scenarios` format; fixed seed and planet).

## One run

Launch → main menu → Play → Single Player → Skirmish → scenario choices → wait → Start → battle, 10 s after the reveal → pause menu → Exit → main menu; repeated `-Cycles` times in one player. Code: `Assets/Game/DevBattles/LoadingTour*.cs`.

- The tour calls the presenter methods of the buttons. Choices go straight to the setup model, because the screen's occupant handler saves them to the player's settings.
- A step that takes over 5 min or any tour error: open transitions are written with `completed=false`, exit code 1.

## Player switches (development builds; not saved)

| Switch | Effect | Default |
|---|---|---|
| `--eaw-loading-tour <cycles>` | runs the tour instead of the scripted battle; needs the next three | off |
| `--eaw-scenario <json>` | battle setup | required |
| `--eaw-out <folder>` | output folder | required |
| `--eaw-launch-utc-ms <unix ms>` | process start, the zero point of `LaunchToMenu` | required |
| `--eaw-setup-wait-ms <ms>` | time on the setup screen before Start | 3000 |
| `--eaw-frame-cap <fps>` | frame cap with vSync off; `0` = uncapped | 60 |
| `--eaw-battle-capture 0` | no Profiler `.raw` stream (~40 GB per battle), hitch CSV, FPS history or attribution; also works for scripted battles | on |
| `--eaw-squadron-budget-ms <ms>` | squadron building per frame while the battle loads; `0` = one squadron per frame (the behaviour before December 2026) | game value, 8 |
| `--eaw-loading-frame-cap <fps>` | frame rate of loading screens; `0` = uncapped; `60` = the pacing before December 2026 | game value, 240 |
| `--eaw-fleet-prewarm-late 0` | every squadron is built behind the loading cover (the behaviour before 25 December 2026); default builds only the stations' squadrons there and the rest one per frame in the battle | on |
| `--eaw-shots-with-map 0` | the shot pools are built after the map is loaded (the behaviour before 25 December 2026); default builds them while the map layout is generated | on |
| `--eaw-menu-prewarm 0` | setup screens do not load the battle's assets early | on |
| `--eaw-restarts <n>` | after each battle start, press Restart Battle n times (10 s apart) | 0 |
| `--eaw-restart-reuse 0` | a restart releases the battle's assets and loads them again | on |
| `--eaw-upload-slice-ms <ms>`, `--eaw-upload-buffer-mb <MB>` | texture upload time slice and buffer for the whole run | quality level |

- The frame cap and the 1600×900 window apply after the first `LaunchToMenu`. Before that the player's saved settings hold.
- The quality level is the saved one; `run.json` records it. Do not change it between two run sets.

## Output

`Logs/LoadingAudit/<RunName>/<scenario>_<first|nn>/`: `transitions.csv`, `run.json` (build, Unity version, quality, vSync, cap, resolution, switches), `player.log`.

| Transition | From | To |
|---|---|---|
| `LaunchToMenu` (cycle 0) | process start | menu ready + 1 rendered frame |
| `SkirmishScreenOpen` | Skirmish pressed | setup screen shown + 1 rendered frame |
| `MenuToBattle` | Start pressed | loading cover starts to fade |
| `BattleReveal` | loading cover starts to fade | +5 s |
| `BattleToMenu` | Exit pressed | menu ready + 1 rendered frame |
| `BattleRestart` | Restart Battle pressed | loading cover of the new battle starts to fade |

| Columns | Meaning |
|---|---|
| `run_id`, `cycle`, `transition`, `completed` | identity |
| `loading_scene_loaded_ms` … `fade_out_started_ms` | checkpoints, ms after the request; empty = not reached |
| `end_ms` | length of the transition |
| `longest_frame_ms`, `longest_frame_at_ms`, `frames_over_33ms` | frame times, first and last frame included; `_at_` = when the longest frame ended |
| `longest_frames` | the 5 longest frames as `end:length` in ms, joined by `\|` |
| `engine_started_ms` … `settings_applied_ms` | launch checkpoints: first game code, first scene, Addressables ready, root assets, project scope, settings |
| `gc_collect_ms`, `read_object_ms`, `read_object_threaded_ms`, `awake_from_load_ms`, `archive_mount_ms`, `archive_open_ms`, `archive_read_ms`, `shader_parse_ms`, `shader_create_gpu_ms` | engine markers, summed over all threads and frames; a sum can exceed `end_ms`; markers can contain each other |
| `gc_allocated_bytes` | managed allocations |
| `blocking_waits`, `blocking_wait_ms` | `CachedAssetService.Load` on an unfinished handle |
| `log_messages` | log lines |
| `system_used_*_mb`, `gfx_used_*_mb` | memory before, after, peak |

- `unavailable` = this player has no such recorder. Never read it as 0.
- `battle_scope_configured_ms` is earlier than `target_scene_activated_ms`: the scope builds in `Awake`, the scene event follows.
- Between `squadrons_prewarmed_ms` and `start_gate_passed_ms`: two frames, the last shot pools and the reveal steps.
- `LaunchToMenu` frame times, costs and memory start at the first scene load, not at the process start; only its times include the engine start.

## Rules

- Compare development builds with development builds only.
- A scenario's first run on a build is reported apart, never mixed with the warm runs.
- `compare.py` splits the first battle of a session from the later ones.
- A gain counts only when it is larger than the base's own min–max range (`beyond base range`).
- One player at a time; no Play Mode battle, build, EditMode test run or CI job on the PC during the runs. Another agent session testing in the same Editor makes the timings useless: ask it to wait first.
- The first frame of a launch is engine startup (its length counts from the engine's clock start), not a freeze.
- Leak check: read the memory columns of the 12-cycle run per cycle in its CSV.

## Profiler capture of a launch

```powershell
pwsh -File Tools/LoadingAudit/Run-LoadingAudit.ps1 -Scenario Small -Runs 1 -Cycles 1 -RunName launch-profile -PlayerArgs " -profiler-enable -profiler-log-file D:\EawCaptures\LoadingAudit\launch.raw -profiler-capture-frame-count 300"
```

- 300 frames ≈ 46 MB. Open it in the Editor: `unity command diagnostics profiler_session --capture <file> --confirm true`, then `profiler_summary` and `profiler_frame --frame <n>`.
- A domain reload closes the session; open it again.

## Profiler capture of a battle start

The `-profiler-log-file` switch above keeps only the first frames of a run, so a battle start is recorded through the Editor's Profiler (Editor open and idle):

```powershell
bash Tools/LoadingAudit/Profiling/record_battle_start.sh battlestart Worst ""
```

- Output `Logs/LoadingAudit/battlestart.data`, ~600 frames, ending when the battle is visible. Open it with `profiler_session`; rank markers with `profiler_markers --session <id> --sort total`.
- The run loads at 60 FPS (`--eaw-loading-frame-cap 60`) and with the Profiler attached: use it for shares, not for times.
- Markers: `SquadronPool.PrewarmItem` (one squadron), `EntityScope.Instantiate|Install|Build|Activate` (the steps of building any unit; Install runs inside Build), `Battle.Projectile.Prewarm.<shot>`.
- A 4th argument is passed to the player, e.g. `"--eaw-fleet-prewarm-late 0"` to build every squadron behind the loading cover.

### Which functions allocate

```powershell
bash Tools/LoadingAudit/Profiling/record_battle_start.sh allocs Small GCAlloc "--eaw-fleet-prewarm-late 0"
```
```powershell
unity command script run --file Tools/LoadingAudit/Profiling/DumpAllocStacks.cs --entry DumpAllocStacks.Run --args '["Logs/LoadingAudit/allocs.data","SquadronPool.PrewarmItem","Logs/LoadingAudit/alloc_stacks.tsv"]' --timeout 300
```
```powershell
python Tools/LoadingAudit/Profiling/allocation_report.py Logs/LoadingAudit/alloc_stacks.tsv Builds/LoadingAudit/<build> 77
```

- Step 1 records the call stack of every managed allocation (~500 MB for a 2-player start). Step 2 groups the allocations under one marker by call stack and prints the marker's sample count; pass that count as the last argument of step 3.
- Step 3 names the functions from `GameAssembly.pdb` of **the build the capture came from** and lists them by allocations per sample: the function that allocates, and every function on the stack.
- `DumpAllocStacks.Run` loads the capture into the Editor's Profiler window, replacing what it showed.
