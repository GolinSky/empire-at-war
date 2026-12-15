#!/usr/bin/env bash
# Runs one battle from a scenario file in the open Editor: Play Mode -> battle -> line-ups and scenarios -> stop.
# usage: Tools/BattleAudit/Scenarios/run_battle.sh <scenario.json> [outDir]
#   outDir default: Logs/BattleScenarios/<yyyyMMdd_HHmmss>/ under the project root (git-ignored).
#   writes <outDir>/manifest.json (ScenarioRunner.cs) and <outDir>/run.log (this script).
set -u
export PYTHONDONTWRITEBYTECODE=1
SCENARIO=$(cd "$(dirname "$1")" && pwd -W)/$(basename "$1")
ROOT=$(cd "$(dirname "$0")/../../.." && pwd -W)
OUT=${2:-$ROOT/Logs/BattleScenarios/$(date +%Y%m%d_%H%M%S)}
mkdir -p "$OUT"
OUT=$(cd "$OUT" && pwd -W)
cd "$ROOT" || exit 2
LOG=$OUT/run.log
RUNNER=Tools/BattleAudit/Scenarios/ScenarioRunner.cs

log() { echo "$(date +%H:%M:%S) $*" | tee -a "$LOG"; }

# call <entry> <json args>: prints the entry's return value; non-zero exit when it threw or timed out.
call() {
  local out
  out=$(timeout 120 unity command script run --project-path "$ROOT" --file "$RUNNER" --entry "ScenarioRunner.$1" --args "$2" --timeout 110 --json 2>&1)
  local code=$?
  echo "$out" | python -c "import json,sys
try: print(json.load(sys.stdin)['result'])
except Exception: sys.exit(1)" 2>/dev/null || { echo "$out" | tail -3; return 1; }
  return $code
}

stop_play_mode() {
  log "STOP $(timeout 60 unity command editor.playmode stop --project-path "$ROOT" 2>&1 | tail -1)"
  for _ in $(seq 1 30); do
    timeout 30 unity command editor status --project-path "$ROOT" --json 2>/dev/null | grep -q '"playMode":"stopped"' && { log "Play Mode stopped"; return; }
    sleep 2
  done
  log "WARNING: Play Mode did not report stopped"
}

fail() { log "FAIL $*"; stop_play_mode; exit 1; }

# Preconditions: Editor ready, not compiling, not playing; MainMenuScene open and clean.
STATUS=$(timeout 60 unity command editor status --project-path "$ROOT" --json 2>&1)
SCENES=$(timeout 60 unity command scene list_open --project-path "$ROOT" --json 2>&1)
echo "$STATUS" | grep -q '"status":"ready"' && echo "$STATUS" | grep -q '"compiling":false' &&
  echo "$STATUS" | grep -q '"playMode":"stopped"' && echo "$SCENES" | grep -q '"name":"MainMenuScene"' &&
  ! echo "$SCENES" | grep -q '"isDirty":true' || { log "BLOCKED editor=$STATUS scenes=$SCENES"; exit 2; }

log "SCENARIO $SCENARIO -> $OUT"
log "PLAY $(timeout 60 unity command editor.playmode start --project-path "$ROOT" 2>&1 | tail -1)"
for _ in $(seq 1 60); do r=$(call Ready '[]' 2>/dev/null) && [ "$r" = menu ] && break; sleep 3; done
[ "$r" = menu ] || fail "main menu not ready: $r"
r=$(call StartBattle "[\"$SCENARIO\"]") || fail "StartBattle: $r"; log "START $r"
for _ in $(seq 1 60); do r=$(call Ready '[]' 2>/dev/null) && [[ "$r" == "battle Running"* ]] && break; sleep 3; done
[[ "$r" == "battle Running"* ]] || fail "battle not running: $r"
r=$(call Prepare "[\"$SCENARIO\", \"$OUT\"]") || fail "Prepare: $r"; log "PREPARE $r"
sleep 3
r=$(call AssignGroups "[\"$SCENARIO\", \"$OUT\"]") || fail "AssignGroups: $r"; log "GROUPS $r"

read -r STEPS MIN_SECONDS <<< "$(python -c "import json,sys; d=json.load(open(sys.argv[1])); print(len(d.get('steps', [])), d['battle'].get('minGameSeconds', 0))" "$SCENARIO")"
for ((i = 0; i < STEPS; i++)); do
  r=$(call Lineup "[\"$SCENARIO\", \"$OUT\", $i]") || fail "Lineup $i: $r"; log "LINEUP $r"
  r=$(call Scenario "[\"$SCENARIO\", \"$OUT\", $i]") || fail "Scenario $i: $r"; log "SCENARIO $r"
done
while :; do
  c=$(call Clock '[]') || fail "Clock: $c"
  [[ "$c" == Running* ]] || { log "battle no longer running: $c"; break; }
  clock=$(echo "$c" | sed -n 's/.*clock=\([0-9.]*\).*/\1/p')
  python -c "import sys; sys.exit(0 if float(sys.argv[1]) >= float(sys.argv[2]) else 1)" "${clock:-0}" "$MIN_SECONDS" && break
  log "CLOCK $c"
  sleep 20
done
r=$(call Finish "[\"$OUT\"]") || fail "Finish: $r"; log "FINISH $r"
stop_play_mode
log "DONE"
