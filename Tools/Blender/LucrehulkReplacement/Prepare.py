"""Audit the AotR Lucrehulk hull and its two turret ALOs and stage their textures as lossless PNGs.

Run from the repository root: python Tools/Blender/LucrehulkReplacement/Prepare.py
Writes Temp/LucrehulkImport/SourceAudit.json and Temp/LucrehulkImport/<Variant>/Textures/*.png.
Source: Awakening of the Rebellion (Workshop 1397421866), SPACEUNITSSUPERS.XML T_Lucrehulk_Battleship +
Hardpoints_BlackSun_Space.xml HP_Lucrehulk_*. Turret copies (_01.._18, Turret1..16) are byte-identical, so one per model.
The source hull binds the Black Sun albedos (bs_Lucrehulk_*, yellow). The mod's Consortium_Lucrehulk_* albedos share
their UV layout and carry the CIS blue livery; the Separatist ship uses those (ALBEDO_SWAP), normals stay as bound.
"""
import ast
import hashlib
import json
import re
from pathlib import Path
from PIL import Image, ImageOps

SOURCE = Path('D:/SteamLibrary/steamapps/workshop/content/32470/1397421866/Data/ART')
OUTPUT = Path('Temp/LucrehulkImport')
VARIANTS = {
    'Lucrehulk': SOURCE / 'MODELS/Consortium_Lucrehulk.ALO',
    'LucrehulkQuadTurret': SOURCE / 'MODELS/Consortium_Lucrehulk_Quad_Turret_01.ALO',
    'LucrehulkVenatorTurret': SOURCE / 'MODELS/UV_Venator_Turret1.alo',
}
# Bones T_Lucrehulk_Battleship's hardpoints attach turrets or systems to.
QUAD_BONES = [f'QTL_{i:02}' for i in (5, 6, 9, 10, 19, 20, 23, 24, 33, 34, 25, 26, 29, 30, 11, 12, 15, 16)]
VENATOR_BONES = [f'QTL_{i:02}' for i in (21, 22, 27, 28, 31, 32, 3, 4, 1, 2, 7, 8, 13, 14, 17, 18)]
REQUIRED_BONES = {
    'Lucrehulk': QUAD_BONES + VENATOR_BONES + [f'LC_{i:02}' for i in range(1, 17)] + [f'LC_{i:02}_FP_01' for i in range(1, 17)] +
                 ['HP_S_BONE01', 'HP_S_BONE', 'PLANE01', 'PLANE02', 'HP_E_BONE', 'HP_E_BONE01', 'HP_E_BONE02'],
    'LucrehulkQuadTurret': ['FP_01'],
    'LucrehulkVenatorTurret': ['MuzzleA_02'],
}


# Source albedo -> CIS livery albedo with the identical UV layout.
ALBEDO_SWAP = {
    'bs_lucrehulk_core_ship.dds': 'Consortium_Lucrehulk_Core_Ship.dds',
    'bs_lucrehulk_engine_section.dds': 'Consortium_Lucrehulk_Engine_Section.dds',
    'bs_lucrehulk_large_hull_parts.dds': 'Consortium_Lucrehulk_Large_Hull_Parts.dds',
    'bs_lucrehulk_small_hull_parts.dds': 'Consortium_Lucrehulk_Small_Hull_Parts.dds',
}


def SwapAlbedos(material_audit):
    for mesh in material_audit['meshes']:
        for material in mesh['materials']:
            base = material['properties'].get('BaseTexture')
            if isinstance(base, str) and base.lower() in ALBEDO_SWAP and 'Additive' not in material['shader']:
                material['properties']['SourceBaseTexture'] = base
                material['properties']['BaseTexture'] = ALBEDO_SWAP[base.lower()]


def LoadFunctions(path):
    tree = ast.parse(Path(path).read_text(encoding='utf-8-sig'))
    module = ast.Module(body=[n for n in tree.body if isinstance(n, (ast.Import, ast.ImportFrom, ast.FunctionDef))], type_ignores=[])
    scope = {}
    exec(compile(module, path, 'exec'), scope)
    return scope


def Main():
    binary = LoadFunctions('Tools/Blender/prepare_isd_i.py')['Audit']
    materials = LoadFunctions('Tools/Blender/MC80Independence/AuditMaterials.py')['Audit']
    files = {p.name.lower(): p for p in (SOURCE / 'TEXTURES').iterdir() if p.is_file()}
    audits, missing, absent_bones = {}, {}, {}
    for variant, path in VARIANTS.items():
        audit = binary(path)
        audit['file'] = str(path)
        audit['sha256'] = hashlib.sha256(path.read_bytes()).hexdigest()
        audit['material_audit'] = materials(path)
        SwapAlbedos(audit['material_audit'])
        audit['textures'] = {}
        names = {b['name'].lower() for b in audit['bones']}
        absent_bones[variant] = [b for b in REQUIRED_BONES[variant] if b.lower() not in names]
        target = OUTPUT / variant / 'Textures'
        target.mkdir(parents=True, exist_ok=True)
        refs = sorted({value for mesh in audit['material_audit']['meshes'] for material in mesh['materials']
                       for value in material['properties'].values()
                       if isinstance(value, str) and re.search(r'(?i)\.(dds|tga)$', value)})
        for name in refs:
            key = name.lower()
            alternates = [key, str(Path(key).with_suffix('.dds')), str(Path(key).with_suffix('.tga'))]
            found = next((files[k] for k in alternates if k in files), None)
            if found is None:
                missing.setdefault(variant, []).append(name)
                continue
            image = Image.open(found).convert('RGBA')
            stem = variant + '_' + found.stem
            image.save(target / (stem + '.png'))
            assert Image.open(target / (stem + '.png')).convert('RGBA').tobytes() == image.tobytes()
            ImageOps.invert(image.getchannel('A')).save(target / (stem + '_TeamMask.png'))
            audit['textures'][name] = dict(source=str(found), sha256=hashlib.sha256(found.read_bytes()).hexdigest(), stem=stem,
                                           size=list(image.size), alpha=list(image.getchannel('A').getextrema()))
        audits[variant] = audit
    (OUTPUT / 'SourceAudit.json').write_text(json.dumps(dict(variants=audits, missing=missing, absent_bones=absent_bones), indent=2), encoding='utf-8')
    print(json.dumps({v: dict(bones=len(a['bones']), meshes=len(a['material_audit']['meshes']),
                              shaders=sorted({m['shader'] for mesh in a['material_audit']['meshes'] for m in mesh['materials']}),
                              multiSlot=[m['name'] for m in a['material_audit']['meshes'] if len(m['materials']) > 1],
                              textures=len(a['textures'])) for v, a in audits.items()}
                     | dict(missing=missing, absent_bones=absent_bones), indent=1))


if __name__ == '__main__':
    Main()
