# NOTES — Roadside agent (phase 2b realism)

Entry: `Roadside.Build(Transform root, RoadPath road)` — called by `WorldBuilder.Build()` right after `BuildLamps` (TERRAIN added the call).
Everything is created under `World/Roadside`. Each sub-builder runs in its own try/catch, so a failure only loses that layer.

## Files
- `Assets/Scripts/World/Roadside.cs` — runtime builder + `RoadsideRetro` (fake sign retroreflection) + `RoadsideBlinker` (amber barricade lamp).
- `Assets/Scripts/World/RoadsideTex.cs` — procedural textures: vector stroke font, sign art (curve arrows, chevrons, deer, SPEED LIMIT 35,
  rusty "RESTRICTED / LAB - NO ENTRY / AUTHORIZED PERSONNEL ONLY" with rust, drips, bullet holes, ROAD WORK AHEAD, green MILE markers),
  cone bands, and HDRP decal map sets (albedo+alpha, normal, mask R=metal G=AO B=blend A=smoothness) for puddle / skid / crack / patch / oil / leaves.
- `Assets/Editor/Roadside/RoadsideSetup.cs` — `DarkRoad.EditorTools.RoadsideSetup.Run()` (idempotent, no Exit): bakes the procedural textures to
  `Assets/Resources/Roadside/Tex/*.png`, builds HDRP/Lit + HDRP/Decal materials in `Assets/Resources/Roadside/Materials/`, and prefabs
  `Assets/Resources/Roadside/{covered_car, concrete_road_barrier_02, old_tyre}.prefab` (height-normalised, LODGroup cull 1.2 %, BoxCollider on car/barrier).
- `Assets/Art/Roadside/` — CC0 Poly Haven downloads (~18 MB): models `covered_car`, `concrete_road_barrier_02`, `old_tyre` (1k);
  textures `metal_plate` (guardrail/posts/sign backs/transformer), `rough_wood` (utility poles), `rusty_metal_02` (fallback concrete mat). License: CC0 (polyhaven.com).

## What gets built
| Layer | Details |
|---|---|
| Guardrails | Steel W-beam (9-point profile, smooth normals, double-sided) on the OUTSIDE of curves (|curvature| > 1/170) and where the ground drops > 1.6 m within 4–8 m; dilated 12 m, gaps < 25 m filled, runs < 30 m dropped. Rail face at `HW + RailLateral` (1.05 m), centre 0.55 m above the road, follows road height. Flared + buried end terminals (6 m). I-beam posts every 1.905 m down to the ground, blockouts, reflector tabs every 3rd post. Thin `BoxCollider`s (0.3 × 0.9 m, 4 m pieces) under `GuardrailColliders` so the car scrapes along them. |
| Delineators | White posts with black band + reflector (white on the right, amber on the left), every 30 m (16 m on curves), both sides, skipped where a rail exists, near lamps/poles/pads/lab clearing. No colliders. |
| Signs | SPEED LIMIT 35 (×2), deer crossing (×2), curve warnings 65 m before sharp curves (up to 9) + chevron alignment signs along the outside of those curves, ROAD WORK AHEAD, rusty two-post LAB RESTRICTED sign on the last stretch before the lab clearing, green MILE markers every 0.2 mi (7.2, 7.4, …). Galvanised post + back plate. Face material emissive map = sign texture; `RoadsideRetro` sets `_EmissiveColor` per sign via MaterialPropertyBlock from the car's position/heading (headlight cone, facing², distance falloff) → signs "light up" in the headlights. |
| Utility poles | Wooden (rough_wood), 10 m, every ~44 m on the right (outer) side at `HW + 4.3`, slight random lean, crossarm + braces, 4 glass insulators, phone-cable clamp, a transformer can every 4th pole. Sagging wires (parabolic catenary, 4 power + 1 phone cable) as thin tube meshes. CapsuleCollider per pole. |
| Props | Covered (abandoned) car on the right shoulder at 0.24 L with a tyre; "crash" covered car nosed into the trees on the left at 0.69 L with skid decals leading off the lane, a tyre and a knocked-over cone; road-work site at 0.42 L (4 jersey barriers on the right shoulder, 7-cone taper, blinking amber barricade lamp with LookKit lens flare, tar patches); a few tyres in ditches and knocked-over cones. |
| Decals (HDRP DecalProjector) | Puddles (one under every street lamp + every 22–40 m, near-mirror smoothness 0.98 with flattened normals → SSR reflections), cracks (voronoi alligator + branching), tar patches with glossy crack sealant, oil stains, skid marks on curves, wet leaf litter along both edges. `drawDistance` 75 m, `fadeScale` 0.85. |

All small geometry is merged per (≈180 m road chunk × material) under `Roadside/Merged` (frustum-cullable; instancing-enabled mats).
Shadows only from guardrails/posts/poles/transformers; wires, delineators and signs' small parts are cheap. No shadowed lights (one 160 lm point light).

## Tuning
- `Roadside.RetroNits` (1.6) — sign glow in headlights; `Roadside.DecalDrawDistance` (75); `Roadside.RailLateral` (1.05).
- Placement rules are all in `Roadside.cs` (`BuildGuardrails` thresholds, `BuildDecals` spacing, `BuildSigns` list).
- To redraw sign/decal art: edit `RoadsideTex.cs`, rerun `tools/unity.sh area Roadside` (re-bakes PNGs + materials).
- Debug: the player log prints `[Roadside] built: …` counts and `[Roadside] pose <tag>: "x,y,z,yaw,pitch"` camera poses for `tools/unity.sh shot`.

## Known gaps
- Decals need the HDRP asset's decal support (on) and the road/terrain materials' "receive decals" (default on). Mirror cameras skip decals (LookKit cheap cams).
- Wires are 4-sided tubes (1.3–2 cm) — they alias to dotted lines at a distance; TAA/DLSS helps.
- Sign art uses a home-made stroke font (no proper highway font) — looks fine at driving distance.
- No breakable signs/delineators (no colliders on them by design); guardrails are static (no deformation).
- Only Poly Haven's `covered_car` is available as a car model, so both wrecks are tarp-covered cars.
