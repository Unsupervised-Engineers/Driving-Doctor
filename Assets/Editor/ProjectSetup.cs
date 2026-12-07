// OWNER: LOOK agent (was Presentation). Batch-mode project setup: HDRP asset (quality, volumetrics, SSR, SSAO, contact shadows,
// lens flares, dynamic resolution / DLSS), texture import, shared PBR material library (Resources/Materials), moonlit HDRI sky,
// night volume profile (fog, exposure, grade, bloom + lens dirt, grain...), Main scene, Windows build.
// Entry points (keep): Run() [called last by SetupAll, exits in batchmode] and BuildWindows() [tools/unity.sh build].
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Rendering.HighDefinition;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace DarkRoad.EditorTools
{
    public static class ProjectSetup
    {
        const string TexDir = "Assets/Art/Textures";       // lead's 2k Poly Haven set (diff / nor_gl / arm)
        const string LookTex = "Assets/Art/Look/Tex";      // LOOK set (diff / nor_gl / HDRP mask) + custom maps
        const string MatDir = "Assets/Resources/Materials";
        const string HdrpAssetPath = "Assets/Settings/DarkRoadHDRP.asset";
        const string ScenePath = "Assets/Scenes/Main.unity";
        const string CookiePath = "Assets/Resources/Materials/Look_HeadlightCookie.png";

        [MenuItem("DarkRoad/Run Project Setup")]
        public static void Run()
        {
            Step("folders", EnsureFolders);
            Step("player settings", PlayerSetup);
            Step("hdrp asset", HdrpSetup);
            Step("textures", ImportTextures);
            Step("materials", BuildMaterials);
            Step("hdri", () => ImportHdri());
            Step("volume profile", BuildVolumeProfile);
            Step("scene", BuildScene);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Setup] done");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        static void Step(string name, Action a)
        {
            try { a(); Debug.Log("[Setup] " + name + " ok"); }
            catch (Exception e) { Debug.LogError("[Setup] " + name + " FAILED: " + e); }
        }

        static void Try(string what, Action a)
        {
            try { a(); } catch (Exception e) { Debug.LogWarning("[Setup] " + what + ": " + e.Message); }
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        static void EnsureFolders()
        {
            EnsureFolder("Assets/Settings");
            EnsureFolder("Assets/Resources");
            EnsureFolder(MatDir);
            EnsureFolder("Assets/Scenes");
        }

        // ------------------------------------------------------------------ player
        static void PlayerSetup()
        {
            PlayerSettings.colorSpace = ColorSpace.Linear;
            try
            {
                var objs = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
                if (objs != null && objs.Length > 0)
                {
                    var so = new SerializedObject(objs[0]);
                    var p = so.FindProperty("activeInputHandler");
                    if (p != null) { p.intValue = 2; so.ApplyModifiedPropertiesWithoutUndo(); }
                    else Debug.LogWarning("[Setup] activeInputHandler property not found");
                }
            }
            catch (Exception e) { Debug.LogWarning("[Setup] activeInputHandler: " + e.Message); }
            try { PlayerSettings.companyName = "DarkRoad"; PlayerSettings.productName = "Dark Road"; } catch { }
            try { PlayerSettings.defaultIsNativeResolution = true; PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow; } catch { }
            // any display: 1080p / 1440p (2K) / 4K / ultrawide; resizable window, Alt+Enter + F11 (DisplayOptions.cs) switch modes
            try { PlayerSettings.resizableWindow = true; PlayerSettings.allowFullscreenSwitch = true; PlayerSettings.visibleInBackground = true; } catch { }
            try { PlayerSettings.defaultScreenWidth = 2560; PlayerSettings.defaultScreenHeight = 1440; } catch { } // windowed fallback size
            try { PlayerSettings.runInBackground = true; } catch { }
        }

        // ------------------------------------------------------------------ HDRP
        static void HdrpSetup()
        {
            var asset = AssetDatabase.LoadAssetAtPath<HDRenderPipelineAsset>(HdrpAssetPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<HDRenderPipelineAsset>();
                asset.name = "DarkRoadHDRP";
                AssetDatabase.CreateAsset(asset, HdrpAssetPath);
            }

            Try("rp features", () =>
            {
                var s = asset.currentPlatformRenderPipelineSettings;
                s.supportVolumetrics = true;
                s.supportSSAO = true;
                s.supportSSR = true;                 // wet asphalt reflections of lamps / headlights
                s.supportSSRTransparent = false;
                s.supportSSGI = false;
                s.supportMotionVectors = true;       // TAA / motion blur / STP / DLSS
                s.supportDecals = true;              // puddles, tyre marks, cracks (ROADSIDE)
                s.supportDecalLayers = false;
                s.supportDataDrivenLensFlare = true; // LookKit.AddFlare
                s.supportScreenSpaceLensFlare = false;
                s.supportShadowMask = false;
                s.supportVolumetricClouds = false;
                s.supportWater = false;
                s.supportRayTracing = false;
                s.supportTerrainHole = true;
                s.colorBufferFormat = RenderPipelineSettings.ColorBufferFormat.R11G11B10;
                asset.currentPlatformRenderPipelineSettings = s;
            });

            Try("light loop", () =>
            {
                var s = asset.currentPlatformRenderPipelineSettings;
                s.lightLoopSettings.cookieAtlasSize = CookieAtlasResolution.CookieResolution2048;
                s.lightLoopSettings.maxPunctualLightsOnScreen = Mathf.Max(s.lightLoopSettings.maxPunctualLightsOnScreen, 128);
                s.lightLoopSettings.maxDecalsOnScreen = Mathf.Max(s.lightLoopSettings.maxDecalsOnScreen, 512);
                asset.currentPlatformRenderPipelineSettings = s;
            });

            Try("shadows", () =>
            {
                var s = asset.currentPlatformRenderPipelineSettings;
                s.hdShadowInitParams.punctualLightShadowAtlas.shadowAtlasResolution = 4096;
                s.hdShadowInitParams.maxShadowRequests = Mathf.Max(s.hdShadowInitParams.maxShadowRequests, 64);
                s.hdShadowInitParams.maxDirectionalShadowMapResolution = 2048;
                s.hdShadowInitParams.maxPunctualShadowMapResolution = 2048;
                asset.currentPlatformRenderPipelineSettings = s;
            });

            Try("dynamic resolution", () =>
            {
                var s = asset.currentPlatformRenderPipelineSettings;
                var d = s.dynamicResolutionSettings;
                d.enabled = true;
                d.dynResType = DynamicResolutionType.Hardware;      // falls back to software where unsupported
                d.upsampleFilter = DynamicResUpscaleFilter.TAAU;
                d.useMipBias = true;
                d.forceResolution = true;
                d.forcedPercentage = 77f;                           // STP/TAAU "quality" (DLSS optimal settings override)
                d.minPercentage = 60f;
                d.maxPercentage = 100f;
                d.enableDLSS = true;                                // needs com.unity.modules.nvidia; otherwise STP is used
                d.DLSSUseOptimalSettings = true;
                d.DLSSPerfQualitySetting = 1;                       // Balanced
                d.DLSSSharpness = 0.5f;
                d.advancedUpscalerNames = new List<string> { "DLSS", "STP" };
                s.dynamicResolutionSettings = d;
                asset.currentPlatformRenderPipelineSettings = s;
            });

            Try("contact shadows", () =>
            {
                var so = new SerializedObject(asset);
                var vals = so.FindProperty("m_RenderPipelineSettings.lightSettings.useContactShadow.m_Values");
                if (vals != null && vals.isArray)
                    for (int i = 0; i < vals.arraySize; i++) vals.GetArrayElementAtIndex(i).boolValue = true;
                so.ApplyModifiedPropertiesWithoutUndo();
            });

            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();

            GraphicsSettings.defaultRenderPipeline = asset;
            int cur = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = asset;
                QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
                QualitySettings.vSyncCount = 0;
            }
            QualitySettings.SetQualityLevel(cur, false);
            try
            {
                var qs = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset");
                if (qs != null && qs.Length > 0) EditorUtility.SetDirty(qs[0]);
                var gs = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
                if (gs != null && gs.Length > 0) EditorUtility.SetDirty(gs[0]);
            }
            catch { }

            // make sure HDRP global settings exist (internal API -> reflection)
            try
            {
                var t = typeof(HDRenderPipelineAsset).Assembly.GetType("UnityEngine.Rendering.HighDefinition.HDRenderPipelineGlobalSettings");
                var m = t == null ? null : t.GetMethod("Ensure", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
                if (m != null)
                {
                    var ps = m.GetParameters();
                    m.Invoke(null, ps.Length == 1 ? new object[] { true } : new object[ps.Length]);
                }
            }
            catch (Exception e) { Debug.LogWarning("[Setup] global settings ensure: " + e.Message); }
            AssetDatabase.SaveAssets();
        }

        // ------------------------------------------------------------------ textures
        static void ImportTextures()
        {
            if (Directory.Exists(TexDir))
                foreach (var f in Directory.GetFiles(TexDir, "*.jpg")) ConfigureTexture(f.Replace('\\', '/'));
            if (Directory.Exists(LookTex))
                foreach (var f in Directory.GetFiles(LookTex))
                {
                    if (f.EndsWith(".meta")) continue;
                    ConfigureTexture(f.Replace('\\', '/'));
                }
            // headlight cookie
            var imp = AssetImporter.GetAtPath(CookiePath) as TextureImporter;
            if (imp != null)
            {
                imp.textureType = TextureImporterType.Default;
                imp.sRGBTexture = true;
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.mipmapEnabled = true;
                imp.maxTextureSize = 512;
                imp.textureCompression = TextureImporterCompression.Uncompressed;
                imp.SaveAndReimport();
            }
        }

        static void ConfigureTexture(string path)
        {
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) return;
            string n = Path.GetFileNameWithoutExtension(path);
            bool changed = false;
            bool normal = n.Contains("_nor_gl") || n.EndsWith("_nor");
            bool linear = n.Contains("_arm") || n.EndsWith("_mask");
            bool ui = n.StartsWith("gauge_") || n.StartsWith("lens_dirt") || n.StartsWith("windshield_dirt");
            if (normal && imp.textureType != TextureImporterType.NormalMap) { imp.textureType = TextureImporterType.NormalMap; changed = true; }
            if (!normal && imp.textureType != TextureImporterType.Default) { imp.textureType = TextureImporterType.Default; changed = true; }
            if (linear && imp.sRGBTexture) { imp.sRGBTexture = false; changed = true; }
            int max = ui ? 1024 : 2048;
            if (imp.maxTextureSize != max) { imp.maxTextureSize = max; changed = true; }
            if (imp.anisoLevel != 8) { imp.anisoLevel = 8; changed = true; }
            if (!imp.mipmapEnabled) { imp.mipmapEnabled = true; changed = true; }
            if (ui && imp.wrapMode != TextureWrapMode.Clamp) { imp.wrapMode = TextureWrapMode.Clamp; changed = true; }
            if (n.StartsWith("windshield_dirt") || n.StartsWith("gauge_"))
            {
                if (!imp.alphaIsTransparency) { imp.alphaIsTransparency = true; changed = true; }
            }
            if (changed) imp.SaveAndReimport();
        }

        struct PbrSet { public Texture2D diff, nor, mask; }

        /// Prefers Art/Look/Tex (<id>_diff.jpg, <id>_nor_gl.jpg, <id>_mask.png), falls back to Art/Textures (<id>_diff_2k.jpg ...).
        static PbrSet Pbr(string id)
        {
            var s = new PbrSet
            {
                diff = AssetDatabase.LoadAssetAtPath<Texture2D>($"{LookTex}/{id}_diff.jpg"),
                nor = AssetDatabase.LoadAssetAtPath<Texture2D>($"{LookTex}/{id}_nor_gl.jpg"),
                mask = AssetDatabase.LoadAssetAtPath<Texture2D>($"{LookTex}/{id}_mask.png")
            };
            if (s.diff == null) s.diff = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{id}_diff_2k.jpg");
            if (s.nor == null) s.nor = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{id}_nor_gl_2k.jpg");
            return s;
        }

        static Texture2D LookTexture(string file) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{LookTex}/{file}");

        // ------------------------------------------------------------------ materials
        static Shader LitShader()
        {
            var sh = Shader.Find("HDRP/Lit");
            if (sh == null) throw new Exception("HDRP/Lit shader not found");
            return sh;
        }

        static Material SaveMat(string name, Action<Material> setup)
        {
            string path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool isNew = m == null;
            if (isNew) m = new Material(LitShader());
            else m.shader = LitShader();
            m.name = name;
            // reset the bits a previous setup may have left
            ResetLit(m);
            try { setup(m); } catch (Exception e) { Debug.LogWarning("[Setup] mat " + name + ": " + e.Message); }
            m.enableInstancing = true;
            try { HDShaderUtils.ResetMaterialKeywords(m); } catch (Exception e) { Debug.LogWarning("[Setup] reset keywords " + name + ": " + e.Message); }
            if (isNew) AssetDatabase.CreateAsset(m, path);
            EditorUtility.SetDirty(m);
            return m;
        }

        static void ResetLit(Material m)
        {
            m.SetTexture("_BaseColorMap", null);
            m.SetTexture("_NormalMap", null);
            m.SetTexture("_MaskMap", null);
            m.SetTexture("_EmissiveColorMap", null);
            m.DisableKeyword("_NORMALMAP"); m.DisableKeyword("_MASKMAP"); m.DisableKeyword("_EMISSIVE_COLOR_MAP");
            m.SetColor("_EmissiveColor", Color.black);
            m.SetFloat("_SurfaceType", 0f);
            m.SetFloat("_DoubleSidedEnable", 0f);
            m.SetFloat("_AlphaCutoffEnable", 0f);
            m.SetFloat("_CoatMask", 0f);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_MetallicRemapMin", 0f); m.SetFloat("_MetallicRemapMax", 1f);
            m.SetFloat("_SmoothnessRemapMin", 0f); m.SetFloat("_SmoothnessRemapMax", 1f);
            m.SetFloat("_AORemapMin", 0f); m.SetFloat("_AORemapMax", 1f);
            m.SetFloat("_NormalScale", 1f);
            m.SetTextureScale("_BaseColorMap", Vector2.one);
            m.SetTextureOffset("_BaseColorMap", Vector2.zero);
            m.renderQueue = -1;
        }

        static void ApplyPbr(Material m, PbrSet t, Vector2 tiling, Color tint, Vector2 smoothRemap, float normalScale = 1f, float aoMin = 0f)
        {
            m.SetColor("_BaseColor", tint);
            if (t.diff != null) m.SetTexture("_BaseColorMap", t.diff);
            if (t.nor != null)
            {
                m.SetTexture("_NormalMap", t.nor);
                m.SetFloat("_NormalScale", normalScale);
                m.EnableKeyword("_NORMALMAP");
                m.EnableKeyword("_NORMALMAP_TANGENT_SPACE");
            }
            if (t.mask != null)
            {
                m.SetTexture("_MaskMap", t.mask);
                m.EnableKeyword("_MASKMAP");
                m.SetFloat("_SmoothnessRemapMin", smoothRemap.x);
                m.SetFloat("_SmoothnessRemapMax", smoothRemap.y);
                m.SetFloat("_AORemapMin", aoMin);
                m.SetFloat("_AORemapMax", 1f);
                m.SetFloat("_MetallicRemapMin", 0f);
                m.SetFloat("_MetallicRemapMax", 1f);
            }
            else m.SetFloat("_Smoothness", (smoothRemap.x + smoothRemap.y) * 0.5f);
            m.SetFloat("_Metallic", 0f);
            m.SetTextureScale("_BaseColorMap", tiling);
            m.mainTextureScale = tiling;
        }

        static void Textured(string name, string id, Vector2 tiling, Color tint, Vector2 smoothRemap, float normalScale = 1f, string altId = null)
        {
            SaveMat(name, m =>
            {
                var t = Pbr(id);
                if (t.diff == null && altId != null) t = Pbr(altId);
                ApplyPbr(m, t, tiling, tint, smoothRemap, normalScale);
            });
        }

        static void Plain(string name, Color c, float smooth, float metallic = 0f)
        {
            SaveMat(name, m =>
            {
                m.SetColor("_BaseColor", c);
                m.SetFloat("_Smoothness", smooth);
                m.SetFloat("_Metallic", metallic);
            });
        }

        static void EmissiveMat(string name, Color baseC, Color emis, float intensity)
        {
            SaveMat(name, m =>
            {
                m.SetColor("_BaseColor", baseC);
                m.SetFloat("_Smoothness", 0.4f);
                m.SetFloat("_UseEmissiveIntensity", 0f);
                m.SetColor("_EmissiveColorLDR", emis);
                m.SetFloat("_EmissiveIntensity", intensity);
                Color e = emis.linear * intensity; e.a = 1f;
                m.SetColor("_EmissiveColor", e);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            });
        }

        static void Transparent(Material m, Color c, float smooth, bool doubleSided = true)
        {
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_SurfaceType", 1f);       // transparent
            m.SetFloat("_BlendMode", 0f);         // alpha
            m.SetFloat("_EnableBlendModePreserveSpecularLighting", 1f);
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_TransparentZWrite", 0f);
            m.SetFloat("_DoubleSidedEnable", doubleSided ? 1f : 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
        }

        static void Gauge(string name, string file, Color glow, float nits)
        {
            SaveMat(name, m =>
            {
                var tex = LookTexture(file);
                m.SetColor("_BaseColor", Color.white);
                if (tex != null) { m.SetTexture("_BaseColorMap", tex); m.SetTexture("_EmissiveColorMap", tex); m.EnableKeyword("_EMISSIVE_COLOR_MAP"); }
                m.SetFloat("_Smoothness", 0.75f);
                m.SetFloat("_UseEmissiveIntensity", 0f);
                Color e = glow.linear * nits; e.a = 1f;
                m.SetColor("_EmissiveColor", e);
                m.SetColor("_EmissiveColorLDR", glow);
                m.SetFloat("_EmissiveIntensity", nits);
            });
        }

        static void BuildMaterials()
        {
            Vector2 one = Vector2.one;
            // ---- world (contract names). Night = damp: smoothness remapped up a little everywhere outdoors.
            Textured("Road", "asphalt_02", one, new Color(0.62f, 0.62f, 0.64f), new Vector2(0.38f, 0.82f), 0.9f);   // wet asphalt (SSR)
            Textured("WetAsphalt", "asphalt_02", one, new Color(0.45f, 0.45f, 0.47f), new Vector2(0.72f, 0.95f), 0.6f);
            Textured("ForestGround", "forest_leaves_02", one, new Color(0.8f, 0.8f, 0.75f), new Vector2(0.05f, 0.5f), 1f, "brown_mud_leaves_01");
            Textured("Bark", "pine_bark", new Vector2(1f, 2f), Color.white, new Vector2(0.05f, 0.4f));
            Textured("Concrete", "concrete_wall_008", new Vector2(2f, 2f), Color.white, new Vector2(0.05f, 0.45f));
            Textured("LabFloor", "concrete_floor_worn_001", new Vector2(3f, 3f), Color.white, new Vector2(0.3f, 0.75f));
            Textured("HouseWall", "plastered_wall", new Vector2(2f, 2f), Color.white, new Vector2(0f, 0.35f));
            Textured("GarageDoor", "rusty_metal_shutter", one, Color.white, new Vector2(0.1f, 0.6f));
            Textured("Gravel", "gravel_road", new Vector2(2f, 2f), Color.white, new Vector2(0.05f, 0.45f));
            Textured("RustyMetal", "rusty_metal_02", one, Color.white, new Vector2(0.1f, 0.65f));
            Textured("LabWall", "concrete_wall_008", new Vector2(3f, 1f), new Color(0.8f, 0.82f, 0.85f), new Vector2(0.1f, 0.5f));

            Plain("PineNeedles", new Color(0.05f, 0.11f, 0.06f), 0.15f);
            Plain("Twig", new Color(0.75f, 0.7f, 0.6f), 0.1f);
            Plain("Rock", new Color(0.35f, 0.35f, 0.34f), 0.3f);
            Plain("Wood", new Color(0.35f, 0.24f, 0.15f), 0.25f);
            Plain("_LitTemplate", Color.grey, 0.3f);

            // ---- vehicle / props quality library
            SaveMat("CarPaint", m =>
            {   // dark gun-metal blue metallic base + clear coat (sharp second specular lobe like real automotive paint)
                m.SetColor("_BaseColor", new Color(0.09f, 0.12f, 0.17f));
                m.SetFloat("_Metallic", 0.55f);
                m.SetFloat("_Smoothness", 0.55f);
                m.SetFloat("_CoatMask", 1f);
            });
            Plain("Chrome", new Color(0.9f, 0.9f, 0.92f), 0.94f, 1f);
            Plain("BrushedMetal", new Color(0.62f, 0.62f, 0.64f), 0.62f, 1f);
            Plain("BlackPlastic", new Color(0.035f, 0.035f, 0.038f), 0.35f);
            Plain("Rubber", new Color(0.03f, 0.03f, 0.03f), 0.22f);
            SaveMat("Tire", m =>
            {
                m.SetColor("_BaseColor", new Color(0.028f, 0.028f, 0.03f));
                m.SetFloat("_Smoothness", 0.25f);
                var n = LookTexture("tire_tread_nor.png");
                if (n != null) { m.SetTexture("_NormalMap", n); m.SetFloat("_NormalScale", 1.2f); m.EnableKeyword("_NORMALMAP"); m.EnableKeyword("_NORMALMAP_TANGENT_SPACE"); }
                m.SetTextureScale("_BaseColorMap", new Vector2(6f, 1f));
            });
            SaveMat("Dashboard", m => ApplyPbr(m, Pbr("fabric_leather_01"), new Vector2(3f, 3f), new Color(0.16f, 0.16f, 0.17f), new Vector2(0.15f, 0.45f), 0.7f));
            SaveMat("Leather", m => ApplyPbr(m, Pbr("brown_leather"), new Vector2(2f, 2f), new Color(0.55f, 0.5f, 0.48f), new Vector2(0.2f, 0.6f)));
            SaveMat("DarkLeather", m => ApplyPbr(m, Pbr("fabric_leather_02"), new Vector2(2f, 2f), new Color(0.25f, 0.24f, 0.24f), new Vector2(0.2f, 0.55f)));
            SaveMat("SeatFabric", m => ApplyPbr(m, Pbr("denim_fabric_04"), new Vector2(3f, 3f), new Color(0.32f, 0.32f, 0.34f), new Vector2(0f, 0.25f)));
            SaveMat("Carpet", m => ApplyPbr(m, Pbr("dirty_carpet"), new Vector2(3f, 3f), new Color(0.35f, 0.33f, 0.32f), new Vector2(0f, 0.2f)));
            Gauge("GaugeSpeedo", "gauge_speedo.png", new Color(1f, 0.72f, 0.45f), 2.5f);
            Gauge("GaugeTach", "gauge_tach.png", new Color(1f, 0.72f, 0.45f), 2.5f);

            EmissiveMat("GhostBody", new Color(0.35f, 0.01f, 0.01f), new Color(0.9f, 0.03f, 0.02f), 4f);
            EmissiveMat("GhostCore", new Color(1f, 0.2f, 0.15f), new Color(1f, 0.12f, 0.06f), 60f);
            EmissiveMat("HeadlightBulb", new Color(1f, 0.95f, 0.85f), new Color(1f, 0.9f, 0.75f), 40f);
            EmissiveMat("TaillightLens", new Color(0.4f, 0.02f, 0.02f), new Color(1f, 0.04f, 0.02f), 6f);
            EmissiveMat("SodiumBulb", new Color(1f, 0.6f, 0.3f), new Color(1f, 0.5f, 0.15f), 60f);
            EmissiveMat("FluorescentTube", new Color(0.9f, 1f, 0.95f), new Color(0.85f, 1f, 0.92f), 25f);

            SaveMat("Glass", m => Transparent(m, new Color(0.55f, 0.65f, 0.7f, 0.14f), 0.97f));
            SaveMat("WindshieldGlass", m =>
            {
                Transparent(m, new Color(0.5f, 0.6f, 0.62f, 0.1f), 0.97f);
                var n = LookTexture("windshield_nor.png");
                if (n != null) { m.SetTexture("_NormalMap", n); m.SetFloat("_NormalScale", 0.25f); m.EnableKeyword("_NORMALMAP"); m.EnableKeyword("_NORMALMAP_TANGENT_SPACE"); }
            });
            SaveMat("WindshieldDirt", m =>
            {   // overlay quad just inside the windshield: dried rain spots + grime that catch the headlight / lamp glare
                Transparent(m, new Color(0.55f, 0.55f, 0.52f, 0.55f), 0.35f);
                var t = LookTexture("windshield_dirt.png");
                if (t != null) m.SetTexture("_BaseColorMap", t);
            });
            SaveMat("LensClear", m => Transparent(m, new Color(0.9f, 0.92f, 0.95f, 0.08f), 0.98f));
            AssetDatabase.SaveAssets();
        }

        // ------------------------------------------------------------------ HDRI
        static Cubemap ImportHdri()
        {
            string dst = "Assets/Resources/NightSky.hdr";
            if (AssetDatabase.LoadMainAssetAtPath(dst) == null)
            {
                string src = null;
                if (Directory.Exists("Assets/Art/HDRI"))
                    foreach (var f in Directory.GetFiles("Assets/Art/HDRI", "*.hdr")) { src = f.Replace('\\', '/'); break; }
                if (src == null) { Debug.LogWarning("[Setup] no HDRI found"); return null; }
                if (!AssetDatabase.CopyAsset(src, dst)) { File.Copy(src, dst, true); AssetDatabase.ImportAsset(dst); }
            }
            var imp = AssetImporter.GetAtPath(dst) as TextureImporter;
            if (imp != null)
            {
                imp.textureShape = TextureImporterShape.TextureCube;
                var st = new TextureImporterSettings();
                imp.ReadTextureSettings(st);
                st.textureShape = TextureImporterShape.TextureCube;
                st.generateCubemap = TextureImporterGenerateCubemap.AutoCubemap;
                st.cubemapConvolution = TextureImporterCubemapConvolution.None;
                imp.SetTextureSettings(st);
                imp.mipmapEnabled = true;
                imp.maxTextureSize = 2048;
                imp.textureCompression = TextureImporterCompression.CompressedHQ;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Cubemap>(dst);
        }

        // ------------------------------------------------------------------ volume profile
        static void Quality(VolumeComponentWithQuality c, int level)
        {
            c.quality.value = level;
            c.quality.overrideState = true;
        }

        static void BuildVolumeProfile()
        {
            string path = "Assets/Resources/NightVolumeProfile.asset";
            if (AssetDatabase.LoadMainAssetAtPath(path) != null) AssetDatabase.DeleteAsset(path);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
            var cube = AssetDatabase.LoadAssetAtPath<Cubemap>("Assets/Resources/NightSky.hdr");

            Try("visual env", () =>
            {
                var env = profile.Add<VisualEnvironment>(true);
                env.skyType.value = (int)SkyType.HDRI;
                env.skyAmbientMode.value = SkyAmbientMode.Dynamic;
            });

            Try("hdri sky", () =>
            {   // kloppenheim_02 (pure sky) is a real moonlit night capture; LookRuntime rotates it so the moon sits
                // above the moon directional light. Exposure: sky ~0.02 nit, moon disc blooms.
                var sky = profile.Add<HDRISky>(true);
                if (cube != null) sky.hdriSky.value = cube;
                sky.skyIntensityMode.value = SkyIntensityMode.Exposure;
                sky.exposure.value = -2.6f;
                sky.multiplier.value = 1f;
                sky.rotation.value = 85f;
            });

            Try("fog", () =>
            {
                var fog = profile.Add<Fog>(true);
                fog.enabled.value = true;
                fog.enableVolumetricFog.value = true;
                fog.meanFreePath.value = 55f;               // dense, ~150 m visibility
                fog.baseHeight.value = 0f;
                fog.maximumHeight.value = 90f;
                fog.maxFogDistance.value = 1500f;
                fog.colorMode.value = FogColorMode.ConstantColor;
                fog.color.value = new Color(0.012f, 0.016f, 0.026f);
                fog.tint.value = Color.white;
                fog.albedo.value = new Color(0.62f, 0.68f, 0.78f); // bright scattering = visible headlight / lamp shafts
                fog.anisotropy.value = 0.62f;               // forward scattering: beams glow towards the viewer
                fog.depthExtent.value = 140f;
                fog.globalLightProbeDimmer.value = 0.45f;
                fog.sliceDistributionUniformity.value = 0.8f;
                fog.denoisingMode.value = FogDenoisingMode.Gaussian;
                Quality(fog, 1);
            });

            Try("exposure", () =>
            {   // eye adaptation in a narrow, physically plausible night window (EV100 -1.6 .. 0.3)
                var ex = profile.Add<Exposure>(true);
                ex.mode.value = ExposureMode.AutomaticHistogram;
                ex.meteringMode.value = MeteringMode.CenterWeighted;
                ex.limitMin.value = -1.6f;
                ex.limitMax.value = 0.3f;
                ex.compensation.value = 0f;
                ex.histogramPercentages.value = new Vector2(45f, 92f);
                ex.adaptationMode.value = AdaptationMode.Progressive;
                ex.adaptationSpeedDarkToLight.value = 1.6f;
                ex.adaptationSpeedLightToDark.value = 0.9f;
                ex.fixedExposure.value = -1f;
            });

            Try("tonemap", () =>
            {
                var tm = profile.Add<Tonemapping>(true);
                tm.mode.value = TonemappingMode.ACES;
            });

            Try("grade", () =>
            {   // night grade: teal-blue moonlit shadows vs sodium-orange practicals
                var ca = profile.Add<ColorAdjustments>(true);
                ca.contrast.value = 14f;
                ca.saturation.value = -8f;
                ca.postExposure.value = 0f;
                var wb = profile.Add<WhiteBalance>(true);
                wb.temperature.value = -6f;
                wb.tint.value = 2f;
                var st = profile.Add<SplitToning>(true);
                st.shadows.value = new Color(0.36f, 0.52f, 0.6f);
                st.highlights.value = new Color(0.64f, 0.53f, 0.42f);
                st.balance.value = -12f;
                var smh = profile.Add<ShadowsMidtonesHighlights>(true);
                smh.shadows.value = new Vector4(0.94f, 1f, 1.08f, 0f);
                smh.midtones.value = new Vector4(1f, 1f, 1f, 0f);
                smh.highlights.value = new Vector4(1.05f, 1f, 0.95f, 0f);
            });

            Try("bloom", () =>
            {
                var bloom = profile.Add<Bloom>(true);
                bloom.intensity.value = 0.3f;
                bloom.scatter.value = 0.72f;
                bloom.threshold.value = 0.9f;
                bloom.anamorphic.value = true;
                var dirt = AssetDatabase.LoadAssetAtPath<Texture2D>($"{LookTex}/lens_dirt.png");
                if (dirt != null) { bloom.dirtTexture.value = dirt; bloom.dirtIntensity.value = 2.5f; }
                Quality(bloom, 1);
            });
            Try("vignette", () =>
            {
                var vig = profile.Add<Vignette>(true);
                vig.intensity.value = 0.3f; vig.smoothness.value = 0.42f; vig.color.value = Color.black;
            });
            Try("grain", () =>
            {
                var fg = profile.Add<FilmGrain>(true);
                fg.type.value = FilmGrainLookup.Medium3; fg.intensity.value = 0.22f; fg.response.value = 0.75f;
            });
            Try("CA", () =>
            {
                var ca = profile.Add<ChromaticAberration>(true);
                ca.intensity.value = 0.06f;
            });
            Try("motion blur", () =>
            {
                var mb = profile.Add<MotionBlur>(true);
                mb.intensity.value = 0.25f;
                mb.maximumVelocity.value = 160f;
                Quality(mb, 0);
            });
            Try("ssao", () =>
            {
                var ao = profile.Add<ScreenSpaceAmbientOcclusion>(true);
                ao.intensity.value = 0.9f;
                ao.radius.value = 1.2f;
                ao.directLightingStrength.value = 0.2f;
                Quality(ao, 1);
            });
            Try("ssr", () =>
            {
                var ssr = profile.Add<ScreenSpaceReflection>(true);
                ssr.enabled.value = true;
                ssr.reflectSky.value = true;
                ssr.minSmoothness = 0.55f;
                ssr.smoothnessFadeStart = 0.65f;
                ssr.screenFadeDistance.value = 0.12f;
                Quality(ssr, 1);
            });
            Try("contact shadows", () =>
            {
                var cs = profile.Add<ContactShadows>(true);
                cs.enable.value = true;
                cs.length.value = 0.2f;
                cs.opacity.value = 0.9f;
                cs.maxDistance.value = 40f;
                cs.fadeDistance.value = 8f;
            });
            Try("shadows", () =>
            {
                var sh = profile.Add<HDShadowSettings>(true);
                sh.maxShadowDistance.value = 150f;
                sh.cascadeShadowSplitCount.value = 3;
            });

            foreach (var c in profile.components)
            {
                if (c == null) continue;
                c.name = c.GetType().Name;
                c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
                AssetDatabase.AddObjectToAsset(c, profile);
            }
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
        }

        // ------------------------------------------------------------------ scene
        static void BuildScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var go = new GameObject("Bootstrap");
            go.AddComponent<DarkRoad.Bootstrap>();
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }

        // ------------------------------------------------------------------ build
        [MenuItem("DarkRoad/Build Windows")]
        public static void BuildWindows()
        {
            Directory.CreateDirectory("Builds");
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = "Builds/DarkRoad.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };
            var report = BuildPipeline.BuildPlayer(opts);
            Debug.Log("[Build] result: " + report.summary.result + " size=" + report.summary.totalSize + " errors=" + report.summary.totalErrors);
            if (Application.isBatchMode) EditorApplication.Exit(report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded ? 0 : 1);
        }
    }
}
