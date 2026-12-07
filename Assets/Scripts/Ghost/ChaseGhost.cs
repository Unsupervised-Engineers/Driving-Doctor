// OWNER: Ghost agent (visuals: Creature agent). The chase ghost that hunts the car during the DRIVING phase.
// Visual = procedural creature (Assets/Scripts/Creature, CreatureRig); the original block/core colliders stay as hitboxes
// (renderers hidden); the core hitbox follows the creature's glowing chest implant. Falls back to the red block.
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace DarkRoad
{
    /// Forwards gun hits from a ghost collider (body or core) to the owning ChaseGhost.
    public class GhostHitbox : MonoBehaviour, IShootable
    {
        public ChaseGhost ghost;
        public void OnShot(RaycastHit hit, int damage) { if (ghost) ghost.OnShot(hit, damage); }
    }

    public class ChaseGhost : MonoBehaviour, IShootable
    {
        public enum State { Stalk, Telegraph, Lunge, Latched, Staggered, Sabotage }

        public State Current { get; private set; } = State.Stalk;
        public LookMode AttackSide { get; private set; } = LookMode.Back;
        public bool IsThreatening => Current == State.Telegraph || Current == State.Lunge || Current == State.Latched;
        /// When true the AI is off (intro cutscene drives the transform via PlaceAt). Ghost stays visible.
        public bool CutsceneMode;
        public AttackDirector Director { get; private set; }
        public float DrivingTime { get; private set; }   // seconds of AI-active driving since last Driving start
        public float CarS { get; private set; }          // car road distance
        public float Gap { get; private set; }           // carS - ghostS (meters behind the car)

        // ---- tuning ----
        public float stalkGapMin = 20f, stalkGapMax = 40f;
        public float catchUpGap = 60f, teleportGap = 48f;
        public float knockback = 40f, staggerTime = 2.5f;
        public int repelHP = 3;
        public float latchTime = 3f;
        public float carHalfLen = 2.3f, carHalfWidth = 0.95f, headHeight = 0.8f; // root height offset so the core is at head height
        const float HoverHeight = 1.4f;

        Transform visual, core;
        Renderer bodyR;
        Material coreMat; Color coreBaseEm;
        Light glow; const float GlowBase = 400f;
        AudioSource hum;
        CreatureRig creature; Vector3 creatureLastPos; Vector3 creatureVel; bool creaturePosInit;

        float ghostS, ghostLat;
        float stateT, stateDur, windowDur;
        int dmgTaken; bool bodyHit;
        bool wasAI, collisionsIgnored, speedMulSet, sabotageThrown;
        int sabotageSide = 1;
        float nextWarn, nextShake, hitFlash, twitch, staggerTilt;
        Vector3 pos;
        RoadPath road; CarController car;

        // ------------------------------------------------------------------ spawn / build
        public static ChaseGhost Spawn()
        {
            var root = new GameObject("ChaseGhost");
            var g = root.AddComponent<ChaseGhost>();
            g.Build();
            g.Director = root.AddComponent<AttackDirector>();
            g.Director.Init(g);
            GameRefs.ChaseGhost = g;
            if (GameRefs.Car)
            {
                var c = GameRefs.Car.transform;
                g.PlaceAt(c.position - c.forward * 25f + Vector3.up * HoverHeight, c.rotation);
            }
            g.visual.gameObject.SetActive(false);
            HazardSpawner.PlaceStatic(8);
            return g;
        }

        void Build()
        {
            visual = new GameObject("Visual").transform;
            visual.SetParent(transform, false);

            var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
            b.name = "GhostBody";
            b.transform.SetParent(visual, false);
            b.transform.localScale = new Vector3(1.2f, 2.6f, 1.2f);
            bodyR = b.GetComponent<Renderer>();
            Material bm = Mats.Get("GhostBody");
            if (bm == null) bm = Mats.Emissive(new Color(0.7f, 0.02f, 0.02f), 2f);
            bodyR.sharedMaterial = bm;
            b.AddComponent<GhostHitbox>().ghost = this;

            var c = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            c.name = "GhostCore";
            core = c.transform;
            core.SetParent(visual, false);
            core.localPosition = new Vector3(0f, 0.45f, 0.62f);   // chest, front face (+z faces the car)
            core.localScale = Vector3.one * 0.5f;
            var sc = c.GetComponent<SphereCollider>(); if (sc) sc.radius = 0.7f; // a bit generous for gameplay
            Material cm = Mats.Get("GhostCore");
            if (cm == null) cm = Mats.Emissive(new Color(1f, 0.05f, 0.03f), 10f);
            coreMat = new Material(cm);
            coreBaseEm = coreMat.HasProperty("_EmissiveColor") ? coreMat.GetColor("_EmissiveColor") : Color.black;
            if (coreBaseEm.maxColorComponent < 0.05f) coreBaseEm = new Color(1f, 0.05f, 0.03f) * 10f;
            c.GetComponent<Renderer>().sharedMaterial = coreMat;
            c.AddComponent<GhostHitbox>().ghost = this;

            var lgo = new GameObject("GhostLight");
            lgo.transform.SetParent(visual, false);
            lgo.transform.localPosition = new Vector3(0f, 0.45f, 1.1f);
            glow = lgo.AddComponent<Light>();
            if (!lgo.TryGetComponent<HDAdditionalLightData>(out _)) lgo.AddComponent<HDAdditionalLightData>();
            glow.type = LightType.Point;
            glow.color = new Color(1f, 0.08f, 0.05f);
            glow.range = 12f;
            glow.intensity = GlowBase;
            glow.shadows = LightShadows.None;

            hum = SFX.Loop("ghost_hum", transform, 0.5f);
            pos = transform.position;

            // realistic creature visual (falls back to the block if anything is missing)
            creature = CreatureRig.Create(transform, false);
            if (creature != null)
            {
                creature.SetMaterial(CreatureMeshBuilder.SubImplant, coreMat);
                var cr = c.GetComponent<Renderer>(); if (cr) cr.enabled = false;
                bodyR.enabled = false;
                creature.gameObject.SetActive(false);
            }
        }

        /// For the intro cutscene (set CutsceneMode = true first so the AI doesn't fight you).
        public void PlaceAt(Vector3 p, Quaternion rot)
        {
            transform.SetPositionAndRotation(p, rot);
            pos = p;
        }

        // ------------------------------------------------------------------ main loop
        void Update()
        {
            var gm = GameManager.I;
            bool driving = gm != null && gm.Phase == GamePhase.Driving;
            bool show = CutsceneMode || driving;
            if (visual.gameObject.activeSelf != show) visual.gameObject.SetActive(show);
            if (creature && creature.gameObject.activeSelf != show) { creature.gameObject.SetActive(show); creaturePosInit = false; }
            if (hum) hum.volume = show ? (IsThreatening ? 0.9f : 0.5f) : 0f;

            float dt = Time.deltaTime;
            bool ai = driving && !CutsceneMode && GameRefs.Road != null && GameRefs.Car != null;
            if (ai && !wasAI) OnAIStart();
            if (!ai && wasAI) OnAIStop();
            wasAI = ai;
            if (ai) { DrivingTime += dt; Tick(dt); }
            if (show) AnimateVisual(dt);
        }

        void OnAIStart()
        {
            road = GameRefs.Road; car = GameRefs.Car;
            IgnoreCarCollisions();
            pos = transform.position;
            CarS = road.ClosestS(car.transform.position);
            ghostS = Mathf.Min(road.ClosestS(pos), CarS - 10f);
            ghostLat = Mathf.Clamp(road.SignedLateral(pos), -14f, 14f);
            Current = State.Stalk; stateT = 0f;
            DrivingTime = 0f;
            if (Director) Director.ResetSchedule();
        }

        void OnAIStop()
        {
            EndLatchEffects();
            Current = State.Stalk;
        }

        void IgnoreCarCollisions()
        {
            if (collisionsIgnored || !car) return;
            var mine = GetComponentsInChildren<Collider>(true);
            var theirs = car.GetComponentsInChildren<Collider>(true);
            foreach (var a in mine) foreach (var b in theirs) if (a && b) Physics.IgnoreCollision(a, b, true);
            collisionsIgnored = true;
        }

        void Tick(float dt)
        {
            var ct = car.transform;
            CarS = road.ClosestS(ct.position);
            Vector3 carVel = car.Body ? car.Body.linearVelocity : Vector3.zero;
            float diff = Director ? Director.Difficulty : 0f;
            float ghostSpeed = Mathf.Lerp(60f, 85f, diff) / 3.6f;
            float t = Time.time;
            stateT += dt;

            Vector3 desired; float follow; bool carFrame = false;
            switch (Current)
            {
                default:
                case State.Stalk:
                {
                    float gapT = Mathf.Lerp(stalkGapMin, stalkGapMax, Mathf.PerlinNoise(t * 0.07f, 3.1f));
                    ghostS = Mathf.MoveTowards(ghostS, CarS - gapT, ghostSpeed * dt);
                    Gap = CarS - ghostS;
                    if (Gap > catchUpGap)
                    {
                        // fell too far behind: teleport closer, off-road, out of mirror view
                        ghostS = CarS - teleportGap;
                        ghostLat = (Random.value < 0.5f ? -1f : 1f) * (WorldLayout.RoadHalfWidth + 8f);
                        pos = RoadPoint(road, ghostS, ghostLat) + Vector3.up * HoverHeight;
                        Gap = teleportGap;
                    }
                    float latT = (Mathf.PerlinNoise(t * 0.15f, 7.7f) - 0.5f) * 2f * WorldLayout.RoadHalfWidth * 0.8f;
                    ghostLat = Mathf.MoveTowards(ghostLat, latT, 3f * dt);
                    desired = RoadPoint(road, ghostS, ghostLat) + Vector3.up * HoverHeight;
                    follow = 6f;
                    break;
                }
                case State.Telegraph:
                {
                    desired = AttackPoint(ct, AttackSide, 0);
                    carFrame = true; follow = 3.5f;
                    if (Time.time >= nextWarn) { HUD.ShowWarning(AttackSide); nextWarn = Time.time + 0.5f; }
                    if (stateT >= stateDur) EnterLunge();
                    break;
                }
                case State.Lunge:
                {
                    desired = AttackPoint(ct, AttackSide, 1);
                    carFrame = true; follow = 7f;
                    if (stateT >= windowDur)
                    {
                        if (Director) Director.OnLungeConnect(this);
                        EnterLatched();
                    }
                    break;
                }
                case State.Latched:
                {
                    desired = AttackPoint(ct, AttackSide, 2);
                    carFrame = true; follow = 20f;
                    if (Time.time >= nextShake) { car.ApplyImpulseShake(0.35f); nextShake = Time.time + 0.3f; }
                    if (car.Body) car.Body.AddTorque(ct.up * (Mathf.PerlinNoise(t * 4f, 2.2f) - 0.5f) * 3f, ForceMode.Acceleration);
                    if (stateT >= latchTime)
                    {
                        if (Director) Director.OnLatchFail(this);
                        EndLatchEffects();
                        EnterStagger(25f, 1.5f);
                    }
                    break;
                }
                case State.Staggered:
                {
                    ghostS = Mathf.MoveTowards(ghostS, CarS - knockbackNow, 55f * dt);
                    ghostLat = Mathf.MoveTowards(ghostLat, Mathf.Sign(ghostLat == 0 ? 1 : ghostLat) * (WorldLayout.RoadHalfWidth + 3f), 6f * dt);
                    Gap = CarS - ghostS;
                    desired = RoadPoint(road, ghostS, ghostLat) + Vector3.up * HoverHeight;
                    follow = 5f;
                    if (stateT >= stateDur) EndAttack();
                    break;
                }
                case State.Sabotage:
                {
                    // dash ahead off-road, throw a hazard onto the road, vanish back behind
                    ghostS = Mathf.MoveTowards(ghostS, CarS + 75f, Mathf.Max(ghostSpeed, carVel.magnitude) * 2.2f * dt);
                    ghostLat = Mathf.MoveTowards(ghostLat, sabotageSide * (WorldLayout.RoadHalfWidth + 10f), 12f * dt);
                    Gap = CarS - ghostS;
                    desired = RoadPoint(road, ghostS, ghostLat) + Vector3.up * HoverHeight;
                    follow = 5f;
                    if (!sabotageThrown && (ghostS >= CarS + 60f || stateT > 4f))
                    {
                        sabotageThrown = true; stateDur = stateT + 0.8f;
                        HazardSpawner.SpawnAhead(Random.Range(90f, 120f));
                        SFX.Play("ghost_shriek", pos, 0.6f);
                    }
                    if (sabotageThrown && stateT >= stateDur)
                    {
                        ghostS = CarS - teleportGap;
                        ghostLat = -sabotageSide * (WorldLayout.RoadHalfWidth + 8f);
                        pos = RoadPoint(road, ghostS, ghostLat) + Vector3.up * HoverHeight;
                        desired = pos;
                        EndAttack();
                    }
                    break;
                }
            }

            if (carFrame) pos += carVel * dt;
            pos = Vector3.Lerp(pos, desired, 1f - Mathf.Exp(-follow * dt));
            transform.position = pos;

            Vector3 to = ct.position - pos; to.y = 0f;
            if (to.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(to), 1f - Mathf.Exp(-6f * dt));
        }

        /// stage 0 = telegraph (rear-left/center/right, visible in matching mirror), 1 = lunge, 2 = latched
        Vector3 AttackPoint(Transform ct, LookMode side, int stage)
        {
            float lat = side == LookMode.Left ? -1f : side == LookMode.Right ? 1f : 0f;
            float j = (Mathf.PerlinNoise(Time.time * 3f, 5.5f) - 0.5f) * 0.4f;
            Vector3 up = Vector3.up;
            if (stage == 0)
                return ct.position - ct.forward * (7f + j * 2f) + ct.right * (lat * 3.2f) + up * (HoverHeight - 0.2f);
            if (side == LookMode.Back)
            {
                float back = stage == 1 ? carHalfLen + 1.0f : carHalfLen + 0.6f;
                return ct.position - ct.forward * back + ct.right * j + up * headHeight;
            }
            float side2 = stage == 1 ? carHalfWidth + 2.0f : carHalfWidth + 0.7f;
            return ct.position + ct.forward * (0.2f + j) + ct.right * (lat * side2) + up * headHeight;
        }

        // ------------------------------------------------------------------ state changes (called by AttackDirector)
        public bool BeginAttack(LookMode side, float telegraphTime, float hitWindow)
        {
            if (!wasAI || Current != State.Stalk) return false;
            if (side == LookMode.Forward) side = LookMode.Back;
            AttackSide = side;
            Current = State.Telegraph; stateT = 0f; stateDur = telegraphTime; windowDur = hitWindow;
            dmgTaken = 0; bodyHit = false;
            nextWarn = Time.time + 0.5f;
            HUD.ShowWarning(side);
            SFX.Play("ghost_whisper", pos, 1f);
            return true;
        }

        public bool BeginSabotage()
        {
            if (!wasAI || Current != State.Stalk) return false;
            Current = State.Sabotage; stateT = 0f; stateDur = 99f;
            sabotageThrown = false;
            sabotageSide = Random.value < 0.5f ? -1 : 1;
            SFX.Play("ghost_whisper", pos, 0.6f);
            return true;
        }

        void EnterLunge()
        {
            Current = State.Lunge; stateT = 0f;
            windowDur += 0.4f; // approach time
            SFX.Play("ghost_shriek", pos, 0.9f);
        }

        void EnterLatched()
        {
            Current = State.Latched; stateT = 0f; nextShake = 0f;
            if (car) { car.SpeedMultiplier = 0.7f; speedMulSet = true; car.ApplyImpulseShake(1f); }
            HUD.ShowWarning(AttackSide);
        }

        void EnterStagger(float kb, float dur)
        {
            ghostS = road ? road.ClosestS(pos) : ghostS;
            ghostLat = road ? Mathf.Clamp(road.SignedLateral(pos), -12f, 12f) : ghostLat;
            knockbackNow = kb;
            Current = State.Staggered; stateT = 0f; stateDur = dur;
            staggerTilt = 1f;
        }
        float knockbackNow = 40f;

        void EndAttack()
        {
            Current = State.Stalk; stateT = 0f;
            if (Director) Director.OnAttackEnded();
        }

        void EndLatchEffects()
        {
            if (speedMulSet && car) car.SpeedMultiplier = 1f;
            speedMulSet = false;
        }

        void Repel()
        {
            bool perfect = !bodyHit;
            EndLatchEffects();
            if (Director) Director.OnRepel(this, perfect);
            SFX.Play("ghost_shriek", pos, 1f);
            EnterStagger(knockback, staggerTime);
        }

        // ------------------------------------------------------------------ getting shot
        public void OnShot(RaycastHit hit, int damage)
        {
            if (!wasAI) return;
            bool isCore = hit.collider != null && hit.collider.name.Contains("Core");
            hitFlash = 1f; twitch = 1f;
            if (creature) creature.Hit();
            if (!IsThreatening)
            {
                if (Current == State.Stalk) ghostS -= 3f * damage; // flinch back
                SFX.Play("ghost_shriek", pos, 0.3f);
                return;
            }
            // in lunge / latch the player must be looking the right way
            if (Current != State.Telegraph && GameRefs.Driver != null && GameRefs.Driver.Mode != AttackSide) return;
            SFX.Play("ghost_shriek", pos, 0.45f);
            dmgTaken += damage;
            if (!isCore) bodyHit = true;
            if (dmgTaken >= repelHP) Repel();
        }

        // ------------------------------------------------------------------ visuals
        void AnimateVisual(float dt)
        {
            float t = Time.time;
            bool threat = IsThreatening && wasAI;
            if (Random.value < dt * 0.5f) twitch = 1f;
            twitch = Mathf.MoveTowards(twitch, 0f, dt * 4f);
            hitFlash = Mathf.MoveTowards(hitFlash, 0f, dt * 4f);
            staggerTilt = Mathf.MoveTowards(staggerTilt, 0f, dt * 0.8f);

            float jAmt = threat ? 0.16f : 0.07f + twitch * 0.2f;
            Vector3 jitter = new Vector3(Mathf.PerlinNoise(t * 9f, 1f) - 0.5f, Mathf.PerlinNoise(t * 9f, 2f) - 0.5f, Mathf.PerlinNoise(t * 9f, 3f) - 0.5f) * jAmt;
            visual.localPosition = jitter + Vector3.up * (Mathf.Sin(t * 1.7f) * 0.15f);
            visual.localRotation = Quaternion.Euler(
                (Mathf.PerlinNoise(t * 13f, 4f) - 0.5f) * (6f + twitch * 25f) - staggerTilt * 35f,
                (Mathf.PerlinNoise(t * 11f, 5f) - 0.5f) * (8f + twitch * 40f),
                (Mathf.PerlinNoise(t * 12f, 6f) - 0.5f) * (5f + twitch * 20f));

            float target = 0.35f;
            if (wasAI)
            {
                if (Current == State.Staggered) target = 0.08f;
                else if (threat) target = 1f;
            }
            else if (CutsceneMode) target = 0.6f;
            float pulse = target * (0.7f + 0.3f * Mathf.Sin(t * (threat ? 16f : 3f))) + hitFlash;
            if (coreMat) coreMat.SetColor("_EmissiveColor", coreBaseEm * (0.3f + pulse * 1.5f));
            core.localScale = Vector3.one * (0.45f + 0.15f * pulse);
            if (glow) glow.intensity = GlowBase * (0.3f + pulse * 1.5f);

            // flicker in the mirrors while stalking
            bool flickerOff = wasAI && Current == State.Stalk && Mathf.PerlinNoise(t * 2.3f, 9f) > 0.74f;
            if (creature != null)
            {
                if (bodyR) bodyR.enabled = false;
                creature.SetVisible(!flickerOff);
                DriveCreature(dt, threat);
            }
            else if (bodyR) bodyR.enabled = !flickerOff;
        }

        void DriveCreature(float dt, bool threat)
        {
            Vector3 rp = transform.position;
            Vector3 ground = new Vector3(rp.x, CreatureRig.GroundAt(rp.x, rp.z), rp.z);
            if (!creaturePosInit) { creatureLastPos = ground; creatureVel = Vector3.zero; creaturePosInit = true; }
            Vector3 v = (ground - creatureLastPos) / Mathf.Max(dt, 1e-4f); v.y = 0f;
            if (v.magnitude > 70f) v = creatureVel;
            creatureVel = Vector3.Lerp(creatureVel, v, 1f - Mathf.Exp(-5f * dt));
            creatureLastPos = ground;
            bool latchy = wasAI && (Current == State.Lunge || Current == State.Latched);
            // face the car when attacking / cutscene, otherwise run in the direction of travel
            Vector3 face = transform.forward; face.y = 0f;
            if (!threat && !CutsceneMode && creatureVel.magnitude > 3f) face = creatureVel;
            if (face.sqrMagnitude < 1e-4f) face = Vector3.forward;
            Quaternion want = Quaternion.LookRotation(face.normalized);
            Quaternion cur = creature.transform.rotation;
            creature.transform.SetPositionAndRotation(ground, Quaternion.Slerp(cur, want, 1f - Mathf.Exp(-8f * dt)));

            creature.Rear = latchy ? 1f : (wasAI && Current == State.Telegraph) ? 0.25f : CutsceneMode ? 0.15f : 0f;
            creature.JawOpen = latchy ? 0.75f + 0.25f * Mathf.Sin(Time.time * 11f) : threat ? 0.45f : 0.08f;
            creature.Agitation = 1f + twitch * 2.5f + (threat ? 1.5f : 0f) + (wasAI && Current == State.Staggered ? 2f : 0f);
            creature.StaggerTilt = staggerTilt;
            Transform carT = GameRefs.Car ? GameRefs.Car.transform : null;
            creature.HasLook = carT != null;
            if (carT) creature.LookTarget = carT.position + Vector3.up * 1.2f;
            creature.HasReach = latchy && carT != null;
            if (creature.HasReach) creature.ReachTarget = carT.position + Vector3.up * 1.1f;
            creature.Animate(dt);

            // the weak spot (core hitbox) and its red glow follow the chest implant
            Vector3 imp = creature.ImplantWorld;
            core.position = imp + creature.transform.forward * 0.03f;
            if (glow) glow.transform.position = imp + creature.transform.forward * 0.5f;
        }

        // ------------------------------------------------------------------ helpers
        /// Road point that extrapolates linearly beyond both ends of the road.
        public static Vector3 RoadPoint(RoadPath r, float s, float lateral)
        {
            float L = r.Length;
            float cs = Mathf.Clamp(s, 0f, L);
            Vector3 p = r.GetPoint(cs) + r.GetRight(cs) * lateral;
            if (s < 0f) p += r.GetTangent(0f) * s;
            else if (s > L) p += r.GetTangent(L) * (s - L);
            return p;
        }

        void OnDisable() { EndLatchEffects(); }
    }
}
