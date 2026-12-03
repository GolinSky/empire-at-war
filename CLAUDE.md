# Claude Code Instructions

Repository-wide agent policy lives in `AGENTS.md`. Read and follow it before any work.

@AGENTS.md

Run only the tests created, changed or related to the current work. Follow the `Local Test Execution Override (Codex and Claude)` in `AGENTS.md`; never run the full suite unless the user asks.

Claude-specific MCP servers are mirrored from `.codex/config.toml` in `.mcp.json`.

Follow `C# Editing Workflow` in `AGENTS.md` for every `.cs` change: Serena tools are `mcp__serena__*`; do not use ad-hoc Bash `sed`/heredoc rewrites on `.cs` files even where auto mode allows them; the only scripted path is `Tools/Refactor/feature_move.py` for bulk moves, as that section describes. Claude Code keeps Serena's tool list from session start: tools Serena added later (such as `restart_language_server`) appear only in a new session; use `Tools/Serena/Stop-Serena.ps1` + `Start-Serena.ps1` meanwhile.
