"""Assemble the Kandosii hull and its seven turrets into one FBX. Run inside Blender 3.6.23 (ALAMO add-on):

  blender.exe -b --python-exit-code 3 --python Tools/Blender/Kandosii/Convert.py -- <work folder>

Reads <work>/Audit.json (Prepare.py). Writes <work>/Kandosii.fbx, <work>/Kandosii.blend (assembled meshes plus the
untouched source meshes and helpers) and Tools/Blender/Kandosii/Mounts.json (source sockets in final ship space).
Meshes are baked at final size, centered, so the Unity instance needs no scale.
"""
import json
import math
import sys
from pathlib import Path

import bpy
from mathutils import Matrix, Vector

WORK = sys.argv[sys.argv.index('--') + 1]
MOUNTS = Path(__file__).resolve().parent / 'Mounts.json'
# Our Keldabe is 165 units long; the mod's Keldabe is 944.6 source units and its Kandosii 746.5, both at scale 1.
LENGTH = 130.0
ADDITIVE = 'MeshAdditive.fx'
OPAQUE = ('MeshBumpSpecGlowColorize.fx', 'MeshBumpColorize.fx')
# Opaque meshes by albedo: one Unity material per source texture set.
GROUPS = {'consortium_kandosii_one.dds': 'Kandosii_Fore', 'consortium_kandosii_two.dds': 'Kandosii_Aft',
          'consortium_kandosii_bismarck.dds': 'Kandosii_Turret', 'hanger.dds': 'Kandosii_Hangar'}
LIGHTS = {'Lights01': 'Kandosii_Lights', 'Window_Lights': 'Kandosii_WindowLights'}
ENGINE_MESH = 'Engine_Glow'
# Left out: Exhaust (plume shell; the project draws its own plumes), Hanger_Lights (additive copy of the hangar walls),
# LensEffect_* (flare quads), shadow volumes.
BOW = Vector((0.0, -1.0, 0.0))
FBX_TOLERANCE = 1e-3


def bone_world(bones, index):
    row = bones[index]['matrix']
    local = Matrix((row[0:4], row[4:8], row[8:12], (0, 0, 0, 1)))
    parent = bones[index]['parent_index']
    return local if index == 0 or parent >= len(bones) else bone_world(bones, parent) @ local


def socket(name):
    index = next(i for i, bone in enumerate(HULL_BONES) if bone['name'].lower() == name.lower())
    return bone_world(HULL_BONES, index)


def facing_bow(mount, barrel):
    """The turret bone's rest yaw is arbitrary (mirrored bones face opposite ways): turn it about its own up axis so the
    barrels point as far toward the bow as the mounting plane allows. `barrel` is the muzzle direction in turret space."""
    rotation = mount.to_3x3()
    wanted = math.atan2(BOW.dot(rotation @ Vector((0, 1, 0))), BOW.dot(rotation @ Vector((1, 0, 0))))
    return mount @ Matrix.Rotation(wanted - math.atan2(barrel.y, barrel.x), 4, 'Z')


def fire_bones(bones):
    return {bone['name']: bone_world(bones, index).translation for index, bone in enumerate(bones) if bone['name'].startswith('FP_')}


def move_to(obj, collection):
    for owner in list(obj.users_collection):
        owner.objects.unlink(obj)
    collection.objects.link(obj)


def keep_side(obj, sign):
    """One glow mesh per engine hardpoint, so a destroyed engine darkens its own nozzles."""
    import bmesh
    mesh = bmesh.new()
    mesh.from_mesh(obj.data)
    bmesh.ops.delete(mesh, geom=[f for f in mesh.faces if f.calc_center_median().x * sign < 0], context='FACES')
    mesh.to_mesh(obj.data)
    mesh.free()


def assemble(name, objects, transform, material_name=None):
    """Joined copy of the objects with every transform baked into the mesh; keeps UVs and imported normals."""
    copies = []
    for obj, attach in objects:
        copy = obj.copy()
        copy.data = obj.data.copy()
        copy.constraints.clear()
        copy.parent = None
        copy.data.transform(transform @ attach @ obj.matrix_world)
        copy.matrix_world = Matrix.Identity(4)
        for layer in list(copy.data.uv_layers)[1:]:
            copy.data.uv_layers.remove(layer)
        copy.data.uv_layers[0].name = 'UVMap'
        copy.data.materials.clear()
        scene.collection.objects.link(copy)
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
    material = bpy.data.materials.get(material_name) or bpy.data.materials.new(material_name)
    result.data.materials.append(material)
    for polygon in result.data.polygons:
        polygon.material_index = 0
    result.hide_render = False
    return result


def bounds(objects):
    points = [obj.matrix_world @ v.co for obj in objects for v in obj.data.vertices]
    return (Vector([min(p[i] for p in points) for i in range(3)]), Vector([max(p[i] for p in points) for i in range(3)]))


def triangles(obj):
    return sum(len(p.vertices) - 2 for p in obj.data.polygons)


def split_nozzles(obj):
    """One vertex set per nozzle face; the glow texture runs edge (u = 0) to core (u = 1)."""
    import bmesh
    mesh = bmesh.new()
    mesh.from_mesh(obj.data)
    bmesh.ops.remove_doubles(mesh, verts=mesh.verts, dist=0.001)
    uv = mesh.loops.layers.uv.active
    seen, nozzles = set(), []
    for start in mesh.verts:
        if start in seen:
            continue
        stack, island = [start], []
        while stack:
            vertex = stack.pop()
            if vertex in seen:
                continue
            seen.add(vertex)
            island.append(vertex)
            stack += [edge.other_vert(vertex) for edge in vertex.link_edges]
        members = set(island)
        rim = [edge for edge in mesh.edges if edge.is_boundary and edge.verts[0] in members]
        depth = {}
        for vertex in island:
            distances = []
            for edge in rim:
                a, b = edge.verts[0].co, edge.verts[1].co
                along = max(0.0, min(1.0, (vertex.co - a).dot(b - a) / (b - a).length_squared))
                distances.append((vertex.co - a.lerp(b, along)).length)
            depth[vertex] = min(distances)
        core = max(depth.values())
        for vertex in island:
            for loop in vertex.link_loops:
                loop[uv].uv = (depth[vertex] / core, 0.5)
        low = [min(v.co[i] for v in island) for i in range(3)]
        high = [max(v.co[i] for v in island) for i in range(3)]
        nozzles.append(dict(center=[(low[i] + high[i]) / 2 for i in range(3)], size=[high[i] - low[i] for i in range(3)]))
    mesh.to_mesh(obj.data)
    mesh.free()
    return nozzles


audit = json.loads(Path(WORK, 'Audit.json').read_text(encoding='utf-8'))['pieces']
HULL_BONES = audit['Hull']['bones']
for obj in list(bpy.data.objects):
    bpy.data.objects.remove(obj, do_unlink=True)
scene = bpy.context.scene
source_collection = bpy.data.collections.new('Source')
scene.collection.children.link(source_collection)

opaque = {name: [] for name in GROUPS.values()}
lights = {name: [] for name in LIGHTS.values()}
engine, expected, mounts = [], {}, {}
for piece_name, piece in audit.items():
    before = set(bpy.data.objects)
    bpy.ops.import_mesh.alo(filepath=piece['file'], importAnimations=False)
    bpy.context.view_layer.update()
    attach = Matrix.Identity(4)
    if piece['attach'] is not None:
        muzzles = list(fire_bones(piece['bones']).values())
        attach = facing_bow(socket(piece['attach']), sum(muzzles, Vector()) / len(muzzles))
    imported = [obj for obj in bpy.data.objects if obj not in before]
    used = set()
    for record in piece['meshes']:
        assert len(record['materials']) == 1, record['name']
        slot = record['materials'][0]
        # The hull names two meshes 'shadow' and several 'LensEffect_Small': take each imported object once.
        obj = next(o for o in imported if o.type == 'MESH' and o not in used and o.name.split('.')[0] == record['name'])
        used.add(obj)
        obj['EaWName'], obj['EaWShader'] = record['name'], slot['shader']
        target = None
        if slot['shader'] in OPAQUE:
            target = opaque[GROUPS[slot['properties']['BaseTexture'].lower()]]
            group = GROUPS[slot['properties']['BaseTexture'].lower()]
        elif slot['shader'] == ADDITIVE and record['name'] in LIGHTS:
            target = lights[LIGHTS[record['name']]]
            group = LIGHTS[record['name']]
        elif record['name'] == ENGINE_MESH:
            engine.append((obj, attach))
        if target is not None:
            assert triangles(obj) == slot['triangleCount'], (piece_name, record['name'])
            expected[group] = expected.get(group, 0) + slot['triangleCount']
            target.append((obj, attach))
    if piece['attach'] is not None:
        # Fire bones of the turret in hull space, at the display pose.
        mounts[piece_name] = {name: attach @ position for name, position in fire_bones(piece['bones']).items()}
    for obj in imported:
        obj.name = piece_name + '_' + obj.name
        move_to(obj, source_collection)
bpy.context.view_layer.update()
assert all(opaque.values()) and all(lights.values()) and len(engine) == 1, (opaque, lights, engine)

hull_parts = [pair for name in ('Kandosii_Fore', 'Kandosii_Aft') for pair in opaque[name] if pair[1] == Matrix.Identity(4)]
points = [attach @ obj.matrix_world @ v.co for obj, attach in hull_parts for v in obj.data.vertices]
low = Vector([min(p[i] for p in points) for i in range(3)])
high = Vector([max(p[i] for p in points) for i in range(3)])
UNITS_PER_SOURCE_UNIT = LENGTH / (high.y - low.y)
to_ship = Matrix.Scale(UNITS_PER_SOURCE_UNIT, 4) @ Matrix.Translation(-(low + high) / 2)
meshes = [assemble(name, parts, to_ship) for name, parts in {**opaque, **lights}.items()]
glow = [assemble('Kandosii_EngineGlow_Port', engine, to_ship, 'Kandosii_EngineGlow'),
        assemble('Kandosii_EngineGlow_Starboard', engine, to_ship, 'Kandosii_EngineGlow')]
# Source +X is the ship's port side (Unity x = -source x).
keep_side(glow[0], 1)
keep_side(glow[1], -1)
for mesh in meshes:
    assert triangles(mesh) == expected[mesh.name], (mesh.name, triangles(mesh), expected[mesh.name])
nozzles = split_nozzles(glow[0]) + split_nozzles(glow[1])
assert len(nozzles) == 14 and triangles(glow[0]) == triangles(glow[1]), (len(nozzles), triangles(glow[0]), triangles(glow[1]))
meshes += glow


def unity(point):
    """Source axes (bow -Y, up +Z) to Unity ship space (bow +Z, up +Y)."""
    return [round(-point[0], 4), round(point[2], 4), round(-point[1], 4)]


SKIP = ('PI_', 'P_', 'pe_', 'PPTW', 'LensEffect', 'Engine_', 'Shield_')
meshes_named = {record['name'] for record in audit['Hull']['meshes']}
sockets = {}
for index, bone in enumerate(HULL_BONES):
    name = bone['name']
    if name == 'Root' or name in meshes_named or name.startswith(SKIP) or name.endswith('_Fire'):
        continue
    sockets[name] = unity(to_ship @ bone_world(HULL_BONES, index).translation)
for piece_name, fire in mounts.items():
    for bone, position in fire.items():
        sockets[piece_name + '.' + bone] = unity(to_ship @ position)
size = high - low
MOUNTS.write_text(json.dumps(dict(
    unitsPerSourceUnit=UNITS_PER_SOURCE_UNIT, sourceSize=[round(v, 3) for v in size],
    triangles={m.name: triangles(m) for m in meshes},
    nozzles=[dict(center=unity(n['center']), width=round(n['size'][0], 3), height=round(n['size'][2], 3)) for n in nozzles],
    sockets=sockets), indent=1), encoding='utf-8')

bpy.ops.object.select_all(action='DESELECT')
for mesh in meshes:
    mesh.select_set(True)
fbx = WORK + '/Kandosii.fbx'
bpy.ops.wm.save_as_mainfile(filepath=WORK + '/Kandosii.blend')
bpy.ops.export_scene.fbx(filepath=fbx, use_selection=True, object_types={'MESH'}, bake_anim=False, mesh_smooth_type='OFF',
                         axis_forward='-Z', axis_up='Y', bake_space_transform=True, apply_unit_scale=True,
                         apply_scale_options='FBX_SCALE_ALL', path_mode='STRIP')
original = {m.name: (triangles(m), bounds([m])) for m in meshes}
before = set(bpy.data.objects)
bpy.ops.import_scene.fbx(filepath=fbx, use_anim=False)
bpy.context.view_layer.update()
for obj in [o for o in bpy.data.objects if o not in before]:
    count, (first, last) = original[obj.name.split('.')[0]]
    new_first, new_last = bounds([obj])
    error = max((first - new_first).length, (last - new_last).length)
    assert triangles(obj) == count and error < FBX_TOLERANCE, (obj.name, error)
    print('ROUNDTRIP', obj.name, count, 'error', error)
print('SIZE', [round(v * UNITS_PER_SOURCE_UNIT, 2) for v in size], 'scale', UNITS_PER_SOURCE_UNIT)
