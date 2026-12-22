"""Convert the IPV-1 hull and its helper meshes into one verified FBX.

Run from the repository root after Prepare.py, in an own background Blender 3.6.23 process:
  blender.exe -b --python Tools/Blender/IPV1/Convert.py -- Temp/BlenderConversion/IPV1
All five source meshes stay in the .blend and the FBX; source bones become empties ("Bone_<index>_<name>").
Writes <work>/IPV1.{blend,fbx} and Report.json.
"""
import json
import sys
from pathlib import Path

import addon_utils
import bpy
from mathutils import Matrix, Vector

WORK = Path(sys.argv[sys.argv.index('--') + 1]).resolve()
AUDIT = json.loads((WORK / 'Audit.json').read_text(encoding='utf-8'))['model']
# Source mesh -> name in the FBX. The importer names the hull like the ship, which the FBX root already uses.
GEOMETRY = json.loads((WORK / 'Geometry.json').read_text(encoding='utf-8'))
NAMES = {'IPV1': 'Hull', 'Shadow': 'Shadow', 'Collision': 'Collision', 'shield': 'Shield', 'engines': 'EnginesCollision'}


def Worlds(bones):
    worlds = []
    for bone in bones:
        m = bone['matrix']
        local = Matrix((m[0:4], m[4:8], m[8:12], (0, 0, 0, 1)))
        worlds.append(local if bone['parent_index'] == 0xffffffff else worlds[bone['parent_index']] @ local)
    return worlds


def Triangles(obj):
    """Every triangle as (corner position, corner uv) with a rotation-independent start corner."""
    obj.data.calc_loop_triangles()
    uv = obj.data.uv_layers.active.data if obj.data.uv_layers else None
    return [[(tuple(obj.matrix_world @ obj.data.vertices[v].co), tuple(uv[l].uv) if uv else (0, 0))
             for v, l in zip(t.vertices, t.loops)] for t in obj.data.loop_triangles]


def RestoreNormals(data):
    """Write the source file's own vertex normals; the importer welds the hull and smooths every edge."""
    normals = [None] * len(data.loops)
    for polygon in data.polygons:
        corners = GEOMETRY['triangles'][polygon.index * 3:polygon.index * 3 + 3]
        for loop in polygon.loop_indices:
            position = data.vertices[data.loops[loop].vertex_index].co
            corner = min(corners, key=lambda c: (Vector(GEOMETRY['positions'][c]) - position).length)
            assert (Vector(GEOMETRY['positions'][corner]) - position).length < 0.001, polygon.index
            normals[loop] = GEOMETRY['normals'][corner]
    data.use_auto_smooth = True
    data.normals_split_custom_set(normals)


assert bpy.app.version_string == '3.6.23'
bpy.ops.wm.read_factory_settings(use_empty=True)
addon_utils.enable('io_alamo_tools')
source_scene = bpy.data.scenes.new('Source')
bpy.context.window.scene = source_scene
bpy.ops.import_mesh.alo(filepath=AUDIT['file'], importAnimations=False)
bpy.context.view_layer.update()
worlds = Worlds(AUDIT['bones'])
target = bpy.data.scenes.new('IPV1')
report = dict(meshes={}, bones={})
for index, mesh in enumerate(AUDIT['meshes']):
    source = next(o for o in source_scene.objects if o.type == 'MESH' and o.name.split('.')[0] == mesh['name'])
    # The importer welds vertices, which drops zero-width faces of the shadow volume; nothing uses that mesh.
    assert len(source.data.polygons) == mesh['materials'][0]['triangleCount'] or mesh['name'] == 'Shadow', mesh['name']
    bone = worlds[next(c['bone'] for c in AUDIT['connections'] if c['mesh'] == index)]
    # The importer places vertices through CHILD_OF; the binary bone matrix must agree with it.
    assert (source.matrix_world.translation - bone.translation).length < 0.001, (mesh['name'], source.matrix_world, bone)
    name = NAMES[mesh['name']]
    data = source.data.copy()
    data.transform(source.matrix_world)
    data.name = name
    if name == 'Hull':
        RestoreNormals(data)
    data.materials.clear()
    data.materials.append(bpy.data.materials.new('IPV1_' + name))
    obj = bpy.data.objects.new(name, data)
    obj['EaWShader'] = mesh['materials'][0]['shader']
    obj['EaWHelper'] = name != 'Hull'
    target.collection.objects.link(obj)
    points = [v.co for v in data.vertices]
    report['meshes'][name] = dict(source=mesh['name'], shader=mesh['materials'][0]['shader'], triangles=len(data.polygons),
                                  sourceTriangles=mesh['materials'][0]['triangleCount'], customNormals=data.has_custom_normals,
                                  helper=name != 'Hull', min=[min(p[i] for p in points) for i in range(3)],
                                  max=[max(p[i] for p in points) for i in range(3)])
for index, bone in enumerate(AUDIT['bones']):
    empty = bpy.data.objects.new(f"Bone_{index:02}_{bone['name'].replace(' ', '_')}", None)
    empty.location = worlds[index].translation
    target.collection.objects.link(empty)
    report['bones'][empty.name] = list(empty.location)
bpy.context.window.scene = target
for obj in list(source_scene.objects):
    bpy.data.objects.remove(obj, do_unlink=True)
bpy.data.scenes.remove(source_scene)
for obj in target.objects:
    obj.name = obj.name.split('.')[0]
for scene in [s for s in bpy.data.scenes if s != target]:
    bpy.data.scenes.remove(scene)
bpy.context.view_layer.update()
bpy.ops.wm.save_as_mainfile(filepath=str(WORK / 'IPV1.blend'))
fbx = str(WORK / 'IPV1.fbx')
bpy.ops.export_scene.fbx(filepath=fbx, use_selection=False, object_types={'MESH', 'EMPTY'}, bake_anim=False, use_custom_props=True,
                         axis_forward='-Z', axis_up='Y', apply_unit_scale=True, mesh_smooth_type='OFF', path_mode='STRIP')
validation = bpy.data.scenes.new('Validation')
bpy.context.window.scene = validation
bpy.ops.import_scene.fbx(filepath=fbx, use_anim=False)
bpy.context.view_layer.update()
copies = {o.name.rsplit('.', 1)[0]: o for o in validation.objects}
for obj in target.objects:
    copy = copies[obj.name]
    if obj.type == 'EMPTY':
        error = (obj.matrix_world.translation - copy.matrix_world.translation).length
        assert error < 0.001, obj.name
        report['boneError'] = max(report.get('boneError', 0), error)
        continue
    a, b = Triangles(obj), Triangles(copy)
    assert len(a) == len(b), obj.name
    position = uv = 0
    if obj.name == 'Hull':
        for mesh in (obj.data, copy.data):
            mesh.calc_normals_split()
        turn = copy.matrix_world.to_3x3().normalized()
        report['normalError'] = max((x.normal - (turn @ y.normal).normalized()).length for x, y in zip(obj.data.loops, copy.data.loops))
        assert report['normalError'] < 0.01, report['normalError']
    for one, two in zip(a, b):
        for (p, s), (q, t) in zip(one, two):
            position = max(position, max(abs(x - y) for x, y in zip(p, q)))
            uv = max(uv, max(abs(x - y) for x, y in zip(s, t)))
    report['meshes'][obj.name].update(positionError=position, uvError=uv)
    assert position < 0.001 and uv < 0.0001, (obj.name, position, uv)
(WORK / 'Report.json').write_text(json.dumps(report, indent=1), encoding='utf-8')
print('CONVERT_OK', json.dumps(report, indent=1))
