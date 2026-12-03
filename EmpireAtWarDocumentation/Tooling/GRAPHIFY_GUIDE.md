---
type: technical-reference
system:
  - tooling
updated: 2026-12-03
---
# Graphify

## Decision (2026-12-03)

- Graphify `0.9.125`, fully automatic: stock `graphify watch` (hidden per-user task) + `graphify hook install` git hooks + stock read-only `graphify-mcp` in every agent config.
- Why: official docs setup; the MCP reloads `graph.json` itself and never rebuilds, so queries never wait on locks.
- Avoid: query-time rebuild wrappers (the 0.9.54 `run.py mcp` adapter failed most calls), manual `graphify update`, MCP restarts, a second watcher.

## Rules

- Graphify → orientation, subsystems, impact (`affected`), A→B paths. Serena → exact references, renames, edits.
- Confirm with Serena `find_referencing_symbols` before any edit or rename; the graph never proves a reference is absent.
- `graphify-out/` is generated local state, Git-ignored, never authoritative documentation.

## Important Values

- Update latency: ~35 s after saves settle (3 s debounce + ~30 s rebuild); full build 30 s; ~31k nodes, ~113k edges.
- Scope: `Assets/Scripts` minus `Editor`, `*.meta`, `*.asmdef`, `Platform/Input/GameInputActions.cs` (`.graphifyignore`).
- Verified 2026-12-03 in one MCP session, no restart: uncommitted add 40 s, rename (old node gone) 34 s, delete 34 s.

## Edge Cases

- Graphify writes a ~70 MB dated backup folder per rebuild day (own hub labels count as "curated") → `GRAPHIFY_NO_BACKUP=1` in user env, task and MCP env.
- `uv tool upgrade graphifyy` → `Access is denied` while any `graphify-mcp` or watcher runs; stop task + close sessions first.
- Git hooks append after the Git LFS hook lines; `graphify hook uninstall` removes only Graphify's blocks.

## Files

- `Tools/Graphify/README.md` — setup, status, recovery.
- `Tools/Graphify/Setup-Graphify.ps1`, `Tools/Graphify/watch_service.py`
- `.graphifyignore`
