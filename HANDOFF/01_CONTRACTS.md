# Contracts, file ownership & rules for every agent

Read `HANDOFF/00_DESIGN.md` first. Shared code: `Assets/Scripts/Core/Core.cs` and `Core/Bootstrap.cs` (lead-owned; READ them, never edit).
Namespace for ALL runtime code: `DarkRoad`. Editor code: `DarkRoad.EditorTools`.
Input: legacy `UnityEngine.Input` (Input Manager is enabled, "Both"). UI: `UnityEngine.UI` (uGUI, legacy `Text` with
`Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")`). NO TextMeshPro, NO new Input System, NO NavMesh, NO extra packages.
HDRP 17.3 (`UnityEngine.Rendering.HighDefinition`). Unity 6000.3: use `Rigidbody.linearVelocity` (not `velocity`),
`linearDamping`/`angularDamping`, `Object.FindFirstObjectByType` / `FindAnyObjectByType`.

## HARD RULES (no overwriting each other)
1. Only create/edit files inside YOUR folder(s) listed below. Never touch another agent's folder or Core/.
2. **Do NOT run Unity** (the lead compiles & integrates). Write code that compiles on first try: double-check APIs.
3. Implement EXACTLY the public API listed for you (names + signatures) — others code against it. You may add more.
4. If you need something from another agent that isn't in this contract, do NOT wait: write a local fallback and
   note it in `HANDOFF/NOTES_<YourAgent>.md`.
5. When done, write `HANDOFF/NOTES_<YourAgent>.md`: files created, public API, known gaps, tuning values.
6. Materials: always get them via `Mats.Get("Name")` / `Mats.Lit(color, smoothness)` / `Mats.Emissive(color, intensity)`
   (Presentation agent's `Assets/Scripts/Presentation/Mats.cs`). Material names available: Road, ForestGround, Bark,
   PineNeedles, Concrete, LabFloor, HouseWall, GarageDoor, Gravel, RustyMetal, Glass, CarPaint, Dashboard, Rubber,
   GhostBody, GhostCore, Twig, Rock, Wood, LabWall.
7. Audio: `SFX.Play(id, pos, vol)`, `SFX.Play2D(id, vol)`, `AudioSource SFX.Loop(id, Transform parent, vol)`. IDs listed below.
8. HUD: static `HUD` methods listed below. Call them freely; they must never throw if UI isn't ready.
9. Keep everything low-allocation, prototype quality is fine, but it MUST be playable. Primitives OK
   (`GameObject.CreatePrimitive`) — remove colliders you don't need. Use `Mathf.PerlinNoise` for variation.

## Agents, folders, public API

### WORLD agent — `Assets/Scripts/World/`
- `public class RoadPath : MonoBehaviour` — `float Length`, `Vector3 GetPoint(float s)`, `Vector3 GetTangent(float s)`,
  `Vector3 GetRight(float s)`, `float ClosestS(Vector3 p)`, `float SignedLateral(Vector3 p)` (+ = right of travel dir),
  `float Curvature(float s)` (1/m, signed). Road travel direction = increasing s. Sets `GameRefs.Road`.
- `public static class WorldBuilder` — `static void Build()`, `static Pose CarSpawnPose` (car in house driveway on the
  road start, facing along the road), `static Transform GarageDoor` (the door object, pivot at bottom center, faces road),
  `static Vector3 HouseDoorPos` (front door, outside), `static float GroundHeight(float x, float z)`.
  Builds: terrain mesh (chunked meshes + MeshCollider), road mesh with lane lines + edge lines, shoulders, guard posts,
  pine forest (instanced trunk+cone canopies; use `Graphics.RenderMeshInstanced` or combined meshes; colliders only on
  trunks near road), house + garage (door can be pushed by cutscene), the 2 tool stops (gas station w/ pumps & canopy,
  ranger hut), each with: parking bay rectangle (painted lines) on the shoulder, boom barrier across the road that opens
  after pickup, an `Interactable` (usableFromCar=true, holdSeconds 3, onComplete -> `GameManager.I.GiveTool(...)`, opens
  barrier, sets checkpoint) — car must be inside the bay & slower than 3 km/h (`GameRefs.Car.SpeedKmh`) — use `canUse`.
  Also a second on-foot Interactable for the same tool (usableFromCar=false) so a player on foot can grab it.
  Writes `GameManager.StopPositions[0/1]` and `GameManager.LabEntrance`.
  Lab driveway: road ends in a straight driveway reaching the lab entrance on the lab's south face (z = -LabHalfSize).
  Trigger near the entrance: if Phase==Driving -> `GameManager.I.EnterOnFoot(entrancePosInside, rot, GamePhase.Lab)`.
  Lighting: moon directional light (HDRP `HDAdditionalLightData`, cool blue, low lux), sky+fog volume using
  `Resources.Load<VolumeProfile>("NightVolumeProfile")` (Presentation creates it; if null build one in code:
  Fog w/ volumetrics, Exposure fixed, HDRI sky from `Resources.Load<Cubemap>("NightSky")`).
  A few dead street lamps (one flickering) and fallen leaves decals optional.

### CAR agent — `Assets/Scripts/Car/`
- `public class CarController : MonoBehaviour` — `static CarController Spawn(Vector3 pos, Quaternion rot)` (builds the whole
  car incl. body, cockpit interior, headlights, mirrors, DriverView, Gun; sets `GameRefs.Car`, `GameRefs.Driver`),
  `float SpeedKmh`, `float SteerAuthority` (0..1, DriverView sets it), `bool InputEnabled`, `float SpeedMultiplier`
  (ghost latch sets 0.7), `void Kill()` (engine dies, coasts to stop), `void ApplyImpulseShake(float strength)`,
  `Rigidbody Body`. Raycast-suspension arcade physics (stable, Dr-Driving feel, top speed ~110 km/h, collides with hazards).
  Crash: on collision with relative speed > 25 km/h -> `GameManager.I.DamageCar(1,"crash")` (0.8 s cooldown).
  Only drives when `GameManager.I.Phase == GamePhase.Driving` and InputEnabled.
- `public class DriverView : MonoBehaviour` — the first-person camera in the car. `LookMode Mode`, `void SetActive(bool)`
  (false when on foot: disables camera + audio listener), `Camera Cam`. Q/E/RMB look modes, mouse aim cone, LMB shoot,
  R reload (SteerAuthority 0 while reloading), rumble strip + proximity beep cues (raycast forward along road for any collider
  on layer "Default" that has a `Rigidbody` or name starting "Hazard"). Sets `GameRefs.MainCamera`.
  Interact from car: `Interactable.FindNearest(carPos, true)` + hold F, show `HUD.SetHoldProgress`.
- Mirrors: 3 mirror cameras -> RenderTextures (rear-view 512x192, sides 256x192), mirrored horizontally, on quads in the
  cockpit. Rear-view mirror placed top-center of windshield, side mirrors outside A-pillars. Cracks when damaged.
- `public class Gun : MonoBehaviour` — `int Clip, Reserve`, `bool Reloading`, `bool TryFire(Ray ray)` (raycast 120 m,
  `IShootable.OnShot`, damage 2 if collider name contains "Core" else 1, muzzle flash light, recoil, noise via
  `NoiseSystem.Emit(pos, 60)` only when on foot), `void StartReload()`, `void AddAmmo(int)`. Updates `HUD.SetAmmo`.
  Reusable by on-foot player (OnFoot agent adds its own Gun component to its camera).
- Damage visuals: subscribe `GameManager.I.OnCarDamaged` -> crack overlays, smoke, headlight flicker.

### GHOST agent — `Assets/Scripts/Ghost/`
- `public class ChaseGhost : MonoBehaviour, IShootable` — `static ChaseGhost Spawn()` (red block placeholder + glowing
  core child named "GhostCore" with its own collider forwarding OnShot, sets `GameRefs.ChaseGhost`; active only while
  Phase==Driving), `enum State {Stalk, Telegraph, Lunge, Latched, Staggered, Sabotage}`, `State Current`,
  `LookMode AttackSide` (Left/Right/Back), `bool IsThreatening`. Moves along `GameRefs.Road` behind the car (uses
  RoadPath s + lateral offsets), never blocks the road ahead except during Sabotage throw.
- `public class AttackDirector : MonoBehaviour` — attack scheduling per design (telegraph timing biased toward upcoming
  curves via `RoadPath.Curvature` and toward hazards), difficulty ramp by distance. Lunge success/latch ->
  `GameManager.I.DamageCar`. Repel -> `GameManager.I.Combo++`, `Score += ...`, perfect repel -> `Gun.AddAmmo(3)`.
  HUD warnings: `HUD.ShowWarning(LookMode side)` during telegraph (small red glow at the edge of the matching mirror side).
- `public class Hazard : MonoBehaviour` + `public static class HazardSpawner` — `static GameObject SpawnAhead(float distance)`
  (fallen log / wrecked car / debris pile across a lane, name prefix "Hazard", Rigidbody kinematic + collider),
  plus a few static hazards placed along the road at start (avoid stops at Stop1/Stop2 fractions ±40 m and first 150 m).

### ONFOOT agent — `Assets/Scripts/OnFoot/`
- `public class PlayerOnFoot : MonoBehaviour` — `static PlayerOnFoot Spawn(Vector3 pos, Quaternion rot)` (CharacterController,
  camera at crawl height 0.55 m, sets `GameRefs.Player` + `GameRefs.MainCamera`, adds its own `Gun` (Car agent class) with
  current ammo), `void Teleport(Vector3, Quaternion)`, crawl/crouch-run, footstep noise by surface (asphalt if within
  RoadHalfWidth of road via `GameRefs.Road.SignedLateral`), hold breath (Space), throw rock (G), shoot (LMB), interact (F hold
  via `Interactable.FindNearest(pos,false)`), flashlight (T toggle; when ON the ghost can't see it but it's a risk-free
  comfort — keep dim), HUD noise meter `HUD.SetNoise(NoiseSystem.LastPlayerNoise01)`, compass `HUD.SetCompass(angleDeg)`.
- `public class BlindGhost : MonoBehaviour, IShootable` — `static BlindGhost Spawn(Vector3 pos)`, `void ResetTo(Vector3)`,
  states Wander/Investigate/Charge/Stunned per design, listens to `NoiseSystem.OnNoise`, catch -> `GameManager.I.PlayerCaught()`.
  If `GameRefs.Lab != null && GameRefs.Lab.Contains(pos)` use `GameRefs.Lab.FindPath(from,to,List<Vector3>)` for movement.
  Heartbeat loop volume by distance. Also scatter twigs: `public static class TwigScatter { static void Scatter(int count) }`
  (raycast down on terrain, inside forest, not on road) — called by PlayerOnFoot.Spawn the first time.

### LAB agent — `Assets/Scripts/Lab/`
- `public class LabMaze : MonoBehaviour` — `static LabMaze Build()` (sets `GameRefs.Lab`), building shell 44x44 m at origin,
  4 m tall, entrance door on south face center (z=-22), maze inside (grid 11x11 cells of 4 m, recursive backtracker +
  some loops), entry hall near the door, Containment Room (12x12) at the north end. Flickering fluorescent lights (HDRP
  point/rect lights, few, shadows off on most), emergency red lights after power-on. Sets `GameManager.LabEntrance`
  (outside door). `Vector3 GhostSpawnPoint`, `Vector3 ContainmentRoomCenter`, `Vector3 EntranceInside` (with `Quaternion EntranceRot`),
  `bool Contains(Vector3 p)`, `bool FindPath(Vector3 from, Vector3 to, List<Vector3> path)` (A* over grid).
- `public class LabTask : MonoBehaviour` — the 4-step finale (fuse panel / valve with squeak noise / lure beacon / lever when
  ghost is inside the chamber -> `GameManager.I.Win()` + `CutsceneDirector.PlayWin()`), using Interactables with `canUse` gates.
- On-foot entry when the car died: the lab door is an Interactable (on foot) -> `GameManager.I.SetPhase(GamePhase.Lab)` +
  teleport player inside + move BlindGhost to `GhostSpawnPoint`.

### PRESENTATION agent — `Assets/Scripts/Presentation/` and `Assets/Editor/`
- `public static class Mats` — `Material Get(string name)` (loads `Resources/Materials/<name>`; fallback: create HDRP/Lit
  with a sensible color), `Material Lit(Color c, float smoothness=0.3f)`, `Material Emissive(Color c, float intensity)` (cache them).
- `public static class SFX` — `Init()`, `Play(string id, Vector3 pos, float vol=1)`, `Play2D(string id, float vol=1)`,
  `AudioSource Loop(string id, Transform parent, float vol=1)`. ALL procedurally synthesized clips (AudioClip.Create):
  ids: bang, garage_burst, gunshot, reload, empty_click, ghost_shriek, ghost_whisper, car_hit, crash, heartbeat,
  footstep_leaf, footstep_asphalt, twig_snap, breath, gasp, beep, metal_clank, valve_squeak, lever, containment_hum,
  rumble_strip, engine_start, rock_impact, door_open; loops: engine, wind, heartbeat_loop, ghost_hum, alarm, fluorescent_buzz.
  Engine loop: caller sets `pitch` itself.
- `public static class HUD` — `Init()`, `ShowSubtitle(string, float)`, `ShowPrompt(string)`, `HidePrompt()`,
  `SetHoldProgress(float)` (<0 hides), `SetAmmo(int clip, int reserve)`, `SetNoise(float)`, `SetCompass(float deg)` (NaN hides),
  `SetCrosshair(bool)`, `Flash(Color, float)`, `FadeTo(float alpha, float dur)`, `ShowWarning(LookMode side)`,
  `SetCarHealth(int)`, `SetObjective(string)` (also auto-subscribes GameManager.OnObjectiveChanged), damage vignette,
  pause menu (Esc), Win screen with score, title screen (press any key) using `Resources.Load<Texture2D>("TitleScreen")` if present.
  Never throws before Init.
- `public static class CutsceneDirector` — `PlayIntro()`, `PlayWin()` (first-person camera choreography with coroutines on a
  runner MonoBehaviour; intro per design: house door -> walk to car -> sit -> engine -> 3 bangs on `WorldBuilder.GarageDoor`
  (seen in the rear-view mirror / by turning head) -> door bursts -> red block (`GameRefs.ChaseGhost`) emerges ->
  `GameManager.I.SetPhase(GamePhase.Driving)` + RefreshObjective). Use `GameRefs.Driver.Cam` for the in-car part.
- `Assets/Editor/ProjectSetup.cs` — `DarkRoad.EditorTools.ProjectSetup.Run()` (batchmode -executeMethod): creates HDRP asset
  (`HDRenderPipelineAsset`) w/ volumetrics + SSAO + SSR + contact shadows enabled, assigns to GraphicsSettings + all quality
  levels, sets Player activeInputHandler = Both, color space Linear; imports textures from `Assets/Art/Textures/*.jpg`
  (normal maps `*_nor_gl_*` as NormalMap), builds `Assets/Resources/Materials/*.mat` (HDRP/Lit) from them (Road=asphalt_02,
  ForestGround=forest_leaves_02, Bark=pine_bark, Concrete=concrete_wall_008, LabFloor=concrete_floor_worn_001,
  HouseWall=plastered_wall, GarageDoor=rusty_metal_shutter, Gravel=gravel_road, RustyMetal=rusty_metal_02,
  LabWall=concrete_wall_008, others procedural colors), sets tiling sensible; HDRI `Assets/Art/HDRI/*.hdr` imported as
  Cubemap and copied/loaded as `Resources/NightSky`; creates `Resources/NightVolumeProfile.asset` (HDRI sky dim, volumetric
  fog dark blue-grey, fixed exposure, bloom, vignette, film grain, tonemapping ACES, slight chromatic aberration);
  creates `Assets/Scenes/Main.unity` with a `Bootstrap` GameObject; adds it to build settings.
  Also `DarkRoad.EditorTools.ProjectSetup.BuildWindows()` -> `Builds/DarkRoad.exe`.

### BLENDER agent — title screen art only: `Assets/Resources/TitleScreen.png` (+ `Art/Title/` sources). No code.
