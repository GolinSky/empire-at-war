"""Extract and audit the Crusader gunship model, textures and hardpoint XML from the Forces of Corruption archives.

Run from the repository root: python -B Tools/Blender/Crusader/Prepare.py
Work folder: CRUSADER_WORK, default Temp/CrusaderImport. Writes Source/, Textures/*.png and SourceAudit.json there.
"""
import ast
import json
import os
import re
import sys
import xml.etree.ElementTree as ET
from pathlib import Path
from PIL import Image

sys.path.insert(0, 'Tools/AloImport')
from source_audit import meg_index, read_meg_member, sha256

GAME = Path('D:/SteamLibrary/steamapps/common/Star Wars Empire at War')
# Later archives win: expansion before base game.
DATA = (GAME / 'corruption/Data', GAME / 'GameData/Data')
WORK = Path(os.environ.get('CRUSADER_WORK', 'Temp/CrusaderImport'))
MODEL = 'UV_CrusaderClassCorvette.alo'
UNIT_XML = 'data/xml/units_space_underworld_crusader_gunship.xml'


def LoadFunctions(path):
    """Import only the functions of a sibling script whose module body runs its own audit."""
    tree = ast.parse(Path(path).read_text(encoding='utf-8-sig'))
    module = ast.Module(body=[n for n in tree.body if isinstance(n, (ast.Import, ast.ImportFrom, ast.FunctionDef))], type_ignores=[])
    scope = {}
    exec(compile(module, path, 'exec'), scope)
    return scope


def Archives():
    return [meg_index(p) for root in DATA for pattern in ('Patch*.meg', 'models.meg', 'textures.meg', 'config.meg')
            for p in sorted(root.glob(pattern), reverse=True)]


def Find(archives, suffix):
    for archive in archives:
        for name in archive['members']:
            if name.rsplit('/', 1)[-1] == suffix.lower():
                return read_meg_member(archive, name)
    return None


def Main():
    archives = Archives()
    source, textures = WORK / 'Source', WORK / 'Textures'
    source.mkdir(parents=True, exist_ok=True)
    textures.mkdir(parents=True, exist_ok=True)
    data, origin = Find(archives, MODEL)
    model = source / MODEL
    model.write_bytes(data)
    audit = LoadFunctions('Tools/Blender/prepare_isd_i.py')['Audit'](model)
    audit['file'] = model.resolve().as_posix()
    audit['origin'] = origin
    audit['material_audit'] = LoadFunctions('Tools/Blender/MC80Independence/AuditMaterials.py')['Audit'](model)
    audit['textures'], missing = {}, []
    references = sorted({value for mesh in audit['material_audit']['meshes'] for material in mesh['materials']
                         for value in material['properties'].values()
                         if isinstance(value, str) and re.search(r'(?i)\.(dds|tga)$', value)})
    for name in references:
        found = Find(archives, Path(name).with_suffix('.dds').name) or Find(archives, Path(name).with_suffix('.tga').name)
        if found is None:
            missing.append(name)
            continue
        raw = source / found[1]['member'].replace('\\', '/').rsplit('/', 1)[-1]
        raw.write_bytes(found[0])
        image = Image.open(raw).convert('RGBA')
        stem = 'Crusader_' + raw.stem
        image.save(textures / (stem + '.png'))
        audit['textures'][name] = dict(stem=stem, size=list(image.size), alpha=list(image.getchannel('A').getextrema()), origin=found[1])
    unit = ET.fromstring(read_meg_member(archives[[UNIT_XML in a['members'] for a in archives].index(True)], UNIT_XML)[0])
    unit = next(u for u in unit if u.get('Name') == 'Crusader_Gunship')
    wanted = {name.strip() for name in unit.find('Hardpoints').text.split(',')}
    hardpoints = {}
    for archive in archives:
        for name in archive['members']:
            if re.search(r'/hardpoints[^/]*\.xml$', name):
                for match in re.finditer(r'<HardPoint Name="([^"]+)">(.*?)</HardPoint>', read_meg_member(archive, name)[0].decode('latin1'), re.S):
                    if match[1] in wanted and match[1] not in hardpoints:
                        body = re.sub(r'<!--.*?-->', '', match[2], flags=re.S)
                        hardpoints[match[1]] = {k: v.strip() for k, v in re.findall(r'<(\w+)>([^<]*)</\1>', body)}
    assert set(hardpoints) == wanted, wanted - set(hardpoints)
    audit['hardpoints'] = dict(sorted(hardpoints.items()))
    (WORK / 'SourceAudit.json').write_text(json.dumps(dict(audit=audit, missing=missing), indent=1), encoding='utf-8')
    print('missing', missing)
    for bone in audit['bones']:
        print('bone', bone['name'], bone['parent_index'], [round(v, 2) for v in bone['matrix'][3::4]])
    for connection in audit['connections']:
        print('connect', connection)
    print('proxies', audit['material_audit']['proxies'])
    for mesh in audit['material_audit']['meshes']:
        print('mesh', mesh['name'], 'hidden', mesh['hidden'], [(m['shader'], m['triangleCount'], m['properties']) for m in mesh['materials']])
    for name, row in audit['textures'].items():
        print('texture', name, row['size'], row['alpha'], row['origin']['archive'])
    for name, row in audit['hardpoints'].items():
        print(name, {k: row.get(k) for k in ('Type', 'Fire_Bone_A', 'Fire_Bone_B', 'Fire_Cone_Width', 'Fire_Cone_Height', 'Attachment_Bone', 'Model_To_Attach')})


if __name__ == '__main__':
    Main()
