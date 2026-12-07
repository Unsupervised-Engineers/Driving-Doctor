// OWNER: Roadside agent (phase 2b). Bakes procedural sign/decal textures (RoadsideTex) to Resources/Roadside/Tex, builds HDRP
// Lit + HDRP/Decal materials (Resources/Roadside/Materials) and prop prefabs (Resources/Roadside/*.prefab) from the CC0
// Poly Haven downloads in Assets/Art/Roadside. Idempotent; never exits the editor.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Rendering.HighDefinition;
using UnityEngine;
using UnityEngine.Rendering;

namespace DarkRoad.EditorTools
{
    public static class RoadsideSetup
    {
        const string Art = "Assets/Art/Roadside";
        const string Res = "Assets/Resources/Roadside";
        const string MatDir = "Assets/Resources/Roadside/Materials";
        const string TexDir = "Assets/Resources/Roadside/Tex";

        [MenuItem("DarkRoad/Roadside Setup")]
        public static void Run()
        {
            EnsureFolder(Res); EnsureFolder(MatDir); EnsureFolder(TexDir);
            ImportArtSettings();
            BakeTextures();
            AssetDatabase.Refresh();
            BuildMaterials();
            int ok = 0;
            if (BuildPrefab("covered_car", 1.411f, true)) ok++;
            if (BuildPrefab("concrete_road_barrier_02", 1.112f, true)) ok++;
            if (BuildPrefab("old_tyre", 0.6f, false)) ok++;
            AssetDatabase.SaveAssets();
            Debug.Log("[RoadsideSetup] done, prefabs " + ok + "/3");
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        static void ImportArtSettings()
        {
            if (!Directory.Exists(Art)) return;
            foreach (var f in Directory.GetFiles(Art, "*.*", SearchOption.AllDirectories))
            {
                string p = f.Replace('\\', '/');
                string ext = Path.GetExtension(p).ToLowerInvariant();
                if (ext == ".fbx")
                {
                    var mi = AssetImporter.GetAtPath(p) as ModelImporter; if (mi == null) continue;
                    bool ch = false;
                    if (mi.materialImportMode != ModelImporterMaterialImportMode.None) { mi.materialImportMode = ModelImporterMaterialImportMode.None; ch = true; }
                    if (mi.isReadable) { mi.isReadable = false; ch = true; }
                    if (mi.importAnimation) { mi.importAnimation = false; ch = true; }
                    if (mi.importCameras || mi.importLights) { mi.importCameras = false; mi.importLights = false; ch = true; }
                    if (mi.animationType != ModelImporterAnimationType.None) { mi.animationType = ModelImporterAnimationType.None; ch = true; }
                    if (ch) mi.SaveAndReimport();
                    continue;
                }
                if (ext != ".jpg" && ext != ".png" && ext != ".exr") continue;
                var ti = AssetImporter.GetAtPath(p) as TextureImporter; if (ti == null) continue;
                string n = Path.GetFileNameWithoutExtension(p).ToLowerInvariant();
                bool normal = n.Contains("_nor_gl"), linear = n.Contains("_mask") || n.Contains("_rough") || n.Contains("_metal") || n.Contains("_disp");
                bool c = false;
                if (normal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; c = true; }
                if (!normal && linear && ti.sRGBTexture) { ti.sRGBTexture = false; c = true; }
                if (ti.maxTextureSize != 1024) { ti.maxTextureSize = 1024; c = true; }
                if (ti.anisoLevel < 4) { ti.anisoLevel = 4; c = true; }
                if (c) ti.SaveAndReimport();
            }
        }

        // ------------------------------------------------------------------ baked procedural textures
        enum Kind { Color, ColorAlpha, Normal, Linear }

        static void WritePng(string name, Texture2D t, Kind kind, int maxSize)
        {
            string path = $"{TexDir}/{name}.png";
            File.WriteAllBytes(path, t.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) return;
            ti.textureType = kind == Kind.Normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = kind == Kind.Color || kind == Kind.ColorAlpha;
            ti.alphaSource = kind == Kind.Color ? TextureImporterAlphaSource.None : TextureImporterAlphaSource.FromInput;
            ti.alphaIsTransparency = kind == Kind.ColorAlpha;
            ti.wrapMode = name.StartsWith("cone") ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            ti.mipmapEnabled = true; ti.anisoLevel = 8; ti.maxTextureSize = maxSize;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.SaveAndReimport();
        }

        static void BakeTextures()
        {
            foreach (var id in RoadsideTex.SignIds)
            {
                string key = id == "mile" ? "mile_7.2" : id;
                var c = RoadsideTex.SignCanvas(key);
                WritePng("sign_" + id, c.ToTex(false, true), Kind.Color, 512);
            }
            WritePng("cone_bands", RoadsideTex.ConeBands(true), Kind.Color, 256);
            foreach (var id in RoadsideTex.DecalIds)
            {
                RoadsideTex.Decal(id, 512, true, out var a, out var n, out var m);
                WritePng($"decal_{id}_a", a, Kind.ColorAlpha, 512);
                WritePng($"decal_{id}_n", n, Kind.Normal, 512);
                WritePng($"decal_{id}_m", m, Kind.Linear, 512);
            }
        }

        // ------------------------------------------------------------------ materials
        static Texture2D T(string path) => AssetDatabase.LoadAssetAtPath<Texture2D>(path);

        static Material SaveMat(string name, string shader, Action<Material> setup)
        {
            string path = $"{MatDir}/{name}.mat";
            var sh = Shader.Find(shader);
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool isNew = m == null;
            if (isNew) m = new Material(sh); else if (m.shader != sh) m.shader = sh;
            m.name = name;
            try { setup(m); } catch (Exception e) { Debug.LogWarning("[RoadsideSetup] mat " + name + ": " + e.Message); }
            if (shader == "HDRP/Lit") m.enableInstancing = true;
            try { HDShaderUtils.ResetMaterialKeywords(m); } catch (Exception e) { Debug.LogWarning("[RoadsideSetup] keywords " + name + ": " + e.Message); }
            if (isNew) AssetDatabase.CreateAsset(m, path);
            EditorUtility.SetDirty(m);
            return m;
        }

        static void Surface(string name, string tex, Color tint, float smoothMax, float metalMax)
        {
            string b = $"{Art}/Tex/{tex}";
            SaveMat(name, "HDRP/Lit", m =>
            {
                m.SetColor("_BaseColor", tint);
                m.SetTexture("_BaseColorMap", T(b + "_diff.jpg"));
                var nor = T(b + "_nor_gl.jpg"); if (nor) { m.SetTexture("_NormalMap", nor); m.SetFloat("_NormalScale", 1f); }
                var mask = T(b + "_mask.png");
                if (mask)
                {
                    m.SetTexture("_MaskMap", mask);
                    m.SetFloat("_MetallicRemapMin", 0f); m.SetFloat("_MetallicRemapMax", metalMax);
                    m.SetFloat("_SmoothnessRemapMin", 0.05f); m.SetFloat("_SmoothnessRemapMax", smoothMax);
                    m.SetFloat("_AORemapMin", 0f); m.SetFloat("_AORemapMax", 1f);
                }
                else { m.SetFloat("_Smoothness", smoothMax * 0.6f); m.SetFloat("_Metallic", metalMax * 0.5f); }
            });
        }

        static void Plain(string name, Color c, float smooth, float metal = 0f)
        {
            SaveMat(name, "HDRP/Lit", m => { m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal); });
        }

        static void Emissive(string name, Color baseC, Color emis, float nits)
        {
            SaveMat(name, "HDRP/Lit", m =>
            {
                m.SetColor("_BaseColor", baseC); m.SetFloat("_Smoothness", 0.85f); m.SetFloat("_Metallic", 0f);
                m.SetFloat("_UseEmissiveIntensity", 0f);
                Color e = emis.linear * nits; e.a = 1f;
                m.SetColor("_EmissiveColor", e); m.SetColor("_EmissiveColorLDR", emis); m.SetFloat("_EmissiveIntensity", nits);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            });
        }

        static void BuildMaterials()
        {
            Surface("RS_Guardrail", "metal_plate", new Color(0.86f, 0.88f, 0.9f), 0.78f, 1f);
            Surface("RS_SteelPost", "metal_plate", new Color(0.55f, 0.56f, 0.57f), 0.6f, 1f);
            Surface("RS_SignPost", "metal_plate", new Color(0.72f, 0.73f, 0.74f), 0.65f, 1f);
            Surface("RS_SignBack", "metal_plate", new Color(0.62f, 0.63f, 0.64f), 0.6f, 1f);
            Surface("RS_Transformer", "metal_plate", new Color(0.45f, 0.48f, 0.48f), 0.55f, 0.8f);
            Surface("RS_Wood", "rough_wood", new Color(0.42f, 0.34f, 0.27f), 0.35f, 0f);
            Surface("RS_Concrete", "rusty_metal_02", new Color(0.6f, 0.6f, 0.58f), 0.3f, 0f);
            Plain("RS_DelineatorWhite", new Color(0.78f, 0.78f, 0.76f), 0.5f);
            Plain("RS_DelineatorBlack", new Color(0.025f, 0.025f, 0.025f), 0.4f);
            Plain("RS_Wire", new Color(0.018f, 0.018f, 0.02f), 0.55f, 0.3f);
            Plain("RS_Insulator", new Color(0.18f, 0.32f, 0.28f), 0.92f);
            Plain("RS_ConeBase", new Color(0.03f, 0.03f, 0.03f), 0.3f);
            Emissive("RS_ReflectorWhite", new Color(0.75f, 0.78f, 0.8f), new Color(0.85f, 0.9f, 1f), 0.5f);
            Emissive("RS_ReflectorAmber", new Color(0.7f, 0.35f, 0.05f), new Color(1f, 0.5f, 0.08f), 0.5f);
            Emissive("RS_AmberLens", new Color(0.8f, 0.4f, 0.05f), new Color(1f, 0.55f, 0.1f), 9f);
            SaveMat("RS_Cone", "HDRP/Lit", m =>
            {
                m.SetColor("_BaseColor", Color.white); m.SetTexture("_BaseColorMap", T($"{TexDir}/cone_bands.png"));
                m.SetFloat("_Smoothness", 0.5f); m.SetFloat("_Metallic", 0f);
            });
            foreach (var id in RoadsideTex.SignIds)
            {
                var tex = T($"{TexDir}/sign_{id}.png");
                SaveMat("RS_Sign_" + id, "HDRP/Lit", m =>
                {
                    m.SetColor("_BaseColor", Color.white); m.SetTexture("_BaseColorMap", tex);
                    m.SetFloat("_Smoothness", 0.55f); m.SetFloat("_Metallic", 0f);
                    m.SetTexture("_EmissiveColorMap", tex);
                    m.SetFloat("_UseEmissiveIntensity", 0f);
                    m.SetColor("_EmissiveColor", Color.black); m.SetColor("_EmissiveColorLDR", Color.white);
                });
            }
            string[] order = { "crack", "patch", "oil", "skid", "leaves", "puddle" };
            foreach (var id in RoadsideTex.DecalIds)
            {
                SaveMat("RS_Decal_" + id, "HDRP/Decal", m =>
                {
                    m.SetColor("_BaseColor", Color.white);
                    m.SetTexture("_BaseColorMap", T($"{TexDir}/decal_{id}_a.png"));
                    m.SetTexture("_NormalMap", T($"{TexDir}/decal_{id}_n.png"));
                    m.SetTexture("_MaskMap", T($"{TexDir}/decal_{id}_m.png"));
                    m.SetFloat("_DecalBlend", 1f);
                    m.SetFloat("_NormalBlendSrc", 0f);   // mask map blue
                    m.SetFloat("_MaskBlendSrc", 0f);     // mask map blue
                    m.SetFloat("_DecalMaskMapBlueScale", 1f);
                    m.SetFloat("_AffectAlbedo", 1f); m.SetFloat("_AffectNormal", 1f); m.SetFloat("_AffectSmoothness", 1f);
                    m.SetFloat("_AffectMetal", 0f); m.SetFloat("_AffectAO", 0f); m.SetFloat("_AffectEmission", 0f);
                    m.SetFloat("_SmoothnessRemapMin", 0f); m.SetFloat("_SmoothnessRemapMax", 1f);

                    m.SetInteger("_DrawOrder", Array.IndexOf(order, id));
                    m.enableInstancing = true;
                });
            }
        }

        // ------------------------------------------------------------------ prop prefabs
        static Color[] LoadPixels(string path, int w, int h)
        {
            if (path == null) return null;
            var ti = AssetImporter.GetAtPath(path) as TextureImporter; if (ti == null) return null;
            bool restore = false; var oldComp = ti.textureCompression;
            try
            {
                if (!ti.isReadable || ti.textureCompression != TextureImporterCompression.Uncompressed)
                { ti.isReadable = true; ti.textureCompression = TextureImporterCompression.Uncompressed; ti.SaveAndReimport(); restore = true; }
                var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path); if (t == null) return null;
                var o = new Color[w * h];
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) o[y * w + x] = t.GetPixelBilinear((x + 0.5f) / w, (y + 0.5f) / h);
                return o;
            }
            catch (Exception e) { Debug.LogWarning("[RoadsideSetup] read " + path + ": " + e.Message); return null; }
            finally { if (restore) { ti.isReadable = false; ti.textureCompression = oldComp; ti.SaveAndReimport(); } }
        }

        static string Find(string dir, string token)
        {
            if (!Directory.Exists(dir)) return null;
            foreach (var f in Directory.GetFiles(dir, "*.*", SearchOption.AllDirectories))
            {
                string n = Path.GetFileName(f).ToLowerInvariant();
                if (n.EndsWith(".meta")) continue;
                if (n.Contains(token)) return f.Replace('\\', '/');
            }
            return null;
        }

        static Material PropMat(string model)
        {
            string dir = $"{Art}/{model}";
            string diff = Find(dir, "_diff_"), nor = Find(dir, "_nor_gl_"), rough = Find(dir, "_rough_"), metal = Find(dir, "_metal_");
            string maskPath = $"{dir}/textures/{model}_mask_gen.png";
            if (!File.Exists(maskPath) && (rough != null || metal != null))
            {
                int w = 512, h = 512;
                var rp = LoadPixels(rough, w, h); var mp = LoadPixels(metal, w, h);
                var t = new Texture2D(w, h, TextureFormat.RGBA32, false, true); var px = new Color[w * h];
                for (int i = 0; i < px.Length; i++) px[i] = new Color(mp != null ? mp[i].r : 0f, 1f, 1f, rp != null ? 1f - rp[i].r : 0.4f);
                t.SetPixels(px);
                Directory.CreateDirectory(Path.GetDirectoryName(maskPath));
                File.WriteAllBytes(maskPath, t.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(t);
                AssetDatabase.ImportAsset(maskPath);
                var ti = AssetImporter.GetAtPath(maskPath) as TextureImporter;
                if (ti != null) { ti.sRGBTexture = false; ti.maxTextureSize = 512; ti.SaveAndReimport(); }
            }
            return SaveMat("RS_Prop_" + model, "HDRP/Lit", m =>
            {
                m.SetColor("_BaseColor", model == "covered_car" ? new Color(0.75f, 0.75f, 0.75f) : Color.white);
                if (diff != null) m.SetTexture("_BaseColorMap", T(diff));
                if (nor != null) { m.SetTexture("_NormalMap", T(nor)); m.SetFloat("_NormalScale", 1f); }
                var mask = File.Exists(maskPath) ? T(maskPath) : null;
                if (mask)
                {
                    m.SetTexture("_MaskMap", mask);
                    m.SetFloat("_MetallicRemapMin", 0f); m.SetFloat("_MetallicRemapMax", 1f);
                    m.SetFloat("_SmoothnessRemapMin", 0f); m.SetFloat("_SmoothnessRemapMax", 1f);
                    m.SetFloat("_AORemapMin", 0f); m.SetFloat("_AORemapMax", 1f);
                }
                else m.SetFloat("_Smoothness", 0.3f);
            });
        }

        static Bounds RB(GameObject g)
        {
            var rs = g.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(g.transform.position, Vector3.zero);
            var b = rs[0].bounds; for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            return b;
        }

        static bool BuildPrefab(string model, float height, bool collider)
        {
            string fbx = $"{Art}/{model}/{model}.fbx";
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            if (src == null) { Debug.LogWarning("[RoadsideSetup] missing model " + fbx); return false; }
            var mat = PropMat(model);
            var inst = UnityEngine.Object.Instantiate(src);
            inst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var full = RB(inst);
            float factor = full.size.y > 1e-4f ? height / full.size.y : 1f;
            var rootGo = new GameObject(model);
            var mdl = new GameObject("model"); mdl.transform.SetParent(rootGo.transform, false);
            var rends = new List<Renderer>();
            foreach (var r in inst.GetComponentsInChildren<Renderer>())
            {
                Mesh mesh = null;
                if (r is MeshRenderer) { var mf = r.GetComponent<MeshFilter>(); if (mf) mesh = mf.sharedMesh; }
                else if (r is SkinnedMeshRenderer smr) mesh = smr.sharedMesh;
                if (mesh == null) continue;
                var c = new GameObject(r.gameObject.name); c.transform.SetParent(mdl.transform, false);
                c.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation);
                c.transform.localScale = r.transform.lossyScale;
                c.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = c.AddComponent<MeshRenderer>();
                var mats = new Material[Mathf.Max(1, mesh.subMeshCount)];
                for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                mr.sharedMaterials = mats;
                mr.shadowCastingMode = ShadowCastingMode.On;
                rends.Add(mr);
            }
            UnityEngine.Object.DestroyImmediate(inst);
            if (rends.Count == 0) { UnityEngine.Object.DestroyImmediate(rootGo); return false; }
            mdl.transform.localScale = Vector3.one * factor;
            var b = RB(rootGo);
            mdl.transform.localPosition = new Vector3(-b.center.x, -b.min.y, -b.center.z);
            b = RB(rootGo);
            if (collider) { var bc = rootGo.AddComponent<BoxCollider>(); bc.center = b.center; bc.size = b.size * 0.96f; }
            var lod = rootGo.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(0.012f, rends.ToArray()) });
            lod.RecalculateBounds();
            PrefabUtility.SaveAsPrefabAsset(rootGo, $"{Res}/{model}.prefab");
            UnityEngine.Object.DestroyImmediate(rootGo);
            Debug.Log($"[RoadsideSetup] prefab {model}: factor {factor:F3} size {b.size.x:F2}x{b.size.y:F2}x{b.size.z:F2}");
            return true;
        }
    }
}
