"""Stage the converted AotR Lucrehulk hull and turret FBX files and their textures into Assets/, and write per-material build rows.

Run from the repository root after Convert.py: python Tools/Blender/LucrehulkReplacement/Stage.py
Writes Tools/Blender/LucrehulkReplacement/<Variant>Materials.json: Blender material -> source shader, textures and tints.
Effect shaders (additive, engine-glow "shield") get *_Additive.png with alpha = max(R, G, B), as the ISD I import;
their plain PNG is copied only when an opaque material also uses it. Turret textures that are byte-identical to an
already staged hull texture reuse the hull stem (the quad turret samples the hull's engine-section atlas).
"""
import json
import shutil
from pathlib import Path
from PIL import Image, ImageChops

TASK = Path('Temp/LucrehulkImport')
TOOLS = Path('Tools/Blender/LucrehulkReplacement')
HELPER_SHADERS = ('MeshShadowVolume.fx', 'MeshCollision.fx')
VARIANTS = ('Lucrehulk', 'LucrehulkQuadTurret', 'LucrehulkVenatorTurret')
audit = json.loads((TASK / 'SourceAudit.json').read_text(encoding='utf-8'))['variants']


def Staged(stem):
    owner = next(v for v in sorted(VARIANTS, key=len, reverse=True) if stem.startswith(v + '_'))
    return TASK / owner / 'Textures' / f'{stem}.png'


def Reuse(variant, stem):
    """Hull stem for a turret texture with identical pixels, else the turret's own stem."""
    if stem is None or variant == 'Lucrehulk':
        return stem
    hull = 'Lucrehulk_' + stem[len(variant) + 1:]
    same = (TASK / 'Lucrehulk' / 'Textures' / f'{hull}.png').exists() and         Staged(hull).read_bytes() == Staged(stem).read_bytes()
    return hull if same else stem

for variant in VARIANTS:
    report = json.loads((TASK / variant / 'Report.json').read_text(encoding='utf-8'))
    # All parts belong to the one existing Lucrehulk ship folder.
    model_dir = Path('Assets/Art/Models/SeparatistShips/Lucrehulk')
    texture_dir = Path('Assets/Art/Textures/Models/SeparatistShips/Lucrehulk')
    model_dir.mkdir(parents=True, exist_ok=True)
    texture_dir.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(TASK / variant / f'{variant}.fbx', model_dir / f'{variant}.fbx')

    # Blender mesh names follow audit order with .001 suffixes for repeats; each mesh has one material slot here.
    source_by_mesh, counts = {}, {}
    for mesh in audit[variant]['material_audit']['meshes']:
        index = counts.get(mesh['name'], 0)
        counts[mesh['name']] = index + 1
        assert len(mesh['materials']) == 1, mesh['name']
        source_by_mesh[mesh['name'] if index == 0 else f"{mesh['name']}.{index:03}"] = mesh['materials'][0]
    by_name = {m['name']: m for m in report['materials']}
    rows = []
    for mesh_name, mesh in report['before']['meshes'].items():
        (material_name,) = mesh['materials']
        record, source = by_name[material_name], source_by_mesh[mesh_name]
        assert record['shader'] == source['shader'], (mesh_name, record['shader'], source['shader'])
        props = source['properties']
        base, normal = Reuse(variant, record['base']), Reuse(variant, record['normal'])
        rows.append(dict(name=material_name, mesh=mesh_name, shader=record['shader'], base=base,
                         normal=normal, hidden=mesh['hidden'],
                         diffuse=props.get('Diffuse'), color=props.get('Color')))
    (TOOLS / f'{variant}Materials.json').write_text(json.dumps(rows, indent=1), encoding='utf-8')

    stems = set()
    for row in rows:
        if row['shader'] in HELPER_SHADERS or row['base'] is None:
            continue
        if 'Additive' in row['shader'] or 'Shield' in row['shader']:
            image = Image.open(Staged(row['base'])).convert('RGBA')
            red, green, blue, _ = image.split()
            image.putalpha(ImageChops.lighter(ImageChops.lighter(red, green), blue))
            image.save(texture_dir / f"{row['base']}_Additive.png")
            continue
        stems.add(row['base'])
        if row['normal']:
            stems.add(row['normal'])
    for stem in sorted(stems):
        if not (texture_dir / f'{stem}.png').exists() or stem.startswith(variant + '_'):
            shutil.copyfile(Staged(stem), texture_dir / f'{stem}.png')
    print(variant, 'materials', len(rows), 'textures', len(stems),
          'tints', sorted({tuple(round(c, 2) for c in r['diffuse'][:3]) for r in rows if r['diffuse']}))
