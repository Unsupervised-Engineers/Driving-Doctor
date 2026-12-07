# NOTES — OnFoot agent

## Files (all in `Assets/Scripts/OnFoot/`, namespace `DarkRoad`)
- `PlayerOnFoot.cs` — `PlayerOnFoot : MonoBehaviour`
- `BlindGhost.cs` — `BlindGhost : MonoBehaviour, IShootable` + `BlindGhostHitbox` (forwards OnShot from body/core colliders)
- `TwigScatter.cs` — `static class TwigScatter` + `Twig : MonoBehaviour`
- `ThrownRock.cs` — `ThrownRock : MonoBehaviour`

## Public API
- `static PlayerOnFoot Spawn(Vector3 pos, Quaternion rot)` — reuses the existing instance on repeat calls (teleports + reactivates view).
  Builds CharacterController (h 0.6, r 0.3), camera child "OnFootCamera" at 0.55 m (FOV 70, HDAdditionalCameraData, AudioListener,
  tag MainCamera), dim HDRP spot flashlight, `Gun` component on the camera. Sets `GameRefs.Player` / `GameRefs.MainCamera`.
  First call runs `TwigScatter.Scatter(1400)`.
- `void Teleport(Vector3, Quaternion)`, `void ActivateView()`, `Camera Cam`, `Gun Gun`, `int Rocks` (5), `bool HoldingBreath`, `bool Running`.
- `static BlindGhost Spawn(Vector3 pos)` (reuses existing instance -> ResetTo), `void ResetTo(Vector3)`, `State Current`
  (`enum State {Wander, Investigate, Charge, Stunned}`), `OnShot` (any hit = Stunned 4 s).
- `TwigScatter.Scatter(int count)`, `TwigScatter.ScatterAround(Vector3 center, int count, float radius)`, `TwigScatter.CheckStep(Vector3)`.
- `ThrownRock.Throw(Vector3 origin, Vector3 velocity, Collider ignore)`.

## Controls (only when Phase is Forest or Lab and timeScale > 0)
Mouse look (cursor locked), WASD crawl 1.2 m/s, Shift crouch-run 3.2 m/s, Space hold breath (max 6 s -> gasp 8 m noise, 2.5 s lockout),
G throw rock, LMB `Gun.TryFire(camera ray)`, R `Gun.StartReload()`, hold F interact, T flashlight.

## Tuning
- Footstep noise: crawl 2 m / run 12 m, x2.5 on road (|SignedLateral| < RoadHalfWidth, Forest phase only). Stride 0.6 / 0.85 m.
- Breathing: ghost < 10 m -> `breath` SFX + 4 m noise every 2 s unless holding breath.
- Twig: 18 m noise, step radius 0.42 m, re-arms after 25 s. 14 extra twigs spawned ~16 m ahead every 20 m crawled (cap 1800, oldest recycled).
- Rock: 0.6 kg, v = fwd*13 + up*3, first impact 20 m noise (emitted with fromPlayer=false so HUD meter doesn't spike).
- Interact: `noisePerSecond` emitted as a noise of that radius once per second while holding F.
- Ghost: Wander 1.5 (forest: wanders to random point within ~16 m of player, max 22 m step), Investigate 3.5 (only if
  distance to noise <= noise radius; lingers 2.5 s), Charge 7 (noise within 2.5 m of the player AND player < 6 m from ghost;
  3 s memory, drops to Investigate if player > 14 m), catch 1.4 m (4 s cooldown), stun 4 s.
  Lab: when ghost or goal is inside `GameRefs.Lab.Contains`, follows `FindPath` waypoints (repath 0.6 s); floor via raycast
  (ignores own colliders), elsewhere `WorldBuilder.GroundHeight`. Phases through everything (transform-moved, kinematic RB).
- Audio: `ghost_hum` loop 3D on ghost; `heartbeat_loop` 2D, volume/pitch by distance (30 m). Shriek on charge/stun, whisper on investigate.

## Known gaps / assumptions
- `Gun.Clip`/`Gun.Reserve` treated as readable only; on-foot gun ammo is topped up via `AddAmmo` to match the car gun's total
  (can't reduce below Gun's default without setters). Gun is assumed to emit its own 60 m noise when on foot (per contract).
- If Gun reads LMB/R input itself as well, firing could double — Car agent's Gun should NOT poll input.
- Ghost colliders are non-trigger (so gun raycasts hit them even with QueryTriggerInteraction.Ignore); player CC is blocked by them,
  catch radius 1.4 m is larger than the box so catching still works.
- Lab ghost: if FindPath fails (e.g. goal outside the lab) it walks straight.
