"""Merge the Interceptor IV hull and its three weapon parts into one verified FBX.

Run from the repository root after Prepare.py:
  blender.exe -b --python Tools/Blender/InterceptorIV/Convert.py -- <work folder>
Parts sit at their source attachment bones (HP00_F_Bone, HP00_B-L_Bone, HP00_B-R_Bone). Damage decals (*_Blast), shadow
volume and collision meshes are left out. Mount bones become empties. Writes <work>/InterceptorIV.{blend,fbx} and Report.json.
"""
import json
import sys
from pathlib import Path

import bpy
from mathutils import Matrix, Vector

WORK = Path(sys.argv[sys.argv.index('--') + 1]).resolve()
AUDIT = json.loads((WORK / 'Audit.json').read_text(encoding='utf-8'))
ATTACH = {'Front': 'HP00_F_Bone', 'Left': 'HP00_B-L_Bone', 'Right': 'HP00_B-R_Bone'}
# Source mesh -> name, material.
KEEP = {('Hull', 'brokenship'): ('Hull', 'InterceptorIV_Hull'), ('Hull', 'grates'): ('Grates', 'InterceptorIV_Girders'),
        ('Hull', 'window'): ('Window', 'InterceptorIV_Window'), ('Front', 'HP00_F_Bone'): ('MissileBattery', 'InterceptorIV_Hull'),
        ('Left', 'HP00_B-L_Bone'): ('TurbolaserLeft', 'InterceptorIV_Hull'),
        ('Right', 'HP00_B-R_Bone'): ('TurbolaserRight', 'InterceptorIV_Hull')}
MOUNTS = ['FP_F-R_00', 'FP_F-L_00', 'FP_B-L_00', 'FP_B-L_01', 'FP_B-R_00', 'FP_B-R_01', 'HP00_F_Bone', 'HP00_B-L_Bone',
          'HP00_B-R_Bone', 'engines', 'pe_interceptorengine']
NOZZLES = 'Pe_pirateglow'


def Worlds(bones):
    worlds = []
    for bone in bones:
        m = bone['matrix']
        local = Matrix((m[0:4], m[4:8], m[8:12], (0, 0, 0, 1)))
        worlds.append(local if bone['parent_index'] == 0xffffffff else worlds[bone['parent_index']] @ local)
    return worlds


def Triangles(obj):
    obj.data.calc_loop_triangles()
    uv = obj.data.uv_layers.active.data
    return sorted(tuple(sorted(tuple(round(c, 2) for c in obj.matrix_world @ obj.data.vertices[v].co) +
                               tuple(round(c, 4) for c in uv[l].uv) for v, l in zip(t.vertices, t.loops)))
                  for t in obj.data.loop_triangles)


assert bpy.app.version_string == '3.6.23'
bpy.ops.wm.read_factory_settings(use_empty=True)
import addon_utils
addon_utils.enable('io_alamo_tools')
target = bpy.data.scenes.new('InterceptorIV')
materials = {name: bpy.data.materials.new(name) for name in sorted({m for _, m in KEEP.values()})}
hull_bones = AUDIT['models']['Hull']['bones']
hull_worlds = Worlds(hull_bones)
origin = {part: hull_worlds[next(i for i, b in enumerate(hull_bones) if b['name'] == bone)] for part, bone in ATTACH.items()}
origin['Hull'] = Matrix.Identity(4)
report = dict(meshes={}, mounts={})
built = []
for part, model in AUDIT['models'].items():
    scene = bpy.data.scenes.new(part)
    bpy.context.window.scene = scene
    bpy.ops.import_mesh.alo(filepath=model['file'], importAnimations=False)
    bpy.context.view_layer.update()
    worlds = Worlds(model['bones'])
    for index, mesh in enumerate(model['meshes']):
        if (part, mesh['name']) not in KEEP:
            continue
        name, material = KEEP[part, mesh['name']]
        source = next(o for o in scene.objects if o.type == 'MESH' and o.name.split('.')[0] == mesh['name'])
        assert len(source.data.polygons) == mesh['materials'][0]['triangleCount'], mesh['name']
        bone = worlds[next(c['bone'] for c in model['connections'] if c['mesh'] == index)]
        # The importer places vertices through CHILD_OF; the binary bone matrix must agree with it.
        assert (source.matrix_world.translation - bone.translation).length < 0.001, (mesh['name'], source.matrix_world, bone)
        data = source.data.copy()
        data.transform(origin[part] @ source.matrix_world)
        data.name = name
        data.materials.clear()
        data.materials.append(materials[material])
        built.append((name, data))
        points = [v.co for v in data.vertices]
        report['meshes'][name] = dict(source=mesh['name'], part=part, triangles=len(data.polygons), material=material,
                                      shader=mesh['materials'][0]['shader'],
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
    index = next(i for i, b in enumerate(hull_bones) if b['name'] == name)
    Mount('Mount_' + name, hull_worlds[index].translation)
front_bones = AUDIT['models']['Front']['bones']
for number, index in enumerate(i for i, b in enumerate(front_bones) if b['name'] == NOZZLES):
    Mount(f'Mount_Nozzle_{number + 1:02}', Worlds(front_bones)[index].translation)

for name, data in built:
    target.collection.objects.link(bpy.data.objects.new(name, data))
bpy.context.window.scene = target
bpy.context.view_layer.update()
bpy.ops.wm.save_as_mainfile(filepath=str(WORK / 'InterceptorIV.blend'))
fbx = str(WORK / 'InterceptorIV.fbx')
bpy.ops.export_scene.fbx(filepath=fbx, use_selection=False, object_types={'MESH', 'EMPTY'}, bake_anim=False,
                         axis_forward='-Z', axis_up='Y', apply_unit_scale=True, mesh_smooth_type='OFF', path_mode='STRIP')
validation = bpy.data.scenes.new('Validation')
bpy.context.window.scene = validation
bpy.ops.import_scene.fbx(filepath=fbx, use_anim=False)
bpy.context.view_layer.update()
for obj in [o for o in target.objects if o.type == 'MESH']:
    copy = next(o for o in validation.objects if o.type == 'MESH' and o.name.split('.')[0] == obj.name)
    a, b = Triangles(obj), Triangles(copy)
    assert len(a) == len(b), obj.name
    points = [min((obj.matrix_world @ v.co - copy.matrix_world @ w.co).length for w in copy.data.vertices) for v in obj.data.vertices]
    report['meshes'][obj.name]['roundTripError'] = max(points)
    assert max(points) < 0.001 and len(obj.data.uv_layers) == len(copy.data.uv_layers) == 1, obj.name
(WORK / 'Report.json').write_text(json.dumps(report, indent=1), encoding='utf-8')
print('CONVERT_OK', json.dumps(report))
