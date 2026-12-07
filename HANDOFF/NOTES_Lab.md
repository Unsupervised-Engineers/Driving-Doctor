# NOTES — Lab agent

## Files
- `Assets/Scripts/Lab/LabMaze.cs` — `LabMaze` (building, maze, lights, entrance door, A*).
- `Assets/Scripts/Lab/LabTask.cs` — `LabTask` (Containment Room finale). Added automatically by `LabMaze.Build()`.
- `Assets/Scripts/Lab/FlickerLight.cs` — `FlickerLight` (fluorescent flicker/strobe + static `MakeLight` helper that adds
  `HDAdditionalLightData`), `AlarmPulse` (red alarm pulse).

## Public API (per contract)
- `static LabMaze Build()` — sets `GameRefs.Lab`, `GameManager.LabEntrance = (0,0,-25)`.
- `Vector3 GhostSpawnPoint` (farthest dead-end from the entrance, BFS), `Vector3 ContainmentRoomCenter` (0,0,16),
  `Vector3 EntranceInside` (0,1,-19.5) + `Quaternion EntranceRot` (facing +Z), `bool Contains(Vector3)`,
  `bool FindPath(Vector3 from, Vector3 to, List<Vector3> path)` — A* over the 11x11 cells; path = cell centers (start cell
  skipped) + final `to`, all at `from.y`. Clears the list. Returns false if unreachable.
- Extras: `Vector3 ChamberCenter`, `bool Powered`, `void PowerOn()`, `void SetStrobe(bool)`, `static CellCenter(i,j,y)`,
  `static CellOf(p, out i, out j)`, `bool Open(i,j,dir)`.
- `LabTask`: `bool PowerOn, ValveOpen, BeaconActive, Contained`.

## Layout
- Grid: cell (i,j) center = (-20+4i, y, -20+4j); j=0 is south. Seed 1337 (deterministic), recursive backtracker + 10% loops.
- Entrance gap on south face at cell (5,0), x -1.2..1.2, closed door panel with collider (World agent's car trigger should
  fire before the car reaches z=-22). Lit sign + flickering spot light above the door.
- Entry hall = row 0, cells 3..7 merged. Containment Room = cells i 4..6, j 8..10 (x -6..6, z 10..22), always open from
  the south center (5,7)->(5,8).
- Chamber = glass box over cell (5,9), opening on the SOUTH side. Pathfinding treats its N/W/E sides as walls, so the ghost's
  A* path always enters through the opening. Chamber radius for the lever check: 1.9 m (flat).
- Stations along the north wall (z=21.4): breaker x=-4.5, valve x=-1.5, beacon x=1.5, lever x=4.5 (Interactable radius 1.8).

## Finale
1. Breaker (needs Fuse, hold 2 s) -> `LabMaze.PowerOn()` (6 red pulsing alarm lights + `alarm` loop), noise 20.
2. Valve (needs power + Wrench, hold 4 s, `noisePerSecond = 15`). LabTask also plays `valve_squeak` + `NoiseSystem.Emit(…,15)`
   every second while the player is in range holding F (the OnFoot hold logic may also emit noisePerSecond — harmless).
3. Beacon (needs valve open; re-usable) -> `NoiseSystem.Emit(chamberCenter, 80, false)` every 1.5 s for 15 s, all
   fluorescents strobe + chamber strobe light, `beep` each pulse.
4. Lever (needs beacon active; re-usable): ghost in chamber -> blue field walls slam down, `containment_hum`, BlindGhost
   component disabled, `GameManager.I.Win()` + `CutsceneDirector.PlayWin()`; else "It's not inside yet!".
- Objective: while the player is inside the Containment Room, LabTask sets the step objective (compass -> next station).

## Entrance door (on foot)
Interactable `LabDoorInteract` at (0,1,-23.2), radius 3, hold 1 s, usable only when Phase==Forest: SetPhase(Lab),
Player.Teleport(EntranceInside), BlindGhost.ResetTo(GhostSpawnPoint), checkpoint, RefreshObjective.

## Lights / tuning
- 12 fluorescent point lights (600 lm, range 7, shadows on 3: hall, center maze, room) + entrance spot (1500 lm, shadows).
  `fluorescent_buzz` loop on every 3rd light (vol 0.12). Light intensities assume HDRP default lumen units — tune if
  the exposure from NightVolumeProfile makes them too bright/dim.
- Alarm lights 1500 lm red, range 10, pulse speed 2.2.

## Known gaps
- Not compiled (no Unity run). Floor slab at y -0.3..0 extends 0.5 m past walls; terrain must be flat at y=0 in the clearing.
- No windows/exterior detail beyond the sign, door frame and roof slab.
