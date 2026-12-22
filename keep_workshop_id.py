"""Before an install: take over the Workshop id that the game wrote into the installed mod.json.

python keep_workshop_id.py INSTALLED_MOD_JSON     runs by itself in `dotnet build -p:Deploy=true`

Without the id, the next upload from the game would make a second Workshop page.
"""
import json
import pathlib
import sys

installed, source = pathlib.Path(sys.argv[1]), pathlib.Path(__file__).with_name('mod.json')
if installed.exists():
    old = json.loads(installed.read_text(encoding='utf-8-sig')).get('workshopId') or ''
    mod = json.loads(source.read_text(encoding='utf-8-sig'))
    if old and mod.get('workshopId') != old:
        if mod.get('workshopId'): sys.exit(f"mod.json has Workshop id {mod['workshopId']}, the installed mod has {old}: check which is right.")
        mod['workshopId'] = old
        source.write_text(json.dumps(mod, ensure_ascii=False) + '\n', encoding='utf-8')
        print('Took over Workshop id', old)
