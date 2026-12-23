"""Extract and audit the five Underworld station levels. Run from the repository root:

  uv run --no-project --with pillow python Tools/Blender/UnderworldSpaceStation/Prepare.py --work <folder>

Reads the installed Forces of Corruption archives (read-only). Writes <work>/Source (ALO, DDS, XML), <work>/Textures
(PNG) and <work>/Geometry.json: exact positions, normals, UVs and triangles of every visible mesh, plus the bones.
"""
import argparse
import hashlib
import json
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

from PIL import Image

sys.path.insert(0, 'Tools/AloImport')
from source_audit import audit_alo, bone_world_matrices, meg_index, read_meg_member

DATA = Path('D:/SteamLibrary/steamapps/common/Star Wars Empire at War/corruption/Data')
TEXTURES = dict(ub_station='Albedo', ub_station_bump='Normal', ub_girder='Girder', w_buildinglights_2='Lights')
KINDS = {'MeshBumpColorize.fx': 'Hull', 'MeshAlpha.fx': 'Girders', 'MeshAdditive.fx': 'Lights'}
# The plan leaves the vanilla Main Cannon out: no hardpoint, no turret model.
MAIN_CANNON = 'HP_Underworld_L3_Station_Main_Cannon'

parser = argparse.ArgumentParser()
parser.add_argument('--work', required=True, type=Path)
work = parser.parse_args().work
source, pictures = work / 'Source', work / 'Textures'
source.mkdir(parents=True, exist_ok=True)
pictures.mkdir(parents=True, exist_ok=True)


def extract(index, member):
    path = source / Path(member).name.upper()
    path.write_bytes(read_meg_member(index, member)[0])
    return path


def named_rows(path):
    return {row.attrib['Name']: row for row in ET.parse(path).getroot() if 'Name' in row.attrib}


def text(row, tag):
    return (row.findtext(tag) or '').strip()


def geometry(path):
    audit = audit_alo(path, path.stem, include_geometry=True)
    world = bone_world_matrices(audit['bones'])
    bone_of = {row['object_index']: row['bone_index'] for row in audit['connections']}
    meshes = []
    for mesh in audit['meshes']:
        assert len(mesh['materials']) == 1, mesh['name']
        slot = mesh['materials'][0]
        # W_blast* overlays, shadow volumes and collision boxes stay in the source files.
        if mesh['hidden'] or slot['shader'] not in KINDS or 'blast' in slot['properties'].get('BaseTexture', '').lower():
            continue
        meshes.append(dict(name=mesh['name'], kind=KINDS[slot['shader']], matrix=world[bone_of[mesh['object_index']]],
                           **{key: slot[key] for key in ('positions', 'normals', 'uvs', 'triangles')}))
    return dict(file=path.name, sha256=audit['sha256'], meshes=meshes,
                bones=[dict(name=bone['name'], matrix=matrix) for bone, matrix in zip(audit['bones'], world)])


config, patch = meg_index(DATA / 'config.meg'), meg_index(DATA / 'Patch2.meg')
models, textures = meg_index(DATA / 'models.meg'), meg_index(DATA / 'textures.meg')
bases = named_rows(extract(config, 'data/xml/starbases_underworld.xml'))
hardpoints = named_rows(extract(patch, 'data/xml/hardpoints_underworld.xml'))
result = dict(levels=[], attachments={})
for level in range(1, 6):
    base = bases[f'Underworld_Star_Base_{level}']
    hull = geometry(extract(models, 'data/art/models/' + text(base, 'Space_Model_Name').lower()))
    pieces = []
    for name in filter(None, (part.strip() for part in text(base, 'HardPoints').split(','))):
        model = text(hardpoints[name], 'Model_To_Attach')
        if not model or name == MAIN_CANNON:
            continue
        stem = Path(model).stem.upper()
        pieces.append(dict(model=stem, bone=text(hardpoints[name], 'Attachment_Bone')))
        if stem not in result['attachments']:
            result['attachments'][stem] = geometry(extract(models, 'data/art/models/' + model.lower()))
    result['levels'].append(dict(level=level, attachments=pieces, **hull))
    print(level, hull['file'], {m['name']: len(m['triangles']) // 3 for m in hull['meshes']}, pieces)
for name, piece in result['attachments'].items():
    print(name, {m['name']: len(m['triangles']) // 3 for m in piece['meshes']})
(work / 'Geometry.json').write_text(json.dumps(result), encoding='utf-8')

for stem, role in TEXTURES.items():
    image = Image.open(extract(textures, f'data/art/textures/{stem}.dds')).convert('RGBA')
    if role == 'Albedo':
        image.getchannel('A').save(pictures / 'TeamMask.png')
        coverage = sum(value > 0 for value in image.getchannel('A').tobytes()) / (image.width * image.height)
        print('team mask coverage', round(coverage, 4))
    # MeshAdditive.fx adds RGB only, so the light overlay runs without alpha.
    (image if role == 'Girder' else image.convert('RGB')).save(pictures / f'{role}.png')
