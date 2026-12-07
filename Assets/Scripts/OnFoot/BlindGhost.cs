// OWNER: OnFoot agent (visuals: Creature agent — the blind creature replaces the block; colliders/behaviour unchanged)
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace DarkRoad
{
    /// Blind red-block ghost for FOREST / LAB phases. Hunts purely by sound (NoiseSystem.OnNoise).
    public class BlindGhost : MonoBehaviour, IShootable
    {
        public enum State { Wander, Investigate, Charge, Stunned }
        public State Current { get; private set; } = State.Wander;

        public const float WanderSpeed = 1.5f, InvestigateSpeed = 3.5f, ChargeSpeed = 7f;
        public const float ChargeTriggerDist = 6f, CatchRadius = 1.4f, StunTime = 4f;

        Transform body, core;
        Light glow;
        AudioSource hum, heartbeat;
        readonly List<Vector3> path = new List<Vector3>();
        int pathIdx;
        Vector3 pathGoal;
        float repathTimer;

        Vector3 target;
        bool hasTarget;
        float stateTimer, lingerTimer, chargeMemory;
        float twitchTimer;
        Quaternion twitchRot = Quaternion.identity;
        Vector3 twitchPos;
        float catchCooldown;
        readonly RaycastHit[] hits = new RaycastHit[8];
        Collider[] myCols;
        CreatureRig creature;

        public static BlindGhost Spawn(Vector3 pos)
        {
            if (GameRefs.BlindGhost != null)
            {
                GameRefs.BlindGhost.gameObject.SetActive(true);
                GameRefs.BlindGhost.ResetTo(pos);
                return GameRefs.BlindGhost;
            }

            var go = new GameObject("BlindGhost");
            go.transform.position = pos;
            var rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true; rb.useGravity = false;
            var g = go.AddComponent<BlindGhost>();

            var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
            b.name = "GhostBody";
            b.transform.SetParent(go.transform, false);
            b.transform.localPosition = new Vector3(0f, 1.3f, 0f);
            b.transform.localScale = new Vector3(1.2f, 2.6f, 1.2f);
            var bm = Mats.Get("GhostBody");
            if (bm == null) bm = Mats.Emissive(new Color(0.7f, 0.02f, 0.02f), 2f);
            b.GetComponent<MeshRenderer>().sharedMaterial = bm;
            b.AddComponent<BlindGhostHitbox>().ghost = g;
            g.body = b.transform;

            var c = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            c.name = "GhostCore";
            c.transform.SetParent(go.transform, false);
            c.transform.localPosition = new Vector3(0f, 1.85f, 0.62f);
            c.transform.localScale = Vector3.one * 0.38f;
            var cm = Mats.Get("GhostCore");
            if (cm == null) cm = Mats.Emissive(new Color(1f, 0.25f, 0.1f), 8f);
            c.GetComponent<MeshRenderer>().sharedMaterial = cm;
            c.AddComponent<BlindGhostHitbox>().ghost = g;
            g.core = c.transform;

            var lg = new GameObject("GhostGlow");
            lg.transform.SetParent(go.transform, false);
            lg.transform.localPosition = new Vector3(0f, 1.8f, 0.9f);
            var l = lg.AddComponent<Light>();
            l.type = LightType.Point;
            lg.AddComponent<HDAdditionalLightData>();
            l.color = new Color(1f, 0.1f, 0.05f); l.range = 7f; l.intensity = 600f; l.shadows = LightShadows.None;
            g.glow = l;

            // realistic blind creature visual (eyeless, blindfolded); block renderers hidden, colliders kept
            g.creature = CreatureRig.Create(go.transform, true);
            if (g.creature != null)
            {
                b.GetComponent<MeshRenderer>().enabled = false;
                c.GetComponent<MeshRenderer>().enabled = false;
                g.creature.ListenToNoise = true;
            }

            g.myCols = go.GetComponentsInChildren<Collider>(true);
            g.hum = SFX.Loop("ghost_hum", go.transform, 0.8f);
            if (g.hum != null) { g.hum.spatialBlend = 1f; g.hum.minDistance = 2f; g.hum.maxDistance = 30f; g.hum.rolloffMode = AudioRolloffMode.Linear; }
            g.heartbeat = SFX.Loop("heartbeat_loop", go.transform, 0f);
            if (g.heartbeat != null) g.heartbeat.spatialBlend = 0f;

            GameRefs.BlindGhost = g;
            g.ResetTo(pos);
            return g;
        }

        void OnEnable() { NoiseSystem.OnNoise += OnNoise; }
        void OnDisable()
        {
            NoiseSystem.OnNoise -= OnNoise;
            if (heartbeat != null) heartbeat.volume = 0f;
        }

        public void ResetTo(Vector3 pos)
        {
            pos.y = GroundAt(pos);
            transform.position = pos;
            Current = State.Wander;
            hasTarget = false; path.Clear(); pathIdx = 0;
            stateTimer = 0f; lingerTimer = 0f; chargeMemory = 0f; catchCooldown = 2f;
        }

        static bool PhaseActive()
        {
            if (GameManager.I == null) return false;
            var p = GameManager.I.Phase;
            return p == GamePhase.Forest || p == GamePhase.Lab;
        }

        // ---------------- hearing ----------------
        void OnNoise(Vector3 pos, float radius)
        {
            if (!PhaseActive() || Current == State.Stunned) return;
            Vector3 d = pos - transform.position; d.y = 0f;
            float dist = d.magnitude;
            if (dist > radius) return; // radius = how far the noise carries

            var pl = GameRefs.Player;
            if (pl != null)
            {
                Vector3 pp = pl.transform.position;
                bool fromPlayer = (pos - pp).sqrMagnitude < 2.5f * 2.5f;
                Vector3 gp = pp - transform.position; gp.y = 0f;
                if (fromPlayer && gp.magnitude < ChargeTriggerDist)
                {
                    if (Current != State.Charge) SFX.Play("ghost_shriek", transform.position, 0.9f);
                    Current = State.Charge; chargeMemory = 3f; target = pp; hasTarget = true;
                    return;
                }
            }
            if (Current == State.Charge) { target = pos; return; }
            if (Current != State.Investigate) SFX.Play("ghost_whisper", transform.position, 0.7f);
            Current = State.Investigate; target = pos; hasTarget = true; lingerTimer = 0f; stateTimer = 0f;
        }

        public void OnShot(RaycastHit hit, int damage)
        {
            Current = State.Stunned; stateTimer = StunTime;
            if (creature != null) creature.Hit();
            SFX.Play("ghost_shriek", transform.position, 1f);
            twitchTimer = 0f;
        }

        // ---------------- brain ----------------
        void Update()
        {
            float dt = Time.deltaTime;
            UpdateAudio();
            Twitch(dt);
            if (!PhaseActive()) { AnimateCreature(dt); return; }

            catchCooldown -= dt;
            var pl = GameRefs.Player;
            float speed = 0f;

            switch (Current)
            {
                case State.Stunned:
                    stateTimer -= dt;
                    if (stateTimer <= 0f) { Current = State.Wander; hasTarget = false; }
                    break;

                case State.Wander:
                    if (!hasTarget || FlatDist(transform.position, target) < 1.2f || (stateTimer -= dt) <= 0f) PickWanderTarget();
                    speed = WanderSpeed;
                    break;

                case State.Investigate:
                    if (FlatDist(transform.position, target) < 1.2f)
                    {
                        lingerTimer += dt;
                        if (lingerTimer > 2.5f) { Current = State.Wander; hasTarget = false; }
                    }
                    else speed = InvestigateSpeed;
                    break;

                case State.Charge:
                    chargeMemory -= dt;
                    if (pl != null && chargeMemory > 0f) target = pl.transform.position;
                    if (chargeMemory <= 0f || (pl != null && FlatDist(transform.position, pl.transform.position) > 14f))
                    { Current = State.Investigate; lingerTimer = 0f; }
                    speed = ChargeSpeed;
                    break;
            }

            if (speed > 0f && hasTarget) MoveToward(target, speed, dt);

            // catch
            if (pl != null && catchCooldown <= 0f && Current != State.Stunned)
            {
                Vector3 pp = pl.transform.position;
                if (FlatDist(transform.position, pp) < CatchRadius && Mathf.Abs(pp.y - transform.position.y) < 2.5f)
                {
                    catchCooldown = 4f;
                    Current = State.Wander; hasTarget = false;
                    GameManager.I.PlayerCaught();
                }
            }
            AnimateCreature(dt);
        }

        void AnimateCreature(float dt)
        {
            if (creature == null) return;
            var lab = GameRefs.Lab;
            creature.FlatGround = lab != null && lab.Contains(transform.position);
            creature.Rear = Current == State.Investigate && lingerTimer > 0f ? 0.4f : 0f;
            creature.JawOpen = Current == State.Charge ? 0.7f : Current == State.Stunned ? 1f : 0.12f;
            creature.Agitation = Current == State.Charge ? 3f : Current == State.Stunned ? 4f : Current == State.Investigate ? 1.6f : 1f;
            creature.StaggerTilt = Current == State.Stunned ? 0.5f : 0f;
            var pl = GameRefs.Player;
            creature.HasLook = Current == State.Charge && pl != null;
            if (creature.HasLook) creature.LookTarget = pl.transform.position + Vector3.up * 0.5f;
            creature.HasReach = false;
            creature.Animate(dt);
            if (glow != null) glow.transform.position = creature.ImplantWorld + transform.forward * 0.5f;
        }

        void PickWanderTarget()
        {
            Vector3 me = transform.position;
            var pl = GameRefs.Player;
            stateTimer = Random.Range(6f, 12f);
            hasTarget = true;
            bool inLab = GameRefs.Lab != null && GameRefs.Lab.Contains(me);

            if (inLab)
            {
                for (int i = 0; i < 8; i++)
                {
                    Vector3 c = (pl != null && Random.value < 0.4f) ? pl.transform.position : me;
                    Vector2 r = Random.insideUnitCircle * 14f;
                    Vector3 p = new Vector3(c.x + r.x, me.y, c.z + r.y);
                    if (GameRefs.Lab.Contains(p)) { target = p; return; }
                }
                target = me;
                return;
            }

            if (pl != null && GameManager.I.Phase == GamePhase.Forest)
            {
                // loosely drift toward the player so it stays tense: random point near them, step at most 22 m
                Vector3 pp = pl.transform.position;
                Vector2 r = Random.insideUnitCircle * (FlatDist(me, pp) < 40f ? 16f : 10f);
                Vector3 goal = new Vector3(pp.x + r.x, 0f, pp.z + r.y);
                Vector3 step = goal - me; step.y = 0f;
                target = me + Vector3.ClampMagnitude(step, 22f);
            }
            else
            {
                Vector2 r = Random.insideUnitCircle * 15f;
                target = me + new Vector3(r.x, 0f, r.y);
            }
        }

        void MoveToward(Vector3 goal, float speed, float dt)
        {
            Vector3 me = transform.position;
            Vector3 aim = goal;
            var lab = GameRefs.Lab;
            if (lab != null && (lab.Contains(me) || lab.Contains(goal)))
            {
                repathTimer -= dt;
                if (repathTimer <= 0f || (goal - pathGoal).sqrMagnitude > 4f)
                {
                    repathTimer = 0.6f; pathGoal = goal;
                    path.Clear(); pathIdx = 0;
                    if (!lab.FindPath(me, goal, path)) path.Clear();
                }
                while (pathIdx < path.Count && FlatDist(me, path[pathIdx]) < 0.6f) pathIdx++;
                if (pathIdx < path.Count) aim = path[pathIdx];
            }
            else if (path.Count > 0) { path.Clear(); pathIdx = 0; }

            Vector3 d = aim - me; d.y = 0f;
            float len = d.magnitude;
            if (len > 0.001f)
            {
                Vector3 dir = d / len;
                me += dir * Mathf.Min(len, speed * dt);
                Quaternion look = Quaternion.LookRotation(dir);
                transform.rotation = Quaternion.Slerp(transform.rotation, look, 6f * dt);
            }
            float gy = GroundAt(me);
            me.y = Mathf.Lerp(me.y, gy, Mathf.Clamp01(10f * dt));
            if (Mathf.Abs(me.y - gy) > 2f) me.y = gy;
            transform.position = me;
        }

        float GroundAt(Vector3 p)
        {
            float fallback = WorldBuilder.GroundHeight(p.x, p.z);
            if (GameRefs.Lab == null || !GameRefs.Lab.Contains(p)) return fallback;
            // inside the lab: raycast to the floor, ignoring our own colliders
            Vector3 o = new Vector3(p.x, p.y + 1.5f, p.z);
            int n = Physics.RaycastNonAlloc(o, Vector3.down, hits, 8f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                if (IsMine(hits[i].collider)) continue;
                if (hits[i].point.y > best) best = hits[i].point.y;
            }
            return best > float.NegativeInfinity ? best : fallback;
        }

        bool IsMine(Collider c)
        {
            if (myCols == null) return false;
            for (int i = 0; i < myCols.Length; i++) if (myCols[i] == c) return true;
            return false;
        }

        static float FlatDist(Vector3 a, Vector3 b) { a.y = 0f; b.y = 0f; return Vector3.Distance(a, b); }

        // ---------------- presentation ----------------
        void UpdateAudio()
        {
            float d = 999f;
            var pl = GameRefs.Player;
            bool on = PhaseActive() && pl != null && pl.isActiveAndEnabled;
            if (on) d = Vector3.Distance(transform.position, pl.transform.position);
            float k = on ? Mathf.Clamp01(1f - d / 30f) : 0f;
            if (heartbeat != null)
            {
                heartbeat.volume = k * k * 0.9f + (k > 0f ? 0.05f : 0f);
                heartbeat.pitch = Mathf.Lerp(0.85f, 1.6f, k) + (Current == State.Charge ? 0.25f : 0f);
            }
            if (hum != null)
            {
                hum.volume = on ? Mathf.Lerp(0.25f, 1f, Mathf.Clamp01(1f - d / 25f)) : 0f;
                hum.pitch = Current == State.Charge ? 1.3f : (Current == State.Stunned ? 0.7f : 1f);
            }
        }

        void Twitch(float dt)
        {
            if (body == null) return;
            twitchTimer -= dt;
            float agit = Current == State.Charge ? 3f : Current == State.Stunned ? 4f : Current == State.Investigate ? 1.6f : 1f;
            if (twitchTimer <= 0f)
            {
                twitchTimer = Random.Range(0.08f, 0.7f) / agit;
                float a = 6f * agit;
                twitchRot = Quaternion.Euler(Random.Range(-a, a), Random.Range(-a * 2f, a * 2f), Random.Range(-a, a));
                twitchPos = new Vector3(Random.Range(-0.08f, 0.08f), Random.Range(-0.05f, 0.05f), Random.Range(-0.08f, 0.08f)) * agit;
            }
            // snap toward the twitch pose fast, then it gets held: jerky, unnatural
            body.localRotation = Quaternion.Slerp(body.localRotation, twitchRot, 25f * dt);
            body.localPosition = Vector3.Lerp(body.localPosition, new Vector3(0f, 1.3f, 0f) + twitchPos, 25f * dt);
            if (core != null)
            {
                core.localPosition = body.localPosition + body.localRotation * new Vector3(0f, 0.55f, 0.62f);
                float s = 0.38f * (1f + 0.12f * Mathf.PerlinNoise(Time.time * 7f, 3.1f));
                core.localScale = new Vector3(s, s, s);
            }
            if (glow != null)
            {
                float f = Mathf.PerlinNoise(Time.time * 9f, 0.7f);
                glow.intensity = (Current == State.Charge ? 1400f : 450f) * (0.6f + 0.8f * f);
            }
        }
    }

    /// Forwards gun hits on ghost colliders (body / GhostCore) to the BlindGhost.
    public class BlindGhostHitbox : MonoBehaviour, IShootable
    {
        public BlindGhost ghost;
        public void OnShot(RaycastHit hit, int damage) { if (ghost != null) ghost.OnShot(hit, damage); }
    }
}
