"""Extract and audit the vanilla Vengeance frigate (Forces of Corruption). The game folder is only read."""
import ast
import hashlib
import json
import re
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

from PIL import Image, ImageOps

sys.dont_write_bytecode = True
sys.path.insert(0, 'Tools/AloImport')
from source_audit import meg_index, read_meg_member

GAME = Path('D:/SteamLibrary/steamapps/common/Star Wars Empire at War/corruption/Data')
TASK = Path(sys.argv[1])
SOURCES = TASK / 'Sources'
MODEL = 'UV_VENGEANCE.ALO'
PARTS = ['UV_VENGEANCE_HP_LFT_TB.ALO', 'UV_VENGEANCE_HP_RGT_TB.ALO', 'UV_VENGEANCE_HP_LFT_MDC.ALO',
         'UV_VENGEANCE_HP_RGT_MDC.ALO', 'UV_VENGEANCE_HP_E.ALO']


def LoadFunctions(path, names):
    tree = ast.parse(Path(path).read_text())
    tree.body = [node for node in tree.body if isinstance(node, ast.FunctionDef) and node.name in names]
    exec(compile(tree, path, 'exec'), globals())


import struct
LoadFunctions('Tools/Blender/RaiderCorvette/Prepare.py', {'Bones', 'Values'})
LoadFunctions('Tools/Blender/MC80Independence/AuditMaterials.py', {'Chunks', 'MicroChunks', 'Audit'})


def Corners(path):
    """Position and normal of every triangle corner per mesh; the ALAMO importer welds vertices and drops normals."""
    result = {}
    for kind, payload in Chunks(path.read_bytes()):
        if kind != 0x400:
            continue
        name, corners = None, []
        for child, content in Chunks(payload):
            if child == 0x401:
                name = content.rstrip(b'\0').decode('ascii')
            elif child == 0x10000:
                parts = dict(Chunks(content))
                vertex_count, triangle_count = struct.unpack_from('<II', parts[0x10001])
                data = parts[0x10007]
                stride = len(data) // vertex_count
                assert stride == 144 and len(data) == stride * vertex_count, (name, stride)
                indices = struct.unpack('<%dH' % (triangle_count * 3), parts[0x10004])
                corners += [list(struct.unpack_from('<6f', data, i * stride)) for i in indices]
        result[name] = corners
    return result


archives = {name: meg_index(GAME / name) for name in ('models.meg', 'textures.meg', 'config.meg', 'Patch2.meg')}
hashes = {}


def Extract(archive, member):
    data, evidence = read_meg_member(archives[archive], member)
    target = SOURCES / Path(member).name.upper()
    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_bytes(data)
    hashes[archive + '::' + member] = evidence['sha256']
    return target


unit_file = Extract('config.meg', 'data/xml/units_space_underworld_vengeance.xml')
hardpoint_file = Extract('Patch2.meg', 'data/xml/hardpoints_underworld.xml')
unit = next(e for e in ET.parse(unit_file).getroot() if e.attrib.get('Name') == 'Vengeance_Frigate')
hardpoints = [dict(name=e.attrib['Name'], **Values(e)) for e in ET.parse(hardpoint_file).getroot()
              if e.attrib.get('Name', '').startswith('HP_VENGEANCE_')]
models = {}
for filename in [MODEL] + PARTS:
    path = Extract('models.meg', 'data/art/models/' + filename)
    models[filename] = dict(file=str(path), bones=Bones(path), binary=Audit(path))
visible = {'UV_VENGEANCE.ALO': ('BaseMesh', 'lighting'), 'UV_VENGEANCE_HP_LFT_TB.ALO': ('HP_Lft_TB',),
           'UV_VENGEANCE_HP_LFT_MDC.ALO': ('HP_Lft_MDC',), 'UV_VENGEANCE_HP_RGT_MDC.ALO': ('HP_Rgt_MDC',)}
normals = {name: Corners(Path(models[file]['file']))[name] for file, names in visible.items() for name in names}
(TASK / 'Normals.json').write_text(json.dumps(normals))
textures = {}
(TASK / 'Output/Textures').mkdir(parents=True, exist_ok=True)
for mesh in models[MODEL]['binary']['meshes']:
    for material in mesh['materials']:
        for key, value in material['properties'].items():
            if 'Texture' not in key or value == 'None' or value in textures:
                continue
            stem = Path(value).stem
            member = 'data/art/textures/' + stem.lower() + '.dds'
            if member not in archives['textures.meg']['members']:
                textures[value] = None
                continue
            source = Extract('textures.meg', member)
            image = Image.open(source).convert('RGBA')
            name = 'Vengeance_' + stem
            image.save(TASK / 'Output/Textures' / (name + '.png'))
            textures[value] = dict(stem=name, size=image.size, alpha=image.getchannel('A').getextrema())
(TASK / 'SourceAudit.json').write_text(json.dumps(dict(unit=Values(unit), hardpoints=hardpoints, models=models,
                                                       textures=textures, hashes=hashes), indent=1))
print(json.dumps(Values(unit), indent=1))
print(json.dumps(hardpoints, indent=1))
print(json.dumps(textures))
for filename, model in models.items():
    print(filename)
    bones = model['bones']
    links = {c['mesh']: bones[c['bone']]['name'] for c in model['binary']['connections']}
    for i, m in enumerate(model['binary']['meshes']):
        print('  mesh', m['name'], 'hidden', m['hidden'], 'collision', m['collision'], 'bone', links.get(i),
              [(s['shader'], s['properties'].get('BaseTexture'), s['properties'].get('NormalTexture'), s['triangleCount']) for s in m['materials']])
    print('  proxies', [(p['name'], bones[p['bone']]['name']) for p in model['binary']['proxies']])
    print('  bones', [b['name'] for b in bones])
