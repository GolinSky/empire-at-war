#!/usr/bin/env bash
# Usage: Tools/Refactor/run_specs.sh <spec>...   move -> compile -> commit per spec; stops on a compile error.
set -u
cd "$(dirname "$0")/../.."
wait_ready() { for i in $(seq 1 30); do unity command editor status --json 2>/dev/null | grep -q '"status":"ready"' && return 0; sleep 3; done; return 1; }
for spec in "$@"; do
  t0=$(date +%s)
  python Tools/Refactor/feature_move.py "$spec" 2>&1 | grep -v "LF will\|^warning" | grep -E "moves:|WARN|failed" || exit 1
  for d in $(find Assets/Scripts -type d -empty); do rmdir "$d"; git rm -q --cached "$d.meta" 2>/dev/null; rm -f "$d.meta"; done
  wait_ready; unity command script eval --code 'UnityEditor.AssetDatabase.Refresh();' >/dev/null 2>&1; wait_ready
  out=$(unity recompile --timeout 300 2>&1)
  if echo "$out" | grep -q "^error\|Error:"; then
    echo "COMPILE FAILED: $spec"; echo "$out" | head -30
    unity command console get --json --level error 2>/dev/null | python -c "
import json,sys
seen=set()
for e in json.load(sys.stdin).get('entries',[]):
    m=e['message'].split('\n')[0]
    if 'error CS' in m and m not in seen: seen.add(m); print(m[:250])" | head -30
    exit 1
  fi
  git add -A Assets/Scripts Tools/Blender Tools/Performance Tools/Refactor Tools/BattleBuilder Tools/BattleSimulator 2>/dev/null
  msg=$(head -1 "$spec" | sed 's/^# //')
  git commit -q -m "$msg (move only)" -m "Spec: $spec. Namespaces follow the folder; GUIDs kept (git mv with .meta). Compile clean; tests deferred to the end of W4." 2>/dev/null
  echo "$(git log -1 --format=%h) $msg  [$(( $(date +%s) - t0 ))s]"
done
