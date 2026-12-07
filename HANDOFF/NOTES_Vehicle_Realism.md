# NOTES — VEHICLE realism pass (phase 2b)

Status (2026-12-07 ~19:45 IST): the model, materials and prefab are done. `area Vehicle` ran OK (prefab saved, all 27 materials
mapped) and `build` succeeded. The exterior shots look good. The cockpit shot still has to be redone at the corrected head height
(see TODO). After the last build, LookKit integration was added to CarBuild.cs and Mirrors.cs (it uses LookKit's real signatures,
but nothing has compiled it yet).

## Files (all owned by VEHICLE)
- `Assets/Art/Vehicle/Source/build_car.py`: headless Blender 5.0 script that models an old station wagon in Unity car space
  (body by loft + subsurf with booleans for the cabin cavity, windows, wheel arches and panel gaps; chrome bumpers, grille,
  rectangular headlights, taillights, roof rails, wipers, mirror housings, antenna; full interior: padded dash, binnacle, gauge
  bezels, centre stack (radio and climate), vents, console, shifter, handbrake, pedals, bucket seats with fabric inserts, rear
  bench, door cards with armrests/pulls/speakers, headliner, sun visors, dome light; plus Glass, HeadLens_L/R, TailLens_L/R,
  Wheel and SteeringWheel objects and axis markers). It exports `Assets/Art/Vehicle/Car.fbx` (about 13.7k faces).
  Rebuild: `"/c/Program Files/Blender Foundation/Blender 5.0/blender.exe" -b --factory-startup --python Assets/Art/Vehicle/Source/build_car.py -- "<abs>/Assets/Art/Vehicle"`
  (add `preview` with env `PREV_DIR=<dir>` to get workbench PNG previews). The Blender MCP was offline, so this runs headless instead.
- `Assets/Art/Vehicle/Source/make_textures.py` (Pillow) produces the gauge dials (`Tex/gauge_speed|tach_base/emis.png`, with a
  sweep that matches the CarController needle), the windshield grime/wiper-arc alpha (`Tex/glass_dirt.png`) and
  `Resources/Vehicle/HeadlightCookie.png`.
- `Assets/Art/Vehicle/Tex/`: CC0 Poly Haven textures: brown_leather, dirty_carpet, poly_wool_herringbone, knitted_fleece, fabric_leather_02.
- `Assets/Editor/Vehicle/VehicleSetup.cs`: `DarkRoad.EditorTools.VehicleSetup.Run()` (idempotent). It sets the texture/model import
  settings and creates the HDRP materials in `Resources/Vehicle/Mats/`: Paint (clearcoat), Chrome, Glass (transparent with a grime
  alpha that preserves specular), Leather, Fabric, Carpet, Headliner, DoorCard, Dash, Trim, Tire, Rim, lens emissives,
  TailLensBrake, GaugeSpeed/Tach and Needle. It builds `Resources/Vehicle/CarModel.prefab`, using the axis markers to fix the FBX
  orientation (the log shows "axis fix rot=(0,180,0)").
- `Assets/Scripts/Car/CarBuild.cs`: `BuildCar` loads `Vehicle/CarModel`. If the prefab is missing or the build throws, it falls
  back to the phase-1 primitive car. All public members are kept (`Prim/Box/Beam/SpotLight/PointLight/AddCrack/IsTransparent`,
  `Parts` fields). New: `ModelLoaded`, `ClusterPos/ClusterRot`, and `Parts.tachNeedle/tailMat/brakeMat/brakeLights/gaugeGlow`.
  Wheels and the steering wheel are attached to the existing CarController pivots (compensated rotations). The lit gauges have
  speed and tach needles. Low beam: two cookie spots (LookKit.SetupHeadlight + flare, Halogen colour, left one casts shadows).
  Also brake spot lights, tail glow and gauge backlight.
- `Assets/Scripts/Car/Mirrors.cs`: same API. RTs are smaller (rear 384x128, sides 200x144). Each mirror camera gets
  `LookKit.ConfigureCheapCamera` plus its own FrameSettings override (no volumetrics/SSR/SSAO/SSGI/contact shadows/decals/motion
  vectors, no costly post effects). The side mirrors render on alternate frames and the far clip is 120 m. Housings come from the
  model when `ModelLoaded`. `LateUpdate` drives the tach needle, switches the brake lights and toggles the high beam with **H**
  (no cookie, 48 deg, 150 m, x2.6).

## Shots (Builds/AutoShots)
`vehicle_front34.png` and `vehicle_rear34.png` look good: paint, chrome, lenses, volumetric beams and wet-road reflections.
`vehicle_cockpit.png` is WRONG: the camera was placed too high, above the cowl. The car rests about 0.42 m below
`CarSpawnPose.y`, so the head's world Y is about 4.12, not 4.40. The car spawns at (204.54, 3.32, -103.01), yaw 10.5.
`vehicle_dbg*.png` are diagnostic shots and can be deleted.

## TODO (exact)
1. Lead: compile (verify the LookKit lines in CarBuild.cs:235-242 and Mirrors.cs:102/200-205), then `area Vehicle` (or setup) and build.
2. `tools/unity.sh shot vehicle_cockpit "204.157,4.12,-102.99,10.5,6" vehicle_cockpit_dash "204.157,4.12,-102.99,10.5,22"`.
   Check the dash, gauges, steering wheel and glass dirt from inside. Tune the glass alpha (`Glass` `_BaseColor.a`) if the
   windshield is too dirty or too clean, and tune the gauge emissive (`Gauge()` intensity 2.4) under the auto exposure.
3. If interior faces look missing or black, check backface culling on the cavity faces in `Body`. The Blender preview was fine.
4. Optional: animate the wipers (they are parked and static, part of Body); add reverse lights and a dome light toggle;
   tune the speed-needle direction if it reads mirrored.
5. Prune the `vehicle_dbg*` / `vehicle_probe` shots.
