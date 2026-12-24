#!/usr/bin/env bash
# Plays the whole game (Dev/Playthrough.cs) on several generated worlds and sums up each run:
# how many goals it met, when, where it got stuck, and what it warned about.
#   tools/playtest.sh            # seeds 1-12
#   tools/playtest.sh 3 5 9      # just those
# Logs go to $PLAYTEST_LOGS (default /tmp/np_playtest). $PLAYTEST_JOBS runs at once (default 4).
set -u
cd "$(dirname "$0")/../TileGame" || exit 1
seeds=("$@"); [ ${#seeds[@]} -eq 0 ] && seeds=($(seq 1 12))
logs=${PLAYTEST_LOGS:-/tmp/np_playtest}
mkdir -p "$logs"
dotnet build -v q >/dev/null 2>&1 || { echo "build failed"; exit 1; }
printf '%s\n' "${seeds[@]}" | xargs -P "${PLAYTEST_JOBS:-4}" -I{} sh -c \
  'NP_SCRIPT=play NP_SEED={} NP_FAST=1 timeout 900 xvfb-run -a -s "-screen 0 1280x800x24" dotnet run --no-build >"$0/seed_{}.log" 2>&1' "$logs"
printf "%-5s %-6s %-8s %-6s %s\n" seed goals time warns "stuck at / notes"
for s in "${seeds[@]}"; do
  log="$logs/seed_$s.log"
  goals=$(grep -c "^play: goal " "$log")
  last=$(grep "^play: goal " "$log" | tail -1 | sed -E 's/.* at ([0-9]+)s.*/\1/')
  warns=$(grep -E "^play: " "$log" | grep -vcE "^play: (goal|opening|waited|engine|the blast|moving|running|a beast)")
  stuck=$(grep -o "STUCK at goal.*(at" "$log" | sed 's/ (at//')
  iron=$(grep -q "smelted iron by itself" "$log" && echo "furnace smelts" || echo "")
  printf "%-5s %-6s %-8s %-6s %s %s\n" "$s" "$goals/39" "${last:-?}s" "$warns" "${stuck}" "$iron"
done
