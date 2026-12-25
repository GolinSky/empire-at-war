---
category: Refactoring
status: done
created: 2026-12-24
tags:
  - sdk
  - package
  - asmdef
acceptance: passed
updated: 2026-12-25
completed: 2026-12-25
---
# 06 Package Layout And Assembly

**Done 2026-12-25.** The user checked the current project and confirmed: "i checked - it worked". Acceptance passed; queue lines removed.

Before that, in review since 2026-12-25: the assembly split is built (`a74482c69`) and tested (Core 249, Composition 56, Abilities 347, Networking 142, GameFlow 326; release and development player scripts compile). The folder move and the namespace rename were dropped (master plan → Route). Only user checks are left → [[TODOs/User_Acceptance_Queue#RTS Core SDK]]. Reusable guidance: `AGENTS.md` → Feature Tree (assemblies, `Assets/Game`, R8).

Parent → [[TODOs/Refactoring/RTS_Core_SDK]]. Needs → [[TODOs/Refactoring/RTS_Core_SDK/05_Game_Only_Code_Out]]. Blocked on parent questions 1, 2, 4.

## Goal

- Package code and shared assets sit under one root with its own assembly. Empire at War references it and plays unchanged.

## Decision (proposed)

- Root: `Assets/RtsCore/` in this repo, with `package.json`. Same pattern as `ScriptUtilities` (`?path=/Assets/...`). Why: assets stay under `Assets/` for today's tools; a consumer gets the folder as an immutable package.
- One runtime assembly (parent D4).

| Folder | Holds | Today |
|---|---|---|
| `Runtime/` | `Core`, `Composition`, `Battle`, `Platform`, `Ui`, `Tutorial` | `Assets/Scripts/*` (~2,400 files) |
| `Editor/` | package editor tools | `Assets/Scripts/Editor` minus game-only |
| `Prefabs/` | UI screens (63 of 218; 155 reinforcement previews are content), scopes and views (81), shared VFX (49), lights (2) | `Assets/Prefabs/{Ui,View,Vfx,Light}` |
| `Shaders/` | 66 files | `Assets/Art/Shaders` |
| `Scenes/` | `Battle`, `Loading`, `MainMenuScene` | `Assets/Scenes` |
| `Settings/` | rule assets with no content: layers, input actions, mixer, render pipeline, archetypes | part of `Assets/Settings` |
| `Resources/` | `ProjectContext.prefab` | `Assets/Resources` |
| `Documentation~/` | setup + authoring guide | new |

| Assembly | References |
|---|---|
| `RtsCore` | VContainer, Addressables, Collections, Burst, Mathematics, Input System, uGUI/TMP, URP, Mirror + FizzySteamworks + Steamworks.NET, DOTween (+ modules asmdef), MPUIKit, script-utils, BurstTriangulator, IngameDebugConsole, Analytics |
| `RtsCore.Editor` | `RtsCore` + editor |
| game `Assembly-CSharp` | references `RtsCore` automatically |

## Progress 2026-12-25

- Assembly part done in place: files stay in `Assets/Scripts` and `Assets/Game`, namespace root stays `EmpireAtWar`. Steps 2 and 4 dropped.

| Assembly | Folder | Project references |
|---|---|---|
| `RtsCore` | `Assets/Scripts` | none |
| `RtsCore.Editor` | `Assets/Scripts/Editor` | `RtsCore` |
| `EmpireAtWar.Game` | `Assets/Game` | `RtsCore` |
| `EmpireAtWar.Game.Editor` | `Assets/Game/Editor` | `RtsCore`, `RtsCore.Editor`, `EmpireAtWar.Game` |
| `EmpireAtWar.Tests` | `Assets/Scripts/Tests/Editor` | all four |

- DOTween modules → `DOTween.Modules`; `createASMDEF: 1` in `Assets/Resources/DOTweenSettings.asset`, else DOTween removes the asmdef.
- `SceneReference.cs` → `Assets/Scripts/Platform/Scenes`, same GUID.
- `ShipAbilityCatalog.asset`: 28 managed references, 24 types, `asm: RtsCore`, 0 missing.
- `internal` in `RtsCore` is visible to `RtsCore.Editor` and `EmpireAtWar.Tests` only. `EmpireAtWar.Game` uses public members.
- New type in a new `[SerializeReference]` field → its asset stores the assembly name; moving the type to another assembly needs the same rewrite.

## Steps

- Not in this plan (another repo; master plan follow-ups): 0. `ScriptUtilities` repo: assembly names `ScriptUtils.Zenject` → `ScriptUtils.Math`, `ScriptsUtils.Layer` → `ScriptUtils.Layer`; bump the pinned commits. Nothing references them by name today.
- [x] 1. Trial compile: asmdef over `Assets/Scripts` minus `Assets/Game`, `Tests`, `Editor` in the working tree, not committed. Fix what fails: 3 `internal` Core types used outside Core become moot inside one assembly; unused `using` lines of game namespaces; DOTween modules need their asmdef (DOTween Utility Panel → Create ASMDEF; check with Context7).
- Dropped: 2. Move commit(s): scripts → `Assets/RtsCore/Runtime|Editor` with `Tools/Refactor/feature_move.py`; shared prefabs, shaders, scenes, settings through `unity command asset move`. `.meta` GUIDs kept; namespaces unchanged.
- [x] 3. (done: asmdefs `a74482c69`; `package.json` is written by the build tool, plan 09) Add `package.json`, asmdefs, `InternalsVisibleTo("Assembly-CSharp-Editor")` so today's tests keep compiling where they are.
- Dropped: 4. Namespace commit (if question 1 = rename): `EmpireAtWar.*` → `RtsCore.*` for package code with the same tool. Then:
  - `[SerializeReference]` types (28 entries in `ShipAbilityCatalog.asset` + every other such field): force-reserialize the listed assets first, then add `[MovedFrom(false, sourceNamespace: …, sourceAssembly: "Assembly-CSharp")]`, load, save, verify no "missing type" in the asset.
  - `LOBBY_PROTOCOL_VERSION` + app version bump; regenerate `MirrorMessageIdSnapshotTests` snapshot.
- [x] 5. Tests that read `"Assembly-CSharp"` literally (`DependencyDirectionTests`, `MirrorMessageIdSnapshotTests`, `RenameSafetyLookup`) → a list of assemblies. R8 becomes real: the assembly cannot reference game code.
- [x] 6. (done: `AGENTS.md` `a191d1e97`, [[Architecture/PROJECT_ORGANIZATION]]; tool and test paths unchanged because no file moved) Paths: `AGENTS.md` feature tree + test table, `Architecture/PROJECT_ORGANIZATION`, `Tools/Tests`, `Tools/Refactor`, Serena and Graphify project roots, Jenkins scripts.
- Not in this plan (optional follow-up): 7. Later, optional: logic fixtures → `Assets/RtsCore/Tests/Editor` with their own asmdef (143 test files use reflection → public-API rewrite first).

## Edge Cases

- Addressables keys are class names → unchanged by steps 2–4. Entries pointing at moved prefabs follow the GUID.
- Types that already carry `[MovedFrom]` from W4 (24 prod files) can hold one attribute → their assets must be re-saved before step 4 replaces it.
- Burst types change assembly → recompile, then user Burst inspector check. Stale kernel cache seen before: touch `Execute` if Editor Burst runs old code.
- Editor tools with literal `"Assets/…"` paths break when the package is installed elsewhere (`Packages/<id>/…`) → fixed in plan 05 step 5; verified in plan 10.
- Scenes inside an installed package open read-only; whether they can go straight into build settings → verify in plan 07, else setup copies the three scenes.
- Player-only `#else` code → next Jenkins player build is the check.
- Question 4 = yes → `RtsCore.Networking` assembly: Battle already names no Networking type (R3); Composition and Online UI need a registration hook.
- One huge move → do it when no other session has uncommitted `.cs` work.

## Verification

- `unity recompile --json` 0 errors after steps 2, 3, 4.
- `Core`, `Composition`, `Networking`, `Abilities` categories — on user request.
- User: one skirmish, main menu, one online match on the new protocol version, load an old save, Burst inspector.
