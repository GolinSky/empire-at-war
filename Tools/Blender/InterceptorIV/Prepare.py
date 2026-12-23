"""Extract and audit the vanilla Interceptor IV hull, its three weapon parts and their textures.

Run from the repository root: python Tools/Blender/InterceptorIV/Prepare.py <work folder>
Reads the Forces of Corruption and base game MEG archives (read-only). Writes <work>/Source/*, <work>/Textures/*.png
and <work>/Audit.json.
"""
import ast
import hashlib
import json
import sys
from pathlib import Path
from PIL import Image, ImageChops

sys.path.insert(0, 'Tools/AloImport')
import source_audit

GAME = Path('D:/SteamLibrary/steamapps/common/Star Wars Empire at War')
ARCHIVES = [GAME / 'corruption/Data/models.meg', GAME / 'corruption/Data/textures.meg', GAME / 'GameData/Data/textures.meg']
MODELS = {'Hull': 'uv_interceptoriv.alo', 'Front': 'uv_interceptoriv_hp00_f.alo',
          'Left': 'uv_interceptoriv_hp00_b-l.alo', 'Right': 'uv_interceptoriv_hp00_b-r.alo'}
# Source texture -> project texture stem.
TEXTURES = {'uv_interceptoriv': 'InterceptorIV_Hull', 'nv_pirate_frigate_bump': 'InterceptorIV_Hull_Normal',
            'nv_girders00': 'InterceptorIV_Girders', 'nv_sandcrawler_glow': 'InterceptorIV_Window'}


def LoadAudit(path):
    tree = ast.parse(Path(path).read_text(encoding='utf-8-sig'))
    body = [n for n in tree.body if isinstance(n, (ast.Import, ast.ImportFrom, ast.FunctionDef))]
    scope = {}
    exec(compile(ast.Module(body=body, type_ignores=[]), path, 'exec'), scope)
    return scope['Audit']


def Main():
    work = Path(sys.argv[1])
    source, textures = work / 'Source', work / 'Textures'
    source.mkdir(parents=True, exist_ok=True)
    textures.mkdir(parents=True, exist_ok=True)
    indexes = [source_audit.meg_index(path) for path in ARCHIVES]

    def Extract(member):
        index = next(i for i in indexes if member in i['members'])
        data, _ = source_audit.read_meg_member(index, member)
        path = source / Path(member).name
        path.write_bytes(data)
        return path, dict(archive=index['path'], member=member, sha256=hashlib.sha256(data).hexdigest())

    bones, materials = LoadAudit('Tools/Blender/prepare_isd_i.py'), LoadAudit('Tools/Blender/MC80Independence/AuditMaterials.py')
    audit = dict(models={}, textures={})
    for part, name in MODELS.items():
        path, origin = Extract('data/art/models/' + name)
        audit['models'][part] = dict(origin, file=str(path.resolve()), bones=bones(path)['bones'], **{
            key: value for key, value in materials(path).items() if key in ('meshes', 'connections', 'proxies')})
    for name, stem in TEXTURES.items():
        path, origin = Extract(f'data/art/textures/{name}.dds')
        image = Image.open(path).convert('RGBA')
        audit['textures'][stem] = dict(origin, size=image.size)
        if stem == 'InterceptorIV_Hull':
            # Source alpha marks the painted stripes that take the owner's color.
            mask = image.getchannel('A')
            mask.save(textures / 'InterceptorIV_Hull_TeamMask.png')
            audit['teamMaskCoverage'] = sum(mask.histogram()[128:]) / (mask.width * mask.height)
        elif stem == 'InterceptorIV_Window':
            red, green, blue, _ = image.split()
            image.putalpha(ImageChops.lighter(ImageChops.lighter(red, green), blue))
        if stem in ('InterceptorIV_Hull', 'InterceptorIV_Hull_Normal'):
            image = image.convert('RGB')
        image.save(textures / (stem + '.png'))
    (work / 'Audit.json').write_text(json.dumps(audit, indent=1), encoding='utf-8')
    print({part: len(model['meshes']) for part, model in audit['models'].items()}, 'team mask', audit['teamMaskCoverage'])


if __name__ == '__main__':
    Main()
