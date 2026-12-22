"""Extract and audit the vanilla IPV-1 hull and its textures.

Run from the repository root: uv run --with pillow python Tools/Blender/IPV1/Prepare.py Temp/BlenderConversion/IPV1
Reads the Forces of Corruption and base game MEG archives (read-only). Writes <work>/Source/*, Audit.json, Geometry.json
and the lossless IPV1_Hull_Albedo.png.
"""
import ast
import hashlib
import json
import sys
from pathlib import Path
from PIL import Image

sys.path.insert(0, 'Tools/AloImport')
import source_audit

GAME = Path('D:/SteamLibrary/steamapps/common/Star Wars Empire at War')
ROOTS = [GAME / 'corruption/Data', GAME / 'GameData/Data']
MODEL = 'nv_ipv1.alo'


def LoadAudit(path):
    tree = ast.parse(Path(path).read_text(encoding='utf-8-sig'))
    body = [n for n in tree.body if isinstance(n, (ast.Import, ast.ImportFrom, ast.FunctionDef))]
    scope = {}
    exec(compile(ast.Module(body=body, type_ignores=[]), path, 'exec'), scope)
    return scope['Audit']


def Main():
    work = Path(sys.argv[1])
    source = work / 'Source'
    source.mkdir(parents=True, exist_ok=True)
    # Patches override the archives they patch; the expansion overrides the base game.
    archives = [path for root in ROOTS for path in sorted(root.glob('[Pp]atch*.meg'), reverse=True) +
                [root / 'models.meg', root / 'textures.meg'] if path.exists()]
    indexes = [source_audit.meg_index(path) for path in archives]

    def Extract(names):
        for index in indexes:
            for name in names:
                if name in index['members']:
                    data, _ = source_audit.read_meg_member(index, name)
                    path = source / Path(name).name
                    path.write_bytes(data)
                    return path, dict(archive=index['path'], member=name, sha256=hashlib.sha256(data).hexdigest())
        raise FileNotFoundError(names)

    bones, materials = LoadAudit('Tools/Blender/prepare_isd_i.py'), LoadAudit('Tools/Blender/MC80Independence/AuditMaterials.py')
    path, origin = Extract(['data/art/models/' + MODEL])
    audit = dict(model=dict(origin, file=str(path.resolve()), bones=bones(path)['bones'], **{
        key: value for key, value in materials(path).items() if key in ('meshes', 'connections', 'proxies')}), textures={})
    # The importer drops the authored vertex normals (hard panel edges), so the converter restores them from here.
    hull = source_audit.audit_alo(path, 'IPV1', include_geometry=True)['meshes'][0]
    assert hull['name'] == 'IPV1'
    (work / 'Geometry.json').write_text(json.dumps({key: hull['materials'][0][key] for key in ('positions', 'normals', 'uvs', 'triangles')}))
    names = sorted({slot['properties'][key].lower() for mesh in audit['model']['meshes'] for slot in mesh['materials']
                    for key in ('BaseTexture', 'NormalTexture') if key in slot['properties']})
    for name in names:
        stem = Path(name).stem
        try:
            path, origin = Extract([f'data/art/textures/{stem}.dds', f'data/art/textures/{stem}.tga'])
        except FileNotFoundError:
            audit['textures'][stem] = None
            continue
        image = Image.open(path).convert('RGBA')
        audit['textures'][stem] = dict(origin, size=image.size, file=str(path.resolve()),
                                       alphaExtrema=image.getchannel('A').getextrema())
        # Source alpha is the gloss map (MeshGloss.fx), a darker copy of the albedo: no team mask, no light mask.
        image.convert('RGB').save(work / 'IPV1_Hull_Albedo.png')
    (work / 'Audit.json').write_text(json.dumps(audit, indent=1), encoding='utf-8')
    for mesh in audit['model']['meshes']:
        print(mesh['name'], {k: v for k, v in mesh.items() if k not in ('name', 'materials')},
              [(m['shader'], m['triangleCount'], m['properties']) for m in mesh['materials']])
    for index, bone in enumerate(audit['model']['bones']):
        m = bone['matrix']
        print(index, bone['name'], bone['parent_index'], [round(m[i], 2) for i in (3, 7, 11)])
    print(audit['model']['connections'], audit['model'].get('proxies'))
    print(json.dumps(audit['textures'], indent=1))


if __name__ == '__main__':
    Main()
