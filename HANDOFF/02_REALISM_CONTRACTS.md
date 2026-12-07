# Phase 2 — REALISM pass (contracts & ownership)

Goal from the user: realistic HDRP terrain "beside the road and everywhere" in the style of the tutorial
"How To Create Beautiful Terrain Under 10 Mins In Unity | HDRP" (= real **Unity Terrain**: sculpted heightmap,
multiple PBR **TerrainLayers** painted by slope/height/road distance, **detail meshes** (grass/ferns), real **tree
models**, scattered **rocks**, HDRP fog/lighting), and match that realism everywhere else. Use **online CC0 assets**
(Poly Haven) — especially to make the **gas station** and the **lab** realistic. It is still NIGHT horror (dark, foggy).

Read first: `HANDOFF/00_DESIGN.md`, `HANDOFF/01_CONTRACTS.md` (phase-1 APIs — still valid, DO NOT break them), your
area's `HANDOFF/NOTES_<Area>.md`, `Assets/Scripts/Core/Core.cs`.

## Ownership (phase 2) — edit ONLY your files/folders
| Agent | Owns |
|---|---|
| TERRAIN | `Assets/Scripts/World/WorldBuilder.cs`, `RoadPath.cs`, `MeshKit.cs`, new `Assets/Scripts/World/Terrain*.cs`, `Assets/Art/Terrain/`, `Assets/Editor/Terrain/`, `Assets/Resources/Terrain/` (terrain, ground cover, rocks, road surface, house + garage, street lamps, moon/lighting objects in WorldBuilder) |
| TREES | `Assets/Scripts/World/Forest.cs`, `Assets/Art/Trees/`, `Assets/Editor/Trees/`, `Assets/Resources/Trees/` (conifers + dead wood/stumps/fallen logs in the forest) |
| STOPS | `Assets/Scripts/World/ToolStop.cs`, `Assets/Art/Stops/`, `Assets/Editor/Stops/`, `Assets/Resources/Stops/` (gas station + ranger station + tool pickup props) |
| LAB | `Assets/Scripts/Lab/`, `Assets/Art/Lab/`, `Assets/Editor/Lab/`, `Assets/Resources/Lab/` (exterior compound + interior maze dressing) |
| LOOK | `Assets/Scripts/Presentation/`, `Assets/Editor/ProjectSetup.cs`, `Assets/Scripts/Car/CarBuild.cs`, `Assets/Scripts/Car/Mirrors.cs`, `Assets/Art/Look/`, `Assets/Resources/Materials/`, `Assets/Resources/NightVolumeProfile.asset`, `Assets/Settings/` (HDRP quality, post, sky/moon, exposure, car interior/exterior realism) |
Lead owns everything else (`Core/`, `Editor/SetupAll.cs`, `tools/`, `Assets/Art/Textures`, `Assets/Art/HDRI`).

## Tools (lead-provided)
- **Assets**: `python -I tools/polyhaven.py model <id> Assets/Art/<YourArea>/<id> 1k` (FBX + textures; foliage gets a
  `*_diff_*_withalpha.png`), `... texture <id> Assets/Art/<YourArea>/Tex 2k` (diff, nor_gl, HDRP `_mask.png`).
  `... info <id>`. Full model list: `https://api.polyhaven.com/assets?t=models` (522 models). Prefer 1k textures for
  props, 2k for ground/walls. Watch polycounts (listed in the API) — many nature models are millions of tris; pick
  light ones or use them sparingly / with LOD. Good picks: fern_02 (6k), shrub_02/03/04, rock_moss_set_01/02,
  rock_07/09, boulder_01, stone_01, tree_stump_01/02, dead_tree_trunk, dry_branches_medium_01, pine_roots,
  covered_car, old_tyre, metal_jerrycan, Barrel_01/02, propane_tank, small_lpg_tank, street_lamp_01/02,
  concrete_road_barrier_02, utility_box_01/02, exterior_aircon_unit, metal_trash_can, rollershutter_door, power_box_01,
  security_light, flood_lights, modular_chainlink_fence, modular_industrial_pipes_01, modular_pipes,
  modular_airduct_*, mounted_fluorescent_lights, industrial_wall_lamp, steel_frame_shelves_0x, metal_office_desk,
  chemistry_set, bunsen_burner, industrial_microscope, circuit_board, korean_fire_extinguisher_01,
  security_camera_01/02, medical_box, old_military_crate, portable_generator, tool_cart, adjustable_wrench,
  CashRegister_01, WetFloorSign_01, cardboard_box_01, trashbag, wooden_crate_01, hanging_industrial_lamp.
  Textures (875): asphalt_*, road_damaged, forest_ground_04/05/06, forest_leaves_03/04, brown_mud_leaves_01,
  leaves_forest_ground, mud_forest, rocky_gravel, rock_wall_*, moss_wood, concrete_*, rusty_metal_*, painted_metal_shutter…
- **FBX materials**: do NOT rely on FBX-embedded materials. In your `DarkRoad.EditorTools.<Area>Setup.Run()` editor
  script (in `Assets/Editor/<Area>/`), create HDRP/Lit materials from the downloaded maps (BaseColorMap, NormalMap +
  `_NORMALMAP`, MaskMap + `_MASKMAP`, alpha-clip for foliage: `_AlphaCutoffEnable`=1 + `_ALPHATEST_ON`, double-sided for
  leaves), then call `UnityEditor.Rendering.HighDefinition.HDShaderUtils.ResetMaterialKeywords(mat)`.
  Build **prefabs** into `Assets/Resources/<Area>/` (normalize scale using renderer bounds, set import settings via
  ModelImporter: materialImportMode None, read/write off, generate LODs/LODGroup when useful) so runtime loads with
  `Resources.Load<GameObject>("<Area>/<name>")`. **Runtime must still work (fallback to primitives) if a prefab is missing.**
  `Run()` must be idempotent and must NOT call EditorApplication.Exit.
- **Unity (shared, serialized by a lock — keep runs few)**: set `AGENT_NAME=<Area>` then
  `tools/unity.sh compile` (imports your new files, prints `error CS`), `tools/unity.sh area <Area>` (runs only your
  Setup), `tools/unity.sh build` (player build, ~2–4 min), `tools/unity.sh shot <name> "x,y,z,yaw,pitch" ...`
  (runs the LAST build with free cameras, writes `Builds/AutoShots/<name>.png` — open it with the Read tool to look).
  Name your shots `<area>_*`. If a compile error is in SOMEONE ELSE's file, ignore it, wait ~1 min and retry —
  never edit their file. Write each .cs file in one go (complete), so others aren't blocked by your half-written code.
- **Budget**: the game renders 4 HDRP cameras (main + 3 mirrors) on an RTX 4050 laptop; keep 60 fps. Use LODGroups,
  GPU instancing (`material.enableInstancing = true`), terrain detail distance ~60–80 m, tree distance via fog.
  Mirror cameras: if you add lots of small detail, it's OK for them to be culled at short distances.

## Interfaces that must stay
- `WorldBuilder.GroundHeight(x,z)` (others snap to it — TERRAIN: make it return the Unity Terrain height, e.g.
  `Terrain.SampleHeight`), `WorldBuilder.RoadDistance(x,z)`, `WorldBuilder.InPad(x,z,margin)`, `CarSpawnPose`,
  `GarageDoor`, `HouseDoorPos`, `RoadPath` API, `Forest.Build(Transform root)` + `Forest.TreePositions` + `TreeCount`,
  `ToolStop.Build(int index, float s, ToolId tool, RoadPath road)` and its gameplay (bay, barrier, interactables,
  checkpoints, StopPositions), all `LabMaze` / `LabTask` public members. Build order in `WorldBuilder.Build()` stays:
  heights/terrain → road → home → Forest.Build → ToolStop.Build x2 → lamps → lighting.
- Car drives on the road mesh + terrain colliders (TerrainCollider is fine). Hazards and ghosts snap via GroundHeight.

## Done = 
`tools/unity.sh compile` clean for your files, your Setup runs, at least one `build` + `shot` reviewed by you, then
write `HANDOFF/NOTES_<Area>_Realism.md` (assets used + licenses (CC0 Poly Haven), files, how to tune, known gaps).

---
# Phase 2b (2026-12-07 18:58 IST) — user raised the bar: "as realistic and close to GTA 5 graphics as possible", 3-hour budget (until ~21:58 IST)

Quality bar (everyone): GTA V night look = wet asphalt with SSR reflections of lamps/headlights, many practical light sources
with bloom + SRP lens flares, volumetric fog + light shafts from headlights/lamps, dense detailed PBR everywhere (no flat
untextured primitives visible), believable scale and wear (dirt, rust, decals), stable 60 fps on the RTX 4050 laptop
(DLSS / dynamic resolution allowed; owned by LOOK).

## New agents and ownership changes
| Agent | Owns |
|---|---|
| VEHICLE (new) | `Assets/Scripts/Car/CarBuild.cs`, `Assets/Scripts/Car/Mirrors.cs` (MOVED from LOOK), `Assets/Art/Vehicle/`, `Assets/Editor/Vehicle/`, `Assets/Resources/Vehicle/`. Car interior (dash, gauges, wheel, seats, pillars, glass) + exterior + headlight/taillight lights. Sole user of the Blender MCP. |
| CREATURE (new) | `Assets/Scripts/Ghost/` (visuals; keep gameplay/APIs), `Assets/Scripts/OnFoot/BlindGhost.cs` (visuals only), new `Assets/Scripts/Creature/`, `Assets/Art/Creature/`, `Assets/Editor/Creature/`, `Assets/Resources/Creature/`. Replace the red-block ghost with a realistic horror creature. |
| ROADSIDE (new) | `Assets/Scripts/World/Roadside*.cs`, `Assets/Art/Roadside/`, `Assets/Editor/Roadside/`, `Assets/Resources/Roadside/`. Guardrails, reflector posts, signs, utility poles + wires, abandoned cars, HDRP decals (puddles, tyre marks, cracks, leaves). Entry: `Roadside.Build(Transform root, RoadPath road)`, called by WorldBuilder (TERRAIN adds the call after BuildLamps). |
| LOOK | unchanged minus CarBuild.cs/Mirrors.cs. |

## Unity lock etiquette (8 agents now)
`tools/unity.sh area <Area>` also compiles (errors show) — skip separate `compile` runs when you can. At most ~2 `build`s per
agent per hour. Lead does the final `setup` + `build` + review at ~21:15 IST.
