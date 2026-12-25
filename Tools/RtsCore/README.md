# RTS Core Package Build

Copies the reusable RTS code and its assets out of this project into a Unity package folder (`com.golinsky.rts-core`).

```powershell
pwsh -File Tools/RtsCore/Build-Package.ps1 [-Output F:\Private\rts-core]
unity command rts_core_package_build --output <folder> --dry_run true --timeout 600   # report only → Logs/RtsCorePackage
```

## Rules

- Needs the open Editor. The command blocks it for ~1 min; the script takes ~3 min with the commit.
- Copies the working tree, uncommitted edits included.
- Reads this project only; files keep their asset ids (`.meta` copied). `Assets/X` → `<output>/X`.
- Everything in the output except `.git` is replaced. A non-empty folder without this package's `package.json` → error, nothing deleted.
- The script commits to a local repo. It never adds a remote, pushes or tags.
- Code: `Assets/Game/Editor/Packaging`.

## Manifest: `package-manifest.json`

| Field | Meaning |
|---|---|
| `version` | `package.json` version and commit message |
| `codeRoots`, `vendorRoots`, `assetRoots` | Files or folders copied whole |
| `excluded` | Left out of the roots; still copied when an asset uses it |
| `contentFolders` | This game's content: never copied. Wins over roots. A use of it = a leak in the report |
| `ignoredContentNames` | Unit or planet names that are also plain words |

- Paths start at the project root. `*` = any part of one file or folder name.
- New shared folder → add it to `assetRoots`. New content folder → add it to `contentFolders`.
- Anything else a root uses is copied as `support`.

## Report: `build-report.json`

- `leaks`: root asset → leaked asset → the asset that holds the reference.
- `missingAssemblies`: an assembly in the package names one that is not → add its folder to `vendorRoots`.
- `generatedAssemblies`: `.asmdef` files made in the output for vendor scripts that have none here.
- `scriptsWithoutAssembly`: would not compile in a package.
- `contentNames`: file → unit, faction and planet names in its name or text (comments included).

## Edge Cases

- Content loaded by name (`Resources`, address string, `Assets/...` path in code) is not found.
