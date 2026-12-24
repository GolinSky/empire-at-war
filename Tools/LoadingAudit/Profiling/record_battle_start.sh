#!/usr/bin/env bash
# Records the frames of one battle start from a loading tour's player through the Editor's Profiler.
# usage: record_battle_start.sh <run name> <Small|Worst> [callstacks] [player args]
#   callstacks   "GCAlloc" records the call stack of every managed allocation (slow, large file), "" = none
# Output: Logs/LoadingAudit/<run name>.data, the tour itself in Logs/LoadingAudit/<run name>/.
# The Editor must be open and idle; timings of this run are not comparable with a normal tour.
cd "$(dirname "$0")/../../.." || exit 2
NAME=$1; SCEN=$2; STACKS=$3; shift 3
OUT=Logs/LoadingAudit/$NAME/$(echo "$SCEN" | tr A-Z a-z)_01
pwsh -NoProfile -File Tools/LoadingAudit/Run-LoadingAudit.ps1 -Scenario "$SCEN" -Runs 1 -Cycles 1 -RunName "$NAME" -PlayerArgs "--eaw-loading-frame-cap 60 $*" > "Logs/LoadingAudit/$NAME.log" 2>&1 &
RUN=$!
TARGET=""
for i in $(seq 1 40); do
  sleep 0.5
  TARGET=$(unity command diagnostics profiler_targets --json 2>/dev/null | python -I -c "
import sys,json
items=[]
for line in sys.stdin.read().strip().splitlines():
    try: v=json.loads(line)
    except Exception: continue
    items += v if isinstance(v,list) else [v]
for t in items:
    if not t.get('isEditor') and t.get('connectable'): print(t.get('guid')); break")
  [ -n "$TARGET" ] && break
done
[ -n "$TARGET" ] || { echo "no player to connect to"; wait $RUN; exit 1; }
unity command diagnostics profiler_connect --target "$TARGET" --json > /dev/null
if [ -n "$STACKS" ]; then
  unity command diagnostics profiler_record --frames 0 --output-path "Logs/LoadingAudit/$NAME.data" --timeout-seconds 120 --callstacks "$STACKS" --json > /dev/null
else
  unity command diagnostics profiler_record --frames 0 --output-path "Logs/LoadingAudit/$NAME.data" --timeout-seconds 120 --json > /dev/null
fi
# The battle is visible once the tour has written its MenuToBattle row.
for i in $(seq 1 240); do
  sleep 0.25
  grep -q "MenuToBattle" "$OUT/transitions.csv" 2>/dev/null && break
done
unity command diagnostics profiler_record_stop --json | head -c 300; echo
unity command diagnostics profiler_connect --target editor --json > /dev/null
wait $RUN
echo "tour exit=$?  capture: Logs/LoadingAudit/$NAME.data"
