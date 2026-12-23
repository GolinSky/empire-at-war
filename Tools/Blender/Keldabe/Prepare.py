"""Extract and audit the vanilla Forces of Corruption Keldabe: hull, hardpoint attachments, textures.

Run from the repository root:
  uv run --no-project --with pillow python Tools/Blender/Keldabe/Prepare.py --work <folder>
Writes <work>/src (source members), <work>/Textures/*.png and <work>/Audit.json. The game archives are read only.
"""
import argparse
import ast
import json
import sys
from pathlib import Path

from PIL import Image

sys.path.insert(0, str(Path('Tools/AloImport').resolve()))
from source_audit import meg_index, read_meg_member  # noqa: E402

GAME = Path('D:/SteamLibrary/steamapps/common/Star Wars Empire at War/corruption/Data')
MODELS = 'data/art/models/uv_kedalbebattleship'
TEXTURES = 'data/art/textures/'
HULL = 'Hull'
# hardpoints_underworld.xml: Model_To_Attach -> Attachment_Bone. The rear mass driver and both engines have no model.
ATTACHMENTS = {
    'tb_lft_00': 'HP_TB_LFT_00_BONE', 'tb_lft_01': 'HP_TB_LFT_01_BONE',
    'tb_rgt_00': 'HP_TB_RGT_00_BONE', 'tb_rgt_01': 'HP_TB_RGT_01_BONE',
    'ion_lft_00': 'HP_ION_LFT_00_BONE', 'ion_rgt_00': 'HP_ION_RGT_00_BONE',
    'mdb_frnt_00': 'HP_MDB_FRNT_00_BONE', 'shl_00': 'HP_SHL_00_BONE',
}
TEXTURE_NAMES = {'uv_kedalbebattleship.dds': 'Keldabe_Albedo', 'uv_kedalbebattleship_b.dds': 'Keldabe_Normal',
                 'w_buildinglights_2.dds': 'Keldabe_Lights'}


def load_functions(path):
    tree = ast.parse(Path(path).read_text(encoding='utf-8-sig'))
    body = [node for node in tree.body if isinstance(node, (ast.Import, ast.ImportFrom, ast.FunctionDef))]
    scope = {}
    exec(compile(ast.Module(body=body, type_ignores=[]), path, 'exec'), scope)
    return scope


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--work', required=True, type=Path)
    work = parser.parse_args().work.resolve()
    (work / 'src').mkdir(parents=True, exist_ok=True)
    (work / 'Textures').mkdir(exist_ok=True)
    skeleton = load_functions('Tools/Blender/prepare_isd_i.py')['Audit']
    materials = load_functions('Tools/Blender/MC80Independence/AuditMaterials.py')['Audit']

    models_meg = meg_index(GAME / 'models.meg')
    pieces, evidence = {}, []
    for name, bone in {HULL: None, **ATTACHMENTS}.items():
        member = MODELS + ('' if bone is None else '_hp_' + name) + '.alo'
        data, row = read_meg_member(models_meg, member)
        path = work / 'src' / Path(member).name
        path.write_bytes(data)
        evidence.append(dict(member=member, sha256=row['sha256']))
        audit = skeleton(path)
        pieces[name] = dict(file=path.as_posix(), attach=bone, bones=audit['bones'],
                            meshes=materials(path)['meshes'])

    textures_meg = meg_index(GAME / 'textures.meg')
    for source, target in TEXTURE_NAMES.items():
        data, row = read_meg_member(textures_meg, TEXTURES + source)
        path = work / 'src' / source
        path.write_bytes(data)
        evidence.append(dict(member=TEXTURES + source, sha256=row['sha256']))
        image = Image.open(path).convert('RGBA')
        if target == 'Keldabe_Albedo':
            # MeshBumpColorize: alpha is the authored team paint mask (stripes along the bow and flanks).
            image.getchannel('A').save(work / 'Textures' / 'Keldabe_TeamMask.png')
        # Particles/lights keep alpha; hull maps carry data in alpha that Ship Lit must not read.
        (image if target == 'Keldabe_Lights' else image.convert('RGB')).save(work / 'Textures' / f'{target}.png')
    (work / 'Audit.json').write_text(json.dumps(dict(pieces=pieces, evidence=evidence), indent=1), encoding='utf-8')
    for name, piece in pieces.items():
        print(name, len(piece['bones']), [(m['name'], m['hidden'], [(s['shader'], s['triangleCount']) for s in m['materials']])
                                          for m in piece['meshes'] if not m['name'].lower().endswith('_blast')])


if __name__ == '__main__':
    main()
