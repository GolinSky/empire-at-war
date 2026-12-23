"""Run with owned Blender 3.6 --background --factory-startup after Prepare.py:
blender.exe --background --factory-startup --python-exit-code 3 --python export_hero.py -- <BosskHoundsTooth|IG88IG2000>"""
import json
import sys
from pathlib import Path
import bpy
from mathutils import Vector
from mathutils.kdtree import KDTree

STEM = sys.argv[sys.argv.index('--') + 1]
ROOT = Path(__file__).resolve().parents[3]
OUTPUT = ROOT / 'Temp/SquadronImport' / STEM / 'Output'
sys.path.insert(0, str(ROOT / 'Tools/AloImport'))
sys.path.insert(0, str(Path.home() / 'AppData/Local/AI-Tools/Blender/Blender-ALAMO-Plugin'))
import blender_worker
from fidelity import compare_triangles

NOT_SHOWN = {row['index'] for row in json.loads((OUTPUT / 'UnityMaterials.json').read_text()) if row['hidden']}

def Compare(expected, actual, mesh, spec):
    # Blender's compressed custom-normal representation introduces small angular
    # error on the hull. Preserve exact topology/UV limits and measure it.
    checks = []
    # Meshes the prefab drops (helpers, the LOD1 hull copy, flash planes) are not held to the visible-normal limit.
    helper = all(slot['shader'] in blender_worker.HELPER_SHADERS for slot in mesh['materials']) or mesh['index'] in NOT_SHOWN
    for slot, wanted, got in zip(mesh['materials'], expected, actual):
        policy = blender_worker.resolve_material_policy(spec['recipe'], mesh['pieceId'], mesh['index'], slot)
        size = max([max(spec['textures'][t['source'].casefold()]['size']) for t in policy['textures']]+[1])
        result = compare_triangles(wanted, got, size, True)
        error = 0
        if not helper:
            tree = KDTree(len(wanted))
            for index, corner in enumerate(wanted): tree.insert(corner[:3], index)
            tree.balance()
            for corner_index, corner in enumerate(got):
                triangle = got[corner_index//3*3:corner_index//3*3+3]
                if (Vector(triangle[1][:3])-Vector(triangle[0][:3])).cross(Vector(triangle[2][:3])-Vector(triangle[0][:3])).length <= 1e-10:
                    continue
                matches = [wanted[index] for _, index, _ in tree.find_range(corner[:3], .001)
                    if max(abs(wanted[index][i]-corner[i]) for i in (3,4))*size < .025]
                error = max(error, min((Vector(match[5:])-Vector(corner[5:])).length for match in matches))
            if error > .005: raise ValueError('Visible normal error exceeds .005 at mesh '+str(mesh['index'])+': '+str(error))
        checks.append({'slot': slot['slot'], **result, 'maxNormalVectorError': error,
            'normalTolerance': .005, 'helperNormalsExcluded': helper})
    return {'slots': checks}

blender_worker.compare = Compare

bpy.ops.preferences.addon_enable(module='io_alamo_tools')
bpy.ops.preferences.addon_enable(module='io_scene_fbx')
spec = json.loads((OUTPUT / 'Spec.json').read_text())
audit = json.loads((OUTPUT / 'SourceAudit.json').read_text())
report = blender_worker.convert_piece(spec, audit)
(ROOT / 'Tools/Blender/UnderworldHeroFighters/Evidence' / (STEM + 'ConversionVerification.json')).write_text(json.dumps(report, indent=2))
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
                if material.get('EaWShader') == 'MeshAdditive.fx':
                    nodes, links = material.node_tree.nodes, material.node_tree.links
                    texture = next(node for node in nodes if node.type == 'TEX_IMAGE')
                    output = next(node for node in nodes if node.type == 'OUTPUT_MATERIAL')
                    transparent = nodes.new('ShaderNodeBsdfTransparent')
                    emission = nodes.new('ShaderNodeEmission')
                    mix = nodes.new('ShaderNodeMixShader')
                    intensity = nodes.new('ShaderNodeRGBToBW')
                    links.new(texture.outputs['Color'], emission.inputs['Color'])
                    links.new(texture.outputs['Color'], intensity.inputs['Color'])
                    links.new(intensity.outputs['Val'], mix.inputs[0])
                    links.new(transparent.outputs[0], mix.inputs[1])
                    links.new(emission.outputs[0], mix.inputs[2])
                    links.new(mix.outputs[0], output.inputs['Surface'])
                    continue
                material.blend_method = 'OPAQUE'
                for node in material.node_tree.nodes:
                    if node.type == 'BSDF_PRINCIPLED':
                        for link in list(node.inputs['Alpha'].links): material.node_tree.links.remove(link)
                        node.inputs['Alpha'].default_value = 1

points = [obj.matrix_world @ vertex.co for obj in bpy.context.scene.objects
    if obj.type == 'MESH' and not obj.hide_render for vertex in obj.data.vertices]
lo = Vector(tuple(min(p[i] for p in points) for i in range(3)))
hi = Vector(tuple(max(p[i] for p in points) for i in range(3)))
center = (lo + hi) / 2
span = max(hi - lo)
# The guns sit ahead of the center: their side of the Y axis is the bow.
muzzles = [bone['matrix'] for bone in audit['bones'] if bone['name'].startswith('MuzzleA_')]
bow = 1 if sum(m[7] for m in muzzles) / len(muzzles) > center.y else -1
scene = bpy.context.scene
camera_data = bpy.data.cameras.new(STEM + 'IconCamera')
camera = bpy.data.objects.new(STEM + 'IconCamera', camera_data)
scene.collection.objects.link(camera)
camera.location = center + Vector((0.55, bow, 0.35)) * span * 2
camera.rotation_euler = (center - camera.location).to_track_quat('-Z', 'Y').to_euler()
camera_data.type = 'ORTHO'
# Frame the craft's own silhouette: project every hull vertex into the camera plane.
bpy.context.view_layer.update()
view = camera.matrix_world.inverted()
seen = [view @ point for point in points]
left, right = min(p.x for p in seen), max(p.x for p in seen)
bottom, top = min(p.y for p in seen), max(p.y for p in seen)
camera.location += camera.matrix_world.to_3x3() @ Vector(((left + right) / 2, (bottom + top) / 2, 0))
camera_data.ortho_scale = max(right - left, top - bottom) * 1.08
camera_data.clip_end = span * 10
scene.camera = camera
# The StarViper rig (a 40-unit craft) scaled to this craft's size.
ratio = span / 40
for name, location, energy, size in [('Key', (10, 45 * bow, 35), 60000, 20), ('Fill', (-40, 30 * bow, 5), 30000, 20), ('Rim', (30, -35 * bow, 30), 30000, 15)]:
    data = bpy.data.lights.new(name, 'AREA'); data.energy = energy * ratio * ratio; data.size = size * ratio
    obj = bpy.data.objects.new(name, data); scene.collection.objects.link(obj)
    obj.location = center + Vector(location) * ratio
    obj.rotation_euler = (center - obj.location).to_track_quat('-Z', 'Y').to_euler()
scene.world.color = (0.35, 0.35, 0.35)
scene.render.engine = 'BLENDER_EEVEE'
scene.eevee.use_gtao = True
scene.eevee.taa_render_samples = 128
scene.render.resolution_x = 512; scene.render.resolution_y = 512; scene.render.resolution_percentage = 100
scene.render.film_transparent = True
scene.render.image_settings.file_format = 'PNG'; scene.render.image_settings.color_mode = 'RGBA'
scene.view_settings.view_transform = 'Standard'; scene.view_settings.look = 'Medium High Contrast'
scene.render.filepath = str(OUTPUT / (STEM + 'Icon.png'))
bpy.ops.render.render(write_still=True)
(OUTPUT / 'Bounds.json').write_text(json.dumps({'min': list(lo), 'max': list(hi), 'size': list(hi - lo), 'bow': bow}, indent=2))
print('HERO_CONVERSION_COMPLETE', json.dumps({'stem': STEM, 'bones': report['bones'], 'meshes': report['meshes'], 'bounds': list(hi - lo), 'bow': bow}))
