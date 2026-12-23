"""Stage both hero fighter sources and lossless texture conversions. Run Extract.py first."""
import json
import sys
from pathlib import Path
from PIL import Image

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / 'Tools/AloImport'))
from source_audit import audit_alo, resolve_source, sha256

HEROES = {'BosskHoundsTooth': 'uv_houndstooth.alo', 'IG88IG2000': 'uv_ig2000.alo'}
HELPERS = {'MeshShadowVolume.fx', 'MeshCollision.fx', 'alDefault.fx'}

for stem, alo in HEROES.items():
    source_root = ROOT / 'Temp/SquadronImport' / stem / 'Source'
    output = ROOT / 'Temp/SquadronImport' / stem / 'Output'
    (output / 'Textures').mkdir(parents=True, exist_ok=True)
    audit = audit_alo(source_root / 'Models' / alo, stem)
    policies, textures, manifest = [], {}, []
    for mesh in audit['meshes']:
        for slot in mesh['materials']:
            # The low-detail hull copy (LOD1) and the muzzle flash planes are not shown: one hull, project weapon effects.
            hidden = slot['shader'] in HELPERS or mesh['hidden'] or mesh['name'].endswith('_LOD1')
            additive = slot['shader'] == 'MeshAdditive.fx'
            mappings = []
            for name, semantic in [('BaseTexture', 'albedo'), ('NormalTexture', 'normal')]:
                if name not in slot['properties']:
                    continue
                source_name = slot['properties'][name]
                # The model names .tga; the archives ship the compressed .dds.
                source = resolve_source(source_root, 'Textures/' + Path(source_name).stem + '.dds')
                target = output / 'Textures' / (stem + '_' + Path(source_name).stem + '.png')
                image = Image.open(source).convert('RGBA')
                image.save(target)
                textures[source_name.casefold()] = {'path': str(target), 'size': image.size,
                    'source': str(source), 'sha256': sha256(source)}
                mappings.append({'source': source_name, 'semantic': semantic})
            policies.append({'selector': {'piece': stem, 'meshIndex': mesh['index'], 'slot': slot['slot'],
                'shader': slot['shader'], 'parameters': [{'name': k, 'value': v} for k, v in slot['properties'].items()]},
                'surface': 'additive' if additive else 'opaque', 'normalConvention': 'directx', 'textures': mappings})
            manifest.append({'index': mesh['index'], 'mesh': mesh['name'], 'hidden': hidden,
                'shader': slot['shader'], 'signature': slot['signature'],
                'material': f'{stem}_M{mesh["index"]:03}_S{slot["slot"]:02}_{slot["signature"][:12]}',
                'textures': {m['semantic']: 'Assets/Art/Textures/Models/UnderworldShips/' + stem + '/' +
                    Path(textures[m['source'].casefold()]['path']).name for m in mappings}})
    spec = {'output': str(output), 'textures': textures, 'recipe': {'pieces': [{'id': stem}], 'materials': policies,
        'exceptions': []}}
    (output / 'Spec.json').write_text(json.dumps(spec, indent=2))
    (output / 'SourceAudit.json').write_text(json.dumps(audit, indent=2))
    (output / 'UnityMaterials.json').write_text(json.dumps(manifest, indent=2))
    (ROOT / 'Tools/Blender/UnderworldHeroFighters/Evidence' / (stem + 'SourceAudit.json')).write_text(json.dumps(audit, indent=2))
    print(json.dumps({'stem': stem, 'sourceHash': audit['sha256'], 'bones': len(audit['bones']), 'meshes': len(audit['meshes']),
        'textures': {k: v['size'] for k, v in textures.items()}, 'shown': [row['mesh'] for row in manifest if not row['hidden']]}))
