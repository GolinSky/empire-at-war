# Graphify (automatic)

Graphify 0.9.125 keeps a code graph of `Assets/Scripts` current with no manual steps.
Setup follows the official docs ([keep the graph fresh](https://docs.graphify.com/open-source/features/keep-the-graph-fresh.md),
[MCP server](https://docs.graphify.com/open-source/mcp-server.md)).

## How it stays current

| Layer | What | When |
|---|---|---|
| Watcher | per-user task `empire-at-war Graphify` → `watch_service.py` → stock `graphify watch .` | ~35 s after saves settle (3 s debounce + ~30 s rebuild), uncommitted edits included |
| Catch-up | `watch_service.py` runs `graphify update .` before watching | at sign-in / task restart |
| Git hooks | `graphify hook install`: post-commit, post-checkout, post-merge, post-rewrite (appended after the Git LFS lines) | after git events, in the background |
| MCP | stock read-only `graphify-mcp <abs>/graphify-out/graph.json` in every agent config | reloads `graph.json` on change; never rebuilds, never needs a restart |

- Rebuilds share Graphify's per-repository lock (works on Windows since the upgrade), so watch and hooks queue instead of racing.
- The task runs hidden (`pythonw.exe`), ignores a second instance and restarts the watcher within 5 min if it exits.
- Code-only (`.graphify_build.json`: `code_only`): local tree-sitter parsing, no LLM, no API key.

## Scope

Root `.graphifyignore`: `Assets/Scripts` only, minus `Assets/Scripts/Editor`, `*.meta`, `*.asmdef`
and the generated `Platform/Input/GameInputActions.cs`. `graphify-out/` is Git-ignored local
state, never authoritative documentation.

## Setup (once per clone/user, safe to repeat)

```powershell
& ./Tools/Graphify/Setup-Graphify.ps1
```

Installs `graphifyy[watch,mcp]`, sets `GRAPHIFY_NO_BACKUP=1` (user), builds the graph if missing,
installs the git hooks and registers/starts the task. The MCP entries in `.mcp.json`,
`.codex/config.toml`, `.agents`, `.antigravity` and `.gemini` use the absolute path
`F:/Private/empire-at-war/graphify-out/graph.json`; another checkout path needs those edited.

## Status and recovery

```powershell
Get-ScheduledTask -TaskName 'empire-at-war Graphify'
Get-Content graphify-out/watch.log -Tail 20      # watcher
Get-Content ~/.cache/graphify-rebuild.log -Tail 20 # git hooks
graphify hook status
```

- Full rebuild from scratch: stop the task, delete `graphify-out/`, rerun setup.
- Upgrade: `Stop-ScheduledTask` the task and close sessions running `graphify-mcp`
  (they lock the tool's files: `Access is denied`), then `uv tool upgrade graphifyy` and rerun setup.

## Known issues (0.9.125)

- **Dated backup folders:** before each rebuild Graphify copies the graph to `graphify-out/<YYYY-MM-DD>/`
  (~70 MB) when labels look curated, and its own hub labels always do. `GRAPHIFY_NO_BACKUP=1`
  (user env, task, MCP env) disables it. 0.9.54 had accumulated 64 folders / 4.8 GB.
- Graph structure is syntactic (tree-sitter): less exact than Serena's Roslyn references.
