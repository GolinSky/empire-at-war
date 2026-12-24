"""Copy the converted capitals into Assets. Run from the repository root after Convert.py:

  uv run --no-project --with pillow python Tools/Blender/AotrCapitals/Stage.py --work <folder> [--ship <Name>]
"""
import argparse
import json
import shutil
from pathlib import Path

from PIL import Image

GLOW_WIDTH, GLOW_HEIGHT = 64, 8

parser = argparse.ArgumentParser()
parser.add_argument('--work', required=True, type=Path)
parser.add_argument('--ship')
arguments = parser.parse_args()
for ship, spec in json.loads(Path(__file__).with_name('Specs.json').read_text(encoding='utf-8')).items():
    if arguments.ship not in (None, ship):
        continue
    source = arguments.work / ship
    model = Path(f'Assets/Art/Models/{spec["faction"]}Ships/{ship}')
    textures = Path(f'Assets/Art/Textures/Models/{spec["faction"]}Ships/{ship}')
    model.mkdir(parents=True, exist_ok=True)
    textures.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(source / f'{ship}.fbx', model / f'{ship}.fbx')
    for path in (source / 'Textures').glob('*.png'):
        if not path.stem.endswith('_EngineGlow'):
            shutil.copyfile(path, textures / path.name)
    if 'texture' in spec['glow']:
        glow = Image.open(source / 'Textures' / f'{ship}_EngineGlow.png').convert('RGB')
        tint = spec['glow'].get('tint', [1, 1, 1])
        glow = Image.merge('RGB', [band.point(lambda v, k=k: round(v * k)) for band, k in zip(glow.split(), tint)])
    else:
        rim, core = spec['glow']['gradient']
        glow = Image.new('RGBA', (GLOW_WIDTH, GLOW_HEIGHT))
        for x in range(GLOW_WIDTH):
            t = x / (GLOW_WIDTH - 1)
            color = tuple(round(a + (b - a) * t * t) for a, b in zip(rim, core))
            for y in range(GLOW_HEIGHT):
                glow.putpixel((x, y), (*color, round(255 * (0.55 + 0.45 * t))))
    glow.save(textures / f'{ship}_EngineGlow.png')
    print(ship, len(list(textures.glob('*.png'))), 'textures')
