"""Build the Sundered Heart hull as one FBX mesh straight from the ALO vertex data. Run inside Blender 3.6.23:

  blender.exe -b --python-exit-code 3 --python Tools/Blender/SunderedHeart/Convert.py -- <work folder>

Reads <work>/Geometry.json (Prepare.py). Writes <work>/SunderedHeart.fbx, <work>/SunderedHeart.blend and
Tools/Blender/SunderedHeart/Mounts.json (source sockets and nozzles in final ship space). The mesh is baked at final
size and centered, so the Unity instance needs no scale.
"""
import json
import sys
from pathlib import Path

import addon_utils
import bpy
from mathutils import Matrix, Vector

WORK = Path(sys.argv[sys.argv.index('--') + 1])
MOUNTS = Path(__file__).resolve().parent / 'Mounts.json'
# Our Corellian Corvette is 15.8 units long; both vanilla models use Scale_Factor 0.5, so the same scale applies here.
CORVETTE_LENGTH = 15.8
NAME = 'SunderedHeart_Hull'
TOLERANCE = 1e-3


def bone_world(bones, index):
    row = bones[index]['matrix']
    local = Matrix((row[0:4], row[4:8], row[8:12], (0, 0, 0, 1)))
    parent = bones[index]['parent_index']
    return local if parent == 0xffffffff else bone_world(bones, parent) @ local


def bounds(points):
    return Vector([min(p[i] for p in points) for i in range(3)]), Vector([max(p[i] for p in points) for i in range(3)])


def unity(point):
    """Source axes (bow -Y, up +Z) to Unity ship space (bow +Z, up +Y)."""
    return [round(-point[0], 4), round(point[2], 4), round(-point[1], 4)]


assert bpy.app.version_string == '3.6.23'
bpy.ops.wm.read_factory_settings(use_empty=True)
data = json.loads((WORK / 'Geometry.json').read_text(encoding='utf-8'))
hero, corvette = data['hero'], data['corvette']

low, high = bounds(corvette['meshes'][0]['positions'])
scale = CORVETTE_LENGTH / (high.y - low.y)
positions, normals, uvs, faces, parts = [], [], [], [], {}
for mesh in hero['meshes']:
    world = bone_world(hero['bones'], mesh['bone'])
    first = len(positions)
    points = [world @ Vector(p) for p in mesh['positions']]
    positions += points
    normals += [(world.to_3x3() @ Vector(n)).normalized() for n in mesh['normals']]
    # The ALAMO importer's convention; with a repeating texture -v equals 1 - v.
    uvs += [(u, -v) for u, v in mesh['uvs']]
    triangles = [t for t in mesh['triangles']]
    faces += [tuple(first + v for v in triangles[i:i + 3]) for i in range(0, len(triangles), 3)]
    parts[mesh['name']] = points
low, high = bounds(positions)
to_ship = Matrix.Scale(scale, 4) @ Matrix.Translation(-(low + high) / 2)

mesh = bpy.data.meshes.new(NAME)
mesh.from_pydata([to_ship @ p for p in positions], [], faces)
layer = mesh.uv_layers.new(name='UVMap')
for loop in mesh.loops:
    layer.data[loop.index].uv = uvs[loop.vertex_index]
mesh.use_auto_smooth = True
mesh.normals_split_custom_set([normals[loop.vertex_index] for loop in mesh.loops])
mesh.materials.append(bpy.data.materials.new(NAME))
hull = bpy.data.objects.new(NAME, mesh)
bpy.context.scene.collection.objects.link(hull)
assert len(mesh.polygons) == len(faces) and not mesh.validate(), 'degenerate source faces'
flipped = sum(1 for p in mesh.polygons if p.area > 1e-9 and p.normal.dot(sum((normals[v] for v in p.vertices), Vector())) < 0)
print('faces against their normals', flipped, 'of', len(faces))
assert flipped < len(faces) * .02

# Cross-check positions and UVs against the ALAMO importer's own reading of the file.
addon_utils.enable('io_alamo_tools')
before = set(bpy.data.objects)
bpy.ops.import_mesh.alo(filepath=hero['file'], importAnimations=False)
bpy.context.view_layer.update()
imported = [o for o in bpy.data.objects if o not in before]
for part, points in parts.items():
    obj = next(o for o in imported if o.type == 'MESH' and o.name.split('.')[0] == part)
    a, b = bounds(points), bounds([obj.matrix_world @ v.co for v in obj.data.vertices])
    assert max((a[0] - b[0]).length, (a[1] - b[1]).length) < 0.01, (part, a, b)
    source = next(m for m in hero['meshes'] if m['name'] == part)
    own = {(round(u, 3), round(-v, 3)) for u, v in source['uvs']}
    theirs = {(round(d.uv[0], 3), round(d.uv[1], 3)) for d in obj.data.uv_layers.active.data}
    print('IMPORTER', part, 'uv missing', len(theirs - own), 'of', len(theirs))
    assert len(theirs - own) <= len(theirs) * .02, part
for obj in imported:
    bpy.data.objects.remove(obj, do_unlink=True)


def nozzles(points, triangles):
    """Rear-facing flat discs: connected groups of triangles that look straight back."""
    key = lambda p: (round(p.x, 2), round(p.y, 2), round(p.z, 2))
    groups = []
    for i in range(0, len(triangles), 3):
        a, b, c = (points[v] for v in triangles[i:i + 3])
        normal = (b - a).cross(c - a)
        if normal.length < 1e-6 or abs(normal.normalized().y) < .98:
            continue
        corners, merged = {key(a), key(b), key(c)}, dict(points=set(), area=0, facing=0)
        for group in [g for g in groups if g['points'] & corners]:
            groups.remove(group)
            merged['points'] |= group['points']; merged['area'] += group['area']; merged['facing'] += group['facing']
        merged['points'] |= corners; merged['area'] += normal.length / 2; merged['facing'] += normal.y / 2
        groups.append(merged)
    result = []
    for g in groups:
        first, last = bounds([Vector(p) for p in g['points']])
        if first.y < 60 or g['area'] < 20:
            continue
        result.append(dict(center=unity(to_ship @ ((first + last) / 2)), width=round((last.x - first.x) * scale, 3), height=round((last.z - first.z) * scale, 3),
                           area=round(g['area'] * scale * scale, 3), facing=round(g['facing'] / g['area'], 2)))
    return result


sockets = {b['name']: unity(to_ship @ bone_world(hero['bones'], i).translation) for i, b in enumerate(hero['bones'])}
MOUNTS.write_text(json.dumps(dict(unitsPerSourceUnit=scale, triangles=len(faces), size=[round((high - low)[axis] * scale, 4) for axis in (0, 2, 1)],
                                  corvetteCenter=unity(to_ship @ Vector((0, 0, 0))), sockets=sockets,
                                  nozzles={m['name']: nozzles(parts[m['name']], m['triangles']) for m in hero['meshes']}), indent=1), encoding='utf-8')
bpy.ops.wm.save_as_mainfile(filepath=str(WORK / 'SunderedHeart.blend'))
hull.select_set(True)
fbx = str(WORK / 'SunderedHeart.fbx')
bpy.ops.export_scene.fbx(filepath=fbx, use_selection=True, object_types={'MESH'}, bake_anim=False, mesh_smooth_type='OFF',
                         axis_forward='-Z', axis_up='Y', bake_space_transform=True, apply_unit_scale=True,
                         apply_scale_options='FBX_SCALE_ALL', path_mode='STRIP')
expected = bounds([v.co for v in mesh.vertices])
before = set(bpy.data.objects)
bpy.ops.import_scene.fbx(filepath=fbx, use_anim=False)
bpy.context.view_layer.update()
copy, = [o for o in bpy.data.objects if o not in before]
actual = bounds([copy.matrix_world @ v.co for v in copy.data.vertices])
error = max((a - b).length for a, b in zip(expected, actual))
assert len(copy.data.polygons) == len(faces) and error < TOLERANCE, error
print('CONVERT_OK triangles', len(faces), 'size', [round(v * scale, 3) for v in (high - low)], 'round trip error', error)
