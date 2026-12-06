# Nebula Hazard (vanilla EaW nebula prop)

- Source: base game `GameData/Data/models.meg::DATA/ART/MODELS/W_NEBULA00.ALO` (SpaceProps `Nebula Medium`, `Is_Nebula`, obstacle radius 570). Ion variants `W_NEBULA0x_ION.ALO` are the same GeoSphere with `w_nebula_wrap_blue` + `p_nebula_inside` particle.
- Mesh: one `GeoSphere01`, 2000 unwelded triangles, `Nebula.fx`; source extent ~1090 × 1080 × 740 (Z-up) → height/width 0.68.
- Material: `BaseTexture w_nebula_wrap.tga`, `UVScrollRate 0.001`, `DistortionScale 25`, `SFreq 0.002`, `TFreq 0.05`. Textures `W_NEBULA_WRAP(_BLUE).DDS` from `textures.meg`, 512² DXT1, no alpha → additive.
- Run `python Tools/Blender/NebulaHazard/Convert.py` (Pillow; no Blender) → `Assets/Art/Models/Vfx/NebulaHazard/NebulaHazardSphere.obj` (Y-up, X/Z in [-1, 1]) and `Assets/Art/Textures/Vfx/NebulaHazard/NebulaWrap(Ion).png`.
- Then **Tools → Empire At War → Build Space Hazard Visuals** → `NebulaHazard.mat` / `IonStormHazard.mat` on `EmpireAtWar/NebulaHazardSphere`, `SpaceHazard.prefab` with one `Sphere` renderer.
- Runtime: `HazardCloud.Configure` scales the sphere to the round zone radius ×1.08 (silhouette fade) and clamps its height into `HazardFloor`/`HazardCeiling`.
