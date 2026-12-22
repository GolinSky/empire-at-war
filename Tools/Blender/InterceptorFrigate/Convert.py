"""Merge the Pirate Interceptor Frigate hull and its three weapon parts into one verified FBX.

Run from the repository root after Prepare.py, in its own background Blender (the shared MCP instance stays untouched):
  %LOCALAPPDATA%/AI-Tools/Blender/blender-3.6.23-windows-x64/blender.exe -b --python Tools/Blender/InterceptorFrigate/Convert.py
Parts sit at their source attachment bones (HP00_F_Bone, HP00_B-L_Bone, HP00_B-R_Bone). Helpers (damage decals, shadow
volume, collision) stay in the .blend and FBX with EaWHidden; game prefabs drop them. Mount bones become empties.
Writes Temp/BlenderConversion/InterceptorFrigate/InterceptorFrigate.{blend,fbx} and Evidence/Conversion.json.
"""
import json
import math
import sys
from pathlib import Path

import bpy
from mathutils import Matrix, Vector

NAME = 'InterceptorFrigate'
WORK = Path('Temp/BlenderConversion/InterceptorFrigate').resolve()
AUDIT = json.loads((WORK / 'Audit.json').read_text(encoding='utf-8'))
ATTACH = {'Front': 'HP00_F_Bone', 'Left': 'HP00_B-L_Bone', 'Right': 'HP00_B-R_Bone'}
# (part, source mesh) -> object name, material, hidden helper.
KEEP = {('Hull', 'brokenship'): ('Hull', NAME + '_Hull', False), ('Hull', 'grates'): ('Grates', NAME + '_Girders', False),
        ('Hull', 'window'): ('Window', NAME + '_Window', False),
        ('Front', 'HP00_F_Bone'): ('TorpedoLauncher', NAME + '_Hull', False),
        ('Left', 'HP00_B-L_Bone'): ('TurbolaserLeft', NAME + '_Hull', False),
        ('Right', 'HP00_B-R_Bone'): ('TurbolaserRight', NAME + '_Hull', False),
        ('Hull', 'HP_F_Blast'): ('BlastFront', NAME + '_Helper', True), ('Hull', 'HP_B-L_Blast'): ('BlastLeft', NAME + '_Helper', True),
        ('Hull', 'HP_B-R_Blast'): ('BlastRight', NAME + '_Helper', True), ('Hull', 'shadow'): ('Shadow', NAME + '_Helper', True),
        ('Hull', 'Collision'): ('Collision', NAME + '_Helper', True)}
MOUNTS = ['FP_F-R_00', 'FP_F-L_00', 'FP_B-L_00', 'FP_B-L_01', 'FP_B-R_00', 'FP_B-R_01', 'HP00_F_Bone', 'HP00_B-L_Bone', 'HP00_B-R_Bone']
NOZZLES = 'Pe_pirateglow'


def Worlds(bones):
    worlds = []
    for bone in bones:
        m = bone['matrix']
        local = Matrix((m[0:4], m[4:8], m[8:12], (0, 0, 0, 1)))
        worlds.append(local if bone['parent_index'] == 0xffffffff else worlds[bone['parent_index']] @ local)
    return worlds


assert bpy.app.version_string == '3.6.23'
bpy.ops.wm.read_factory_settings(use_empty=True)
import addon_utils
addon_utils.enable('io_alamo_tools')
target = bpy.data.scenes.new(NAME)
materials = {name: bpy.data.materials.new(name) for name in sorted({m for _, m, _ in KEEP.values()})}
hull_bones = AUDIT['models']['Hull']['bones']
hull_worlds = Worlds(hull_bones)
origin = {part: hull_worlds[next(i for i, b in enumerate(hull_bones) if b['name'] == bone)] for part, bone in ATTACH.items()}
origin['Hull'] = Matrix.Identity(4)
report = dict(meshes={}, mounts={}, normals={})
built = []
for part, model in AUDIT['models'].items():
    scene = bpy.data.scenes.new(part)
    bpy.context.window.scene = scene
    bpy.ops.import_mesh.alo(filepath=str((WORK / 'Source' / Path(model['member']).name)), importAnimations=False)
    bpy.context.view_layer.update()
    worlds = Worlds(model['bones'])
    for index, mesh in enumerate(model['meshes']):
        if (part, mesh['name']) not in KEEP:
            continue
        name, material, hidden = KEEP[part, mesh['name']]
        # ALAMO's shadow cleanup can drop the shadow volume; it is a helper, so a miss is only recorded.
        source = next((o for o in scene.objects if o.type == 'MESH' and o.name.split('.')[0] == mesh['name']), None)
        if source is None:
            assert hidden, mesh['name']
            report['meshes'][name] = dict(source=mesh['name'], part=part, missing=True)
            continue
        assert hidden or len(source.data.polygons) == mesh['materials'][0]['triangleCount'], mesh['name']
        bone = worlds[next(c['bone_index'] for c in model['connections'] if c['object_index'] == mesh['object_index'])]
        assert max(abs(a - b) for r, s in zip(source.matrix_world, bone) for a, b in zip(r, s)) < 0.001, \
            (mesh['name'], source.matrix_world, bone)
        data = source.data.copy()
        data.transform(origin[part] @ source.matrix_world)
        data.name = name
        data.materials.clear()
        data.materials.append(materials[material])
        for polygon in data.polygons:
            polygon.material_index = 0
        built.append((name, data, hidden, mesh['materials'][0]['shader']))
        points = [v.co for v in data.vertices]
        report['meshes'][name] = dict(source=mesh['name'], part=part, hidden=hidden, triangles=len(data.polygons), vertices=len(points),
                                      sourceTriangles=mesh['materials'][0]['triangleCount'], material=material,
                                      shader=mesh['materials'][0]['shader'], uvLayers=len(data.uv_layers), smooth=sum(p.use_smooth for p in data.polygons),
                                      customNormals=data.has_custom_normals,
                                      min=[min(p[i] for p in points) for i in range(3)], max=[max(p[i] for p in points) for i in range(3)])
    # ALAMO's shadow cleanup walks every object in the file: clear this model before the next import.
    bpy.context.window.scene = target
    for obj in list(scene.objects):
        bpy.data.objects.remove(obj, do_unlink=True)
    bpy.data.scenes.remove(scene)


def Mount(name, position):
    empty = bpy.data.objects.new(name, None)
    empty.location = position
    target.collection.objects.link(empty)
    report['mounts'][name] = list(position)


for name in MOUNTS:
    Mount('Mount_' + name, hull_worlds[next(i for i, b in enumerate(hull_bones) if b['name'] == name)].translation)
for number, index in enumerate(i for i, b in enumerate(hull_bones) if b['name'] == NOZZLES):
    Mount(f'Mount_Nozzle_{number + 1:02}', hull_worlds[index].translation)
for name, data, hidden, shader in built:
    obj = bpy.data.objects.new(name, data)
    obj['EaWHidden'], obj['EaWShader'] = hidden, shader
    target.collection.objects.link(obj)
bpy.context.window.scene = target
bpy.context.view_layer.update()
visible = [m for m in report['meshes'].values() if not m.get('hidden', True)]
low, high = [min(m['min'][i] for m in visible) for i in range(3)], [max(m['max'][i] for m in visible) for i in range(3)]
report['visible'] = dict(triangles=sum(m['triangles'] for m in visible), size=[b - a for a, b in zip(low, high)], min=low, max=high)
bpy.ops.wm.save_as_mainfile(filepath=str(WORK / (NAME + '.blend')))
fbx = str(WORK / (NAME + '.fbx'))
bpy.ops.export_scene.fbx(filepath=fbx, use_selection=False, object_types={'MESH', 'EMPTY'}, bake_anim=False, use_custom_props=True,
                         axis_forward='-Z', axis_up='Y', apply_unit_scale=True, mesh_smooth_type='OFF', path_mode='STRIP')
validation = bpy.data.scenes.new('Validation')
bpy.context.window.scene = validation
bpy.ops.import_scene.fbx(filepath=fbx, use_anim=False, use_custom_props=True)
bpy.context.view_layer.update()


def Corners(obj):
    """Per triangle corner position and UV, in source polygon order."""
    uv = obj.data.uv_layers.active.data if obj.data.uv_layers else None
    return [(obj.matrix_world @ obj.data.vertices[obj.data.loops[l].vertex_index].co, Vector(uv[l].uv) if uv else Vector((0, 0)))
            for p in obj.data.polygons for l in p.loop_indices]


report['roundTrip'] = dict(position=0, uv=0, mount=0)
for obj in list(target.objects):
    copy = next(o for o in validation.objects if o.name.split('.')[0] == obj.name)
    if obj.type == 'EMPTY':
        report['roundTrip']['mount'] = max(report['roundTrip']['mount'], (obj.matrix_world.translation - copy.matrix_world.translation).length)
        continue
    a, b = Corners(obj), Corners(copy)
    assert len(a) == len(b), obj.name
    report['roundTrip']['position'] = max(report['roundTrip']['position'], max((p - q).length for (p, _), (q, _) in zip(a, b)))
    report['roundTrip']['uv'] = max(report['roundTrip']['uv'], max((s - t).length for (_, s), (_, t) in zip(a, b)))
assert report['roundTrip']['position'] < 0.001 and report['roundTrip']['mount'] < 0.001 and report['roundTrip']['uv'] < 0.0001, report['roundTrip']
Path('Tools/Blender/InterceptorFrigate/Evidence/Conversion.json').write_text(json.dumps(report, indent=1), encoding='utf-8')
print('CONVERT_OK', json.dumps(report['visible']), report['roundTrip'])

# Preview of the assembled source: pieces must sit on the hull.
bpy.context.window.scene = target
target.render.engine = 'BLENDER_WORKBENCH'
target.display.shading.light = 'STUDIO'
target.display.shading.color_type = 'OBJECT'
colors = {'TorpedoLauncher': (1, .2, .1, 1), 'TurbolaserLeft': (.1, .6, 1, 1), 'TurbolaserRight': (.1, 1, .3, 1), 'Grates': (1, 1, .1, 1), 'Window': (1, 0, 1, 1)}
for obj in target.objects:
    obj.hide_render = obj.get('EaWHidden', False)
    if obj.type == 'MESH':
        obj.color = colors.get(obj.name, (.6, .6, .6, 1))
camera = bpy.data.objects.new('PreviewCamera', bpy.data.cameras.new('PreviewCamera'))
target.collection.objects.link(camera)
target.camera = camera
camera.data.type, camera.data.ortho_scale, camera.data.clip_end = 'ORTHO', max(report['visible']['size']) * 1.15, 10000
target.render.resolution_x, target.render.resolution_y = 900, 600
center = Vector([(a + b) / 2 for a, b in zip(low, high)])
for label, direction in dict(Bow=(-.8, -1, .6), Stern=(1, 1, .5), Top=(0, -.001, 1), Side=(1, 0, 0)).items():
    offset = Vector(direction).normalized() * 2000
    camera.location = center + offset
    camera.rotation_euler = (-offset).to_track_quat('-Z', 'Y').to_euler()
    target.render.filepath = str(WORK / f'Preview_{label}.png')
    bpy.ops.render.render(write_still=True)
