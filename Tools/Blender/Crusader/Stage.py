"""Stage the Crusader FBX, its two source textures and the derived team mask and window-light maps into Assets/.

Run from the repository root after Convert.py: python -B Tools/Blender/Crusader/Stage.py
The source albedo alpha is a gloss map, not a livery mask, so the team paint is derived: one worn panel on each bow side
and one on each engine nacelle. Coordinates are texels of the 512 px source atlas, inside its engraved panel lines.
"""
import os
import shutil
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

WORK = Path(os.environ.get('CRUSADER_WORK', 'Temp/CrusaderImport'))
MODELS = Path('Assets/Art/Models/UnderworldShips/Crusader')
TEXTURES = Path('Assets/Art/Textures/Models/UnderworldShips/Crusader')
SIZE = 512
PAINT_PANELS = (
    ((45, 62), (188, 62), (145, 101), (68, 101), (37, 72)),       # bow side
    ((81, 373), (119, 373), (120, 386), (120, 459), (81, 459)),   # engine nacelle side
)
# Dark viewport recesses of the atlas: first dot, last dot, texels between dots.
LIGHT_ROWS = (((134, 50), (181, 50), 3), ((12, 192), (90, 192), 3), ((13, 196), (88, 196), 3), ((82, 255), (110, 255), 3),
              ((47, 279), (78, 279), 3), ((455, 24), (455, 44), 3), ((303, 291), (303, 310), 3), ((323, 228), (323, 238), 3))
LIGHT_COLOR = (255, 214, 160)


def Noise(rng, cells):
    field = Image.fromarray((rng.random((cells, cells)) * 255).astype(np.uint8)).resize((SIZE, SIZE), Image.BICUBIC)
    return np.asarray(field, dtype=np.float32) / 255


def TeamMask(albedo):
    shape = Image.new('L', (SIZE * 4, SIZE * 4))
    draw = ImageDraw.Draw(shape)
    for panel in PAINT_PANELS:
        draw.polygon([(x * 4, y * 4) for x, y in panel], fill=255)
    shape = np.asarray(shape.resize((SIZE, SIZE), Image.LANCZOS), dtype=np.float32) / 255
    rng = np.random.default_rng(400)
    chips = 0.55 * Noise(rng, 48) + 0.45 * Noise(rng, 150)
    worn = np.clip((chips - 0.26) / 0.06, 0, 1)
    grime = np.clip(albedo.mean(axis=2) / 0.42, 0.85, 1)
    return Image.fromarray((shape * worn * grime * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(0.4))


def Lights():
    image = Image.new('RGB', (SIZE, SIZE))
    for (x0, y0), (x1, y1), step in LIGHT_ROWS:
        count = max(abs(x1 - x0), abs(y1 - y0)) // step
        for i in range(count + 1):
            if i % 7 != 5:  # dark cabins break up the row
                image.putpixel((round(x0 + (x1 - x0) * i / count), round(y0 + (y1 - y0) * i / count)), LIGHT_COLOR)
    return image


def Main():
    MODELS.mkdir(parents=True, exist_ok=True)
    TEXTURES.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(WORK / 'Crusader.fbx', MODELS / 'Crusader.fbx')
    source = Image.open(WORK / 'Textures/Crusader_UV_CrusaderClassCorvette.png')
    source.convert('RGB').save(TEXTURES / 'Crusader_Albedo.png')
    Image.open(WORK / 'Textures/Crusader_UV_CrusaderClassCorvette_B.png').convert('RGB').save(TEXTURES / 'Crusader_Normal.png')
    mask, lights = TeamMask(np.asarray(source.convert('RGB'), dtype=np.float32) / 255), Lights()
    mask.save(TEXTURES / 'Crusader_TeamMask.png')
    lights.save(TEXTURES / 'Crusader_Lights.png')
    print('mask coverage', (np.asarray(mask) > 64).mean(), 'lit texels', (np.asarray(lights).max(axis=2) > 0).mean())


if __name__ == '__main__':
    Main()
