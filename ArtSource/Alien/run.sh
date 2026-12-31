#!/bin/sh
# Runs one of this folder's scripts in background Blender and waits for it (the Store launcher returns at once).
# Usage: sh ArtSource/Alien/run.sh mesh.py | build.py [args]
cd "$(dirname "$0")/../.."; W=$(pwd -W 2>/dev/null || pwd); s="$1"; shift; log="$W/Logs/Alien_${s%.py}.txt"; rm -f "$log"
"$LOCALAPPDATA/Microsoft/WindowsApps/blender-launcher.exe" -b --factory-startup --python "$W/ArtSource/Alien/$s" -- "$log" "$@" >/dev/null 2>&1
i=0; until grep -q '^BLENDER ' "$log" 2>/dev/null; do sleep 1; i=$((i+1)); [ $i -gt ${LIMIT:-900} ] && { echo TIMEOUT; break; }; done
cat "$log"
