// OWNER: Stops agent. Builds HDRP materials (Resources/Stops/Materials) and normalized prop prefabs (Resources/Stops/*.prefab)
// from the CC0 Poly Haven downloads in Assets/Art/Stops (Models/<id>/..., Tex/...). Also generates small helper textures
// (sign font atlas, puddle / oil / crack / grime masks) into Assets/Art/Stops/Gen. Idempotent; never exits the editor.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Rendering.HighDefinition;
using UnityEngine;
using UnityEngine.Rendering;

namespace DarkRoad.EditorTools
{
    public static class StopsSetup
    {
        const string Art = "Assets/Art/Stops";
        const string Models = "Assets/Art/Stops/Models";
        const string Gen = "Assets/Art/Stops/Gen";
        const string Res = "Assets/Resources/Stops";
        const string MatDir = "Assets/Resources/Stops/Materials";
        const string PropMatDir = "Assets/Resources/Stops/Materials/Props";

        // name, model id, node filter (exact or "prefix*"/"*suffix"; null = all), real dims of the WHOLE model in meters
        // (Poly Haven: x, y, height), cast shadows, LOD cull fraction, box collider, LOD-node model, lit lamp glass
        struct Spec
        {
            public string name, model; public string[] nodes; public Vector3 dims; public bool shadows; public float cull; public bool col, lods, lit;
            public Spec(string n, string m, string[] nd, float dx, float dy, float dh, bool sh = true, float c = 0.012f, bool cl = false, bool ld = false, bool lt = false)
            { name = n; model = m; nodes = nd; dims = new Vector3(dx, dy, dh); shadows = sh; cull = c; col = cl; lods = ld; lit = lt; }
        }

        static readonly Spec[] Specs =
        {
            new Spec("barrel", "Barrel_02", null, 0.488f, 0.485f, 0.880f, true, 0.01f, true),
            new Spec("barrel_red", "Barrel_01", null, 0.563f, 0.563f, 0.880f, true, 0.01f, true),
            new Spec("cash_register", "CashRegister_01", null, 0.600f, 0.624f, 0.621f, false, 0.02f),
            new Spec("lantern", "Lantern_01", null, 0.122f, 0.097f, 0.294f, false, 0.02f, false, false, true),
            new Spec("wet_sign", "WetFloorSign_01", null, 0.300f, 0.359f, 0.630f, false, 0.02f),
            new Spec("wrench", "adjustable_wrench", null, 0.068f, 0.031f, 0.254f, false, 0.01f),
            new Spec("cardboard_box", "cardboard_box_01", null, 0.387f, 0.516f, 0.342f, true, 0.02f),
            new Spec("jersey", "concrete_road_barrier_02", null, 1.567f, 0.442f, 1.112f, true, 0.008f, false, true),
            new Spec("covered_car", "covered_car", null, 1.789f, 4.380f, 1.411f, true, 0.006f, true),
            new Spec("aircon", "exterior_aircon_unit", new[] { "exterior_aircon_unit_rusted" }, 1.800f, 0.374f, 0.928f, true, 0.01f),
            new Spec("wall_lamp", "industrial_wall_lamp", null, 0.273f, 0.140f, 0.430f, false, 0.01f, false, false, true),
            new Spec("payphone", "korean_public_payphone_01", null, 0.401f, 0.301f, 0.740f, false, 0.015f),
            new Spec("jerrycan", "metal_jerrycan", null, 0.350f, 0.172f, 0.455f, true, 0.02f),
            new Spec("toolbox", "metal_toolbox", null, 0.400f, 0.292f, 0.347f, true, 0.02f),
            new Spec("trash_can", "metal_trash_can", new[] { "metal_trash_can_rust*" }, 1.847f, 0.556f, 0.906f, true, 0.01f, true),
            new Spec("oil_tin", "oil_tin", null, 0.115f, 0.154f, 0.205f, false, 0.03f),
            new Spec("crate_mil", "old_military_crate", new[] { "*_a" }, 1.815f, 0.979f, 0.301f, true, 0.015f),
            new Spec("tyre", "old_tyre", null, 0.600f, 0.165f, 0.600f, true, 0.015f),
            new Spec("bench", "painted_wooden_bench", null, 1.165f, 0.497f, 0.889f, true, 0.015f),
            new Spec("jerrycan_plastic", "plastic_jerrycan", null, 0.268f, 0.341f, 0.318f, true, 0.02f),
            new Spec("generator", "portable_generator", null, 0.818f, 0.564f, 0.577f, true, 0.015f, true),
            new Spec("power_box", "power_box_01", new[] { "power_box_01_box", "power_box_01_door" }, 0.377f, 0.418f, 0.503f, false, 0.02f),
            new Spec("propane", "propane_tank", null, 0.337f, 0.337f, 0.554f, true, 0.02f),
            new Spec("shutter_door", "rollershutter_door", new[] { "rollershutter_door_graffiti" }, 3.080f, 0.300f, 2.400f, true, 0.008f),
            new Spec("security_light", "security_light", null, 0.323f, 0.417f, 0.531f, false, 0.01f, false, false, true),
            new Spec("lpg_tank", "small_lpg_tank", null, 0.410f, 0.409f, 0.642f, true, 0.02f),
            new Spec("shelves", "steel_frame_shelves_02", null, 0.593f, 0.502f, 2.142f, true, 0.02f),
            new Spec("tool_cart", "tool_cart", null, 1.273f, 0.754f, 0.965f, true, 0.015f, true),
            new Spec("trashbag", "trashbag", null, 0.528f, 0.463f, 0.575f, true, 0.02f),
            new Spec("utility_box", "utility_box_01", null, 0.520f, 0.432f, 1.120f, true, 0.01f, true),
            new Spec("axe", "wooden_axe", null, 0.047f, 0.214f, 0.630f, false, 0.02f),
            new Spec("bucket", "wooden_bucket_01", null, 0.367f, 0.342f, 0.550f, true, 0.02f),
            new Spec("crate_wood", "wooden_crate_01", null, 0.825f, 0.409f, 0.350f, true, 0.015f),
            new Spec("crate_wood2", "wooden_crate_02", null, 1.166f, 0.529f, 0.464f, true, 0.015f, true),
        };

        public static void Run()
        {
            EnsureFolder(Res); EnsureFolder(MatDir); EnsureFolder(PropMatDir); EnsureFolder(Gen);
            ImportModelSettings();
            ImportTextureSettings();
            AssetDatabase.Refresh();
            GenerateTextures();
            BuildSurfaceMaterials();
            int ok = 0;
            foreach (var s in Specs)
            {
                try { if (BuildPrefab(s)) ok++; }
                catch (Exception e) { Debug.LogWarning("[StopsSetup] prefab " + s.name + " failed: " + e); }
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[StopsSetup] done, prefabs " + ok + "/" + Specs.Length);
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
            if (!Directory.Exists(Models)) return;
            foreach (var f in Directory.GetFiles(Models, "*.fbx", SearchOption.AllDirectories))
            {
                string p = f.Replace('\\', '/');
                var mi = AssetImporter.GetAtPath(p) as ModelImporter;
                if (mi == null) continue;
                bool ch = false;
                if (mi.isReadable) { mi.isReadable = false; ch = true; }
                // NOTE: material import is kept (default) only so the source material NAMES survive for texture-set matching;
                // prefabs never use the imported materials (all replaced by HDRP/Lit materials in Resources/Stops/Materials).
                if (mi.importAnimation) { mi.importAnimation = false; ch = true; }
                if (mi.importCameras) { mi.importCameras = false; ch = true; }
                if (mi.importLights) { mi.importLights = false; ch = true; }
                if (mi.importTangents != ModelImporterTangents.CalculateMikk) { mi.importTangents = ModelImporterTangents.CalculateMikk; ch = true; }
                if (ch) mi.SaveAndReimport();
            }
        }

        static void ImportTextureSettings()
        {
            if (!Directory.Exists(Art)) return;
            foreach (var f in Directory.GetFiles(Art, "*.*", SearchOption.AllDirectories))
            {
                string p = f.Replace('\\', '/');
                if (p.StartsWith(Gen)) continue;
                string ext = Path.GetExtension(p).ToLowerInvariant();
                if (ext != ".jpg" && ext != ".png" && ext != ".exr") continue;
                var ti = AssetImporter.GetAtPath(p) as TextureImporter;
                if (ti == null) continue;
                string n = Path.GetFileNameWithoutExtension(p).ToLowerInvariant();
                bool isTex = p.Contains("/Tex/");
                bool ch = false;
                bool normal = n.Contains("_nor_gl");
                bool linear = n.Contains("_mask") || n.Contains("_rough") || n.Contains("_metal") || n.Contains("_ao_") || n.Contains("_arm") || n.Contains("_alpha") || n.Contains("_opacity") || n.Contains("_disp") || n.Contains("_spec");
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

        static Material SaveMat(string dir, string name, Action<Material> setup, string shader = "HDRP/Lit")
        {
            string path = $"{dir}/{name}.mat";
            var sh = Shader.Find(shader);
            if (sh == null) { Debug.LogWarning("[StopsSetup] shader missing " + shader); return null; }
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool isNew = m == null;
            if (isNew) m = new Material(sh); else m.shader = sh;
            m.name = name;
            try { setup(m); } catch (Exception e) { Debug.LogWarning("[StopsSetup] mat " + name + ": " + e.Message); }
            m.enableInstancing = true;
            try { HDShaderUtils.ResetMaterialKeywords(m); } catch (Exception e) { Debug.LogWarning("[StopsSetup] keywords " + name + ": " + e.Message); }
            if (isNew) AssetDatabase.CreateAsset(m, path);
            EditorUtility.SetDirty(m);
            return m;
        }

        static void Maps(Material m, Texture2D diff, Texture2D nor, Texture2D mask, Color tint, float smoothMax, float metalMax = 1f, float normalScale = 1f)
        {
            m.SetColor("_BaseColor", tint);
            if (diff) m.SetTexture("_BaseColorMap", diff);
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

        /// Tiling surface material (runtime meshes use meter UVs). tileMeters = one texture repeat.
        static void Surface(string name, string tex, float tileMeters, Color tint, float smoothMax = 1f, float metalMax = 1f, float nScale = 1f)
        {
            string b = $"{Art}/Tex/{tex}";
            SaveMat(MatDir, name, m =>
            {
                Maps(m, T(b + "_diff.jpg"), T(b + "_nor_gl.jpg"), T(b + "_mask.png"), tint, smoothMax, metalMax, nScale);
                Vector2 s = Vector2.one / tileMeters;
                m.SetTextureScale("_BaseColorMap", s);
                m.mainTextureScale = s;
            });
        }

        static void Plain(string name, Color c, float smooth, float metal = 0f, bool doubleSided = false)
        {
            SaveMat(MatDir, name, m =>
            {
                m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
                if (doubleSided) m.SetFloat("_DoubleSidedEnable", 1f);
            });
        }

        static void Emissive(string name, Color baseC, Color emis, float intensity, Texture2D map = null, bool cutout = false)
        {
            SaveMat(MatDir, name, m =>
            {
                m.SetColor("_BaseColor", baseC);
                m.SetFloat("_Smoothness", 0.5f);
                if (map)
                {
                    m.SetTexture("_BaseColorMap", map);
                    m.SetTexture("_EmissiveColorMap", map);
                }
                if (cutout) { m.SetFloat("_AlphaCutoffEnable", 1f); m.SetFloat("_AlphaCutoff", 0.5f); }
                m.SetFloat("_UseEmissiveIntensity", 0f);
                Color e = emis.linear * intensity; e.a = 1f;
                m.SetColor("_EmissiveColor", e);
                m.SetColor("_EmissiveColorLDR", emis);
                m.SetFloat("_EmissiveIntensity", intensity);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            });
        }

        // ------------------------------------------------------------------ generated textures
        // 5x7 font. MUST match StopKit.FontChars (runtime) and the atlas layout (8 cols x 4 rows, cells 32x48).
        const string FontChars = "ACDEFGILMNORSTUV0123456789.$-";
        static readonly string[] Glyphs =
        {
            "01110,10001,10001,11111,10001,10001,10001", // A
            "01110,10001,10000,10000,10000,10001,01110", // C
            "11110,10001,10001,10001,10001,10001,11110", // D
            "11111,10000,10000,11110,10000,10000,11111", // E
            "11111,10000,10000,11110,10000,10000,10000", // F
            "01110,10001,10000,10111,10001,10001,01111", // G
            "01110,00100,00100,00100,00100,00100,01110", // I
            "10000,10000,10000,10000,10000,10000,11111", // L
            "10001,11011,10101,10101,10001,10001,10001", // M
            "10001,10001,11001,10101,10011,10001,10001", // N
            "01110,10001,10001,10001,10001,10001,01110", // O
            "11110,10001,10001,11110,10100,10010,10001", // R
            "01111,10000,10000,01110,00001,00001,11110", // S
            "11111,00100,00100,00100,00100,00100,00100", // T
            "10001,10001,10001,10001,10001,10001,01110", // U
            "10001,10001,10001,10001,10001,01010,00100", // V
            "01110,10001,10011,10101,11001,10001,01110", // 0
            "00100,01100,00100,00100,00100,00100,01110", // 1
            "01110,10001,00001,00010,00100,01000,11111", // 2
            "11111,00010,00100,00010,00001,10001,01110", // 3
            "00010,00110,01010,10010,11111,00010,00010", // 4
            "11111,10000,11110,00001,00001,10001,01110", // 5
            "00110,01000,10000,11110,10001,10001,01110", // 6
            "11111,00001,00010,00100,01000,01000,01000", // 7
            "01110,10001,10001,01110,10001,10001,01110", // 8
            "01110,10001,10001,01111,00001,00010,01100", // 9
            "00000,00000,00000,00000,00000,01100,01100", // .
            "00100,01111,10100,01110,00101,11110,00100", // $
            "00000,00000,00000,11111,00000,00000,00000", // -
        };

        static string WritePng(string name, int w, int h, Func<int, int, Color> f, bool clamp, bool linear = false)
        {
            string path = $"{Gen}/{name}.png";
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color[w * h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) px[y * w + x] = f(x, y);
            t.SetPixels(px);
            File.WriteAllBytes(path, t.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path);
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti != null)
            {
                ti.alphaIsTransparency = true; ti.sRGBTexture = !linear; ti.mipmapEnabled = true; ti.anisoLevel = 4;
                ti.wrapMode = clamp ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.SaveAndReimport();
            }
            return path;
        }

        static float Fbm(float x, float y, int oct = 4)
        {
            float a = 0.5f, s = 0f, n = 0f, f = 1f;
            for (int i = 0; i < oct; i++) { s += a * Mathf.PerlinNoise(x * f + 17.3f * i, y * f + 9.1f * i); n += a; a *= 0.5f; f *= 2.03f; }
            return s / n;
        }

        static void GenerateTextures()
        {
            // font atlas: white, alpha = glyph
            const int CW = 32, CH = 48, cols = 8, rows = 4, S = 5;
            var glyphMask = new bool[cols * CW, rows * CH];
            for (int i = 0; i < FontChars.Length && i < Glyphs.Length; i++)
            {
                int col = i % cols, row = i / cols;
                int ox = col * CW + 4, oyTop = (rows - 1 - row) * CH + 6 + 7 * S - 1; // top pixel row of glyph (texture y up)
                var rws = Glyphs[i].Split(',');
                for (int gy = 0; gy < 7; gy++)
                    for (int gx = 0; gx < 5; gx++)
                    {
                        if (rws[gy][gx] != '1') continue;
                        for (int sy = 0; sy < S; sy++) for (int sx = 0; sx < S; sx++)
                            glyphMask[ox + gx * S + sx, oyTop - gy * S - sy] = true;
                    }
            }
            WritePng("stops_font", cols * CW, rows * CH, (x, y) => glyphMask[x, y] ? Color.white : new Color(1f, 1f, 1f, 0f), true);

            // puddle blob (alpha-cut), dark wet color
            WritePng("stops_puddle", 256, 256, (x, y) =>
            {
                float u = x / 255f - 0.5f, v = y / 255f - 0.5f;
                float r = Mathf.Sqrt(u * u + v * v) * 2f;
                float n = Fbm(x * 0.018f, y * 0.018f);
                float a = Mathf.Clamp01((0.95f - r + (n - 0.5f) * 0.9f) * 4f);
                return new Color(1f, 1f, 1f, a);
            }, true);

            // oil stain decal
            WritePng("stops_oil", 256, 256, (x, y) =>
            {
                float u = x / 255f - 0.5f, v = y / 255f - 0.5f;
                float r = Mathf.Sqrt(u * u + v * v) * 2f;
                float n = Fbm(x * 0.03f + 3f, y * 0.03f + 7f);
                float a = Mathf.Clamp01((0.85f - r + (n - 0.5f) * 0.7f) * 2.2f) * (0.55f + 0.45f * n);
                float c = 0.05f + 0.06f * Fbm(x * 0.09f, y * 0.09f, 2);
                return new Color(c * 1.1f, c, c * 0.85f, a);
            }, true);

            // crack decal: random branching walks
            var crack = new float[512, 512];
            var rnd = new System.Random(1234);
            for (int k = 0; k < 7; k++)
            {
                float px = 256 + (float)(rnd.NextDouble() - 0.5) * 120, py = 256 + (float)(rnd.NextDouble() - 0.5) * 120;
                float ang = (float)(rnd.NextDouble() * Math.PI * 2);
                int len = 120 + rnd.Next(160);
                float w = 2.2f;
                for (int s = 0; s < len; s++)
                {
                    ang += (float)(rnd.NextDouble() - 0.5) * 0.6f;
                    px += Mathf.Cos(ang) * 1.5f; py += Mathf.Sin(ang) * 1.5f;
                    w = Mathf.Max(0.6f, w - 0.008f);
                    int ix = (int)px, iy = (int)py;
                    for (int dy = -3; dy <= 3; dy++) for (int dx = -3; dx <= 3; dx++)
                    {
                        int xx = ix + dx, yy = iy + dy;
                        if (xx < 2 || yy < 2 || xx > 509 || yy > 509) continue;
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        crack[xx, yy] = Mathf.Max(crack[xx, yy], Mathf.Clamp01(w - d + 0.5f));
                    }
                }
            }
            WritePng("stops_crack", 512, 512, (x, y) => new Color(0.03f, 0.03f, 0.028f, crack[x, y] * 0.9f), true);

            // dirty glass grime (transparent glass base map)
            WritePng("stops_grime", 256, 256, (x, y) =>
            {
                float n = Fbm(x * 0.02f, y * 0.02f);
                float streak = Fbm(x * 0.25f, y * 0.01f, 2);
                float a = Mathf.Clamp01(0.18f + n * 0.35f + (streak - 0.5f) * 0.3f + (y < 60 ? (60 - y) / 60f * 0.3f : 0f));
                return new Color(0.45f + n * 0.1f, 0.44f + n * 0.08f, 0.38f, a);
            }, false);
        }

        // ------------------------------------------------------------------ materials
        static void BuildSurfaceMaterials()
        {
            Surface("Stops_Asphalt", "worn_asphalt", 4f, new Color(0.75f, 0.75f, 0.75f), 0.85f, 0f);
            Surface("Stops_Concrete", "concrete_floor_worn_001", 3f, new Color(0.8f, 0.8f, 0.78f), 0.8f, 0f);
            Surface("Stops_DirtyConcrete", "dirty_concrete", 3f, new Color(0.7f, 0.7f, 0.68f), 0.8f, 0f);
            Surface("Stops_RoughConcrete", "rough_concrete", 2f, new Color(0.7f, 0.7f, 0.68f), 0.8f, 0f);
            Surface("Stops_Gravel", "gravel_floor", 2.5f, new Color(0.8f, 0.8f, 0.78f), 0.8f, 0f, 1.2f);
            Surface("Stops_GreenMetal", "green_metal_rust", 1.5f, Color.white);
            Surface("Stops_TruckPaint", "green_metal_rust", 2.5f, new Color(0.75f, 0.8f, 0.75f));
            Surface("Stops_Shutter", "painted_metal_shutter", 2f, Color.white);
            Surface("Stops_PeelingWall", "peeling_painted_wall", 3f, new Color(0.85f, 0.85f, 0.82f));
            Surface("Stops_Corrugated", "rusty_corrugated_iron", 2f, Color.white);
            Surface("Stops_RustyMetal", "rusty_metal_04", 1.5f, Color.white);
            Surface("Stops_RustyPaint", "rusty_painted_metal", 1.5f, Color.white);
            Surface("Stops_Siding", "weathered_plank_siding", 2.5f, new Color(0.85f, 0.8f, 0.75f));
            Surface("Stops_Planks", "weathered_planks", 2f, Color.white);
            Surface("Stops_WoodPeel", "wood_peeling_paint_weathered", 1.5f, Color.white);
            Surface("Stops_SignBoard", "wood_peeling_paint_weathered", 2f, new Color(0.35f, 0.5f, 0.35f));

            Plain("Stops_Glass", new Color(0.02f, 0.025f, 0.03f), 0.93f, 0.2f);
            Plain("Stops_Steel", new Color(0.45f, 0.46f, 0.47f), 0.55f, 1f);
            Plain("Stops_DarkSteel", new Color(0.1f, 0.105f, 0.11f), 0.45f, 0.8f);
            Plain("Stops_Rubber", new Color(0.02f, 0.02f, 0.02f), 0.35f);
            Plain("Stops_RedPaint", new Color(0.5f, 0.05f, 0.04f), 0.45f, 0.1f);
            Plain("Stops_WhitePaint", new Color(0.72f, 0.72f, 0.7f), 0.4f, 0.1f);
            Plain("Stops_YellowPaint", new Color(0.75f, 0.55f, 0.05f), 0.35f, 0.1f);
            Plain("Stops_LinePaint", new Color(0.8f, 0.8f, 0.75f), 0.3f);
            Plain("Stops_Ceramic", new Color(0.78f, 0.74f, 0.66f), 0.7f);
            Plain("Stops_Brass", new Color(0.6f, 0.45f, 0.2f), 0.6f, 1f);
            Plain("Stops_Flag", new Color(0.18f, 0.25f, 0.14f), 0.15f, 0f, true);
            Plain("Stops_Log", new Color(0.22f, 0.15f, 0.1f), 0.2f);

            Emissive("Stops_TubeLit", new Color(0.9f, 0.95f, 1f), new Color(0.85f, 0.95f, 1f), 14f);
            Emissive("Stops_TubeOff", new Color(0.5f, 0.52f, 0.53f), new Color(0.6f, 0.7f, 0.75f), 0.02f);
            Emissive("Stops_PumpScreen", new Color(0.02f, 0.05f, 0.04f), new Color(0.2f, 1f, 0.5f), 0.9f);
            Emissive("Stops_PumpLogo", new Color(0.6f, 0.25f, 0.05f), new Color(1f, 0.45f, 0.1f), 3f);
            Emissive("Stops_StripeGlow", new Color(0.5f, 0.05f, 0.04f), new Color(1f, 0.08f, 0.05f), 2.5f);
            Emissive("Stops_WindowWarm", new Color(0.3f, 0.2f, 0.1f), new Color(1f, 0.68f, 0.35f), 2f);
            Emissive("Stops_WindowWarmOff", new Color(0.04f, 0.035f, 0.03f), new Color(1f, 0.68f, 0.35f), 0.03f);
            Emissive("Stops_FuseGlow", new Color(0.6f, 0.3f, 0.02f), new Color(1f, 0.5f, 0.05f), 7f);
            Emissive("Stops_BulbWarm", new Color(0.95f, 0.9f, 0.8f), new Color(1f, 0.8f, 0.55f), 16f);
            Emissive("Stops_BulbOff", new Color(0.35f, 0.34f, 0.32f), new Color(1f, 0.8f, 0.55f), 0.01f);
            Emissive("Stops_LampGlass", new Color(0.95f, 0.92f, 0.85f), new Color(1f, 0.88f, 0.65f), 14f);
            Emissive("Stops_Reflector", new Color(0.5f, 0.03f, 0.02f), new Color(1f, 0.05f, 0.03f), 3f);

            var font = T($"{Gen}/stops_font.png");
            Emissive("Stops_LetterRed", new Color(1f, 0.3f, 0.25f), new Color(1f, 0.12f, 0.08f), 10f, font, true);
            Emissive("Stops_LetterRedDead", new Color(0.25f, 0.06f, 0.05f), new Color(1f, 0.12f, 0.08f), 0.04f, font, true);
            Emissive("Stops_LetterAmber", new Color(1f, 0.7f, 0.3f), new Color(1f, 0.55f, 0.08f), 8f, font, true);
            Emissive("Stops_LetterAmberDead", new Color(0.2f, 0.12f, 0.05f), new Color(1f, 0.55f, 0.08f), 0.03f, font, true);
            Emissive("Stops_LetterWhite", new Color(0.9f, 0.95f, 1f), new Color(0.85f, 0.93f, 1f), 7f, font, true);
            SaveMat(MatDir, "Stops_LetterPaint", m =>
            {
                m.SetColor("_BaseColor", new Color(0.8f, 0.76f, 0.62f));
                m.SetTexture("_BaseColorMap", font);
                m.SetFloat("_AlphaCutoffEnable", 1f); m.SetFloat("_AlphaCutoff", 0.5f);
                m.SetFloat("_Smoothness", 0.25f);
            });

            SaveMat(MatDir, "Stops_Puddle", m =>
            {
                m.SetColor("_BaseColor", new Color(0.015f, 0.016f, 0.018f));
                m.SetTexture("_BaseColorMap", T($"{Gen}/stops_puddle.png"));
                m.SetFloat("_AlphaCutoffEnable", 1f); m.SetFloat("_AlphaCutoff", 0.5f);
                m.SetFloat("_Smoothness", 0.97f); m.SetFloat("_Metallic", 0f);
            });

            SaveMat(MatDir, "Stops_DirtyGlass", m =>
            {
                m.SetColor("_BaseColor", new Color(0.8f, 0.85f, 0.8f, 1f));
                m.SetTexture("_BaseColorMap", T($"{Gen}/stops_grime.png"));
                m.SetTextureScale("_BaseColorMap", new Vector2(0.5f, 0.5f));
                m.SetFloat("_Smoothness", 0.85f);
                m.SetFloat("_Metallic", 0f);
                m.SetFloat("_SurfaceType", 1f);
                m.SetFloat("_BlendMode", 0f);
                m.SetFloat("_EnableBlendModePreserveSpecularLighting", 1f);
                m.SetFloat("_ZWrite", 0f);
                m.SetFloat("_TransparentZWrite", 0f);
                m.SetFloat("_DoubleSidedEnable", 1f);
                m.renderQueue = (int)RenderQueue.Transparent;
            });

            Decal("Stops_DecalOil", T($"{Gen}/stops_oil.png"), Color.white);
            Decal("Stops_DecalCrack", T($"{Gen}/stops_crack.png"), Color.white);
        }

        static void Decal(string name, Texture2D tex, Color tint)
        {
            SaveMat(MatDir, name, m =>
            {
                m.SetColor("_BaseColor", tint);
                m.SetTexture("_BaseColorMap", tex);
                if (m.HasProperty("_AffectAlbedo")) m.SetFloat("_AffectAlbedo", 1f);
                if (m.HasProperty("_AffectNormal")) m.SetFloat("_AffectNormal", 0f);
                if (m.HasProperty("_DecalBlend")) m.SetFloat("_DecalBlend", 1f);
            }, "HDRP/Decal");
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
                if (n.EndsWith("_gen")) continue;
                bool withAlpha = n.EndsWith("_withalpha");
                if (withAlpha) n = n.Substring(0, n.Length - "_withalpha".Length);
                int r = n.LastIndexOf('_');
                if (r > 0 && n.Substring(r + 1).EndsWith("k")) n = n.Substring(0, r);
                string key = null, set = null;
                foreach (var k in MapKeys)
                    if (n.EndsWith("_" + k)) { key = k; set = n.Substring(0, n.Length - k.Length - 1); break; }
                if (key == null) continue;
                if (key == "roughness") key = "rough";
                if (key == "metallic") key = "metal";
                if (key == "opacity") key = "alpha";
                if (key == "emission") key = "emissive";
                if (withAlpha) key = "diffalpha";
                if (!sets.TryGetValue(set, out var s)) { s = new TexSet { name = set }; sets[set] = s; }
                s.maps[key] = p;
            }
            // sets missing normal/rough (e.g. *_graffiti) inherit from their base set (longest prefix)
            foreach (var s in sets.Values)
            {
                TexSet best = null;
                foreach (var o in sets.Values)
                    if (o != s && s.name.StartsWith(o.name) && (best == null || o.name.Length > best.name.Length)) best = o;
                if (best == null) continue;
                foreach (var k in new[] { "nor_gl", "rough", "metal", "ao", "mask" })
                    if (!s.maps.ContainsKey(k) && best.maps.TryGetValue(k, out var bp)) s.maps[k] = bp;
            }
            return sets;
        }

        static TexSet MatchSet(Dictionary<string, TexSet> sets, string matName)
        {
            if (sets.Count == 0) return null;
            string mn = (matName ?? "").Replace(" (Instance)", "").Trim();
            if (sets.TryGetValue(mn, out var s)) return s;
            TexSet best = null; int bestLen = -1;
            foreach (var kv in sets)
            {
                string a = kv.Key.ToLowerInvariant(), b = mn.ToLowerInvariant();
                if (a.Contains("glass") != b.Contains("glass")) continue;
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
            bool restore = false; TextureImporter ti = null; TextureImporterCompression oldComp = TextureImporterCompression.Compressed; bool oldReadable = false;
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
                    oldComp = ti.textureCompression; oldReadable = ti.isReadable;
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
            catch (Exception e) { Debug.LogWarning("[StopsSetup] read " + path + ": " + e.Message); return null; }
            finally
            {
                if (ext == ".jpg" || ext == ".png") { if (t) UnityEngine.Object.DestroyImmediate(t); }
                if (restore && ti != null) { ti.isReadable = oldReadable; ti.textureCompression = oldComp; ti.SaveAndReimport(); }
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
            string src = (srcMatName ?? model).Replace(" (Instance)", "").Trim();
            string lower = src.ToLowerInvariant();
            var sets = ScanSets($"{Models}/{model}");
            var set = MatchSet(sets, src);
            bool isGlass = lower.Contains("glass") || lower.Contains("bulb");
            // lamp glass / bulbs of lit lamps: shared emissive material (runtime swaps to Stops_BulbOff for flicker)
            if (lit && isGlass) return AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/Stops_LampGlass.mat");
            if (isGlass && (set == null || !set.name.ToLowerInvariant().Contains("glass")))
                return AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/Stops_DirtyGlass.mat");

            string key = model + "|" + (set != null ? set.name : src);
            if (propMatCache.TryGetValue(key, out var cached) && cached) return cached;
            string matName = set != null ? set.name : src;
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
                    m.SetColor("_EmissiveColor", new Color(10f, 9f, 7.5f, 1f));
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
                if (n.StartsWith("*")) { if (name.EndsWith(n.Substring(1))) return true; }
                else if (n.EndsWith("*")) { if (name.StartsWith(n.Substring(0, n.Length - 1))) return true; }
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

        static int LodIndex(string name)
        {
            int i = name.LastIndexOf("_LOD", StringComparison.OrdinalIgnoreCase);
            if (i < 0) return 0;
            int.TryParse(name.Substring(i + 4), out int v);
            return v;
        }

        static bool BuildPrefab(Spec s)
        {
            string fbx = $"{Models}/{s.model}/{s.model}.fbx";
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            if (src == null) { Debug.LogWarning("[StopsSetup] missing model " + fbx); return false; }
            var inst = UnityEngine.Object.Instantiate(src);
            inst.transform.position = Vector3.zero; inst.transform.rotation = Quaternion.identity;
            var full = RendererBounds(inst);
            Vector3 raw = full.size;

            // uniform scale from the largest dimension; orientation from which raw axis matches the real height
            float realMax = Mathf.Max(s.dims.x, Mathf.Max(s.dims.y, s.dims.z));
            float rawMax = Mathf.Max(raw.x, Mathf.Max(raw.y, raw.z));
            float factor = rawMax > 1e-4f ? realMax / rawMax : 1f;
            float h = s.dims.z;
            float eY = Mathf.Abs(raw.y * factor - h) / h, eZ = Mathf.Abs(raw.z * factor - h) / h, eX = Mathf.Abs(raw.x * factor - h) / h;
            Quaternion fix = Quaternion.identity; string orient = "Y-up";
            if (eY > 0.06f)
            {
                if (eZ <= eX) { fix = Quaternion.Euler(-90f, 0f, 0f); orient = "Z-up(fixed)"; }
                else { fix = Quaternion.Euler(0f, 0f, 90f); orient = "X-up(fixed)"; }
            }

            var root = new GameObject(s.name);
            var model = new GameObject("model");
            model.transform.SetParent(root.transform, false);
            var renderers = new List<Renderer>();
            var lodBuckets = new SortedDictionary<int, List<Renderer>>();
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
                int count = Mathf.Max(1, Mathf.Max(mats.Length, mesh.subMeshCount));
                var nm = new Material[count];
                for (int i = 0; i < nm.Length; i++)
                {
                    string mn = i < mats.Length && mats[i] ? mats[i].name : null;
                    if (mn == null) mn = mesh.subMeshCount > 1 ? r.gameObject.name : s.model;
                    nm[i] = PropMat(s.model, mn, s.lit);
                }
                mr.sharedMaterials = nm;
                mr.shadowCastingMode = s.shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                renderers.Add(mr);
                if (s.lods)
                {
                    int li = LodIndex(r.gameObject.name);
                    if (!lodBuckets.TryGetValue(li, out var lst)) { lst = new List<Renderer>(); lodBuckets[li] = lst; }
                    lst.Add(mr);
                }
            }
            UnityEngine.Object.DestroyImmediate(inst);
            if (renderers.Count == 0) { UnityEngine.Object.DestroyImmediate(root); Debug.LogWarning("[StopsSetup] no nodes for " + s.name); return false; }

            model.transform.localRotation = fix;
            model.transform.localScale = Vector3.one * factor;
            var b = RendererBounds(root);
            model.transform.localPosition = new Vector3(-b.center.x, -b.min.y, -b.center.z);
            b = RendererBounds(root);

            var lod = root.AddComponent<LODGroup>();
            if (s.lods && lodBuckets.Count > 1)
            {
                var lods = new List<LOD>();
                int n = lodBuckets.Count, k = 0;
                float[] th = { 0.25f, 0.12f, 0.05f, 0.02f, 0.008f };
                foreach (var kv in lodBuckets)
                {
                    float t = k < th.Length ? th[k] : th[th.Length - 1] * 0.5f;
                    if (k == n - 1) t = Mathf.Min(t, s.cull);
                    lods.Add(new LOD(t, kv.Value.ToArray()));
                    k++;
                }
                lod.SetLODs(lods.ToArray());
            }
            else lod.SetLODs(new[] { new LOD(s.cull, renderers.ToArray()) });
            lod.RecalculateBounds();

            if (s.col)
            {
                var bc = root.AddComponent<BoxCollider>();
                bc.center = b.center; bc.size = b.size;
            }

            string path = $"{Res}/{s.name}.prefab";
            PrefabUtility.SaveAsPrefabAsset(root, path);
            UnityEngine.Object.DestroyImmediate(root);
            Debug.Log($"[StopsSetup] prefab {s.name}: {orient} factor {factor:F3} size {b.size.x:F2}x{b.size.y:F2}x{b.size.z:F2} raw {raw.x:F2},{raw.y:F2},{raw.z:F2} renderers {renderers.Count}");
            return true;
        }
    }
}
