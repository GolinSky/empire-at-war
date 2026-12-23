"""Build the Aggressor meshes from Geometry.json, export the FBX and check the round trip.

Run in its own background process (Blender 3.6.23):
  blender.exe -b --factory-startup --python Tools/Blender/Aggressor/Convert.py -- <work folder>
Writes <work>/Aggressor.blend, <work>/Aggressor.fbx and <work>/Conversion.json. The ALO geometry is read directly, so
the ALAMO add-on is not needed; source normals become custom split normals. V is flipped to Blender's bottom-up UVs.
"""
import json
import math
import sys
from pathlib import Path
import bpy
from mathutils import Vector

WORK = Path(sys.argv[sys.argv.index('--') + 1])
TOLERANCE = 0.001


def corners(obj):
    mesh = obj.data
    mesh.calc_loop_triangles()
    mesh.calc_normals_split()
    uv = mesh.uv_layers.active.data
    normal_matrix = obj.matrix_world.to_3x3().inverted().transposed()
    return [[(obj.matrix_world @ mesh.vertices[mesh.loops[i].vertex_index].co, uv[i].uv.copy(),
              (normal_matrix @ mesh.loops[i].normal).normalized()) for i in triangle.loops]
            for triangle in mesh.loop_triangles]


def main():
    source = json.loads((WORK / 'Geometry.json').read_text(encoding='utf-8'))
    bpy.ops.wm.read_factory_settings(use_empty=True)
    materials = {name: bpy.data.materials.new('Aggressor_' + name) for name in ('Hull', 'Lights')}
    root = bpy.data.objects.new('Aggressor', None)
    bpy.context.scene.collection.objects.link(root)
    for name, triangles in source['meshes'].items():
        flat = [corner for triangle in triangles for corner in triangle]
        index, vertices, faces = {}, [], []
        for corner in flat:
            key = tuple(corner[:6])  # weld corners that share position and normal
            if key not in index:
                index[key] = len(vertices)
                vertices.append(corner[:3])
            faces.append(index[key])
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(vertices, [], [faces[i:i + 3] for i in range(0, len(faces), 3)])
        assert len(mesh.polygons) == len(triangles), name
        layer = mesh.uv_layers.new(name='UVMap')
        for loop, corner in zip(layer.data, flat):
            loop.uv = (corner[6], 1 - corner[7])
        mesh.materials.append(materials['Lights' if name == 'Lights' else 'Hull'])
        mesh.polygons.foreach_set('use_smooth', [True] * len(mesh.polygons))
        mesh.use_auto_smooth = True
        mesh.auto_smooth_angle = math.pi
        mesh.normals_split_custom_set([Vector(corner[3:6]).normalized() for corner in flat])
        obj = bpy.data.objects.new(name, mesh)
        obj.parent = root
        bpy.context.scene.collection.objects.link(obj)
    for name, position in source['sockets'].items():
        socket = bpy.data.objects.new(name, None)
        socket.location = position
        socket.parent = root
        bpy.context.scene.collection.objects.link(socket)
    bpy.context.view_layer.update()
    bpy.ops.wm.save_as_mainfile(filepath=str(WORK / 'Aggressor.blend'), copy=True)
    before = {o.name: corners(o) for o in bpy.data.objects if o.type == 'MESH'}
    fbx = str(WORK / 'Aggressor.fbx')
    bpy.ops.export_scene.fbx(filepath=fbx, object_types={'MESH', 'EMPTY'}, bake_anim=False, use_custom_props=False,
                             axis_forward='-Z', axis_up='Y', apply_unit_scale=True, path_mode='STRIP')

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=fbx, use_anim=False, automatic_bone_orientation=False)
    bpy.context.view_layer.update()
    position_error = uv_error = normal_error = 0.0
    for name, triangles in before.items():
        after = corners(bpy.data.objects[name])
        assert len(after) == len(triangles), name
        for a, b in zip(triangles, after):
            for (pa, ua, na), (pb, ub, nb) in zip(a, b):
                position_error = max(position_error, (pa - pb).length)
                uv_error = max(uv_error, (ua - ub).length)
                normal_error = max(normal_error, (na - nb).length)
    socket_error = max((bpy.data.objects[name].matrix_world.translation - Vector(position)).length
                       for name, position in source['sockets'].items())
    assert max(position_error, socket_error) < TOLERANCE and uv_error < 1e-5 and normal_error < 0.02, \
        (position_error, socket_error, uv_error, normal_error)
    report = dict(meshes={name: len(t) for name, t in before.items()}, position_error=position_error,
                  uv_error=uv_error, normal_error=normal_error, socket_error=socket_error)
    (WORK / 'Conversion.json').write_text(json.dumps(report, indent=1), encoding='utf-8')
    print('CONVERT_OK', json.dumps(report))


main()
