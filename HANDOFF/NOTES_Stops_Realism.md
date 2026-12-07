# NOTES — Stops agent, phase 2 / 2b realism

## Files (all owned by STOPS)
- `Assets/Editor/Stops/StopsSetup.cs`: `DarkRoad.EditorTools.StopsSetup.Run()` (idempotent, no Exit). It:
  - sets FBX/texture import settings under `Assets/Art/Stops` (normal maps, linear masks, 1k props / 2k surfaces, mipmaps, aniso 4).
    FBX material import stays at its default, but only so the source material **names** survive for texture-set matching. Prefabs never use the imported materials.
  - generates helper textures into `Assets/Art/Stops/Gen/`: `stops_font.png` (5x7 glyph atlas, 8x4 cells of 32x48, chars
    `ACDEFGILMNORSTUV0123456789.$-`), `stops_puddle.png`, `stops_oil.png`, `stops_crack.png`, `stops_grime.png`.
  - creates HDRP materials in `Assets/Resources/Stops/Materials/` (`Stops_*`): tiling surfaces with meter UVs (asphalt, concrete,
    gravel, peeling wall, corrugated iron, siding, planks, rusty/painted metal…), plain paints, emissive (tubes on/off, pump
    screen/logo, red stripe, warm windows, lamp glass, fuse glow), alpha-cut glyph letters (red / amber / white, each with a
    "Dead" variant, plus painted letters), the alpha-cut wet `Stops_Puddle`, the transparent `Stops_DirtyGlass`, and the HDRP/Decal materials
    `Stops_DecalOil` and `Stops_DecalCrack`. Prop materials are in `Materials/Props/`; a mask map is generated from rough/metal when missing.
  - builds 34 normalized prefabs in `Assets/Resources/Stops/<name>.prefab`: pivot bottom-center, front +Z, LODGroup with
    cull, optional BoxCollider. Scale comes from the Poly Haven dimensions. **Up axis is detected automatically**: many Poly Haven
    FBXs import Z-up, so the setup compares raw bounds with the real height and rotates -90° about X. The log line shows `Z-up(fixed)`.
    The concrete jersey barrier uses its 5 real LOD meshes.
- `Assets/Scripts/World/ToolStop.cs`: the same `ToolStop` gameplay/API, plus:
  - `StopsFlicker` (MonoBehaviour): outages, stutter bursts (dying tube), buzz. It swaps emissive material slots on/off with the light.
  - `StopKit` (static): `M/C/E/Opt` materials with `Mats` fallbacks, `Prefab`, `Prop` (primitive box fallback), meter-UV `Box`,
    `Cyl`, `Seg`, `Gable`, `Fuse`, glyph `Text`, `MakeLight`, `Decal` (HDRP DecalProjector) and `Puddle`.

## Gameplay / API kept (unchanged behavior)
`ToolStop.Build(int index, float s, ToolId tool, RoadPath road)`, `Stops[]`, `bayCenter/bayRot/baySize/InBay/BarrierOpen/
OpenBarrier/roadS`, the bay (5x12 m, lateral HW+3.2), the boom barrier with its invisible blocker, the jersey runs (kept as one invisible
BoxCollider per run, now dressed with real jersey prefabs), the car pickup (hold 3 s, in bay, < 3 km/h), the on-foot pickup (hold 2 s),
`GameManager.StopPositions`, and the checkpoint on pickup. Changes: picked-up tool props disappear, and the on-foot checkpoint moved to a
free spot (it used to land inside the new pump island).
If `Resources/Stops` is missing, everything falls back to primitives + `Mats` materials. Text and decals are skipped in that case.

## What is built
- **Gas station (stop 0)**: worn-asphalt forecourt and concrete bay. Canopy with a white fascia, a red glowing stripe, "GAS" letters on 2
  sides (one letter stutters) and 8 fluorescent fixtures (1 dead, 1 dying with its own light). Pump island with yellow edges and
  column guards. 2 procedural pumps (logo panels, screens with one dead, holsters, hoses). Fuse crate on the island next to the bay
  (car pickup prop). Hollow kiosk with peeling-paint walls, dirty transparent windows, an ajar glass door, a counter, a cash register,
  shelves, boxes and a lit flickering interior. "FOOD MART" sign (dead A, flickering O) and a security lamp. Fuse cabinet
  (utility box with an HV fuse on top, on-foot pickup), power box, payphone, aircon, roller shutter. Barrels (one tipped), tyre
  stack, LPG tanks, trash can and bags, wet-floor signs, covered car, jerry cans. Price pylon "GAS / UNL 3.89 / DSL 4.19" (amber
  LED, one dead and one flickering digit, both faces). Oil-stain and crack decals and 6 wet puddles.
- **Ranger station (stop 1)**: gravel yard and bay. Wooden cabin (siding, concrete footing, gable corrugated roof, chimney),
  porch with rails, steps and a lean-to roof, a door and 3 warm-lit windows (one flickers). Porch wall lamp with a shadowed spot light,
  and a lantern on the rail (flame flicker). "RANGER STATION" sign board facing oncoming traffic, a flag pole with a 3-segment flag,
  a procedural pickup truck (tyre-prefab wheels, crate and can in the bed), and a tool cart by the bay with a wrench and toolbox (car pickup).
  Workbench with a pegboard, wrench and axe (on-foot pickup), firewood stack, stump + axe, propane, generator, crates, barrel, trash can,
  an oil decal and puddles.

## Performance
- Shadow-casting lights: **1 per stop**, both spots (canopy 150°, porch 140°). All other lights are small no-shadow point lights:
  gas station dying tube, kiosk interior, door lamp, sign glow and fuse glow; ranger lantern and wrench glint.
- Props have LODGroups that cull at 0.6–3 % screen height, so mirrors drop small items early. Materials use GPU instancing.
- Box meshes are cached by size. About 400 GameObjects per stop. Nothing is combined yet (a possible later optimization).

## Tuning
- Layout constants are at the top of `BuildGasStation` / `BuildRangerStation` (local frame: x = right of road, z = travel).
- Light lumens: canopy 2400 (+LookKit flare), porch 2600 (+flare), kiosk interior 1100. Flicker rates are the `AddFlicker(..., dropouts, stutter, buzz)` args.
- Emissive strengths and letter colors are in `StopsSetup.BuildSurfaceMaterials` (re-run `tools/unity.sh area Stops`).
- Props snap with `WorldBuilder.GroundHeight`, or the top of a registered slab (`Sy`). Slabs extend down below the lowest ground under them.

## Assets & licenses
All models and textures are **CC0 from Poly Haven** (polyhaven.com): Barrel_01/02, CashRegister_01, Lantern_01, WetFloorSign_01,
adjustable_wrench, cardboard_box_01, concrete_road_barrier_02, covered_car, exterior_aircon_unit, industrial_wall_lamp,
korean_public_payphone_01, metal_jerrycan, metal_toolbox, metal_trash_can, oil_tin, old_military_crate, old_tyre,
painted_wooden_bench, plastic_jerrycan, portable_generator, power_box_01, propane_tank, rollershutter_door (+window, unused),
security_light, small_lpg_tank, steel_frame_shelves_02, tool_cart, trashbag, utility_box_01, wooden_axe, wooden_bucket_01,
wooden_crate_01/02. Textures: worn_asphalt, concrete_floor_worn_001, dirty_concrete, rough_concrete, gravel_floor,
green_metal_rust, painted_metal_shutter, peeling_painted_wall, rusty_corrugated_iron, rusty_metal_04, rusty_painted_metal,
weathered_plank_siding, weathered_planks, wood_peeling_paint_weathered. Generated textures are original.

## Known gaps
- Poly Haven has no gas pump, truck or canopy models, so these are built procedurally from textured boxes (they look good at night, but are boxy up close).
- Text is a blocky 5x7 font. The kiosk interior is lit only by a no-shadow point light.
- No moths or particles. Light shafts come only from volumetric fog on the two shadowed spots.
- Unused downloads (`rollershutter_window_01`) could be pruned. `Assets/Art/Stops` is about 258 MB.
