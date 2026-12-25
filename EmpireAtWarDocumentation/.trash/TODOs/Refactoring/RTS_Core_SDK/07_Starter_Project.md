---
category: Refactoring
status: todo
created: 2026-12-24
tags:
  - sdk
  - starter
  - templates
---
# 07 Starter Project

Parent → [[TODOs/Refactoring/RTS_Core_SDK]]. Needs plans 02–06. Blocked on parent questions 1, 3, 4, 5.

## Goal

- Clone → rename → one playable skirmish with placeholder content. No Star Wars or paid asset inside.

## Decision

- Separate git repo, Unity project, references the package by pinned commit.
- Templates are exported from Empire at War by a script from a manifest, not copied by hand. Why: repeatable when the source improves.
- Namespace `RtsStarter.*`; a rename script sets the new game's root namespace on day one (before any release → Mirror ids and save names never change afterwards).

## Contents

| Part | Source | Note |
|---|---|---|
| Code templates (starter tier) | Research → `Templates` table | Ships, Stations, Combat + Health, Orders, Navigation, Vision, Map + level source, scopes, minimal HUD + menu |
| Content | new, placeholder | 2 factions, 2 ships (small, large), 1 station, 3 weapons (bolt, missile, beam), 1 generated archetype, 1 hand-made level |
| Meshes, VFX, UI skin | primitives + neutral flat UI | no vendor art |
| Project state | new | layers (`LayerData`), Addressables groups, `ProjectContext.prefab`, 3 scenes, input actions, URP asset, mixer with the parameter names `AudioSettingsApplier` expects |
| Tooling | copied | `Tools/Tests/Run-EditModeTests.ps1`, `Tools/Refactor/feature_move.py`, Serena/Graphify/PlantUml setup, `.editorconfig` |
| Agent rules | trimmed `AGENTS.md` | keep module rules, architecture shapes, entity components, hot paths, Unity safety, test rules; drop Penpot ids, frozen lists, dated names |
| Tests | copied | dependency-rule test with the starter's module list, prefab contract test, one real-composition test |

## Steps

- [ ] 1. Export manifest format: folders, extra files, data assets, prefabs, Addressables entries, excluded files. One manifest per template.
- [ ] 2. Export script: copies with `.meta`, rewrites the root namespace, lists every reference that points outside the manifest (must be 0 before a template counts as exportable).
- [ ] 3. New Unity project + package reference + third-party in `manifest.json` (VContainer, script-utils, BurstTriangulator).
- [ ] 4. Export the starter tier; fix missing references until it compiles.
- [ ] 5. Author placeholder content through the editor tools (hardpoint placement window, bakers).
- [ ] 6. Opponent: scripted sandbox enemy (default, question 3).
- [ ] 7. Trim `AGENTS.md`; regenerate the test category table; write `README.md` (first hour: rename, add a faction, add a ship, add a level).

## Edge Cases

- Step 2 finds a reference into game-only code → fix it in Empire at War (cut or move), re-export. Never patch the starter by hand first.
- Burst batch code is copied, not shared → the starter gets its own Burst inspector check.
- Licences: MPUIKit, SCI-FI UI Pack, DOTween must not enter the repo, even if private. HUD files that use them need neutral replacements or stay out of the starter tier.
- Squadrons are optional tier → the starter HUD and AI must not assume hangars.

## Verification

- Fresh clone on a clean folder → opens with 0 compile errors and 0 missing-script warnings.
- Dependency-rule test passes; prefab contract test passes (run on user request).
- User: one skirmish to victory and to defeat; save and load if saves are in.
