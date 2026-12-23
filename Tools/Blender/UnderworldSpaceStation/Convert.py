"""Build one FBX per station level and per attached piece. Run inside Blender 3.6.23:

  blender.exe -b --python-exit-code 3 --python Tools/Blender/UnderworldSpaceStation/Convert.py -- <work folder>

Meshes are created from the audited binary geometry (Prepare.py), not through the ALAMO importer: it drops authored
normals and welds vertices. Every level is baked at final size around one shared origin (the middle of level 1), so
upgrades never move the station. Writes <work>/Fbx/*.fbx, <work>/Station.blend and Anchors.json beside this script.
"""
import json
import sys
from pathlib import Path

import bpy
from mathutils import Matrix, Vector

WORK = Path(sys.argv[sys.argv.index('--') + 1])
ANCHORS = Path(__file__).resolve().parent / 'Anchors.json'
# Widest X/Z extent of level 5 with its pieces; the size of the Rebel, Empire and Republic stations.
LEVEL_FIVE_WIDTH = 299.302856
NAME = 'UnderworldSpaceStation'
TOLERANCE = 2e-3

data = json.loads((WORK / 'Geometry.json').read_text(encoding='utf-8'))
(WORK / 'Fbx').mkdir(exist_ok=True)
for obj in list(bpy.data.objects):
    bpy.data.objects.remove(obj, do_unlink=True)


def bone(level, name):
    return Matrix(next(row['matrix'] for row in level['bones'] if row['name'].lower() == name.lower()))


def bounds(points):
    return (Vector([min(p[i] for p in points) for i in range(3)]), Vector([max(p[i] for p in points) for i in range(3)]))


def level_points(level):
    points = [Matrix(m['matrix']) @ Vector(p) for m in level['meshes'] for p in m['positions']]
    for piece in level['attachments']:
        attach = bone(level, piece['bone'])
        points += [attach @ Matrix(m['matrix']) @ Vector(p) for m in data['attachments'][piece['model']]['meshes'] for p in m['positions']]
    return points


low, high = bounds(level_points(data['levels'][4]))
scale = LEVEL_FIVE_WIDTH / max(high.x - low.x, high.y - low.y)
low, high = bounds(level_points(data['levels'][0]))
center = (low + high) / 2


def unity(point):
    """Source axes (front -Y, up +Z) to Unity (front +Z, up +Y)."""
    return [round(-point[0], 5), round(point[2], 5), round(-point[1], 5)]


def material(kind):
    name = f'{NAME}_{kind}'
    return bpy.data.materials.get(name) or bpy.data.materials.new(name)


def build(name, row, transform):
    """One mesh object with baked transform, source vertex normals and UVs. Degenerate source faces are dropped."""
    matrix = transform @ Matrix(row['matrix'])
    vertices = [matrix @ Vector(p) for p in row['positions']]
    faces, seen = [], set()
    for i in range(0, len(row['triangles']), 3):
        face = tuple(row['triangles'][i:i + 3])
        if len({tuple(row['positions'][k]) for k in face}) < 3 or frozenset(face) in seen:
            continue
        seen.add(frozenset(face))
        faces.append(face)
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices, [], faces)
    layer = mesh.uv_layers.new(name='UVMap')
    for loop in mesh.loops:
        u, v = row['uvs'][loop.vertex_index]
        layer.data[loop.index].uv = (u, 1.0 - v)
    mesh.materials.append(material(row['kind']))
    mesh.use_auto_smooth = True
    for polygon in mesh.polygons:
        polygon.use_smooth = True
    turn = matrix.to_3x3().inverted().transposed()
    mesh.normals_split_custom_set_from_vertices([(turn @ Vector(n)).normalized() for n in row['normals']])
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def export(file, objects):
    bpy.ops.object.select_all(action='DESELECT')
    for obj in objects:
        obj.select_set(True)
    path = str(WORK / 'Fbx' / (file + '.fbx'))
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'MESH'}, bake_anim=False,
                             mesh_smooth_type='OFF', axis_forward='-Z', axis_up='Y', bake_space_transform=True,
                             apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', path_mode='STRIP')
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=path, use_anim=False)
    bpy.context.view_layer.update()
    for copy in [o for o in bpy.data.objects if o not in before]:
        source = next(o for o in objects if o.name == copy.name.split('.')[0])
        assert len(copy.data.polygons) == len(source.data.polygons), copy.name
        first = bounds([source.matrix_world @ v.co for v in source.data.vertices])
        second = bounds([copy.matrix_world @ v.co for v in copy.data.vertices])
        error = max((first[i] - second[i]).length for i in range(2))
        assert error < TOLERANCE, (copy.name, error)
        bpy.data.objects.remove(copy, do_unlink=True)
    return {obj.name: len(obj.data.polygons) for obj in objects}


to_station = Matrix.Scale(scale, 4) @ Matrix.Translation(-center)
report = dict(unitsPerSourceUnit=scale, levels=[], attachments={})
for level in data['levels']:
    number = level['level']
    objects = [build(f'{NAME}Level{number}_{row["kind"]}', row, to_station) for row in level['meshes']]
    anchors = {}
    for row in level['bones']:
        name = row['name']
        wanted = name == 'Spawn_00' or (name[:2] in ('HP', 'FP') and not name.lower().endswith(('_coll', '_emitdamage', '_blast')))
        if wanted:
            anchors[name] = unity(to_station @ Matrix(row['matrix']).translation)
    pieces = []
    for piece in level['attachments']:
        rotation = bone(level, piece['bone']).to_3x3()
        assert max(abs(rotation[i][j] - (i == j)) for i in range(3) for j in range(3)) < 1e-3, piece
        pieces.append(dict(piece, bone=next(n for n in anchors if n.lower() == piece['bone'].lower())))
    report['levels'].append(dict(level=number, triangles=export(f'{NAME}Level{number}', objects), anchors=anchors, attachments=pieces))
for name, piece in data['attachments'].items():
    objects = [build(f'{name}_{row["kind"]}', row, Matrix.Scale(scale, 4)) for row in piece['meshes']]
    report['attachments'][name] = export(name, objects)
bpy.ops.wm.save_as_mainfile(filepath=str(WORK / 'Station.blend'))
ANCHORS.write_text(json.dumps(report, indent=1) + '\n', encoding='utf-8')
print(json.dumps({k: v for k, v in report.items() if k != 'levels'}))
for row in report['levels']:
    print(row['level'], row['triangles'], [p['model'] for p in row['attachments']])
