# Unit dialogue

- Extracted source: `F:/Temp_audio/Empire_Rebellion_Audio/Audio`.
- Source catalog: `F:/Temp_audio/Empire_Rebellion_Audio/audio_catalog.csv`.
- Imported clips: `Assets/Audio/Voices/UnitDialogue/<Faction>/<VoiceSet>/`.
- Mapping asset: `Assets/Settings/Data/Models/Audio/ShipSfxData.asset`.
- `UnitDialogueManifest.json` records exact source paths, SHA-256 hashes, subtitles and typed assignments.
- 708 WAVs / 21,635,002 source bytes; original filenames preserved.
- Import: mono, Vorbis quality 0.5, compressed in memory, preloaded, original sample rate.

## Routing

- `AudioDialogShipComponent` reads its injected `IUnitTypeFacade` once during construction.
- `ShipSfxData.GetVoiceSet(faction, unitType)` chooses a typed ship/squadron override, then the faction default.
- Generic Empire/Rebellion replies use `Unit_Select_*_Field`, `Unit_Move_*_Field` and `Unit_Attack_*_Field`.
- Specific ship sets: Victory variants, ISD I/II/III, Acclamator Assault, Tartan, Nebulon-B, Corellian Corvette, Sundered Heart (Captain Antilles), Mon Calamari/Home One/MC80 Independence, MC30c and Assault Frigate Mk II.
- Specific squadron sets: TIE Fighter, TIE Bomber, TIE Interceptor, X-Wing and Y-Wing.
- Unmatched units use their faction's generic officer; Republic/Separatist defaults remain unchanged.
- Executor uses the generic Empire officer: the extracted Executor set contains Vader speech and reprimands.
- Empire alarms share 11 combat lines from generic, ship, squadron, station and hero recordings.
- Rebellion alarms share eight combat lines from the generic officer, Assault Frigate, X-wing, Alliance Shuttle and Rebel space station.
- Each enemy-detection request can play one line through the shared voice channel and its two-second cooldown. The picker avoids replaying the last alarm when alternatives are available.
- Damage data uses short faction fighter damage reports; the damage property currently has no runtime consumer.
- Original XML events determine actions. `VSD` filenames belong to Star Destroyer events; `STD` filenames belong to Victory events.

## Verification

- 2026-11-01: all 682 imported clips referenced by the saved mapping asset; source hashes and importer settings verified.
- 15 ship overrides and 5 squadron overrides; every action reference resolves.
- Republic/Separatist voice arrays and all unrelated SFX values match the pre-change asset.
- Unity compilation completed without errors; Console reported zero errors after import/save.
- Tests not run under the local execution override. In-game listening acceptance remains pending.

## Underworld

- Source: Forces of Corruption `sfx2d_english.meg` (the 2026-10-26 collection skips most Zann Consortium lines); events from `SFXEVENTS_EXP_UNITSSPACE.XML` and `SFXEVENTS_EXP_HUD.XML`.
- `UnderworldVoiceManifest.json`: 533 clips with event, archive member, SHA-256, subtitle, and every row assignment.
- Apply: `unity command script run --file Tools/Audio/ApplyUnderworldVoices.cs --entry UnderworldVoices.Apply --timeout 500`; check with `--entry UnderworldVoices.Verify`. Run both again after a unit build script created its `ShipSfxData` row from a donor.
- Merciless = Tyber Zann's space lines (`TYS`, `Unit_*_Tyber_Zann_Space` in `SFXEVENTS_EXP_UNITSHEROES.XML`). Its vanilla build-complete event uses his land voice, so `ready` is the space line `0108`.
- Hero fighters: Hound's Tooth = Bossk (`BSK_*`, 15 clips, no subtitles in the source), IG-2000 = IG-88 (`U000_IG8*`, 44 clips); select, move and attack events from `SFXEVENTS_EXP_UNITSHEROES.XML`, `ready` = the first selection line.
- Kandosii = the Keldabe set (`KAD`): Awakening of the Rebellion's `Unit_Select_Kandosii` uses the same lines.
- Dor'bulla and Qunaalac = the mod's Dor'bulla recordings, Bloodstar = its own (Awakening of the Rebellion, `Data/Audio/UnitVO`, loose 44.1 kHz files, no subtitles, about 3 dB quieter than the vanilla sets); alarm = the `Health_Low_Warning` and `Health_Critical_Warning` lines.
- Tagge Battlecruiser = the Aggressor set (the mod uses Imperial Star Destroyer lines); Mandalorian Keldabe (dock) = the Keldabe set.
- Aggressor = vanilla `Krayt_Class_Destroyer` (`KCD`); Assault Fighter = `Pirate_Fighter` (`PFP`).
- Vanilla has no Underworld field officer. The faction default reuses 18 Keldabe lines without a ship name.
- The select events of Crusader, Vengeance and Keldabe list samples `0103`/`0104` twice; their text ids belong to `0101`/`0102`, which are used here.
- `U000_TYB3304_ENG.wav` ("Everyone has a price.", `GUI_Select_Underworld_SFX`) is the menu faction sound: the `Underworld` row of `InterfaceSfxData.factionSelections`.
