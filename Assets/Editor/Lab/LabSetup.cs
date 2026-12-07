// OWNER: Lab agent. Builds HDRP materials (Resources/Lab/Materials) and prop prefabs (Resources/Lab/*.prefab)
// from the CC0 Poly Haven downloads in Assets/Art/Lab. Idempotent; never exits the editor.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Rendering.HighDefinition;
using UnityEngine;
using UnityEngine.Rendering;

namespace DarkRoad.EditorTools
{
    public static class LabSetup
    {
        const string Art = "Assets/Art/Lab";
        const string Res = "Assets/Resources/Lab";
        const string MatDir = "Assets/Resources/Lab/Materials";
        const string PropMatDir = "Assets/Resources/Lab/Materials/Props";

        // prefab name, model id, node filter (exact names or "prefix*"; null = whole model), model height (m, from Poly Haven dims),
        // cast shadows, LOD cull fraction, emissive glass?
        struct Spec
        {
            public string name, model; public string[] nodes; public float height; public bool shadows; public float cull; public bool lit;
            public Spec(string n, string m, string[] nd, float h, bool sh = true, float c = 0.015f, bool l = false) { name = n; model = m; nodes = nd; height = h; shadows = sh; cull = c; lit = l; }
        }

        static readonly Spec[] Specs =
        {
            // exterior
            new Spec("fence_panel", "modular_chainlink_fence", new[] { "modular_chainlink_fence_double" }, 2.523f, true, 0.01f),
            new Spec("fence_post", "modular_chainlink_fence", new[] { "modular_chainlink_fence_post" }, 2.523f, true, 0.01f),
            new Spec("fence_gatepost", "modular_chainlink_fence", new[] { "modular_chainlink_fence_end_01" }, 2.523f, true, 0.01f),
            new Spec("security_light", "security_light", null, 0.531f, false, 0.01f, true),
            new Spec("security_light_off", "security_light", null, 0.531f, false, 0.01f, false),
            new Spec("flood_wall", "flood_lights", new[] { "flood_lights_wall_base", "flood_lights_wall_light" }, 1.811f, false, 0.01f, true),
            new Spec("flood_standing", "flood_lights", new[] { "flood_lights_standing_double_a_*" }, 1.811f, true, 0.008f, true),
            new Spec("security_camera_01", "security_camera_01", null, 0.286f, false, 0.01f),
            new Spec("security_camera_02", "security_camera_02", null, 0.2086f, false, 0.01f),
            new Spec("aircon", "exterior_aircon_unit", null, 0.928f, true, 0.01f),
            new Spec("utility_box_01", "utility_box_01", null, 1.120f, true, 0.01f),
            new Spec("utility_box_02", "utility_box_02", null, 1.120f, true, 0.01f),
            new Spec("power_box", "power_box_01", null, 0.503f, true, 0.01f),
            new Spec("ind_pipes", "modular_industrial_pipes_01", null, 1.955f, false, 0.01f),
            new Spec("generator", "portable_generator", null, 0.577f, true, 0.01f),
            new Spec("barrel_01", "Barrel_01", null, 0.880f, true, 0.01f),
            new Spec("barrel_02", "Barrel_02", null, 0.880f, true, 0.01f),
            new Spec("barrel_03", "barrel_03", null, 0.930f, true, 0.01f),
            new Spec("rollershutter", "rollershutter_door", null, 2.400f, false, 0.005f),
            new Spec("dumpster", "metal_trash_can", null, 0.906f, true, 0.01f),
            // interior
            new Spec("duct", "modular_airduct_circular_01", new[] { "modular_airduct_circular_double" }, 1.324f, false, 0.01f),
            new Spec("duct_brace", "modular_airduct_circular_01", new[] { "modular_airduct_circular_brace" }, 1.324f, false, 0.02f),
            new Spec("duct_fan", "modular_airduct_circular_01", new[] { "modular_airduct_circular_fan" }, 1.324f, false, 0.02f),
            new Spec("pipe_2m", "modular_pipes", new[] { "pipe_200cm_metal" }, 2.435f, false, 0.01f),
            new Spec("pipe_valve", "modular_pipes", new[] { "pipe_chamber_large_metal" }, 2.435f, false, 0.02f),
            new Spec("fluo_tube", "mounted_fluorescent_lights", new[] { "mounted_fluorescent_lights_a" }, 0.035f, false, 0.02f),
            new Spec("shelves_01", "steel_frame_shelves_01", null, 2.141f, true, 0.02f),
            new Spec("shelves_02", "steel_frame_shelves_02", null, 2.142f, true, 0.02f),
            new Spec("desk", "metal_office_desk", null, 0.788f, true, 0.02f),
            new Spec("chemistry_set", "chemistry_set", null, 0.429f, false, 0.03f),
            new Spec("bunsen_burner", "bunsen_burner", null, 0.173f, false, 0.03f),
            new Spec("microscope", "industrial_microscope", null, 0.462f, false, 0.03f),
            new Spec("circuit_board", "circuit_board", null, 0.078f, false, 0.03f),
            new Spec("medical_box", "medical_box", null, 0.0975f, false, 0.03f),
            new Spec("extinguisher", "korean_fire_extinguisher_01", null, 0.659f, false, 0.03f),
            new Spec("fire_alarm", "fire_alarm", null, 0.1436f, false, 0.03f),
            new Spec("cardboard_box", "cardboard_box_01", null, 0.342f, true, 0.03f),
            new Spec("military_crate", "old_military_crate", null, 0.301f, true, 0.03f),
            new Spec("tool_cart", "tool_cart", null, 0.965f, true, 0.02f),
            new Spec("wet_floor_sign", "WetFloorSign_01", null, 0.629f, false, 0.03f),
            new Spec("school_chair", "SchoolChair_01", null, 1.006f, true, 0.03f),
            new Spec("metal_stool", "metal_stool_02", null, 0.458f, true, 0.03f),
        };

        public static void Run()
        {
            EnsureFolder(Res); EnsureFolder(MatDir); EnsureFolder(PropMatDir);
            ImportModelSettings();
            ImportTextureSettings();
            AssetDatabase.Refresh();
            BuildSurfaceMaterials();
            int ok = 0;
            foreach (var s in Specs)
            {
                try { if (BuildPrefab(s)) ok++; }
                catch (Exception e) { Debug.LogWarning("[LabSetup] prefab " + s.name + " failed: " + e); }
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[LabSetup] done, prefabs " + ok + "/" + Specs.Length);
        }

        // ------------------------------------------------------------------ utils
        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        static void ImportModelSettings()
        {
            if (!Directory.Exists(Art)) return;
            foreach (var f in Directory.GetFiles(Art, "*.fbx", SearchOption.AllDirectories))
            {
                string p = f.Replace('\\', '/');
                var mi = AssetImporter.GetAtPath(p) as ModelImporter;
                if (mi == null) continue;
                bool ch = false;
                if (mi.isReadable) { mi.isReadable = false; ch = true; }
                if (mi.importAnimation) { mi.importAnimation = false; ch = true; }
                if (mi.importCameras) { mi.importCameras = false; ch = true; }
                if (mi.importLights) { mi.importLights = false; ch = true; }
                if (mi.importTangents != ModelImporterTangents.CalculateMikk) { mi.importTangents = ModelImporterTangents.CalculateMikk; ch = true; }
                if (mi.animationType != ModelImporterAnimationType.None) { mi.animationType = ModelImporterAnimationType.None; ch = true; }
                if (ch) mi.SaveAndReimport();
            }
        }

        static void ImportTextureSettings()
        {
            if (!Directory.Exists(Art)) return;
            foreach (var f in Directory.GetFiles(Art, "*.*", SearchOption.AllDirectories))
            {
                string p = f.Replace('\\', '/');
                string ext = Path.GetExtension(p).ToLowerInvariant();
                if (ext != ".jpg" && ext != ".png" && ext != ".exr") continue;
                var ti = AssetImporter.GetAtPath(p) as TextureImporter;
                if (ti == null) continue;
                string n = Path.GetFileNameWithoutExtension(p).ToLowerInvariant();
                bool isTex = p.Contains("/Tex/");
                bool ch = false;
                bool normal = n.Contains("_nor_gl");
                bool linear = n.Contains("_mask") || n.Contains("_rough") || n.Contains("_metal") || n.Contains("_ao_") || n.Contains("_arm") || n.Contains("_alpha") || n.Contains("_opacity");
                if (normal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; ch = true; }
                if (!normal && linear && ti.sRGBTexture) { ti.sRGBTexture = false; ch = true; }
                if (n.Contains("withalpha") && !ti.alphaIsTransparency) { ti.alphaIsTransparency = true; ch = true; }
                int max = isTex ? 2048 : 1024;
                if (ti.maxTextureSize != max) { ti.maxTextureSize = max; ch = true; }
                if (!ti.mipmapEnabled) { ti.mipmapEnabled = true; ch = true; }
                if (ti.anisoLevel < 4) { ti.anisoLevel = 4; ch = true; }
                if (ch) ti.SaveAndReimport();
            }
        }

        static Texture2D T(string path) => AssetDatabase.LoadAssetAtPath<Texture2D>(path);

        static Material SaveMat(string dir, string name, Action<Material> setup)
        {
            string path = $"{dir}/{name}.mat";
            var sh = Shader.Find("HDRP/Lit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool isNew = m == null;
            if (isNew) m = new Material(sh); else m.shader = sh;
            m.name = name;
            try { setup(m); } catch (Exception e) { Debug.LogWarning("[LabSetup] mat " + name + ": " + e.Message); }
            m.enableInstancing = true;
            try { HDShaderUtils.ResetMaterialKeywords(m); } catch (Exception e) { Debug.LogWarning("[LabSetup] keywords " + name + ": " + e.Message); }
            if (isNew) AssetDatabase.CreateAsset(m, path);
            EditorUtility.SetDirty(m);
            return m;
        }

        static void Maps(Material m, Texture2D diff, Texture2D nor, Texture2D mask, Color tint, float smoothMax, float metalMax = 1f, float normalScale = 1f)
        {
            m.SetColor("_BaseColor", tint);
            m.SetTexture("_BaseColorMap", diff);
            if (nor) { m.SetTexture("_NormalMap", nor); m.SetFloat("_NormalScale", normalScale); }
            if (mask)
            {
                m.SetTexture("_MaskMap", mask);
                m.SetFloat("_MetallicRemapMin", 0f); m.SetFloat("_MetallicRemapMax", metalMax);
                m.SetFloat("_SmoothnessRemapMin", 0f); m.SetFloat("_SmoothnessRemapMax", smoothMax);
                m.SetFloat("_AORemapMin", 0f); m.SetFloat("_AORemapMax", 1f);
            }
            else { m.SetFloat("_Smoothness", smoothMax * 0.5f); m.SetFloat("_Metallic", 0f); }
        }

        /// Surface (tiling) material; textures in Tex/. tileMeters: one texture repeat in meters (meshes use meter UVs).
        static void Surface(string name, string tex, float tileMeters, Color tint, float smoothMax = 1f, float metalMax = 1f)
        {
            string b = $"{Art}/Tex/{tex}";
            SaveMat(MatDir, name, m =>
            {
                Maps(m, T(b + "_diff.jpg"), T(b + "_nor_gl.jpg"), T(b + "_mask.png"), tint, smoothMax, metalMax);
                Vector2 s = Vector2.one / tileMeters;
                m.SetTextureScale("_BaseColorMap", s);
                m.mainTextureScale = s;
            });
        }

        static void Plain(string name, Color c, float smooth, float metal = 0f)
        {
            SaveMat(MatDir, name, m => { m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal); });
        }

        static void Emissive(string name, Color baseC, Color emis, float intensity)
        {
            SaveMat(MatDir, name, m =>
            {
                m.SetColor("_BaseColor", baseC);
                m.SetFloat("_Smoothness", 0.5f);
                m.SetFloat("_UseEmissiveIntensity", 0f);
                Color e = emis.linear * intensity; e.a = 1f;
                m.SetColor("_EmissiveColor", e);
                m.SetColor("_EmissiveColorLDR", emis);
                m.SetFloat("_EmissiveIntensity", intensity);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            });
        }

        static void BuildSurfaceMaterials()
        {
            Surface("Lab_Facade", "concrete_tile_facade", 4f, new Color(0.78f, 0.78f, 0.76f));
            Surface("Lab_Plinth", "dirty_concrete", 3f, new Color(0.55f, 0.55f, 0.53f));
            Surface("Lab_Apron", "dirty_concrete", 4f, new Color(0.45f, 0.45f, 0.44f));
            Surface("Lab_Corrugated", "corrugated_iron_02", 2f, new Color(0.55f, 0.57f, 0.58f));
            Surface("Lab_RustTrim", "rusty_metal_03", 2f, new Color(0.55f, 0.5f, 0.45f));
            Surface("Lab_DoorPaint", "rusty_metal_03", 2.5f, new Color(0.32f, 0.38f, 0.36f));
            Surface("Lab_WallTile", "long_white_tiles", 1.2f, new Color(0.72f, 0.76f, 0.72f), 0.9f);
            Surface("Lab_WallPlaster", "worn_plaster_wall", 3f, new Color(0.78f, 0.78f, 0.74f));
            Surface("Lab_Floor", "worn_tile_floor", 2.5f, new Color(0.8f, 0.8f, 0.78f));
            Surface("Lab_RoomFloor", "concrete_floor_painted", 3f, new Color(0.7f, 0.72f, 0.72f));
            Surface("Lab_Ceiling", "rough_concrete", 3f, new Color(0.42f, 0.42f, 0.41f));
            Surface("Lab_MetalPlate", "metal_plate", 1.5f, new Color(0.6f, 0.62f, 0.64f));
            Surface("Lab_SteelFrame", "metal_plate", 2f, new Color(0.3f, 0.32f, 0.34f), 0.8f);

            Surface("Lab_Skirting", "rusty_metal_03", 1.5f, new Color(0.09f, 0.09f, 0.09f), 0.6f);
            Surface("Lab_Steel", "metal_plate", 1.2f, new Color(0.62f, 0.64f, 0.66f), 0.85f);
            Surface("Lab_DarkSteel", "metal_plate", 1.2f, new Color(0.2f, 0.21f, 0.22f), 0.75f);
            Surface("Lab_Cable", "rusty_metal_03", 0.5f, new Color(0.04f, 0.04f, 0.045f), 0.6f, 0f);
            Surface("Lab_RedPaint", "rusty_metal_03", 1.5f, new Color(0.62f, 0.07f, 0.05f), 0.75f, 0.3f);
            Surface("Lab_YellowPaint", "rusty_metal_03", 1.5f, new Color(0.95f, 0.7f, 0.12f), 0.7f, 0.2f);
            Surface("Lab_Paper", "worn_plaster_wall", 1.5f, new Color(0.95f, 0.93f, 0.86f), 0.25f, 0f);
            Plain("Lab_Blood", new Color(0.16f, 0.01f, 0.008f), 0.75f);
            Plain("Lab_Puddle", new Color(0.015f, 0.016f, 0.018f), 0.96f);
            Plain("Lab_WindowGlass", new Color(0.03f, 0.04f, 0.045f), 0.93f, 0.2f);
            Surface("Lab_Monitor", "metal_plate", 1f, new Color(0.05f, 0.05f, 0.055f), 0.8f);
            Surface("Lab_SignBack", "metal_plate", 2f, new Color(0.08f, 0.085f, 0.09f), 0.6f);
            Surface("Lab_RedPlate", "rusty_metal_03", 2f, new Color(0.6f, 0.05f, 0.04f), 0.6f, 0.2f);

            Emissive("Lab_SignLetter", new Color(0.8f, 0.85f, 0.9f), new Color(0.75f, 0.88f, 1f), 4f);
            Emissive("Lab_SignLetterDim", new Color(0.4f, 0.42f, 0.45f), new Color(0.75f, 0.88f, 1f), 0.15f);
            Emissive("Lab_ExitGreen", new Color(0.05f, 0.35f, 0.1f), new Color(0.1f, 1f, 0.3f), 5f);
            Emissive("Lab_ExitWhite", new Color(0.9f, 0.95f, 0.9f), new Color(0.85f, 1f, 0.9f), 6f);
            Emissive("Lab_TubeLit", new Color(0.9f, 0.95f, 1f), new Color(0.85f, 0.93f, 1f), 6f);
            Emissive("Lab_TubeOff", new Color(0.55f, 0.57f, 0.58f), new Color(0.6f, 0.7f, 0.75f), 0.02f);
            Emissive("Lab_LampGlass", new Color(0.95f, 0.92f, 0.85f), new Color(1f, 0.92f, 0.75f), 8f);
            Emissive("Lab_LampGlassOff", new Color(0.35f, 0.35f, 0.33f), new Color(1f, 0.92f, 0.75f), 0.01f);
            Emissive("Lab_WindowLit", new Color(0.05f, 0.08f, 0.07f), new Color(0.45f, 0.75f, 0.65f), 0.6f);
            Emissive("Lab_ChamberGlow", new Color(0.05f, 0.12f, 0.3f), new Color(0.2f, 0.5f, 1f), 3f);
            Emissive("Lab_LedRed", new Color(0.4f, 0.02f, 0.02f), new Color(1f, 0.08f, 0.05f), 6f);
            Emissive("Lab_LedGreen", new Color(0.02f, 0.3f, 0.05f), new Color(0.1f, 1f, 0.2f), 4f);
            Emissive("Lab_Screen", new Color(0.02f, 0.05f, 0.04f), new Color(0.2f, 0.9f, 0.6f), 0.8f);
            Emissive("Lab_Amber", new Color(0.6f, 0.3f, 0.02f), new Color(1f, 0.5f, 0.05f), 2f);

            // hazard stripes (generated texture)
            string hz = $"{Art}/Tex/lab_hazard_stripes.png";
            if (!File.Exists(hz))
            {
                var t = new Texture2D(128, 128, TextureFormat.RGBA32, false);
                for (int y = 0; y < 128; y++)
                    for (int x = 0; x < 128; x++)
                    {
                        bool yel = ((x + y) / 32) % 2 == 0;
                        float n = 0.85f + 0.15f * Mathf.PerlinNoise(x * 0.11f, y * 0.13f);
                        Color c = yel ? new Color(0.8f, 0.6f, 0.05f) : new Color(0.04f, 0.04f, 0.04f);
                        t.SetPixel(x, y, c * n);
                    }
                File.WriteAllBytes(hz, t.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(t);
                AssetDatabase.ImportAsset(hz);
            }
            SaveMat(MatDir, "Lab_Hazard", m =>
            {
                m.SetColor("_BaseColor", Color.white);
                m.SetTexture("_BaseColorMap", T(hz));
                m.SetFloat("_Smoothness", 0.25f);
                m.SetTextureScale("_BaseColorMap", new Vector2(1f / 0.6f, 1f / 0.6f));
            });

            BuildDecals();

            // clear glass for the containment chamber
            SaveMat(MatDir, "Lab_ChamberGlass", m =>
            {
                m.SetColor("_BaseColor", new Color(0.5f, 0.65f, 0.72f, 0.14f));
                m.SetFloat("_Smoothness", 0.97f);
                m.SetFloat("_Metallic", 0f);
                m.SetFloat("_SurfaceType", 1f);
                m.SetFloat("_BlendMode", 0f);
                m.SetFloat("_EnableBlendModePreserveSpecularLighting", 1f);
                m.SetFloat("_ZWrite", 0f);
                m.SetFloat("_TransparentZWrite", 0f);
                m.SetFloat("_DoubleSidedEnable", 1f);
                m.renderQueue = (int)RenderQueue.Transparent;
            });
        }

        // ------------------------------------------------------------------ decals (generated textures -> HDRP/Decal)
        delegate Color PixelFn(float u, float v);

        static Texture2D GenTex(string name, int size, PixelFn fn)
        {
            string path = $"{Art}/Tex/{name}.png";
            if (!File.Exists(path))
            {
                var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
                var px = new Color[size * size];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                        px[y * size + x] = fn((x + 0.5f) / size, (y + 0.5f) / size);
                t.SetPixels(px);
                File.WriteAllBytes(path, t.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(t);
                AssetDatabase.ImportAsset(path);
                var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (ti != null) { ti.alphaIsTransparency = true; ti.wrapMode = TextureWrapMode.Clamp; ti.maxTextureSize = 512; ti.SaveAndReimport(); }
            }
            return T(path);
        }

        static float Fbm(float x, float y, int oct = 4)
        {
            float a = 0.5f, f = 1f, s = 0f, n = 0f;
            for (int i = 0; i < oct; i++) { s += a * Mathf.PerlinNoise(x * f + 17.3f * i, y * f + 5.1f * i); n += a; a *= 0.5f; f *= 2.03f; }
            return s / n;
        }

        static void DecalMat(string name, Texture2D tex, Color tint)
        {
            var sh = Shader.Find("HDRP/Decal");
            if (sh == null) { Debug.LogWarning("[LabSetup] HDRP/Decal shader missing"); return; }
            string path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool isNew = m == null;
            if (isNew) m = new Material(sh); else m.shader = sh;
            m.SetTexture("_BaseColorMap", tex);
            m.SetColor("_BaseColor", tint);
            m.SetFloat("_AffectAlbedo", 1f);
            m.SetFloat("_AffectNormal", 0f);
            m.SetFloat("_DecalBlend", 1f);
            m.enableInstancing = true;
            try { HDShaderUtils.ResetMaterialKeywords(m); } catch (Exception e) { Debug.LogWarning("[LabSetup] decal keywords " + name + ": " + e.Message); }
            if (isNew) AssetDatabase.CreateAsset(m, path);
            EditorUtility.SetDirty(m);
        }

        static void BuildDecals()
        {
            // wall-base grime: dark, denser toward the bottom (v=0), ragged top edge
            var grime = GenTex("gen_grime", 256, (u, v) =>
            {
                float n = Fbm(u * 6f, v * 3f);
                float edge = Mathf.Clamp01((0.75f - v) * 2.2f + (n - 0.5f) * 1.4f);
                float side = Mathf.Clamp01(Mathf.Min(u, 1f - u) * 6f);
                float a = edge * side * (0.55f + 0.45f * Fbm(u * 20f, v * 20f, 3));
                return new Color(0.09f, 0.075f, 0.05f, Mathf.Clamp01(a));
            });
            // leak streaks: vertical drips from the top
            var leak = GenTex("gen_leak", 256, (u, v) =>
            {
                float col = Fbm(u * 14f, 0.3f, 3);
                float len = 0.25f + 0.75f * col;
                float d = 1f - v;
                float streak = Mathf.Clamp01((len - d) * 4f) * Mathf.Clamp01((Mathf.PerlinNoise(u * 40f, 3.3f) - 0.35f) * 3f);
                float side = Mathf.Clamp01(Mathf.Min(u, 1f - u) * 5f);
                return new Color(0.12f, 0.09f, 0.05f, Mathf.Clamp01(streak * side * 0.85f));
            });
            // blood: central splat + droplets
            var blood = GenTex("gen_blood", 256, (u, v) =>
            {
                float dx = u - 0.5f, dy = v - 0.5f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float ang = Mathf.Atan2(dy, dx);
                float edge = 0.24f + 0.12f * Fbm(Mathf.Cos(ang) * 2f + 3f, Mathf.Sin(ang) * 2f + 3f) + 0.05f * Mathf.Sin(ang * 9f);
                float body = Mathf.Clamp01((edge - r) * 25f);
                float drops = Mathf.PerlinNoise(u * 34f, v * 34f) > 0.8f && r < 0.47f ? 1f : 0f;
                float a = Mathf.Max(body, drops);
                float dark = 0.7f + 0.3f * Fbm(u * 10f, v * 10f, 3);
                return new Color(0.28f * dark, 0.015f, 0.01f, a);
            });
            // claw scratches: 4 parallel slightly curved gouges
            var scratch = GenTex("gen_scratch", 256, (u, v) =>
            {
                float a = 0f;
                for (int k = 0; k < 4; k++)
                {
                    float cx = 0.25f + k * 0.15f + 0.08f * Mathf.Sin(v * 3f + k);
                    float w = 0.012f * Mathf.Clamp01(Mathf.Sin(v * Mathf.PI) * 1.6f);
                    float d = Mathf.Abs(u - cx);
                    if (v > 0.08f + 0.04f * k && v < 0.92f - 0.03f * k) a = Mathf.Max(a, Mathf.Clamp01(1f - d / Mathf.Max(0.001f, w)));
                }
                return new Color(0.06f, 0.05f, 0.045f, a * 0.95f);
            });
            // floor stain (oil / dried fluid)
            var stain = GenTex("gen_stain", 256, (u, v) =>
            {
                float dx = u - 0.5f, dy = v - 0.5f;
                float r = Mathf.Sqrt(dx * dx + dy * dy) * 2f;
                float n = Fbm(u * 5f, v * 5f);
                float a = Mathf.Clamp01((0.85f - r + (n - 0.5f) * 0.6f) * 3f) * (0.5f + 0.5f * n);
                return new Color(0.03f, 0.03f, 0.028f, a * 0.8f);
            });
            DecalMat("Lab_DecalGrime", grime, Color.white);
            DecalMat("Lab_DecalLeak", leak, Color.white);
            DecalMat("Lab_DecalBlood", blood, Color.white);
            DecalMat("Lab_DecalScratch", scratch, Color.white);
            DecalMat("Lab_DecalStain", stain, Color.white);
        }

        // ------------------------------------------------------------------ prop materials
        static readonly string[] MapKeys = { "diff", "nor_gl", "rough", "roughness", "metal", "metallic", "arm", "ao", "alpha", "opacity", "emissive", "emission", "mask", "spec", "disp", "bump" };

        class TexSet { public string name; public Dictionary<string, string> maps = new Dictionary<string, string>(); }

        static Dictionary<string, TexSet> ScanSets(string modelDir)
        {
            var sets = new Dictionary<string, TexSet>();
            if (!Directory.Exists(modelDir)) return sets;
            foreach (var f in Directory.GetFiles(modelDir, "*.*", SearchOption.AllDirectories))
            {
                string p = f.Replace('\\', '/');
                string ext = Path.GetExtension(p).ToLowerInvariant();
                if (ext != ".jpg" && ext != ".png" && ext != ".exr") continue;
                string n = Path.GetFileNameWithoutExtension(p);
                bool withAlpha = n.EndsWith("_withalpha");
                if (withAlpha) n = n.Substring(0, n.Length - "_withalpha".Length);
                // strip resolution suffix
                int r = n.LastIndexOf('_');
                if (r > 0 && n.Substring(r + 1).EndsWith("k")) n = n.Substring(0, r);
                string key = null, set = null;
                foreach (var k in MapKeys)
                {
                    if (n.EndsWith("_" + k)) { key = k; set = n.Substring(0, n.Length - k.Length - 1); break; }
                }
                if (key == null) continue;
                if (key == "roughness") key = "rough";
                if (key == "metallic") key = "metal";
                if (key == "opacity") key = "alpha";
                if (key == "emission") key = "emissive";
                if (withAlpha) key = "diffalpha";
                if (!sets.TryGetValue(set, out var s)) { s = new TexSet { name = set }; sets[set] = s; }
                s.maps[key] = p;
            }
            return sets;
        }

        static TexSet MatchSet(Dictionary<string, TexSet> sets, string matName, string model)
        {
            if (sets.Count == 0) return null;
            string mn = (matName ?? "").Replace(" (Instance)", "").Trim();
            if (sets.TryGetValue(mn, out var s)) return s;
            TexSet best = null; int bestLen = -1;
            foreach (var kv in sets)
            {
                string a = kv.Key.ToLowerInvariant(), b = mn.ToLowerInvariant();
                int l = 0; while (l < a.Length && l < b.Length && a[l] == b[l]) l++;
                if (a == b || b.StartsWith(a) || a.StartsWith(b)) l += 100;
                if (l > bestLen) { bestLen = l; best = kv.Value; }
            }
            return best;
        }

        static Color[] LoadPixels(string path, int w, int h)
        {
            if (path == null) return null;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            Texture2D t = null;
            bool restore = false; TextureImporter ti = null; TextureImporterCompression oldComp = TextureImporterCompression.Compressed;
            try
            {
                if (ext == ".jpg" || ext == ".png")
                {
                    t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
                    t.LoadImage(File.ReadAllBytes(path));
                }
                else
                {
                    ti = AssetImporter.GetAtPath(path) as TextureImporter;
                    if (ti == null) return null;
                    oldComp = ti.textureCompression;
                    if (!ti.isReadable || ti.textureCompression != TextureImporterCompression.Uncompressed)
                    {
                        ti.isReadable = true; ti.textureCompression = TextureImporterCompression.Uncompressed; ti.SaveAndReimport(); restore = true;
                    }
                    t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                }
                if (t == null) return null;
                var outp = new Color[w * h];
                bool same = t.width == w && t.height == h;
                Color[] src = same ? t.GetPixels() : null;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        outp[y * w + x] = same ? src[y * w + x] : t.GetPixelBilinear((x + 0.5f) / w, (y + 0.5f) / h);
                return outp;
            }
            catch (Exception e) { Debug.LogWarning("[LabSetup] read " + path + ": " + e.Message); return null; }
            finally
            {
                if (ext == ".jpg" || ext == ".png") { if (t) UnityEngine.Object.DestroyImmediate(t); }
                if (restore && ti != null) { ti.isReadable = false; ti.textureCompression = oldComp; ti.SaveAndReimport(); }
            }
        }

        static Texture2D MakeMask(TexSet s, int w, int h)
        {
            if (s.maps.TryGetValue("mask", out var mp)) return T(mp);
            if (!s.maps.ContainsKey("rough") && !s.maps.ContainsKey("metal")) return null;
            string dir = Path.GetDirectoryName(s.maps.ContainsKey("rough") ? s.maps["rough"] : s.maps["metal"]).Replace('\\', '/');
            string outPath = $"{dir}/{s.name}_mask_gen.png";
            if (!File.Exists(outPath))
            {
                var rough = LoadPixels(s.maps.ContainsKey("rough") ? s.maps["rough"] : null, w, h);
                var metal = LoadPixels(s.maps.ContainsKey("metal") ? s.maps["metal"] : null, w, h);
                var ao = LoadPixels(s.maps.ContainsKey("ao") ? s.maps["ao"] : null, w, h);
                var t = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
                var px = new Color[w * h];
                for (int i = 0; i < px.Length; i++)
                    px[i] = new Color(metal != null ? metal[i].r : 0f, ao != null ? ao[i].r : 1f, 1f, rough != null ? 1f - rough[i].r : 0.4f);
                t.SetPixels(px);
                File.WriteAllBytes(outPath, t.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(t);
                AssetDatabase.ImportAsset(outPath);
                var ti = AssetImporter.GetAtPath(outPath) as TextureImporter;
                if (ti != null) { ti.sRGBTexture = false; ti.maxTextureSize = 1024; ti.SaveAndReimport(); }
            }
            return T(outPath);
        }

        static Texture2D MakeDiffAlpha(TexSet s)
        {
            if (s.maps.TryGetValue("diffalpha", out var p)) return T(p);
            if (!s.maps.ContainsKey("alpha") || !s.maps.ContainsKey("diff")) return null;
            string dir = Path.GetDirectoryName(s.maps["diff"]).Replace('\\', '/');
            string outPath = $"{dir}/{s.name}_diff_withalpha_gen.png";
            if (!File.Exists(outPath))
            {
                var d = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                d.LoadImage(File.ReadAllBytes(s.maps["diff"]));
                int w = d.width, h = d.height;
                var a = LoadPixels(s.maps["alpha"], w, h);
                var px = d.GetPixels();
                if (a != null) for (int i = 0; i < px.Length; i++) px[i].a = a[i].r;
                var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
                t.SetPixels(px);
                File.WriteAllBytes(outPath, t.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(t); UnityEngine.Object.DestroyImmediate(d);
                AssetDatabase.ImportAsset(outPath);
                var ti = AssetImporter.GetAtPath(outPath) as TextureImporter;
                if (ti != null) { ti.alphaIsTransparency = true; ti.maxTextureSize = 1024; ti.SaveAndReimport(); }
            }
            return T(outPath);
        }

        static readonly Dictionary<string, Material> propMatCache = new Dictionary<string, Material>();

        static Material PropMat(string model, string srcMatName, bool lit)
        {
            string modelDir = $"{Art}/{model}";
            var sets = ScanSets(modelDir);
            string src = (srcMatName ?? model).Replace(" (Instance)", "").Trim();
            string lower = src.ToLowerInvariant();
            // light glass / tubes: shared emissive mats (runtime swaps lit/off)
            if (model == "mounted_fluorescent_lights" && lower.Contains("glass")) return AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/Lab_TubeOff.mat");
            if ((model == "security_light" || model == "flood_lights") && lower.Contains("glass"))
                return AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/{(lit ? "Lab_LampGlass" : "Lab_LampGlassOff")}.mat");

            var set = MatchSet(sets, src, model);
            string key = model + "|" + (set != null ? set.name : src) + (lit ? "|lit" : "");
            if (propMatCache.TryGetValue(key, out var cached) && cached) return cached;
            string matName = (set != null ? set.name : src) + (lit ? "_lit" : "");
            foreach (var c in Path.GetInvalidFileNameChars()) matName = matName.Replace(c, '_');
            Material mat = SaveMat(PropMatDir, matName, m =>
            {
                if (set == null) { m.SetColor("_BaseColor", new Color(0.4f, 0.4f, 0.4f)); m.SetFloat("_Smoothness", 0.3f); return; }
                set.maps.TryGetValue("diff", out var dp);
                var diff = dp != null ? T(dp) : null;
                var alphaDiff = MakeDiffAlpha(set);
                set.maps.TryGetValue("nor_gl", out var np);
                int w = diff ? diff.width : 1024, h = diff ? diff.height : 1024;
                var mask = MakeMask(set, Mathf.Min(w, 1024), Mathf.Min(h, 1024));
                bool glass = set.name.ToLowerInvariant().Contains("glass");
                Maps(m, alphaDiff ? alphaDiff : diff, np != null ? T(np) : null, mask, Color.white, 1f);
                if (alphaDiff && !glass)
                {
                    m.SetFloat("_AlphaCutoffEnable", 1f);
                    m.SetFloat("_AlphaCutoff", 0.45f);
                    m.SetFloat("_DoubleSidedEnable", 1f);
                }
                else if (glass)
                {
                    m.SetColor("_BaseColor", new Color(1f, 1f, 1f, 0.35f));
                    m.SetFloat("_SurfaceType", 1f);
                    m.SetFloat("_BlendMode", 0f);
                    m.SetFloat("_EnableBlendModePreserveSpecularLighting", 1f);
                    m.SetFloat("_ZWrite", 0f);
                    m.renderQueue = (int)RenderQueue.Transparent;
                }
                if (set.maps.TryGetValue("emissive", out var ep))
                {
                    m.SetTexture("_EmissiveColorMap", T(ep));
                    m.SetFloat("_UseEmissiveIntensity", 0f);
                    float k = lit ? 12f : 0f;
                    m.SetColor("_EmissiveColor", new Color(k, k * 0.95f, k * 0.85f, 1f));
                }
            });
            propMatCache[key] = mat;
            return mat;
        }

        // ------------------------------------------------------------------ prefabs
        static bool NodeMatch(string name, string[] nodes)
        {
            if (nodes == null) return true;
            foreach (var n in nodes)
            {
                if (n.EndsWith("*")) { if (name.StartsWith(n.Substring(0, n.Length - 1))) return true; }
                else if (name == n) return true;
            }
            return false;
        }

        static Bounds RendererBounds(GameObject g)
        {
            var rs = g.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(g.transform.position, Vector3.zero);
            var b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            return b;
        }

        static bool BuildPrefab(Spec s)
        {
            string fbx = $"{Art}/{s.model}/{s.model}.fbx";
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            if (src == null) { Debug.LogWarning("[LabSetup] missing model " + fbx); return false; }
            var inst = UnityEngine.Object.Instantiate(src);
            inst.transform.position = Vector3.zero; inst.transform.rotation = Quaternion.identity;
            var full = RendererBounds(inst);
            // Some Poly Haven FBX arrive Z-up (lying on their side): detect by the known height and stand them up.
            if (s.nodes == null && s.height > 0f && Mathf.Abs(full.size.z - s.height) < Mathf.Abs(full.size.y - s.height) * 0.5f)
            {
                inst.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
                full = RendererBounds(inst);
                Debug.Log("[LabSetup] " + s.name + ": Z-up model, rotated upright");
            }
            float factor = s.height > 0f && full.size.y > 1e-4f ? s.height / full.size.y : 1f;

            var root = new GameObject(s.name);
            var model = new GameObject("model");
            model.transform.SetParent(root.transform, false);
            var renderers = new List<Renderer>();
            foreach (var r in inst.GetComponentsInChildren<Renderer>())
            {
                if (!NodeMatch(r.gameObject.name, s.nodes)) continue;
                Mesh mesh = null;
                if (r is MeshRenderer) { var mf = r.GetComponent<MeshFilter>(); if (mf) mesh = mf.sharedMesh; }
                else if (r is SkinnedMeshRenderer smr) mesh = smr.sharedMesh;
                if (mesh == null) continue;
                var c = new GameObject(r.gameObject.name);
                c.transform.SetParent(model.transform, false);
                c.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation);
                c.transform.localScale = r.transform.lossyScale;
                c.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = c.AddComponent<MeshRenderer>();
                var mats = r.sharedMaterials;
                var nm = new Material[Mathf.Max(1, mats.Length)];
                for (int i = 0; i < nm.Length; i++) nm[i] = PropMat(s.model, i < mats.Length && mats[i] ? mats[i].name : s.model, s.lit);
                mr.sharedMaterials = nm;
                mr.shadowCastingMode = s.shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                renderers.Add(mr);
            }
            UnityEngine.Object.DestroyImmediate(inst);
            if (renderers.Count == 0) { UnityEngine.Object.DestroyImmediate(root); Debug.LogWarning("[LabSetup] no nodes for " + s.name); return false; }

            model.transform.localScale = Vector3.one * factor;
            var b = RendererBounds(root);
            model.transform.localPosition = new Vector3(-b.center.x, -b.min.y, -b.center.z);
            b = RendererBounds(root);

            var lod = root.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(s.cull, renderers.ToArray()) });
            lod.RecalculateBounds();

            string path = $"{Res}/{s.name}.prefab";
            PrefabUtility.SaveAsPrefabAsset(root, path);
            UnityEngine.Object.DestroyImmediate(root);
            Debug.Log($"[LabSetup] prefab {s.name}: factor {factor:F3} size {b.size.x:F2}x{b.size.y:F2}x{b.size.z:F2} rawFullCenter {full.center.x:F2},{full.center.y:F2},{full.center.z:F2} rawFullSize {full.size.x:F2},{full.size.y:F2},{full.size.z:F2} renderers {renderers.Count}");
            return true;
        }
    }
}
