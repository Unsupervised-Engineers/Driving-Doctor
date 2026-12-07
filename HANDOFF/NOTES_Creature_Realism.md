# NOTES — Creature realism (phase 2b)

The red-block ghosts are replaced by a procedural, skinned **escaped experiment**: a tall, emaciated, pale grey humanoid
(~2.5 m upright) with overlong arms, a hunched spine, visible ribs/vertebrae/shoulder blades/collarbones, a narrow skull
with deep eye sockets and a lipless jaw of needle teeth, long hooked clawed fingers and toes, torn lab restraints
(wrist/ankle/upper-arm cuffs with buckles, chest + waist straps, a collar with a broken chain link, two dangling torn
straps that swing as pendulums) and a glowing red **implant in the sternum** (= the gameplay weak spot / "core").
All gameplay, public APIs and states of `ChaseGhost`, `AttackDirector`, `Hazard*`, `BlindGhost` are unchanged.

## Files
| File | What |
|---|---|
| `Assets/Scripts/Creature/CreatureMeshBuilder.cs` | Procedural mesh: lofted tubes (parallel-transport frames, rounded caps), deformed ellipsoids, bands; finite-difference normals; per-vertex bone weights with blended joints; 22-bone flat rig, identity bind rotations. Submeshes: 0 skin, 1 strap, 2 bone/teeth/claws/buckles, 3 mouth, 4 implant, 5 eyes (chase only). Blind variant: no eyes, torn blindfold over the sockets. ~15k verts / 26k tris. |
| `Assets/Scripts/Creature/CreatureRig.cs` | `CreatureRig.Create(parent, blind)` (prefab → runtime mesh asset → runtime-generated mesh; returns null on failure so callers keep the block). Procedural animation in `Animate(dt)`: walk (lateral sequence) → bound/gallop blend by speed, world-planted feet snapped to `WorldBuilder.GroundHeight` (+0.15 m on the road) with 2-bone IK (knees forward, elbows back/out = spider-like), spine flex/hump, ribcage breathing (bone scale), held "snap" twitches, stutter freezes, rare 85° head-roll glitch, head tracking, jaw, rearing attack pose with clawing reach, straps as Verlet pendulums, hit recoil, stagger. Blind: subscribes to `NoiseSystem.OnNoise` → head snaps toward the sound and tilts (dog-like listening). |
| `Assets/Scripts/Creature/CreatureDebug.cs` | Screenshot showcase (only with `-creatureshot` or a `-shot creature*` name). |
| `Assets/Editor/Creature/CreatureSetup.cs` | `DarkRoad.EditorTools.CreatureSetup.Run()` (idempotent): generates tileable procedural textures, HDRP materials, mesh assets and prefabs. `-creatureRegen` forces texture regeneration. |
| `Assets/Scripts/Ghost/ChaseGhost.cs` | Visual swap only: creature child, block renderers hidden (colliders kept), core hitbox + red glow light follow the implant, creature faces the car when attacking / its travel direction while stalking, rears up + claws at the window during Lunge/Latched, mirror flicker kept. |
| `Assets/Scripts/OnFoot/BlindGhost.cs` | Visual swap only: blind creature child (colliders/behaviour unchanged), state-driven agitation/jaw/rear-to-listen, glow follows the implant. |
| `Assets/Art/Creature/Tex/*` | Procedural (generated, no external licence) skin albedo/normal/mask (1024, mottled bruising, veins, pores, wrinkles, wet patches in smoothness) and strap canvas/leather (512). |
| `Assets/Resources/Creature/` | `CreatureMesh_{Chase,Blind}.asset`, `Creature_{Chase,Blind}.prefab`, `Materials/Creature{Skin,Strap,Bone,Mouth,Implant,Eyes}.mat`. |

## Materials
- `CreatureSkin`: HDRP/Lit, **Material Type = Subsurface Scattering**, HDRP built-in `SkinDiffusionProfile` (already in the
  global diffusion profile list), subsurface mask 0.85, smoothness remap 0.42–0.93 from the mask (wet sheen), normal 1.35.
- `CreatureEyes`: faint warm emissive (14) so the eyes glint in the mirrors. Chase implant uses ChaseGhost's pulsing core
  material instance; blind uses `CreatureImplant` (emissive 40).

## Mirror-only visibility
There is no layer/culling-mask trick in the project: the chase ghost is "mirror-only" because it always stays behind the car
(and is only active in Driving/cutscene). The creature is a child of the ghost root and is toggled with the same `show` flag,
so this is unchanged. Mirror cameras (far clip 150 m) render it like any other renderer.

## Screenshots
`tools/unity.sh shot creature_a "0,1.5,-44,0,4"` etc. For `creature*` shots the camera y is HEIGHT ABOVE GROUND and the
debug code spawns creatures in front of the camera with a headlight-like spot: `_a` crawl + blind listener, `_b` rearing
close-up, `_c` gallop, `_d` blind close-up. Use slightly different x per shot so each new pose is detected.

## Tuning
- Gait: `CreatureRig.Animate` → `stride`, `duty`, `liftH`, `offWalk/offGallop`, pelvis heights (0.8 crawl / 1.0 rear), spine pitches.
- Horror motion: twitch amplitude `7 * Agitation`, freeze every 2.5–7 s / agitation, head roll every 5–13 s.
- Shape: radius tables `TRX/TRZ` (torso), `TorsoRadius` (ribs, belly, spine), `SkullDeform` (head), limb radius lambdas.
