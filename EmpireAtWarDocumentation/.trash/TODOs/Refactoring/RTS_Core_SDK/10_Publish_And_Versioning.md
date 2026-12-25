---
category: Refactoring
status: todo
created: 2026-12-24
tags:
  - sdk
  - package
  - release
---
# 10 Publish And Versioning

Parent → [[TODOs/Refactoring/RTS_Core_SDK]]. Needs → [[TODOs/Refactoring/RTS_Core_SDK/07_Starter_Project]]. Blocked on parent question 2 (name, repo).

## Goal

- The package lives in its own git location. Empire at War and every new game pin it by commit.

## Decision (proposed)

- Same pattern as `ScriptUtilities`: git URL + `?path=` + commit hash in `Packages/manifest.json`.
- Semantic versions in `package.json` + `CHANGELOG.md`. Breaking change → major bump + a migration note.
- Why pin by commit: a game upgrades on purpose, never by accident.

## Steps

- [ ] 1. Move `Packages/com.golinsky.rts-core/` to its repo with history (`git subtree split` or `git filter-repo`); Empire at War switches from embedded to git reference in one commit.
- [ ] 2. Package repo has a small test project that runs `RtsCore.Tests.Editor`.
- [ ] 3. `README.md`: what is inside, what is not, required manifest entries (VContainer, script-utils, Addressables), the layer rule.
- [ ] 4. Local development: a game switches to `"file:../rts-core"` while a package change is in progress, back to the pinned commit before commit.
- [ ] 5. Jenkins: the isolated build worktree must resolve the git package → check credentials/cache in `Tools/Jenkins/README.md` before the first build.
- [ ] 6. Record the promotion rule (parent D5) and the "no content enums, no vendor code" rule in the package `README.md`.

## Edge Cases

- Package change needed by Empire at War mid-task → do it in the package repo, bump the pin; never edit `Library/PackageCache`.
- A UPM package cannot pull VContainer or script-utils by git URL → documented manifest entries; a setup check in the package's Editor assembly reports a missing one.
- Two games on different package versions → fine; each pin is independent.

## Verification

- Empire at War on the git reference: `unity recompile --json` 0 errors, one Jenkins build green.
- Starter on the same commit: fresh clone compiles.
