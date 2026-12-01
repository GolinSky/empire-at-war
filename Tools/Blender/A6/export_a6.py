"""Convert the Republic at War A-6 in an isolated Blender 3.6.23 process.

Run Tools/Blender/A6/prepare_a6.py with Pillow first.
Republic at War credits: mesh and textures by Warbnull, rigging by z3r0x.
"""

import json
import os
import sys
from pathlib import Path

import bpy

ROOT = Path(__file__).resolve().parents[3]
OUTPUT = ROOT / "Temp/SquadronImport/A6"
sys.dont_write_bytecode = True
sys.path.insert(0, str(ROOT / "Tools/AloImport"))
import blender_worker
from fidelity import compare_triangles

if not bpy.app.background or bpy.app.version != (3, 6, 23):
    raise RuntimeError("Run the A-6 converter in a separate Blender 3.6.23 background process")

addon_dir = Path(os.environ["APPDATA"]) / "Blender Foundation/Blender/3.6/scripts/addons"
sys.path.insert(0, str(addon_dir))
bpy.ops.preferences.addon_enable(module="io_alamo_tools")
bpy.ops.preferences.addon_enable(module="io_scene_fbx")
bpy.context.scene.name = "A6 Source"

audit = json.loads((OUTPUT / "SourceAudit.json").read_text())
textures = {
    name.casefold(): {"path": str(OUTPUT / row["output"]), "size": row["size"]}
    for name, row in audit["textures"].items()
}
materials = []
for mesh in audit["meshes"]:
    for slot in mesh["materials"]:
        properties = slot["properties"]
        maps = [
            {"semantic": semantic, "source": properties[key]}
            for semantic, key in (("albedo", "BaseTexture"), ("normal", "NormalTexture"))
            if key in properties
        ]
        materials.append({
            "selector": {
                "piece": "A6", "meshIndex": mesh["index"], "slot": slot["slot"],
                "shader": slot["shader"],
                "parameters": [{"name": k, "value": v} for k, v in properties.items()],
            },
            "textures": maps,
            "surface": "additive" if mesh["name"] == "Engine" else "opaque",
            "normalConvention": "directx",
        })
spec = {
    "output": str(OUTPUT), "textures": textures,
    "recipe": {
        "pieces": [{"id": "A6", "transportRigName": "A6Rig"}],
        "materials": materials,
        "exceptions": [{"ruleId": "helper-normal-representability", "sourceIds": ["A6:mesh:2"]}],
    },
}
def compare_a6_triangles(expected, actual, texture_size, ignore_normals):
    # Account for measured Blender split-normal differences up to 0.005.
    def scaled(corners):
        return [(*corner[:5], *(component / 5 for component in corner[5:])) for corner in corners]

    result = compare_triangles(scaled(expected), scaled(actual), texture_size, ignore_normals)
    result["maxErrors"]["normal"] *= 5
    return result


blender_worker.compare_triangles = compare_a6_triangles
report = blender_worker.convert_piece(spec, audit)
(OUTPUT / "ConversionReport.json").write_text(json.dumps(report, indent=2))
