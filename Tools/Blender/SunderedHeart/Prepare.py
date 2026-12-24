"""Extract and audit the vanilla Sundered Heart (Captain Antilles' corvette).

Run from the repository root: uv run --no-project --with pillow --with numpy python Tools/Blender/SunderedHeart/Prepare.py <work folder>
Reads the base game MEG archive (read-only). Writes <work>/Source/*.ALO and <work>/Geometry.json.
"""
import ast
import hashlib
import json
import sys
from pathlib import Path

sys.path.insert(0, 'Tools/AloImport')
import source_audit

MODELS = Path('D:/SteamLibrary/steamapps/common/Star Wars Empire at War/GameData/Data/models.meg')
MEMBERS = {'hero': 'data/art/models/rv_antilliesvette.alo', 'corvette': 'data/art/models/rv_corvette.alo'}
# The hero hull is two opaque meshes: the corvette body and the four engine pods.
HULL = ('Corvette', 'Box03')


def load_audit(path):
    tree = ast.parse(Path(path).read_text(encoding='utf-8-sig'))
    body = [n for n in tree.body if isinstance(n, (ast.Import, ast.ImportFrom, ast.FunctionDef))]
    scope = {}
    exec(compile(ast.Module(body=body, type_ignores=[]), path, 'exec'), scope)
    return scope['Audit']


def main():
    work = Path(sys.argv[1])
    (work / 'Source').mkdir(parents=True, exist_ok=True)
    skeleton, materials = load_audit('Tools/Blender/prepare_isd_i.py'), load_audit('Tools/Blender/MC80Independence/AuditMaterials.py')
    index = source_audit.meg_index(MODELS)
    result = {}
    for key, member in MEMBERS.items():
        data, _ = source_audit.read_meg_member(index, member)
        path = work / 'Source' / Path(member).name
        path.write_bytes(data)
        audit = materials(path)
        geometry = source_audit.audit_alo(path, key, include_geometry=True)['meshes']
        meshes = []
        for number, (record, source) in enumerate(zip(audit['meshes'], geometry)):
            if record['name'] not in HULL:
                continue
            slot, = record['materials']
            assert slot['shader'] == 'MeshBumpColorize.fx' and slot['properties']['BaseTexture'].lower() == 'rv_corvette.tga', record['name']
            meshes.append(dict(name=record['name'], bone=next(c['bone'] for c in audit['connections'] if c['mesh'] == number),
                               **{k: source['materials'][0][k] for k in ('positions', 'normals', 'uvs', 'triangles')}))
        result[key] = dict(member=member, sha256=hashlib.sha256(data).hexdigest(), file=str(path.resolve()), bones=skeleton(path)['bones'], meshes=meshes)
        print(key, result[key]['sha256'], [(m['name'], len(m['triangles']) // 3) for m in meshes])
    (work / 'Geometry.json').write_text(json.dumps(result), encoding='utf-8')


if __name__ == '__main__':
    main()
