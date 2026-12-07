// OWNER: OnFoot agent
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace DarkRoad
{
    /// First-person on-foot player for FOREST / LAB phases. Crawl by default, Shift = crouch-run.
    public class PlayerOnFoot : MonoBehaviour
    {
        public const float CrawlSpeed = 1.2f, RunSpeed = 3.2f;
        public const float EyeHeight = 0.55f;
        public const float BreathHoldMax = 6f;

        public Camera Cam { get; private set; }
        public Gun Gun { get; private set; }
        public int Rocks = 5;
        public bool HoldingBreath { get; private set; }
        public bool Running { get; private set; }

        CharacterController cc;
        Light flashlight;
        float yaw, pitch, vy;
        float stepAccum, bobPhase;
        float breathHeld, breathTimer, gaspLock;
        float holdTimer, holdNoiseTimer;
        Interactable holdTarget;
        bool promptShown;
        float twigSpawnAccum;
        static bool twigsScattered;

        const float MouseSens = 2.2f;

        public static PlayerOnFoot Spawn(Vector3 pos, Quaternion rot)
        {
            if (GameRefs.Player != null)
            {
                GameRefs.Player.gameObject.SetActive(true);
                GameRefs.Player.Teleport(pos, rot);
                GameRefs.Player.ActivateView();
                return GameRefs.Player;
            }

            var go = new GameObject("PlayerOnFoot");
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, rot.eulerAngles.y, 0f));
            var cc = go.AddComponent<CharacterController>();
            cc.height = 0.6f; cc.radius = 0.3f; cc.center = new Vector3(0f, 0.3f, 0f);
            cc.stepOffset = 0.25f; cc.slopeLimit = 50f; cc.skinWidth = 0.03f;

            var camGo = new GameObject("OnFootCamera");
            camGo.transform.SetParent(go.transform, false);
            camGo.transform.localPosition = new Vector3(0f, EyeHeight, 0f);
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 70f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 800f;
            camGo.AddComponent<HDAdditionalCameraData>();
            camGo.AddComponent<AudioListener>();

            // dim flashlight
            var flGo = new GameObject("Flashlight");
            flGo.transform.SetParent(camGo.transform, false);
            flGo.transform.localPosition = new Vector3(0.15f, -0.1f, 0.1f);
            var fl = flGo.AddComponent<Light>();
            fl.type = LightType.Spot;
            flGo.AddComponent<HDAdditionalLightData>();
            fl.spotAngle = 55f; fl.innerSpotAngle = 25f; fl.range = 16f;
            fl.color = new Color(1f, 0.92f, 0.78f); fl.intensity = 250f; fl.shadows = LightShadows.None;
            fl.enabled = false;

            var p = go.AddComponent<PlayerOnFoot>();
            p.cc = cc; p.Cam = cam; p.flashlight = fl;
            p.yaw = go.transform.eulerAngles.y;

            // gun with whatever ammo the car gun had left
            Gun carGun = null;
            if (GameRefs.Car != null) carGun = GameRefs.Car.GetComponentInChildren<Gun>(true);
            if (carGun == null && GameRefs.Driver != null) carGun = GameRefs.Driver.GetComponentInChildren<Gun>(true);
            int carAmmo = carGun != null ? carGun.Clip + carGun.Reserve : -1;
            p.Gun = camGo.AddComponent<Gun>();
            if (carAmmo >= 0)
            {
                int have = p.Gun.Clip + p.Gun.Reserve;
                if (carAmmo > have) p.Gun.AddAmmo(carAmmo - have);
            }

            GameRefs.Player = p;
            p.ActivateView();

            if (!twigsScattered) { twigsScattered = true; TwigScatter.Scatter(1400); }
            return p;
        }

        public void ActivateView()
        {
            GameRefs.Player = this;
            if (Cam != null) { Cam.enabled = true; GameRefs.MainCamera = Cam; }
            var al = Cam != null ? Cam.GetComponent<AudioListener>() : null;
            if (al) al.enabled = true;
            HUD.SetCrosshair(true);
        }

        public void Teleport(Vector3 pos, Quaternion rot)
        {
            if (cc == null) cc = GetComponent<CharacterController>();
            bool en = cc.enabled; cc.enabled = false;
            transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, rot.eulerAngles.y, 0f));
            cc.enabled = en;
            yaw = rot.eulerAngles.y; pitch = 0f; vy = 0f;
            breathHeld = 0f; HoldingBreath = false; holdTimer = 0f; holdTarget = null;
            HUD.SetHoldProgress(-1f);
        }

        bool InputActive()
        {
            if (GameManager.I == null) return false;
            var ph = GameManager.I.Phase;
            return (ph == GamePhase.Forest || ph == GamePhase.Lab) && Time.timeScale > 0f;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            bool active = InputActive();

            if (!active)
            {
                if (GameManager.I != null && GameManager.I.Phase == GamePhase.Win) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
                ApplyGravityOnly(dt);
                if (promptShown) { HUD.HidePrompt(); HUD.SetHoldProgress(-1f); promptShown = false; }
                return;
            }

            Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
            GameRefs.MainCamera = Cam;

            Look();
            Move(dt);
            Breathing(dt);
            Actions();
            Interact(dt);

            HUD.SetNoise(NoiseSystem.LastPlayerNoise01);
            HUD.SetCompass(CompassAngle());
        }

        void Look()
        {
            yaw += Input.GetAxis("Mouse X") * MouseSens;
            pitch = Mathf.Clamp(pitch - Input.GetAxis("Mouse Y") * MouseSens, -70f, 75f);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        }

        void ApplyGravityOnly(float dt)
        {
            if (cc == null || !cc.enabled) return;
            vy = cc.isGrounded ? -2f : vy - 20f * dt;
            cc.Move(new Vector3(0f, vy * dt, 0f));
            GroundSnap();
        }

        void Move(float dt)
        {
            float h = Input.GetAxisRaw("Horizontal"), v = Input.GetAxisRaw("Vertical");
            Vector3 input = new Vector3(h, 0f, v);
            if (input.sqrMagnitude > 1f) input.Normalize();
            Running = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            float speed = Running ? RunSpeed : CrawlSpeed;
            Vector3 vel = transform.TransformDirection(input) * speed;

            vy = cc.isGrounded ? -2f : vy - 20f * dt;
            Vector3 before = transform.position;
            cc.Move((vel + Vector3.up * vy) * dt);
            GroundSnap();

            Vector3 d = transform.position - before; d.y = 0f;
            float moved = d.magnitude;

            // head bob: slow crawl sway / faster crouch-run bounce
            float bobAmp = 0f, bobRoll = 0f;
            if (moved > 0.0005f)
            {
                bobPhase += moved * (Running ? 4.2f : 5.5f);
                bobAmp = Running ? 0.035f : 0.05f;
                bobRoll = Running ? 1.2f : 3.5f;
            }
            float by = Mathf.Sin(bobPhase) * bobAmp, bx = Mathf.Cos(bobPhase * 0.5f) * bobAmp * 0.8f;
            Cam.transform.localPosition = Vector3.Lerp(Cam.transform.localPosition, new Vector3(bx, EyeHeight + by, 0f), 12f * dt);
            Cam.transform.localRotation = Quaternion.Euler(pitch, 0f, Mathf.Sin(bobPhase * 0.5f) * bobRoll);

            // footsteps
            stepAccum += moved;
            float stride = Running ? 0.85f : 0.6f;
            if (stepAccum >= stride)
            {
                stepAccum = 0f;
                Footstep();
            }

            // twigs
            TwigScatter.CheckStep(transform.position);
            if (GameManager.I.Phase == GamePhase.Forest)
            {
                twigSpawnAccum += moved;
                if (twigSpawnAccum > 20f)
                {
                    twigSpawnAccum = 0f;
                    Vector3 fwd = transform.forward;
                    TwigScatter.ScatterAround(transform.position + fwd * 16f, 14, 9f);
                }
            }
        }

        bool OnRoad()
        {
            if (GameRefs.Road == null || GameManager.I.Phase != GamePhase.Forest) return false;
            return Mathf.Abs(GameRefs.Road.SignedLateral(transform.position)) < WorldLayout.RoadHalfWidth;
        }

        void Footstep()
        {
            bool road = OnRoad();
            bool lab = GameManager.I.Phase == GamePhase.Lab;
            float radius = Running ? 12f : 2f;
            if (road) radius *= 2.5f;
            NoiseSystem.Emit(transform.position, radius);
            string id = (road || lab) ? "footstep_asphalt" : "footstep_leaf";
            SFX.Play(id, transform.position, Running ? 0.7f : 0.25f);
        }

        void GroundSnap()
        {
            // safety net: never fall below terrain (outside lab)
            if (GameRefs.Lab != null && GameRefs.Lab.Contains(transform.position)) return;
            Vector3 p = transform.position;
            float g = WorldBuilder.GroundHeight(p.x, p.z);
            if (p.y < g - 0.3f)
            {
                cc.enabled = false; p.y = g + 0.05f; transform.position = p; cc.enabled = true; vy = 0f;
            }
        }

        void Breathing(float dt)
        {
            var ghost = GameRefs.BlindGhost;
            float gd = (ghost != null && ghost.isActiveAndEnabled) ? Vector3.Distance(ghost.transform.position, transform.position) : 999f;
            bool close = gd < 10f;

            gaspLock -= dt;
            bool wantHold = Input.GetKey(KeyCode.Space) && gaspLock <= 0f;
            if (wantHold && !HoldingBreath && breathHeld < BreathHoldMax - 0.5f) HoldingBreath = true;
            if (!Input.GetKey(KeyCode.Space)) HoldingBreath = false;

            if (HoldingBreath)
            {
                breathHeld += dt;
                if (breathHeld >= BreathHoldMax)
                {
                    HoldingBreath = false; gaspLock = 2.5f; breathHeld = BreathHoldMax * 0.5f;
                    SFX.Play("gasp", transform.position, 1f);
                    NoiseSystem.Emit(transform.position, 8f);
                    HUD.ShowSubtitle("*gasp*", 1.2f);
                }
                breathTimer = 0f;
            }
            else
            {
                breathHeld = Mathf.Max(0f, breathHeld - dt * 1.5f);
                if (close)
                {
                    breathTimer += dt;
                    if (breathTimer >= 2f)
                    {
                        breathTimer = 0f;
                        SFX.Play("breath", transform.position, 0.6f);
                        NoiseSystem.Emit(transform.position, 4f);
                    }
                }
                else breathTimer = 0f;
            }
        }

        void Actions()
        {
            if (Input.GetKeyDown(KeyCode.T) && flashlight != null) flashlight.enabled = !flashlight.enabled;

            if (Input.GetKeyDown(KeyCode.G))
            {
                if (Rocks > 0)
                {
                    Rocks--;
                    Vector3 origin = Cam.transform.position + Cam.transform.forward * 0.4f;
                    Vector3 vel = Cam.transform.forward * 13f + Vector3.up * 3f;
                    ThrownRock.Throw(origin, vel, cc);
                    HUD.ShowSubtitle("Rocks left: " + Rocks, 1.2f);
                }
                else HUD.ShowSubtitle("No rocks left.", 1.2f);
            }

            if (Gun != null)
            {
                if (Input.GetMouseButtonDown(0)) Gun.TryFire(new Ray(Cam.transform.position, Cam.transform.forward));
                if (Input.GetKeyDown(KeyCode.R)) Gun.StartReload();
            }
        }

        void Interact(float dt)
        {
            var it = Interactable.FindNearest(transform.position, false);
            if (it == null)
            {
                if (promptShown) { HUD.HidePrompt(); HUD.SetHoldProgress(-1f); promptShown = false; }
                holdTimer = 0f; holdTarget = null;
                return;
            }

            bool usable = it.Usable;
            HUD.ShowPrompt(usable ? it.prompt : (string.IsNullOrEmpty(it.lockedPrompt) ? it.prompt : it.lockedPrompt));
            promptShown = true;

            if (it != holdTarget) { holdTarget = it; holdTimer = 0f; holdNoiseTimer = 0f; }

            if (usable && Input.GetKey(KeyCode.F))
            {
                holdTimer += dt;
                if (it.noisePerSecond > 0f)
                {
                    holdNoiseTimer += dt;
                    if (holdNoiseTimer >= 1f)
                    {
                        holdNoiseTimer = 0f;
                        NoiseSystem.Emit(it.transform.position, it.noisePerSecond);
                    }
                }
                float need = Mathf.Max(0.05f, it.holdSeconds);
                HUD.SetHoldProgress(Mathf.Clamp01(holdTimer / need));
                if (holdTimer >= need)
                {
                    holdTimer = 0f; holdTarget = null;
                    HUD.SetHoldProgress(-1f);
                    it.Complete();
                }
            }
            else
            {
                holdTimer = 0f; holdNoiseTimer = 0f;
                HUD.SetHoldProgress(-1f);
            }
        }

        float CompassAngle()
        {
            if (GameManager.I == null) return float.NaN;
            Vector3 to = GameManager.I.ObjectiveTarget - transform.position; to.y = 0f;
            if (to.sqrMagnitude < 1f) return float.NaN;
            Vector3 fwd = Cam.transform.forward; fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-4f) fwd = transform.forward;
            return Vector3.SignedAngle(fwd, to, Vector3.up);
        }

        void OnDisable()
        {
            if (promptShown) { HUD.HidePrompt(); HUD.SetHoldProgress(-1f); promptShown = false; }
        }
    }
}
