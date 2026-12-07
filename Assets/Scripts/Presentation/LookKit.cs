// OWNER: LOOK agent. Shared "look" helpers: light palette, SRP lens flares, headlight cookies, practical lights,
// camera quality presets (main = TAA + dynamic resolution / DLSS, mirrors/RT = cheap frame-settings override), wet materials.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace DarkRoad
{
    public static class LookKit
    {
        // ---------------------------------------------------------------- palette
        public static readonly Color Moonlight = new Color(0.62f, 0.74f, 1f);
        public static readonly Color Sodium = new Color(1f, 0.55f, 0.2f);       // ~2000 K low/high pressure sodium
        public static readonly Color Halogen = new Color(1f, 0.87f, 0.7f);      // ~3600 K
        public static readonly Color Fluorescent = new Color(0.88f, 1f, 0.95f); // cool, slightly green tubes
        public static readonly Color Emergency = new Color(1f, 0.07f, 0.03f);

        public enum Practical { SodiumLamp, Fluorescent, Emergency, Bulb }

        /// Runtime watcher configures every enabled camera once (see NOTES_Look_Realism.md).
        public static bool AutoConfigureCameras = true;
        /// Runtime watcher gives lights named "Headlight*" the low-beam cookie + volumetric beam once.
        public static bool AutoSetupHeadlights = true;
        /// Azimuth (deg, from +Z towards +X) of the moon inside the NightSky cubemap (kloppenheim_02 puresky).
        /// LookRuntime rotates the HDRI sky so the visible moon sits above the scene's directional (moon) light.
        public static float SkyMoonAzimuth = 125.6f;
        public static bool AutoAlignSky = true;
        /// Runtime watcher adds a lens flare once to every non-directional light whose name contains "Lamp" (street lamps).
        public static bool AutoFlareLamps = true;

        // ---------------------------------------------------------------- textures
        static Texture2D cookie; static bool cookieTried;
        public static Texture2D HeadlightCookie
        {
            get
            {
                if (!cookieTried) { cookieTried = true; cookie = Resources.Load<Texture2D>("Materials/Look_HeadlightCookie"); }
                return cookie;
            }
        }

        // ---------------------------------------------------------------- lens flares
        static LensFlareDataSRP flareData;
        public static LensFlareDataSRP FlareData
        {
            get { if (flareData == null) flareData = BuildFlare(); return flareData; }
        }

        static LensFlareDataElementSRP El(SRPLensFlareType type, float intensity, Color tint, float scale, Vector2 size,
                                          float position, float fallOff, float edge)
        {
            var e = new LensFlareDataElementSRP();
            e.visible = true;
            e.flareType = type;
            e.localIntensity = intensity;
            e.tint = tint;
            e.uniformScale = scale;
            e.sizeXY = size;
            e.position = position;
            e.fallOff = fallOff;
            e.edgeOffset = edge;
            e.modulateByLightColor = true;
            e.blendMode = SRPLensFlareBlendMode.Additive;
            e.preserveAspectRatio = false;
            return e;
        }

        static LensFlareDataSRP BuildFlare()
        {
            var d = ScriptableObject.CreateInstance<LensFlareDataSRP>();
            d.name = "LookFlare";
            d.hideFlags = HideFlags.DontSave;
            var glow = El(SRPLensFlareType.Circle, 0.7f, new Color(1f, 1f, 1f, 0.5f), 7f, Vector2.one, 0f, 0.4f, 1f);
            var core = El(SRPLensFlareType.Circle, 1.2f, new Color(1f, 1f, 1f, 0.5f), 1.2f, Vector2.one, 0f, 0.6f, 1f);
            var streak = El(SRPLensFlareType.Circle, 0.3f, new Color(0.65f, 0.8f, 1f, 0.5f), 22f, new Vector2(1f, 0.03f), 0f, 0.5f, 1f);
            var ghosts = El(SRPLensFlareType.Polygon, 0.035f, new Color(0.7f, 0.85f, 1f, 0.5f), 0.45f, Vector2.one, -0.35f, 0.9f, 0.6f);
            ghosts.allowMultipleElement = true;
            ghosts.count = 3;
            ghosts.lengthSpread = 1.1f;
            ghosts.sideCount = 6;
            ghosts.distribution = SRPLensFlareDistribution.Uniform;
            d.elements = new[] { glow, core, streak, ghosts };
            return d;
        }

        /// Adds (or updates) an SRP lens flare on the light's GameObject. It follows the light's enabled state + intensity
        /// (flickering lamps flicker their flare too). Occlusion-tested against the depth buffer.
        public static LensFlareComponentSRP AddFlare(Light l, float intensity = 1f, float scale = 1f)
        {
            if (l == null) return null;
            LensFlareComponentSRP f = null;
            try
            {
                f = l.GetComponent<LensFlareComponentSRP>();
                if (f == null) f = l.gameObject.AddComponent<LensFlareComponentSRP>();
                f.intensity = intensity;
                f.scale = scale;
                f.useOcclusion = true;
                f.occlusionRadius = 0.12f;
                f.sampleCount = 12;
                f.occlusionOffset = 0.12f;
                f.maxAttenuationDistance = 160f;
                f.maxAttenuationScale = 160f;
                f.attenuationByLightShape = true;
                f.allowOffScreen = false;
                f.lensFlareData = FlareData; // setter registers the flare
                var sync = l.GetComponent<LookFlareSync>();
                if (sync == null) sync = l.gameObject.AddComponent<LookFlareSync>();
                sync.Init(l, f, intensity);
            }
            catch (System.Exception e) { Debug.LogWarning("[LookKit] AddFlare: " + e.Message); }
            return f;
        }

        // ---------------------------------------------------------------- lights
        static HDAdditionalLightData HD(Light l)
        {
            var hd = l.GetComponent<HDAdditionalLightData>();
            if (hd == null) hd = l.gameObject.AddComponent<HDAdditionalLightData>();
            return hd;
        }

        /// Car low-beam: cookie (sharp top cut-off, hot spot), volumetric beam in the fog, 1024 shadow map if it casts shadows.
        public static void SetupHeadlight(Light l, bool flare = false)
        {
            if (l == null) return;
            try
            {
                var hd = HD(l);
                var c = HeadlightCookie;
                if (c != null && l.type == LightType.Spot)
                {
                    hd.SetCookie(c);
                    l.spotAngle = Mathf.Max(l.spotAngle, 72f);
                    l.innerSpotAngle = l.spotAngle * 0.8f;
                }
                hd.affectsVolumetric = true;
                hd.volumetricDimmer = 1.2f;
                if (l.shadows != LightShadows.None)
                {
                    hd.SetShadowResolutionOverride(true);
                    hd.SetShadowResolution(1024);
                }
                if (flare) AddFlare(l, 0.6f, 0.8f);
            }
            catch (System.Exception e) { Debug.LogWarning("[LookKit] SetupHeadlight: " + e.Message); }
        }

        /// Street lamps / tubes / alarms / bare bulbs: colour, volumetric shafts in the fog, optional lens flare.
        public static void SetupPractical(Light l, Practical kind, bool flare = true)
        {
            if (l == null) return;
            try
            {
                var hd = HD(l);
                float vol = 1f, fl = 1f;
                switch (kind)
                {
                    case Practical.SodiumLamp: l.color = Sodium; vol = 1.6f; fl = 1f; break;
                    case Practical.Fluorescent: l.color = Fluorescent; vol = 0.6f; fl = 0.45f; break;
                    case Practical.Emergency: l.color = Emergency; vol = 1.2f; fl = 0.8f; break;
                    default: l.color = Halogen; vol = 1f; fl = 0.7f; break;
                }
                hd.affectsVolumetric = true;
                hd.volumetricDimmer = vol;
                if (flare) AddFlare(l, fl, 1f);
            }
            catch (System.Exception e) { Debug.LogWarning("[LookKit] SetupPractical: " + e.Message); }
        }

        // ---------------------------------------------------------------- cameras
        static HDAdditionalCameraData HD(Camera c)
        {
            var hd = c.GetComponent<HDAdditionalCameraData>();
            if (hd == null) hd = c.gameObject.AddComponent<HDAdditionalCameraData>();
            return hd;
        }

        /// Player/screen camera: TAA (high), dynamic resolution (DLSS when the NVIDIA module is installed, else STP/TAAU), dithering.
        public static void ConfigureMainCamera(Camera c)
        {
            if (c == null) return;
            try
            {
                var hd = HD(c);
                hd.antialiasing = HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing;
                hd.TAAQuality = HDAdditionalCameraData.TAAQualityLevel.High;
                hd.taaSharpenStrength = 0.6f;
                hd.dithering = true;
                hd.allowDynamicResolution = true;
                hd.allowDeepLearningSuperSampling = true;
                hd.deepLearningSuperSamplingUseOptimalSettings = true;
            }
            catch (System.Exception e) { Debug.LogWarning("[LookKit] ConfigureMainCamera: " + e.Message); }
        }

        static readonly FrameSettingsField[] CheapOff =
        {
            FrameSettingsField.Volumetrics, FrameSettingsField.ReprojectionForVolumetrics, FrameSettingsField.SSAO,
            FrameSettingsField.SSR, FrameSettingsField.TransparentSSR, FrameSettingsField.SSGI, FrameSettingsField.ContactShadows,
            FrameSettingsField.ScreenSpaceShadows, FrameSettingsField.Decals, FrameSettingsField.DecalLayers,
            FrameSettingsField.MotionVectors, FrameSettingsField.ObjectMotionVectors, FrameSettingsField.TransparentsWriteMotionVector,
            FrameSettingsField.DepthOfField, FrameSettingsField.MotionBlur, FrameSettingsField.PaniniProjection,
            FrameSettingsField.LensDistortion, FrameSettingsField.ChromaticAberration, FrameSettingsField.FilmGrain,
            FrameSettingsField.Vignette, FrameSettingsField.LensFlareDataDriven, FrameSettingsField.LensFlareScreenSpace,
            FrameSettingsField.SubsurfaceScattering, FrameSettingsField.Transmission, FrameSettingsField.Refraction,
            FrameSettingsField.Distortion, FrameSettingsField.LowResTransparent, FrameSettingsField.VolumetricClouds,
            FrameSettingsField.Water, FrameSettingsField.CustomPass, FrameSettingsField.RayTracing,
            FrameSettingsField.TransparentPrepass, FrameSettingsField.TransparentPostpass, FrameSettingsField.Antialiasing,
            FrameSettingsField.StopNaN, FrameSettingsField.Dithering, FrameSettingsField.PlanarProbe
        };

        /// Cheap preset for mirror / render-texture cameras: frame-settings override that drops every expensive pass,
        /// LOD bias override, no AA, no dynamic resolution. Keeps fog (non-volumetric), bloom, tonemapping, exposure.
        public static void ConfigureCheapCamera(Camera c, float lodBias = 0.4f, bool shadows = false)
        {
            if (c == null) return;
            try
            {
                var hd = HD(c);
                hd.customRenderingSettings = true;
                hd.antialiasing = HDAdditionalCameraData.AntialiasingMode.None;
                hd.allowDynamicResolution = false;
                hd.allowDeepLearningSuperSampling = false;
                hd.dithering = false;
                ref FrameSettings fs = ref hd.renderingPathCustomFrameSettings;
                foreach (var f in CheapOff) Override(hd, ref fs, f, false);
                Override(hd, ref fs, FrameSettingsField.ShadowMaps, shadows);
                fs.lodBiasMode = LODBiasMode.OverrideQualitySettings;
                fs.lodBias = Mathf.Max(0.05f, lodBias);
                hd.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)FrameSettingsField.LODBiasMode] = true;
                hd.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)FrameSettingsField.LODBias] = true;
            }
            catch (System.Exception e) { Debug.LogWarning("[LookKit] ConfigureCheapCamera: " + e.Message); }
        }

        static void Override(HDAdditionalCameraData hd, ref FrameSettings fs, FrameSettingsField f, bool on)
        {
            fs.SetEnabled(f, on);
            hd.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)f] = true;
        }

        /// Forces the dynamic-resolution percentage (50..100) for cameras that allow it. DLSS (optimal settings) overrides this.
        public static void SetRenderScale(float percent)
        {
            float p = Mathf.Clamp(percent, 50f, 100f);
            try { DynamicResolutionHandler.SetDynamicResScaler(() => p, DynamicResScalePolicyType.ReturnsPercentage); }
            catch (System.Exception e) { Debug.LogWarning("[LookKit] SetRenderScale: " + e.Message); }
        }

        // ---------------------------------------------------------------- materials
        static readonly Dictionary<long, Material> wetCache = new Dictionary<long, Material>();

        /// Cached clone that looks wet: darker albedo, much higher smoothness (works with and without a mask map).
        public static Material WetVariant(Material m, float wetness01)
        {
            if (m == null) return null;
            float w = Mathf.Clamp01(wetness01);
            long key = (long)m.GetInstanceID() * 1000 + Mathf.RoundToInt(w * 100f);
            if (wetCache.TryGetValue(key, out var cached) && cached != null) return cached;
            var c = new Material(m) { name = m.name + "_Wet" };
            if (c.HasProperty("_BaseColor"))
            {
                Color b = c.GetColor("_BaseColor");
                float k = 1f - 0.4f * w; b.r *= k; b.g *= k; b.b *= k;
                c.SetColor("_BaseColor", b);
            }
            if (c.HasProperty("_Smoothness")) c.SetFloat("_Smoothness", Mathf.Lerp(c.GetFloat("_Smoothness"), 0.92f, w));
            if (c.HasProperty("_SmoothnessRemapMin")) c.SetFloat("_SmoothnessRemapMin", Mathf.Lerp(c.GetFloat("_SmoothnessRemapMin"), 0.75f, w));
            if (c.HasProperty("_SmoothnessRemapMax")) c.SetFloat("_SmoothnessRemapMax", Mathf.Lerp(c.GetFloat("_SmoothnessRemapMax"), 0.95f, w));
            try { HDMaterial.ValidateMaterial(c); } catch { }
            wetCache[key] = c;
            return c;
        }

        // ---------------------------------------------------------------- runtime watcher
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var go = new GameObject("LookRuntime");
            go.hideFlags = HideFlags.HideInHierarchy;
            Object.DontDestroyOnLoad(go);
            go.AddComponent<LookRuntime>();
        }
    }

    /// Keeps a lens flare in sync with its light (enabled + intensity relative to the value at setup).
    public class LookFlareSync : MonoBehaviour
    {
        Light l; LensFlareComponentSRP f; float baseIntensity, baseFlare;

        public void Init(Light light, LensFlareComponentSRP flare, float flareIntensity)
        {
            l = light; f = flare; baseFlare = flareIntensity;
            baseIntensity = Mathf.Max(0.0001f, light.intensity);
        }

        void LateUpdate()
        {
            if (l == null || f == null) return;
            bool on = l.enabled && l.gameObject.activeInHierarchy && l.intensity > baseIntensity * 0.03f;
            if (f.enabled != on) f.enabled = on;
            if (on) f.intensity = baseFlare * Mathf.Clamp(l.intensity / baseIntensity, 0f, 2f);
        }
    }

    /// Hidden runtime helper: applies LookKit camera presets and headlight setup once per object.
    public class LookRuntime : MonoBehaviour
    {
        readonly HashSet<int> done = new HashSet<int>();
        Camera[] buf = new Camera[16];
        float next;
        bool skyAligned, lampsDone;

        void AlignSky()
        {
            Light moon = null;
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional && l.isActiveAndEnabled) { moon = l; break; }
            if (moon == null) return;
            skyAligned = true;
            try
            {
                var prof = Resources.Load<VolumeProfile>("NightVolumeProfile");
                if (prof != null && prof.TryGet<HDRISky>(out var sky))
                {
                    Vector3 d = -moon.transform.forward;
                    float az = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                    sky.rotation.value = Mathf.Repeat(LookKit.SkyMoonAzimuth - az, 360f);
                    Debug.Log("[Look] sky rotation " + sky.rotation.value.ToString("F1") + " (moon az " + az.ToString("F1") + ")");
                }
            }
            catch (System.Exception e) { Debug.LogWarning("[Look] AlignSky: " + e.Message); }
        }

        void Update()
        {
            if (Time.unscaledTime < next) return;
            next = Time.unscaledTime + 0.25f;
            if (LookKit.AutoAlignSky && !skyAligned) AlignSky();
            if (LookKit.AutoConfigureCameras)
            {
                if (buf.Length < Camera.allCamerasCount) buf = new Camera[Camera.allCamerasCount + 8];
                int n = Camera.GetAllCameras(buf);
                for (int i = 0; i < n; i++)
                {
                    var c = buf[i];
                    if (c == null || !done.Add(c.GetInstanceID())) continue;
                    if (c.targetTexture == null) LookKit.ConfigureMainCamera(c);
                    else
                    {
                        var hd = c.GetComponent<HDAdditionalCameraData>();
                        if (hd == null || !hd.customRenderingSettings) LookKit.ConfigureCheapCamera(c);
                    }
                }
            }
            if (LookKit.AutoSetupHeadlights && GameRefs.Car != null && done.Add(GameRefs.Car.GetInstanceID()))
            {
                foreach (var l in GameRefs.Car.GetComponentsInChildren<Light>(true))
                    if (l.type == LightType.Spot && l.name.StartsWith("Headlight") && l.cookie == null) LookKit.SetupHeadlight(l);
            }
            if (LookKit.AutoFlareLamps && !lampsDone && Time.timeSinceLevelLoad > 0.5f)
            {
                lampsDone = true;
                foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                {
                    if (l.type == LightType.Directional || l.name.IndexOf("Lamp", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (l.GetComponent<LensFlareComponentSRP>() != null) continue;
                    if (GameRefs.Car != null && l.transform.IsChildOf(GameRefs.Car.transform)) continue;
                    LookKit.AddFlare(l, 0.8f, 1f);
                }
            }
        }
    }
}
