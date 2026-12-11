"""Turns the reference pictures in References/Source into the nebula pictures the game samples.

Output RGBA PNG, one per nebula, at the volume's aspect ratio:
  RGB = reference colour (sRGB) with stars and background removed, fading to black
        with a ragged edge well inside the frame, so the volume never shows its box.
  A   = dust: dark lanes inside the cloud that get absorbing material in the bake.
Output goes to Assets/Art/Textures/Vfx/Nebula/Pictures; the volume shader samples it at full resolution.

Run: python Tools/Nebula/prepare_references.py
"""
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage

ROOT = Path(__file__).parent / "References"
OUTPUT = Path(__file__).parents[2] / "Assets/Art/Textures/Vfx/Nebula/Pictures"
WIDTH, HEIGHT = 1536, 1084        # 85,000 x 60,000 volume footprint; about the sources' own resolution
PIXEL = WIDTH / 768               # blur radii below were tuned at 768 wide
MARGIN = 0.05                     # empty border around the fitted picture
EDGE_FADE = 0.35                  # fade depth, fraction of the picture's half-size
LUMA = np.array([0.2126, 0.7152, 0.0722])


def remove_stars(rgb):
    luma = rgb @ LUMA
    local = ndimage.median_filter(luma, size=9)
    stars = ndimage.binary_dilation(luma - local > 0.08, iterations=2)
    smooth = np.stack([ndimage.median_filter(rgb[..., c], size=9) for c in range(3)], -1)
    return np.where(stars[..., None], smooth, rgb)


def remove_background(rgb):
    blurred = ndimage.gaussian_filter(rgb, sigma=(6, 6, 0))
    floor = np.percentile(blurred.reshape(-1, 3), 4, axis=0)
    return np.clip((rgb - floor) / (1 - floor), 0, 1)


def crop_to_cloud(rgb):
    luma = ndimage.gaussian_filter(rgb @ LUMA, 4)
    ys, xs = np.nonzero(luma > max(0.035, luma.max() * 0.06))
    pad = int(0.02 * max(rgb.shape[:2]))
    y0, y1 = max(ys.min() - pad, 0), min(ys.max() + pad, rgb.shape[0])
    x0, x1 = max(xs.min() - pad, 0), min(xs.max() + pad, rgb.shape[1])
    return rgb[y0:y1, x0:x1]


def ragged_noise(shape, seed):
    rng = np.random.default_rng(seed)
    noise = np.zeros(shape)
    for sigma, weight in ((30, 0.45), (10, 0.35), (4, 0.2)):
        layer = ndimage.gaussian_filter(rng.standard_normal(shape), sigma * PIXEL)
        noise += weight * layer / layer.std()
    return noise


def fit(rgb, seed):
    h, w = rgb.shape[:2]
    inner_w, inner_h = WIDTH * (1 - 2 * MARGIN), HEIGHT * (1 - 2 * MARGIN)
    scale = min(inner_w / w, inner_h / h)
    fw, fh = int(round(w * scale)), int(round(h * scale))
    picture = np.asarray(Image.fromarray((rgb * 255).astype(np.uint8)).resize((fw, fh), Image.LANCZOS)) / 255.0
    canvas = np.zeros((HEIGHT, WIDTH, 3))
    x0, y0 = (WIDTH - fw) // 2, (HEIGHT - fh) // 2
    canvas[y0:y0 + fh, x0:x0 + fw] = picture

    # Rounded-rectangle distance to the picture's border (0 at the border, 1 at the centre):
    # rounded so no straight side or corner survives, roughened so the cloud ends in torn wisps.
    yy, xx = np.mgrid[0:HEIGHT, 0:WIDTH]
    u = (xx - (x0 + fw / 2)) / (fw / 2)
    v = (yy - (y0 + fh / 2)) / (fh / 2)
    inside = 1 - (np.abs(u) ** 2.4 + np.abs(v) ** 2.4) ** (1 / 2.4)
    # The noise only eats inward, so light is exactly zero at the picture's border: no seam.
    bite = np.clip(0.45 + ragged_noise((HEIGHT, WIDTH), seed) * 0.4, 0, 1) * EDGE_FADE
    fade = np.clip((inside - bite) / EDGE_FADE, 0, 1)
    fade = fade * fade * (3 - 2 * fade)
    # Faint, even haze (the pictures' background glow) would fill the whole oval and show its outline:
    # keep light where the cloud is, let the haze fall away.
    cloud = ndimage.gaussian_filter(canvas @ LUMA, 10 * PIXEL)
    body = np.clip((cloud / max(cloud.max(), 1e-6) - 0.08) / 0.25, 0, 1)
    fade *= 0.15 + 0.85 * body * body * (3 - 2 * body)
    return canvas * fade[..., None], fade


def dust(rgb):
    luma = rgb @ LUMA
    cloud = ndimage.gaussian_filter(luma, 18 * PIXEL)
    cloud /= max(cloud.max(), 1e-6)
    detail = ndimage.gaussian_filter(luma, 2 * PIXEL) / max(luma.max(), 1e-6)
    # Only inside the cloud: dust in empty space would hide the stars behind it.
    return np.clip(cloud * 1.5 - detail * 2.2, 0, 1) * np.clip(cloud * 2.5 - 0.15, 0, 1)


def main():
    OUTPUT.mkdir(parents=True, exist_ok=True)
    for index, source in enumerate(sorted((ROOT / "Source").glob("*.png"))):
        name = source.stem.split("-", 1)[1]
        rgb = np.asarray(Image.open(source).convert("RGB"), dtype=np.float64) / 255.0
        rgb, fade = fit(crop_to_cloud(remove_background(remove_stars(rgb))), seed=index + 1)
        alpha = dust(rgb) * fade
        out = np.dstack([rgb, alpha])
        Image.fromarray((np.clip(out, 0, 1) * 255 + 0.5).astype(np.uint8), "RGBA").save(OUTPUT / f"{name}.png")
        print(name)


if __name__ == "__main__":
    main()
