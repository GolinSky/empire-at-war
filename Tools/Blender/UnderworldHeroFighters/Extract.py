"""Extract the Hound's Tooth and IG-2000 source files from the vanilla FoC archives (read-only)."""
import json
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / 'Tools/AloImport'))
from source_audit import audit_alo, meg_index, read_meg_member

GAME = Path('D:/SteamLibrary/steamapps/common/Star Wars Empire at War')
HEROES = {'BosskHoundsTooth': 'UV_HOUNDSTOOTH.ALO', 'IG88IG2000': 'UV_IG2000.ALO'}
ARCHIVES = [GAME / 'corruption/Data' / name for name in ('models.meg', 'textures.meg')] + \
    [GAME / 'GameData/Data' / name for name in ('models.meg', 'textures.meg')]
indexes = [meg_index(path) for path in ARCHIVES if path.exists()]


def extract(name, target_folder, provenance):
    """First archive wins: expansion data overrides the base game."""
    stem = Path(name).stem.casefold()
    suffixes = {'.alo'} if target_folder.name == 'Models' else {'.dds', '.tga'}
    for index in indexes:
        for key in index['members']:
            path = Path(key)
            if path.stem == stem and path.suffix in suffixes:
                data, evidence = read_meg_member(index, index['members'][key][0]['member'])
                target = target_folder / path.name
                target.parent.mkdir(parents=True, exist_ok=True)
                target.write_bytes(data)
                provenance.append(evidence)
                return target
    raise FileNotFoundError(name)


for stem, alo in HEROES.items():
    output = ROOT / 'Temp/SquadronImport' / stem / 'Source'
    provenance = []
    model = extract(alo, output / 'Models', provenance)
    audit = audit_alo(model, stem)
    for name in sorted({slot['properties'][key] for mesh in audit['meshes'] for slot in mesh['materials']
                        for key in ('BaseTexture', 'NormalTexture') if key in slot['properties']}):
        extract(name, output / 'Textures', provenance)
    (ROOT / 'Tools/Blender/UnderworldHeroFighters/Evidence' / (stem + 'Provenance.json')).write_text(json.dumps(provenance, indent=2))
    print(stem, json.dumps({'bones': [(b.get('name'), b.get('parent')) for b in audit['bones']]}))
    for mesh in audit['meshes']:
        print('  ', {k: v for k, v in mesh.items() if k != 'materials' and not isinstance(v, (list, dict))},
              [(s['shader'], s['properties']) for s in mesh['materials']])
    print('  ', [p['member'] + ' ' + str(p['size']) for p in provenance])
