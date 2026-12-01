"""Convert ReV_n1_fighter.ALO → blend + FBX + icon render. Run after Prepare.py.

Owned Blender 3.6.23 process (parallel-safe, no shared MCP scene):
blender.exe --background --factory-startup --python Tools/Blender/NabooN1/export_naboon1.py
"""
import json
import sys
from pathlib import Path
import bpy
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[3]
OUTPUT = ROOT / 'Temp/SquadronImport/NabooN1/Output'
EVIDENCE = ROOT / 'Tools/Blender/NabooN1/Evidence'
sys.path.insert(0, str(ROOT / 'Tools/AloImport'))
sys.path.insert(0, str(Path.home() / 'AppData/Local/AI-Tools/Blender/Blender-ALAMO-Plugin'))
import blender_worker

bpy.ops.preferences.addon_enable(module='io_alamo_tools')
bpy.ops.preferences.addon_enable(module='io_scene_fbx')
spec = json.loads((OUTPUT / 'Spec.json').read_text())
audit = json.loads((OUTPUT / 'SourceAudit.json').read_text())
report = blender_worker.convert_piece(spec, audit)
EVIDENCE.mkdir(parents=True, exist_ok=True)
(EVIDENCE / 'ConversionVerification.json').write_text(json.dumps(report, indent=2))
manifest = json.loads((OUTPUT / 'UnityMaterials.json').read_text())
hidden = {row['index'] for row in manifest if row['hidden']}
render_materials = {}
for obj in bpy.context.scene.objects:
    if obj.type == 'MESH':
        obj.hide_render = int(obj['EaWSourceMeshIndex']) in hidden
        obj.hide_set(obj.hide_render)
        if not obj.hide_render:
            obj.data.materials.clear()
            for slot in audit['meshes'][int(obj['EaWSourceMeshIndex'])]['materials']:
                obj.data.materials.append(blender_worker.make_material(spec, audit['pieceId'], int(obj['EaWSourceMeshIndex']), slot, render_materials))
            for material in obj.data.materials:
                # Source alpha is the MeshGloss chrome mask, not transparency.
                material.blend_method = 'OPAQUE'
                for node in material.node_tree.nodes:
                    if node.type == 'BSDF_PRINCIPLED':
                        for link in list(node.inputs['Alpha'].links):
                            material.node_tree.links.remove(link)
                        node.inputs['Alpha'].default_value = 1

points = [obj.matrix_world @ vertex.co for obj in bpy.context.scene.objects
    if obj.type == 'MESH' and not obj.hide_render for vertex in obj.data.vertices]
lo = Vector(tuple(min(p[i] for p in points) for i in range(3)))
hi = Vector(tuple(max(p[i] for p in points) for i in range(3)))
center = (lo + hi) / 2
scene = bpy.context.scene
camera_data = bpy.data.cameras.new('NabooN1IconCamera')
camera = bpy.data.objects.new('NabooN1IconCamera', camera_data)
scene.collection.objects.link(camera)
size = max(hi - lo)
camera.location = center + Vector((0.6, -1.0, 0.85)) * size
camera.rotation_euler = (center - camera.location).to_track_quat('-Z', 'Y').to_euler()
camera_data.type = 'ORTHO'
camera_data.ortho_scale = size * 1.2
scene.camera = camera
for name, location, energy, light_size in [('Key', (0, -0.4, 1.0), 1800, 0.6), ('Fill', (-0.7, 0, 0.5), 1200, 0.6), ('Rim', (0.4, 0.7, 0.7), 2200, 0.5)]:
    data = bpy.data.lights.new('NabooN1' + name, 'AREA')
    data.energy = energy * (size / 12) ** 2
    data.size = light_size * size
    obj = bpy.data.objects.new('NabooN1' + name, data)
    scene.collection.objects.link(obj)
    obj.location = center + Vector(location) * size
    obj.rotation_euler = (center - obj.location).to_track_quat('-Z', 'Y').to_euler()
scene.world.color = (0.2, 0.2, 0.2)
scene.render.engine = 'BLENDER_EEVEE'
scene.eevee.use_gtao = True
scene.eevee.taa_render_samples = 128
scene.render.resolution_x = 512
scene.render.resolution_y = 512
scene.render.resolution_percentage = 100
scene.render.film_transparent = True
scene.render.image_settings.file_format = 'PNG'
scene.render.image_settings.color_mode = 'RGBA'
scene.view_settings.view_transform = 'Standard'
scene.view_settings.look = 'Medium High Contrast'
scene.render.filepath = str(OUTPUT / 'NabooN1Icon.png')
bpy.ops.render.render(write_still=True)
(OUTPUT / 'Bounds.json').write_text(json.dumps({'min': list(lo), 'max': list(hi), 'size': list(hi - lo)}, indent=2))
print('NABOON1_CONVERSION_COMPLETE', json.dumps({'bones': report['bones'], 'meshes': report['meshes'], 'bounds': list(hi - lo)}))
