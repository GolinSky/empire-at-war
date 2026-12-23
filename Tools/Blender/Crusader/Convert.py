"""Convert the Crusader ALO to a verified FBX in its own background Blender 3.6.23 process.

Run from the repository root after Prepare.py: python -B Tools/Blender/Crusader/Convert.py
Rebuilds per-mesh materials from the binary audit, then runs the shared exporter Tools/Blender/export_isd_i.py, which
round-trips the FBX and asserts geometry. Writes Crusader.blend, Crusader.fbx, Report.json and Conversion.log to CRUSADER_WORK.
"""
import json
import os
import subprocess
from pathlib import Path

WORK = Path(os.environ.get('CRUSADER_WORK', 'Temp/CrusaderImport')).resolve()
BLENDER = Path(os.environ['LOCALAPPDATA']) / 'AI-Tools/Blender/blender-3.6.23-windows-x64/blender.exe'

# Hidden muzzle flashes and Plane01 use Default.fx / alDefault.fx, which the ALAMO add-on does not list.
REPAIR = '''
for material in list(bpy.data.materials):
    if material.users == 0:
        bpy.data.materials.remove(material)
for record in AUDIT['material_audit']['meshes']:
    obj = next(o for o in scene.objects if o.type == 'MESH' and o.name == record['name'])
    (definition,) = record['materials']
    if not obj.hide_render and definition['shader'] != 'MeshShadowVolume.fx':
        assert len(obj.data.polygons) == definition['triangleCount'], obj.name
    obj.data.materials.clear()
    material = bpy.data.materials.new('Crusader_' + record['name'])
    helper = definition['shader'] in ('Default.fx', 'alDefault.fx')
    material.shaderList.shaderList = 'MeshCollision.fx' if helper else definition['shader']
    material['EaWSourceShader'] = definition['shader']
    material.BaseTexture = definition['properties'].get('BaseTexture', 'None')
    if 'Bump' in definition['shader']:
        material.NormalTexture = definition['properties']['NormalTexture']
    obj.data.materials.append(material)
'''

WRAPPER = '''
import sys, traceback
try:
    exec(compile(open(CODE_PATH, encoding='utf-8').read(), CODE_PATH, 'exec'), {'__name__': '__crusader__'})
    print('CONVERT_OK', flush=True)
except BaseException:
    traceback.print_exc()
    print('CONVERT_FAILED', flush=True)
'''


def Main():
    audit = json.loads((WORK / 'SourceAudit.json').read_text(encoding='utf-8'))['audit']
    anchor = "rig = next(o for o in scene.objects if o.type == 'ARMATURE')"
    exporter = Path('Tools/Blender/export_isd_i.py').read_text(encoding='utf-8')
    assert exporter.count(anchor) == 1
    body = WORK / 'ConvertBody.py'
    body.write_text(f'VARIANT="Crusader"\nSOURCE={audit["file"]!r}\nAUDIT={audit!r}\nOUTPUT={WORK.as_posix()!r}\n'
                    + exporter.replace(anchor, REPAIR + '\n' + anchor)
                    + "\nopen(OUTPUT + '/Report.json', 'w').write(json.dumps(dict(materials=materials, bone_error=bone_error, "
                      "geometry_error=geometry_error, before=before), indent=1))\n", encoding='utf-8')
    run = WORK / 'ConvertRun.py'
    run.write_text(f'CODE_PATH = {body.as_posix()!r}\n' + WRAPPER, encoding='utf-8')
    log = WORK / 'Conversion.log'
    with log.open('w', encoding='utf-8') as stream:
        subprocess.run([str(BLENDER), '-b', '--python', str(run)], stdout=stream, stderr=subprocess.STDOUT, timeout=600)
    text = log.read_text(encoding='utf-8', errors='replace')
    if 'CONVERT_OK' not in text:
        raise SystemExit(text[-4000:])
    report = json.loads((WORK / 'Report.json').read_text(encoding='utf-8'))
    print('bone error', report['bone_error'], 'geometry error', report['geometry_error'],
          'bounds', report['before']['bounds_min'], report['before']['bounds_max'])
    print({k: (v['triangles'], v['hidden'], v['materials']) for k, v in report['before']['meshes'].items()})


if __name__ == '__main__':
    Main()
