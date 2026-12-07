// OWNER: Vehicle agent. Rear-view + 2 side mirrors: low-res cameras -> RenderTextures -> horizontally flipped unlit quads.
// Cheap: small RTs, a custom FrameSettings override (no volumetrics/SSR/SSAO/SSGI/contact shadows/motion vectors/decals,
// post effects off except exposure+tonemapping), side mirrors render on alternate frames, short far clip.
// Also drives the cosmetic car bits each frame (tach needle, brake lights, high beam on H) — see LateUpdate.
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace DarkRoad
{
    public class Mirrors : MonoBehaviour
    {
        public enum Slot { Rear = 0, Left = 1, Right = 2 }
        public Camera[] Cams = new Camera[3];
        public Transform[] Quads = new Transform[3];
        public RenderTexture[] Textures = new RenderTexture[3];
        public float brightness = 1f; // tune if HDRP Unlit looks too bright/dark under the night exposure
        /// Render the two side mirrors on alternate frames (halves their cost).
        public bool alternateSides = true;
        /// High beam state (toggle with H while driving).
        public bool HighBeam;
        int[] crackCount = new int[3];
        bool camsOn = true;
        CarController car;
        float tachRpm = 800f, brake;
        Texture lowBeamCookie; bool cookieRead;

        static readonly Vector3 DriverHead = new Vector3(-0.38f, 1.22f, -0.05f);

        public void Build(Transform car)
        {
            Material frame = Mats.Get("Rubber");
            // rear-view: top-centre of windshield
            Make(Slot.Rear, car, frame, new Vector3(0.02f, 1.37f, 0.5f), new Vector2(0.27f, 0.085f), 384, 128,
                 new Vector3(0, 1.15f, -2.45f), new Vector3(2f, 180f, 0), 26f, false);
            // side mirrors: just outside the A-pillar bases
            Make(Slot.Left, car, frame, new Vector3(-0.98f, 1.03f, 0.85f), new Vector2(0.2f, 0.14f), 200, 144,
                 new Vector3(-1.0f, 1.05f, 0.8f), new Vector3(3f, 193f, 0), 30f, true);
            Make(Slot.Right, car, frame, new Vector3(0.97f, 1.03f, 1.12f), new Vector2(0.2f, 0.14f), 200, 144,
                 new Vector3(1.0f, 1.05f, 1.05f), new Vector3(3f, 167f, 0), 30f, true);
        }

        static void Off(HDAdditionalCameraData hd, FrameSettingsField f)
        {
            hd.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)f] = true;
            hd.renderingPathCustomFrameSettings.SetEnabled(f, false);
        }

        static void CheapFrameSettings(HDAdditionalCameraData hd)
        {
            hd.customRenderingSettings = true;
            Off(hd, FrameSettingsField.Volumetrics);
            Off(hd, FrameSettingsField.ReprojectionForVolumetrics);
            Off(hd, FrameSettingsField.VolumetricClouds);
            Off(hd, FrameSettingsField.SSR);
            Off(hd, FrameSettingsField.TransparentSSR);
            Off(hd, FrameSettingsField.SSAO);
            Off(hd, FrameSettingsField.SSGI);
            Off(hd, FrameSettingsField.ContactShadows);
            Off(hd, FrameSettingsField.ScreenSpaceShadows);
            Off(hd, FrameSettingsField.MotionVectors);
            Off(hd, FrameSettingsField.ObjectMotionVectors);
            Off(hd, FrameSettingsField.TransparentsWriteMotionVector);
            Off(hd, FrameSettingsField.Decals);
            Off(hd, FrameSettingsField.Refraction);
            Off(hd, FrameSettingsField.Distortion);
            Off(hd, FrameSettingsField.SubsurfaceScattering);
            Off(hd, FrameSettingsField.LowResTransparent);
            Off(hd, FrameSettingsField.CustomPass);
            Off(hd, FrameSettingsField.Water);
            // post: keep the pipeline's exposure + tonemapping so the mirror matches the main view; kill the costly effects
            Off(hd, FrameSettingsField.Bloom);
            Off(hd, FrameSettingsField.DepthOfField);
            Off(hd, FrameSettingsField.MotionBlur);
            Off(hd, FrameSettingsField.ChromaticAberration);
            Off(hd, FrameSettingsField.FilmGrain);
            Off(hd, FrameSettingsField.Vignette);
            Off(hd, FrameSettingsField.LensDistortion);
            Off(hd, FrameSettingsField.PaniniProjection);
            Off(hd, FrameSettingsField.LensFlareDataDriven);
            Off(hd, FrameSettingsField.LensFlareScreenSpace);
            Off(hd, FrameSettingsField.Dithering);
            Off(hd, FrameSettingsField.CustomPostProcess);
            hd.antialiasing = HDAdditionalCameraData.AntialiasingMode.None;
            hd.allowDynamicResolution = false;
        }

        void Make(Slot slot, Transform car, Material frameMat, Vector3 quadPos, Vector2 size, int w, int h,
                  Vector3 camPos, Vector3 camEuler, float fov, bool housing)
        {
            int i = (int)slot;
            var rt = new RenderTexture(w, h, 24) { name = "Mirror_" + slot, antiAliasing = 1 };
            rt.Create();
            Textures[i] = rt;

            var camGo = new GameObject("MirrorCam_" + slot);
            camGo.transform.SetParent(car, false);
            camGo.transform.localPosition = camPos;
            camGo.transform.localRotation = Quaternion.Euler(camEuler);
            var cam = camGo.AddComponent<Camera>();
            var hd = camGo.GetComponent<HDAdditionalCameraData>();
            if (hd == null) hd = camGo.AddComponent<HDAdditionalCameraData>();
            try { LookKit.ConfigureCheapCamera(cam, 0.4f, false); } catch (System.Exception e) { Debug.LogWarning("[Mirrors] LookKit: " + e.Message); }
            try { CheapFrameSettings(hd); } catch (System.Exception e) { Debug.LogWarning("[Mirrors] frame settings: " + e.Message); }
            cam.targetTexture = rt;
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 120f;
            cam.depth = -10;
            cam.useOcclusionCulling = true;
            Cams[i] = cam;

            // quad facing the driver's head
            var holder = new GameObject("Mirror_" + slot).transform;
            holder.SetParent(car, false);
            holder.localPosition = quadPos;
            Vector3 toMirror = quadPos - DriverHead;
            holder.localRotation = Quaternion.LookRotation(toMirror.normalized, Vector3.up);
            var mat = new Material(Shader.Find("HDRP/Unlit"));
            mat.SetTexture("_UnlitColorMap", rt);
            mat.SetTextureScale("_UnlitColorMap", new Vector2(-1f, 1f));
            mat.SetTextureOffset("_UnlitColorMap", new Vector2(1f, 0f));
            mat.SetColor("_UnlitColor", Color.white * brightness);
            var q = CarBuild.Prim(PrimitiveType.Quad, holder, "Glass", Vector3.zero, new Vector3(size.x, size.y, 1f), mat);
            q.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Quads[i] = q.transform;
            // the detailed car model already contains housings/stalks/frames at these exact poses
            if (CarBuild.ModelLoaded) return;
            CarBuild.Box(holder, "Frame", new Vector3(0, 0, 0.012f), new Vector3(size.x + 0.025f, size.y + 0.025f, 0.02f), frameMat);
            if (housing) CarBuild.Box(holder, "Housing", new Vector3(0, 0, 0.05f), new Vector3(size.x + 0.02f, size.y + 0.02f, 0.07f), Mats.Get("CarPaint"));
            else CarBuild.Box(holder, "Stem", new Vector3(0, 0.07f, 0.03f), new Vector3(0.02f, 0.08f, 0.02f), frameMat);
        }

        public void SetCamerasEnabled(bool on)
        {
            camsOn = on;
            foreach (var c in Cams) if (c) c.enabled = on;
        }

        /// Adds a crack star to a mirror glass (called by CarDamage).
        public void Crack(Slot slot)
        {
            int i = (int)slot;
            if (Quads[i] == null || crackCount[i] >= 3) return;
            crackCount[i]++;
            // quad local space is unit-sized (scaled), so put cracks on the holder instead
            Transform holder = Quads[i].parent;
            Vector3 s = Quads[i].localScale;
            CarBuild.AddCrack(holder, new Vector2(Random.Range(-0.3f, 0.3f) * s.x, Random.Range(-0.3f, 0.3f) * s.y), s.y * 0.7f, 6, -0.003f);
        }

        void LateUpdate()
        {
            // side mirrors on alternate frames
            if (camsOn && alternateSides && Cams[1] && Cams[2])
            {
                bool even = (Time.frameCount & 1) == 0;
                Cams[1].enabled = even;
                Cams[2].enabled = !even;
            }

            if (car == null) car = GetComponent<CarController>();
            if (car == null || car.Parts == null) return;
            var p = car.Parts;
            float dt = Time.deltaTime;
            bool running = car.EngineOn && !car.Killed;

            // tachometer: idle 800, simple 4-gear model from speed, throttle blips
            if (p.tachNeedle)
            {
                float target = 0f;
                if (running)
                {
                    float spd01 = Mathf.Clamp01(car.SpeedKmh / Mathf.Max(1f, car.topSpeedKmh));
                    float gearPhase = Mathf.Repeat(spd01 * 4f, 1f);
                    target = car.SpeedKmh < 3f ? 800f + Mathf.Max(0f, car.Throttle) * 2200f : 1500f + gearPhase * 4200f + Mathf.Max(0f, car.Throttle) * 500f;
                    target += (Mathf.PerlinNoise(Time.time * 7f, 0.4f) - 0.5f) * 60f;
                }
                tachRpm = Mathf.Lerp(tachRpm, target, 1f - Mathf.Exp(-dt * (running ? 8f : 2.5f)));
                p.tachNeedle.localRotation = CarBuild.ClusterRot * Quaternion.Euler(0, 0, 120f - Mathf.Clamp(tachRpm, 0f, 8000f) / 8000f * 240f);
            }

            // brake lights: braking while rolling forward (or holding brake at a stop with the engine on)
            float fwd = car.Body ? Vector3.Dot(car.Body.linearVelocity, transform.forward) : 0f;
            bool braking = running && car.Throttle < -0.1f && fwd > -0.3f;
            brake = Mathf.MoveTowards(brake, braking ? 1f : 0f, dt * 12f);
            if (!car.Killed && p.tailRenderers != null && p.tailMat != null && p.brakeMat != null)
            {
                var want = brake > 0.5f ? p.brakeMat : p.tailMat;
                foreach (var r in p.tailRenderers) if (r && r.sharedMaterial != want) r.sharedMaterial = want;
            }
            if (p.brakeLights != null)
                foreach (var l in p.brakeLights) if (l) l.enabled = brake > 0.5f && !car.Killed;
            if (p.gaugeGlow) p.gaugeGlow.enabled = running;

            // high beam (H): narrower, longer, brighter; CarController rewrites intensity every frame while running
            bool driving = GameManager.I != null && GameManager.I.Phase == GamePhase.Driving && car.InputEnabled;
            if (driving && Input.GetKeyDown(KeyCode.H)) HighBeam = !HighBeam;
            if (p.headlights != null && CarBuild.ModelLoaded)
            {
                if (!cookieRead && p.headlights.Length > 0 && p.headlights[0]) { lowBeamCookie = p.headlights[0].cookie; cookieRead = true; }
                foreach (var l in p.headlights)
                {
                    if (!l) continue;
                    var wantCookie = HighBeam ? null : lowBeamCookie;
                    if (l.cookie != wantCookie) l.cookie = wantCookie;
                    l.spotAngle = HighBeam ? 48f : 64f;
                    l.innerSpotAngle = l.spotAngle * 0.6f;
                    l.range = HighBeam ? 150f : 90f;
                    if (running && HighBeam) l.intensity *= 2.6f;
                }
            }
        }

        void OnDestroy()
        {
            foreach (var t in Textures) if (t) t.Release();
        }
    }
}
