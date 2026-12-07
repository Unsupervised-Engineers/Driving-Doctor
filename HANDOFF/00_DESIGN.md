# DARK ROAD — Game Design (source of truth)

First-person horror driving game. Unity 6000.3.30f1 LTS, HDRP 17.3, PC keyboard+mouse. Night, fog, realism.
Everything is built **procedurally from code at runtime** (one scene `Assets/Scenes/Main.unity` with a `Bootstrap` object).
Ghost/monster = **red block** placeholder (emissive red, ~1.2 x 2.6 x 1.2 m, glowing core sphere on the chest = weak point).

## Story / flow
1. **Intro cutscene (first person, no control)**: Night. Scientist walks out of his house front door to his car parked in the
   driveway, beside the garage. Gets in, engine starts, headlights on. Looks at rear-view mirror: garage door behind.
   BANG (garage door dents, camera shake). BANG again. Third BANG: door bursts, red glow, the red block crawls out and
   stares into the mirror. Subtitle: "No... not tonight. The containment— I have to get to the lab." Control given.
2. **DRIVING phase** (Dr.-Driving-style road driving): winding forest road loops around the valley; lab is in the middle.
   Ghost chases from behind. You only ever see it in the **rear-view mirror and the two side mirrors**.
3. **Two TOOL STOPS** on the road (mandatory): road is blocked by a boom barrier. Park inside the marked bay (speed < 3 km/h,
   car inside bay), hold **F** for 3 s to grab the tool (ghost still attacks!). Barrier opens.
   - Stop 1: abandoned **gas station** -> **FUSE** (high-voltage fuse).
   - Stop 2: **ranger station** -> **WRENCH** (valve wrench).
4. If the car survives -> drive into the lab driveway -> **LAB phase** directly (ghost follows you inside).
5. If **car health hits 0** (4 hits) -> engine dies, car rolls to a stop -> fade -> **FOREST phase**: you are on foot,
   crawling through the forest toward the lab (center of map). Any tools not yet collected must be picked up on foot
   at the stop buildings (they're beside the road). Ghost is **blind**: it hunts by **sound**.
6. **LAB phase**: lab building interior is a **maze** (dark, flickering lights). Blind ghost hunts inside.
   Final task in the Containment Room at the far end of the maze:
   1) Insert **FUSE** in breaker panel (hold F 2 s) -> power on, lights turn red-alarm.
   2) Open coolant **valve** with **WRENCH** (hold F 4 s, valve SQUEAKS = loud noise every second -> ghost comes!).
   3) Press **LURE BEACON** button (very loud pulse) -> ghost walks to the chamber. Hide.
   4) When the ghost is **inside the containment chamber**, pull the **LEVER** (F) -> field slams shut -> WIN cutscene.
7. Caught by ghost on foot = death -> fade -> respawn at last checkpoint (forest entry, each tool pickup, lab entry).

## CORE MECHANIC: split attention (driving vs fighting) — the hook
You can never watch the road AND fight at the same time. Every attack forces a real-time choice.
- **Look modes (DriverView)**: Forward (default) | hold **Q** = look out left window | hold **E** = look out right window |
  hold **Right Mouse** = turn around, look through rear window. Turning takes ~0.25 s (not instant).
  While looking away: mouse aims inside a cone, **Left Mouse** fires. You cannot see the road ahead (rear look) or only
  partially (side look).
- **Steering authority**: forward 100%. While looking left/right: 60% (one hand). While looking back: 40% + car slowly
  drifts (road camber). While **reloading (R, 1.6 s)**: 0% — both hands on the gun, car just goes straight. Throttle holds.
- **Fairness cues while looking away**: rumble-strip sound when near road edge, dashboard proximity BEEP (faster = closer)
  when an obstacle is ahead within ~2.5 s, engine pitch tells speed.
- **Ghost attack cycle (AttackDirector)**:
  1. Stalk: ghost follows 20–40 m behind (visible in rear mirror sometimes, flickering).
  2. **Telegraph (1.2–2.2 s, shrinks with difficulty)**: ghost moves to Rear-Left / Rear-Center / Rear-Right and its core
     glows bright. It shows up in the matching mirror (left mirror / rear-view / right mirror). Whisper/shriek audio.
  3. **Lunge**: rear attack comes to the rear window; side attacks come alongside the side window.
     Player must look the RIGHT way (Q / E / RMB) and shoot it. Core hit = 2 dmg, body hit = 1 dmg. 3 dmg repels it
     (stagger, knocked back 40 m, cooldown). Looking the wrong way wastes the window.
  4. If lunge not repelled in time -> **LATCH**: ghost grabs the car (camera shake, car slows 30%, steering jitter).
     You have 3 s to shoot it off; failure = car damage 1 and it lets go. A lunge that connects = 1 car damage too.
  - **The director is mean**: it prefers starting telegraphs right before a curve or a hazard ahead, so the player has to
    decide: shoot first or dodge first. Difficulty ramps with distance travelled.
  - **Road sabotage**: sometimes the ghost runs ahead off-road and throws a hazard onto the road (fallen log / wrecked car /
    debris) ~80–120 m ahead -> player must look forward and swerve.
- **Speed vs safety**: ghost base speed ~ 60 km/h rising to ~85. Driving fast keeps it farther (fewer attacks) but curves
  and hazards punish speed; crashing into a hazard > 25 km/h = 1 car damage.
- **Ammo**: revolver 6 rounds, reload 1.6 s (0 steering!). Reserve 24 while driving; **perfect repel (all core hits)**
  gives +3 ammo. On foot: whatever is left; ammo boxes at stops.
- **Combo**: consecutive perfect repels raise score multiplier (shown at end).
- **Car health**: 4. Visual: cracked windshield/mirrors, smoke from hood, flickering headlights, engine sputter.

## FOREST phase (stealth)
- Default movement = **crawl** (1.2 m/s, very quiet). Hold **Shift** = crouch-run (3.2 m/s, loud). **C** toggles nothing (crawl only).
- **Noise**: every footstep emits noise (crawl 2 m radius, crouch-run 12 m). On asphalt road x2.5.
  **Twigs** (pale sticks scattered in forest): stepping on one = SNAP, 18 m noise.
- **Hold breath (Space)**: when the ghost is close your breathing becomes audible (4 m noise every 2 s). Holding breath
  stops it for up to 6 s, then a loud gasp (8 m).
- **Throw rock (G)**: rock lands where you aim, impact = 20 m noise -> lure the ghost away. 5 rocks (more under trees? no).
- **Gun on foot**: shooting = 60 m noise, but a hit staggers ghost 4 s.
- **Blind ghost**: Wander (slow 1.5 m/s) -> hears noise within its radius -> Investigate (3.5 m/s to noise pos) ->
  if player makes noise within 6 m -> Charge (7 m/s) -> catch radius 1.4 m = death. Phases through trees.
  In lab it follows the maze (grid pathfinding). Heartbeat audio scales with proximity.
- HUD shows a **noise ring** meter and a compass arrow to the current objective.

## World layout (see WorldLayout.cs — shared constants)
- Lab at the world origin. Road = winding ring around it (radius ~230 m), ~1.6 km long, from House (start) clockwise
  ~300 degrees, then a straight driveway inward to the lab entrance. Stops at 30% and 62% of road length.
- Terrain: gentle hills, dense pine forest everywhere except road corridor, stops, house, lab clearing.

## Controls
WASD/arrows drive (W throttle, S brake/reverse, A/D steer), Space handbrake (driving) / hold breath (on foot),
Q/E/RMB look, LMB shoot, R reload, F interact (hold), G throw rock, Shift crouch-run, Esc pause, F12 screenshot.
