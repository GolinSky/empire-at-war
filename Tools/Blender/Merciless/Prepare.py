"""Extract the vanilla Merciless art and prove that it only repaints the Aggressor.

Run from the repository root: python Tools/Blender/Merciless/Prepare.py <work folder outside the repository>
Reads the Forces of Corruption archives only. Writes <work>/src (ALO, DDS) and <work>/Source.json (provenance, checks).
Every triangle of the hero hull and turrets must exist in the Aggressor source with the same positions and UVs, and the
normal map must have the same RGB: the Unity build then reuses the Aggressor mesh, normal map and baked AO.
"""
import json
import sys
from pathlib import Path
import numpy as np
from PIL import Image

sys.path.insert(0, 'Tools/AloImport')
import source_audit as audit  # noqa: E402

GAME = Path('D:/SteamLibrary/steamapps/common/Star Wars Empire at War/corruption/Data')
SHIP = 'uv_kraytclassdestroyer'
# hero model, mesh -> Aggressor model, mesh
PAIRS = (
    ((f'{SHIP}_tyber.alo', 'basemesh'), (f'{SHIP}.alo', 'UV_Krayt-ClassDestroyer')),
    ((f'{SHIP}_tyber.alo', 'Lighting'), (f'{SHIP}.alo', 'Lighting')),
    ((f'{SHIP}_hp_lc_l_00_tyber.alo', 'HP_LC_L_00'), (f'{SHIP}_hp_lc_l_00.alo', 'HP_LC_L_00')),
    ((f'{SHIP}_hp_lc_r_00_tyber.alo', 'HP_LC_R_00'), (f'{SHIP}_hp_lc_r_00.alo', 'HP_LC_R_00')),
)
TEXTURES = (f'{SHIP}_tyber.dds', f'{SHIP}_b_tyber.dds', f'{SHIP}_b.dds')


def triangles(path, mesh_name):
    """Sorted corners (position, uv) of every triangle, so vertex and index order do not matter."""
    model = audit.audit_alo(path, mesh_name, include_geometry=True)
    (mesh,) = [m for m in model['meshes'] if m['name'] == mesh_name]
    rows = set()
    for slot in mesh['materials']:
        corners = np.c_[slot['positions'], slot['uvs']].round(3) + 0.0
        for index in np.array(slot['triangles']).reshape(-1, 3):
            rows.add(tuple(sorted(tuple(corners[i]) for i in index)))
    return rows


def main():
    work = Path(sys.argv[1])
    source = work / 'src'
    source.mkdir(parents=True, exist_ok=True)
    archives = {kind: audit.meg_index(GAME / f'{kind}.meg') for kind in ('models', 'textures')}
    provenance = {}
    models = sorted({file for pair in PAIRS for file, _ in pair})
    for kind, folder, names in (('models', 'data/art/models/', models), ('textures', 'data/art/textures/', TEXTURES)):
        for name in names:
            data, evidence = audit.read_meg_member(archives[kind], folder + name)
            (source / name).write_bytes(data)
            provenance[name] = evidence
    counts = {}
    for (hero_file, hero_mesh), (base_file, base_mesh) in PAIRS:
        hero, base = triangles(source / hero_file, hero_mesh), triangles(source / base_file, base_mesh)
        assert hero == base, f'{hero_file}/{hero_mesh}: {len(hero ^ base)} triangles differ from the Aggressor'
        counts[f'{hero_file}/{hero_mesh}'] = len(hero)
    normals = [np.asarray(Image.open(source / name).convert('RGB')) for name in TEXTURES[1:]]
    assert np.array_equal(*normals), 'the hero normal map differs from the Aggressor'
    (work / 'Source.json').write_text(json.dumps(dict(provenance=provenance, equal_triangles=counts), indent=1), encoding='utf-8')
    print('SAME_GEOMETRY', counts)


if __name__ == '__main__':
    main()
