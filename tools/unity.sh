#!/usr/bin/env bash
# Usage (from project root):
#   tools/unity.sh compile                 compile + import new assets, print errors
#   tools/unity.sh area <Area>             run only DarkRoad.EditorTools.<Area>Setup.Run (materials/prefabs for your area)
#   tools/unity.sh setup                   run ALL area setups + ProjectSetup (lead)
#   tools/unity.sh build                   build Builds/DarkRoad.exe
#   tools/unity.sh shot "<name>" "x,y,z,yaw,pitch" [more name/pose pairs...]
#                                          build-less? NO: runs the existing Builds/DarkRoad.exe and saves Builds/AutoShots/<name>.png
# A global lock serializes all Unity runs across agents (only one Unity per project). Waits up to 30 min.
set -u
ROOT_U="$(cd "$(dirname "$0")/.." && pwd)"
ROOT="$(cd "$ROOT_U" && pwd -W)"
UNITY="/d/Unity/Editors/6000.3.30f1/Editor/Unity.exe"
LOCK="$ROOT_U/Temp_unity_lock"
mkdir -p "$ROOT_U/Logs"
waited=0
until mkdir "$LOCK" 2>/dev/null; do
  if [ $waited -eq 0 ]; then echo "waiting for unity lock (held by: $(cat "$LOCK/owner" 2>/dev/null))..."; fi
  sleep 5; waited=$((waited+5))
  if [ $waited -gt 1800 ]; then echo "lock timeout"; exit 3; fi
done
echo "${AGENT_NAME:-?} $1 $(date +%T)" > "$LOCK/owner"
trap 'rm -rf "$LOCK"' EXIT

MODE="${1:-compile}"
LOG="$ROOT/Logs/batch_${MODE}_${AGENT_NAME:-lead}.log"
case "$MODE" in
  compile) "$UNITY" -batchmode -nographics -projectPath "$ROOT" -logFile "$LOG" -quit ;;
  area)    "$UNITY" -batchmode -nographics -projectPath "$ROOT" -logFile "$LOG" -executeMethod DarkRoad.EditorTools.SetupAll.Run -area "$2" -quit ;;
  setup)   "$UNITY" -batchmode -nographics -projectPath "$ROOT" -logFile "$LOG" -executeMethod DarkRoad.EditorTools.SetupAll.Run -quit ;;
  build)   "$UNITY" -batchmode -nographics -projectPath "$ROOT" -logFile "$LOG" -executeMethod DarkRoad.EditorTools.ProjectSetup.BuildWindows -quit ;;
  shot)
    shift; ARGS=""
    while [ $# -ge 2 ]; do ARGS="$ARGS -shot $1=$2"; shift 2; done
    (cd "$ROOT_U/Builds" && timeout 180 ./DarkRoad.exe -skipintro $ARGS -screen-width 1600 -screen-height 900 -screen-fullscreen 0 -logFile "$ROOT/Logs/player_${AGENT_NAME:-lead}.log" >/dev/null 2>&1)
    grep -E "\[Shot\]|Exception" "$ROOT_U/Logs/player_${AGENT_NAME:-lead}.log" | head -20
    echo "shots in Builds/AutoShots/"; exit 0 ;;
esac
echo "exit=$?"
grep -E "error CS|Exception|\[Setup|\[SetupAll\]|Build (succeeded|failed)|Compilation failed|FAILED" "$LOG" | sort -u | head -60
