# NOTES — Trees agent, phase 2 / 2b realism

## What it does
- **Conifers**: procedural spruce/fir/snag meshes (`ConiferGen` in `Forest.cs`), each one a tapered bark trunk with a root flare
  and dead stubs, plus alpha-cut branch cards that use a 2x2 needle atlas. The atlas was rendered from Poly Haven `fir_sapling`:
  top-view "star" sprays and side-view sprays. There are 8 variants: SpruceTall, SpruceMid, FirFull, Young, SpruceSparse, Snag
  (dead), and the undergrowth variants Sapling and Bush. Each has 3 LODs: full cards, then fewer cards, then drooping "umbrella"
  layers. Triangle counts are about 1.07k/150/58 for the tallest tree and 320–1000 for the others at LOD0.
- **Rendering**: `ForestRenderer` uses GPU instancing (`Graphics.RenderMeshInstanced`) with one batch per 96 m cell × variant ×
  LOD × submesh. The LOD is picked per tree from its distance to the active view camera: LOD0 < 52 m, LOD1 < 115 m,
  LOD2 < 215 m. Those swap distances sit deep in the volumetric fog (MFP ~70 m). Undergrowth is culled at 80 m, has no LOD2 and
  is drawn **only for the main view camera** (mirrors skip it). Shadows come from LOD0 and from the LOD1 of large trees.
  `LightProbeUsage.BlendProbes` is used so the HDRP sky ambient applies.
- **Undergrowth**: 0–4 saplings or seedlings around each trunk (denser near the road), plus a broken fringe of young firs 4.6–9.5 m
  from the road edge, with Perlin gaps.
- **Debris**: Poly Haven stumps, a fallen dead trunk, dry branch piles and pine roots. These are LODGroup prefabs (crossfade) with
  2 LODs decimated in Blender (`Tools~/process_debris.py`). About 1k are scattered; roots sit at the base of trees near the road.
- **Last run**: 11,308 trees + 7,214 undergrowth in 64 cells + 991 debris.

## Files
- `Assets/Scripts/World/Forest.cs` — `Forest.Build`, `TreePositions`, `TreeCount` (contract kept), `ConiferGen`, `ForestRenderer`.
- `Assets/Editor/Trees/TreesSetup.cs` — `DarkRoad.EditorTools.TreesSetup.Run()` (idempotent, menu `DarkRoad/Trees Setup`). It:
  - sets texture import settings (the needle atlas uses mip *alpha-coverage preservation* at 0.45, so cards don't thin out at a distance);
  - creates the HDRP/Lit materials `Resources/Trees/Trees_Bark|Trees_BarkDead|Trees_Needles|Trees_NeedlesDead.mat`. Bark has
    diff/normal/mask maps. Needles use alpha-clip 0.45, double-sided (normal mode None) and **Translucent** with the HDRP
    *Foliage* diffusion profile (thickness 0.35), with instancing on;
  - bakes the meshes to `Resources/Trees/Meshes/Conifer_<Variant>_LOD<n>.asset` (not readable, optimized);
  - builds `Resources/Trees/Debris_*.prefab` and `Resources/Trees/Mats/Debris_*.mat`. Sizes are normalized: stump 1.4 m wide,
    log 3 m long at scale 1 (Forest scales it ×1.9–2.9), branch piles 1.3 m, roots 1.3 m.
- `Assets/Art/Trees/` — `Cards/` (needle atlas albedo+alpha / normal), `Tex/pine_bark_*`, `Debris/*` (decimated FBX + maps),
  `Src~/` (original downloads, not imported), `Tools~/` (Blender/PIL scripts used to make the cards and LODs).
- Runtime fallback: if `Resources/Trees` is missing, the meshes are generated at runtime with `Mats` materials. Debris becomes
  primitive cylinders, and branches/roots are skipped.

## Assets & licenses
All CC0 from Poly Haven: `fir_sapling` (used to render the needle cards), `pine_bark` (texture), `tree_stump_01`, `tree_stump_02`,
`dead_tree_trunk`, `dry_branches_medium_01`, `pine_roots`. (`pine_sapling_small` was downloaded but isn't used; it's in `Src~` and can be deleted.)

## Tuning
- Density: `Forest.Spacing` (5.9 m) and the clearing thresholds (0.24 / 0.32) in `Forest.Build`.
- Undergrowth: the `chance` values in the undergrowth pass (0.95 / 0.6 / 0.3 by road distance) and the road-fringe step.
- LOD and cull: `ForestRenderer.Lod0Dist / Lod1Dist / CullDist / SmallCullDist`, `ShadowsLod1`.
- Look: the needle tint is `_BaseColor` in `TreesSetup.BuildTreeMaterials` (the atlas render is bright olive, so it's tinted dark
  blue-green). Translucency strength is `_Thickness` (bigger = less light bleeding through).

## Performance
- Shot mode on the RTX 4050 (single free camera, no car): about 165 fps with the earlier density (8.1k trees). After the densify pass
  it measured 69–88 fps, but that build also contains the new Unity Terrain with grass details and other agents' changes, so it isn't
  a clean A/B. If 4 cameras drop below 60 fps, cut cost in this order:
  1. `ShadowsLod1 = false`
  2. `Spacing` 5.9 → 6.6
  3. `Lod0Dist` 52 → 42
  4. `SmallCullDist` 80 → 55

## Known gaps
- No wind sway: HDRP/Lit has no vertex wind, and adding it would need a Shader Graph.
- LOD swaps on the instanced trees are hard cuts, hidden only by distance and fog. There's no dithered crossfade with
  RenderMeshInstanced.
- Fallen logs and stumps have no colliders, so the car and player pass through them. Tree trunk colliders exist only within ~16 m of the road (unchanged from phase 1).
- On the moon-facing side the needle tips read a bit frosty or blue-white. Fix by lowering the transmission (raise `_Thickness`) or
  darkening `_BaseColor`.
- The diffusion profile relies on the HDRP default volume profile's DiffusionProfileList, which contains Foliage. If LOOK overrides
  that list, add Foliage to it.
