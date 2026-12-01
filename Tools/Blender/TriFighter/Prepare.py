"""Stage the exact FotR Droid Tri-Fighter source and lossless texture conversion.

Run: uv run --with pillow python Tools/Blender/TriFighter/Prepare.py
- Visible hull: objObject02_LOD2 (2,998 tris). LOD1 (1,498) / LOD0 (448) are lower-detail copies;
  they stay in the FBX but are disabled in Unity. MuzzleA_00..03 (alDefault.fx) and Collision are helpers.
"""
import json
import sys
from pathlib import Path
from PIL import Image

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / 'Tools/AloImport'))
from source_audit import audit_alo, resolve_source, sha256

SOURCE = Path('D:/SteamLibrary/steamapps/workshop/content/32470/1976399102/Data/Art')
OUTPUT = ROOT / 'Temp/SquadronImport/TriFighter/Output'
EVIDENCE = ROOT / 'Tools/Blender/TriFighter/Evidence'
STEM = 'TriFighter'
VISIBLE = {'objObject02_LOD2'}
OUTPUT.mkdir(parents=True, exist_ok=True)
(OUTPUT / 'Textures').mkdir(exist_ok=True)
EVIDENCE.mkdir(parents=True, exist_ok=True)
audit = audit_alo(SOURCE / 'Models/CIS_Trifighter.alo', STEM)
policies, textures, manifest = [], {}, []
for mesh in audit['meshes']:
    for slot in mesh['materials']:
        mappings = []
        for name, semantic in [('BaseTexture', 'albedo'), ('NormalTexture', 'normal')]:
            if name not in slot['properties']:
                continue
            source_name = slot['properties'][name]
            source = resolve_source(SOURCE, 'Textures/' + source_name)
            target = OUTPUT / 'Textures' / (STEM + '_' + Path(source_name).stem + '.png')
            image = Image.open(source).convert('RGBA')
            image.save(target)
            textures[source_name.casefold()] = {'path': str(target), 'size': image.size,
                'source': str(source), 'sha256': sha256(source)}
            mappings.append({'source': source_name, 'semantic': semantic})
        policies.append({'selector': {'piece': STEM, 'meshIndex': mesh['index'], 'slot': slot['slot'],
            'shader': slot['shader'], 'parameters': [{'name': k, 'value': v} for k, v in slot['properties'].items()]},
            'surface': 'opaque', 'normalConvention': 'directx', 'textures': mappings})
        manifest.append({'index': mesh['index'], 'mesh': mesh['name'], 'hidden': mesh['name'] not in VISIBLE,
            'shader': slot['shader'], 'signature': slot['signature'],
            'material': f'{STEM}_M{mesh["index"]:03}_S{slot["slot"]:02}_{slot["signature"][:12]}',
            'textures': {m['semantic']: 'Assets/Art/Textures/Models/SeparatistShips/' + STEM + '/'
                + Path(textures[m['source'].casefold()]['path']).name for m in mappings}})
spec = {'output': str(OUTPUT), 'textures': textures, 'recipe': {'pieces': [{'id': STEM}], 'materials': policies,
    'exceptions': []}}
hashes = {'alo': {'path': audit['file'], 'sha256': audit['sha256']},
    'textures': [{'path': t['source'], 'sha256': t['sha256']} for t in textures.values()]}
(OUTPUT / 'Spec.json').write_text(json.dumps(spec, indent=2))
(OUTPUT / 'SourceAudit.json').write_text(json.dumps(audit, indent=2))
(OUTPUT / 'UnityMaterials.json').write_text(json.dumps(manifest, indent=2))
(EVIDENCE / 'SourceAudit.json').write_text(json.dumps(audit, indent=2))
(EVIDENCE / 'SourceHashes.json').write_text(json.dumps(hashes, indent=2))
print(json.dumps({'sourceHash': audit['sha256'], 'bones': len(audit['bones']), 'meshes': len(audit['meshes']),
    'textures': {k: v['size'] for k, v in textures.items()}}))
