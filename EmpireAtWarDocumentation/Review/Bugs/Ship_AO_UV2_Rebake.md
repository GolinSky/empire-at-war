---
category: Bugs
status: review
acceptance: pending-user
created: 2026-12-10
---
# Ship AO UV2 Rebake

## Goal

- Replace the 103 AO maps baked on UV0 (2026-12-09 batch) with bakes on a unique UV2, so each texel belongs to one surface.

## Decision

- User 2026-12-10: re-bake on UV2 (over dropping the 26 worst maps).
- Why: UV0 texel sharing per material was ≤2× on 34 maps, 2–6× on 43, >6× or tiled on 26 (stations, satellites, Xyston M037, Corellian Corvette, …).

## Implementation

- [x] `_OcclusionUV` switch in Ship Lit / Ship Wreck; UV2 passed through lit and wreck passes (`TEXCOORD10` / `TEXCOORD12`).
- [x] UV2 layout + import postprocessor + raycast baker → [[AssetPipeline/Guides/SHIP_AO_BAKE]].
- [x] 219 live + wreck materials flagged `_OcclusionUV = 1`; strengths unchanged (0.65 / 1).
- [x] Layout: 97 groups, 513 meshes, 150 models reimported, 6 mesh assets unwrapped.
- [x] Bake: 103 maps at 512 px, 4 min 11 s.

## Verification

- Scripts compile; Ship Lit and Ship Wreck shaders report no errors.
- UV2 texel sharing per material ≤ 1.0× on all 103 (was up to 280× on UV0).
- CPU AO-only renders of Resurgent, Titan, ISDI: contact shadows at superstructure steps, open plating white.
- Tests not run (none requested). Related: `WreckMaterialSyncTests` (`Health`), `CisStationImportTests`, `TartanTests` (`Ships`).

## TODO

- [ ] User battle check: AO reads right on hulls, stations, satellites, wrecks.
- Possible follow-up (not in scope): older UV0 AO maps outside this batch (ISDI hull plating looks blotchy) may share texels too; audit before re-flagging.

## Reusable guidance

- [[AssetPipeline/Guides/SHIP_AO_BAKE]]
