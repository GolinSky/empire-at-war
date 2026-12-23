"""Copy the converted stations and textures into Assets. Run from the repository root after Convert.py:

  python Tools/Blender/UnderworldSpaceStation/Stage.py --work <folder>
"""
import argparse
import shutil
from pathlib import Path

NAME = 'UnderworldSpaceStation'
MODELS = Path('Assets/Art/Models/SpaceStations') / NAME
TEXTURES = Path('Assets/Art/Textures/Models/SpaceStations') / NAME

parser = argparse.ArgumentParser()
parser.add_argument('--work', required=True, type=Path)
work = parser.parse_args().work
for path in sorted((work / 'Fbx').glob('*.fbx')):
    folder = MODELS / (path.stem.removeprefix(NAME) if path.stem.startswith(NAME) else 'Attachments')
    folder.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(path, folder / path.name)
TEXTURES.mkdir(parents=True, exist_ok=True)
for path in sorted((work / 'Textures').glob('*.png')):
    shutil.copyfile(path, TEXTURES / f'{NAME}_{path.name}')
print('staged', sorted(str(p) for p in MODELS.rglob('*.fbx')))
