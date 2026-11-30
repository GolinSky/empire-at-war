---
category: Bugs
status: in-progress
created: 2026-11-29
updated: 2026-12-01
tags:
  - Custom
---
# Mac Death VFX Rainbow Artifacts

## Goal

- Identify and fix the neon blocks on dissolving wrecks on macOS/Metal.

## Reproduction

- Verified 2026-12-01 on Apple M2, macOS Editor Play Mode, Metal, Unity `6000.4.7f1`, URP `17.4.0`.
- Offline Skirmish, `URP-HighFidelity`, 77% render scale, FSR 1, HDR on, MSAA 1×. Reproduced on repeated Executor kills.

1. Start a Skirmish with Economy enabled. Focus the Game view and open Cheats with **Left Control + Shift + F12**. Hold **Fn/Globe** as well if the Mac top row controls media.
2. Open **Ships**, choose **Empire → Executor**, then **Spawn at Default Zone**.
3. Center the camera on the Executor and destroy only that ship. Select only the Executor in the Game view, reopen Cheats, and use **Ships → −50% Hull** until it dies. The automated repro used the same cheat spawn path and called the spawned ship's `IEntityDestroyFacade.Destroy()` directly.
4. Keep the wreck in view. Expect normal color just before 22 s of wreck age. Watch at 24–28 s for neon magenta, yellow, green and cyan blocks mixed with the orange dissolve edges.

## Verified Findings

- Before dissolve, at 21.5 s, the captured wreck was clean. Colored blocks were visible at 24.5 s, 26.0 s and 27.5 s, sometimes obscuring the remaining hull.
- `ExecutorWreckData`: lifetime 30 s, dissolve duration 8 s, heat duration 8 s. Dissolve begins at 22 s, with per-part variation in how quickly it finishes.
- Setting `_WreckDissolveEdgeColor` to black on all 15 runtime wreck materials removed the authored orange edge glow. The neon blocks remained.
- Disabling camera post-processing removed most of the halo. Colored blocks remained, so the bad pixels are present before post-processing.
- Blocks survived switching FSR 1 to Bilinear at 77% and running at 100% render scale. Upscaling affects how they look, but is unnecessary to reproduce them.
- Console reported zero errors. No Metal fault, hang or command buffer error was found in the Editor log. Runtime overrides were restored and the diagnostic match was stopped. No game assets or shaders were edited.
- `_TeamColors` warning was confirmed at runtime. Unity retained 8 vector entries while `TeamColorService.Initialize()` tried to upload 16. The Executor used palette index 0, within the retained entries. Treat the truncation as a separate issue. The repro did not require a Unity restart.

## Verified forward-pass fix · 2026-12-01

- Apple M2 / Metal, High Fidelity, frozen Executor and camera. Compared temporary in-memory shaders on the same runtime materials at 24.5, 26.0 and 27.5 s. Original forward pass → neon blocks at all three ages. Deferred dissolve discard → clean holes and orange edges at all three.
- In the forward pass, compute and retain signed `remaining` and edge intensity before lighting. Add the edge emission as usual. Call `clip(remaining)` immediately before returning the final color. Use a positive distance when progress is zero. Keep the existing early base-alpha, appearance-time and torn-triangle clips.
- Share the dissolve calculation with shadow, depth and depth-normals. Those passes can keep their early discard. Only the timing of the forward dissolve discard changed in the successful comparison.
- [Same-frame comparisons at three ages](file:///Users/golinsky/Projects/empire-at-war/Logs/RenderAudit/20261201-Executor-Dissolve/forward-discard-comparison.png)
- The comparison isolates discard ordering in the lit pass. The specific GPU operation producing the bad color is unknown. Diagnostic shaders were released and Play Mode stopped.

## Production verification · 2026-12-01

- Imported `EmpireAtWar/Ship Wreck` in Unity 6000.4.7f1. Captured fresh Executor and ISD I kills on M2 / Metal at 21.5, 24.5, 26.0 and 27.5 s. Both wrecks dissolved cleanly with orange edges. Unity reported zero shader messages for both sets of runtime materials (15 and 27).
- [Imported shader on both wrecks](file:///Users/golinsky/Projects/empire-at-war/Logs/RenderAudit/20261201-Executor-Dissolve/production-metal.png)
- `WreckMaterialSyncTests` (Health, EditMode): 189 passed, 0 failed or skipped. Material properties, mesh bindings and cut settings keep their existing contracts.
- M2 Editor, frozen Executor at 26 s, 90 frames per phase. Median whole-frame GPU times in run order: original 52.0 ms, fixed 50.8 ms, fixed 50.4 ms, original 53.6 ms. Only 6–12 distinct timing samples per phase. No slowdown observed in this scene; pass-specific cost remains unmeasured.
- Reusable clipping rule recorded in [[Rules/BATTLE_PERFORMANCE_GUIDELINES#Custom shader fixes · 2026-11-16]].

## Earlier Working Hypotheses

- The repeatable dissolve timing and blocky pixels suggest a rendering bug in the wreck path on Metal. The exact pass and first bad value are still unverified. The run did not establish a hardware fault.
- Inspect `ClipWreck`, shared by the forward, shadow, depth and depth-normals passes. Check for invalid or non-finite color or lighting values and for a mismatch between the color and depth outputs after clipping. Shader precision and render-target handling remain hypotheses.
- Death shockwave refraction was the first suspect because it splits RGB. The death wave lasts 2.4 s, and the repro starts around 22 s of wreck age. Explosion particles were also an early suspect based on the original report. Current evidence points to the dissolve path.
- The 2026-11-29 report did not see the artifact on Windows. The matched Executor repro was run only on macOS.

## Evidence

- [Before dissolve, 21.5 s](file:///Users/golinsky/Projects/empire-at-war/Logs/RenderAudit/20261201-Executor-Dissolve/before.png)
- [During dissolve, 27.5 s](file:///Users/golinsky/Projects/empire-at-war/Logs/RenderAudit/20261201-Executor-Dissolve/during.png)
- [Edge glow disabled](file:///Users/golinsky/Projects/empire-at-war/Logs/RenderAudit/20261201-Executor-Dissolve/edge-glow-disabled.png)
- [Post-processing disabled](file:///Users/golinsky/Projects/empire-at-war/Logs/RenderAudit/20261201-Executor-Dissolve/post-processing-disabled.png)
- [Native resolution](file:///Users/golinsky/Projects/empire-at-war/Logs/RenderAudit/20261201-Executor-Dissolve/native-resolution.png)
- Captures are machine-local in the repository's ignored `Logs/RenderAudit/20261201-Executor-Dissolve/` directory.

## Files

- `Assets/Art/Shaders/Units/ShipWreckDeformation.hlsl` → `EvaluateWreckDissolve`, `GetWreckDissolveProgress`.
- `Assets/Art/Shaders/Units/ShipWreckForwardPass.hlsl` → surface shading and dissolve edge emission.
- `Assets/Art/Shaders/Units/ShipWreckDepthPasses.hlsl` → shared clipping for shadow, depth and depth-normals.
- `Assets/Settings/Data/Models/Wrecks/Empire/ExecutorWreckData.asset` → wreck timing and edge color.
- `Assets/Scripts/Services/Player/TeamColorService.cs`, `Assets/Art/Shaders/Units/ShipLitInput.hlsl` → palette upload and lookup.

## TODO

- Check the imported shader on a Windows player.
