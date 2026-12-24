"""Copy and audit the Awakening of the Rebellion capitals in Specs.json: hull, turret attachments, textures.

Run from the repository root:
  uv run --no-project --with pillow python Tools/Blender/AotrCapitals/Prepare.py --work <folder> [--ship <Name>]
Writes <work>/<Name>/src (source copies), Textures/*.png and Audit.json. The mod folder is read only.
"""
import argparse
import ast
import hashlib
import json
import shutil
from pathlib import Path

from PIL import Image

# Steam Workshop item 1397421866 (Awakening of the Rebellion 2.11).
MOD = Path('D:/SteamLibrary/steamapps/workshop/content/32470/1397421866/Data/ART')
MAX_LIGHT_SIZE = 1024


def load_functions(path):
    tree = ast.parse(Path(path).read_text(encoding='utf-8-sig'))
    body = [node for node in tree.body if isinstance(node, (ast.Import, ast.ImportFrom, ast.FunctionDef))]
    scope = {}
    exec(compile(ast.Module(body=body, type_ignores=[]), path, 'exec'), scope)
    return scope


def find(folder, name):
    matches = [p for p in (MOD / folder).iterdir() if p.name.lower() == name.lower()]
    if len(matches) != 1:
        raise FileNotFoundError(f'{folder}/{name}: {len(matches)} matches')
    return matches[0]


def prepare(ship, spec, work, skeleton, materials):
    (work / 'src').mkdir(parents=True, exist_ok=True)
    (work / 'Textures').mkdir(exist_ok=True)
    pieces, evidence = {}, []

    def copy(folder, name):
        source = find(folder, name)
        path = work / 'src' / source.name
        shutil.copyfile(source, path)
        evidence.append(dict(member=f'ART/{folder}/{source.name}', sha256=hashlib.sha256(path.read_bytes()).hexdigest()))
        return path

    for name, (model, bone) in {'Hull': (spec['model'], None), **spec['attachments']}.items():
        path = copy('MODELS', model)
        audit = skeleton(path)
        pieces[name] = dict(file=path.as_posix(), attach=bone, bones=audit['bones'], meshes=materials(path)['meshes'])

    def save(source, target, size=None):
        image = Image.open(copy('TEXTURES', source + '.dds')).convert('RGBA')
        if size and max(image.size) > size:
            image = image.resize((size, size), Image.LANCZOS)
        # Ship Lit and the light overlay read RGB only; data in alpha goes into its own map.
        image.convert('RGB').save(work / 'Textures' / f'{ship}_{target}.png')
        return image

    for part, (albedo, normal) in spec['parts'].items():
        image = save(albedo, part + '_Albedo')
        save(normal, part + '_Normal')
        if spec.get('teamMask') == albedo:
            image.getchannel('A').save(work / 'Textures' / f'{ship}_{part}_TeamMask.png')
    for part, (texture, _) in spec['lights'].items():
        save(texture, part, MAX_LIGHT_SIZE)
    if 'texture' in spec['glow']:
        save(spec['glow']['texture'], 'EngineGlow')
    (work / 'Audit.json').write_text(json.dumps(dict(spec=spec, pieces=pieces, evidence=evidence), indent=1), encoding='utf-8')
    print(ship, len(pieces), 'models', len(evidence), 'files')


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--work', required=True, type=Path)
    parser.add_argument('--ship')
    arguments = parser.parse_args()
    skeleton = load_functions('Tools/Blender/prepare_isd_i.py')['Audit']
    materials = load_functions('Tools/Blender/MC80Independence/AuditMaterials.py')['Audit']
    specs = json.loads(Path(__file__).with_name('Specs.json').read_text(encoding='utf-8'))
    for ship, spec in specs.items():
        if arguments.ship in (None, ship):
            prepare(ship, spec, arguments.work.resolve() / ship, skeleton, materials)


if __name__ == '__main__':
    main()
