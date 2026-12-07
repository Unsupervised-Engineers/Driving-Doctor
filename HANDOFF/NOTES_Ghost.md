# NOTES — Ghost agent

## Files
- `Assets/Scripts/Ghost/ChaseGhost.cs` — `ChaseGhost` (+ small `GhostHitbox` forwarder on body & core colliders)
- `Assets/Scripts/Ghost/AttackDirector.cs` — scheduling, damage, rewards
- `Assets/Scripts/Ghost/Hazard.cs` — `Hazard` component + `HazardSpawner` static class

## Public API
### ChaseGhost : MonoBehaviour, IShootable
- `static ChaseGhost Spawn()` — builds root "ChaseGhost" (always active) with child "Visual" (GhostBody cube 1.2x2.6x1.2,
  "GhostCore" sphere w/ own collider, red HDRP point light), adds AttackDirector, sets `GameRefs.ChaseGhost`,
  places it 25 m behind the car, and calls `HazardSpawner.PlaceStatic(8)`.
- `enum State {Stalk, Telegraph, Lunge, Latched, Staggered, Sabotage}`, `State Current`, `LookMode AttackSide`, `bool IsThreatening`
- `bool CutsceneMode` — when true: AI off, Visual shown regardless of phase. `void PlaceAt(Vector3 pos, Quaternion rot)`.
  Cutscene usage: `g.CutsceneMode = true; g.PlaceAt(...)` each frame; set `CutsceneMode = false` when handing over to Driving.
- Visible only when `Phase == Driving` or `CutsceneMode`. AI runs only when Driving && !CutsceneMode.
- Extra: `AttackDirector Director`, `float DrivingTime, CarS, Gap`, `bool BeginAttack(LookMode side, float telegraph, float window)`,
  `bool BeginSabotage()`, `static Vector3 RoadPoint(RoadPath, s, lateral)` (extrapolates beyond road ends).
### AttackDirector : MonoBehaviour (on the ghost root)
- `float Difficulty` (0..1 = max carS / (0.85*Length)), `ResetSchedule()`, `OnAttackEnded()`, `OnLungeConnect/OnLatchFail/OnRepel`, `static bool InStopBay()`.
### HazardSpawner (static) / Hazard
- `GameObject SpawnAhead(float distance)`, `void PlaceStatic(int count)`, `GameObject SpawnAt(float s, int laneSign, Kind, bool dynamic)`,
  `bool NearStop(RoadPath, s, margin=40)`, `bool AnyHazardBetween(s0, s1)`. `Hazard.All` list, `Hazard.S`, `Hazard.Dynamic`.
- Root named `Hazard_<Kind>`, all child colliders named `Hazard...`, kinematic Rigidbody on root. Dynamic ones despawn 80 m behind car.

## Behaviour / tuning
- Stalk: 20–40 m behind (Perlin), speed 60→85 km/h with difficulty, lateral wander, body flickers. Gap > 60 m -> teleport to 48 m behind, 12 m off-road.
- Director: first attack ≥10 s (+0–3 s) after Driving starts; interval lerp(14→7 s)×0.85–1.15 after each attack ends;
  waits up to 3 s for a curve (|curvature|>1/90 at 35–95 m ahead) or hazard (35–110 m ahead). No attack if gap > 45 m (outrunning works).
  Parked in stop bay (car <8 km/h within 28 m of `GameManager.StopPositions[i]`): 50% postpone, longer telegraph/window, interval ×1.8.
  20% sabotage (after first attack, car > 25 km/h): ghost dashes ahead off-road, `SpawnAhead(90..120)`, teleports back behind.
- Telegraph 2.2→1.2 s at 7 m behind, lateral ±3.2 m (rear-left/center/right), `HUD.ShowWarning(side)` every 0.5 s, whisper.
- Lunge: shriek, side = 2 m outside door (carHalfWidth 0.95 + 2) at head height; back = 1 m behind rear (carHalfLen 2.3). Window 2.0→1.3 s (+0.4 s approach).
- Hits: core 2 / body 1 (uses `damage` passed by Gun), 3 to repel. During Lunge/Latched the hit only counts if `GameRefs.Driver.Mode == AttackSide`
  (Telegraph hits count regardless). Shooting a stalking ghost just flinches it back.
- Lunge not repelled -> `DamageCar(1,"ghost lunge")` + Latch (SpeedMultiplier 0.7, ApplyImpulseShake 0.35 every 0.3 s, yaw jitter torque);
  3 s to shoot off else `DamageCar(1,"ghost latch")` and it lets go (stagger 25 m).
- Repel: Combo++, Score += (perfect?150:100)×Combo, perfect (no body hits) -> `Gun.AddAmmo(3)` + subtitle; knocked back 40 m, stagger 2.5 s.
- Ghost colliders ignore car colliders via `Physics.IgnoreCollision` (no Rigidbody on ghost; it never pushes the car).

## Assumptions / gaps
- Car dimensions are hardcoded (`carHalfLen 2.3`, `carHalfWidth 0.95`, `headHeight 0.8` = root height above car origin; core sits +0.45 above root). Tune in inspector if car differs.
- Assumes `RoadPath.GetPoint` returns the road surface point and `GetTangent` is normalized.
- Core glow drives `_EmissiveColor` on an instanced copy of `Mats.Get("GhostCore")`; light intensity 400 (HDRP default units) pulses 0.3–2.5×.
- Gun must find `IShootable` on the hit collider's GameObject (or parent) — `GhostHitbox` sits on both GhostBody and GhostCore.
