"""Skipray Blastboat conversion: ALO -> verified blend/FBX round trip + icon render.

Run after Prepare.py in an isolated process (never the shared MCP instance):
  "%LOCALAPPDATA%/AI-Tools/Blender/blender-3.6.23-windows-x64/blender.exe" --background --factory-startup --python Tools/Blender/SkiprayBlastboat/export_skipray.py
"""
import json
import sys
from pathlib import Path
import bpy
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[3]
OUTPUT = ROOT / 'Temp/SquadronImport/SkiprayBlastboat/Output'
EVIDENCE = ROOT / 'Tools/Blender/SkiprayBlastboat/Evidence'
sys.path.insert(0, str(ROOT / 'Tools/AloImport'))
sys.path.insert(0, str(Path.home() / 'AppData/Local/AI-Tools/Blender/Blender-ALAMO-Plugin'))
import blender_worker

# Default.fx here means the hidden muzzle flash cards: keep their topology, skip the smooth-normal check.
blender_worker.HELPER_SHADERS = blender_worker.HELPER_SHADERS | {'Default.fx'}

bpy.ops.preferences.addon_enable(module='io_alamo_tools')
bpy.ops.preferences.addon_enable(module='io_scene_fbx')
spec = json.loads((OUTPUT / 'Spec.json').read_text())
audit = json.loads((OUTPUT / 'SourceAudit.json').read_text())
report = blender_worker.convert_piece(spec, audit)
(EVIDENCE / 'ConversionVerification.json').write_text(json.dumps(report, indent=2))

# Icon render from the round-tripped FBX scene; helpers hidden, materials rebuilt from source definitions.
manifest = json.loads((OUTPUT / 'UnityMaterials.json').read_text())
hidden = {row['index'] for row in manifest if row['hidden']}
render_materials = {}
for obj in bpy.context.scene.objects:
    if obj.type != 'MESH':
        continue
    obj.hide_render = int(obj['EaWSourceMeshIndex']) in hidden
    obj.hide_set(obj.hide_render)
    if obj.hide_render:
        continue
    obj.data.materials.clear()
    for slot in audit['meshes'][int(obj['EaWSourceMeshIndex'])]['materials']:
        obj.data.materials.append(blender_worker.make_material(spec, audit['pieceId'], int(obj['EaWSourceMeshIndex']), slot, render_materials))
    for material in obj.data.materials:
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
camera_data = bpy.data.cameras.new('SkiprayBlastboatIconCamera')
camera = bpy.data.objects.new('SkiprayBlastboatIconCamera', camera_data)
scene.collection.objects.link(camera)
extent = max(hi - lo)
camera.location = center + Vector((12, -16, 11)).normalized() * extent * 3
camera_data.clip_end = extent * 10
camera.rotation_euler = (center - camera.location).to_track_quat('-Z', 'Y').to_euler()
camera_data.type = 'ORTHO'
bpy.context.view_layer.update()
projected = [camera.matrix_world.inverted() @ p for p in points]
spans = [(min(p[i] for p in projected), max(p[i] for p in projected)) for i in range(2)]
camera_data.ortho_scale = max(high - low for low, high in spans) * 1.08
camera.location += camera.matrix_world.to_3x3() @ Vector((sum(spans[0]) / 2, sum(spans[1]) / 2, 0))
scene.camera = camera
for name, location, energy, size in [('Key', (0, -5, 12), 1800, 8), ('Fill', (-8, 0, 6), 1200, 8), ('Rim', (4, 8, 8), 2200, 6)]:
    data = bpy.data.lights.new(name, 'AREA'); data.energy = energy * 1.5 * (extent / 4) ** 2; data.size = size * extent / 4
    obj = bpy.data.objects.new(name, data); scene.collection.objects.link(obj)
    obj.location = center + Vector(location) * extent / 4
    obj.rotation_euler = (center - obj.location).to_track_quat('-Z', 'Y').to_euler()
scene.world.color = (0.2, 0.2, 0.2)
scene.render.engine = 'BLENDER_EEVEE'
scene.eevee.use_gtao = True
scene.eevee.taa_render_samples = 128
scene.render.resolution_x = 512; scene.render.resolution_y = 512; scene.render.resolution_percentage = 100
scene.render.film_transparent = True
scene.render.image_settings.file_format = 'PNG'; scene.render.image_settings.color_mode = 'RGBA'
scene.view_settings.view_transform = 'Standard'; scene.view_settings.look = 'Medium High Contrast'
scene.render.filepath = str(OUTPUT / 'SkiprayBlastboatIcon.png')
bpy.ops.render.render(write_still=True)
bounds = {'min': list(lo), 'max': list(hi), 'size': list(hi - lo)}
(OUTPUT / 'Bounds.json').write_text(json.dumps(bounds, indent=2))
(EVIDENCE / 'Bounds.json').write_text(json.dumps(bounds, indent=2))
print('SKIPRAY_CONVERSION_COMPLETE', json.dumps({'bones': report['bones'], 'meshes': report['meshes'],
    'triangles': report['triangles'], 'repairs': report['repairs'], 'bounds': list(hi - lo)}))
