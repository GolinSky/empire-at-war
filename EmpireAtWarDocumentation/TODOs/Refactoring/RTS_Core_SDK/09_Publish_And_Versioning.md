---
category: Refactoring
status: in-progress
created: 2026-12-24
tags:
  - sdk
  - package
  - release
---
# 09 Publish And Versioning

Parent → [[TODOs/Refactoring/RTS_Core_SDK]]. Needs → [[Review/Refactoring/RTS_Core_SDK/06_Package_Layout_And_Assembly]]. Blocked on parent question 2.

## Goal

- A new project installs a tagged package version by git URL. Empire at War keeps editing the source in place.

## Decision (proposed)

- Source of truth: `Assets/RtsCore/` in the Empire at War repo (parent D5).
- A publish script mirrors that folder to a private package repo and tags it (`git subtree split --prefix=Assets/RtsCore`, push, tag `vX.Y.Z`).
- New games reference `…/rts-core.git#vX.Y.Z`. Empire at War never consumes the published copy.
- Why not `?path=` straight into this repo: every install would clone a 5+ GB repo.
- Semantic versions in `package.json` + `CHANGELOG.md`. Breaking for content (renamed serialized field, removed definition field, changed id rule) → major bump + migration note.

## Progress

- 2026-12-25: build tool replaces `git subtree split`: `Tools/RtsCore/Build-Package.ps1` → `unity command rts_core_package_build` → local repo `F:\Private\rts-core`, version `0.1.0`. Fields and rules: `Tools/RtsCore/README.md`.
- First build: 3,670 files + `.meta`; second build identical. 25 root assets use 46 content assets that are not in the package; 134 files hold a unit, faction or planet name (`build-report.json`).
- Open: remove the leaks, install in an empty project, tag and push (user's go-ahead). Steps 1 and 2 are covered only up to the report and the local commit.

## Steps

- [ ] 1. Pre-publish check script: no file under `Assets/RtsCore/` references a GUID outside it except listed vendor GUIDs; no Star Wars name in file names or text assets (word list); validator (plan 07) passes on the package's own data.
- [ ] 2. `Tools/RtsCore/Publish-Package.ps1`: runs the check, splits, pushes, tags. Push needs the user's go-ahead each time.
- [ ] 3. Package `README.md`: install, required third-party with versions, setup command, fixed rules, changelog link.
- [ ] 4. Upgrade guide: how a game moves to a newer tag (run setup again, run validator, read the changelog's migration notes).
- [ ] 5. Serialized-field rename rule for package data classes: `[FormerlySerializedAs]` stays for one major version.

## Edge Cases

- A new game needs a package fix → fix in Empire at War source, publish a new tag, bump the game's reference. Never edit `Library/PackageCache`.
- Local iteration from a second project → temporary `"file:F:/Private/empire-at-war/Assets/RtsCore"` reference; back to the tag before commit.
- Vendor art referenced by shared prefabs is not in the package → README lists the exact vendor assets; missing ones show as pink/missing references, and setup reports them.
- Private repo: licences of vendor assets allow use in the owner's own games, not redistribution → the package repo stays private.

## Verification

- Fresh empty project installs the tag → compiles after the listed third-party is added.
- Pre-publish check fails on a planted outside reference and on a planted content name.
