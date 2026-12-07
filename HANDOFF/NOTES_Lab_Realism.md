# NOTES — Lab agent, phase 2 / 2b realism

Status (2026-12-07 ~19:35 IST): `tools/unity.sh area Lab` OK (42/42 prefabs, no Lab compile errors), player build OK,
shots reviewed: `Builds/AutoShots/lab_exterior.png`, `lab_interior.png`, `lab_room.png`, `lab_aerial.png` (72–82 fps per single camera).

## Files
- `Assets/Scripts/Lab/LabMaze.cs` — now `partial`. Maze generation, ALL public API unchanged (Build, GhostSpawnPoint, ContainmentRoomCenter,
  EntranceInside/Rot, ChamberCenter, Powered, PowerOn, SetStrobe, Contains, FindPath, CellCenter, CellOf, Open). Visual steps run in
  `Safe(...)` try/catch so a dressing failure can never break gameplay colliders.
- `Assets/Scripts/Lab/LabShell.cs` (new) — combined shell mesh (1 renderer, 11 submeshes): tiled wainscot + skirting + chair rail + plaster
  inside, concrete facade + plinth + steel coping outside, floor / painted room floor / concrete ceiling / roof. Colliders are separate
  BoxColliders (same layout as phase 1 + lintel). Entrance: double steel doors with wired glass, push bars, frame, canopy + tie rods,
  "KESTREL LABS" pixel-font sign (2 dead letters), DANGER BIOHAZARD + AUTHORIZED PERSONNEL plates, inside EXIT sign, striped bollards.
  Lights: ceiling fixture in every cell (dead tubes in a combined mesh); 26 real flickering fluorescents (lattice `(3i+2j)%5==0` + 3 in
  the room), shadows on only 3, volumetrics OFF for interior lights (fixes light bleeding into fog above the roof). Alarm fixtures are
  dark red until `PowerOn()` swaps them to emissive.
- `Assets/Scripts/Lab/LabDressing.cs` (new) — interior: 3 ducts with seams/hangers + duct grilles, 2 ceiling pipe bundles,
  per-cell seeded dressing (shelves + boxes, desks with chemistry set / microscope / bunsen / circuit board / monitors + chairs,
  tool carts, barrel clusters, crate stacks, wet-floor sign + puddle, utility cabinets, extinguishers, fire alarms, power boxes + conduit,
  industrial pipes, security cameras, cell-code stencils, paper litter), HDRP DecalProjectors (grime, ceiling leaks, oil stains,
  blood + claw scratches near the ghost spawn and the creature cell, capped at 110), room dressing (hazard frame, CONTAINMENT sign,
  pipes, duct, consoles/shelves/cabinets on side walls, cameras).
  Exterior compound: concrete apron with curbs, parking bays + oil stains + glossy puddles, 60x62 m chain-link fence with razor-wire coil
  and leaning arms, open gate with swung leaves, 3 breaches (W/E/N, so on-foot players can still reach the door from the forest),
  RESTRICTED / BIOHAZARD / NO TRESPASSING signs, guard booth (lit glass, warm lamp), facade windows (some dim lit) with frames/sills,
  downpipes, facade leak/grime decals, roller-shutter loading bay "BAY 2", generator with cable + hum (SFX `engine` loop, pitch 0.42),
  barrels, crates, AC units (wall + roof), roof vents, 2 standing flood lights (1 shadowed, volumetric cones), 5 lit + 2 dead
  security lights. Exterior lights are named `*Lamp*` so `LookKit.AutoFlareLamps` adds lens flares (renamed after the last build;
  takes effect in the lead's final build).
- `Assets/Scripts/Lab/LabTask.cs` — visuals only (logic identical): textured glass chamber with steel frame, emitter ring, cables, faint
  blue cell glow; breaker with hazard stripe + LED (red -> green on power); valve riser with flanges + real hand wheel mesh (still spins
  via `valveWheel`); beacon cage; lever hazard plate.
- `Assets/Editor/Lab/LabSetup.cs` — Z-up Poly Haven models auto-detected and stood upright (barrels, shelves, chairs, tool cart,
  utility boxes, extinguisher, cardboard box, ...: previously lying on their side with wrong scale); all "plain" metals/paints now
  textured (metal_plate / rusty_metal_03 tinted); softer emissives; generated decal textures (`Art/Lab/Tex/gen_*.png`) +
  HDRP/Decal materials `Lab_Decal{Grime,Leak,Blood,Scratch,Stain}`.

## Assets / licenses
All models/textures in `Assets/Art/Lab` are CC0 from Poly Haven (modular_chainlink_fence, security_light, flood_lights,
security_camera_01/02, exterior_aircon_unit, utility_box_01/02, power_box_01, modular_industrial_pipes_01, portable_generator,
Barrel_01/02, barrel_03, rollershutter_door, metal_trash_can, modular_airduct_circular_01, modular_pipes, mounted_fluorescent_lights,
steel_frame_shelves_01/02, metal_office_desk, chemistry_set, bunsen_burner, industrial_microscope, circuit_board, medical_box,
korean_fire_extinguisher_01, fire_alarm, cardboard_box_01, old_military_crate, tool_cart, WetFloorSign_01, SchoolChair_01,
metal_stool_02; textures concrete_tile_facade, dirty_concrete, corrugated_iron_02, rusty_metal_03, long_white_tiles,
worn_plaster_wall, worn_tile_floor, concrete_floor_painted, rough_concrete, metal_plate). Decal/hazard textures are generated.

## Tuning
- Light counts/intensities: `LabShell.BuildLights` (650 lm, range 7.5, `IsLightCell` lattice), `LabDressing.ExteriorLights`.
- Dressing density: probabilities in `DressCell` / `Major` / `Minor`; seed `Seed * 7 + 3`. Decal cap `MaxDecals`.
- Fence size/gaps: `FenceX`, `FenceZS`, `FenceZN`, `GateHalf`, gap ranges in `Fence()`.
- Prop colliders are raised to 2.2 m on purpose (the blind ghost's floor raycast starts at +1.5 m; a taller box keeps it from
  "climbing" desks).

## Known gaps
- TERRAIN's grass/detail meshes grow on the apron and inside the compound (visible in lab_exterior.png). TERRAIN should exclude
  details/trees within ~|x|<31, -33<z<31 (or radius 36) of the origin.
- Gate signs face outward and are unlit, so they read dark; booth roof sign is small.
- Prop forward axis is assumed +Z (`LabKit.PropYawFix`); a few props (cameras, flood stands) may face slightly off.
- Roof is a plain dark slab from the air; ~32 chemistry-set renderers max (4 instances x 50 parts).
