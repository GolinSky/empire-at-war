"""Assemble one Awakening of the Rebellion capital from Specs.json into a centered FBX. Blender 3.6.23 + ALAMO add-on:

  blender.exe -b --python-exit-code 3 --python Tools/Blender/AotrCapitals/Convert.py -- <work folder> <Name>

Reads <work>/<Name>/Audit.json (Prepare.py). Writes <work>/<Name>/<Name>.fbx and .blend, and Mounts/<Name>.json (source
sockets in final ship space). Meshes are baked at final size, so the Unity instance needs no scale.
"""
import json
import math
import sys
from pathlib import Path

import bmesh
import bpy
from mathutils import Matrix, Vector

WORK_ROOT, SHIP = sys.argv[sys.argv.index('--') + 1:][:2]
WORK = Path(WORK_ROOT, SHIP)
MOUNTS = Path(__file__).resolve().parent / 'Mounts' / f'{SHIP}.json'
OPAQUE = ('MeshBumpColorize.fx', 'MeshBumpSpecGlowColorize.fx')
FIRE_PREFIXES = ('fp_', 'muzzle')
SOCKET_SKIP = ('damage', 'p_', 'pe_', 'pi_', 'pptw', 'lenseffect', 'engine_', 'shape')
FBX_TOLERANCE = 1e-3
# The generated nozzle discs lie on the opaque nozzle floor: this far aft (ship units) they win the depth test.
DISC_OFFSET = 0.15
DISC_SIDES = 20


def bone_world(bones, index):
    row = bones[index]['matrix']
    local = Matrix((row[0:4], row[4:8], row[8:12], (0, 0, 0, 1)))
    parent = bones[index]['parent_index']
    return local if index == 0 or parent >= len(bones) else bone_world(bones, parent) @ local


def socket(name):
    return bone_world(HULL_BONES, next(i for i, bone in enumerate(HULL_BONES) if bone['name'].lower() == name.lower()))


def fire_bones(bones):
    return {bone['name']: bone_world(bones, i).translation for i, bone in enumerate(bones)
            if bone['name'].lower().startswith(FIRE_PREFIXES)}


def stem(texture):
    name = Path(texture).stem.lower()
    return ALIASES.get(name, name)


def triangles(obj):
    return sum(len(p.vertices) - 2 for p in obj.data.polygons)


def corners(points):
    return (Vector([min(p[i] for p in points) for i in range(3)]), Vector([max(p[i] for p in points) for i in range(3)]))


def edit(obj, action):
    mesh = bmesh.new()
    mesh.from_mesh(obj.data)
    mesh.faces.ensure_lookup_table()
    action(mesh)
    mesh.to_mesh(obj.data)
    mesh.free()


def delete_faces(mesh, faces):
    bmesh.ops.delete(mesh, geom=faces, context='FACES')


def drop_copies(mesh):
    """Energy sails come as several identical layers; one layer drawn two-sided replaces them."""
    seen, copies = set(), []
    for face in mesh.faces:
        key = tuple(sorted(tuple(round(value, 2) for value in vertex.co) for vertex in face.verts))
        (copies.append(face) if key in seen else seen.add(key))
    delete_faces(mesh, copies)


def assemble(name, parts, transform, material_name=None):
    """Joined copy of (object, attachment, material slot or None) with every transform baked in; keeps UVs and normals."""
    copies = []
    for obj, attach, slot in parts:
        copy = obj.copy()
        copy.data = obj.data.copy()
        copy.constraints.clear()
        copy.parent = None
        world = attach @ obj.matrix_world
        assert world.to_3x3().determinant() > 0, (name, obj.name, 'mirrored')
        copy.data.transform(transform @ world)
        copy.matrix_world = Matrix.Identity(4)
        if slot is not None:
            edit(copy, lambda mesh: delete_faces(mesh, [f for f in mesh.faces if f.material_index != slot]))
        for layer in list(copy.data.uv_layers)[1:]:
            copy.data.uv_layers.remove(layer)
        copy.data.uv_layers[0].name = 'UVMap'
        copy.data.materials.clear()
        bpy.context.scene.collection.objects.link(copy)
        copies.append(copy)
    bpy.ops.object.select_all(action='DESELECT')
    for copy in copies:
        copy.select_set(True)
    bpy.context.view_layer.objects.active = copies[0]
    if len(copies) > 1:
        bpy.ops.object.join()
    result = bpy.context.view_layer.objects.active
    result.name = result.data.name = name
    material_name = material_name or name
    result.data.materials.append(bpy.data.materials.get(material_name) or bpy.data.materials.new(material_name))
    for polygon in result.data.polygons:
        polygon.material_index = 0
    result.hide_render = False
    return result


def islands(mesh):
    """Connected faces as lists; the source splits vertices at UV seams, so the caller welds first."""
    seen, result = set(), []
    for start in mesh.faces:
        if start in seen:
            continue
        stack, island = [start], []
        while stack:
            face = stack.pop()
            if face in seen:
                continue
            seen.add(face)
            island.append(face)
            stack += [other for edge in face.edges for other in edge.link_faces]
        result.append(island)
    return result


def engine_glow(sources, transform):
    """One mesh per engine hardpoint, so a destroyed engine darkens its own nozzles."""
    engines = [transform @ socket(name).translation for name in SPEC['engines']]
    result = []
    for index in range(len(engines)):
        name = f'{SHIP}_EngineGlow_{index + 1}'
        obj = assemble(name, sources, transform, f'{SHIP}_EngineGlow')

        def keep(mesh):
            bmesh.ops.remove_doubles(mesh, verts=mesh.verts, dist=1e-4)
            mesh.faces.ensure_lookup_table()
            centers, kept, dropped = [], [], []
            for island in islands(mesh):
                low, high = corners([v.co for face in island for v in face.verts])
                center = (low + high) / 2
                nearest = min(range(len(engines)), key=lambda i: (abs(engines[i].x - center.x), i))
                flat = high.y - low.y < 0.01
                copy = any((center - other).length < 0.05 for other in centers)
                use = nearest == index and not copy and (flat or not SPEC['glow'].get('flat'))
                (kept if use else dropped).append(island)
                if use:
                    centers.append(center)
            delete_faces(mesh, [face for island in dropped for face in island])
            if 'gradient' in SPEC['glow']:
                for island in kept:
                    rebuild_disc(mesh, island)
        edit(obj, keep)
        assert triangles(obj) > 0, (name, 'no nozzle')
        result.append(obj)
    return result


def disc_glow(transform):
    """Source ships whose nozzles only carry particles: a disc on each nozzle floor, all on the one engine hardpoint."""
    assert len(SPEC['engines']) == 1
    hulls = [obj for obj, attach, _ in groups['Hull'] if attach == identity]
    mesh = bmesh.new()
    uv = mesh.loops.layers.uv.new('UVMap')
    for x, z, radius in SPEC['glow']['discs']:
        hits = []
        for obj in hulls:
            inverse = obj.matrix_world.inverted()
            hit, point, _, _ = obj.ray_cast(inverse @ Vector((x, 1000, z)), inverse.to_3x3() @ Vector((0, -1, 0)))
            if hit:
                hits.append((obj.matrix_world @ point).y)
        center = Vector((x, max(hits), z))
        rim = [center + radius * Vector((math.cos(a), 0, math.sin(a)))
               for a in (2 * math.pi * i / DISC_SIDES for i in range(DISC_SIDES))]
        for i in range(DISC_SIDES):
            # Clockwise in (x, z) faces +Y, aft in source axes.
            points = [transform @ point + Vector((0, DISC_OFFSET, 0)) for point in (rim[(i + 1) % DISC_SIDES], rim[i], center)]
            face = mesh.faces.new([mesh.verts.new(point) for point in points])
            for loop, u in zip(face.loops, (0.0, 0.0, 1.0)):
                loop[uv].uv = (u, 0.5)
    mesh.normal_update()
    assert all(face.normal.y > 0.99 for face in mesh.faces)
    data = bpy.data.meshes.new(f'{SHIP}_EngineGlow_1')
    mesh.to_mesh(data)
    mesh.free()
    data.materials.append(bpy.data.materials.new(f'{SHIP}_EngineGlow'))
    obj = bpy.data.objects.new(data.name, data)
    bpy.context.scene.collection.objects.link(obj)
    return [obj]


def rebuild_disc(mesh, island):
    """A fan around the nozzle center; u runs from the rim (0) to the core (1) of the generated gradient."""
    uv = mesh.loops.layers.uv.active
    members = set(island)
    rim = [tuple(v.co.copy() for v in edge.verts) for edge in {e for face in island for e in face.edges}
           if sum(face in members for face in edge.link_faces) == 1]
    low, high = corners([point for pair in rim for point in pair])
    center = (low + high) / 2
    delete_faces(mesh, island)
    aft = Vector((0, DISC_OFFSET, 0))
    for first, second in rim:
        # The stern faces +Y in source axes.
        if (first - center).cross(second - center).y < 0:
            first, second = second, first
        face = mesh.faces.new([mesh.verts.new(point + aft) for point in (first, second, center)])
        for loop, u in zip(face.loops, (0.0, 0.0, 1.0)):
            loop[uv].uv = (u, 0.5)


audit = json.loads((WORK / 'Audit.json').read_text(encoding='utf-8'))
SPEC = json.loads(Path(__file__).with_name('Specs.json').read_text(encoding='utf-8'))[SHIP]
ALIASES = {key.lower(): value.lower() for key, value in SPEC.get('aliases', {}).items()}
PIECES = audit['pieces']
HULL_BONES = PIECES['Hull']['bones']
part_of = {albedo.lower(): part for part, (albedo, _) in SPEC['parts'].items()}
light_of = {name: part for part, (_, names) in SPEC['lights'].items() for name in names}

for obj in list(bpy.data.objects):
    bpy.data.objects.remove(obj, do_unlink=True)
source_collection = bpy.data.collections.new('Source')
bpy.context.scene.collection.children.link(source_collection)

groups = {part: [] for part in [*SPEC['parts'], *SPEC['lights']]}
glow, expected, hull_parts, mounts, skipped = [], dict.fromkeys(groups, 0), {}, {}, set()
identity = Matrix.Identity(4)
for piece_name, piece in PIECES.items():
    before = set(bpy.data.objects)
    bpy.ops.import_mesh.alo(filepath=piece['file'], importAnimations=False)
    bpy.context.view_layer.update()
    attach = socket(piece['attach']) if piece['attach'] else identity
    imported = [obj for obj in bpy.data.objects if obj not in before]
    used = set()
    for record in piece['meshes']:
        slots = record['materials']
        total = sum(slot['triangleCount'] for slot in slots)
        # Source mesh names repeat: take the unused import with the same name and triangle count.
        obj = next((o for o in imported if o.type == 'MESH' and o not in used and o.name.split('.')[0] == record['name']
                    and triangles(o) == total), None)
        if obj is None:
            assert slots[0]['shader'] not in OPAQUE, (piece_name, record['name'], total)
            continue
        used.add(obj)
        textures = {stem(slot['properties'].get('BaseTexture', '')) for slot in slots}
        if piece_name == 'Hull' and record['name'] in SPEC['glow']['meshes']:
            glow.append((obj, attach, None))
        elif slots[0]['shader'] in OPAQUE:
            if len(textures) > 1:
                for index, slot in enumerate(slots):
                    assert sum(p.material_index == index for p in obj.data.polygons) == slot['triangleCount'], record['name']
            for index, slot in enumerate(slots if len(textures) > 1 else slots[:1]):
                part = part_of[stem(slot['properties']['BaseTexture'])]
                groups[part].append((obj, attach, index if len(textures) > 1 else None))
                expected[part] += slot['triangleCount'] if len(textures) > 1 else total
        elif piece_name == 'Hull' and record['name'] in light_of:
            groups[light_of[record['name']]].append((obj, attach, None))
            expected[light_of[record['name']]] += total
        else:
            skipped.add(f"{record['name']} ({slots[0]['shader']})")
    if piece['attach']:
        mounts[piece_name] = attach.translation.copy()
        for name, position in fire_bones(piece['bones']).items():
            mounts[f'{piece_name}.{name}'] = attach @ position
    for obj in imported:
        obj.name = piece_name + '_' + obj.name
        for owner in list(obj.users_collection):
            owner.objects.unlink(obj)
        source_collection.objects.link(obj)
bpy.context.view_layer.update()
assert all(groups.values()) and (glow or 'discs' in SPEC['glow']), {part: len(items) for part, items in groups.items()}
print('SKIPPED', sorted(skipped))


def world_points(parts):
    return [attach @ obj.matrix_world @ v.co for part in parts for obj, attach, _ in groups[part] if attach == identity
            for v in obj.data.vertices]


# Length and fore-aft center: every opaque hull mesh. Height and width center: the core parts, without sail masts.
low, high = corners(world_points(SPEC['parts']))
core_low, core_high = corners(world_points(SPEC['core']))
scale = SPEC['length'] / (high.y - low.y)
center = Vector(((core_low.x + core_high.x) / 2, (low.y + high.y) / 2, (core_low.z + core_high.z) / 2))
to_ship = Matrix.Scale(scale, 4) @ Matrix.Translation(-center)
meshes = []
for part, parts in groups.items():
    mesh = assemble(f'{SHIP}_{part}', parts, to_ship)
    assert triangles(mesh) == expected[part], (part, triangles(mesh), expected[part])
    if part == 'Sails':
        edit(mesh, drop_copies)
    meshes.append(mesh)
meshes += disc_glow(to_ship) if 'discs' in SPEC['glow'] else engine_glow(glow, to_ship)


def unity(point):
    """Source axes (bow -Y, up +Z) to Unity ship space (bow +Z, up +Y)."""
    return [round(-point[0], 4), round(point[2], 4), round(-point[1], 4)]


mesh_names = {record['name'] for record in PIECES['Hull']['meshes']}
sockets = {}
for index, bone in enumerate(HULL_BONES):
    name = bone['name']
    if name != 'Root' and name not in mesh_names and not name.lower().startswith(SOCKET_SKIP):
        sockets[name] = unity(to_ship @ bone_world(HULL_BONES, index).translation)
sockets.update({name: unity(to_ship @ position) for name, position in mounts.items()})
MOUNTS.parent.mkdir(exist_ok=True)
MOUNTS.write_text(json.dumps(dict(
    unitsPerSourceUnit=scale, triangles={m.name: triangles(m) for m in meshes},
    plumes=[dict(center=unity(to_ship @ Vector(row[:3])), width=round(row[3] * scale, 3)) for row in SPEC['plumes']],
    sockets=sockets), indent=1), encoding='utf-8')

bpy.ops.object.select_all(action='DESELECT')
for mesh in meshes:
    mesh.select_set(True)
fbx = (WORK / f'{SHIP}.fbx').as_posix()
bpy.ops.wm.save_as_mainfile(filepath=(WORK / f'{SHIP}.blend').as_posix())
bpy.ops.export_scene.fbx(filepath=fbx, use_selection=True, object_types={'MESH'}, bake_anim=False, mesh_smooth_type='OFF',
                         axis_forward='-Z', axis_up='Y', bake_space_transform=True, apply_unit_scale=True,
                         apply_scale_options='FBX_SCALE_ALL', path_mode='STRIP')
original = {m.name: (triangles(m), corners([v.co for v in m.data.vertices])) for m in meshes}
before = set(bpy.data.objects)
bpy.ops.import_scene.fbx(filepath=fbx, use_anim=False)
bpy.context.view_layer.update()
for obj in [o for o in bpy.data.objects if o not in before]:
    count, (first, last) = original[obj.name.split('.')[0]]
    new_first, new_last = corners([obj.matrix_world @ v.co for v in obj.data.vertices])
    error = max((first - new_first).length, (last - new_last).length)
    assert triangles(obj) == count and error < FBX_TOLERANCE, (obj.name, error)
    print('ROUNDTRIP', obj.name, count, 'error', round(error, 6))
first, last = corners([v.co for m in meshes[:len(SPEC['parts'])] for v in m.data.vertices])
print('SIZE', [round(v, 2) for v in last - first], 'min', [round(v, 2) for v in first], 'scale', round(scale, 5))
