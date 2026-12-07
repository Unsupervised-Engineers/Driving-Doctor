# NOTES — World agent

## Files (`Assets/Scripts/World/`)
- `RoadPath.cs` — closed-form road: ring (R=230 + tapered sin wobble, CCW from 330° for 280°) -> quadratic-bezier corner -> straight driveway north along x=0 to (0,0,-24) (lab south door at z=-22). Resampled every 1 m; heights roll ±7 m and blend to 0 inside the lab clearing.
- `WorldBuilder.cs` — `Build()`, height field, terrain chunks, road/shoulder/lines/guard-post meshes, house+garage, street lamps, moon + volume. Also contains `LightFlicker` and `LabEntryTrigger` MonoBehaviours.
- `Forest.cs` — jittered-grid pines (≈3–4k), combined per 64 m cell into Trunks (Bark) + Canopy (PineNeedles) meshes; CapsuleColliders only for trunks within ~14 m of the road centerline+halfwidth.
- `ToolStop.cs` — the two stops (bay, boom barrier, jersey blocks, buildings, 2 interactables each).
- `MeshKit.cs` — small mesh builder (Quad/Box/Cylinder/Cone -> Mesh, UInt32 index when >65k verts).

## Public API (contract + extras)
- `RoadPath`: `Length`, `GetPoint(s)`, `GetTangent(s)` (flat xz unit), `GetRight(s)`, `ClosestS(p)`, `SignedLateral(p)` (+ = right), `Curvature(s)` (1/m, **+ = road turns right, - = left**; ring is CCW so mostly negative). Extras: `GetTangent3D(s)`, `GetRotation(s)`, `SampleCount`, `SamplePoint(i)`, `Smooth(a,b,x)`. Sets `GameRefs.Road` in `Init()`.
- `WorldBuilder`: `Build()`, `CarSpawnPose` (s=13, 1 m right of center, facing +s), `GarageDoor` (pivot bottom-center, forward faces the car; child "DoorPanel" 5x2.6 m, no collider), `HouseDoorPos`, `GroundHeight(x,z)` (exact terrain triangle interpolation), extras: `RoadDistance(x,z)` (≈ dist to road centerline, 999 far away), `InPad(x,z,margin)`, `StopS[2]` (road s of each stop), `Root`, `Moon`, `Box(...)`, `MakeLight(...)` (lumen, HDRP light data ensured).
- `ToolStop.Stops[0/1]`: `bayCenter`, `bayRot`, `baySize`, `InBay(p)`, `BarrierOpen`, `OpenBarrier()`, `roadS`.
- `Forest.TreePositions` (List<Vector3> trunk bases) — useful for TwigScatter / ghost cover.

## Behaviour
- Stops at `Stop1Fraction/Stop2Fraction * Length`. Bay = 5 x 12 m on the RIGHT shoulder (outer side of the ring), centered at lateral HW+3.2. Barrier 9 m past bay center; arm has an invisible 1 m-tall BoxCollider; opens (rotates up 84° over 1.6 s, `metal_clank`) on pickup. Jersey walls left/right of the barrier stop drive-arounds.
- Car pickup Interactable: usableFromCar, hold 3 s, radius 7, canUse = !HasTool && `Car.SpeedKmh < 3` && car pos inside bay rect. lockedPrompt "Park inside the bay and stop". On-foot pickup (hold 2 s) at the shop fuse box / ranger hut tool rack. Either one marks both used, calls `GiveTool`, opens barrier, `SetCheckpoint(nextToStop, faceLab, GamePhase.Forest)`.
- `GameManager.StopPositions[i]` = bay centers; `GameManager.LabEntrance` = (0,0,-25) (Lab agent may overwrite — fine).
- Lab entry: `LabEntryTrigger` at (0,0,-30) polls the car (|dx|<7, |dz|<6) while Driving -> `Car.InputEnabled=false`, `EnterOnFoot(Lab.EntranceInside, Lab.EntranceRot, GamePhase.Lab)` (fallback (0,0.2,-19)).
- Lighting: Moon directional 0.6 lux pale blue, soft shadows, other directional lights disabled. Global Volume with `Resources/NightVolumeProfile`, else code fallback (VisualEnvironment HDRI from `Resources/NightSky` or gradient, volumetric fog MFP 70 m, fixed exposure -1.5).
- Lamps: 5 along the inner roadside, 3 lit (2 flicker), 1 head hanging broken. Gas station canopy fluorescent flickers. Porch lights at house + ranger hut; faint red glow inside the garage.

## Known gaps / tuning
- No ammo boxes at stops (design mentions; not in contract) — easy to add an Interactable calling the player's Gun.AddAmmo.
- Terrain beyond ±360 m isn't built (road max radius ≈ 270 m; hills rise outside the ring to hide the edge; fog hides the rest).
- Road heights vary ±7 m; if the car feels bumpy, lower amplitudes in `RoadPath.Init` (5/2 m sines).
- Forest density: `Forest.Spacing` (8.5 m) and the Perlin clearing threshold (0.3).
- Barrier/house use primitive cubes (stretched UVs on textured mats).
