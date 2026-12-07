# NOTES — TERRAIN agent, phase 2/2b realism

## What changed
- **Real Unity Terrain** (`Assets/Scripts/World/TerrainBuilder.cs`, new): 720 x 720 m, heightmap 1025² (0.70 m),
  built at runtime from `WorldBuilder.DesiredHeight` (Perlin hills + micro relief, road bed carved 0.2 m under the
  asphalt, pads flattened, lab clearing flat). TerrainCollider included. ~2.2 s build time at startup.
  - 6 PBR **TerrainLayers** (HDRP TerrainLit, 8-layer keyword, **height-blend** on: masks `*_tmask.png` carry height in B
    derived from the diffuse): forest_leaves_04, forest_ground_04, brown_mud_leaves_01, mud_forest,
    leaf_scattered_gravel, rock_wall_02. Painted by noise (forest floor mix), road distance (gravel verge, then a muddy
    band), pads/lab clearing (gravel+mud), slope > ~28–42° (rock: road cuts, hill flanks).
  - **Detail meshes** (instanced, `DetailScatterMode.InstanceCountMode`, 1024² cells, distance `TerrainBuilder.DetailDistance`
    = 70 m): grass cards (short + tall) thick and clumpy on the verges, patches in forest gaps, ring around the lab
    clearing; fern_02 (3 variants) clustered in the forest; shrub_03 along the forest edge; shrub_sorrel ground cover.
    Nothing on asphalt/shoulder, pads (house/stops), lab building square, slopes > 38°.
  - **Rocks**: `TerrainBuilder.ScatterRocks(Root, Forest.TreePositions)` (called in `WorldBuilder.Build` after the two
    `ToolStop.Build`s): ~430 instances. Moss rocks 0.45–1.3 m and boulders 1.4–3.4 m (more on steep slopes), plus
    small verge stones. They avoid tree trunks, the road (HW+3.5 m), pads, and the lab. LODGroup cull plus Unity Mesh LODs.
    BoxColliders on rocks of 1 m or more. `TerrainBuilder.RockPositions` lists them.
- **WorldBuilder.cs** (rewritten, every public API kept): `GroundHeight` = `Terrain.SampleHeight` (+terrain y) inside
  ±360 m, HillHeight outside. `RoadDistance`/`InPad`/`StopS`/`CarSpawnPose`/`GarageDoor`/`HouseDoorPos`/`Box`/`MakeLight`
  are unchanged. New `UsingUnityTerrain`. Build order: road → heights/terrain → road mesh → home → Forest → ToolStop x2 →
  rocks → lamps → **`Roadside.Build(Root, road)`** → lighting.
  - **Fallback**: if `Resources/Terrain/Layers` is missing or the terrain build throws, the old mesh chunks +
    MeshColliders are built and GroundHeight uses the old triangle interpolation. Every material/prefab load
    falls back to `Mats.*` or primitives.
  - **Road**: `Terrain/Mats/RoadAsphalt` (asphalt_01, dark wet base, smoothness 0.5–0.9, plus the HDRP detail map
    `road_wear_detail.png`: puddles in the wheel ruts and dirty edges, which give SSR reflections). There are 8 strips across for the crown.
    Worn edge and centre lines: `LineWhite`/`LineYellow`, alpha-clipped `line_wear.png`, UV v = s/4. Gravel shoulders
    now have a 0.45 m skirt so there are no gaps to the terrain. Guard posts were removed (ROADSIDE owns guardrails now).
  - **House + garage**: world-UV tiled boxes (`MeshKit.BoxTiled`) with plaster walls, brick plinth/garage/chimney,
    slate-tile gable roof (real gable triangles), plank door, trim/fascia/corner boards, framed windows with mullions and
    sills (lit warm living room, dim side room, dark glass), porch with roof and posts, bins and a mailbox. The Poly Haven
    `rollershutter_door` mesh is the garage `DoorPanel` (5 x 2.6 m, pivot bottom-centre, no collider).
  - **Street lamps**: Poly Haven `street_lamp_01` prefab (`Terrain/Props/StreetLamp`, capsule collider). Lit ones
    use a downward sodium **spot** (125°, 1400–2600 lm; lamp 1 casts shadows). Lamps 1 and 4 flicker, and lamp 2 is dead and leaning.
- **TerrainSetup.cs** (editor, `tools/unity.sh area Terrain`): import settings, height masks, layers, TerrainLit mat
  (height blend 0.25), surface/house/line materials, detail and rock prefabs (FBX islands, normalised, Mesh LODs, LOD1 base
  for the LOD'd models), lamp prefab, garage-door mesh. Idempotent. Fixed: model parts now use the node's full
  localToWorld (the lamp was coming out Z-up at 1700x scale).

## Assets (all CC0, Poly Haven)
Textures: asphalt_01, forest_leaves_04, forest_ground_04, brown_mud_leaves_01, mud_forest, leaf_scattered_gravel,
rock_wall_02, mossy_rock (unused now), plastered_wall_02, red_brick_03, red_slate_roof_tiles_01, weathered_planks,
concrete_floor_worn_001. Models: grass_medium_02 (blades → `grass_tuft_card.png`), fern_02, shrub_03, shrub_sorrel_01,
rock_moss_set_01/02, boulder_01, rock_07, rock_09, street_lamp_01, rollershutter_door. Derived: `road_wear_detail.png`,
`line_wear.png`, `*_tmask.png` (generated, see `Assets/Art/Terrain/gen_tex_source.py.txt` + TerrainSetup).

## Tuning
- `TerrainBuilder.DetailDistance` (70), `PixelError` (3), densities in `BuildDetails` (verge grass `g`, fern `p`, shrub/sorrel `p`).
- Splat rules in `TerrainBuilder.Paint` (the rock slope thresholds 28–42°).
- Hill shape: `WorldBuilder.HillHeight`. Road-bed carve: `DesiredHeight`.
- Road wetness: `TerrainSetup.BuildSurfaceMaterials` (RoadAsphalt smoothness remap) and the detail map.

## Shots / perf
`Builds/AutoShots/terrain_house.png`, `terrain_road.png`, `terrain_road2.png`, `terrain_verge.png`. The final build (19:3x IST, with the LOOK + ROADSIDE changes) reported 93–96 fps; earlier builds reported
65–82 fps on the RTX 4050 with the car (mirrors) in the scene.

## Known gaps
- Mirror cameras also draw terrain details out to 70 m. If fps drops, the VEHICLE agent (Mirrors.cs) can lower their
  far clip or LOD bias, or reduce `DetailDistance`.
- Grass cards are 3 crossed quads: fine at night, but they look card-like under strong light up close.
- Lamp light anchor: the position comes from the model bounds (top of lantern), which is approximate.
- The terrain ends at ±360 m (fog hides it). Hills rise outside the ring.
- `mossy_rock` texture downloaded but unused (6-layer limit requested).
