"""Stage the hero textures into Assets/. Run from the repository root: python Tools/Blender/Merciless/Stage.py <work folder>

Albedo RGB is copied unchanged; its alpha is the source team-color mask (MeshBumpColorize) -> Merciless_Hull_TeamMask.
"""
import sys
from pathlib import Path
import numpy as np
from PIL import Image

TEXTURES = Path('Assets/Art/Textures/Models/UnderworldShips/Merciless')


def main():
    TEXTURES.mkdir(parents=True, exist_ok=True)
    albedo = Image.open(Path(sys.argv[1]) / 'src' / 'uv_kraytclassdestroyer_tyber.dds').convert('RGBA')
    albedo.convert('RGB').save(TEXTURES / 'Merciless_Hull.png')
    albedo.getchannel('A').save(TEXTURES / 'Merciless_Hull_TeamMask.png')
    print('team mask coverage', (np.asarray(albedo)[..., 3] > 127).mean())


if __name__ == '__main__':
    main()
