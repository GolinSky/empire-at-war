"""Copy the converted FBX and textures into Assets/Art. Usage: Stage.py <task folder>."""
import shutil
import sys
from pathlib import Path

import numpy
from PIL import Image

TASK = Path(sys.argv[1]) / 'Output'
MODELS = Path('Assets/Art/Models/UnderworldShips/Vengeance')
TEXTURES = Path('Assets/Art/Textures/Models/UnderworldShips/Vengeance')
MODELS.mkdir(parents=True, exist_ok=True)
TEXTURES.mkdir(parents=True, exist_ok=True)

shutil.copy2(TASK / 'Vengeance.fbx', MODELS / 'Vengeance.fbx')
hull = Image.open(TASK / 'Textures/Vengeance_UV_Vengeance.png')
hull.convert('RGB').save(TEXTURES / 'Vengeance_Hull_Albedo.png')
# The source alpha is black except on two painted panels: it is the team area itself, so it is not inverted.
mask = hull.getchannel('A')
mask.convert('RGB').save(TEXTURES / 'Vengeance_Hull_TeamMask.png')
Image.open(TASK / 'Textures/Vengeance_UV_Vengeance_B.png').convert('RGB').save(TEXTURES / 'Vengeance_Hull_Normal.png')
# Lights live in alpha; premultiplied so mips keep their brightness (UNIT_LIGHT_BRIGHTNESS).
lights = numpy.asarray(Image.open(TASK / 'Textures/Vengeance_W_BuildingLights_2.png').convert('RGBA')).astype(float) / 255
linear = numpy.where(lights[..., :3] <= .04045, lights[..., :3] / 12.92, ((lights[..., :3] + .055) / 1.055) ** 2.4) * lights[..., 3:]
encoded = numpy.where(linear <= .0031308, linear * 12.92, 1.055 * linear ** (1 / 2.4) - .055)
Image.fromarray((encoded * 255).round().astype('uint8')).save(TEXTURES / 'Vengeance_Lights.png')
print('team area of the atlas', numpy.asarray(mask).astype(float).mean() / 255,
      'albedo mean', numpy.asarray(hull.convert('L')).mean() / 255)
