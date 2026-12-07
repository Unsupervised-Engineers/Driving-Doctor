// OWNER: Presentation agent. First-person intro + win cutscenes (coroutines on a hidden runner).
using System.Collections;
using UnityEngine;

namespace DarkRoad
{
    public static class CutsceneDirector
    {
        static CutsceneRunner runner;
        static Coroutine introCo, winCo;
        static bool introRunning, winPlayed;
        public static bool IntroRunning => introRunning;
        /// Frame on which the intro was skipped (HUD ignores Esc on that frame so it doesn't open pause).
        public static int SkipFrame = -1;

        // saved camera state
        static Transform cam, camParent;
        static Vector3 camLocalPos; static Quaternion camLocalRot;
        static Quaternion doorStartRot; static Vector3 doorStartPos; static bool doorSaved;

        static CutsceneRunner R
        {
            get
            {
                if (runner == null)
                {
                    var go = new GameObject("CutsceneRunner");
                    go.hideFlags = HideFlags.HideInHierarchy;
                    runner = go.AddComponent<CutsceneRunner>();
                }
                return runner;
            }
        }

        // ------------------------------------------------------------------ INTRO
        public static void PlayIntro()
        {
            if (introRunning) return;
            introRunning = true;
            var gm = GameManager.I;
            if (gm) gm.SetPhase(GamePhase.Cutscene);
            if (GameRefs.Car) GameRefs.Car.InputEnabled = false;
            HUD.FadeTo(1f, 0f);
            var r = R;
            HUD.ShowTitle(() => { if (introRunning) introCo = r.StartCoroutine(Intro()); });
        }

        static Vector3 Ground(Vector3 p)
        {
            try { p.y = WorldBuilder.GroundHeight(p.x, p.z); } catch { }
            return p;
        }

        static IEnumerator Intro()
        {
            var r = R;
            var driver = GameRefs.Driver;
            Camera c = driver ? driver.Cam : null;
            if (c == null) c = GameRefs.MainCamera;
            if (c == null) { Finish(); yield break; }

            cam = c.transform;
            camParent = cam.parent; camLocalPos = cam.localPosition; camLocalRot = cam.localRotation;
            r.cam = cam;

            Pose carPose = WorldBuilder.CarSpawnPose;
            Transform door = WorldBuilder.GarageDoor;
            if (door != null) { doorStartRot = door.rotation; doorStartPos = door.position; doorSaved = true; }
            Vector3 garagePos = door != null ? door.position + Vector3.up * 1.2f : carPose.position - carPose.forward * 8f;

            // Seat pose (world) where the camera normally lives
            Vector3 seatPos = cam.position; Quaternion seatRot = cam.rotation;
            if (camParent != null) { seatPos = camParent.TransformPoint(camLocalPos); seatRot = camParent.rotation * camLocalRot; }

            // ---- walk from the house door to the driver's door
            const float eye = 1.65f;
            Vector3 doorPos = Ground(WorldBuilder.HouseDoorPos) + Vector3.up * eye;
            Vector3 driverDoor = Ground(carPose.position + carPose.rotation * new Vector3(-1.5f, 0f, 0.2f)) + Vector3.up * eye;
            Vector3 mid = Ground(Vector3.Lerp(doorPos, driverDoor, 0.5f) + carPose.rotation * new Vector3(-1.2f, 0, 0)) + Vector3.up * eye;

            cam.SetParent(null, true);
            r.worldMode = true; r.overrideActive = true;
            r.pos = doorPos;
            r.rot = Quaternion.LookRotation(GameManager.Flat(carPose.position - doorPos));
            HUD.FadeTo(0f, 2.5f);
            SFX.Play("door_open", doorPos, 0.8f);
            HUD.ShowSubtitle("3:12 AM. The containment alarm at the lab... It woke up.", 4f);
            yield return new WaitForSeconds(1.6f);

            float walkLen = Vector3.Distance(doorPos, mid) + Vector3.Distance(mid, driverDoor);
            float walkDur = Mathf.Clamp(walkLen / 1.5f, 2.5f, 9f);
            float t = 0f, nextStep = 0f; bool glanced = false;
            while (t < walkDur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / walkDur);
                Vector3 a = Vector3.Lerp(doorPos, mid, u);
                Vector3 b = Vector3.Lerp(mid, driverDoor, u);
                Vector3 p = Vector3.Lerp(a, b, u);   // quadratic bezier
                float bob = Mathf.Sin(t * 2f * Mathf.PI * 1.7f) * 0.035f;
                r.pos = p + Vector3.up * bob;

                Vector3 lookTarget = carPose.position + Vector3.up * 0.9f;
                // nervous glance at the garage halfway
                float glance = Mathf.Clamp01(1f - Mathf.Abs(u - 0.5f) / 0.15f);
                if (glance > 0.5f && !glanced) { glanced = true; SFX.Play("metal_clank", garagePos, 0.35f); SFX.Play("ghost_whisper", garagePos, 0.3f); }
                Vector3 dir = Vector3.Slerp((lookTarget - p).normalized, (garagePos - p).normalized, Mathf.SmoothStep(0, 1, glance));
                r.rot = Quaternion.Slerp(r.rot, Quaternion.LookRotation(dir), Time.deltaTime * 4f);

                if (t >= nextStep) { nextStep = t + 0.55f; SFX.Play("footstep_asphalt", p - Vector3.up * eye, 0.45f); }
                yield return null;
            }

            // ---- get in
            SFX.Play("door_open", driverDoor, 0.5f);
            Vector3 fromP = r.pos; Quaternion fromR = r.rot;
            t = 0f;
            while (t < 1.3f)
            {
                t += Time.deltaTime;
                float u = Mathf.SmoothStep(0, 1, t / 1.3f);
                r.pos = Vector3.Lerp(fromP, seatPos, u) + Vector3.down * Mathf.Sin(u * Mathf.PI) * 0.35f;
                r.rot = Quaternion.Slerp(fromR, seatRot, u);
                yield return null;
            }
            SFX.Play("metal_clank", seatPos, 0.5f); // door shut
            ReparentCam();
            r.worldMode = false; r.localRot = Quaternion.identity;
            yield return new WaitForSeconds(0.7f);

            // ---- engine
            SFX.Play("engine_start", carPose.position, 0.9f);
            r.shake = 0.15f;
            yield return new WaitForSeconds(1.2f);
            HUD.ShowSubtitle("Come on... come on.", 2f);
            yield return new WaitForSeconds(1.3f);

            // ---- look into the rear-view mirror
            yield return LookTo(Quaternion.Euler(-11f, 19f, 0f), 0.9f);
            yield return new WaitForSeconds(0.8f);

            for (int i = 0; i < 2; i++)
            {
                Bang(garagePos, door, 0.6f + i * 0.4f, i);
                HUD.ShowSubtitle(i == 0 ? "...What was that?" : "No. No no no.", 2f);
                yield return new WaitForSeconds(i == 0 ? 1.8f : 1.3f);
            }

            // ---- third bang: turn around and watch it burst out
            yield return LookTo(Quaternion.Euler(4f, 150f, 0f), 0.6f);
            var ghost = GameRefs.ChaseGhost;
            Quaternion faceCar = Quaternion.LookRotation(GameManager.Flat(carPose.position - garagePos));
            Vector3 gStart = Ground(garagePos - faceCar * Vector3.forward * 2.5f) + Vector3.up * 1.4f;
            Vector3 gEnd = Ground(garagePos + faceCar * Vector3.forward * 4.5f) + Vector3.up * 1.4f;
            if (ghost) { ghost.CutsceneMode = true; ghost.PlaceAt(gStart, faceCar); }
            Bang(garagePos, door, 1.5f, 2);
            SFX.Play("garage_burst", garagePos, 1f);
            SFX.Play2D("ghost_shriek", 0.9f);
            HUD.Flash(new Color(0.8f, 0.05f, 0.02f, 0.55f), 0.8f);
            r.shake = 1.4f;
            if (GameRefs.Car) GameRefs.Car.ApplyImpulseShake(1f);
            if (door != null) r.StartCoroutine(DoorBurst(door));

            t = 0f;
            while (t < 2.6f)
            {
                t += Time.deltaTime;
                float u = Mathf.SmoothStep(0, 1, t / 2.6f);
                // lurching crawl: jerky steps
                float jerk = Mathf.Floor(u * 9f) / 9f;
                float uu = Mathf.Lerp(u, jerk, 0.6f);
                if (ghost) ghost.PlaceAt(Vector3.Lerp(gStart, gEnd, uu) + Vector3.up * (Mathf.Sin(t * 13f) * 0.06f - 0.5f * (1f - u)), faceCar * Quaternion.Euler(Mathf.Sin(t * 7f) * 6f, 0, Mathf.Sin(t * 5f) * 8f));
                yield return null;
            }
            SFX.Play("ghost_whisper", gEnd, 1f);
            yield return new WaitForSeconds(0.6f);

            // ---- back to the mirror: it is staring right at us
            yield return LookTo(Quaternion.Euler(-11f, 19f, 0f), 0.45f);
            HUD.ShowSubtitle("No... not tonight. The containment— I have to get to the lab.", 4.5f);
            yield return new WaitForSeconds(2.2f);
            yield return LookTo(Quaternion.identity, 0.7f);
            yield return new WaitForSeconds(0.6f);
            Finish();
        }

        static IEnumerator LookTo(Quaternion target, float dur)
        {
            var r = R; Quaternion from = r.localRot; float t = 0;
            while (t < dur)
            {
                t += Time.deltaTime;
                r.localRot = Quaternion.Slerp(from, target, Mathf.SmoothStep(0, 1, t / dur));
                yield return null;
            }
            r.localRot = target;
        }

        static void Bang(Vector3 garagePos, Transform door, float strength, int idx)
        {
            SFX.Play("bang", garagePos, 1f);
            SFX.Play2D("bang", 0.35f * strength);
            R.shake = Mathf.Max(R.shake, 0.5f * strength);
            if (GameRefs.Car) GameRefs.Car.ApplyImpulseShake(0.35f * strength);
            HUD.Flash(new Color(0f, 0f, 0f, 0.35f), 0.15f);
            if (door != null && idx < 2)
            {
                // dent outward: tilt the top toward the road a little and push forward
                door.rotation = Quaternion.AngleAxis(4f * (idx + 1), door.right) * door.rotation;
                door.position += door.forward * 0.06f;
            }
        }

        static IEnumerator DoorBurst(Transform door)
        {
            Quaternion from = door.rotation; Vector3 fromP = door.position;
            Vector3 axis = door.right; Vector3 fwd = door.forward;
            float t = 0;
            while (t < 0.45f)
            {
                t += Time.deltaTime;
                float u = t / 0.45f; u = u * u;
                door.rotation = Quaternion.AngleAxis(82f * u, axis) * from;
                door.position = fromP + fwd * 1.6f * u + Vector3.up * Mathf.Sin(u * Mathf.PI) * 0.4f;
                yield return null;
            }
            SFX.Play("metal_clank", door.position, 1f);
        }

        static void ReparentCam()
        {
            if (cam == null) return;
            if (camParent != null) cam.SetParent(camParent, false);
            cam.localPosition = camLocalPos; cam.localRotation = camLocalRot;
            R.seatLocalPos = camLocalPos; R.seatLocalRot = camLocalRot;
        }

        /// Ends the intro (normally or skipped): restores camera, gives control, starts driving.
        static void Finish()
        {
            if (!introRunning) return;
            introRunning = false;
            var r = R;
            if (introCo != null) { r.StopCoroutine(introCo); introCo = null; }
            if (cam != null && cam.parent != camParent) ReparentCam();
            else if (cam != null) { cam.localPosition = camLocalPos; cam.localRotation = camLocalRot; }
            r.overrideActive = false; r.worldMode = false; r.shake = 0f;

            var door = WorldBuilder.GarageDoor;
            if (door != null && doorSaved)
            {   // make sure it ends burst open
                Vector3 fwd = doorStartRot * Vector3.forward, right = doorStartRot * Vector3.right;
                door.rotation = Quaternion.AngleAxis(82f, right) * doorStartRot;
                door.position = doorStartPos + fwd * 1.6f;
            }
            var ghost = GameRefs.ChaseGhost;
            if (ghost)
            {
                ghost.CutsceneMode = false;
                if (GameRefs.Car)
                {
                    var c = GameRefs.Car.transform;
                    ghost.PlaceAt(c.position - c.forward * 30f + Vector3.up * 1.4f, c.rotation);
                }
            }
            if (GameRefs.Car) GameRefs.Car.InputEnabled = true;
            HUD.FadeTo(0f, 0.6f);
            var gm = GameManager.I;
            if (gm) { gm.SetPhase(GamePhase.Driving); gm.RefreshObjective(); }
            HUD.ShowSubtitle("W/S drive · A/D steer · watch the mirrors · Q / E / Right-Mouse to look & shoot", 6f);
        }

        internal static void TrySkip()
        {
            if (!introRunning || HUD.TitleActive) return;
            SkipFrame = Time.frameCount;
            Finish();
        }

        // ------------------------------------------------------------------ WIN
        public static void PlayWin()
        {
            if (winPlayed) return;
            winPlayed = true;
            var gm = GameManager.I;
            if (gm && gm.Phase != GamePhase.Win) gm.Win();
            winCo = R.StartCoroutine(Win());
        }

        static IEnumerator Win()
        {
            var r = R;
            var c = GameRefs.MainCamera;
            r.cam = c ? c.transform : null;
            r.overrideActive = false;
            yield return new WaitForSeconds(0.3f);
            SFX.Play2D("containment_hum", 1f);
            SFX.Play2D("ghost_shriek", 1f);
            HUD.Flash(new Color(1f, 0.35f, 0.3f, 0.8f), 1.2f);
            r.shake = 1.3f;
            yield return new WaitForSeconds(1.4f);
            HUD.ShowSubtitle("The field's holding... it's HOLDING.", 3.5f);
            yield return new WaitForSeconds(2.2f);
            SFX.Play2D("bang", 0.8f);
            r.shake = 0.8f;
            HUD.Flash(new Color(0.6f, 0f, 0f, 0.5f), 0.4f);
            yield return new WaitForSeconds(1.6f);
            HUD.ShowSubtitle("Sleep. Not tonight. Not ever again.", 3.5f);
            yield return new WaitForSeconds(3f);
            HUD.FadeTo(1f, 2.5f);
            yield return new WaitForSeconds(2.8f);
            HUD.ShowWin();
        }
    }

    /// Hidden runner: hosts coroutines and applies camera overrides after all other LateUpdates.
    [DefaultExecutionOrder(10000)]
    public class CutsceneRunner : MonoBehaviour
    {
        public Transform cam;
        public bool overrideActive, worldMode;
        public Vector3 pos; public Quaternion rot = Quaternion.identity;
        public Quaternion localRot = Quaternion.identity;   // seated head rotation relative to seat pose
        public Vector3 seatLocalPos; public Quaternion seatLocalRot = Quaternion.identity;
        public float shake;

        void Update()
        {
            if (CutsceneDirector.IntroRunning && !HUD.TitleActive &&
                (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Escape)))
                CutsceneDirector.TrySkip();
        }

        void LateUpdate()
        {
            if (cam == null) return;
            shake = Mathf.MoveTowards(shake, 0f, Time.deltaTime * 1.2f);
            Quaternion jitter = Quaternion.identity;
            if (shake > 0.001f)
            {
                float tt = Time.time * 28f;
                jitter = Quaternion.Euler((Mathf.PerlinNoise(tt, 0.1f) - 0.5f) * 6f * shake, (Mathf.PerlinNoise(0.7f, tt) - 0.5f) * 6f * shake, (Mathf.PerlinNoise(tt, 3.3f) - 0.5f) * 4f * shake);
            }
            if (overrideActive)
            {
                if (worldMode) cam.SetPositionAndRotation(pos, rot * jitter);
                else { cam.localPosition = seatLocalPos; cam.localRotation = seatLocalRot * localRot * jitter; }
            }
            else if (shake > 0.001f) cam.localRotation = cam.localRotation * jitter;
        }
    }
}
