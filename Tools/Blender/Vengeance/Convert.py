"""Background Blender 3.6.23: import the Vengeance hull and its four gun models, join the guns into the hull mesh,
keep the source helpers hidden, export one FBX and compare it with the source.

blender.exe -b --python Tools/Blender/Vengeance/Convert.py -- <task folder>
"""
import json
import math
import sys

import bpy
from mathutils import Matrix, Vector

TASK = sys.argv[sys.argv.index('--') + 1]
NAME = 'Vengeance'
AUDIT = json.load(open(TASK + '/SourceAudit.json'))
NORMALS = json.load(open(TASK + '/Normals.json'))
HULL_FILE = 'UV_VENGEANCE.ALO'
# Hardpoint attachment -> gun model; the unit XML mounts the left turbolaser model on both sides.
GUNS = {'HP_LFT_TB': 'HP_LFT_TB', 'HP_RGT_TB': 'HP_LFT_TB', 'HP_LFT_MDC': 'HP_LFT_MDC', 'HP_RGT_MDC': 'HP_RGT_MDC'}
VISIBLE_SHADERS = {'MeshBumpColorize.fx', 'MeshAdditive.fx'}
assert bpy.app.version_string == '3.6.23'


def Import(filename):
    before = set(bpy.data.objects)
    bpy.ops.import_mesh.alo(filepath=AUDIT['models'][filename]['file'], importAnimations=False)
    bpy.context.view_layer.update()
    return [o for o in bpy.data.objects if o not in before]


def Triangles(obj):
    obj.data.calc_loop_triangles()
    uv = obj.data.uv_layers.active.data
    return sorted((tuple(sorted((tuple(round(c, 2) for c in obj.matrix_world @ obj.data.vertices[v].co)
                                 + tuple(round(c, 3) for c in uv[l].uv)) for v, l in zip(t.vertices, t.loops))))
                  for t in obj.data.loop_triangles)


def WorldNormals(obj):
    obj.data.calc_normals_split()
    matrix = obj.matrix_world.to_3x3().inverted().transposed()
    return [(tuple(round(c, 2) for c in obj.matrix_world @ obj.data.vertices[l.vertex_index].co), (matrix @ l.normal).normalized())
            for l in obj.data.loops]


def RestoreNormals(data, name):
    """Source vertex normals as custom split normals; every face must match its source triangle."""
    corners = NORMALS[name]
    assert len(corners) == len(data.polygons) * 3, name
    split = [None] * len(data.loops)
    for polygon in data.polygons:
        source = corners[polygon.index * 3:polygon.index * 3 + 3]
        for loop in polygon.loop_indices:
            co = data.vertices[data.loops[loop].vertex_index].co
            nearest = min(source, key=lambda c: (Vector(c[:3]) - co).length)
            assert (Vector(nearest[:3]) - co).length < .001, (name, polygon.index)
            split[loop] = Vector(nearest[3:]).normalized()
        polygon.use_smooth = True
    data.use_auto_smooth, data.auto_smooth_angle = True, math.pi
    data.normals_split_custom_set(split)


for obj in list(bpy.data.objects):
    bpy.data.objects.remove(obj, do_unlink=True)

# Gun geometry in its own model space. The parts are exported around their own Root, which the game places on the
# hull's attachment bone; the export checks both frames against the hull's collision box of the same hardpoint.
guns = {}
for gun, model in GUNS.items():
    created = Import('UV_VENGEANCE_' + model + '.ALO')
    mesh = next(o for o in created if o.type == 'MESH' and o.name.split('.')[0].upper() == model)
    data = mesh.data.copy()
    RestoreNormals(data, mesh.name.split('.')[0])
    data.transform(mesh.matrix_world)
    data.name = gun
    expected = AUDIT['models']['UV_VENGEANCE_' + model + '.ALO']['binary']['meshes'][0]['materials'][0]['triangleCount']
    assert len(data.polygons) == expected, (gun, len(data.polygons), expected)
    guns[gun] = data
    for obj in created:
        bpy.data.objects.remove(obj, do_unlink=True)

created = Import(HULL_FILE)
scene = bpy.context.scene
rig = next(o for o in created if o.type == 'ARMATURE')
rig.name = NAME + 'Rig'
if 'Root' not in rig.data.bones:
    root_source = AUDIT['models'][HULL_FILE]['bones'][0]
    assert root_source['name'] == 'Root' and root_source['matrix'] == [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0]
    bpy.context.view_layer.objects.active = rig
    rig.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT')
    root = rig.data.edit_bones.new('Root')
    root.head, root.tail = (0, 0, 0), (0, 1, 0)
    for bone in rig.data.edit_bones:
        if bone != root and bone.parent is None:
            bone.parent = root
    bpy.ops.object.mode_set(mode='OBJECT')
print('BONES', len(rig.data.bones), 'source', len(AUDIT['models'][HULL_FILE]['bones']))

imported = {o.name.split('.')[0]: o for o in created if o.type == 'MESH'}
meshes = {}
for row in AUDIT['models'][HULL_FILE]['binary']['meshes']:
    obj = imported[row['name']]
    shader = row['materials'][0]['shader']
    assert len(row['materials']) == 1
    if row['name'].endswith('_Blast') or row['name'].endswith('_Flash') or shader == 'alDefault.fx':
        bpy.data.objects.remove(obj, do_unlink=True)     # damage overlays, muzzle flashes, 1-2 triangle markers
        continue
    world = obj.matrix_world.copy()
    for constraint in list(obj.constraints):
        assert constraint.type == 'CHILD_OF'
        obj.parent, obj.parent_type, obj.parent_bone = constraint.target, 'BONE', constraint.subtarget
        obj.constraints.remove(constraint)
        bpy.context.view_layer.update()
        obj.matrix_world = world
    obj.name = NAME + '_' + row['name']
    hidden = shader not in VISIBLE_SHADERS
    obj['EaWName'], obj['EaWShader'], obj['EaWHidden'] = row['name'], shader, hidden
    obj.hide_render = hidden
    if not hidden:
        assert len(obj.data.polygons) == row['materials'][0]['triangleCount'], row['name']
        RestoreNormals(obj.data, row['name'])
    meshes[row['name']] = obj

hull = meshes['BaseMesh']
bpy.context.view_layer.update()
gun_report = {}
parts = []
for gun, data in guns.items():
    bone = next(b for b in rig.data.bones if b.name.upper() == gun + '_BONE')
    attach = rig.matrix_world @ bone.matrix_local
    head = attach.to_translation()
    raw = sum((v.co for v in data.vertices), Vector()) / len(data.vertices)
    placed = attach @ raw
    gun_report[gun] = dict(bone=bone.name, bone_head=list(head), rotation=[math.degrees(a) for a in attach.to_euler()],
                           raw_center=list(raw), attached_center=list(placed))
    print('GUN', gun, gun_report[gun])
    part = bpy.data.objects.new(gun, data)
    scene.collection.objects.link(part)
    part.matrix_world = attach
    parts.append(part)

# One material per source shader: hull and guns share the atlas.
def Material(name, base, normal):
    material = bpy.data.materials.new(name)
    material.use_nodes = True
    nodes = material.node_tree.nodes
    nodes.clear()
    output, surface = nodes.new('ShaderNodeOutputMaterial'), nodes.new('ShaderNodeBsdfPrincipled')
    surface.inputs['Roughness'].default_value = .65
    material.node_tree.links.new(surface.outputs['BSDF'], output.inputs['Surface'])
    for stem, is_data in ((base, False), (normal, True)):
        if stem is None:
            continue
        image = bpy.data.images.load(TASK + '/Output/Textures/' + stem + '.png')
        image.alpha_mode = 'CHANNEL_PACKED'
        image.colorspace_settings.is_data = is_data
        node = nodes.new('ShaderNodeTexImage')
        node.image = image
        if is_data:
            bump = nodes.new('ShaderNodeNormalMap')
            material.node_tree.links.new(node.outputs['Color'], bump.inputs['Color'])
            material.node_tree.links.new(bump.outputs['Normal'], surface.inputs['Normal'])
        else:
            material.node_tree.links.new(node.outputs['Color'], surface.inputs['Base Color'])
    return material


hull_material = Material(NAME + '_Hull', 'Vengeance_UV_Vengeance', 'Vengeance_UV_Vengeance_B')
light_material = Material(NAME + '_Lights', 'Vengeance_W_BuildingLights_2', None)
helper_material = bpy.data.materials.new(NAME + '_Helper')
for obj in list(meshes.values()) + parts:
    obj.data.materials.clear()
    obj.data.materials.append(hull_material if obj == hull or obj in parts else light_material if obj == meshes['lighting'] else helper_material)
for part in parts:
    part.data.uv_layers.active.name = hull.data.uv_layers.active.name

source_triangles = Triangles(hull) + sum((Triangles(p) for p in parts), [])
bpy.ops.object.select_all(action='DESELECT')
for obj in parts + [hull]:
    obj.hide_set(False)
    obj.select_set(True)
bpy.context.view_layer.objects.active = hull
bpy.ops.object.join()
assert len(hull.data.uv_layers) == 1 and len(hull.data.materials) == 1, (len(hull.data.uv_layers), len(hull.data.materials))
assert Triangles(hull) == sorted(source_triangles), 'join moved geometry'

# Scorch marks line up only when the light mesh shares the hull's object space (UnitLightsHullPairing).
lights = meshes['lighting']
light_triangles = Triangles(lights)
lights.data.transform(hull.matrix_world.inverted() @ lights.matrix_world)
lights.parent, lights.parent_type, lights.parent_bone = hull.parent, hull.parent_type, hull.parent_bone
lights.matrix_parent_inverse, lights.matrix_basis = hull.matrix_parent_inverse, hull.matrix_basis
bpy.context.view_layer.update()
assert Triangles(lights) == light_triangles, 'light mesh moved'
points = [o.matrix_world @ v.co for o in (hull,) for v in o.data.vertices]
report = dict(guns=gun_report, triangles={o['EaWName']: len(o.data.polygons) for o in meshes.values()},
              hidden={o['EaWName']: bool(o['EaWHidden']) for o in meshes.values()},
              bounds=[[f(p[i] for p in points) for i in range(3)] for f in (min, max)],
              bones={b.name: list(rig.matrix_world @ b.head_local) for b in rig.data.bones},
              custom_normals=[hull.data.has_custom_normals, meshes['lighting'].data.has_custom_normals])
nozzles = {}
for co in points:
    if abs(co.x) < 11 and co.y > 28 and (co.z > 5 and co.z < 40 or co.z < -50):
        nozzles.setdefault(round(co.y), []).append((round(co.x, 1), round(co.z, 1)))
for y in sorted(nozzles):
    print('NOZZLE', y, sorted(set(nozzles[y]))[:20])
bpy.ops.file.pack_all()
bpy.ops.wm.save_as_mainfile(filepath=TASK + '/Output/' + NAME + '.blend', copy=True)
fbx = TASK + '/Output/' + NAME + '.fbx'
bpy.ops.export_scene.fbx(filepath=fbx, use_selection=False, object_types={'MESH', 'ARMATURE', 'EMPTY'}, add_leaf_bones=False,
                         use_armature_deform_only=False, bake_anim=False, use_custom_props=True, axis_forward='-Z', axis_up='Y',
                         apply_unit_scale=True, path_mode='RELATIVE')
expected_normals = {n: WorldNormals(meshes[n]) for n in ('BaseMesh', 'lighting')}
expected = {n: Triangles(meshes[n]) for n in ('BaseMesh', 'lighting')}
validation = bpy.data.scenes.new('Validation')
bpy.context.window.scene = validation
bpy.ops.import_scene.fbx(filepath=fbx, use_anim=False, use_custom_props=True, automatic_bone_orientation=False)
bpy.context.view_layer.update()
copied = {o['EaWName']: o for o in validation.objects if o.type == 'MESH'}
for name, triangles in expected.items():
    result = Triangles(copied[name])
    assert len(result) == len(triangles), name
    differing = len(set(result) ^ set(triangles))
    print('ROUNDTRIP', name, len(result), 'triangles, rounded differences', differing)
    report.setdefault('roundtrip', {})[name] = differing
    pairs = {}
    for position, normal in WorldNormals(copied[name]):
        pairs.setdefault(position, []).append(normal)
    error = max(min((normal - other).length for other in pairs[position]) for position, normal in expected_normals[name])
    print('NORMALS', name, 'maximum round-trip error', error)
    assert error < .02, name
other = next(o for o in validation.objects if o.type == 'ARMATURE')
report['bone_error'] = max((Vector(report['bones'][b.name]) - other.matrix_world @ b.head_local).length for b in other.data.bones)
assert set(report['bones']) == set(other.data.bones.keys()) and report['bone_error'] < .001
json.dump(report, open(TASK + '/ConversionReport.json', 'w'), indent=1)
print('REPORT', json.dumps({k: v for k, v in report.items() if k != 'bones'}))

# Preview of the source scene, four angles.
bpy.context.window.scene = scene
for image in bpy.data.images:
    image.alpha_mode = 'NONE'     # source alpha is a team mask, not transparency
for obj in scene.objects:
    obj.hide_render = obj.type == 'MESH' and bool(obj.get('EaWHidden', False))
low, high = Vector(report['bounds'][0]), Vector(report['bounds'][1])
center, size = (low + high) / 2, (high - low).length
camera = bpy.data.objects.new('Camera', bpy.data.cameras.new('Camera'))
camera.data.type, camera.data.ortho_scale, camera.data.clip_end = 'ORTHO', size * 1.05, size * 10
scene.collection.objects.link(camera)
scene.camera = camera
sun = bpy.data.objects.new('Sun', bpy.data.lights.new('Sun', 'SUN'))
sun.data.energy = 4
scene.collection.objects.link(sun)
scene.render.engine = 'BLENDER_WORKBENCH'
scene.display.shading.light, scene.display.shading.color_type = 'STUDIO', 'TEXTURE'
scene.render.resolution_x, scene.render.resolution_y = 900, 600
for label, direction in dict(front=(1, 1, .6), back=(-1, -1, .6), top=(0, .001, 1), side=(1, 0, 0), below=(1, .6, -.8), bow=(0, 1, 0)).items():
    vector = Vector(direction).normalized()
    camera.location = center + vector * size * 3
    camera.rotation_euler = vector.to_track_quat('Z', 'Y').to_euler()
    scene.render.filepath = TASK + '/Previews/' + label + '.png'
    bpy.ops.render.render(write_still=True)
