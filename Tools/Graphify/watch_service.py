"""Windowless Graphify watcher for the per-user `empire-at-war Graphify` task.

Run with the graphifyy tool's pythonw.exe. Catches up on changes made while stopped
(`graphify update .`, which stock `watch` does not do), then runs stock `graphify watch .`.
Rebuilds share Graphify's per-repository lock with the git hooks.
"""

import os
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
LOG = ROOT / "graphify-out" / "watch.log"
LOG_LIMIT_BYTES = 5_000_000


def hide_child_consoles() -> None:
    """pythonw has no console, so each child (graphify's `git` calls) would open a visible one."""
    popen_init = subprocess.Popen.__init__

    def init(self, *args, creationflags=0, **kwargs):
        popen_init(self, *args, creationflags=creationflags | subprocess.CREATE_NO_WINDOW, **kwargs)

    subprocess.Popen.__init__ = init


def main() -> None:
    hide_child_consoles()
    os.chdir(ROOT)
    os.environ["GRAPHIFY_NO_BACKUP"] = "1"
    LOG.parent.mkdir(exist_ok=True)
    if LOG.exists() and LOG.stat().st_size > LOG_LIMIT_BYTES:
        LOG.replace(LOG.with_suffix(".log.1"))
    # pythonw has no console streams; Graphify prints progress, so send it to the log.
    stream = LOG.open("a", encoding="utf-8", buffering=1)
    sys.stdout = sys.stderr = stream

    print("== catch-up: graphify update .", flush=True)
    subprocess.run([sys.executable, "-m", "graphify", "update", "."], cwd=ROOT,
                   stdout=stream, stderr=stream, creationflags=subprocess.CREATE_NO_WINDOW, check=False)

    print("== graphify watch .", flush=True)
    from graphify.watch import watch
    watch(ROOT)


if __name__ == "__main__":
    main()
