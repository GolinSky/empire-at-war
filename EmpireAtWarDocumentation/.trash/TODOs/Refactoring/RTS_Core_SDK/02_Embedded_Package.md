---
category: Refactoring
status: todo
created: 2026-12-24
tags:
  - sdk
  - package
  - asmdef
---
# 02 Embedded Package And Assemblies

Parent → [[TODOs/Refactoring/RTS_Core_SDK]]. Needs → [[TODOs/Refactoring/RTS_Core_SDK/01_Seam_Cuts]].

## Goal

- Package code compiles in its own assemblies inside this repo. Game code stays in `Assembly-CSharp`.

## Decision

- Embedded package: `Packages/com.golinsky.rts-core/` (name pending, parent question 2). Why: Unity treats it as a normal package; later move = change one manifest line.
- Layout: `package.json`, `Runtime/`, `Editor/`, `Tests/Editor/`, `README.md`, `CHANGELOG.md`.

| Assembly | Holds | References |
|---|---|---|
| `RtsCore` | `Core` | Collections, script-utils math + time (math's assembly is named `ScriptUtils.Zenject` today → rename it in `ScriptUtilities` first, step 0) |
| `RtsCore.Entities` | entity contracts, players, battle base | `RtsCore` |
| `RtsCore.Composition` | lifecycle coordinator, base scopes, entity scope spawner, asset service | above + VContainer, Addressables |
| `RtsCore.Ui` | `Ui/Base` (after plan 06) | above + uGUI, TMP |
| `RtsCore.Tests.Editor` | moved fixtures + fakes | all + test framework |

- Rule R6 holds per assembly: only `RtsCore.Composition` and `RtsCore.Ui` reference VContainer.

## Steps

- [ ] 0. `ScriptUtilities` repo: assembly names `ScriptUtils.Zenject` → `ScriptUtils.Math`, `ScriptsUtils.Layer` → `ScriptUtils.Layer`; bump the pinned commits in `Packages/manifest.json`. No asmdef references them today (game code is `Assembly-CSharp`) → safe.
- [ ] 1. Trial: create the asmdefs over the current folders in a scratch copy of the candidate list; compile; fix the file list. Only this proves the list.
- [ ] 2. Create the package skeleton through Unity. Recheck the UPM rule on git dependencies in the Unity manual (Context7).
- [ ] 3. Move commit: files → package folders with `Tools/Refactor/feature_move.py` (namespaces unchanged). `.meta` GUIDs kept.
- [ ] 4. Namespace commit: `EmpireAtWar.Core|Lifecycle|…` → `RtsCore.*` through the same tool (rewrites `using` lines, qualified names, `#else` branches, tool scripts).
- [ ] 5. `InternalsVisibleTo` for `RtsCore.Tests.Editor` only where a test needs it.
- [ ] 6. `DependencyDirectionTests`, `MirrorMessageIdSnapshotTests`, `RenameSafetyLookup`: read a list of assemblies instead of the `"Assembly-CSharp"` literal.
- [ ] 7. Move package tests: `Core` lifecycle, locator, id, slow-tick, `CachedAssetService` fixtures and the `Support/` fakes they use.
- [ ] 8. Update `AGENTS.md` (feature tree row for the package, new namespaces) and `Architecture/PROJECT_ORGANIZATION`.

## Edge Cases

- `[SerializeReference]` type moved by mistake → data loss on next save (asset stores `asm: Assembly-CSharp`). Step 1 list must contain none; grep `SerializeReference` on the list.
- Addressables keys are class names → unchanged by steps 3–4.
- `NativeArrayBuffer` is used by Burst code → after step 3 recompile and ask the user for a Burst inspector check.
- Player-only `#else` code → next Jenkins player build is the check.
- Serena sees moved files only after Unity import → `unity recompile --json` before any reference search.

## Verification

- `unity recompile --json` 0 errors after steps 3 and 4.
- Categories `Core`, `Composition` — on user request.
- User: one skirmish, main menu, one online match (namespace of `*Message` types untouched → ids unchanged; snapshot test confirms).
