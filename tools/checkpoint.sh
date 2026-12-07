#!/usr/bin/env bash
# OWNER: lead. Checkpoint commit + push to pseudo-main (never main). Usage: tools/checkpoint.sh "message"
set -e
cd "$(dirname "$0")/.."
br=$(git rev-parse --abbrev-ref HEAD)
[ "$br" = "pseudo-main" ] || { echo "refusing: on branch $br, expected pseudo-main"; exit 1; }
git add -A
git diff --cached --quiet && { echo "nothing to commit"; exit 0; }
git commit -q -m "${1:-WIP checkpoint}"
git push -q origin pseudo-main
git log -1 --format='%h %s'
