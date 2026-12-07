// OWNER: Creature agent. Builds the creature assets: procedural tileable skin/strap textures (Assets/Art/Creature/Tex),
// HDRP/Lit materials (skin = Subsurface Scattering with HDRP's Skin diffusion profile, wet specular),
// skinned meshes + prefabs in Assets/Resources/Creature. Idempotent; never exits the editor.
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Rendering.HighDefinition;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using CM = DarkRoad.CreatureMeshBuilder;

namespace DarkRoad.EditorTools
{
    public static class CreatureSetup
    {
        const string TexDir = "Assets/Art/Creature/Tex";
        const string Res = "Assets/Resources/Creature";
        const string MatDir = "Assets/Resources/Creature/Materials";
        const string SkinProfilePath = "Packages/com.unity.render-pipelines.high-definition/Runtime/RenderPipelineResources/SkinDiffusionProfile.asset";

        [MenuItem("DarkRoad/Creature Setup")]
        public static void Run()
        {
            Ensure("Assets/Art"); Ensure("Assets/Art/Creature"); Ensure(TexDir); Ensure("Assets/Resources"); Ensure(Res); Ensure(MatDir);

            // ---- textures ----
            bool force = Environment.GetCommandLineArgs().Length > 0 && Array.IndexOf(Environment.GetCommandLineArgs(), "-creatureRegen") >= 0;
            if (force || !File.Exists(TexDir + "/creature_skin_albedo.png")) GenSkin(1024);
            if (force || !File.Exists(TexDir + "/creature_strap_albedo.png")) GenStrap(512);
            AssetDatabase.Refresh();
            Import(TexDir + "/creature_skin_albedo.png", false, true);
            Import(TexDir + "/creature_skin_normal.png", true, false);
            Import(TexDir + "/creature_skin_mask.png", false, false);
            Import(TexDir + "/creature_strap_albedo.png", false, true);
            Import(TexDir + "/creature_strap_normal.png", true, false);
            Import(TexDir + "/creature_strap_mask.png", false, false);

            // ---- materials ----
            var profile = AssetDatabase.LoadAssetAtPath<DiffusionProfileSettings>(SkinProfilePath);
            if (profile == null) Debug.LogWarning("[CreatureSetup] Skin diffusion profile not found; skin falls back to standard Lit");

            var skin = Lit("CreatureSkin", Color.white, TexDir + "/creature_skin_albedo.png", TexDir + "/creature_skin_normal.png", TexDir + "/creature_skin_mask.png",
                           0.42f, 0.93f, 1.35f);
            if (profile != null)
            {
                HDMaterial.SetMaterialType(skin, MaterialId.LitSSS);
                HDMaterial.SetDiffusionProfile(skin, profile);
                skin.SetFloat("_SubsurfaceMask", 0.85f);
                skin.SetFloat("_Thickness", 0.35f);
            }
            Finish(skin);

            var strap = Lit("CreatureStrap", new Color(0.85f, 0.82f, 0.78f), TexDir + "/creature_strap_albedo.png", TexDir + "/creature_strap_normal.png",
                            TexDir + "/creature_strap_mask.png", 0.15f, 0.6f, 1f);
            Finish(strap);
            var bone = Lit("CreatureBone", new Color(0.62f, 0.56f, 0.42f), null, null, null, 0.55f, 0.55f, 1f);
            bone.SetFloat("_Smoothness", 0.62f);
            Finish(bone);
            var mouth = Lit("CreatureMouth", new Color(0.16f, 0.025f, 0.03f), null, null, null, 0.85f, 0.85f, 1f);
            mouth.SetFloat("_Smoothness", 0.88f);
            Finish(mouth);
            var implant = Emissive("CreatureImplant", new Color(1f, 0.08f, 0.04f), 40f);
            var eyes = Emissive("CreatureEyes", new Color(1f, 0.86f, 0.62f), 14f);
            eyes.SetFloat("_Smoothness", 0.95f);
            Finish(eyes);

            // ---- meshes + prefabs ----
            for (int v = 0; v < 2; v++)
            {
                bool blind = v == 1;
                string tag = blind ? "Blind" : "Chase";
                Mesh mesh = CM.Build(blind);
                string meshPath = Res + "/CreatureMesh_" + tag + ".asset";
                var existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
                if (existing != null) { EditorUtility.CopySerialized(mesh, existing); mesh = existing; EditorUtility.SetDirty(existing); }
                else AssetDatabase.CreateAsset(mesh, meshPath);

                var mats = blind ? new[] { skin, strap, bone, mouth, implant } : new[] { skin, strap, bone, mouth, implant, eyes };
                var rig = DarkRoad.CreatureRig.Build(null, blind, mesh, mats);
                PrefabUtility.SaveAsPrefabAsset(rig.gameObject, Res + "/Creature_" + tag + ".prefab");
                UnityEngine.Object.DestroyImmediate(rig.gameObject);
                Debug.Log("[CreatureSetup] " + tag + ": " + mesh.vertexCount + " verts, " + (TriCount(mesh)) + " tris");
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[CreatureSetup] done (SSS profile " + (profile != null ? "Skin" : "none") + ")");
        }

        static int TriCount(Mesh m) { int n = 0; for (int i = 0; i < m.subMeshCount; i++) n += (int)m.GetIndexCount(i) / 3; return n; }

        static void Ensure(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        static void Import(string path, bool normal, bool srgb)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) return;
            bool dirty = false;
            var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (ti.textureType != type) { ti.textureType = type; dirty = true; }
            if (!normal && ti.sRGBTexture != srgb) { ti.sRGBTexture = srgb; dirty = true; }
            if (ti.wrapMode != TextureWrapMode.Repeat) { ti.wrapMode = TextureWrapMode.Repeat; dirty = true; }
            if (ti.maxTextureSize != 1024) { ti.maxTextureSize = 1024; dirty = true; }
            if (!ti.mipmapEnabled) { ti.mipmapEnabled = true; dirty = true; }
            if (ti.anisoLevel != 4) { ti.anisoLevel = 4; dirty = true; }
            if (dirty) ti.SaveAndReimport();
        }

        static Material LoadOrCreate(string name)
        {
            string path = MatDir + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var sh = Shader.Find("HDRP/Lit");
            if (m == null) { m = new Material(sh) { name = name }; AssetDatabase.CreateAsset(m, path); }
            else if (m.shader != sh) m.shader = sh;
            return m;
        }

        static Material Lit(string name, Color tint, string albedo, string normal, string mask, float smin, float smax, float nscale)
        {
            var m = LoadOrCreate(name);
            m.SetColor("_BaseColor", tint);
            m.SetTexture("_BaseColorMap", albedo != null ? AssetDatabase.LoadAssetAtPath<Texture2D>(albedo) : null);
            var n = normal != null ? AssetDatabase.LoadAssetAtPath<Texture2D>(normal) : null;
            m.SetTexture("_NormalMap", n);
            m.SetFloat("_NormalScale", nscale);
            var mk = mask != null ? AssetDatabase.LoadAssetAtPath<Texture2D>(mask) : null;
            m.SetTexture("_MaskMap", mk);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_SmoothnessRemapMin", smin);
            m.SetFloat("_SmoothnessRemapMax", smax);
            m.SetFloat("_AORemapMin", 0.25f);
            m.SetFloat("_AORemapMax", 1f);
            m.SetFloat("_Smoothness", (smin + smax) * 0.5f);
            HDMaterial.SetMaterialType(m, MaterialId.LitStandard);
            return m;
        }

        static Material Emissive(string name, Color c, float intensity)
        {
            var m = LoadOrCreate(name);
            m.SetColor("_BaseColor", c * 0.3f);
            m.SetTexture("_BaseColorMap", null); m.SetTexture("_NormalMap", null); m.SetTexture("_MaskMap", null);
            m.SetFloat("_Smoothness", 0.8f);
            m.SetFloat("_UseEmissiveIntensity", 0f);
            Color e = c.linear * intensity; e.a = 1f;
            m.SetColor("_EmissiveColor", e);
            m.SetColor("_EmissiveColorLDR", c);
            m.SetFloat("_EmissiveIntensity", intensity);
            HDMaterial.SetMaterialType(m, MaterialId.LitStandard);
            Finish(m);
            return m;
        }

        static void Finish(Material m)
        {
            try { HDShaderUtils.ResetMaterialKeywords(m); } catch (Exception e) { Debug.LogWarning("[CreatureSetup] keywords " + m.name + ": " + e.Message); }
            EditorUtility.SetDirty(m);
        }

        // =====================================================================================================
        // procedural tileable textures
        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xffffff) / 16777215f;
            }
        }

        static float VNoise(float x, float y, int px, int py, int seed)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float fx = x - xi, fy = y - yi;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            int x0 = ((xi % px) + px) % px, x1 = (x0 + 1) % px, y0 = ((yi % py) + py) % py, y1 = (y0 + 1) % py;
            float a = Hash(x0, y0, seed), b = Hash(x1, y0, seed), c = Hash(x0, y1, seed), d = Hash(x1, y1, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        /// fBm on the unit torus (u,v in 0..1), base lattice period px x py.
        static float Fbm(float u, float v, int px, int py, int oct, int seed, float gain = 0.5f)
        {
            float sum = 0f, amp = 1f, norm = 0f;
            for (int o = 0; o < oct; o++)
            {
                int qx = px << o, qy = py << o;
                sum += amp * VNoise(u * qx, v * qy, qx, qy, seed + o * 31);
                norm += amp; amp *= gain;
            }
            return sum / norm;
        }

        static void GenSkin(int S)
        {
            var height = new float[S * S];
            var albedo = new Color[S * S];
            var mask = new Color[S * S];
            Color baseC = new Color(0.67f, 0.65f, 0.61f), bruise = new Color(0.47f, 0.4f, 0.45f), green = new Color(0.56f, 0.6f, 0.52f),
                  vein = new Color(0.32f, 0.37f, 0.47f), raw = new Color(0.62f, 0.42f, 0.4f);
            for (int y = 0; y < S; y++)
            {
                float v = y / (float)S;
                for (int x = 0; x < S; x++)
                {
                    float u = x / (float)S;
                    float blot = Fbm(u, v, 3, 3, 5, 11);
                    float blot2 = Fbm(u, v, 5, 5, 4, 23);
                    // domain-warped ridged noise -> veins
                    float wu = u + (Fbm(u, v, 4, 4, 3, 41) - 0.5f) * 0.12f, wv = v + (Fbm(u, v, 4, 4, 3, 53) - 0.5f) * 0.12f;
                    float vn = Fbm(Mathf.Repeat(wu, 1f), Mathf.Repeat(wv, 1f), 3, 6, 4, 67);
                    float veins = Mathf.Pow(1f - Mathf.Abs(2f * vn - 1f), 14f) * Mathf.SmoothStep(0f, 1f, (Fbm(u, v, 2, 2, 3, 79) - 0.35f) * 3f);
                    float pores = Fbm(u, v, 96, 96, 2, 97);
                    float wrinkle = Mathf.Pow(1f - Mathf.Abs(2f * Fbm(u, v, 6, 28, 3, 113) - 1f), 5f);
                    float spots = Mathf.SmoothStep(0.72f, 0.82f, Fbm(u, v, 24, 24, 2, 131));

                    Color c = baseC;
                    c = Color.Lerp(c, green, Mathf.SmoothStep(0.4f, 0.7f, blot2) * 0.6f);
                    c = Color.Lerp(c, bruise, Mathf.SmoothStep(0.55f, 0.8f, blot) * 0.75f);
                    c = Color.Lerp(c, raw, Mathf.SmoothStep(0.68f, 0.85f, blot2 * blot * 1.6f) * 0.5f);
                    c = Color.Lerp(c, vein, veins * 0.7f);
                    c *= 0.9f + 0.2f * pores - 0.12f * spots - 0.1f * wrinkle;
                    c.a = 1f;
                    albedo[y * S + x] = c;

                    height[y * S + x] = pores * 0.35f - wrinkle * 0.5f + veins * 0.7f - spots * 0.15f + blot * 0.15f;
                    float wet = Mathf.SmoothStep(0.3f, 0.75f, Fbm(u, v, 4, 4, 4, 151));
                    float smooth = Mathf.Clamp01(0.45f + 0.5f * wet - 0.25f * wrinkle - 0.1f * pores);
                    float ao = Mathf.Clamp01(1f - 0.6f * wrinkle - 0.2f * (1f - pores));
                    mask[y * S + x] = new Color(0f, ao, 0f, smooth);
                }
            }
            Write(TexDir + "/creature_skin_albedo.png", S, albedo);
            Write(TexDir + "/creature_skin_normal.png", S, NormalFromHeight(height, S, 5f));
            Write(TexDir + "/creature_skin_mask.png", S, mask);
        }

        static void GenStrap(int S)
        {
            var height = new float[S * S];
            var albedo = new Color[S * S];
            var mask = new Color[S * S];
            Color baseC = new Color(0.3f, 0.25f, 0.19f), dark = new Color(0.12f, 0.1f, 0.08f), worn = new Color(0.45f, 0.4f, 0.33f);
            for (int y = 0; y < S; y++)
            {
                float v = y / (float)S;
                for (int x = 0; x < S; x++)
                {
                    float u = x / (float)S;
                    float weave = (Mathf.Sin(u * Mathf.PI * 2f * 48f) * Mathf.Sin(v * Mathf.PI * 2f * 48f)) * 0.5f + 0.5f;
                    float stain = Fbm(u, v, 3, 3, 5, 7);
                    float scratch = Mathf.Pow(1f - Mathf.Abs(2f * Fbm(u, v, 2, 24, 3, 19) - 1f), 18f);
                    float stitch = (Mathf.Abs(u * 8f - Mathf.Round(u * 8f)) < 0.02f && Mathf.Repeat(v * 64f, 1f) < 0.6f) ? 1f : 0f;
                    Color c = Color.Lerp(baseC, dark, Mathf.SmoothStep(0.45f, 0.75f, stain));
                    c = Color.Lerp(c, worn, scratch * 0.6f);
                    c = Color.Lerp(c, new Color(0.5f, 0.47f, 0.4f), stitch * 0.7f);
                    c *= 0.9f + 0.15f * weave;
                    c.a = 1f;
                    albedo[y * S + x] = c;
                    height[y * S + x] = weave * 0.3f - scratch * 0.4f + stitch * 0.5f + stain * 0.2f;
                    float sm = Mathf.Clamp01(0.3f + 0.4f * Mathf.SmoothStep(0.5f, 0.8f, stain) - 0.2f * scratch);
                    mask[y * S + x] = new Color(0f, 1f - 0.3f * (1f - weave), 0f, sm);
                }
            }
            Write(TexDir + "/creature_strap_albedo.png", S, albedo);
            Write(TexDir + "/creature_strap_normal.png", S, NormalFromHeight(height, S, 3f));
            Write(TexDir + "/creature_strap_mask.png", S, mask);
        }

        static Color[] NormalFromHeight(float[] h, int S, float strength)
        {
            var o = new Color[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float l = h[y * S + (x - 1 + S) % S], r = h[y * S + (x + 1) % S];
                    float d = h[((y - 1 + S) % S) * S + x], u = h[((y + 1) % S) * S + x];
                    Vector3 n = new Vector3((l - r) * strength, (d - u) * strength, 1f).normalized;
                    o[y * S + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
                }
            return o;
        }

        static void Write(string path, int S, Color[] px)
        {
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false, true);
            tex.SetPixels(px);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }
    }
}
