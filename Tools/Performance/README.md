# CPU investigation tools

- Temporary diagnostic entry points compiled in memory by Unity Pipeline. Sources stay outside `Assets`; no domain reload is needed to run them.
- These profile operations, not automated tests. Repository test restrictions still apply.
- Follow `Tools/BattleAudit/README.md` for Play Mode ownership and one active capture at a time. The user explicitly authorized starting/stopping the crowded battle for the 2026-10-30 investigation.
- Reports: `Logs/LateBattleCpu/`. Retained evidence: `Docs/Audits/2026-10-30-Late-Battle-CPU/analysis.md`.

| Source / entry | Purpose |
|---|---|
| `ProfileShotPrefabs.Main` | Actual prefab Instantiate/Reset timings in an isolated Edit Mode preview scene |
| `ProfileShotNativeComponents.Main` | Native component ablations on disposable preview templates |
| `ProfileShotTransformFence.Main` | Independent-hierarchy transform-job fence control; separates clone and completion time |
| `ProfileShotPopulation.Main` | Registration scaling with stopped native-only populations; memory deltas are global, not per object |
| `SetupCrowdedBattle.Launch` | Full Small seed 1875278133, Republic / UltraHard Separatist; DestroyOpponentBase objective |
| `SetupCrowdedBattle.Prepare` | Cheats: both stations level 5, 1M credits each, 120-population human fleet |
| `SetupCrowdedBattle.StressFleets` | Additional adopted enemy ships/squadrons toward 80 ships / 320 squadrons; deliberately bypasses ordinary enemy cap |
| `SetupCrowdedBattle.Engage` / `Status` | Orders human fleet toward enemy base / reports current counts and battle state |
| `SetupCrowdedBattle.ArmPrewarmDelayed` | Requests 12 extra cached shots per currently used prefab after 3 game seconds, so a profiler can start before the real ordered Tick creates them |
| `ProbeLiveShots.Main` / `Start` | Actual unfired clone per frame in a running battle; Start returns before completion for overlapping profiler capture |
| `DecodeShotAwake.Run(first,last)` | Raw Awake/Copy/Produce attribution by prefab and creation source; select the exact new capture range |
| `ProfileTeamAi.Launch(n)` / `Status` / `Start(warmup, seconds)` | Shared Team AI scaling: Full Large seed 1875278133, human + `n` UltraHard AIs (odd = enemy team, even = ally team); writes AI marker mean/p95/p99/max per frame, starvation and executed units to `Logs/TeamAiProfile/ai{n}.json` |
| `ProfileEnemyAiUnits.Start(path, unitMs, frameMs)` / `Remote("Stop")` | Running battle: wraps every `EnemyAiScheduler` work unit with a stopwatch; writes units over `unitMs` and frames over `frameMs` with their `EnemyAI.*` marker breakdown to `path` (CSV) |
| `TraceSystemSpikes.Start(path, thresholdMs, targets)` / `Remote("Stop")` | Running battle: Profiler on; every main-thread sample whose name contains one of the comma-separated `targets` (e.g. `EnemyProductionService.Tick`) and takes ≥ `thresholdMs` is written with its child-marker tree (children ≥ 0.5 ms, 8 levels). Shows which build, load, instantiate or font call made a system spike |
| `TraceSyncAssetLoads.Start(path)` / `Remote("Stop")` | Every Addressables load (`InternalIdTransformFunc` hook) with frame, `sync`/`async` and game callers; start before `StartBattle`. Editor "Use Asset Database" mode still lazy-reads prefab dependencies on first render, which this does not see |
| `ProfileCaptureGeometry.Main` | Paired same-frame registry scans with live versus refresh-scoped geometry; validates identical strength values |
| `StripModelMuzzleFlashes.Inspect` / `ApplyPrefabs(paths)` / `VerifyReferences(paths)` | Audits model-embedded Flash objects and mesh subassets; removes authored prefab copies and stale fog bindings after model reimport; verifies affected prefab references |

```powershell
unity command script run --file Tools/Performance/ProfileShotPrefabs.cs --entry ProfileShotPrefabs.Main --json
unity command script run --file Tools/Performance/SetupCrowdedBattle.cs --entry SetupCrowdedBattle.Status --json
unity command script run --file Tools/Performance/DecodeShotAwake.cs --entry DecodeShotAwake.Run --args '[0,301]' --json
```

- `SetupCrowdedBattle` mutates only the active runtime battle. Do not invoke it during an existing user-owned match without authorization.
- Wait at least 60 seconds after stress spawning before the diagnostic capture. Keep state `Running`; an ended or paused battle does not service its normal prewarmer.
- Profiler indices accumulate across recordings unless explicitly cleared. Read the loaded recording's first/last indices; never assume a later recording starts at 0.
- Original M2 artifacts are not present locally. Windows results and synthetic controls do not establish the historical M2 root cause or a matched frame-rate improvement.

- `ModelMuzzleFlashPostprocessor` strips embedded `*Flash*` nodes and unused flash mesh subassets from imports under `Assets/Art/Models`. It preserves child muzzle transforms and their world poses. Actual effects in `Assets/Prefabs/Vfx` are unchanged.
- For existing assets, retain the `Inspect` prefab-path list before introducing/revising stripping. Reimport the models, then pass those paths as a single string-array argument to `ApplyPrefabs` and `VerifyReferences`; inherited objects disappear through import without unpacking prefab instances. Save and inspect Console errors after mutation.
