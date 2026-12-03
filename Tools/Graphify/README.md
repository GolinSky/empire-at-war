# Graphify (on demand)

Graphify is an optional, on-demand code graph. This checkout has **no Graphify MCP
server, scheduled task or background watcher** (removed 2026-12-03): Serena covers
live C# symbol and reference work, and the watcher-driven MCP failed most queries
while code changed (lock waits, "code kept changing", 78 MB rebuilds).

## Use

- Run only on explicit request: the `/graphify` skill or the `graphify` CLI from the
  repository root. Verify every finding against live source.
- Input scope comes from the root `.graphifyignore` (`Assets/Scripts`, minus
  `Assets/Scripts/Editor` and the generated input actions file).
- Output goes to `graphify-out/`: generated local state, ignored by Git, never
  authoritative documentation.

## Install and update

```powershell
uv tool install graphifyy      # first time
uv tool upgrade graphifyy      # later; close sessions running Graphify first
graphify --version
```

An upgrade fails with `Access is denied` while any process still runs from the tool's
environment (for example a Graphify MCP server started by an old agent session).

## Dated backup folders

Graphify 0.9.54 copies the graph into `graphify-out/<YYYY-MM-DD>/` (~70 MB) before a
rebuild when labels look curated. Its own rebuild writes hub-named labels, so every
rebuild qualified and folders were never pruned (64 folders, 4.8 GB by 2026-12-03).

- Disabled per user with the environment variable `GRAPHIFY_NO_BACKUP=1`
  (Windows user scope). Set it again on another machine or user account:

  ```powershell
  [Environment]::SetEnvironmentVariable('GRAPHIFY_NO_BACKUP', '1', 'User')
  ```
