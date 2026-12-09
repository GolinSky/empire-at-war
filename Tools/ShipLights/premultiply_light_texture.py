"""Bake an alpha-masked light texture into colour so its lights stop fading with zoom.

Mips average colour and alpha separately, so a masked light map loses most of its light far out.
Writes linear rgb * alpha back as sRGB with alpha 255. Copies the original to --backup first.

Usage: python premultiply_light_texture.py --backup <dir> <texture.png> [...]
Then reimport in Unity: unity command script eval --code 'UnityEditor.AssetDatabase.Refresh();'
"""
import argparse
import os
import shutil

import numpy as np
from PIL import Image

parser = argparse.ArgumentParser()
parser.add_argument('--backup', required=True)
parser.add_argument('textures', nargs='+')
args = parser.parse_args()
os.makedirs(args.backup, exist_ok=True)
for path in args.textures:
    backup = os.path.join(args.backup, os.path.basename(path))
    if not os.path.exists(backup):
        shutil.copy2(path, backup)
    rgba = np.asarray(Image.open(path).convert('RGBA')).astype(np.float64) / 255
    linear = rgba[..., :3] ** 2.2 * rgba[..., 3:4]
    rgb = (linear ** (1 / 2.2) * 255 + 0.5).clip(0, 255).astype(np.uint8)
    Image.fromarray(np.dstack([rgb, np.full(rgba.shape[:2], 255, np.uint8)]), 'RGBA').save(path)
    print(path, 'premultiplied; backup', backup)
