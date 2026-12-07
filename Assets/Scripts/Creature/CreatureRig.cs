// OWNER: Creature agent. Runtime creature: loads Resources/Creature/Creature_{Chase|Blind} prefab (built by
// DarkRoad.EditorTools.CreatureSetup), else builds the skinned mesh at runtime. Fully procedural animation:
// loping quadruped crawl/gallop with ground-snapped feet (WorldBuilder.GroundHeight) + 2-bone IK, hunched spine flex,
// breathing ribcage, jittery held "twitch" poses, stutter-freezes, head tracking / sound-reactive head tilt (blind),
// jaw, rearing attack pose with clawing arms, swinging torn straps.
// Owners (ChaseGhost / BlindGhost / CreatureDebug) set the inputs, place the root on the ground and call Animate(dt).
using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using CM = DarkRoad.CreatureMeshBuilder;

namespace DarkRoad
{
    public class CreatureRig : MonoBehaviour
    {
        // ---- serialized (prefab) ----
        public Transform[] bones;
        public SkinnedMeshRenderer smr;
        public Transform implant;
        public bool blind;

        // ---- inputs (set every frame by the owner) ----
        [NonSerialized] public float Rear;          // 0 = on all fours, 1 = reared up (attack / listening)
        [NonSerialized] public float JawOpen;       // 0..1
        [NonSerialized] public float Agitation = 1f; // twitch rate/amplitude multiplier (1 calm .. 4 frantic)
        [NonSerialized] public float StaggerTilt;   // 0..1 backwards pitch
        [NonSerialized] public bool HasLook; [NonSerialized] public Vector3 LookTarget;
        [NonSerialized] public bool HasReach; [NonSerialized] public Vector3 ReachTarget;
        [NonSerialized] public bool FlatGround;     // e.g. inside the lab: the floor is the root's height
        [NonSerialized] public bool ListenToNoise;  // blind variant: head snaps/tilts toward NoiseSystem events

        public Vector3 ImplantWorld => implant ? implant.position : transform.position + Vector3.up;

        // ---- state ----
        readonly Vector3[] P = new Vector3[CM.BoneCount];
        readonly Quaternion[] R = new Quaternion[CM.BoneCount];
        struct Foot { public Vector3 planted, lift, cur; public bool swing; public float forceT; public bool forcing; }
        readonly Foot[] feet = new Foot[4]; // 0 HL, 1 HR, 2 FL, 3 FR
        bool initFeet;
        Vector3 lastPos, velS;
        float cycle, recoil, t0;
        float twitchT; Vector3 twitchHead, twitchHeadTarget; float twitchSpine, twitchSpineTarget;
        float glitchT, glitchHold, headRollGlitch, headRollT;
        float noiseT = 99f; Vector3 noisePos; float listenTilt;
        Vector3 strapATip, strapAPrev, strapBTip, strapBPrev; bool strapInit;
        float rearS;
        bool subscribed;

        // ======================================================================== creation
        public static CreatureRig Create(Transform parent, bool blind)
        {
            try
            {
                CreatureRig rig = null;
                var prefab = Resources.Load<GameObject>(blind ? "Creature/Creature_Blind" : "Creature/Creature_Chase");
                if (prefab != null)
                {
                    var go = Instantiate(prefab, parent, false);
                    go.name = "Creature";
                    rig = go.GetComponent<CreatureRig>();
                    if (rig == null || rig.bones == null || rig.bones.Length != CM.BoneCount || rig.smr == null || rig.smr.sharedMesh == null)
                    {
                        Destroy(go); rig = null;
                        Debug.LogWarning("[Creature] prefab invalid, building at runtime");
                    }
                }
                if (rig == null)
                {
                    Mesh mesh = Resources.Load<Mesh>(blind ? "Creature/CreatureMesh_Blind" : "Creature/CreatureMesh_Chase");
                    if (mesh == null) mesh = CM.Build(blind);
                    rig = Build(parent, blind, mesh, RuntimeMaterials(blind));
                }
                rig.transform.localPosition = Vector3.zero;
                rig.transform.localRotation = Quaternion.identity;
                rig.blind = blind;
                return rig;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Creature] creation failed, falling back to the block ghost: " + e);
                return null;
            }
        }

        /// Builds the GameObject hierarchy (used by the editor setup for the prefab and by the runtime fallback).
        public static CreatureRig Build(Transform parent, bool blind, Mesh mesh, Material[] mats)
        {
            var go = new GameObject("Creature");
            if (parent) go.transform.SetParent(parent, false);
            var rig = go.AddComponent<CreatureRig>();
            rig.blind = blind;
            rig.bones = new Transform[CM.BoneCount];
            for (int i = 0; i < CM.BoneCount; i++)
            {
                var b = new GameObject(CM.BoneNames[i]).transform;
                b.SetParent(go.transform, false);
                b.localPosition = CM.Bind[i];
                rig.bones[i] = b;
            }
            var body = new GameObject("Body");
            body.transform.SetParent(go.transform, false);
            var smr = body.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = mesh;
            smr.bones = rig.bones;
            smr.rootBone = rig.bones[CM.Root];
            smr.sharedMaterials = mats;
            smr.localBounds = new Bounds(new Vector3(0f, 1f, 0f), new Vector3(3.5f, 3f, 4.5f));
            smr.updateWhenOffscreen = false;
            smr.shadowCastingMode = ShadowCastingMode.On;
            smr.skinnedMotionVectors = true;
            rig.smr = smr;
            var imp = new GameObject("Implant").transform;
            imp.SetParent(rig.bones[CM.Chest], false);
            imp.localPosition = CM.ImplantBind - CM.Bind[CM.Chest];
            rig.implant = imp;
            return rig;
        }

        static Material RuntimeMaterials(int slot, bool blind)
        {
            string[] names = { "CreatureSkin", "CreatureStrap", "CreatureBone", "CreatureMouth", "CreatureImplant", "CreatureEyes" };
            var m = Resources.Load<Material>("Creature/Materials/" + names[slot]);
            if (m != null) return m;
            switch (slot)
            {
                case CM.SubSkin: return Mats.Lit(new Color(0.58f, 0.56f, 0.53f), 0.72f);
                case CM.SubStrap: return Mats.Lit(new Color(0.16f, 0.13f, 0.1f), 0.3f);
                case CM.SubTeeth: return Mats.Lit(new Color(0.55f, 0.5f, 0.38f), 0.6f);
                case CM.SubMouth: return Mats.Lit(new Color(0.12f, 0.02f, 0.02f), 0.85f);
                case CM.SubImplant: return Mats.Get("GhostCore");
                default: return Mats.Emissive(new Color(1f, 0.85f, 0.6f), 10f);
            }
        }

        public static Material[] RuntimeMaterials(bool blind)
        {
            int n = blind ? 5 : 6;
            var arr = new Material[n];
            for (int i = 0; i < n; i++) arr[i] = RuntimeMaterials(i, blind);
            return arr;
        }

        public void SetMaterial(int slot, Material m)
        {
            if (!smr || m == null) return;
            var mats = smr.sharedMaterials;
            if (slot < 0 || slot >= mats.Length) return;
            mats[slot] = m;
            smr.sharedMaterials = mats;
        }

        public void SetVisible(bool on) { if (smr && smr.enabled != on) smr.enabled = on; }
        public void Hit() { recoil = 1f; twitchT = 0f; }

        void OnEnable()
        {
            initFeet = false; strapInit = false;
            if (ListenToNoise && !subscribed) { NoiseSystem.OnNoise += OnNoise; subscribed = true; }
        }
        void OnDisable() { if (subscribed) { NoiseSystem.OnNoise -= OnNoise; subscribed = false; } }

        void OnNoise(Vector3 pos, float radius)
        {
            if ((pos - transform.position).sqrMagnitude > radius * radius * 1.2f) return;
            noisePos = pos; noiseT = 0f;
            twitchT = 0f; // react with a snap
        }

        // ======================================================================== ground
        public static float GroundAt(float x, float z)
        {
            float g = WorldBuilder.GroundHeight(x, z);
            float rd = WorldBuilder.RoadDistance(x, z);
            return g + 0.15f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(WorldLayout.RoadHalfWidth + 0.3f, WorldLayout.RoadHalfWidth + 1.3f, rd)));
        }

        float GroundY(Vector3 w)
        {
            float ry = transform.position.y;
            if (FlatGround) return ry;
            return Mathf.Clamp(GroundAt(w.x, w.z), ry - 0.8f, ry + 0.8f);
        }

        // ======================================================================== animation
        static Quaternion Orient(Vector3 bindDir, Vector3 bindUp, Vector3 dir, Vector3 up)
        {
            if (dir.sqrMagnitude < 1e-8f) dir = bindDir;
            if (Vector3.Cross(dir, up).sqrMagnitude < 1e-8f) up = Vector3.Cross(dir, Vector3.right + Vector3.forward * 0.3f);
            return Quaternion.LookRotation(dir, up) * Quaternion.Inverse(Quaternion.LookRotation(bindDir, bindUp));
        }

        static Vector3 PitchDir(float deg) => new Vector3(0f, Mathf.Sin(deg * Mathf.Deg2Rad), Mathf.Cos(deg * Mathf.Deg2Rad));

        public void Animate(float dt)
        {
            if (bones == null || bones.Length != CM.BoneCount || dt <= 0f) return;
            if (ListenToNoise && !subscribed) { NoiseSystem.OnNoise += OnNoise; subscribed = true; }
            dt = Mathf.Min(dt, 0.1f);
            float t = Time.time;
            Transform tr = transform;

            // ---------- velocity (world) ----------
            Vector3 pos = tr.position;
            if (!initFeet) { lastPos = pos; velS = Vector3.zero; }
            Vector3 vel = (pos - lastPos) / dt;
            bool jumped = vel.magnitude > 70f;
            if (jumped) vel = velS;
            lastPos = pos;
            velS = Vector3.Lerp(velS, vel, 1f - Mathf.Exp(-6f * dt));
            Vector3 hv = velS; hv.y = 0f;
            float speed = hv.magnitude;

            // ---------- timers / twitch ----------
            recoil = Mathf.MoveTowards(recoil, 0f, dt * 2.2f);
            noiseT += dt;
            float ag = Mathf.Max(0.3f, Agitation);
            twitchT -= dt;
            if (twitchT <= 0f)
            {
                twitchT = UnityEngine.Random.Range(0.12f, 1.1f) / ag;
                float a = 7f * ag;
                twitchHeadTarget = new Vector3(UnityEngine.Random.Range(-a, a), UnityEngine.Random.Range(-a * 1.8f, a * 1.8f), UnityEngine.Random.Range(-a * 1.5f, a * 1.5f));
                twitchSpineTarget = UnityEngine.Random.Range(-a, a) * 0.5f;
            }
            // snap fast toward the new pose and hold it: unnatural, insect-like
            twitchHead = Vector3.Lerp(twitchHead, twitchHeadTarget, 1f - Mathf.Exp(-35f * dt));
            twitchSpine = Mathf.Lerp(twitchSpine, twitchSpineTarget, 1f - Mathf.Exp(-25f * dt));
            // rare "wrong" head roll
            headRollT -= dt;
            if (headRollT <= 0f) { headRollT = UnityEngine.Random.Range(5f, 13f) / Mathf.Sqrt(ag); headRollGlitch = UnityEngine.Random.value < 0.5f ? -1f : 1f; }
            float rollAmt = headRollT > 0f && headRollT < 0.7f ? headRollGlitch * 85f * Mathf.Sin(headRollT / 0.7f * Mathf.PI) : 0f;
            // stutter-freeze: hold the whole pose for a few frames
            glitchT -= dt;
            if (glitchHold > 0f) { glitchHold -= dt; if (initFeet) return; }
            if (glitchT <= 0f) { glitchT = UnityEngine.Random.Range(2.5f, 7f) / ag; glitchHold = UnityEngine.Random.Range(0.06f, 0.16f); }

            // ---------- gait parameters ----------
            float gallop = Mathf.Clamp01((speed - 2.5f) / 5f);
            float stride = Mathf.Clamp(0.55f + speed * 0.2f, 0.55f, 4.4f);
            float duty = speed < 0.15f ? 1f : Mathf.Lerp(0.66f, 0.34f, Mathf.Clamp01(speed / 12f));
            float freq = speed < 0.15f ? 0f : speed / stride;
            cycle += freq * dt;
            float ph = cycle * Mathf.PI * 2f;
            rearS = Mathf.MoveTowards(rearS, Mathf.Clamp01(Rear), dt * 3f);
            float rear = Mathf.SmoothStep(0f, 1f, rearS);

            // ---------- spine (rig-local, z forward) ----------
            float flex = Mathf.Sin(ph) * gallop;
            float bob = -Mathf.Abs(Mathf.Sin(ph)) * 0.06f * gallop + Mathf.Sin(ph * 2f) * 0.015f * (1f - gallop) * Mathf.Clamp01(speed);
            float breath = Mathf.Sin(t * Mathf.Lerp(1.8f, 9f, Mathf.Clamp01(speed / 10f + (ag - 1f) * 0.15f)));
            float pelvisH = Mathf.Lerp(0.8f, 1.0f, rear) + bob + 0.012f * breath;
            float back = -StaggerTilt * 30f - recoil * 28f;
            float[] pitch =
            {
                Mathf.Lerp(30f + flex * 16f, 76f, rear) + back * 0.5f,
                Mathf.Lerp(10f + flex * 6f, 70f, rear) + back * 0.8f + twitchSpine,
                Mathf.Lerp(-12f - flex * 14f, 58f, rear) + back,
                Mathf.Lerp(6f - flex * 6f, 38f, rear) + back,
            };
            float[] segLen = { Seg(CM.Pelvis, CM.Spine1), Seg(CM.Spine1, CM.Spine2), Seg(CM.Spine2, CM.Chest), Seg(CM.Chest, CM.Neck) };
            float sway = Mathf.Sin(ph * 0.5f) * 4f * gallop + Mathf.Sin(t * 0.7f) * 2f;
            Quaternion yawSway = Quaternion.Euler(0f, sway, 0f);
            Vector3 right = Vector3.right;
            P[CM.Root] = Vector3.zero; R[CM.Root] = Quaternion.identity;
            P[CM.Pelvis] = new Vector3(0f, pelvisH, Mathf.Lerp(-0.38f, -0.08f, rear));
            int[] chain = { CM.Pelvis, CM.Spine1, CM.Spine2, CM.Chest, CM.Neck };
            for (int k = 0; k < 4; k++)
            {
                Quaternion sw = Quaternion.Euler(0f, sway * (k - 1.5f) * 0.6f, 0f);
                Vector3 d = sw * PitchDir(pitch[k]);
                Vector3 rgt = sw * right;
                P[chain[k + 1]] = P[chain[k]] + d * segLen[k];
                R[chain[k]] = Orient(Vector3.up, Vector3.forward, d, Vector3.Cross(rgt, d));
            }

            // ---------- head / neck ----------
            Vector3 lookDirL;
            float neckPitch = Mathf.Lerp(24f, 22f, rear);
            if (HasLook)
            {
                lookDirL = tr.InverseTransformDirection(LookTarget - tr.TransformPoint(P[CM.Neck]));
                if (lookDirL.sqrMagnitude < 1e-4f) lookDirL = Vector3.forward;
                lookDirL.Normalize();
            }
            else lookDirL = PitchDir(-8f);
            // blind: turn toward and tilt the head at fresh noises (listening)
            float listen = 0f;
            if (ListenToNoise && noiseT < 3.5f)
            {
                listen = 1f - Mathf.Clamp01((noiseT - 2f) / 1.5f);
                Vector3 nd = tr.InverseTransformDirection(noisePos - tr.TransformPoint(P[CM.Neck]));
                if (nd.sqrMagnitude > 0.01f)
                {
                    nd.Normalize();
                    lookDirL = Vector3.Slerp(lookDirL, nd, listen).normalized;
                    listenTilt = Mathf.Lerp(listenTilt, Mathf.Clamp(-nd.x * 2f, -1f, 1f) * 38f, 1f - Mathf.Exp(-12f * dt));
                }
            }
            else listenTilt = Mathf.Lerp(listenTilt, 0f, 1f - Mathf.Exp(-2f * dt));
            // clamp head yaw relative to the body
            Vector3 flat = new Vector3(lookDirL.x, 0f, lookDirL.z);
            if (flat.sqrMagnitude < 1e-4f) flat = Vector3.forward;
            float yaw = Mathf.Clamp(Vector3.SignedAngle(Vector3.forward, flat, Vector3.up), -80f, 80f);
            float lpitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(lookDirL.y, -1f, 1f)) * Mathf.Rad2Deg, -45f, 50f);
            Vector3 neckDir = Quaternion.Euler(0f, yaw * 0.4f, 0f) * PitchDir(neckPitch + lpitch * 0.3f);
            P[CM.Head] = P[CM.Neck] + neckDir * Seg(CM.Neck, CM.Head);
            R[CM.Neck] = Orient(Vector3.up, Vector3.forward, neckDir, Vector3.Cross(Quaternion.Euler(0f, yaw * 0.4f, 0f) * right, neckDir));
            Quaternion headRot = Quaternion.Euler(-lpitch + recoil * 30f, yaw, 0f)
                                 * Quaternion.Euler(twitchHead.x, twitchHead.y, twitchHead.z + rollAmt + listenTilt * listen);
            R[CM.Head] = headRot;
            float jaw = Mathf.Clamp01(JawOpen + recoil * 0.8f) * 38f + Mathf.Max(0f, Mathf.Sin(t * 23f)) * 4f * Mathf.Clamp01(ag - 1f);
            P[CM.Jaw] = P[CM.Head] + headRot * (CM.Bind[CM.Jaw] - CM.Bind[CM.Head]);
            R[CM.Jaw] = headRot * Quaternion.Euler(jaw, 0f, 0f);

            // ---------- limbs ----------
            Vector3 upL = Vector3.up, fwdL = Vector3.forward;
            // limb anchors
            Vector3 shL = P[CM.Chest] + R[CM.Chest] * (CM.Bind[CM.UpArmL] - CM.Bind[CM.Chest]);
            Vector3 shR = P[CM.Chest] + R[CM.Chest] * (CM.Bind[CM.UpArmR] - CM.Bind[CM.Chest]);
            Vector3 hpL = P[CM.Pelvis] + R[CM.Pelvis] * (CM.Bind[CM.ThighL] - CM.Bind[CM.Pelvis]);
            Vector3 hpR = P[CM.Pelvis] + R[CM.Pelvis] * (CM.Bind[CM.ThighR] - CM.Bind[CM.Pelvis]);
            // home contact points (rig-local, on the ground plane y=0)
            Vector3[] home =
            {
                new Vector3(-0.2f, 0f, hpL.z + 0.08f), new Vector3(0.2f, 0f, hpR.z + 0.08f),
                new Vector3(-0.34f, 0f, shL.z + 0.32f), new Vector3(0.34f, 0f, shR.z + 0.32f),
            };
            float[] offWalk = { 0f, 0.5f, 0.25f, 0.75f }, offGallop = { 0f, 0.1f, 0.48f, 0.6f };
            float stanceTime = freq > 0f ? duty / freq : 0.5f;
            float liftH = Mathf.Clamp(0.07f + speed * 0.03f, 0.07f, 0.4f);
            if (!initFeet || jumped)
            {
                for (int k = 0; k < 4; k++)
                {
                    Vector3 w = tr.TransformPoint(home[k]); w.y = GroundY(w);
                    feet[k] = new Foot { planted = w, lift = w, cur = w, swing = false };
                }
                initFeet = true;
            }
            for (int k = 0; k < 4; k++)
            {
                Vector3 hw = tr.TransformPoint(home[k]);
                Vector3 target = hw + hv * (stanceTime * 0.5f);
                target.y = GroundY(target);
                float p = Mathf.Repeat(cycle + Mathf.Lerp(offWalk[k], offGallop[k], gallop), 1f);
                bool swing = p >= duty;
                ref Foot f = ref feet[k];
                if (swing && !f.swing) f.lift = f.planted;
                if (!swing && f.swing) { f.planted = target; }
                f.swing = swing;
                if (swing)
                {
                    float s = Mathf.Clamp01((p - duty) / Mathf.Max(0.01f, 1f - duty));
                    float e = s * s * (3f - 2f * s);
                    f.cur = Vector3.Lerp(f.lift, target, e) + Vector3.up * (liftH * Mathf.Sin(Mathf.PI * s));
                    f.forcing = false;
                }
                else
                {
                    // idle re-step: a planted foot left too far behind (turning on the spot, teleports, idle drift)
                    Vector3 dd = f.planted - hw; dd.y = 0f;
                    if (!f.forcing && (dd.magnitude > (speed < 0.15f ? 0.3f : stride * 1.2f + 0.6f)))
                    { f.forcing = true; f.forceT = 0f; f.lift = f.planted; }
                    if (f.forcing)
                    {
                        f.forceT += dt / 0.22f;
                        Vector3 tg = hw; tg.y = GroundY(hw);
                        float s = Mathf.Clamp01(f.forceT);
                        f.cur = Vector3.Lerp(f.lift, tg, s * s * (3f - 2f * s)) + Vector3.up * (0.1f * Mathf.Sin(Mathf.PI * s));
                        if (s >= 1f) { f.forcing = false; f.planted = tg; }
                    }
                    else f.cur = f.planted;
                }
            }

            // legs
            for (int s = 0; s < 2; s++)
            {
                int th = s == 0 ? CM.ThighL : CM.ThighR, sh = th + 1, ft = th + 2;
                float side = s == 0 ? -1f : 1f;
                Vector3 hip = s == 0 ? hpL : hpR;
                Vector3 contact = tr.InverseTransformPoint(feet[s].cur);
                Vector3 ankle = contact + upL * 0.075f;
                Vector3 pole = (fwdL * 0.85f + right * side * 0.4f + upL * 0.1f).normalized;
                TwoBone(th, sh, hip, ankle, pole, Vector3.forward, out Vector3 knee);
                Vector3 footFwd = (fwdL + right * side * 0.15f).normalized;
                if (feet[s].swing) footFwd = Quaternion.AngleAxis(25f, right) * footFwd;
                R[ft] = Orient(Vector3.forward, Vector3.up, footFwd, upL);
                P[ft] = P[sh] + R[sh] * (CM.Bind[ft] - CM.Bind[sh]);
            }
            // arms (gait or reach)
            for (int s = 0; s < 2; s++)
            {
                int ua = s == 0 ? CM.UpArmL : CM.UpArmR, fa = ua + 1, hd = ua + 2;
                float side = s == 0 ? -1f : 1f;
                Vector3 shoulder = s == 0 ? shL : shR;
                Vector3 contact = tr.InverseTransformPoint(feet[2 + s].cur);
                Vector3 handDirG = (fwdL * 0.8f - upL * 0.55f + right * side * 0.18f).normalized;
                Vector3 wristG = contact + upL * 0.08f - new Vector3(handDirG.x, 0f, handDirG.z).normalized * 0.17f;
                Vector3 reachBase = HasReach ? tr.InverseTransformPoint(ReachTarget) : P[CM.Chest] + fwdL * 0.75f + upL * 0.05f;
                float claw = t * 7.5f + s * 2.2f;
                Vector3 wristR = reachBase + right * side * 0.22f + new Vector3(0f, Mathf.Sin(claw) * 0.22f, Mathf.Cos(claw) * 0.18f);
                // keep the reach within arm length
                float maxReach = Seg(ua, fa) + Seg(fa, hd) - 0.02f;
                Vector3 rv = wristR - shoulder; if (rv.magnitude > maxReach) wristR = shoulder + rv.normalized * maxReach;
                Vector3 wrist = Vector3.Lerp(wristG, wristR, rear);
                Vector3 pole = Vector3.Lerp((-fwdL * 0.55f + right * side * 0.8f + upL * 0.35f), (-fwdL * 0.3f + right * side * 0.7f - upL * 0.5f), rear).normalized;
                TwoBone(ua, fa, shoulder, wrist, pole, Vector3.back, out Vector3 elbow);
                Vector3 handDirR = (wristR - shoulder).normalized + upL * 0.35f * Mathf.Sin(claw);
                Vector3 handDir = Vector3.Slerp(handDirG, handDirR.normalized, rear);
                R[hd] = Orient(Vector3.down, Vector3.forward, handDir, Vector3.Lerp(upL, -fwdL + upL * 0.3f, rear * 0.5f));
                P[hd] = P[fa] + R[fa] * (CM.Bind[hd] - CM.Bind[fa]);
            }

            // ---------- straps (pendulums, world space) ----------
            Vector3 aA = Local2World(CM.ForeL, CM.Bind[CM.StrapA]);
            Vector3 aB = Local2World(CM.Chest, CM.Bind[CM.StrapB]);
            if (!strapInit || jumped)
            {
                strapATip = strapAPrev = aA + Vector3.down * CM.StrapALen;
                strapBTip = strapBPrev = aB + Vector3.down * CM.StrapBLen;
                strapInit = true;
            }
            Pendulum(ref strapATip, ref strapAPrev, aA, CM.StrapALen, dt);
            Pendulum(ref strapBTip, ref strapBPrev, aB, CM.StrapBLen, dt);
            P[CM.StrapA] = tr.InverseTransformPoint(aA);
            R[CM.StrapA] = Orient(Vector3.down, Vector3.forward, tr.InverseTransformDirection(strapATip - aA), fwdL);
            P[CM.StrapB] = tr.InverseTransformPoint(aB);
            R[CM.StrapB] = Orient(Vector3.down, Vector3.forward, tr.InverseTransformDirection(strapBTip - aB), fwdL);

            // ---------- apply ----------
            float bs = 1f + 0.045f * breath * (blind ? 1.2f : 1f);
            for (int i = 0; i < CM.BoneCount; i++)
            {
                var b = bones[i]; if (!b) continue;
                b.localPosition = P[i];
                b.localRotation = R[i];
            }
            bones[CM.Chest].localScale = new Vector3(bs, 1f, bs + 0.02f * breath);
            bones[CM.Spine2].localScale = new Vector3(1f + (bs - 1f) * 0.6f, 1f, 1f + (bs - 1f) * 0.8f);
        }

        float Seg(int a, int b) => Vector3.Distance(CM.Bind[a], CM.Bind[b]);

        Vector3 Local2World(int bone, Vector3 bindPoint)
        {
            return transform.TransformPoint(P[bone] + R[bone] * (bindPoint - CM.Bind[bone]));
        }

        void TwoBone(int upper, int lower, Vector3 a, Vector3 target, Vector3 pole, Vector3 bindPole, out Vector3 mid)
        {
            float l1 = Seg(upper, lower), l2 = Seg(lower, lower + 1);
            Vector3 at = target - a;
            float d = Mathf.Clamp(at.magnitude, 0.05f, (l1 + l2) * 0.999f);
            Vector3 dir = at.sqrMagnitude > 1e-8f ? at.normalized : Vector3.down;
            float cosA = Mathf.Clamp((l1 * l1 + d * d - l2 * l2) / (2f * l1 * d), -1f, 1f);
            float sinA = Mathf.Sqrt(1f - cosA * cosA);
            Vector3 perp = pole - Vector3.Dot(pole, dir) * dir;
            if (perp.sqrMagnitude < 1e-6f) perp = Vector3.Cross(dir, Vector3.right);
            perp.Normalize();
            mid = a + dir * (cosA * l1) + perp * (sinA * l1);
            Vector3 end = a + dir * d;
            Vector3 bindU = (CM.Bind[lower] - CM.Bind[upper]).normalized;
            Vector3 bindL = (CM.Bind[lower + 1] - CM.Bind[lower]).normalized;
            Vector3 d1 = mid - a, d2 = end - mid;
            P[upper] = a;
            R[upper] = Orient(bindU, bindPole, d1, perp - Vector3.Dot(perp, d1.normalized) * d1.normalized);
            P[lower] = mid;
            R[lower] = Orient(bindL, bindPole, d2, perp - Vector3.Dot(perp, d2.normalized) * d2.normalized);
        }

        static void Pendulum(ref Vector3 tip, ref Vector3 prev, Vector3 anchor, float len, float dt)
        {
            Vector3 v = (tip - prev) * 0.94f;
            prev = tip;
            tip += v + Vector3.down * 9.81f * dt * dt;
            Vector3 d = tip - anchor;
            tip = anchor + (d.sqrMagnitude > 1e-8f ? d.normalized : Vector3.down) * len;
        }
    }
}
