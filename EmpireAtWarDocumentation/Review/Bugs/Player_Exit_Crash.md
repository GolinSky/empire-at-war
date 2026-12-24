---
category: Bugs
status: review
acceptance: pending-user
created: 2026-12-24
tags:
  - bug
  - crash
  - shutdown
  - unity-settings
---
# Player crashes on every exit

## Goal

- The player exits without an access violation.

## Facts (2026-12-24)

- Every exit of a Windows player crashed: exception `0xC0000005` in `UnityPlayer.dll` after the game's own shutdown finished.
- Windows event log (Application, source `Application Error`), last 60 days: 214 events since 2026-11-04.
  - Development players: offset `0x9fbc58` (133 events, `Builds/LoadingAudit`, `Builds/DevTrial`).
  - Release players: offset `0x83373c` (81 events: `%LOCALAPPDATA%\EmpireAtWar` 71, Desktop 4, Music 5, Downloads 1).
- Unity `6000.4.7f1`. Same stack reported by others on iOS and Android with Unity 6.5 (Unity Discussions thread 1731332); no confirmed fix there.
- Exit code of the player: `-1073741819`. Windows wrote an 81 MB dump per crash to `%LOCALAPPDATA%\CrashDumps` (10 kept).

## Cause

- Engine shutdown order. Stack of the development player, from a dump:
  - `UnityEngine::Insights::AssetBundleAnalytics::UnregisterAnalyticsEvents+0x28` ← null pointer
  - `RuntimeStatic<AssetBundleManager,1>::StaticDestroy`
  - `RegisterRuntimeInitializeAndCleanup::ExecuteCleanup` → `RuntimeCleanup` → `Shutdown` → `UnityMainImpl`
- The function holds a registration (`[this+48h] >= 0`), asks an engine getter for the manager and calls a virtual method on the result; the getter returns null at this point of the shutdown.
- The registration exists only when **Engine Diagnostics** is on (`ProjectSettings/UnityConnectSettings.asset` → `InsightsSettings.m_EngineDiagnosticsEnabled`). Every other Unity analytics switch of the project was already off.

## Decision

- Chosen: Engine Diagnostics off (`m_EngineDiagnosticsEnabled: 0`).
  - Why: it is the trigger, and it is engine telemetry to Unity that the game does not use. The game's own analytics (`com.unity.services.analytics`) is separate and unchanged.
  - Effect: players' PCs no longer send engine diagnostic data to Unity.
- Avoid: killing the process before engine cleanup, or unloading bundles before quit (the destructor runs either way).

## Evidence

| Build (development, same code) | Engine Diagnostics | `m_PackageRequiringCoreStatsPresent` | Exits | Crashes |
|---|---|---|---|---|
| 16 builds of 2026-12-24 before the fix | on | 0 | 133 | 133 |
| `20261224-225407` | **off** | 1 | 2 | **0** |
| `20261224-225958` (control) | on | 1 | 3 | 3 |
| `20261224-231011` (commit `4b9c3ae2e`) | off | 1 | 17 | **0** |

- `m_PackageRequiringCoreStatsPresent` 0 → 1 is written by Unity itself when it saves the settings file; the control build shows it does not matter.
- With the crash gone the shutdown reaches its leak report: `TempJob` 1 and `Persistent` 119 native allocations still open at exit, plus `JobTempAlloc` warnings. They were hidden behind the crash before.
- One run with `-native-leak-detection EnabledWithStackTrace` (`Logs/LoadingAudit/leak-stacks/`): all 120 leaked allocations come from the engine's GPU Resident Drawer and render pipeline code (`InstanceCullingBatcher`, `GPUInstanceDataBuffer`, `InstanceAllocator`, `OcclusionCullingCommon`, `GPUResidentBatcher`). No stack has a game-code origin → nothing to fix in the project; the process ends right after.

## How to read a crash dump without a debugger

- `python Tools/CrashDumps/dump_stack.py <dump> <UnityPlayer.dll>=<Unity player variation folder with the .pdb> <GameAssembly.dll>=<build>\EmpireAtWar_BackUpThisFolder_ButDontShipItWithYourGame`
- The DLLs must be the ones of the crashed build. The module and offset are also in the Windows event log.

## Files

- `ProjectSettings/UnityConnectSettings.asset`
- `Tools/CrashDumps/dump_stack.py`

## Acceptance (user)

- [ ] A release build from Jenkins (after this commit): quit from the main menu and from a battle → no new `Application Error` event for `EmpireAtWar.exe`, no new dump in `%LOCALAPPDATA%\CrashDumps`.

## Guidance

- No reusable guidance: one project setting, recorded here and in the commit.
