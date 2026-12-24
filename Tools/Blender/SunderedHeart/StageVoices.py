"""Copies Captain Antilles' select, move and attack lines into the project and records them in Tools/Audio/UnitDialogueManifest.json.

  python Tools/Blender/SunderedHeart/StageVoices.py

Source: the extracted Empire at War audio named by the manifest (sourceRoot, sourceCatalog). Alarm and damage lines are the
shared Rebel ones of the Corellian Corvette. Guard and Energy Flux lines wait for the abilities. Safe to rerun.
"""
import csv
import hashlib
import json
import shutil
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
MANIFEST = ROOT / 'Tools/Audio/UnitDialogueManifest.json'
TARGET = 'Assets/Audio/Voices/UnitDialogue/Rebellion/Antilles/'
EVENTS = {'selection': 'Unit_Select_Antilles', 'move': 'Unit_Move_Antilles', 'attack': 'Unit_Attack_Antilles'}
DONOR_SET, NAME, UNIT = 'Corvette', 'Antilles', 'SunderedHeart'

manifest = json.loads(MANIFEST.read_text(encoding='utf-8'))
source_root = Path(manifest['sourceRoot'])
with open(source_root / manifest['sourceCatalog'], encoding='utf-8-sig', newline='') as catalog:
    rows = [row for row in csv.DictReader(catalog) if row['event'] in EVENTS.values()]

actions, clips = {}, []
(ROOT / TARGET).mkdir(parents=True, exist_ok=True)
for action, event in EVENTS.items():
    lines = sorted((row for row in rows if row['event'] == event), key=lambda row: row['filename'])
    assert len(lines) == 6, (event, len(lines))
    actions[action] = [TARGET + row['filename'] for row in lines]
    for row in lines:
        source = source_root / row['output_path']
        assert hashlib.sha256(source.read_bytes()).hexdigest() == row['sha256'], source
        shutil.copyfile(source, ROOT / TARGET / row['filename'])
        clips.append(dict(asset=TARGET + row['filename'], source=row['output_path'], sha256=row['sha256'], subtitle=row['subtitle']))

donor = next(s for s in manifest['sets'] if s['faction'] == 'Rebellion' and s['name'] == DONOR_SET)
actions.update({action: donor['actions'][action] for action in ('alarm', 'damage')})
manifest['sets'] = [s for s in manifest['sets'] if s['name'] != NAME]
manifest['sets'].insert(next(i for i, s in enumerate(manifest['sets']) if s is donor) + 1,
                        dict(faction='Rebellion', name=NAME, category='ships', units=[UNIT], actions=actions))
manifest['clips'] = [c for c in manifest['clips'] if not c['asset'].startswith(TARGET)] + clips
with open(MANIFEST, 'w', encoding='utf-8', newline='\n') as output:
    json.dump(manifest, output, indent=2, ensure_ascii=False)
    output.write('\n')
print(len(clips), 'clips')
