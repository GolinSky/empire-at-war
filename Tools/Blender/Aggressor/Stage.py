"""Stage the FBX and textures into Assets/. Run from the repository root: python Tools/Blender/Aggressor/Stage.py <work folder>

- Albedo RGB is copied unchanged; its alpha is the source team-color mask (MeshBumpColorize) -> Aggressor_Hull_TeamMask.
- Lights: alpha is baked into the color in linear space and set to 1, so the lights keep their brightness in lower mips
  (UNIT_LIGHT_BRIGHTNESS, "Alpha-Mask Zoom Fade").
"""
import shutil
import sys
from pathlib import Path
import numpy as np
from PIL import Image

WORK = Path(sys.argv[1])
MODEL = Path('Assets/Art/Models/UnderworldShips/Aggressor')
TEXTURES = Path('Assets/Art/Textures/Models/UnderworldShips/Aggressor')


def load(name):
    return Image.open(WORK / 'src' / name).convert('RGBA')


def main():
    MODEL.mkdir(parents=True, exist_ok=True)
    TEXTURES.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(WORK / 'Aggressor.fbx', MODEL / 'Aggressor.fbx')
    albedo = load('uv_kraytclassdestroyer.dds')
    albedo.convert('RGB').save(TEXTURES / 'Aggressor_Hull.png')
    albedo.getchannel('A').save(TEXTURES / 'Aggressor_Hull_TeamMask.png')
    load('uv_kraytclassdestroyer_b.dds').convert('RGB').save(TEXTURES / 'Aggressor_Hull_Normal.png')
    lights = np.asarray(load('w_buildinglights_2.dds')) / 255
    linear = lights[..., :3] ** 2.2 * lights[..., 3:]
    Image.fromarray((linear ** (1 / 2.2) * 255 + 0.5).astype(np.uint8)).save(TEXTURES / 'Aggressor_Lights.png')
    print('team mask coverage', (np.asarray(albedo)[..., 3] > 127).mean())


if __name__ == '__main__':
    main()
