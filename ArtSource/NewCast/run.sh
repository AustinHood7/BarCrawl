#!/bin/sh
# Runs build.py in background Blender and waits for it (the Store launcher returns at once).
# Usage: sh ArtSource/NewCast/run.sh [Jock|Curls|Varsity ...] [--regions]
cd "$(dirname "$0")/../.."; W=$(pwd -W 2>/dev/null || pwd); log="$W/Logs/NewCast.txt"; rm -f "$log"
"$LOCALAPPDATA/Microsoft/WindowsApps/blender-launcher.exe" -b --factory-startup --python "$W/ArtSource/NewCast/build.py" -- "$@" >/dev/null 2>&1
i=0; until grep -q '^BLENDER ' "$log" 2>/dev/null; do sleep .5; i=$((i+1)); [ $i -gt ${LIMIT:-400} ] && { echo TIMEOUT; break; }; done
cat "$log"
