"""Stage the Remake 4.0 B-Wing source audit and lossless texture conversions.

Run: uv run --with pillow python Tools/Blender/BWing/Prepare.py
Sources stay read-only; outputs go to Temp/SquadronImport/BWing/Output and Evidence.
"""
import json
import sys
from pathlib import Path
from PIL import Image

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / 'Tools/AloImport'))
from source_audit import audit_alo, resolve_source, sha256

SOURCE = Path('D:/SteamLibrary/steamapps/workshop/content/32470/1770851727/Data/Art')
ALO = SOURCE / 'Models/Rebel_B_Wing.ALO'
OUTPUT = ROOT / 'Temp/SquadronImport/BWing/Output'
EVIDENCE = ROOT / 'Tools/Blender/BWing/Evidence'
TEXTURE_DIRECTORY = 'Assets/Art/Textures/Models/RebellionShips/BWing/'
STEM = 'BWing'
# MeshShield is the EaW shield bubble (textures 'None.dds'); treated as a hidden helper with no textures.
HELPERS = {'MeshShadowVolume.fx', 'MeshCollision.fx', 'MeshShield.fx'}

OUTPUT.mkdir(parents=True, exist_ok=True)
(OUTPUT / 'Textures').mkdir(exist_ok=True)
EVIDENCE.mkdir(parents=True, exist_ok=True)
audit = audit_alo(ALO, STEM)
policies, textures, manifest = [], {}, []
for mesh in audit['meshes']:
    for slot in mesh['materials']:
        helper = slot['shader'] in HELPERS
        additive = slot['shader'] == 'MeshAdditive.fx'
        mappings = []
        for name, semantic in [('BaseTexture', 'albedo'), ('NormalTexture', 'normal')]:
            if helper or name not in slot['properties']:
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
            'surface': 'additive' if additive else 'opaque', 'normalConvention': 'directx', 'textures': mappings})
        manifest.append({'index': mesh['index'], 'mesh': mesh['name'], 'hidden': helper or mesh['hidden'],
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
(EVIDENCE / 'SourceHashes.json').write_text(json.dumps({'alo': {'path': str(ALO), 'sha256': audit['sha256'], 'bytes': ALO.stat().st_size},
    'textures': {k: {'source': v['source'], 'sha256': v['sha256'], 'size': v['size']} for k, v in textures.items()}}, indent=2))
print(json.dumps({'sourceHash': audit['sha256'], 'bones': len(audit['bones']), 'meshes': len(audit['meshes']), 'textures': len(textures)}))

# MeshBumpColorize: albedo alpha marks the faction-colour areas. Export it as the team mask (R) when present.
albedo = Image.open(OUTPUT / 'Textures' / (STEM + '_Rv_B_Wing.png'))
alpha = albedo.getchannel('A')
coverage = sum(1 for value in alpha.tobytes() if value >= 128) / (alpha.width * alpha.height)
alpha.convert('RGB').save(OUTPUT / 'Textures' / (STEM + '_Hull_TeamMask.png'))
print(json.dumps({'teamMaskCoverage': coverage, 'alphaRange': alpha.getextrema()}))
