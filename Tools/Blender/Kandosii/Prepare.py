"""Copy and audit the Awakening of the Rebellion Kandosii-type dreadnaught: hull, turret attachments, textures.

Run from the repository root:
  uv run --no-project --with pillow python Tools/Blender/Kandosii/Prepare.py --work <folder>
Writes <work>/src (source copies), <work>/Textures/*.png and <work>/Audit.json. The mod folder is read only.
"""
import argparse
import ast
import hashlib
import json
import shutil
import sys
from pathlib import Path

from PIL import Image

# Steam Workshop item 1397421866 (Awakening of the Rebellion 2.11).
MOD = Path('D:/SteamLibrary/steamapps/workshop/content/32470/1397421866/Data/ART')
HULL = 'Hull'
# HardPoints_Mandalorian.xml: Attachment_Bone -> Model_To_Attach. QT_04/QT_05 attach the shared T_Lictor turret there;
# the Kandosii's own quad turret (Turret_06/07, the same model as 05) takes its place so the ship keeps one look.
ATTACHMENTS = {
    'Turret_01': 'BT_01', 'Turret_02': 'BT_02',
    'Turret_03': 'QT_01', 'Turret_04': 'QT_02', 'Turret_05': 'QT_03', 'Turret_06': 'QT_04', 'Turret_07': 'QT_05',
}
# Source texture -> staged name. Albedo alpha is 0 everywhere on all three hull maps: there is no team paint mask.
TEXTURES = {
    'consortium_kandosii_one.dds': 'Kandosii_Fore_Albedo', 'consortium_kandosii_one_b.dds': 'Kandosii_Fore_Normal',
    'consortium_kandosii_two.dds': 'Kandosii_Aft_Albedo', 'consortium_kandosii_two_b.dds': 'Kandosii_Aft_Normal',
    'consortium_kandosii_bismarck.dds': 'Kandosii_Turret_Albedo', 'consortium_kandosii_bismarck_b.dds': 'Kandosii_Turret_Normal',
    'hanger.dds': 'Kandosii_Hangar_Albedo', 'hanger_b.dds': 'Kandosii_Hangar_Normal',
    'kandosii_lightmesh.dds': 'Kandosii_Lights', 'lights_grid_orange_desaturated_dense.dds': 'Kandosii_WindowLights',
}
# The window grid is 2048 x 2048 for two thin light strips; 1024 keeps its dots.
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


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--work', required=True, type=Path)
    work = parser.parse_args().work.resolve()
    (work / 'src').mkdir(parents=True, exist_ok=True)
    (work / 'Textures').mkdir(exist_ok=True)
    skeleton = load_functions('Tools/Blender/prepare_isd_i.py')['Audit']
    materials = load_functions('Tools/Blender/MC80Independence/AuditMaterials.py')['Audit']

    pieces, evidence = {}, []
    for name, bone in {HULL: None, **ATTACHMENTS}.items():
        source = find('MODELS', 'Mandalorian_Kandosii' + ('' if bone is None else '_' + name) + '.ALO')
        path = work / 'src' / source.name
        shutil.copyfile(source, path)
        evidence.append(dict(member='ART/MODELS/' + source.name, sha256=hashlib.sha256(path.read_bytes()).hexdigest()))
        audit = skeleton(path)
        pieces[name] = dict(file=path.as_posix(), attach=bone, bones=audit['bones'], meshes=materials(path)['meshes'])

    for source_name, target in TEXTURES.items():
        source = find('TEXTURES', source_name)
        path = work / 'src' / source.name
        shutil.copyfile(source, path)
        evidence.append(dict(member='ART/TEXTURES/' + source.name, sha256=hashlib.sha256(path.read_bytes()).hexdigest()))
        image = Image.open(path).convert('RGBA')
        if 'Lights' in target:
            # MeshAdditive.fx adds RGB only: alpha is dropped and the overlay runs with _UseTextureAlpha 0.
            image = image.convert('RGB')
            if max(image.size) > MAX_LIGHT_SIZE:
                image = image.resize((MAX_LIGHT_SIZE, MAX_LIGHT_SIZE), Image.LANCZOS)
        else:
            # Hull maps carry data in alpha (here: empty) that Ship Lit must not read.
            image = image.convert('RGB')
        image.save(work / 'Textures' / f'{target}.png')
    (work / 'Audit.json').write_text(json.dumps(dict(pieces=pieces, evidence=evidence), indent=1), encoding='utf-8')
    for name, piece in pieces.items():
        print(name, len(piece['bones']), [(m['name'], m['hidden'], [(s['shader'], s['triangleCount']) for s in m['materials']])
                                          for m in piece['meshes'] if not m['name'].lower().startswith(('lenseffect', 'shadow'))])


if __name__ == '__main__':
    main()
