"""Copy the converted Kandosii into Assets. Run from the repository root after Convert.py:

  uv run --no-project --with pillow python Tools/Blender/Kandosii/Stage.py --work <folder>
"""
import argparse
import shutil
from pathlib import Path

from PIL import Image

MODEL = Path('Assets/Art/Models/UnderworldShips/Kandosii')
TEXTURES = Path('Assets/Art/Textures/Models/UnderworldShips/Kandosii')
GLOW_WIDTH, GLOW_HEIGHT = 64, 8
# p_orange_eng.dds: orange rim, near-white core (the Keldabe gradient, same engine colour).
GLOW_RIM, GLOW_CORE = (255, 96, 24), (255, 232, 200)

parser = argparse.ArgumentParser()
parser.add_argument('--work', required=True, type=Path)
work = parser.parse_args().work
MODEL.mkdir(parents=True, exist_ok=True)
TEXTURES.mkdir(parents=True, exist_ok=True)
shutil.copyfile(work / 'Kandosii.fbx', MODEL / 'Kandosii.fbx')
# Albedos go in unchanged: the texture mean (0.19-0.32) includes unused dark atlas areas; the rendered hull is as
# bright as the faction's other ships (icon luminance 0.40 against 0.32-0.45).
for part in ('Fore', 'Aft', 'Turret', 'Hangar'):
    for kind in ('Albedo', 'Normal'):
        shutil.copyfile(work / 'Textures' / f'Kandosii_{part}_{kind}.png', TEXTURES / f'Kandosii_{part}_{kind}.png')
for name in ('Kandosii_Lights', 'Kandosii_WindowLights'):
    lights = Image.open(work / 'Textures' / f'{name}.png').convert('RGB')
    print(name, lights.size, 'rgb', lights.getextrema())
    lights.save(TEXTURES / f'{name}.png')

glow = Image.new('RGBA', (GLOW_WIDTH, GLOW_HEIGHT))
for x in range(GLOW_WIDTH):
    t = x / (GLOW_WIDTH - 1)
    color = tuple(round(a + (b - a) * t * t) for a, b in zip(GLOW_RIM, GLOW_CORE))
    for y in range(GLOW_HEIGHT):
        glow.putpixel((x, y), (*color, round(255 * (0.55 + 0.45 * t))))
glow.save(TEXTURES / 'Kandosii_EngineGlow.png')
