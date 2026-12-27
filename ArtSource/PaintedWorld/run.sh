#!/bin/sh
# Runs one of these scripts in background Blender and waits for it (the Store launcher returns at once). Usage: run.sh rooms.py [args]
cd "$(dirname "$0")/../.."; W=$(pwd -W 2>/dev/null || pwd); log="$W/Logs/blender_$1$TAG.txt"; rm -f "$log"; s=$1; shift
wrap="import sys,traceback;sys.stdout=sys.stderr=open(r'$log','w',buffering=1)
try:
    import runpy;runpy.run_path(r'$W/ArtSource/PaintedWorld/$s',run_name='__main__');print('BLENDER OK')
except BaseException: traceback.print_exc();print('BLENDER FAILED')"
"$LOCALAPPDATA/Microsoft/WindowsApps/blender-launcher.exe" -b --factory-startup --python-expr "$wrap" -- "$@" >/dev/null 2>&1
i=0; until grep -q '^BLENDER ' "$log" 2>/dev/null; do sleep .5; i=$((i+1)); [ $i -gt ${LIMIT:-220} ] && { echo TIMEOUT; break; }; done
cat "$log"
