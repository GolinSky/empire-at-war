"""Extract the vanilla Aggressor (Krayt_Class_Destroyer) sources and flatten them into one geometry file.

Run from the repository root: python Tools/Blender/Aggressor/Prepare.py <work folder outside the repository>
Reads the Forces of Corruption archives only. Writes <work>/src (ALO, DDS), <work>/Source.json (provenance, bones,
triangle counts, hashes) and <work>/Geometry.json (hull-space triangles with source normals and UVs, sockets).
The hull ALO has no weapon or shield generator art: hardpoints_underworld.xml attaches five separate models
(Model_To_Attach) at the HP_*_Bone sockets, so they are placed here at those bones.
"""
import json
import sys
from pathlib import Path
import numpy as np

sys.path.insert(0, 'Tools/AloImport')
import source_audit as audit  # noqa: E402

GAME = Path('D:/SteamLibrary/steamapps/common/Star Wars Empire at War/corruption/Data')
HULL = 'uv_kraytclassdestroyer.alo'
ATTACHMENTS = {  # attached model -> (object name, attachment bone) from hardpoints_underworld.xml
    'uv_kraytclassdestroyer_hp_ion_00.alo': ('IonMegaCannon', 'HP_Ion_00_Bone'),
    'uv_kraytclassdestroyer_hp_sw_00.alo': ('PlasmaMegaCannon', 'HP_SW_00_Bone'),
    'uv_kraytclassdestroyer_hp_lc_l_00.alo': ('TurbolaserLeft', 'HP_LC_L_00_Bone'),
    'uv_kraytclassdestroyer_hp_lc_r_00.alo': ('TurbolaserRight', 'HP_LC_R_00_Bone'),
    'uv_kraytclassdestroyer_hp_shld_00.alo': ('ShieldGenerator', 'HP_Shld_00_Bone'),
}
TEXTURES = ('uv_kraytclassdestroyer.dds', 'uv_kraytclassdestroyer_b.dds', 'w_buildinglights_2.dds')
HULL_MESHES = {'UV_Krayt-ClassDestroyer': 'Hull', 'Lighting': 'Lights'}
SOCKETS = ('HP_Ion_00_Bone', 'HP_SW_00_Bone', 'HP_LC_L_00_Bone', 'HP_LC_R_00_Bone', 'HP_Shld_00_Bone', 'HP_E_Bone',
           'HP_E_MainEngines', 'MuzzleA_00', 'MuzzleA_01', 'MuzzleB_00', 'MuzzleB_01')


def world_matrices(bones):
    result = []
    for bone in bones:
        local = np.vstack([np.array(bone['matrix']).reshape(3, 4), [0, 0, 0, 1]])
        result.append(local if bone['parent_index'] == 0xffffffff else result[bone['parent_index']] @ local)
    return result


def flatten(mesh, matrix):
    """Triangles as corners (position, normal, uv); source winding is checked against the source normals."""
    corners, flipped, agree = [], 0, 0
    for slot in mesh['materials']:
        positions = np.c_[np.array(slot['positions']), np.ones(len(slot['positions']))] @ matrix.T
        normals = np.array(slot['normals']) @ matrix[:3, :3].T
        for i in range(0, len(slot['triangles']), 3):
            index = slot['triangles'][i:i + 3]
            p = positions[index, :3]
            face = np.cross(p[1] - p[0], p[2] - p[0])
            if face @ normals[index].sum(0) < 0:
                flipped += 1
            else:
                agree += 1
            corners.append([[*p[k], *normals[index[k]], *slot['uvs'][index[k]]] for k in range(3)])
    return corners, agree, flipped


def main():
    work = Path(sys.argv[1])
    source = work / 'src'
    source.mkdir(parents=True, exist_ok=True)
    archives = {kind: audit.meg_index(GAME / f'{kind}.meg') for kind in ('models', 'textures')}
    provenance = {}
    for kind, folder, names in (('models', 'data/art/models/', (HULL, *ATTACHMENTS)), ('textures', 'data/art/textures/', TEXTURES)):
        for name in names:
            data, evidence = audit.read_meg_member(archives[kind], folder + name)
            (source / name).write_bytes(data)
            provenance[name] = evidence

    hull = audit.audit_alo(source / HULL, 'hull', include_geometry=True)
    world = world_matrices(hull['bones'])
    bones = {bone['name']: world[bone['index']] for bone in hull['bones']}
    owner = {row['object_index']: row['bone_index'] for row in hull['connections']}
    meshes, winding = {}, {}
    for mesh in hull['meshes']:
        if mesh['name'] in HULL_MESHES:
            name = HULL_MESHES[mesh['name']]
            meshes[name], *winding[name] = flatten(mesh, world[owner[mesh['object_index']]])
    for file, (name, bone) in ATTACHMENTS.items():
        part = audit.audit_alo(source / file, name, include_geometry=True)
        part_world = world_matrices(part['bones'])
        (mesh,) = part['meshes']
        (connection,) = [row for row in part['connections'] if row['object_index'] == mesh['object_index']]
        meshes[name], *winding[name] = flatten(mesh, bones[bone] @ part_world[connection['bone_index']])
    counts = {name: len(rows) for name, rows in meshes.items()}
    skipped = {mesh['name']: sum(s['triangleCount'] for s in mesh['materials'])
               for mesh in hull['meshes'] if mesh['name'] not in HULL_MESHES}
    sockets = {name: bones[name][:3, 3].tolist() for name in SOCKETS}
    (work / 'Geometry.json').write_text(json.dumps(dict(meshes=meshes, sockets=sockets)), encoding='utf-8')
    report = dict(provenance=provenance, triangles=counts, excluded=skipped, sockets=sockets,
                  winding_agree_flipped=winding)
    (work / 'Source.json').write_text(json.dumps(report, indent=1), encoding='utf-8')
    print(json.dumps(dict(triangles=counts, total=sum(counts.values()), excluded=skipped, winding=winding), indent=1))
    points = np.array([c[:3] for rows in meshes.values() for t in rows for c in t])
    print('bounds', points.min(0), points.max(0))


if __name__ == '__main__':
    main()
