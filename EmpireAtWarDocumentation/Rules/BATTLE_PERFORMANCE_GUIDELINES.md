---
type: engineering-reference
system:
  - battle-rendering
  - vfx
  - quality
  - fog-of-war
  - battle-cpu
verified: 2026-10-30
verification: "Nebula/hazard/settings source, Unity compilation, saved
  bindings/import and isolated nebula render comparison verified. ARM64 IL2CPP
  Development Player build succeeded; BuildInfo, repaired ad-hoc signature and
  M2/Metal launch checked. Xcode 27.1 Metal System Trace and XML export analyzed
  for one user-prepared hazard workload. Matched capture conditions, isolated
  per-draw budgets and acceptance remain unverified. Prior decor/fog evidence
  retained. No automated tests run. CPU changes source-reviewed and Unity
  6000.4.7f1 Windows compilation/import checked 2026-10-30; selection shader
  messages/binding checked. Tests, Play Mode and matched CPU captures not run.
  Follow-up: user-authorized crowded Windows Editor battle and actual prewarm
  capture, paired capture-geometry scans with identical tallies, geometry
  snapshot and target-lifetime source/import/compile checks; post-fix Console 0
  errors, Editor stopped on clean MainMenuScene. Automated tests not run;
  historical M2 causes unreproduced. Review follow-up 2026-10-30: 4 ms loading
  prewarm and next-tick full capture refresh source-reviewed/imported/compiled;
  new Capture regressions authored but not run. Earlier shader-warmup
  keyword-space Console errors remain; no new errors after refresh.
  Shader-warmup follow-up 2026-10-30: reproduced 28 native keyword-space errors,
  removed broad warmup, and verified fresh/restored Windows Play Mode startup
  with 0 new errors; GameFlow 153 passed before/after, Combat 220 and Capture
  101 passed. Mac not run."
tags:
  - flag/important
---
# Battle Performance Guidelines

## Goal

- Preserve battle rendering correctness while changing culling, LOD, quality and VFX.
- `flag/important`: prevents regression to offscreen decor submission, incorrect particle blending and unsafe fog-job teardown.

## Rules

- Read live owners and saved assets before applying this reference; repository `AGENTS.md` remains authoritative.
- Keep decor instanced: `DecorAsteroidRenderer` owns instancing-enabled material copies and `Graphics.RenderMeshInstanced`; release owned copies on reconfiguration/destruction.
- Cull transformed world AABBs, including both source and LOD mesh bounds. Keep intersecting bounds visible; center-only tests reject visible edges.
- Cull cells first; skip per-instance plane tests only when the whole cell is inside. Distance and LOD selection still apply per instance.
- Gameplay field rocks retain GameObjects, fog and navigation; they have no colliders (`AsteroidFieldVolume` cylinders block ships). Their render LODs are separate from decorative instances.
- Field rocks: no `MaterialPropertyBlock`, no material clones; keep `DOTS.hlsl` in every `AsteroidLit.shader` pass → GPU Resident Drawer and SRP Batcher keep batching them.
- Migrate particle materials by effective blend/alpha/UV/tint/queue behavior. Shader-name replacement alone does not establish visual equivalence.
- Particle casters are disabled by the current recovery policy; do not extend that decision to ship/wreck mesh shadows without scoped evidence.
- A scheduled fog write owns its NativeArray/pixel data until completion; synchronize before reads, mutation, upload or disposal.

## Implementation

### Decor and field rocks

- `DecorAsteroidRenderer.cs`: 1,000-unit cells; batch size 511; cell bounds enclose transformed instance bounds.
- Saved `SceneContext.prefab`: debris distance 2,200; medium 5,000; large 12,000; LOD distance 1,000 world units. These are current decor settings, not universal rendering budgets.
- `DecorAsteroidCell.Add`: transform mesh center and sum absolute transformed extent axes; include rotation, scale and mesh-local transform.
- Medium/large field prefabs switch at 0.08 relative screen height; final LOD threshold 0 keeps distant rocks visible.
- Both field LODs reference `RockyPack_Surface.mat` (GUID `afc83477fa8442d4bbc39197b0400333`, shader `EmpireAtWar/Environment/Asteroid Lit`); do not restore the historical mining-glass assignment.
- Spin (2026-12-25): field and ring rocks rotate in the vertex shader (`AsteroidRotation.hlsl`): local Y, 1–4°/s, speed and direction hashed from world position; no per-frame CPU work. Follows `_Time` → pause freezes it.
- Spin culling: `AsteroidSpinBounds` pads local bounds for any Y angle. Field rocks: `SpinningAsteroid` sets `Renderer.localBounds` in `Awake` (not serialized). Ring: `DecorAsteroidCell.CullingBounds`.
- `Mesh.bounds` and `DecorAsteroidCell.InstanceBounds` stay unpadded → `DecorAsteroidOcclusion` values unchanged.
- `AsteroidLit.shader` = URP 17.4 `Lit.shader` forward + depth passes with wrapped vertex functions, no `ShadowCaster` (rocks cast no shadows) → recheck its pragmas on a URP upgrade.

### Quality and post-processing

- `MatchNebula` bakes the selected variant at 128 samples into a 4096×2048 ARGBHalf RT; normal battle views draw a depth-tested impostor after the skybox (`Transparent-440`). Camera angles >1° from the bake direction use the live volume at 48/48/64/96/128/128 samples by quality. Keep 128 as a temporary bake override; restore current live quality in `finally` and reapply on quality changes without rebaking. Verify cinematic cost separately.
- `NebulaImpostor` owns and disposes its RT, mesh, material and quad; temporary bake camera isolates the volume on layer 31 and restores its original layer. Bake log measures CPU submission, not GPU duration.
- Hazards (2026-12-06): `HazardCloud` draws one flattened EaW GeoSphere per zone (`NebulaHazardSphere.shader`: additive, `Cull Off`, Transparent-50, 2 wrap samples per pixel) → 1 draw per zone on every quality level. The 2/2/3/5/5/5 SDF sheets, `SpaceHazard.shader`, `HazardNoiseBuilder` and `HazardNoise.png`/`HazardWarp.png` are deleted. Overdraw = front + back faces over the zone footprint; unmeasured on Mac.
- Graphics settings expose nebula visibility, 50–100% render resolution and supported Bilinear/FSR 1/STP. Apply scale/filter to owned runtime pipeline copies; restore originals on disposal. Do not save user scaling into preset assets.
- STP uses `renderScale` in installed URP 17.4; retain its resolution slider. DLSS/FSR 2 remain unshipped until supported activation/configuration is established; do not assume internal `Upscaling` selection is a public pipeline API.
- Quality names in current project: 0 Performant, 1 Low, 2 Balanced, 3 High Fidelity, 4 Ultra, 5 Cinematic.
- `PerformantPostProcessing` enables its serialized Volume only at index 0; other quality levels and component disable turn it off.
- `SceneContext` binds a global priority-100 sparse `PerformantVolumeProfile`: bloom Quarter / max 3 iterations / HQ false; motion-blur intensity override 0.
- Planet atmosphere (2026-11-19): `Battle.unity` `Planet Atmosphere` global Volume, priority 50, swaps a sparse per-biome grade (WhiteBalance + ColorAdjustments filter/saturation only). URP bakes both into the existing grading LUT → no extra pass. Never override exposure/contrast/bloom there; base profile (priority 0) and Performant (100) own them → [[Done/Features/Planet_Biome_Atmosphere_Plan]].
- Check the effective camera volume stack after quality switching. A pipeline profile can be overridden by a scene volume; saved profile values alone do not establish runtime behavior.

### Particles and fog

- `ParticleRecoveryBuilder` converts nine known shared materials; eight use `EmpireAtWar/Vfx/Particle Legacy Unlit`, double-multiply uses standard URP settings.
- Compatibility shader preserves legacy premultiply vertex-alpha multiplication and alpha/additive output-alpha clamping; retain texture transform, tint, queue and soft-particle behavior.
- Bolt prefabs (`Projectile`, `DualProjectile`, `QuadProjectile`): renderer `minParticleSize` 0.003 (viewport fraction) keeps far-zoom bolts visible. Editor render, FOV 60, 1080p, medium bolt (3×1.5): 1600 u → 4 px at 0.48 brightness without the floor, 12 px at full brightness with it; 400 u unchanged. 0.004 already enlarges close-up bolts (40 → 50 px). Clamp applies to Stretch billboards. 2026-11-22.
- Line beams (`HeavyLaserBeam.shader`, `LaserProjectile`): no renderer size floor → vertex shader widens to 3 px around `_BeamStart`/`_BeamEnd` (set by `BeamVisuals`) and fades the HDR core by authored coverage, so far beams read as their colour, not a white line. Pixel size uses `abs(UNITY_MATRIX_P[1][1])`: the sign flips when rendering into a texture (D3D). 2026-11-29 → [[Review/Bugs/Shield_And_Beam_Vfx_Fixes]].
- `FogOfWarSystem.Update` schedules the write; `LateUpdate` completes it before texture Apply. `FogVisibilityGridModel` completes pending work before direct access and disposal.
- A synchronous grid read between scheduling/upload forces completion and can reduce worker overlap; preserve correctness and measure callers before changing scheduling.

### Ship pathfinding

- Line repair: if a blocking disk covers the next internal corner's incoming tangent contact, retain the selected winding, unlink that corner and insert the blocker in the same repair. Otherwise insertion/removal can recreate the same pierced leg. Preserve endpoints/zero-radius corners and recheck the new adjacent geometry.
- Verified 2026-11-15: six seeded/mirrored code-3 regressions failed before the fix; Navigation 280/280 passed after it. Evidence and live acceptance → [[Done/Bugs/Ship_Tangent_Line_Repair_Loop]].

- Arc winding: use the sweep nearest the funnel's angular hint; a hint below 180° can legitimately require a tangent arc above 180°. A hard `SweepHint > π` gate removed the captured battle's 187.92° arc (hint 177.78°).
- Arc repair: keep original-circle prefixes/suffixes only when their tangent contacts lie on the repaired arc; retain their individual hints. Unconditional copies can remove the inserted blocker and restore the same blocked arc.
- Job diagnostics must use native output storage (`NativeReference<int2>` for repair count/limit); `.RunByRef()` does not guarantee scalar output writeback through the Unity native runner. Preserve Editor/Development-only snapshot capture.
- Verified 2026-11-15: captured battle input plus mirrored reinsertion regressions; Navigation 270/270 passed, explicit tests excluded. Live acceptance and evidence → [[Done/Bugs/Ship_Tangent_Arc_Repair_Loop]].

- Heading continuity (2026-11-15): plan from actual hull forward, independently check handoff alignment, and retain bounded yaw recovery until aligned. A lower speed alone does not justify snapping to the tangent; brake on the checked route, align at rest when necessary, then rebuild the remaining speed profile. Preserve exact tangent following on feasible aligned routes.
- Sharp corners are stopping boundaries during both normal motion and replan/recovery braking. Insufficient stopping distance → stop at the checked corner; never integrate onto its outgoing leg with residual momentum.
- Overlapping-disk repair: preferred insertion winding can lack adjoining tangents and alternate blockers until code 3. Try the opposite winding only when both adjoining tangents exist; keep all subsequent line/arc clearance checks and the bounded repair budget.
- Editor/Development builds only: `ShipTangentFailureSnapshot` retains four JSON inputs in `Application.persistentDataPath/ShipNavigationFailures`, including failed collapsed attempts. IDs are build/frame/service registration; repair metrics describe the final pass. Replay reconstructs operation order; no historical-log attribution is implied. Retention bounds file count, not geometry size.
- Evidence: mirrored code-3 regressions failed before correction; EditMode `Navigation` 260/260 and `Ships` 209/209 passed, explicit tests excluded. Runtime/online acceptance → [[Done/Bugs/Ship_Rotation_Snaps_And_Tangent_Failures]].

- Spawn-overlay reachability: cache by graph identity + captured station origin + immutable cell-array identity. Force a fresh batch on selection; inspect topology every 1 s. Never run full spawn validation per raster cell.
- Schedule the bulk mask asynchronously, poll `IsCompleted`, then `Complete` before reading results. Complete before buffer reuse/resizing or graph disposal. Movement queries may change the shared graph origin; publish only the captured matching origin/grid result.
- Use disk buckets for in-map point overlap tests while preserving strict radius math; keep outside-map fallback because buckets omit fully external disks. Initial triangulation remains synchronous. Source-reviewed 2026-11-14; full compile blocked by unrelated UI test errors, runtime savings unmeasured → [[Done/Optimization/Spawn_Grid_Overlay_Performance_Plan]].

- Cache each triangle graph by map bounds, exact clearance, height-filtered obstacle disks and hazard-source identities. Movement-only changes reuse that graph with a new origin.
- Share the hazard cost raster across clearance layers. Keep raw ship height filtering and destination reservations in `ShipNavigationService`.
- Route geometry (2026-11-13, source/Unity compilation verified): `ShipTangentRouteJob` builds exact line/circular-arc pieces around inflated disks. Keep disk identity through triangulation and persistent disk buckets per graph layer.
- Tangent legs **and arcs** can intersect a non-corner disk after tightening the polygon corridor. Query both analytically and repair locally; corner-circle clearance alone is insufficient for overlapping field disks.
- Hazards are soft A* costs. Funnel smoothing may clip hazard edges; keep the direct-shortcut penalty check, never restore midpoint staircases or route-cost rejection.
- `ShipRouteSpeedProfile`: acceleration = maximum speed / 1.5 s; arc cap = yaw rate in rad/s × radius. Follower uses exact tangent yaw and signed curvature for banking; replans preserve speed while braking to a lower cap.
- Escape leg stays unchanged unless a clear fillet can trim its original adjoining lines. Start arcs require disk and map-extrema checks; rejected start arc → turn in place. A goal closer than stopping distance forces a safe endpoint stop.
- Performance and network improvement remain unmeasured. Navigation/Ships tests and explicit archetype sweeps are authored/unrun; acceptance owner → [[Done/Bugs/Ship_Route_Curvature_Plan]].
- Compare graph builds, A* searches and nearest-reachable queries with the existing `NavigationGridBuild`, `NavigationPathSearch` and `NavigationNearestReachable` markers. Record layer count, triangles, persistent memory and frame times before changing clearance grouping.

### CPU scheduling and snapshots

- Enemy placement: reject bounds, vision, area, hazard and structure exclusions before checking a per-search snapshot of threat disks. Run physics clearance last.
- Share placement and scout results per AI per frame. Invalidate before another query can reuse a spot consumed by a structure build. Revalidate a last good placement before scanning again.
- Same-seed restored Editor battle: 12 full map scans peaked at 3.30 ms, and enemy production tick peaked at 4.55 ms. No failure cooldown was needed. Baseline and restored workloads differ → [[Done/Optimization/Enemy_Production_CPU_Spike_Plan]].

- Capture-strength predicates snapshot center/radius once per due area via the sampler preparation callback. Refresh on each scan so moved/resized geometry remains correct; do not repeat Unity site-transform reads per unit.
- Budget target searches, but validate model target lifetime before every pilot tick. Dead Attack/Guard targets stop; dead opportunistic engagements disengage and resume their course, including Hunt. Cached view transforms must not outlive their target.
- Profiler frame indices accumulate across captures. Use exact ranges or explicitly clear an idle buffer after saving; top-40 summaries cannot recover uninstrumented descendants. Reproduction/verified CPU evidence → `Docs/Audits/2026-10-30-Late-Battle-CPU/analysis.md`.

- Source/Editor compile verified 2026-10-30; runtime speedup unmeasured. Historical evidence → [[Done/Optimization/Late_Battle_CPU_Fix_Plan]]. Open investigations → [[TODOs/Optimization/Battle_CPU_Performance_Plan#Late-battle CPU follow-up]].
- Interval timers alone do not bound overloaded-frame work. Squadron orders cap 64 visits / 32 updates per frame; ordinary capture sampling caps 4 visits / 2 area refreshes. `CaptureStrengthSampler.Add` / `Invalidate` require every area to refresh on the next tick, bypassing deadlines/caps before capture progresses; subsequent ticks resume limits. Preserve elapsed time without replaying missed intervals; validate order/capture latency under overload.
- Shot storage is battle-scoped per prefab; mount leases retain profile/color/callback state. Owner release lets in-flight shots return; battle teardown cancels them. Roster/live-station loading prewarm drains one queue with a 4 ms per-frame creation budget across prefab targets; runtime prewarm creates ≤1 shot/frame. Budget checks cannot interrupt an individual Awake.
- A 0.5 ms prewarm budget checked between creations cannot interrupt one expensive Awake. Use `Battle.Projectile.Prewarm.<prefab>` / `Instantiate.<prefab>` markers before changing native prefab components.
- Selection sprites use the existing world-aligned `SelectionBrackets.shader`, `DisableBatching=true`, conservative bounds and attack-only CPU updates. Keep the saved shared material binding; validate yaw/pitch/culling/spin visually.
- `TargetOriginCapture` registers mount transforms once and completes `TargetOriginReadJob` before snapshot consumption or disposal. Parent rotation = world × inverse(local); unregister/remap slots before destroying or pooling owners.
- `BattleMarkerLayer` centrally caches camera/screen/zoom and writes marker positions rounded to whole pixels (no ≤0.5 px skip); retain dedicated canvas isolation, vision and click behavior.
- Per-iteration captured locals can allocate even when the lambda branch is skipped. Hazard subscriptions allocate in a separate helper only on membership entry; use indexed iteration over interface lists to avoid boxed enumerators.
- `EnemyStrategicContextBuilder.Build` lends per-player collections until the next Build; current commander consumes them synchronously. Do not retain or asynchronously consume these collections.
- `BattleTelemetry` performs full CSV serialization only on tracked combat-scene exit/quit. Auxiliary additive unloads do not flush combat telemetry; data since the previous exit is not crash-persistent.

## Refactor conditions

Binding for any move, rename or split that touches an optimized unit. Copied 2026-12-04 from [[TODOs/Refactoring/Clean_Architecture_Review/Q7_CPU_Hot_Path_Protection]] (inventory I1–I37 and per-proposal verdicts P1–P115 stay there as history). Root `AGENTS.md` → `Hot Paths` points here.

### Rules

- A wave is move/rename only or one behaviour change; never both. Lifecycle-order, tick-registration and timer changes are behaviour changes.
- Keep every job, Burst path, native container, batch, pool, budget and stagger. No interface, event, lambda capturing locals, `new List/Dictionary` or `foreach` over `IReadOnlyList` inside a per-frame or per-shot method.
- Hot readers keep concrete sealed types: `TargetSelectionBatch` takes `WeaponComponent` + `WeaponHardPoint`; `CombatModifiers` readers in weapons, hardpoints, health and `EntityDetection.IsCloaked`. Read-only observers only for UI, AI and audio.
- `Entity.TryGetFacade` is a linear scan in registration order → hot facades (`ICombatModifiersFacade`, `IEntityTransformFacade`, health) keep their position; new facades register after them. Never `GetFacade`/cast per read.
- Order-0 callbacks run in registration order → `BattleScopeTickOrderSnapshotTests` (`Composition`) must stay unchanged.

### Contracts per unit

| Unit | Keep |
|---|---|
| Combat (`TargetSelectionBatch`, `CombatAttackCoordinator`, `TargetSelectionCapture`) | Job struct fields/order (`WeaponTargetSelectionJob.Input/Result`, `TargetSlotPositionJob`, `TargetOriginReadJob`, `BoltParticleJob`, `WeaponFacingSweepJob`); `WeaponComponent` managed arrays `CandidateSlots`, `CandidateGroupIndices`, `GroupEligibility` copied with `NativeArray.Copy` (no copies, no `IReadOnlyList`); one group's candidates contiguous; no slot acquired between `BeginPositionRead` and `Refresh`; hardpoint/owner `Generation` keeps advancing; main thread only, jobs complete in the same LateTick |
| Lifecycle (`Core/Lifecycle/LifecycleOrders`) | `FIGHTER_POSE_LATE_TICK` −2000 → `COMBAT_LATE_TICK` −1000; `SHIP_SFX_TICK` 1000 after every order-0 Tick; `BOLT_FLIGHT_DISPOSE`/`FIGHTER_POSE_DISPOSE` above `PLAYER_SCOPES_DISPOSE` 300 and `PLANETS_DISPOSE` 200; batches `Complete()` before `Dispose` |
| Squadrons (`FighterPoseBatch`, `SquadronOrderScheduler`, `SquadronPool`) | `TransformAccessArray` ownership; `Unregister` no-op after `Dispose`; `Squadron.Tick` order and scheduler caps (0.15 s, ≤32 updates / 64 visits); prewarm ≤12 per type, 1 per frame; pooled respawn runs `Initialize`, not `Construct` |
| Vision (`RadarScanService`, `FogVisibilityGridModel`, `OwnedCircleSet`) | `_targets`/`_targetIndices`/`_targetTransforms` index-aligned; `_detected` reused, never kept by callers; no sync grid accessor between schedule and `LateUpdate` (forces `CompleteWrite`); one `Time.frameCount`-keyed circle snapshot |
| Navigation (`ShipNavMesh`, `ShipNavigationService`, `ShipDestinationRegistry`) | `ShipRoutePiece` stays a `readonly struct` (4 members, no managed fields; Burst element of `ShipTangentRouteJob`); reachability cache keyed by caller `Vector3[]` identity; ≤4 plans or 2 ms per LateTick; O(1) `ReservationVersion` for spacing wake checks |
| Enemy AI | Cached predicate delegates and their scratch fields in one owner; `Build` lends collections until the next `Build`; frame-stamped caches keep `Time.frameCount`; new pieces are plain classes called from the existing Tick, not new tickables |
| Audio, replication | `ShipAmbienceService` job at Tick 1000; replicated snapshots reused, change-only sends, no `RemoveAt(0)` replay queues |

### Checks before commit

1. Diff job struct fields and `[ReadOnly]`/`[WriteOnly]`/`NativeDisable*` attributes; every `Schedule`/`Run`/`Complete` site (same phase, same handle owner); allocator and disposal of each Persistent buffer; `[LifecycleOrder]` values.
2. Job type moved → recompile and ask the user for a Burst inspector check.
3. Rename → profiler markers `<FullName>.<Phase>()` change: record old → new in the wave note; update BattleAudit reflection paths (`Tools/BattleAudit/README.md`).
4. Run the unit's fixtures (Q7 note → `Guard rails` table); never the full suite unless asked.
5. User capture (agents do not run Play Mode): `battle_audit.py csv` / `profiler` / `decoder allocations` before vs after, same seed and population; GC bytes per frame must not rise.

## Important Values

- Measurement protocol: record source revision + dirty paths, hardware/API, Editor versus Player, map seed + nebula variant, camera pose/FOV, preset, actual camera resolution/render scale/MSAA, population/orders/effects, time scale and capture tooling.
- Existing `RenderAuditAblationCapture`: pinned camera/input, invariant JSON, 21 base phases plus 5 largest-hazard phases when hazards exist, with 2 s settle + 6 s sample; use enabled/off/restored brackets and restore toggles on completion/cancellation.
- Match workload across before/after runs; report changing ship/squadron counts. Evolving combat windows are not deterministic matched repeats.
- Compare median/p95/p99 and run variation; validate meaningful broad claims in a Development Player. Do not add nested/parallel profiler durations or infer FPS from inconsistent GPU counters.
- Existing PC report `fog-decor-attribution.json` confirms worker fog execution; its 0.07546 ms/frame main marker and 0.87314 ms/frame combined workers are dated capture results, not a current budget.
- Existing `performant-zero-after-fix.json` records effective 48 samples / Quarter / 3 / HQ false / motion blur 0. This rollout produced no new FPS result.

## Edge Cases

### Verified solutions

- Resolved 2026-10-29, source-verified: offscreen decor submission → distance-only historical renderer → cell + transformed AABB culling. Owners above; rendered LOD/edge/gameplay acceptance remains with the recovery plan.
- Resolved 2026-10-29, source + saved JSON evidence: scene volume overrode Performant motion blur → priority-100 Performant-only sparse volume. `performant-zero-after-fix.json` records intensity 0; keep preset-switch checks.
- Resolved implementation 2026-10-29: explosion teardown accessed destroyed effects → `HardPointExplosionPool.FadeAt` removes the active entry and skips expired/destroyed effects; mandatory `ExplosionVfx.Play` setup still fails fast.
- Resolved implementation 2026-10-29: scope teardown ducking touched destroyed AudioSource → `MusicService.SetVoiceDucking` stores gain; normal Tick applies it. Research records no recurrence in later smoke checks; full lifecycle matrix remains open.

### Open issues and ownership

- Mac build verified 2026-10-29: `BuildInfoWriter` writes Windows `<Name>_Data/StreamingAssets` or macOS `<Name>.app/Contents/Resources/Data/StreamingAssets`; ARM64 IL2CPP Development Player built with 0 errors / 4 warnings, packaged JSON checked and player launched on M2/Metal. Its post-build JSON addition invalidates Unity's existing resource seal → for local development artifacts run `codesign --force --sign - <Name>.app`, then `codesign --verify --deep --strict <Name>.app`. Verified on `Builds/MacGPU/EmpireAtWar.app`; automatic post-BuildInfo signing and strict verification implemented 2026-10-30 in `BuildInfoWriter` for Mac-hosted macOS builds; next Mac build acceptance pending.
- Mac module installation: platform support alone does not prove IL2CPP is installed. Check `MacStandaloneSupport/Variations/macos_arm64_player_development_il2cpp`; install official `mac-il2cpp` if absent. Reload scripts after installing into an open Editor: cached build-window support otherwise rejects Addressables/SBP configuration. Rechecked `EnabledBuildButton()` and successful Player build establish this recovery.
- Mac tooling verified 2026-10-29: Xcode `27.1 (27A9275)` with completed first-run license/setup records the existing IL2CPP Development Player via `xcrun xctrace record --template 'Metal System Trace' --attach <PID> --time-limit 10s --output <capture>.trace`. Wait for successful file-save completion before `xctrace export --input <capture>.trace --toc` / `--xpath`; recording finalization/export can take minutes. Earlier Instruments 15.0.1 incompatibility and license exit 69 are resolved on this host.
- Metal export analysis: `metal-gpu-intervals` identifies process, GPU frame ID, start/duration, channel and formatted pass label. Filter to the Player and merge overlapping/nested active intervals; never add parallel Vertex/Fragment/Compute or pass durations. Object labels may be blank while formatted execution labels retain Unity pass names. GPU execution-start cadence is not display cadence or unprofiled FPS. Verified analyzer/evidence: `Logs/RenderAudit/20261029-Mac-GPU-Profiling/{analyze_trace.py,hazard-summary.json}`.
- Instrumented hazard sample: GPU active union median `12.42 ms` / p95 `17.90 ms`, Fragment median `11.55 ms`; no fixed-condition acceptance or isolated nebula/hazard cost established. Trace workload seed/preset/render scale were not independently verified; Player log reports `2940×1846`, not requested `2560×1440`. Per-draw frame capture and matched on/off/restored runs remain in [[TODOs/Optimization/Mac_Nebula_Hazard_GPU_Plan]]. The Editor-only ablation tool and disabled optional Player bridge do not provide those matched Player toggles.
- Historical Mac live-volume cost ≈7.03 ms at 48 samples; pan p99 73.54 ms / max 404.51 ms. PC bake/H1/H2 implementation is compiled/import-verified, with isolated nebula render comparison; no current battle speedup or Mac acceptance claimed. Matched captures and hitch attribution remain in [[TODOs/Optimization/Mac_Nebula_Hazard_GPU_Plan]].
- Mac capture limitations: GPU counters exceed frame intervals; Screen reports 642×1156 while camera is 2560×1440; camera-render screenshots omit decor/HUD; startup counter spikes are not steady combat latency. Use recorded frame intervals/camera metadata/composited evidence; tooling fixes remain under the recovery plan.
- Full faction/mount/effect reuse/impact/scene-exit matrix, rendered LOD silhouettes, PC historical comparisons, navigation attribution and absorbed experiments remain unfinished in [[TODOs/Optimization/Battle_FPS_Recovery_Plan]]. Guidance extraction does not close or authorize them.

## Files

- [[Rules/EMPIRE_AT_WAR_OPTIMIZATION_COOKBOOK]] — plan inventory and recipes. [[Artifacts/Audits/Optimization_2026-11-06/Optimization_Audit]] — November 6 source, VFX and camera checks.

- Provenance: [[TODOs/Optimization/Battle_FPS_Recovery_Plan]]; [[TODOs/Optimization/Battle_FPS_Recovery_Plan - Research]].
- Culling: `Assets/Scripts/Battle/Map/Environment/DecorAsteroidRenderer.cs`, `DecorAsteroidCell.cs`.
- Quality: `Assets/Scripts/Battle/Map/Environment/MatchNebula.cs`, `PerformantPostProcessing.cs`.
- Saved assets: `Assets/Prefabs/View/LifetimeScopes/SceneContext.prefab`; `Assets/Prefabs/Models/Obstacles/AsteroidRockMedium.prefab`, `AsteroidRockLarge.prefab`; `Assets/Settings/Render Pipelines/PerformantVolumeProfile.asset`.
- VFX: `Assets/Scripts/Editor/Rendering/ParticleRecoveryBuilder.cs`; `Assets/Art/Shaders/Vfx/ParticleLegacyUnlit.shader`; `Assets/Scripts/Battle/Health/Effects/HardPointExplosionPool.cs`; `Assets/Scripts/Platform/Audio/MusicService.cs`.
- Fog: `Assets/Scripts/Battle/Vision/Fog/FogOfWarSystem.cs`; `Assets/Scripts/Battle/Vision/Fog/FogVisibilityGridModel.cs`.
- Capture/build: `Assets/Scripts/Editor/RenderAuditAblationCapture.cs`; `Assets/Scripts/Editor/Versioning/BuildInfoWriter.cs`.
- Read existing reports: `Logs/RenderAudit/performant-zero-after-fix.json`; `Logs/RenderAudit/20261029T122050363Z-profiler/fog-decor-attribution.json`. Mac report provenance: `Logs/BattleAudit/20261029-Mac-FPS-Recovery/results.json` on the capture host.

### Trace-based GPU fixes (2026-10-30)

- Main camera FXAA disabled; preset MSAA preserved (Performant 2×, others currently off).
- First-run Mac defaults: 77% render resolution / FSR 1; PC 100% / Bilinear. Saved settings retain their values; user controls remain available.
- Hazard sheets retain cells where any RHalf corner distance ≤90 m; bilinear interpolation cannot fall below all four corners. Preserve UV grid mapping, old outer bounds and shader SDF math.
- `BattleStartupSequence` keeps a covered frame after fog reveal before fade-out. Broad `Shader.WarmupAllShaders()` was removed: Windows `6000.4.7f1` / URP `17.4.0` startup reproduced 28 native keyword-space errors; fresh/restored startup after removal produced 0 new errors. Keep material keywords/package shaders unchanged. Covered rendering does not prepare offscreen/future variants or guarantee Metal PSO readiness. Fix → [[Done/Bugs/Shader_Warmup_Keyword_Errors]].
- Source/import/Unity compilation verified; no tests, new trace or Mac build. Savings and shader-compilation cause remain unconfirmed. Owner → [[Done/Optimization/Mac_GPU_Frame_Budget_Plan]].

### Verified recipes · 2026-11-07

- Hardpoint pooled VFX: `ExplosionVfx.sustainedEmitters` explicitly binds both looping emitters. Use battle-camera bounds + fog to gate emission; preserve the lease while suppressed. `AlwaysSimulate` lets stopped particles drain off-camera. Never return a live owner’s suppressed effect just because `IsAlive` is false.
- Camera metadata: record `Camera.main.pixelWidth`/`pixelHeight`; report `unavailable` when the battle camera is absent. Record active URP `renderScale` separately. Desktop window dimensions are not evidence of the battle output.
- `BeamVisuals` owns one reusable `MaterialPropertyBlock`; `ShotEffectPool` owns cached event delegates. Preserve reset/release behavior when removing allocations.
- Disabled nebula startup: no impostor allocation or bake. First enable pays the one-time bake; retain its measured wall time separately from startup and GPU submission time.
- Evidence and remaining gates → [[TODOs/Optimization/Optimization_Audit_Fix_Plan]].

### Fleet shader stalls · 2026-11-07

- Runtime Metal GPU-program creation can block the main thread outside gameplay Tick/load markers: captured 576 ms / 1.8 s gaps show `GfxDeviceClient::CreateGpuProgram → ShaderLab::SubProgram::Compile`; graphics worker waits in `MTLCompilerScheduler::buildRequest`.
- `GraphicsSettings.logWhenShaderIsCompiled = true` in a Development Player records shader/pass/stage/keywords and driver upload time. Correlate records with frame/UTC; a later repeat does not identify an earlier unlogged shader.
- Identify exact variants and rendering state before targeted warmup. Do not restore broad `Shader.WarmupAllShaders()`; prior keyword-space errors remain relevant. Mono JIT costs are separate from IL2CPP runtime behavior.
- Native waiting/context-switch captures can generate gigabytes and perturb an 8 GB host. Preserve complete symbolication, attach to verified PID, and check for owned orphan Players after capture. Mechanism attribution does not establish clean FPS/duration improvement.
- Evidence/remaining work → [[TODOs/Optimization/Optimization_Audit_Fix_Plan - Research]].

### Battle markers · 2026-11-14

- `BattleMarkerLayer` owns one battle canvas and a 10 Hz visibility/grouping snapshot. Hidden markers leave the display and membership immediately when notified. Use registered marker hit rectangles for input.
- `SquadronIconGrouping` schedules one Burst job over persistent numeric buffers, keeps published slots until a batch is ready, and completes ownership before reuse or disposal. Renderer/UI state and vision queries stay on the main thread.
- Compare matching Development Player workloads with `Battle.Markers.Vision`, `Snapshot`, `Grouping.Reconcile`, `Consume`, `Layout`, `HitQuery` and canvas rebuilds. Report candidate counts separately from worker time, main-thread p95 and managed allocations.
- Layout and allocation budgets are unmeasured. Acceptance → [[TODOs/User_Acceptance_Queue#Small Ship Icons and Squadron Icon Grid]].
- Rebuild 2026-11-18 ([[Review/Features/Squadron_Icon_Clustering_Rebuild]]): grouping runs in screen pixels (radii scale with zoom pitch), every squadron is a 1×1+ cluster with compact ranks, ships are obstacles not members.
- Motion = exact projected anchor + decaying springs (cell 0.1 s, placement 0.12 s); camera motion never goes through a spring. No write thresholds or dead zones.
- Placement queries a uniform screen grid of obstacles (ship hulls via `IBattleHull`, ship markers, placed grids); squadron and ship markers use separate nested canvases. Budgets still unmeasured.

### Firing independent of visuals · 2026-11-23

- Supersedes the admission, in-flight-cap and lease-completion rules in the two sections below. Cadence rules (`EarliestFrame`, retiming) still hold.
- Rule: weapon logic never waits on a visual. Only `AttackSequenceState` (Ready → Emitting) and the reload timer gate a salvo; there is no in-flight cap or salvo reservation.
- `WeaponHardPoint.EmitScheduledShot`: aim point (shield-resolved on hit) → `ShotPrefab.GetFlightSeconds(muzzle, aim, profile, late)` → `IncomingMissile` (interceptable hits) → `IShotVisuals.Play` (best effort) → damage at that duration. Drawn visuals use the same flight rule.
- `IncomingMissile.Position` lerps origin → aim point until a drawn visual reports its arc, so point defense works on undrawn missiles.
- Pooled visuals (missiles, beams, ion pulses): `ShotEffectCache.TryAcquire` leases an idle visual or skips the draw → `SkippedVisuals`, `PendingDemand` (cap 256). `ShotPoolPrewarmer.Tick` budget: 2 ms while demand is pending, else 0.5 ms; never instantiate while firing.
- Bolts (`BoltShot` prefabs: Projectile, Dual, Quad, Octuple, Dby827, HypervelocitySlug) are authoring-only. `BoltFlightBatch` holds pure-C# `BoltFlight`s; one `BoltLayer` per prefab draws all its bolts as particles of one shared copy of the prefab's particle system (barrel offsets read from the authored burst). No per-bolt GameObject, so bolts never run out.
- Particles are written by `BoltParticleJob` in `PostTick` (after every Update, before Unity simulates/bounds particle systems). Muzzle flashes come from a per-layer pool (16 prewarmed, ≤1 created/frame on demand, cap 256); no idle flash → no flash.
- Bolts accelerate (2026-12-24): drawn speed starts at 0.35× `ProjectileSpeed` and rises evenly to 1.65× at impact (`BoltFlight.LAUNCH_SPEED_SHARE`). Flight time is unchanged → damage timing is unchanged. Missiles and `IonPulseShot` stay linear; a drawn missile's position is what point defense aims at.
- Network CSV pool columns: `pool_pending_visuals`, `pool_skipped_visuals_s`, `pool_starving`; the wait columns are gone.
- Source + Unity compile and an edit-mode layer build (6 prefabs, barrels 1/2/4/8) were verified. Tests were not run; visual parity and FPS need user acceptance in-game.

### Weapon cadence and pooled overlap · 2026-11-14

- `AttackSequenceState` becomes ready after the last emitted shot; leased effects from older salvos still count until completion. Admit a full salvo only when `activeEffects + ShotsPerSalvo ≤ inFlightCap`; pool release suppresses old callbacks and resets sequence counting.
- `WeaponHardPoint.ExpectedShotsInFlight` = `shots × (1 + ceil(flight / max(reload × reloadMult, (shots − 1) × interval × intervalMult, 0.01 s)))`. Ships assigned ability `5` size for its catalog multipliers (`0.1 / 0.1`); other units use `1 / 1`.
- Create mount pools during weapon initialization; retain logical per-mount normal/Boost in-flight caps and pre-size lease dictionaries. Physical shared-cache admission uses FIFO whole-salvo reservations; active leases survive owner release until completion. Summed-capacity fixed thresholds were replaced on 2026-11-16.
- Reinforcements and first large/Boost demand may wait for budgeted pool growth; never instantiate synchronously while firing. Roster prewarm covers the largest normal-cadence loadout. Physical target = max(loading floor, active + reserved + waiting shots); cancel obsolete requests and retain returned shots. Runtime creation remains at most one clone/frame.
- `CombatModifiers.Changed` retimes remaining reload and pending inter-shot waits only after effective multiplier changes. Generic `FireDelayMultiplier` is reload-only; `WeaponPowerShotIntervalMultiplier` controls Boost spacing. Full Salvo, torpedo and main-battery channels affect both.
- Keep `EarliestFrame = frame + 1`: at most one shot per mount per frame, no catch-up. A `0.02 s` interval typically rounds up to `0.033 s` at 60 fps; exact 10× sustained DPS is not promised. Projectile damage/speed and shots per salvo remain unchanged.
- Verify no on-demand expansion with `AttackSequenceDiagnostics.PoolExpansions`; budgeted warm creation also emits `Battle.Projectile.Instantiate.*` nested under `Prewarm.*`. Measure workload counters, frame times and active-effect Update cost in a matched user capture.
- Source and Unity compilation/import verified; authored Combat/Abilities/Audio regressions not run. Gameplay and profiling acceptance → [[Done/Bugs/Boost_Weapon_Power_Fire_Rate_Fix]].

### Combat overlap settling · 2026-11-16

- **Removed 2026-12-11 (user decision):** the spacing batch, `ShipSpacingCoordinator`, `ShipSpacingJob` and `ShipMoveComponent.TrySettle` are deleted; a stopped ship never hops off an overlapping hull. The bullets below are history. `HoldPosition` / `CancelCombatHold` stay. `ShipDestinationRegistry.BeginSpatialQueries` / `EndSpatialQueries` have no production caller left.

- Combat stops use `IShipMovement.HoldPosition(target)`; explicit Stop/new orders/state exits cancel the hold. Do not call Stop every combat tick or cancel an active settling leg with preserve-course pursuit.
- `ShipNavigationService` owns one authority-only 5 Hz numeric Burst spacing batch; snapshot/index are O(N), queries visit ≤64 occupants with fair cursors. Cell width ≥2 × maximum radius makes 3×3 current-overlap queries radius-aware.
- Consume only completed jobs; revalidate registration/revision/target/position/eligibility. Complete ownership before resize or disposal. Only stopped occupants block settling: exclude active/queued movement and nonzero current speed in snapshots and live revalidation. Nonselected/disabled stopped ships remain anchors; obstacle-exempt ships receive no correction. Hash moving state so stopped occupancy wakes failed corrections.
- Admit ≤1 correction from spare capacity within the existing 4-plan/frame, 2 ms check-between-plans limit; normal orders win. Route followers, static graphs, hazard costs and hull-height rules remain unchanged.
- Scoped reservation grid checks current/active/pending centers with ≤256 visited centers and ≤64 cells/candidate; saturation means blocked. Never add O(N) per-candidate revalidation.
- Failed corrections use 1 s cooldown and pair/target/local-occupancy/reservation-change suppression. Whole-cell hashes cover unvisited dense occupants; `ReservationVersion` is O(1), unlike the position-scanning `Version` getter. Unrelated reservation edits can conservatively wake work.
- Distinct attack bearings apply on initial approach; after holding, ordinary/artillery re-closing uses the current ship-side bearing and preserves committed routes. Clear settling intent on arrival or failed planning. Full firing space is not guaranteed. No direct Transform separation, moving obstacles in static graphs, per-ship jobs or continuous collision-avoidance claim.
- Inspect `Battle.Spacing.Snapshot/Index/Consume`, worker `ShipSpacingJob`, navigation markers and `Spacing*` service counters. Source/Unity compilation verified; tests and matched Editor/Development Player CPU/overlap acceptance pending → [[Done/Bugs/Multiselect_Attack_Overlap]].

### Structure status icons · 2026-11-16
- Separate passive world/minimap views from selectable entity markers. Share one serialized glyph/badge mapping; no per-icon Canvas, Update, raycast target, tween or fog query.
- Prewarm one view per source per display. Process a dense active-source list; cache stationary projections until camera/viewport/layout/anchor changes. Latest source revision replaces both lifetimes.
- Advance clocks only after the same transition was displayed in the previous frame and remains eligible; a long first frame or returning HUD must not consume unseen notifications.
- Cache event positions independently of facility transforms. Subscribe to every capture source; reset pools/state on map-source changes and unsubscribe/release on scope disposal.
- Source/Unity compilation verified; zero-allocation target and CPU budget remain unmeasured. Matched workload acceptance → [[Done/Features/Structure_Status_Icons_Plan]].

### Custom shader fixes · 2026-11-16

- Disabled hazard flash uses zero strength and may have zero radius: evaluate its Gaussian only when `_Flash.w > 0`; otherwise contribute zero.
- All wreck passes share `EvaluateWreckDissolve`. Clip base alpha, appearance time and torn triangles before the zero-progress return. Return positive remaining distance at zero progress.
- Apply the signed dissolve clip after lighting and fog in Forward to prevent neon blocks on Metal. Shadow, depth and depth-normals clip immediately using the same distance. Verified on Executor and ISD I, Apple M2.
- Wreck Forward writes stencil bit 4 (`WriteMask 4`) to hide capture/reinforcement markers behind visible hulls; preserve outline bit 8. User retained wreck team rim and current fog-grid minification.
- Particle compatibility uses material-local fragment `SOFTPARTICLES_ON`; preserve material-authored keyword retention and legacy blend math. Convert depth by perspective/orthographic projection, as in `TurbolaserBolt`.
- Inspect compiled code before removing apparent duplicate work: Coruscant D3D already removes overwritten colour/emission but retains mesh base alpha/smoothness. Decor `_CLUSTER_LIGHT_LOOP` changes main-light attenuation and must remain.
- Alpha clipping on an all-zero-alpha opaque hull discards the whole surface: cleared the ISD III `ISDII_diff_Material1_Wreck` keyword; retained mixed-alpha steelgirder cutouts. Check actual texture alpha/import settings before keyword cleanup.
- Source/import and 30 targeted D3D stage compilations verified; tests/render acceptance/Player measurements not run. Latest C# compilation succeeded; Windows/D3D11 Player experiments remain active. Owner/evidence → [[TODOs/Optimization/Custom_Shader_Fixes_Plan]].
- Clear the same stale alpha keyword on the source hull material: `ShipWreckBuilder` copies source materials before assigning the wreck shader, which can reactivate a formerly invalid keyword. Health regression covers saved and rebuilt hull/girder keyword states; authored, not run.

### Structure icon projection correction · 2026-11-16

- On the unscaled `BattleMarkerLayer` screen-space camera canvas, place bottom-left-anchored icons at projected screen point minus camera `pixelRect.min`, matching `BattleMarker`. Avoid ray conversion through the canvas world plane during camera updates.
- Reproject a fresh source revision even if its anchor is unchanged: inactive sources can retain old coordinates while other active sources update the shared camera cache.
- Position regressions must assert rendered screen coordinates on a real canvas across camera changes, not only active flags and clocks. Fix/source/compilation evidence → [[Done/Bugs/Structure_Status_Icons_Projection]]; tests and live acceptance pending.

- Structure status fade clocks: 0.2 s in / 0.3 s out; world transient stays within 2 s, minimap retains full 3 s opaque hold. Dismiss snapshots current alpha and is idempotent; baseline/map teardown clears immediately.
- State replacement crossfades use one prewarmed outgoing graphic per display, disabled after fading. Advance from the shared presenter; no per-icon Update/tween or event-time view allocation. Gameplay rules → [[GameDesign/Capture_And_Structures#Structure status icons]].

### Capture probes and decision cadence · 2026-11-16

- Capture detachment probes evaluate all sorted candidates in the same decision. Collect objectives once; use each candidate's raw local advantage and shared objective-safety rules. Do not advance shared smoothing, commitment or stall history for rejected candidates.
- Squadron periodic decisions start at per-player offsets. Ship world-change events preserve earlier deadlines and enforce a 0.5 s gap since the last decision; duplicate events must not postpone a pending decision. Pauses freeze both clocks.
- Committed heavy-capital pursuit scans run at most every 100 ms (`HARD_POINT_SCAN_INTERVAL`), moving target or not. Arrival and target replacement rescan at once. Why: a committed leg discards the offset; the scan only detects mount-range entry. Avoid: target-pose invalidation → every-frame scans against a translating target.
- `WeaponComponent.TryGetHardPointApproach` reads target points once per scan into `_approachPoints`, then compares squared distances. Avoid per-pair `Transform.position`/`CanTarget` reads (130 mounts × 177 points).
- Dev markers separate hardpoint, artillery, hold/look-at and per-player decision paths. Report periodic and launch counts separately; rates use running gameplay time.
- Measure pool peak active leases, pending/reserved shots, creation and admission latency. A calm zero-wait sample does not establish overflow behavior or boosted DPS.
- Evidence and verification → [[Done/Optimization/Live_Battle_CPU_And_Pool_Demand]]. Evolving Editor samples are not matched FPS comparisons.

### Heavy-capital and boosted-demand measurements · 2026-11-16
- Controlled `profiler` replay: Praetor 130 mounts vs Executor 177 targetable points → hardpoint scan median 4.548 ms. Stationary-position pursuit skips 51/60 scans, averages 0.688 ms/frame; translating target invalidated every frame, 4.405 ms/frame (pre-fix). Pose invalidation removed and scan inner loop reduced afterwards; post-fix cost not yet measured live.
- Actual boosted-overflow proof requires emitted boosted shots and pending demand from the same prefab during overlapping frames. Verified 57 boosted QuadProjectile emissions in four intervals with waiting positive on every sampled frame.
- Stress growth: Quad 108→225, Concussion 200→375; max 1 clone/frame globally, zero synchronous expansion/unmatched completion. Peak queue 408 shots, max ended-request wait 6.238 s. Correct bounded growth can still cause long firing delays; pick an admission-latency budget before choosing headroom.
- Target death cancels demand. Queue clearance alone does not prove every queued request was served. Record cancellation/target lifetime separately from successful admission and continued emissions.
- Diagnostic observers must cache immutable entity IDs/owner metadata before destruction; export must not resolve a dead caster. Use checkpoints and clean callbacks before reloading.
- Evidence/remaining decisions → [[Done/Optimization/Live_Battle_CPU_And_Pool_Demand]]. Editor branch attribution is not a matched whole-battle FPS result.

### Projectile volume reduction · 2026-11-19

- Cut projectile count in `WeaponsData.asset` family rules, never per weapon: hold `damage × shotsPerSalvo / reload` constant → sustained DPS unchanged. Verify with `BalanceDpsEstimator` over all units (before/after diff).
- Per-weapon overrides are multipliers on the family (`damageMultiplier`, `reloadMultiplier`) → they follow automatically; only `overrideVisual` speed is absolute.
- Current salvos (2026-11-24): every family 1 shot except PointDefense 2 (interval 0.16 s); reloads unchanged; bolt speeds ×1.35 (lasers/turbolasers 233.4, PD/mass driver 158, fighter lasers 245.7), Ion 214. → [[Done/Optimization/Bolt_Noise_Reduction]].
- Trail particle cap ≥ `rateOverDistance × startLifetime × speed`. Concussion: 1.5 per unit, 0.78 s lifetime, cap 144 (MC30c cluster bombs at 117 units/s → ≈137 live). Proton torpedo: 3 per unit, 0.325 s lifetime, cap 64.
- Faster projectiles shorten time-to-kill in `BattleSimulator` (it fights at max range): speed ×2 → −8…−20%; salvo change alone ±1.5%.
- Unit descriptions in `*Faction.asset` hand-write "N-burst" counts → update them with any `shotsPerSalvo` change.
- `AttackSequenceDiagnostics` has battle-wide totals only; per-family ranking needs new counters.
- Editor eval (`unity command script eval`): Pipeline 0.6 had a 5 s main-thread limit; 1.0 defaults to `--timeout 30` s. Keep `BattleSimulation` ≤10 seeds per call.
- Plan → [[Done/Optimization/Projectile_Visual_Reduction_Plan]].
- 2026-11-24: cadence spread, laser/ion speed ×2 and single-shot ×4/×2 DPS passes were tried and fully reverted (user: worse in game). Patch kept at `Logs/Patches/weapon_cadence_2026-11-24.patch`. → [[Done/Optimization/Weapon_Cadence_Spread_Plan]].

### Death shockwave refraction · 2026-11-25

- URP `m_RequireOpaqueTexture` is 0 on every preset. URP's own copy runs `AfterSkybox` → misses nebula impostor, lasers and fire; never use it for refraction.
- `ShockwaveRefractionFeature` (all 3 renderers) enqueues `ShockwaveRefractionPass` only while `ShockwaveView.ActiveCount > 0`: half-res copy after transparents → `_ShockwaveSceneColor`, then draws LightMode `ShockwaveRefraction` renderers. Cost when idle: 0.
- Pass sets `requiresIntermediateTexture = true`; without it a camera rendering straight to its target skips the pass (`isActiveTargetBackBuffer`).
- Shader traces the sphere per pixel (mesh inflated ×1.08) → round silhouette from the low-poly built-in sphere. Built-in sphere mesh is fileID `10207`; `Resources.GetBuiltinResource<Mesh>("Sphere.fbx")` returned a radius-1 `pSphere1` (10200) that did not render.
- `UnitExplosionService` spawns one shockwave per `Destruction` (not `OrbitalHit`): radius hull × 0.3 → hull + min(hull × 1.5, `maxReachPastHull` 250 u), ease-out `1 − (1 − p)²` over 2.4 s (user rejected ease-in); shader envelope holds until 55% then fades.
- Fire ring: child `FireRing` quad (rot X 90°, scale 1.15) under the sphere → grows with it; `ShockwaveFireRing.shader` (`SRPDefaultUnlit`, queue 2998 under the 2999 fireball, premultiplied, `Cull Off`). Normal transparent → the refraction copy bends it. Shared noise: `Assets/Art/Shaders/Vfx/ShockwaveNoise.hlsl`. Flat quad vanishes edge-on; fine for the pitched RTS camera. Pool max idle 16.
- Hull radii (`explosionHullRenderers` bounds extents) span 5 (stealth corvette) → 99 (ISD) → 408 (Praetor) → 1,056 (Executor). A pure hull multiplier made dreadnought waves 2,640 u (user: "enormous"); the cap applies above hull 167 u.
- Seismic Charge (2026-12-03) reuses the nested `SeismicShockwave` in each pooled `HarmonicBomb` view. `HarmonicBombEffects` counts its refraction only during sphere buildup, while fog-visible and inside the frustum. The planar wave disables the sphere and releases its refraction count. The pooled charges sit outside `MAX_ACTIVE_SHOCKWAVES` (20 s cooldown, ≤ 2 heroes). → [[Review/Features/Seismic_Charge_Travelling_Wave]].
- `UnitShockwave.mat`: `_Strength` 0.15, `_ShellStart` 0, `_Chromatic` 0.1, `_RimIntensity` 0.5. Rim-only bending (shell start 0.25, strength 0.12) read as a flat 2D circle in game (user, 2026-11-25); strength 0.3 / chromatic 0.3 smeared into rainbow streaks.
- A scaled lens alone reads as a static circle. Animated layers: ripple bands `sin((edge × _RippleCount − _Progress × _RippleSpeed) × 2π)` modulate the lens (3 bands, 5 per life, amount 0.6); surface value noise `_Turbulence` 0.04 × screen radius, scale 4, speed 1.5 (`_Time.y`, so Editor stills don't show it).
- Free URP packs `Distortion Shockwaves VFX` (Mirza Beig, 1.2.0) and `Distortion VFX - URP` (Vefects, 2026-10-29) are not imported; claiming them needs the user's Asset Store account.
- Preview-scene render verified; GPU cost of the copy with many simultaneous deaths unmeasured.
- Gating 2026-11-26: `UnitExplosionService.Spawn` skips the shockwave when `IVisionService.IsAreaVisible(local, center, hullRadius)` is false (fog never reveals a death) or `MAX_ACTIVE_SHOCKWAVES` 8 are alive. `Tick` frustum-tests `ShockwaveView.Bounds` → `SetOnScreen`; the feature copies only while `ShockwaveView.OnScreenCount > 0` (was every alive wave).
- `ShockwaveFireRing.shader` returns 0 before noise where `radius − _RingRadius > _RingWidth + _Wobble` or `< −(1.6 × _RingWidth + _Wobble)`: identical output (Fbm ∈ 0..1 bounds wobble to ±`_Wobble`).

### Ambient depth VFX · 2026-12-05

- Map dust = one draw: `MapSpaceDust.asset` baked by `Editor/Rendering/MapSpaceDustMeshBuilder` (menu *Empire At War/Rendering/Rebuild Map Space Dust Mesh*). Kinds (`AmbientCards.hlsl`): 0 speck 6500, 1 fog 180, 2 pebble 700, 3 junk flake 220, 4 deep mote 1400 → 36,000 verts (test budget 40,000), 28-byte vertices.
- Deep motes: normalized seed y −0.85…−0.1 → below `heightRange`; wrap window ×1.75 (`_DeepSpanScale`). Focus point uses each card's own altitude.
- 2026-12-14: fog cards removed (35,280 verts); dust clouds = volume below. `BILLBOARD_MARGIN` 64 covers the 14 u pebble; field bounds stay centered on `heightRange` and reach the deep motes (seed −0.85) or the deep layer gets culled.
- Dust clouds = `MapDustVolumeFeature` on all 3 renderers: High Fidelity ÷3 res, 20 steps, ship shadows (1 shadow-map sample per lit step); Balanced/Performant ÷4, 8 steps. Raymarch → depth-aware separable blur (`MapDustVolumeBlur`) → the dust box upsamples in its own `UniversalForward` pass at Transparent-430 (after the decor nebula at -440). GPU (RTX 5070, 1080p, Edit Mode recorder, repeated runs): High Fidelity 0.37 + 0.05 blur + ~0.06 upsample ≈ 0.48 ms (~0.85 ms at 1440p); low tiers 0.15 + 0.05 ms. Keep the bank early-out, the single coarse sun probe (full probes cost 2.5×) and the fine-octave distance fade (aliasing) → [[TODOs/Features/Volumetric_Map_Dust]].
- Edit Mode GPU timing: render an offscreen camera from `EditorApplication.update` and read `Recorder.Get(<RG pass name>).gpuElapsedNanoseconds`; renders between Editor ticks report 0, and URP `Inl_*` markers report no GPU time there.
- Pebbles/junk are procedural in the fragment (no texture): lumpy disc lit by `_MainLightPosition`, plate with rare glint. Fade 30–140 near, 1300–2300 far.
- Fog wisps are procedural too (`FogMask`, 2-octave warped value noise); the dust texture's G channel is no longer used by fog. Per-tile variation keys on `round((center − seed) / span)` → changes only at the wrap, where cards are fully faded. Never scale fog up in the shader (bounds margin).
- Junk/pebble spin ≤ 0.12 rad/s; faster reads as "flying" debris.
- Asteroid fields: `AsteroidFieldAmbienceMesh.Create` → one mesh per map at load (~5,800–15,800 cards on sample maps, cap `MAX_CARDS` 16000 = 16-bit index limit). Orbit = Rodrigues rotation in the vertex shader; no per-frame CPU. Generated volumes are small (radius ~60–110, half of fields one volume): size density and thresholds from real layouts, not guesses.
- Background stars: one baked mesh (`StarSphereMeshBuilder` → `StarSphere.asset`, 30,300 stars, 121k verts), billboarded on a camera-centered sphere (`NebulaStars.shader`, `_Radius` 100000 < far clip 200000, pixel floor 1.25). Never a particle slab: it ends at the horizon in cinema shots, and particles rebuild every billboard on the CPU each frame.
- Sun on dust (2026-12-14): `SunScatter.hlsl` forward scattering in the vertex (map dust specks, asteroid ambience) → no extra draw. The screen-space light-shaft smear (`DustLightShaftsFeature`) was retired the same day: the dust volume lights itself (phase + self-shadow + ship shadows). Never feed hard-silhouette meshes (hazard GeoSpheres) to a screen-space smear: it spread bright sheets past their edges → [[Review/Features/Dust_Sun_God_Light]].
- Firing haze: `UnitFiringHaze` (per unit, `MainBatterySalvoStarted`, ≥ 2.5 s per unit, fog-hidden skip) → `FiringHazeService` (≤ 3 puffs/frame, frustum, ≥ 12 px) → one shared `FiringHazeVfx` particle system, `maxParticles` 160 = the pool; never instantiates per puff. Clears on `IBattleResettable`.

### Small VFX costs · 2026-11-26

- Looping hardpoint fire: `HardPointExplosionPool` pauses sustained emission below `MIN_SUSTAINED_SCREEN_PIXELS` 4 (diameter `StartSize × localScale`), same as off-camera/fog. Shared math: `VfxScreenSize.Pixels` (also hull blasts).
- Hardpoint, fire/smoke, hull-blast and muzzle-blast renderers: `maxParticleSize` 0.5 (was 10 = uncapped) → caps close-zoom overdraw. `UnitDeathExplosion` stays 10: it must cover dreadnought hulls.
- Particle flipbooks need mipmaps: `Explosion1/2_EmissiveScattering`, `Explosion1/2_SmokeMask`, `Smoke1_Albedo_8x16` had none (shimmer + full-res sampling on small particles). Watch for frame bleed at the smallest mips.
- `CinematicSmoke1.mat` (URP Particles Lit): `_RECEIVE_SHADOWS_OFF`. Its `_SpecularHighlights` / `_EnvironmentReflections` floats do nothing: Particles Lit has no such keywords.
- Source/import/compile verified; GPU savings unmeasured, visuals pending user check.

### Hull hit blasts · 2026-11-26

- Per-hit cosmetic VFX: decide in the shared pool before `Play` → fog → per-frame cap / idle / active cap → effect sphere vs frustum (planes once per frame) → projected size ≥ min px. Return `bool`; the unit starts its interval only on success.
- Such pools never grow in battle (prewarm = active cap); drop, never queue.
- Fair share across many units: per-unit interval × `max(1, inUse / (cap × 0.5))`.
- Values: `HullBlastLimits` 24 active / 4 per frame / 0.6 s / 6 px; source-verified + compiled, unmeasured → [[Done/Features/Hull_Hit_Blast_Vfx_Plan]].

### Squadron budgets and model flashes · 2026-11-18

- `SquadronRegistry` counts registered living entities; pooled `start` telemetry rows are not live population. `Tools/BattleAudit/squadron_summary.py` reports distinct sampled entities per minute, not an instantaneous concurrent peak.
- `PerformanceAnalyticsSampler` writes `[Squadrons]` live-squadron/surviving-craft counts per roster player every 10 running unscaled seconds in Release too. Loading and pauses do not advance that interval.
- One laser mount per fighter; separate torpedo, missile and ion channels remain. Scale existing shared weapon damage by removed battery DPS; rebake `SquadronData.weaponLoadout`. Compare raw DPS per prefab and retain per-fighter torpedo attack-run indices.
- `ModelMuzzleFlashPostprocessor` strips embedded Flash nodes and unused mesh subassets under `Assets/Art/Models`, preserving child muzzle world poses. Preserve actual `Assets/Prefabs/Vfx` effects. Reimport, prune saved fog references, and audit missing references without unpacking inherited model instances.
- Native profiler export/decoding must run with recording disabled; skip resume boundaries, restart interrupted allocation windows, and measure cooldown after export. A live failure captured its own export until a frame exceeded 2 GB; exclude these diagnostic stalls from gameplay attribution.
- Source/import/compilation and raw-DPS/reference audits verified; automated tests not run. Outcomes and replay evidence → [[TODOs/Bugs/Squadron_Count_Stacking_And_FPS]].
