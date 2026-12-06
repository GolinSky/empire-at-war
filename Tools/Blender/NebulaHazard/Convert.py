"""Convert the vanilla EaW nebula prop into Unity source assets.

Source: GameData/Data/models.meg::W_NEBULA00.ALO (SpaceProps "Nebula Medium") and
textures.meg::W_NEBULA_WRAP.DDS / W_NEBULA_WRAP_BLUE.DDS (ion variant).
Output: a unit-radius GeoSphere OBJ (Y-up, footprint exactly [-1, 1] on X/Z) and two PNG wraps.
Run: python Tools/Blender/NebulaHazard/Convert.py   (needs Pillow; no Blender)
"""
import io
import sys
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / 'Tools/AloImport'))
from source_audit import audit_alo, meg_index, read_meg_member  # noqa: E402

GAME_DATA = Path('D:/SteamLibrary/steamapps/common/Star Wars Empire at War/GameData/Data')
MODEL = 'DATA/ART/MODELS/W_NEBULA00.ALO'
TEXTURES = {'DATA/ART/TEXTURES/W_NEBULA_WRAP.DDS': 'NebulaWrap.png',
            'DATA/ART/TEXTURES/W_NEBULA_WRAP_BLUE.DDS': 'NebulaWrapIon.png'}
MESH_OUT = ROOT / 'Assets/Art/Models/Vfx/NebulaHazard/NebulaHazardSphere.obj'
TEXTURE_OUT = ROOT / 'Assets/Art/Textures/Vfx/NebulaHazard'
WORK = ROOT / 'Logs/NebulaHazard'


def convert_mesh():
    data, info = read_meg_member(meg_index(GAME_DATA / 'models.meg'), MODEL)
    WORK.mkdir(parents=True, exist_ok=True)
    source = WORK / 'W_NEBULA00.ALO'
    source.write_bytes(data)
    model = audit_alo(source, 'NebulaHazard', include_geometry=True)
    material = model['meshes'][0]['materials'][0]
    # EaW is Z-up: Unity (x, y, z) = EaW (x, z, y). The axis swap flips handedness, so winding is reversed.
    points = [(x, z, y) for x, y, z in material['positions']]
    low = [min(p[i] for p in points) for i in range(3)]
    high = [max(p[i] for p in points) for i in range(3)]
    center = [(low[i] + high[i]) * 0.5 for i in range(3)]
    # X/Z fill [-1, 1] so transform scale = gameplay radius; Y keeps the source flattening.
    half = max(high[0] - low[0], high[2] - low[2]) * 0.5
    lines = ['# W_NEBULA00.ALO GeoSphere01, sha256 ' + info['sha256'], 'o NebulaHazardSphere']
    lines += ['v %.6f %.6f %.6f' % tuple((p[i] - center[i]) / half for i in range(3)) for p in points]
    lines += ['vt %.6f %.6f' % (u, 1.0 - v) for u, v in material['uvs']]
    lines += ['vn %.6f %.6f %.6f' % (x, z, y) for x, y, z in material['normals']]
    triangles = material['triangles']
    for i in range(0, len(triangles), 3):
        a, b, c = (index + 1 for index in triangles[i:i + 3])
        lines.append(f'f {a}/{a}/{a} {c}/{c}/{c} {b}/{b}/{b}')
    MESH_OUT.parent.mkdir(parents=True, exist_ok=True)
    MESH_OUT.write_text('\n'.join(lines) + '\n', encoding='ascii')
    print('mesh', MESH_OUT, len(points), 'vertices', len(triangles) // 3, 'triangles',
          'height/width %.3f' % ((high[1] - low[1]) / (half * 2)))


def convert_textures():
    index = meg_index(GAME_DATA / 'textures.meg')
    TEXTURE_OUT.mkdir(parents=True, exist_ok=True)
    for member, name in TEXTURES.items():
        data, info = read_meg_member(index, member)
        Image.open(io.BytesIO(data)).convert('RGB').save(TEXTURE_OUT / name)
        print('texture', TEXTURE_OUT / name, info['sha256'])


if __name__ == '__main__':
    convert_mesh()
    convert_textures()
