"""Audit the A-6 source and stage its Republic at War textures."""

import json
import sys
from pathlib import Path

from PIL import Image, ImageChops

ROOT = Path(__file__).resolve().parents[3]
OUTPUT = ROOT / "Temp/SquadronImport/A6"
ART = Path("D:/SteamLibrary/steamapps/workshop/content/32470/1129810972/Data/Art")
sys.dont_write_bytecode = True
sys.path.insert(0, str(ROOT / "Tools/AloImport"))
from source_audit import audit_alo, chunks, sha256

OUTPUT.mkdir(parents=True, exist_ok=True)
source = ART / "Models/ReV_Republic_Fighter.ALO"
audit = audit_alo(source, "A6")
audit["chunks"] = [hex(kind) for kind, _ in chunks(source.read_bytes())]
if audit["chunks"] != ["0x200", "0x400", "0x400", "0x400", "0x600"]:
    raise ValueError("Unexpected A-6 source chunk inventory")

audit["textures"] = {}
replacements = {
    "ReV_Republic_Fighter.tga": "Albedo",
    "ReV_Republic_Fighter_B.tga": "Normal",
}
for mesh in audit["meshes"]:
    for slot in mesh["materials"]:
        for name in slot["properties"].values():
            if not isinstance(name, str) or not name.lower().endswith((".dds", ".tga")):
                continue
            if name in audit["textures"]:
                continue
            label = replacements[name]
            path = ART / "Textures" / Path(name).with_suffix(".dds").name
            output = OUTPUT / f"A6_Hull_{label}.png"
            with Image.open(path) as original:
                pixels = original.convert("RGBA")
            pixels.save(output)
            with Image.open(output) as converted:
                if pixels.tobytes() != converted.tobytes():
                    raise ValueError(f"Texture conversion changed pixels: {name}")
            audit["textures"][name] = {
                "path": str(path), "sha256": sha256(path), "output": output.name,
                "size": pixels.size,
            }
            if label == "Albedo":
                if pixels.getchannel("A").getextrema() != (0, 0):
                    raise ValueError("Source alpha changed. Review the team mask.")
                # Keep the neutral ochre and blue details. Recolor the red painted markings.
                red, green, blue = pixels.convert("RGB").split()
                other = ImageChops.lighter(green, blue)
                difference = ImageChops.subtract(red, other)
                mask = difference.point([0 if value <= 45 else min(255, (value - 45) * 7) for value in range(256)])
                mask = ImageChops.multiply(mask, red.point([0 if value < 120 else 255 for value in range(256)]))
                mask.save(OUTPUT / "A6_Hull_TeamMask.png")
                pixels.convert("RGB").save(OUTPUT / "A6_Hull_RenderAlbedo.png")
                audit["maskCoverage"] = 1 - mask.histogram()[0] / (mask.width * mask.height)

(OUTPUT / "SourceAudit.json").write_text(json.dumps(audit, indent=2))
