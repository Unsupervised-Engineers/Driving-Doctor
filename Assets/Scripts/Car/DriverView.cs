// OWNER: Car agent. First-person driver camera: look modes (split attention), aiming, shooting, reload, fairness cues, interact.
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace DarkRoad
{
    public class DriverView : MonoBehaviour
    {
        public LookMode Mode { get; private set; } = LookMode.Forward;
        public Camera Cam { get; private set; }
        public Gun Gun { get; private set; }
        public AudioListener Listener { get; private set; }
        public bool Active { get; private set; } = true;

        // head positions (car local)
        public static readonly Vector3 HeadForward = new Vector3(-0.38f, 1.22f, -0.05f);
        static readonly Vector3 HeadLeft = new Vector3(-0.47f, 1.22f, -0.02f);
        static readonly Vector3 HeadRight = new Vector3(-0.28f, 1.21f, -0.02f);
        static readonly Vector3 HeadBack = new Vector3(-0.12f, 1.24f, -0.18f);

        // tuning
        public float mouseSens = 2.2f;
        public float turnTime = 0.07f;       // SmoothDamp time -> ~0.25 s full turn
        public float aimConeYaw = 40f, aimConePitchUp = 22f, aimConePitchDown = 25f;
        public float sideSteerAuthority = 0.6f, backSteerAuthority = 0.4f, backDrift = 0.12f;

        CarController car;
        Transform gunModel;
        float yaw, yawVel, aimYaw, aimPitch;
        Vector3 headPos;
        bool wasDriving;
        float rumbleTimer, beepTimer, beepInterval = -1f, cueTimer;
        float holdProgress; Interactable holdTarget; bool promptShown;
        float driftSign = 1f;

        public static DriverView Create(CarController car)
        {
            var go = new GameObject("DriverCamera");
            go.transform.SetParent(car.transform, false);
            go.transform.localPosition = HeadForward;
            go.transform.localRotation = Quaternion.Euler(4f, 0, 0);
            go.tag = "MainCamera";
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 70f;
            cam.nearClipPlane = 0.04f;
            cam.farClipPlane = 1500f;
            cam.depth = 0;
            var hd = go.GetComponent<HDAdditionalCameraData>();
            if (hd == null) hd = go.AddComponent<HDAdditionalCameraData>();
            hd.antialiasing = HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var dv = go.AddComponent<DriverView>();
            dv.car = car;
            dv.Cam = cam;
            dv.Listener = go.AddComponent<AudioListener>();
            dv.Gun = go.AddComponent<Gun>();
            dv.Gun.OnFoot = false;
            dv.headPos = HeadForward;
            dv.BuildGunModel();
            GameRefs.MainCamera = cam;
            return dv;
        }

        void BuildGunModel()
        {
            var m = Mats.Lit(new Color(0.07f, 0.07f, 0.075f), 0.65f);
            var grip = Mats.Get("Wood");
            gunModel = new GameObject("Revolver").transform;
            gunModel.SetParent(transform, false);
            gunModel.localPosition = new Vector3(0.17f, -0.15f, 0.36f);
            CarBuild.Box(gunModel, "Barrel", new Vector3(0, 0.02f, 0.09f), new Vector3(0.026f, 0.026f, 0.2f), m);
            CarBuild.Prim(PrimitiveType.Cylinder, gunModel, "Drum", new Vector3(0, 0.012f, -0.02f), new Vector3(0.05f, 0.025f, 0.05f), m, new Vector3(90, 0, 0));
            CarBuild.Box(gunModel, "Frame", new Vector3(0, 0.0f, -0.05f), new Vector3(0.03f, 0.045f, 0.07f), m);
            CarBuild.Box(gunModel, "Grip", new Vector3(0, -0.05f, -0.085f), new Vector3(0.032f, 0.09f, 0.04f), grip, new Vector3(-18f, 0, 0));
            foreach (var r in gunModel.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            gunModel.gameObject.SetActive(false);
        }

        public void SetActive(bool on)
        {
            Active = on;
            if (Cam) Cam.enabled = on;
            if (Listener) Listener.enabled = on;
            if (car && car.Mirrors) car.Mirrors.SetCamerasEnabled(on);
            if (on) { GameRefs.MainCamera = Cam; gameObject.tag = "MainCamera"; }
            else
            {
                gameObject.tag = "Untagged";
                if (gunModel) gunModel.gameObject.SetActive(false);
                HUD.SetCrosshair(false);
                HUD.SetHoldProgress(-1f);
                if (promptShown) { HUD.HidePrompt(); promptShown = false; }
                if (car) { car.SteerAuthority = 1f; car.DriftSteer = 0f; }
            }
        }

        void Update()
        {
            if (!Active || car == null) return;
            var gm = GameManager.I;
            bool driving = gm != null && gm.Phase == GamePhase.Driving && car.InputEnabled && !car.Killed;
            if (!driving)
            {
                if (wasDriving) ExitDriving();
                return;
            }
            if (!wasDriving) EnterDriving();
            float dt = Time.deltaTime;

            if (Time.timeScale > 0f && Cursor.lockState != CursorLockMode.Locked) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }

            // ---- look mode (RMB has priority, then Q/E)
            LookMode want = LookMode.Forward;
            if (Input.GetMouseButton(1)) want = LookMode.Back;
            else if (Input.GetKey(KeyCode.Q)) want = LookMode.Left;
            else if (Input.GetKey(KeyCode.E)) want = LookMode.Right;
            if (want != Mode)
            {
                Mode = want;
                aimYaw = 0f; aimPitch = 0f;
                if (Mode == LookMode.Back) driftSign = Random.value < 0.5f ? -1f : 1f;
            }

            // ---- aim inside cone
            float mx = Input.GetAxis("Mouse X") * mouseSens, my = Input.GetAxis("Mouse Y") * mouseSens;
            if (Mode == LookMode.Forward)
            {
                aimYaw = Mathf.Clamp(aimYaw + mx, -15f, 15f);
                aimPitch = Mathf.Clamp(aimPitch + my, -10f, 10f);
                aimYaw = Mathf.MoveTowards(aimYaw, 0f, dt * 6f);
                aimPitch = Mathf.MoveTowards(aimPitch, 0f, dt * 6f);
            }
            else
            {
                aimYaw = Mathf.Clamp(aimYaw + mx, -aimConeYaw, aimConeYaw);
                aimPitch = Mathf.Clamp(aimPitch + my, -aimConePitchDown, aimConePitchUp);
            }

            // ---- shooting / reload
            if (Input.GetMouseButtonDown(0)) Gun.TryFire(new Ray(transform.position, transform.forward));
            if (Input.GetKeyDown(KeyCode.R)) Gun.StartReload();

            // ---- steering authority (core mechanic)
            if (Gun.Reloading) { car.SteerAuthority = 0f; car.DriftSteer = Mode == LookMode.Back ? backDrift * driftSign : 0f; }
            else if (Mode == LookMode.Left || Mode == LookMode.Right) { car.SteerAuthority = sideSteerAuthority; car.DriftSteer = 0f; }
            else if (Mode == LookMode.Back)
            {
                car.SteerAuthority = backSteerAuthority;
                car.DriftSteer = backDrift * driftSign * (0.6f + 0.4f * Mathf.PerlinNoise(Time.time * 0.4f, 1.7f));
            }
            else { car.SteerAuthority = 1f; car.DriftSteer = 0f; }

            HUD.SetCrosshair(Mode != LookMode.Forward);
            bool showGun = Mode != LookMode.Forward || Gun.Reloading;
            if (gunModel.gameObject.activeSelf != showGun) gunModel.gameObject.SetActive(showGun);

            Cues(dt);
            Interact(dt);
        }

        void LateUpdate()
        {
            if (!Active || car == null || !wasDriving) return;
            float dt = Time.deltaTime;
            float targetYaw = Mode == LookMode.Left ? -85f : Mode == LookMode.Right ? 78f : Mode == LookMode.Back ? 172f : 0f;
            yaw = Mathf.SmoothDampAngle(yaw, targetYaw, ref yawVel, turnTime, 1100f, dt);
            Vector3 targetHead = Mode == LookMode.Left ? HeadLeft : Mode == LookMode.Right ? HeadRight : Mode == LookMode.Back ? HeadBack : HeadForward;
            headPos = Vector3.Lerp(headPos, targetHead, 1f - Mathf.Exp(-dt * 14f));

            // head bob + shake
            float t = Time.time;
            float spd = Mathf.Clamp01(car.SpeedKmh / 110f);
            float shake = car.Shake;
            Vector3 bob = new Vector3(
                (Mathf.PerlinNoise(t * 1.7f, 0.3f) - 0.5f) * 0.012f * spd,
                (Mathf.PerlinNoise(t * 6f, 4.1f) - 0.5f) * 0.01f * spd,
                0f);
            Vector3 shakeOff = new Vector3(Mathf.PerlinNoise(t * 28f, 1f) - 0.5f, Mathf.PerlinNoise(t * 28f, 2f) - 0.5f, 0) * 0.09f * shake;
            transform.localPosition = headPos + bob + shakeOff;

            float recoil = Gun ? Gun.Recoil : 0f;
            float pitch = 4f - aimPitch - recoil * 5f + (Mathf.PerlinNoise(t * 30f, 5f) - 0.5f) * 6f * shake;
            float roll = (Mathf.PerlinNoise(t * 25f, 8f) - 0.5f) * 5f * shake - car.SteerInput * 1.2f * spd;
            transform.localRotation = Quaternion.Euler(pitch, yaw + aimYaw + (Mathf.PerlinNoise(t * 26f, 6f) - 0.5f) * 5f * shake, roll);

            // gun model kick / reload dip
            if (gunModel && gunModel.gameObject.activeSelf)
            {
                float dip = Gun.Reloading ? 1f : 0f;
                gunModel.localPosition = new Vector3(0.17f, -0.15f - dip * 0.08f, 0.36f - recoil * 0.06f);
                gunModel.localRotation = Quaternion.Euler(-recoil * 18f + dip * 35f, 0, dip * 25f);
            }
        }

        void EnterDriving()
        {
            wasDriving = true;
            headPos = HeadForward;
            Vector3 e = transform.localEulerAngles;
            yaw = Mathf.DeltaAngle(0f, e.y);
            yawVel = 0f;
            Mode = LookMode.Forward;
            GameRefs.MainCamera = Cam;
            Gun.RefreshHUD();
        }

        void ExitDriving()
        {
            wasDriving = false;
            Mode = LookMode.Forward;
            car.SteerAuthority = 1f; car.DriftSteer = 0f;
            HUD.SetCrosshair(false);
            HUD.SetHoldProgress(-1f);
            if (promptShown) { HUD.HidePrompt(); promptShown = false; }
            if (gunModel) gunModel.gameObject.SetActive(false);
            holdProgress = 0f; holdTarget = null;
        }

        // ---- fairness cues: rumble strip at road edge, proximity beep for hazards ahead
        void Cues(float dt)
        {
            float kmh = car.SpeedKmh;
            var road = GameRefs.Road;
            if (road != null && kmh > 12f)
            {
                float lat = Mathf.Abs(road.SignedLateral(car.transform.position));
                if (lat > WorldLayout.RoadHalfWidth - 1.15f)
                {
                    rumbleTimer -= dt;
                    if (rumbleTimer <= 0f)
                    {
                        rumbleTimer = Mathf.Lerp(0.3f, 0.12f, kmh / 110f);
                        SFX.Play2D("rumble_strip", lat > WorldLayout.RoadHalfWidth + 0.5f ? 0.9f : 0.6f);
                        car.ApplyImpulseShake(0.12f);
                    }
                }
            }

            cueTimer -= dt;
            if (cueTimer <= 0f)
            {
                cueTimer = 0.12f;
                beepInterval = -1f;
                float v = Mathf.Max(car.Body.linearVelocity.magnitude, 0.1f);
                if (kmh > 8f && Vector3.Dot(car.Body.linearVelocity, car.transform.forward) > 0f)
                {
                    float dist = Mathf.Max(8f, v * 2.5f);
                    Vector3 origin = car.transform.TransformPoint(new Vector3(0, 0.9f, 2.4f));
                    if (Physics.SphereCast(origin, 1.0f, car.transform.forward, out RaycastHit hit, dist, 1 << 0, QueryTriggerInteraction.Ignore)
                        && IsHazard(hit.collider))
                    {
                        bool onRoad = road == null || Mathf.Abs(road.SignedLateral(hit.point)) < WorldLayout.RoadHalfWidth + 1f;
                        if (onRoad)
                        {
                            float tti = hit.distance / v;
                            beepInterval = Mathf.Lerp(0.07f, 0.55f, Mathf.Clamp01(tti / 2.5f));
                        }
                    }
                }
            }
            if (beepInterval > 0f)
            {
                beepTimer -= dt;
                if (beepTimer <= 0f) { beepTimer = beepInterval; SFX.Play2D("beep", 0.55f); }
            }
            else beepTimer = 0f;
        }

        static bool IsHazard(Collider c)
        {
            if (c.attachedRigidbody != null) return true;
            Transform t = c.transform;
            for (int i = 0; i < 3 && t != null; i++, t = t.parent)
                if (t.name.StartsWith("Hazard")) return true;
            return false;
        }

        // ---- interact from the car (tool stops)
        void Interact(float dt)
        {
            var target = Interactable.FindNearest(car.transform.position, true);
            if (target == null)
            {
                if (promptShown) { HUD.HidePrompt(); promptShown = false; }
                if (holdProgress > 0f || holdTarget != null) HUD.SetHoldProgress(-1f);
                holdProgress = 0f; holdTarget = null;
                return;
            }
            if (target != holdTarget) { holdTarget = target; holdProgress = 0f; }
            if (!target.Usable)
            {
                if (!string.IsNullOrEmpty(target.lockedPrompt)) { HUD.ShowPrompt(target.lockedPrompt); promptShown = true; }
                else if (promptShown) { HUD.HidePrompt(); promptShown = false; }
                holdProgress = 0f; HUD.SetHoldProgress(-1f);
                return;
            }
            HUD.ShowPrompt(target.prompt); promptShown = true;
            if (Input.GetKey(KeyCode.F))
            {
                holdProgress += dt / Mathf.Max(0.05f, target.holdSeconds);
                if (target.noisePerSecond > 0f) NoiseSystem.Emit(car.transform.position, target.noisePerSecond * dt, true);
                if (holdProgress >= 1f)
                {
                    holdProgress = 0f; holdTarget = null;
                    HUD.SetHoldProgress(-1f);
                    HUD.HidePrompt(); promptShown = false;
                    target.Complete();
                    return;
                }
                HUD.SetHoldProgress(holdProgress);
            }
            else if (holdProgress > 0f)
            {
                holdProgress = 0f; HUD.SetHoldProgress(-1f);
            }
        }
    }
}
