#!/usr/bin/env bash
# Runs the scenario battles in a built DEVELOPMENT player, height separation off and on, and collects the telemetry.
# usage: Tools/BattleAudit/Scenarios/run_player.sh <player.exe> [runs] [runName] [scenario names...]
#   runs default 1; runName default player_<yyyyMMdd_HHmmss>; scenarios default: scenarios dreadnoughts spectator.
#   Each battle writes Logs/BattleScenarios/<runName>_<scenario>_<off|on><run>/: scenario.json, manifest.json,
#   player.log and copies of the battle's telemetry files. The log of all battles is <runName>_run.log beside them.
# Exit 0 = every battle done, 1 = a battle failed (the others still run), 2 = nothing started.
set -u
export PYTHONDONTWRITEBYTECODE=1
# A development player streams a .raw Profiler log of ~40 GB per battle: keep it off the system drive.
export EAW_CAPTURE_DIR=${EAW_CAPTURE_DIR:-D:\\EawCaptures}
BATTLE_WALL_SECONDS=2400
[ $# -ge 1 ] && [ -f "$1" ] || { echo "usage: run_player.sh <player.exe> [runs] [runName] [scenario names...]"; exit 2; }
EXE=$(cd "$(dirname "$1")" && pwd)/$(basename "$1")
RUNS=${2:-1}
NAME=${3:-player_$(date +%Y%m%d_%H%M%S)}
shift $(($# < 3 ? $# : 3))
[ $# -gt 0 ] || set -- scenarios dreadnoughts spectator
HERE=$(cd "$(dirname "$0")" && pwd -W)
ROOT=$(cd "$HERE/../../.." && pwd -W)
TELEMETRY=$(cygpath -m "$USERPROFILE")/AppData/LocalLow/GolinSkyCompany/EmpireAtWar/BattleTelemetry
RESULTS=$ROOT/Logs/BattleScenarios
mkdir -p "$RESULTS"
LOG=$RESULTS/${NAME}_run.log
FAILED=0

log() { echo "$(date +%H:%M:%S) $*" | tee -a "$LOG"; }

# field <json file> <key>...: prints one value of a JSON file.
field() { python -c "import functools,json,sys
print(functools.reduce(lambda d, k: d[k], sys.argv[2:], json.load(open(sys.argv[1], encoding='utf-8'))))" "$@" | tr -d '\r'; }

# battle <scenario name> <off|on> <run number>
battle() {
  local out=$RESULTS/${NAME}_$1_$2$3 code stem map
  [ ! -e "$out" ] || { log "FAIL $out exists"; return 1; }
  mkdir -p "$out"
  python -c "import json,sys
d = json.load(open(sys.argv[1], encoding='utf-8'))
d['battle']['heightSeparation'] = sys.argv[3] == 'on'
json.dump(d, open(sys.argv[2], 'w', encoding='utf-8'), indent=1)" "$HERE/$1.json" "$out/scenario.json" "$2" || { log "FAIL $1.json"; return 1; }
  log "START $1 heightSeparation=$2 run=$3 -> $out"
  timeout --kill-after=10 "$BATTLE_WALL_SECONDS" "$EXE" -screen-fullscreen 0 -screen-width 1600 -screen-height 900 \
    -logFile "$out/player.log" --eaw-scenario "$out/scenario.json" --eaw-out "$out"
  code=$?
  [ $code -eq 0 ] || { log "FAIL exit=$code, see $out/player.log"; return 1; }
  # A player without the scenario code (release build) or closed by hand exits 0 without a finished manifest.
  [ -f "$out/manifest.json" ] && stem=$(field "$out/manifest.json" telemetryStem) && [ -n "$stem" ] ||
    { log "FAIL no finished manifest: is this a development build?"; return 1; }
  [ "$(field "$out/manifest.json" mapSeed)" = "$(field "$out/scenario.json" battle seed)" ] ||
    { log "FAIL telemetry $stem has another map seed: did another battle run at the same time?"; return 1; }
  map=$(field "$out/manifest.json" mapFile)
  cp "$TELEMETRY/$stem"_* "$TELEMETRY/$map" "$out/" || { log "FAIL telemetry copy"; return 1; }
  log "DONE $stem"
}

for ((run = 1; run <= RUNS; run++)); do
  for scenario in "$@"; do
    for toggle in off on; do
      battle "$scenario" "$toggle" "$run" || FAILED=1
    done
  done
done
exit $FAILED
