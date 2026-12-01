"""Stage the exact FotR Coyote bomber source and lossless texture conversions.

Run: uv run --with pillow python Tools/Blender/CoyoteBomber/Prepare.py
Meshes: Collision (hidden helper), Coyote_LOD2 (2,526 tris, most detailed), Coyote_LOD1 (1,262),
Coyote_LOD0 (574), Coyote_Lights (additive). Gameplay shows LOD2 + Lights; LOD1/LOD0/Collision
stay in the FBX for source fidelity and are excluded from game prefabs.
"""
import json
import sys
from pathlib import Path
from PIL import Image

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / 'Tools/AloImport'))
from source_audit import audit_alo, resolve_source, sha256

SOURCE = Path('D:/SteamLibrary/steamapps/workshop/content/32470/1976399102/Data/Art')
OUTPUT = ROOT / 'Temp/SquadronImport/CoyoteBomber/Output'
EVIDENCE = ROOT / 'Tools/Blender/CoyoteBomber/Evidence'
STEM = 'CoyoteBomber'
GAMEPLAY_MESHES = {'Coyote_LOD2', 'Coyote_Lights'}
OUTPUT.mkdir(parents=True, exist_ok=True)
(OUTPUT / 'Textures').mkdir(exist_ok=True)
EVIDENCE.mkdir(parents=True, exist_ok=True)
audit = audit_alo(SOURCE / 'Models/CIS_CoyoteBomber.alo', STEM)
policies, textures, manifest = [], {}, []
for mesh in audit['meshes']:
    for slot in mesh['materials']:
        additive = slot['shader'] == 'MeshAdditive.fx'
        mappings = []
        for name, semantic in [('BaseTexture', 'albedo'), ('NormalTexture', 'normal')]:
            if name not in slot['properties']:
                continue
            source_name = slot['properties'][name]
            source = resolve_source(SOURCE, 'Textures/' + source_name)
            target = OUTPUT / 'Textures' / (STEM + '_' + Path(source_name).stem + '.png')
            if source_name.casefold() not in textures:
                image = Image.open(source).convert('RGBA')
                image.save(target)
                textures[source_name.casefold()] = {'path': str(target), 'size': image.size,
                    'source': str(source), 'sha256': sha256(source)}
            mappings.append({'source': source_name, 'semantic': semantic})
        policies.append({'selector': {'piece': STEM, 'meshIndex': mesh['index'], 'slot': slot['slot'],
            'shader': slot['shader'], 'parameters': [{'name': k, 'value': v} for k, v in slot['properties'].items()]},
            'surface': 'additive' if additive else 'opaque', 'normalConvention': 'directx', 'textures': mappings})
        manifest.append({'index': mesh['index'], 'mesh': mesh['name'],
            'hidden': mesh['hidden'] or mesh['name'] not in GAMEPLAY_MESHES,
            'shader': slot['shader'], 'signature': slot['signature'],
            'textures': {m['semantic']: 'Assets/Art/Textures/Models/SeparatistShips/' + STEM + '/'
                + Path(textures[m['source'].casefold()]['path']).name for m in mappings}})
spec = {'output': str(OUTPUT), 'textures': textures, 'recipe': {'pieces': [{'id': STEM, 'transportRigName': 'CoyoteBomberRig'}],
    'materials': policies, 'exceptions': []}}
(OUTPUT / 'Spec.json').write_text(json.dumps(spec, indent=2))
(OUTPUT / 'SourceAudit.json').write_text(json.dumps(audit, indent=2))
(OUTPUT / 'UnityMaterials.json').write_text(json.dumps(manifest, indent=2))
(EVIDENCE / 'SourceAudit.json').write_text(json.dumps(audit, indent=2))
hashes = {'CIS_CoyoteBomber.alo': audit['sha256'], **{k: v['sha256'] for k, v in textures.items()}}
(EVIDENCE / 'SourceHashes.json').write_text(json.dumps(hashes, indent=2))
albedo = Image.open(OUTPUT / 'Textures' / (STEM + '_CIS_CoyoteBomber.png'))
alpha = albedo.getchannel('A')
coverage = sum(1 for value in alpha.tobytes() if value >= 128) / (alpha.width * alpha.height)
print(json.dumps({'sourceHash': audit['sha256'], 'bones': len(audit['bones']), 'meshes': len(audit['meshes']),
    'textures': {k: v['size'] for k, v in textures.items()}, 'albedoAlphaCoverage': coverage}))
# Authored alpha stripes (≈1.2% coverage) are the CIS team markings; Ship Lit reads _TeamMaskMap.R.
alpha.convert('RGB').save(OUTPUT / 'Textures' / (STEM + '_Hull_TeamMask.png'))
