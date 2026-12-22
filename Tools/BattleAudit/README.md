# Battle performance audit

How to measure a running battle, find what costs CPU or allocates, and where results go.

## Rules
- The user starts the battle and owns Play Mode. Never start, stop, pause or reload it during a capture; stop it only with the user's permission (Unity is set to stop Play Mode before recompiling).
- One capture at a time. Unity `eval` calls time out (5 s) while a Profiler capture runs: wait for `capture-status.json` to leave `running` first.
- Always restore GC call-stack recording to `None` after an allocation capture, while the battle is still playing.
- Close Inspector windows showing materials before capturing: `MaterialEditor` allocates ~1 MB per 40 frames in the Editor.
- Timings from the Editor are inflated, especially with the Profiler attached. Use the battle CSV for timing, the Profiler for attribution. Compare runs only with similar workload (`target_candidates`, `target_requests`, projectile counts).
- Do not add a parent marker to its children (nested scopes); worker-thread waits are not costs.

## Files
- `Assets/Scripts/Editor/RenderAuditAblation.cs` — rendering ablation menu/CLI; camera and input stay pinned, runtime toggles restore on completion, cancellation, Play Mode exit and assembly reload.
- `Tools/BattleAudit/battle_audit.py` — CSV comparison, Profiler summary, decoder script generator.
- `Assets/Scripts/Services/Timing/BattlePerformanceCapture.cs` — opt-in, per-frame battle CSV recorder (10 s or 60 s).
- `Assets/Scripts/Services/Analytics/BattleFpsHistory.cs` — local full-match FPS history from the existing running-battle sampler, independent of cloud analytics.
- `Assets/Scripts/Entities/Map/BattleMapTelemetry.cs` — per-battle `BattleTelemetry/<scene>_<time>_map.csv`: map seed, size, type, planet, source revision, station/zone/site positions, fields and hazards. Regenerate a reported map from its seed.

Compare stern-facing shares for attacks within firing reach using the order capture. The report groups periodic samples by ship type and uses the current attack target's bearing. Ion-disabled and cloaked samples are excluded.

```bash
python Tools/BattleAudit/battle_audit.py combat-facing BattleTelemetry/<scene>_<time>_ai_orders.csv Victory VictoryI VictoryII
```
- `Tools/BattleAudit/group_splits.py` — pace groups whose ships pass the same obstacle on opposite sides, from `plan` rows (`detour=`, `group=`): `python Tools/BattleAudit/group_splits.py BattleTelemetry/<scene>_<time>_ai_orders.csv`.
- `Tools/BattleAudit/Scenarios/` — repeatable scripted battles (fixed line-ups, fixed map seed) and one fixed-seed spectator battle for avoidance telemetry; see its `README.md`. Agents need the user's go for every Play Mode run.
- `Tools/BattleAudit/ship_hull_overlap.py` — ship hull overlap and its causes for one battle: `python Tools/BattleAudit/ship_hull_overlap.py BattleTelemetry/<scene>_<time>_ai_orders.csv [--json]`. Hulls are boxes (`HullHalfLength` × `HullHalfWidth` from the ship data) at the logged heading on the ship's own height span, every 1 s. Reads `<scene>_<time>_avoidance_holds.csv` beside the log (speed planning's "no safe timing" rows; clock and ship ids matched by position) and gives each overlap episode one cause: `sameDestination`, `standingMate`, `standingHull`, `movingHull`, `flyingMates`, `other`. `planner` = how often a named standing hull was rammed within 40 s and the share of route plans that are rebuilds; `rebuildNotes` = outcome of those rebuilds from the `plan` row's `ships=<hulls>/<hit at>/<ways round>/<outcome>;long=;refused=;build=;hit=;deep=` field (`notLogged` for logs older than 2026-12-14). `ship_overlap.py` is the older circle metric (navigation radii).
  - Exact inputs beside the log (logs from 2026-12-14 on; all optional, older logs keep the interpolated path and output):
    - `<stem>_avoidance_ships.csv` `time,orderTime,shipId,entityId,halfLength,halfWidth` → planner ship id → `entityId`; clock offset = median `orderTime - time`.
    - `<stem>_avoidance_holds.csv` extra columns `orderTime,entityId,repeat,rank` → hold time and reporter id taken as logged.
    - `<stem>_avoidance_contacts.csv` `time,orderTime,shipA,shipB,entityA,entityB,xA,zA,headingA,speedA,stateA,groupA,laneA,xB,zB,headingB,speedB,stateB,groupB,laneB,yA,yB` → `contacts` block (`yA,yB` = world heights, logs from 2026-12-15 on).
    - `<stem>_avoidance.csv` (one row per planning tick; `flatContacts` = pairs whose boxes overlap at any height; from 2026-12-22 `searches` = speed-plan searches run, `searchesOwed` = due ships left waiting by `MAX_SEARCHES_PER_TICK`) → tick lengths; `contacts.shipSeconds` = Σ(`planning` + `notPlanning`) × tick length.
  - `planner.idSource`: `ships` (ships file), `holds` (hold columns only), `position` (old clock/position match).
  - `contacts` (key absent without the contacts file), one contact row = one tick of one overlapping pair:
    - `tickSeconds` (median spacing of `_avoidance.csv` times, else contact times, else 0.2). A contact row lasts until the next planning tick, at most 0.5 s (ticks are 0.2 s apart at 1x, 0.21–0.27 s at 4x); without the tick file every row = `tickSeconds`. `pairSeconds`, `pairs`, `episodes` (gap ≤ 2 s), `episodeSeconds` median/p90/max in seconds.
    - `shipSeconds` + `shipSecondsSource` (`avoidance`, or `orderLog` = interpolated ship-seconds), `pairSecondsPer1000ShipSeconds`.
    - `states` (`bothFlying`/`oneFlying`/`bothStanding`; flying = not `Standing`), `relations` (`matesOnLanes`/`matesOffLanes`/`other`; mates = same non-zero group), `headings` among both-flying (`sameWay` ≤ 45°, `crossing`, `headOn` ≥ 135°): each `pairSeconds` + `share` of its own total.
    - `heights` (`sameHeight`/`otherHeight`: `yA`,`yB` within 1 unit or not; null without those columns), `flatPairSeconds` (Σ `flatContacts` × tick length; null without the column).
    - `shortEpisodes`: share of episodes and pair-seconds in episodes ≤ 5 s (below the 5 s sample log's resolution).
    - `warnings` (null without hold rows): earliest hold row of either ship naming the other within 25 s before the first contact tick (planner clock; a naming on that tick counts as after) → `warningSeconds` median/p90/max, `namedBefore`, `namedOnlyAfter`, `neverNamed`. `repeatShare` = % of hold rows with `repeat` = 1 (null for old holds).
    - `legacy`: the interpolated `pairSeconds` and per-1000 of the same battle.
  - `<stem>_avoidance_height.csv` (logs from 2026-12-15 on; one row per height shift transition) `time,orderTime,shipId,entityId,partnerId,partnerEntityId,side,shift,lead,outcome,seconds` → `height` block. `time` = planner clock, `orderTime` = `Time.time`; partner ids −1 = none; `side` `up`/`down`/`none`; `shift` = signed target offset; `lead` = s to first predicted contact (0 = touching); `seconds` = s since the ship's shift began (`released`, `held`, `extended`; else 0).
    - Outcomes: `shifted` (shift with warning), `late` (shift while touching), `extended` (target grew, same side), `noSide` (neither side free; flew on), `held` (way back blocked), `released` (returning to base height).
  - `height` (always present): `available` false without the file or rows → no other keys.
    - `assignments` = `shifted` + `late`; `late`, `lateShare` (% of assignments, null without), `extended`, `noSide`, `held`, `released`.
    - `unresolvedShare` = % `noSide` / (`assignments` + `noSide`); 0 when both are 0.
    - `side`: `up`/`down` counts among assignments. `shift`: median/p90/max of |`shift`| among assignments. `lead`: median/p90 among `shifted`.
    - `offBase` from `released` rows: `totalSeconds`, median/p90/max, `over30` (> 30 s); `openAtEnd` = ships whose last assignment has no later `released` (file order).
    - `perShipMinute` = assignments per minute of `contacts.shipSeconds` (same tick-file/order-log rule; null at 0).
- `Tools/BattleAudit/ai_order_churn.py` — enemy AI order churn, one table row per battle: `python Tools/BattleAudit/ai_order_churn.py BattleTelemetry/<old>_ai_orders.csv BattleTelemetry/<new>_ai_orders.csv`. AI orders are `issued` rows with `issuer=executor`; `attackMove`, `attackLeg`, `attackHold`, `plan` and `turn` rows are ship-internal steps, never orders. `kept` rows are attempts the order filter refused. Reads `objectiveSwitch`/`stateSwitch` from the `_ai.csv` beside it.
- `Tools/BattleAudit/battle_gates.py` — enemy AI gates for one battle, one pass/fail row per AI (home mine, order churn, early/state switches, zone reinforcement, armada answer switches, engage-then-lose pull-back) plus losses by cause: `python Tools/BattleAudit/battle_gates.py <yyyyMMdd_HHmmss> [--dir <BattleTelemetry dir>]` (or a path to the `_ai.csv`). Gates without telemetry rows print `n/a (no rows)`.
- `BattleTelemetry/Battle_<time>_fire.csv` (Editor and Development builds) — why ready mounts did or did not fire, per faction, unit and weapon: `faction,unit,weapon,step,count,seconds`. Steps (`WeaponFireStep`): `NoTarget` (nothing in range and arc), `StaleRetarget` (batched pick redone live), `TurnStarted` (`seconds` = summed turret turn time), `TurnDropped` (target gone or out of reach after the turn), `Refused` (target but no salvo), `Started` (salvo fired). A low `Started` share with many `NoTarget` → range/arc; long `TurnStarted` seconds → slow turrets.
- `Tools/BattleAudit/fleet_report.py` — enemy AI fleet report per AI and 10-minute window: ships bought by unit with fleet job and grade (`Assets/Settings/Data/AI/FleetJobs`) and purchase path (`path=`, else a timing guess marked `approx`), credits, bank and income, purchase/live capacity and wait reasons, purchase → landing wait and units never landed, spawn heading against its target, fleet plan tier/wave/have-want, platform placement (`placementDeferred`, `defensePlacementBlocked` split, `platformPlaceDropped`, placements by source, zones inside a hazard from the `_map.csv`), `fallbackJobFull`, `landingHeldForStronger` and `groupRoster` rows: `python Tools/BattleAudit/fleet_report.py <yyyyMMdd_HHmmss> [--dir <BattleTelemetry dir>]`. Rows a log lacks print `n/a (no rows)`.
- `Assets/Scripts/Services/Timing/BattleProfilerMarkers.cs` — `Battle.*` markers used in captures.
- Unity MCP tools (Pipeline 1.0): `script_eval` (`code` or `file`), `global_render_audit_profiler`, `console_get`; CLI `unity command editor status --json`.

## Procedure

### Player-build trial

Scripted and spectator battles in a development player, for numbers the Editor distorts. Results: `Logs/BattleScenarios/<runName>_<scenario>_<off|on><run>/` (`scenario.json`, `manifest.json`, `player.log`, copies of the telemetry CSVs).

1. Build through the open Editor (git-ignored output; Play Mode stopped, no test run):

```bash
unity command build run --target StandaloneWindows64 --output-path Builds/DevTrial/EmpireAtWar.exe --options '["Development","DetailedBuildReport"]' --confirm true
unity command build status --json   # poll until "completed"; add --dry-run true to the first command to validate only
```

2. Run `<player.exe> [runs] [runName] [scenarios...]`; scenarios default to `scenarios dreadnoughts spectator`, each with height separation off and on, on the seeds of the scenario files:

```bash
Tools/BattleAudit/Scenarios/run_player.sh Builds/DevTrial/EmpireAtWar.exe 2 h3
```

3. Read:

```bash
python Tools/BattleAudit/ship_hull_overlap.py Logs/BattleScenarios/h3_scenarios_on1/Loading_<time>_ai_orders.csv
python Tools/BattleAudit/Scenarios/contact_seconds.py Logs/BattleScenarios/h3_scenarios_off1,Logs/BattleScenarios/h3_scenarios_on1
```

- The player reads `--eaw-scenario <json> --eaw-out <folder>`, forces battle log files on and a 1600×900 window for that run (neither is saved), and quits with `0` done or `1` failed. Without the arguments it is a normal player.
- One battle at a time: the player and the Editor write to the same `BattleTelemetry` folder. No Play Mode battle during a run.
- `contact_seconds.py` reads the original CSVs in `BattleTelemetry`, not the copies.

### Full-match FPS history

- Normal Editor and Development Player battles automatically append one row per 60 sampled seconds and a final partial window on end/teardown. Loading, in-game pauses and the transition into running are excluded. Balance simulations are excluded. An unclean exit loses the unfinished window.
- **Tools → Empire At War → Diagnostics → Performance → Open FPS History Folder** opens `Application.persistentDataPath/BattleCaptures`. Open `fps_history_editor.csv` or `fps_history_player.csv`; filter by `run_id` and plot `avg_fps` or `max_ms` against `end_running_s`. For a spike, read its `worst_at_running_s` and count of frames strictly over 50 ms. Running seconds exclude paused time.
- Average FPS = sampled frames ÷ sum of their unscaled durations. For a whole match, divide total frames by total `window_s`; never average window FPS or percentiles. Window p95/p99 are nearest-rank frame times: upper bounds in 0.25 ms buckets below 100 ms, measured durations for the slow tail. Max is measured directly.
- Use `worst_observed_utc` and `worst_completed_unity_frame` to find the corresponding `completed_unity_frame` in an overlapping detailed battle CSV. Unity frame numbers are not native Profiler indices. Hardware, revision/build, map seed, resolution, quality, VSync, target FPS, memory and entity count give comparison context. Settings and workload are end-of-window snapshots. `profiler_frames` and `detail_capture_frames` identify overlap. Different cameras, rendering ablation or Inspector activity can still invalidate a comparison.
- To include previous captures, run the following with one or more capture/archive directories. It writes one row per detailed capture or automatic window, sorts chronologically, and deduplicates copies. Older CSVs cannot reconstruct unrecorded gameplay. `kind` distinguishes detailed windows from the automatic series; don't add overlapping windows together.

```sh
python3 Tools/BattleAudit/battle_audit.py history "/path/to/BattleCaptures" Docs/Audits > fps-history-export.csv
```

### Rolling hitch capture

- Ordinary Editor and Development Player battles automatically save `BattleCaptures/Hitches/hitch_<run_id>.csv` when a completed frame's unscaled duration **exceeds 50 ms**. Open the FPS History Folder and use the `run_id` from the history row. No hitch → no file. Release Players and balance simulations do not run this capture.
- Each trigger (`is_hitch=1`) keeps up to 30 preceding and 30 following frames of running gameplay. Overlapping intervals are merged; frames appear once, in order. A gap means those frames were outside the selected intervals or the battle was paused. Starting or ending a battle can shorten a window. Pausing flushes available context; FPS history and hitch capture both skip the interval spent arming or resuming the recorder.
- `frame` is the **completed Unity frame number**: match it to `worst_completed_unity_frame` in FPS history. `seconds` is the observation time since application startup. The remaining columns use the detailed capture's units and marker names. Missing supported-counter samples are `unavailable`. `completed_unity_frame` is supplied by the combat coordinator; a missing workload sample has zero-filled workload columns.
- For the ten slowest triggers, inspect CPU main/render time, GPU time, GC bytes, and the largest custom marker scopes relative to preceding non-hitch frames:

```sh
python3 Tools/BattleAudit/battle_audit.py hitches "/path/to/BattleCaptures/Hitches/hitch_<run_id>.csv"
```

- Marker times are inclusive, CPU times can include waits, and GPU samples can arrive late. Use the native Profiler for call stacks or uninstrumented work. A hitch CSV is a selected sample: never use it for average battle FPS.
- Formatting and file writes run off-thread. One 64-frame batch can write while the next fills. If both fill, `capture_write_wait_ms` shows how much of the completed frame the sampling thread spent waiting for the writer. Isolated windows flush after their tail; a normal pause/teardown drains pending writes. An abrupt process exit can lose the unfinished batch.

### Rendering ablation

1. Start a battle. Use the same map seed, nebula variant, camera pose, preset, resolution and battle workload for comparisons. Close Scene view (triangle counters are Editor-wide).
2. Run `unity command render_audit_ablation --json`, or **Tools → Empire At War → Diagnostics → Performance → Rendering Ablation (Up to 208 Seconds)**. Requires an existing running, unpaused battle; finish any other Render Audit capture first.
3. Each phase settles for 2 s and samples for 6 s. Baseline then ten off/restored pairs: decor, field rocks, all rocks, nebula, stars, hazards/dust, fog, post-processing, directional shadows and combined. Each restored sample brackets its toggle with the preceding enabled sample.
   - Maps with hazards append five phases over the largest hazard at the current gameplay camera height: baseline, nebula off/restored, hazards/dust off/restored. Maps without hazards retain the original 168 s capture.
   - Each result records `hazard_screen_coverage` (0–1): a 32×18 viewport ray grid against the gameplay SDF at the top sheet height. This estimates body coverage, excluding wisps and occlusion; metadata records the hazard camera position. The original camera pose is restored after capture.
4. Read `Logs/RenderAudit/<timestamp>-ablation/ablation.json` and `capture-status.json`. Metadata includes actual map seed, source revision/dirty and untracked paths, nebula variant, camera, quality, resolution, graphics API and device. JSON numbers use invariant culture. Missing GPU timing is `null`, never zero cost.
5. Cancel with `unity command render_audit_ablation_cancel --json`. The tool leaves Play Mode running. A paused battle or 20 s without advancing a phase interrupts the capture and restores its toggles.

- FPS/mean/p95 use rendered-camera frame intervals. GPU timing uses `FrameTimingManager`; compare supported measurements only. Battle simulation continues, so workload growth can bias later phases.
- This Editor tool does not establish Development Player or historical-build results. Those require the same setup in separately identified Players. Mac capture is deferred by user request on 2026-10-29.

### 1. Check state and workload
`unity command editor status --json` must report `playMode: playing`. Then record the workload and start the CSV in one `script_eval`:

```csharp
EmpireAtWar.Platform.Diagnostics.BattlePerformanceCapture.StartCapture();
return new {
    paused = UnityEditor.EditorApplication.isPaused, timeScale = UnityEngine.Time.timeScale, time = UnityEngine.Time.time,
    weapons = UnityEngine.Object.FindObjectsByType<EmpireAtWar.Battle.Combat.WeaponComponent>(UnityEngine.FindObjectsSortMode.None).Length,
    squadrons = UnityEngine.Object.FindObjectsByType<EmpireAtWar.Battle.Entities.Squadrons.Squadron>(UnityEngine.FindObjectsSortMode.None).Length,
    ships = UnityEngine.Object.FindObjectsByType<EmpireAtWar.Battle.Entities.Ships.Ship>(UnityEngine.FindObjectsSortMode.None).Length,
    utc = System.DateTime.UtcNow };
```

### 2. Detailed battle CSV (10 s or 60 s, no Profiler)
1. From the same Performance menu choose **Capture Battle (60 Seconds)** for intermittent problems, or **Capture Battle (10 Seconds)** for a focused snapshot. **Stop and Save Battle Capture** exports a partial run. From code: `BattlePerformanceCapture.StartCapture(60)`. Wait for `battle_<yyyyMMdd_HHmmss_fff>_summary.txt` in the FPS history folder (UTC timestamp of step 1).
2. Create `Logs/BattleAudit/<yyyyMMddTHHmmZ>/` (UTC) and copy the `.csv` and `_summary.txt` there.
3. Compare with the audit baseline and the previous run:
   ```bash
   python Tools/BattleAudit/battle_audit.py csv Logs/BattleAudit/<run>/battle_<id>.csv Logs/BattleAudit/<previous>/battle_<id>.csv Logs/BattleAudit/20261011T1412Z/battle_20261011_141152_737.csv
   ```
   Output: nearest-rank median/p95, mean, max, and spike frames (frame > 50 ms, navigation > 10 ms, squadron/ship orders > 6 ms, GC > 1 MB). Export starts after the last frame is sampled. The export itself can slow a subsequent frame in the automatic history.

### 3. Profiler (90 frames, regular)
1. `render_audit_profiler` with `frames: 90`, `timeout_seconds: 120`. Output: `Logs/RenderAudit/<timestamp>-profiler/` (`profiler.data`, `profiler-summary.json`, `capture-status.json`).
2. Wait until `capture-status.json` is `completed`.
3. Summarize:
   ```bash
   python Tools/BattleAudit/battle_audit.py profiler Logs/RenderAudit/<timestamp>-profiler/profiler-summary.json
   ```
   Output: frame index range, CPU main / GPU median and p95, top-20 main-thread self markers (per-frame mean over top-40 lists).

### 4. Allocation stacks (24–80 frames)
1. Enable GC call stacks:
   ```csharp
   var p = typeof(UnityEditorInternal.ProfilerDriver).GetProperty("memoryRecordMode",
       System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
   p.SetValue(null, System.Enum.Parse(p.PropertyType, "GCAlloc"));
   return p.GetValue(null).ToString();
   ```
2. `render_audit_profiler` with `frames: 40` (80 to catch rare bursts). Wait for `completed`.
3. Restore immediately: same `eval` with `"None"`.
4. Read the frame range (`battle_audit.py profiler …` first line), then generate and run the decoder:
   ```bash
   python Tools/BattleAudit/battle_audit.py decoder allocations <first> <last> Logs/BattleAudit/<run>/decode-allocations.cs Logs/BattleAudit/<run>/allocation-stacks.json
   ```
   Run `script_eval` with `file` set to the `.cs` (`timeout` 90 s). Output: total bytes/calls, KB per frame, top methods by bytes; also written to `allocation-stacks.json`.
5. The first resolved method is often a framework method (`String.Concat`, `Object.Internal_CloneSingle`, `MulticastDelegate.CombineImpl`). Find the game caller with a custom decoder that keeps 6–14 resolved stack frames and filters on that method (examples: `Logs/BattleAudit/20261011T1650Z/decode-*.cs`). If the game frame is the method's opening line, inspect its IL for `newarr`/`newobj`/`box` (e.g. `params` overloads such as 5-argument `Mathf.Max`).

### 5. Attribute spikes and callers
- Who calls a marker, per frame:
  ```bash
  python Tools/BattleAudit/battle_audit.py decoder callers Battle.Navigation.Plan <first> <last> Logs/BattleAudit/<run>/decode-navigation.cs
  ```
  then `script_eval` with `file`. Works for any marker name (`Battle.Squadron.UpdateOrder`, `GameObject.ActivateAwakeRecursively`, …).
- Periodic spikes (same cost every N frames) usually mean timers in lockstep: list the CSV column per frame and check its period.
- Live state via `script_eval` + reflection (after captures finish): ship order states (`Ship._orders._stateMachine.CurrentState`), navigation queue (`ShipNavigationService._planQueue`), queued ships (`ShipMoveComponent._hasQueuedPlan`).
- Check the console: `console_get` with `level: warn` (includes errors).

### 6. Write results
1. `Logs/BattleAudit/<run>/analysis.md` (Logs is git-ignored):
   - `Setup`: source commit, battle time, unit counts, capture files and frame ranges, time GC recording was restored.
   - CSV table against the audit baseline and previous run (median / mean / p95 / max).
   - Profiler hotspots, allocation findings, spikes with their attributed cause.
   - `Open items`, ranked by measured cost.
2. Vault: add a dated line with the key numbers and an evidence link to `TODOs/Optimization/Battle_CPU_Fixes_Plan.md` (Phase 9), plus any new open items as unchecked tasks. Follow AGENTS.md plan lifecycle.
3. Report to the user: headline frame time vs baseline, what changed, new bugs found, decisions needed.

## Baselines
- Known exclusion: `battle_20261029_213652_704` contains a 4.138 s outlier from a contaminated Editor capture. Keep the row for auditability; exclude it from gameplay baselines. The [retained investigation](../../Docs/Audits/2026-10-29-Live-Battle-CPU/analysis.md) identifies `battle_20261029_213712_952` as the main sample.
- Audit: `Logs/BattleAudit/20261011T1412Z/battle_20261011_141152_737.csv` — 105 ms frame median, 52,310 candidates/frame.
- Run history: `Logs/BattleAudit/2026101*` folders, each with `analysis.md` or `recapture.md`.

## Continuous attribution instruments

- [Hitch, allocation and memory instruments](Attribution.md): continuous CSV columns, native flight recorder, allocation sweeps, memory growth and repeatable Editor/Player procedure.
- `battle_audit.py allocations <ranking.json> <stacks.json> ...` merges sampled allocation callers; `memory <before.json> <after.json> <diff.json>` compares type/owner totals.
- `battle_audit.py compare <editor-dir> <player-dir> <out.json>` compares hitch size/period; `report <run-directory>` writes `analysis.md` from saved evidence.
- Rolling windows now trigger on >50 ms **or >=8,000,000 GC bytes**. `is_hitch=1` means either condition. Never infer average battle FPS from this selected sample.
