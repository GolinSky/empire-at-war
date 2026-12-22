"""Extract and audit the vanilla Pirate Interceptor Frigate hull, its three weapon parts and their textures.

Run from the repository root: python Tools/Blender/InterceptorFrigate/Prepare.py
Reads the Forces of Corruption and base game MEG archives (read-only). Writes Temp/BlenderConversion/InterceptorFrigate/
{Source,Textures,Audit.json} and Tools/Blender/InterceptorFrigate/Evidence/Provenance.json.
"""
import hashlib
import json
import sys
from pathlib import Path
from PIL import Image, ImageChops

sys.path.insert(0, 'Tools/AloImport')
from source_audit import audit_alo, meg_index, read_meg_member

GAME = Path('D:/SteamLibrary/steamapps/common/Star Wars Empire at War')
# Expansion data overrides the base game; the weapon parts and hull textures exist only in the base game.
ARCHIVES = [GAME / 'corruption/Data/models.meg', GAME / 'corruption/Data/textures.meg',
            GAME / 'GameData/Data/models.meg', GAME / 'GameData/Data/textures.meg']
WORK = Path('Temp/BlenderConversion/InterceptorFrigate')
MODELS = {'Hull': 'nv_pirate_frigate.alo', 'Front': 'nv_pirate_frigate_hp00_f.alo',
          'Left': 'nv_pirate_frigate_hp00_b-l.alo', 'Right': 'nv_pirate_frigate_hp00_b-r.alo'}
# Source texture -> project texture stem.
TEXTURES = {'nv_pirate_frigate2': 'InterceptorFrigate_Hull', 'nv_pirate_frigate_bump': 'InterceptorFrigate_Hull_Normal',
            'nv_girders00': 'InterceptorFrigate_Girders', 'nv_sandcrawler_glow': 'InterceptorFrigate_Window'}


def Main():
    source, textures = WORK / 'Source', WORK / 'Textures'
    source.mkdir(parents=True, exist_ok=True)
    textures.mkdir(parents=True, exist_ok=True)
    indexes = [meg_index(path) for path in ARCHIVES]

    def Extract(member):
        index = next(i for i in indexes if member in i['members'])
        data, _ = read_meg_member(index, member)
        path = source / Path(member).name
        path.write_bytes(data)
        return path, dict(archive=str(index['path']), member=member, sha256=hashlib.sha256(data).hexdigest())

    audit = dict(models={}, textures={})
    for part, name in MODELS.items():
        path, origin = Extract('data/art/models/' + name)
        audit['models'][part] = dict(origin, **audit_alo(path, part))
    for name, stem in TEXTURES.items():
        path, origin = Extract(f'data/art/textures/{name}.dds')
        image = Image.open(path).convert('RGBA')
        audit['textures'][stem] = dict(origin, size=image.size, alpha=image.getchannel('A').getextrema())
        if stem == 'InterceptorFrigate_Hull':
            # Source alpha is the MeshBumpColorize mask: painted areas that take the owner's color.
            mask = image.getchannel('A')
            mask.save(textures / 'InterceptorFrigate_Hull_TeamMask.png')
            audit['teamMaskCoverage'] = sum(mask.histogram()[128:]) / (mask.width * mask.height)
        elif stem == 'InterceptorFrigate_Window':
            red, green, blue, _ = image.split()
            image.putalpha(ImageChops.lighter(ImageChops.lighter(red, green), blue))
        if stem.startswith('InterceptorFrigate_Hull'):
            image = image.convert('RGB')
        image.save(textures / (stem + '.png'))
    (WORK / 'Audit.json').write_text(json.dumps(audit, indent=1, default=str), encoding='utf-8')
    evidence = {**{k: {f: v[f] for f in ('archive', 'member', 'sha256')} for k, v in audit['models'].items()}, **audit['textures'],
                'teamMaskCoverage': audit['teamMaskCoverage']}
    Path('Tools/Blender/InterceptorFrigate/Evidence/Provenance.json').write_text(json.dumps(evidence, indent=1), encoding='utf-8')
    print({part: len(model['meshes']) for part, model in audit['models'].items()}, {k: v for k, v in audit['textures'].items()},
          'team mask', audit['teamMaskCoverage'])


if __name__ == '__main__':
    Main()
