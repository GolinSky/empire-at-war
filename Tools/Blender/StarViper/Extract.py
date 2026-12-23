"""Extract only the StarViper source files from the vanilla FoC archives (read-only)."""
import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / 'Tools/AloImport'))
from source_audit import audit_alo, meg_index, read_meg_member

GAME = Path('D:/SteamLibrary/steamapps/common/Star Wars Empire at War')
OUTPUT = ROOT / 'Temp/SquadronImport/StarViper/Source'
ARCHIVES = [GAME / 'corruption/Data' / name for name in ('models.meg', 'textures.meg')] + \
    [GAME / 'GameData/Data' / name for name in ('models.meg', 'textures.meg')]
indexes = [meg_index(path) for path in ARCHIVES if path.exists()]
provenance = []


def extract(name, folder):
    """First archive wins: expansion data overrides the base game."""
    stem = Path(name).stem.casefold()
    for index in indexes:
        for key in index['members']:
            path = Path(key)
            if path.stem == stem and path.suffix in ({'.alo'} if folder == 'Models' else {'.dds', '.tga'}):
                data, evidence = read_meg_member(index, index['members'][key][0]['member'])
                target = OUTPUT / folder / path.name
                target.parent.mkdir(parents=True, exist_ok=True)
                target.write_bytes(data)
                provenance.append(evidence)
                return target
    raise FileNotFoundError(name)


model = extract('NV_VIRAGO.ALO', 'Models')
audit = audit_alo(model, 'StarViper')
for name in sorted({slot['properties'][key] for mesh in audit['meshes'] for slot in mesh['materials']
                    for key in ('BaseTexture', 'NormalTexture') if key in slot['properties']}):
    extract(name, 'Textures')
(ROOT / 'Tools/Blender/StarViper/Evidence/Provenance.json').write_text(json.dumps(provenance, indent=2))
print(json.dumps({'bones': [(b.get('name'), b.get('parent')) for b in audit['bones']]}, indent=None))
for mesh in audit['meshes']:
    print({k: v for k, v in mesh.items() if k != 'materials' and not isinstance(v, (list, dict))},
          [(s['shader'], s['properties']) for s in mesh['materials']])
print([p['member'] + ' ' + str(p['size']) for p in provenance])
