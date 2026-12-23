"""Extract the FoC Skipray Blastboat from the MEG archives, audit it and stage lossless texture conversions.

Run: uv run --with pillow python -B Tools/Blender/SkiprayBlastboat/Prepare.py <extraction directory>
Archives stay read-only; staged output goes to Temp/SquadronImport/SkiprayBlastboat/Output and Evidence.
"""
import json
import sys
from pathlib import Path
from PIL import Image

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / 'Tools/AloImport'))
from source_audit import audit_alo, meg_index, read_meg_member, sha256

DATA = Path('D:/SteamLibrary/steamapps/common/Star Wars Empire at War/corruption/Data')
STEM = 'SkiprayBlastboat'
SOURCE = Path(sys.argv[1])
OUTPUT = ROOT / 'Temp/SquadronImport' / STEM / 'Output'
EVIDENCE = Path(__file__).resolve().parent / 'Evidence'
TEXTURE_DIRECTORY = f'Assets/Art/Textures/Models/UnderworldShips/{STEM}/'
# Default.fx is used only by the four authored-hidden muzzle flash cards.
HELPERS = {'MeshShadowVolume.fx', 'MeshCollision.fx', 'Default.fx'}
# EaW LOD numbers rise with detail: LOD1 (1,576 triangles) is the full model, LOD0 (1,400) its reduced copy.
UNUSED_LODS = {'UV_Skipray_LOD0'}
MEMBERS = {'models': ['data/art/models/uv_skipray.alo'],
    'textures': ['data/art/textures/uv_skipray.dds', 'data/art/textures/uv_skipray_b.dds']}

for directory in (SOURCE, OUTPUT / 'Textures', EVIDENCE):
    directory.mkdir(parents=True, exist_ok=True)
hashes = {}
for archive, members in MEMBERS.items():
    index = meg_index(DATA / f'{archive}.meg')
    for member in members:
        data, provenance = read_meg_member(index, member)
        (SOURCE / Path(member).name).write_bytes(data)
        hashes[Path(member).name] = provenance

audit = audit_alo(SOURCE / 'uv_skipray.alo', STEM)
policies, textures, manifest = [], {}, []
for mesh in audit['meshes']:
    for slot in mesh['materials']:
        helper = slot['shader'] in HELPERS
        mappings = []
        for name, semantic in [('BaseTexture', 'albedo'), ('NormalTexture', 'normal')]:
            if helper or name not in slot['properties']:
                continue
            source_name = slot['properties'][name]
            source = SOURCE / (Path(source_name).stem.lower() + '.dds')
            target = OUTPUT / 'Textures' / f'{STEM}_{"Normal" if semantic == "normal" else "Albedo"}.png'
            image = Image.open(source).convert('RGBA')
            image.save(target)
            textures[source_name.casefold()] = {'path': str(target), 'size': image.size,
                'source': str(source), 'sha256': sha256(source)}
            mappings.append({'source': source_name, 'semantic': semantic})
        policies.append({'selector': {'piece': STEM, 'meshIndex': mesh['index'], 'slot': slot['slot'],
            'shader': slot['shader'], 'parameters': [{'name': k, 'value': v} for k, v in slot['properties'].items()]},
            'surface': 'opaque', 'normalConvention': 'directx', 'textures': mappings})
        manifest.append({'index': mesh['index'], 'mesh': mesh['name'],
            'hidden': helper or mesh['hidden'] or mesh['name'] in UNUSED_LODS,
            'shader': slot['shader'], 'signature': slot['signature'],
            'material': f'{STEM}_M{mesh["index"]:03}_S{slot["slot"]:02}_{slot["signature"][:12]}',
            'textures': {m['semantic']: TEXTURE_DIRECTORY + Path(textures[m['source'].casefold()]['path']).name for m in mappings}})
helper_meshes = [mesh['index'] for mesh in audit['meshes'] if all(slot['shader'] in HELPERS for slot in mesh['materials'])]
spec = {'output': str(OUTPUT), 'textures': textures, 'recipe': {'pieces': [{'id': STEM}], 'materials': policies,
    'exceptions': [{'ruleId': 'helper-normal-representability', 'sourceIds': [f'{STEM}:mesh:{i}' for i in helper_meshes]}]}}
(OUTPUT / 'Spec.json').write_text(json.dumps(spec, indent=2))
(OUTPUT / 'SourceAudit.json').write_text(json.dumps(audit, indent=2))
(OUTPUT / 'UnityMaterials.json').write_text(json.dumps(manifest, indent=2))
(EVIDENCE / 'SourceAudit.json').write_text(json.dumps(audit, indent=2))
(EVIDENCE / 'SourceHashes.json').write_text(json.dumps(hashes, indent=2))

# MeshBumpColorize: albedo alpha is the authored faction-color mask (15.4% coverage).
albedo = Image.open(OUTPUT / 'Textures' / f'{STEM}_Albedo.png')
alpha = albedo.getchannel('A')
coverage = sum(alpha.histogram()[128:]) / (alpha.width * alpha.height)
alpha.convert('RGB').save(OUTPUT / 'Textures' / f'{STEM}_TeamMask.png')
albedo.convert('RGB').save(OUTPUT / 'Textures' / f'{STEM}_Albedo.png')
print(json.dumps({'bones': len(audit['bones']), 'meshes': len(audit['meshes']), 'textures': len(textures), 'teamMaskCoverage': coverage}))
