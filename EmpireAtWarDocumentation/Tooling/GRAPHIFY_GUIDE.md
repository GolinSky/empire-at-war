---
type: technical-reference
system:
  - tooling
updated: 2026-12-03
---
# Graphify

## Decision (2026-12-03)

- Graphify is on demand only: `/graphify` skill or `graphify` CLI on explicit request.
- Removed: Graphify MCP server (all agent configs), `empire-at-war Graphify` scheduled task, watcher adapter (`run.py`, `freshness.py`, `watch.json`).
- Why: MCP queries rebuilt a 78 MB graph first → lock waits / "code kept changing" errors; 9 Claude calls in 776 sessions, several failed; Serena covers symbol work.
- Avoid: re-adding an MCP server or watcher without solving query-time rebuild contention.

## Rules

- Canonical notes: `Tools/Graphify/README.md`; repository `AGENTS.md` defines agent usage.
- Verify graph findings against live source.
- Index scope: `Assets/Scripts` via root `.graphifyignore`; not an Obsidian knowledge index.
- `graphify-out/` is generated local state, Git-ignored, never authoritative documentation.

## Edge Cases

- Graphify `0.9.54` writes a ~70 MB dated backup folder per rebuild day (auto hub labels count as "curated") → set `GRAPHIFY_NO_BACKUP=1` (user env).
- `uv tool upgrade graphifyy` fails with `Access is denied` while any process runs from the tool env.

## Files

- `Tools/Graphify/README.md`
- `.graphifyignore`
- [[Rules/AGENTS]]
- [[Tooling/00_Tooling]]
