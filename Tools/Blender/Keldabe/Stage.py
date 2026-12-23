"""Copy the converted Keldabe into Assets. Run from the repository root after Convert.py:

  uv run --no-project --with pillow python Tools/Blender/Keldabe/Stage.py --work <folder>
"""
import argparse
import shutil
from pathlib import Path

from PIL import Image

MODEL = Path('Assets/Art/Models/UnderworldShips/Keldabe')
TEXTURES = Path('Assets/Art/Textures/Models/UnderworldShips/Keldabe')
GLOW_WIDTH, GLOW_HEIGHT = 64, 8
# p_keldabeengine.alo color tracks end at 255/128/64: orange rim, near-white core.
GLOW_RIM, GLOW_CORE = (255, 96, 24), (255, 232, 200)

parser = argparse.ArgumentParser()
parser.add_argument('--work', required=True, type=Path)
work = parser.parse_args().work
MODEL.mkdir(parents=True, exist_ok=True)
TEXTURES.mkdir(parents=True, exist_ok=True)
shutil.copyfile(work / 'Keldabe.fbx', MODEL / 'Keldabe.fbx')
for name in ('Keldabe_Albedo', 'Keldabe_Normal', 'Keldabe_TeamMask'):
    shutil.copyfile(work / 'Textures' / f'{name}.png', TEXTURES / f'{name}.png')

# MeshAdditive.fx adds RGB only, so the source alpha is dropped; the overlay then runs with _UseTextureAlpha 0.
lights = Image.open(work / 'Textures' / 'Keldabe_Lights.png').convert('RGBA')
print('lights', lights.size, 'alpha', lights.getchannel('A').getextrema(), 'rgb', lights.convert('RGB').getextrema())
lights.convert('RGB').save(TEXTURES / 'Keldabe_Lights.png')

glow = Image.new('RGBA', (GLOW_WIDTH, GLOW_HEIGHT))
for x in range(GLOW_WIDTH):
    t = x / (GLOW_WIDTH - 1)
    color = tuple(round(a + (b - a) * t * t) for a, b in zip(GLOW_RIM, GLOW_CORE))
    for y in range(GLOW_HEIGHT):
        glow.putpixel((x, y), (*color, round(255 * (0.55 + 0.45 * t))))
glow.save(TEXTURES / 'Keldabe_EngineGlow.png')
