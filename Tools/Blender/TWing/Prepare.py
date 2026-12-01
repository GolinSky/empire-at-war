"""Stage the exact Remake 4.0 T-Wing source and lossless texture conversions.

Source: 1 visible hull (`chassis`, MeshBumpColorize), hidden `Collision` (MeshCollision)
and hidden `Shield` (MeshShield) helpers; 10 bones incl. identity Root, 3 muzzles, 3 `pe_twing` engines.
"""
import json
import sys
from pathlib import Path
from PIL import Image

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / 'Tools/AloImport'))
from source_audit import audit_alo, resolve_source, sha256

SOURCE = Path('D:/SteamLibrary/steamapps/workshop/content/32470/1770851727/Data/Art')
OUTPUT = ROOT / 'Temp/SquadronImport/TWing/Output'
EVIDENCE = ROOT / 'Tools/Blender/TWing/Evidence'
STEM = 'TWing'
HELPERS = {'MeshShadowVolume.fx', 'MeshCollision.fx', 'MeshShield.fx'}
OUTPUT.mkdir(parents=True, exist_ok=True)
(OUTPUT / 'Textures').mkdir(exist_ok=True)
EVIDENCE.mkdir(parents=True, exist_ok=True)
audit = audit_alo(SOURCE / 'Models/Rebel_T_Wing.ALO', STEM)
policies, textures, manifest = [], {}, []
for mesh in audit['meshes']:
    for slot in mesh['materials']:
        helper = slot['shader'] in HELPERS
        mappings = []
        for name, semantic in [('BaseTexture', 'albedo'), ('NormalTexture', 'normal')]:
            if name not in slot['properties']:
                continue
            source_name = slot['properties'][name]
            source = resolve_source(SOURCE, 'Textures/' + source_name)
            target = OUTPUT / 'Textures' / (STEM + '_' + Path(source_name).stem + '.png')
            with Image.open(source) as image:
                rgba = image.convert('RGBA')
                rgba.save(target)
            with Image.open(target) as converted:
                assert converted.convert('RGBA').tobytes() == rgba.tobytes()
            textures[source_name.casefold()] = {'path': str(target), 'size': rgba.size,
                'source': str(source), 'sha256': sha256(source)}
            mappings.append({'source': source_name, 'semantic': semantic})
        policies.append({'selector': {'piece': STEM, 'meshIndex': mesh['index'], 'slot': slot['slot'],
            'shader': slot['shader'], 'parameters': [{'name': k, 'value': v} for k, v in slot['properties'].items()]},
            'surface': 'opaque', 'normalConvention': 'directx', 'textures': mappings})
        manifest.append({'index': mesh['index'], 'mesh': mesh['name'], 'hidden': helper or mesh['hidden'],
            'shader': slot['shader'], 'signature': slot['signature'],
            'material': f'{STEM}_M{mesh["index"]:03}_S{slot["slot"]:02}_{slot["signature"][:12]}',
            'textures': {m['semantic']: 'Assets/Art/Textures/Models/RebellionShips/' + STEM + '/' + Path(textures[m['source'].casefold()]['path']).name for m in mappings}})
spec = {'output': str(OUTPUT), 'textures': textures, 'recipe': {'pieces': [{'id': STEM}], 'materials': policies, 'exceptions': []}}
(OUTPUT / 'Spec.json').write_text(json.dumps(spec, indent=2))
(OUTPUT / 'SourceAudit.json').write_text(json.dumps(audit, indent=2))
(OUTPUT / 'UnityMaterials.json').write_text(json.dumps(manifest, indent=2))
(EVIDENCE / 'SourceAudit.json').write_text(json.dumps(audit, indent=2))
# Albedo alpha is 0 everywhere: no authored team mask. Team colour uses Ship Lit HSV livery on the
# red paint (hue 0, ~4.3% of texels with saturation > 0.35), same as E-Wing.
with Image.open(OUTPUT / 'Textures' / (STEM + '_Rebel_Twing.png')) as albedo:
    data = albedo.getchannel('A').tobytes()
hashes = {'alo': audit['sha256'], **{Path(t['source']).name: t['sha256'] for t in textures.values()}}
(EVIDENCE / 'SourceHashes.json').write_text(json.dumps(hashes, indent=2))
print(json.dumps({'hashes': hashes, 'bones': len(audit['bones']), 'meshes': len(audit['meshes']),
    'alphaExtrema': [min(data), max(data)], 'teamMaskCoverage': sum(v >= 128 for v in data) / len(data),
    'alphaBelow128': sum(v < 128 for v in data) / len(data)}))
