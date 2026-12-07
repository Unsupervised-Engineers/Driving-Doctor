// OWNER: Presentation agent. Batch-mode project setup: HDRP asset, materials, sky/fog volume, main scene, build.
using System;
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
        const string TexDir = "Assets/Art/Textures";
        const string MatDir = "Assets/Resources/Materials";
        const string HdrpAssetPath = "Assets/Settings/DarkRoadHDRP.asset";
        const string ScenePath = "Assets/Scenes/Main.unity";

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

            try
            {
                var s = asset.currentPlatformRenderPipelineSettings;
                s.supportVolumetrics = true;
                s.supportSSAO = true;
                s.supportSSR = true;
                s.supportMotionVectors = true;
                s.supportDecals = true;
                asset.currentPlatformRenderPipelineSettings = s;
            }
            catch (Exception e) { Debug.LogWarning("[Setup] rp settings: " + e.Message); }

            try
            {   // contact shadows: enable on every quality tier
                var so = new SerializedObject(asset);
                var vals = so.FindProperty("m_RenderPipelineSettings.lightSettings.useContactShadow.m_Values");
                if (vals != null && vals.isArray)
                    for (int i = 0; i < vals.arraySize; i++) vals.GetArrayElementAtIndex(i).boolValue = true;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            catch (Exception e) { Debug.LogWarning("[Setup] contact shadows: " + e.Message); }

            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();

            GraphicsSettings.defaultRenderPipeline = asset;
            int cur = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = asset;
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
            if (!Directory.Exists(TexDir)) return;
            foreach (var f in Directory.GetFiles(TexDir, "*.jpg"))
            {
                string path = f.Replace('\\', '/');
                var imp = AssetImporter.GetAtPath(path) as TextureImporter;
                if (imp == null) continue;
                bool changed = false;
                if (path.Contains("_nor_gl_"))
                {
                    if (imp.textureType != TextureImporterType.NormalMap) { imp.textureType = TextureImporterType.NormalMap; changed = true; }
                }
                else if (path.Contains("_arm_"))
                {
                    if (imp.sRGBTexture) { imp.sRGBTexture = false; changed = true; }
                }
                if (imp.maxTextureSize != 2048) { imp.maxTextureSize = 2048; changed = true; }
                if (imp.anisoLevel != 8) { imp.anisoLevel = 8; changed = true; }
                if (!imp.mipmapEnabled) { imp.mipmapEnabled = true; changed = true; }
                if (changed) imp.SaveAndReimport();
            }
        }

        static Texture2D Tex(string baseName, string kind)
        {
            return AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{baseName}_{kind}_2k.jpg");
        }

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
            try { setup(m); } catch (Exception e) { Debug.LogWarning("[Setup] mat " + name + ": " + e.Message); }
            try { HDShaderUtils.ResetMaterialKeywords(m); } catch (Exception e) { Debug.LogWarning("[Setup] reset keywords " + name + ": " + e.Message); }
            if (isNew) AssetDatabase.CreateAsset(m, path);
            EditorUtility.SetDirty(m);
            return m;
        }

        static void Textured(string name, string texBase, float smooth, Vector2 tiling, Color tint, string altBase = null)
        {
            SaveMat(name, m =>
            {
                var diff = Tex(texBase, "diff");
                var nor = Tex(texBase, "nor_gl");
                if (diff == null && altBase != null) { diff = Tex(altBase, "diff"); nor = Tex(altBase, "nor_gl") ?? nor; }
                m.SetColor("_BaseColor", tint);
                if (diff != null) m.SetTexture("_BaseColorMap", diff);
                if (nor != null)
                {
                    m.SetTexture("_NormalMap", nor);
                    m.SetFloat("_NormalScale", 1f);
                    m.EnableKeyword("_NORMALMAP");
                    m.EnableKeyword("_NORMALMAP_TANGENT_SPACE");
                }
                m.SetFloat("_Smoothness", smooth);
                m.SetFloat("_Metallic", 0f);
                m.SetTextureScale("_BaseColorMap", tiling);
                m.mainTextureScale = tiling;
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

        static void BuildMaterials()
        {
            Vector2 one = Vector2.one;
            Textured("Road", "asphalt_02", 0.35f, new Vector2(1f, 1f), new Color(0.75f, 0.75f, 0.75f));
            Textured("ForestGround", "forest_leaves_02", 0.15f, one, new Color(0.8f, 0.8f, 0.75f), "brown_mud_leaves_01");
            Textured("Bark", "pine_bark", 0.15f, new Vector2(1f, 2f), Color.white);
            Textured("Concrete", "concrete_wall_008", 0.2f, new Vector2(2f, 2f), Color.white);
            Textured("LabFloor", "concrete_floor_worn_001", 0.45f, new Vector2(3f, 3f), Color.white);
            Textured("HouseWall", "plastered_wall", 0.15f, new Vector2(2f, 2f), Color.white);
            Textured("GarageDoor", "rusty_metal_shutter", 0.35f, one, Color.white);
            Textured("Gravel", "gravel_road", 0.1f, new Vector2(2f, 2f), Color.white);
            Textured("RustyMetal", "rusty_metal_02", 0.35f, one, Color.white);
            Textured("LabWall", "concrete_wall_008", 0.25f, new Vector2(3f, 1f), new Color(0.8f, 0.82f, 0.85f));

            Plain("PineNeedles", new Color(0.05f, 0.11f, 0.06f), 0.15f);
            Plain("CarPaint", new Color(0.12f, 0.16f, 0.22f), 0.8f, 0.3f);
            Plain("Dashboard", new Color(0.05f, 0.05f, 0.05f), 0.25f);
            Plain("Rubber", new Color(0.03f, 0.03f, 0.03f), 0.2f);
            Plain("Twig", new Color(0.75f, 0.7f, 0.6f), 0.1f);
            Plain("Rock", new Color(0.35f, 0.35f, 0.34f), 0.2f);
            Plain("Wood", new Color(0.35f, 0.24f, 0.15f), 0.2f);
            Plain("_LitTemplate", Color.grey, 0.3f);

            EmissiveMat("GhostBody", new Color(0.35f, 0.01f, 0.01f), new Color(0.9f, 0.03f, 0.02f), 4f);
            EmissiveMat("GhostCore", new Color(1f, 0.2f, 0.15f), new Color(1f, 0.12f, 0.06f), 60f);

            SaveMat("Glass", m =>
            {
                m.SetColor("_BaseColor", new Color(0.55f, 0.65f, 0.7f, 0.18f));
                m.SetFloat("_Smoothness", 0.95f);
                m.SetFloat("_Metallic", 0f);
                m.SetFloat("_SurfaceType", 1f);       // transparent
                m.SetFloat("_BlendMode", 0f);         // alpha
                m.SetFloat("_EnableBlendModePreserveSpecularLighting", 1f);
                m.SetFloat("_ZWrite", 0f);
                m.SetFloat("_TransparentZWrite", 0f);
                m.SetFloat("_DoubleSidedEnable", 1f);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)RenderQueue.Transparent;
            });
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
        static void BuildVolumeProfile()
        {
            string path = "Assets/Resources/NightVolumeProfile.asset";
            if (AssetDatabase.LoadMainAssetAtPath(path) != null) AssetDatabase.DeleteAsset(path);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
            var cube = AssetDatabase.LoadAssetAtPath<Cubemap>("Assets/Resources/NightSky.hdr");

            try
            {
                var env = profile.Add<VisualEnvironment>(true);
                env.skyType.value = (int)SkyType.HDRI;
                env.skyAmbientMode.value = SkyAmbientMode.Dynamic;
            }
            catch (Exception e) { Debug.LogWarning("[Setup] visual env: " + e.Message); }

            try
            {
                var sky = profile.Add<HDRISky>(true);
                if (cube != null) sky.hdriSky.value = cube;
                sky.skyIntensityMode.value = SkyIntensityMode.Exposure;
                sky.exposure.value = -3.5f;       // dim pure-sky HDRI down to a night sky
                sky.multiplier.value = 1f;
                sky.rotation.value = 200f;
            }
            catch (Exception e) { Debug.LogWarning("[Setup] hdri sky: " + e.Message); }

            try
            {
                var fog = profile.Add<Fog>(true);
                fog.enabled.value = true;
                fog.enableVolumetricFog.value = true;
                fog.meanFreePath.value = 60f;
                fog.baseHeight.value = 0f;
                fog.maximumHeight.value = 60f;
                fog.maxFogDistance.value = 2000f;
                fog.colorMode.value = FogColorMode.ConstantColor;
                fog.color.value = new Color(0.02f, 0.025f, 0.04f);
                fog.albedo.value = new Color(0.32f, 0.38f, 0.5f);
                fog.anisotropy.value = 0.55f;          // headlight beams glow forward
                fog.depthExtent.value = 120f;
                fog.globalLightProbeDimmer.value = 0.6f;
            }
            catch (Exception e) { Debug.LogWarning("[Setup] fog: " + e.Message); }

            try
            {
                var ex = profile.Add<Exposure>(true);
                ex.mode.value = ExposureMode.Fixed;
                ex.fixedExposure.value = -1f;     // night EV100; raise toward 0..1 to darken, lower to brighten
                ex.compensation.value = 0f;
            }
            catch (Exception e) { Debug.LogWarning("[Setup] exposure: " + e.Message); }

            try
            {
                var bloom = profile.Add<Bloom>(true);
                bloom.intensity.value = 0.35f; bloom.scatter.value = 0.7f; bloom.threshold.value = 0.8f;
            }
            catch (Exception e) { Debug.LogWarning("[Setup] bloom: " + e.Message); }
            try
            {
                var vig = profile.Add<Vignette>(true);
                vig.intensity.value = 0.35f; vig.smoothness.value = 0.45f; vig.color.value = Color.black;
            }
            catch (Exception e) { Debug.LogWarning("[Setup] vignette: " + e.Message); }
            try
            {
                var fg = profile.Add<FilmGrain>(true);
                fg.type.value = FilmGrainLookup.Medium3; fg.intensity.value = 0.35f; fg.response.value = 0.8f;
            }
            catch (Exception e) { Debug.LogWarning("[Setup] grain: " + e.Message); }
            try
            {
                var tm = profile.Add<Tonemapping>(true);
                tm.mode.value = TonemappingMode.ACES;
            }
            catch (Exception e) { Debug.LogWarning("[Setup] tonemap: " + e.Message); }
            try
            {
                var ca = profile.Add<ChromaticAberration>(true);
                ca.intensity.value = 0.1f;
            }
            catch (Exception e) { Debug.LogWarning("[Setup] CA: " + e.Message); }
            try
            {
                var ao = profile.Add<ScreenSpaceAmbientOcclusion>(true);
                ao.intensity.value = 1.2f;
            }
            catch (Exception e) { Debug.LogWarning("[Setup] ssao: " + e.Message); }
            try
            {
                var cs = profile.Add<ContactShadows>(true);
                cs.enable.value = true;
            }
            catch (Exception e) { Debug.LogWarning("[Setup] contact shadows vol: " + e.Message); }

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
