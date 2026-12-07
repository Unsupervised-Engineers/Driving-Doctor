# NOTES — Car agent

## Files (`Assets/Scripts/Car/`)
- `CarController.cs` — raycast-suspension arcade car + `Spawn` (builds everything, sets `GameRefs.Car` / `GameRefs.Driver`).
- `CarBuild.cs` — primitive helpers (`Prim/Box/Beam/SpotLight/PointLight/AddCrack`) + body, cockpit interior, wheels, lights.
- `DriverView.cs` — first-person cam (FOV 70, MainCamera tag, AudioListener, HDAdditionalCameraData SMAA), look modes, aim cone, fire/reload, cues, interact-from-car.
- `Gun.cs` — revolver (reusable on foot).
- `Mirrors.cs` — 3 mirror cams -> RenderTextures (512x192 rear, 256x192 sides) on HDRP/Unlit quads flipped via `_UnlitColorMap` scale (-1,1) offset (1,0).
- `CarDamage.cs` — subscribes `GameManager.I.OnCarDamaged`: windshield crack stars, mirror cracks, hood smoke puffs, headlight flicker, `HUD.SetCarHealth`.

## Public API (contract + extras)
- `CarController`: `static Spawn(pos,rot)`, `SpeedKmh`, `SteerAuthority`, `InputEnabled`, `SpeedMultiplier`, `Kill()`, `ApplyImpulseShake(float)`, `Body`.
  Extras: `StartEngine()`, `StopEngine()`, `SetHeadlights(bool)`, `EngineOn`, `Killed`, `DriftSteer`, `Shake`, `SteerInput`, `Throttle`,
  `Mirrors`, `Driver`, `Gun`, `Parts`, `HeadlightFlicker`.
- `DriverView`: `Mode`, `Cam`, `SetActive(bool)` (also toggles mirror cams, AudioListener, MainCamera tag), extras `Gun`, `Listener`,
  `static Vector3 HeadForward` (car-local head pos (-0.38,1.22,-0.05)), `static Create(car)`.
- `Gun`: `Clip`, `Reserve`, `ClipSize`, `Reloading`, `TryFire(Ray)`, `StartReload()`, `AddAmmo(int)`, extras `OnFoot` (auto = not under a CarController;
  shots emit 60 m noise when true), `Recoil` (0..1 decaying), `event OnHit(RaycastHit,int)`, `RefreshHUD()`.
- `Mirrors`: `Cams[3]`, `Quads[3]`, `Crack(Slot)`, `SetCamerasEnabled(bool)`, `brightness`. Slot order Rear/Left/Right.

## Integration notes / gaps
- **Car collider is on layer 2 (Ignore Raycast)** so suspension/gun/cue rays skip it. Ghost agents raycasting for the car must not rely on hitting it.
- Car crash damage ignores colliders under a `ChaseGhost` (so ghost lunges don't count as crashes) and ground contacts.
- **Engine/headlights**: off at spawn; `StartEngine()` auto-called when Phase becomes Driving. Cutscene: call `GameRefs.Car.StartEngine()`
  at the "engine starts" beat (fallback heuristic: if during Cutscene the driver cam sits at the head position for 1.5 s, engine starts).
  Engine stops automatically in Forest/Lab/Win.
- DriverView only controls the camera transform while Phase==Driving (cutscene is free to move `GameRefs.Driver.Cam`; on entering
  Driving it snaps the head back to the seat, keeping the current yaw and smoothing to forward).
- DriverView locks the cursor during Driving when `Time.timeScale > 0`; pause menu should unlock it.
- Latch: when `SpeedMultiplier < 0.95` the car adds steering jitter itself.
- Glass windshield/rear window quads are only created if `Mats.Get("Glass")` is transparent (`_SurfaceType` == 1); otherwise openings are left empty.
- Cracks are thin pale shard boxes (no transparency needed). Smoke = world-space grey spheres (no particle shader issues).
- Mirror cams are 3 extra HDRP cameras (perf!). If too slow: lower RT size, or disable side cams every other frame. Headlight light-layer culling not done.
- If HDRP Unlit mirrors look blown out/dark under the night exposure, tune `Mirrors.brightness` (applied to `_UnlitColor`) or `_EmissiveExposureWeight`.
- Proximity beep: SphereCast r=1 m on layer Default from front bumper, distance max(8, v*2.5 s); hazards = collider with attachedRigidbody or a
  "Hazard*" name within 3 parents, hit point within road width. Rumble strip when |SignedLateral| > RoadHalfWidth-1.15 and > 12 km/h.

## Tuning
mass 1200, COM (0,0.38,0.08), springK 32000, damper 3800, rest 0.35, wheel r 0.34, lateralGrip 9/s (rear x0.22 on handbrake),
maxTireAccel 12, engineForce 7200 N, brake 11000 N, top 110 km/h (x SpeedMultiplier), reverse 28 km/h, steer 34°->8° with speed.
Look yaw: Left -85, Right 78, Back 172 (SmoothDampAngle 0.07 s ≈ 0.25 s turn). Steer authority 1 / 0.6 / 0.4 (+0.12 drift) / 0 reload.
Headlights 9000 cd spot 62°, range 85 m (left one casts shadows).
