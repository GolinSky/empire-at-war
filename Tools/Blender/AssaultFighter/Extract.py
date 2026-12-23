"""Extract only the Pirate Assault Fighter source files from the vanilla archives (read-only)."""
import json
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / 'Tools/AloImport'))
from source_audit import audit_alo, meg_index, read_meg_member

GAME = Path('D:/SteamLibrary/steamapps/common/Star Wars Empire at War/GameData/Data')
OUTPUT = ROOT / 'Temp/SquadronImport/AssaultFighter/Source'
provenance = []
# FoC models.meg / textures.meg hold no copy; the expansion reuses the base-game files.
for archive, member in [('models.meg', 'data/art/models/nv_black_sun_fighter.alo'),
                        ('textures.meg', 'data/art/textures/nv_black_sun_fighter.dds'),
                        ('textures.meg', 'data/art/textures/nv_black_sun_fighter_bump.dds')]:
    index = meg_index(GAME / archive)
    data, evidence = read_meg_member(index, index['members'][member][0]['member'])
    target = OUTPUT / ('Models' if archive == 'models.meg' else 'Textures') / Path(member).name
    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_bytes(data)
    provenance.append(evidence)
(ROOT / 'Tools/Blender/AssaultFighter/Evidence/Provenance.json').write_text(json.dumps(provenance, indent=2))
audit = audit_alo(OUTPUT / 'Models/nv_black_sun_fighter.alo', 'AssaultFighter')
for bone in audit['bones']:
    print(bone['index'], bone['name'], bone['parent_index'], [round(v, 3) for v in bone['matrix']])
print(audit['proxies'])
for mesh in audit['meshes']:
    print(mesh['index'], mesh['name'], mesh['hidden'], mesh['collision'],
          [(s['shader'], s['triangleCount'], s['properties']) for s in mesh['materials']])
