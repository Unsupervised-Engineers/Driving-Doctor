// OWNER: Vehicle agent. Builds the HDRP materials (Resources/Vehicle/Mats) and the car model prefab
// (Resources/Vehicle/CarModel.prefab) from Assets/Art/Vehicle/Car.fbx (made by Assets/Art/Vehicle/Source/build_car.py in
// headless Blender) + CC0 Poly Haven textures. Idempotent; never exits the editor.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Rendering.HighDefinition;
using UnityEngine;

namespace DarkRoad.EditorTools
{
    public static class VehicleSetup
    {
        const string Art = "Assets/Art/Vehicle";
        const string Tex = "Assets/Art/Vehicle/Tex";
        const string Res = "Assets/Resources/Vehicle";
        const string MatDir = "Assets/Resources/Vehicle/Mats";
        const string Fbx = "Assets/Art/Vehicle/Car.fbx";
        const string PrefabPath = "Assets/Resources/Vehicle/CarModel.prefab";

        static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();

        public static void Run()
        {
            EnsureFolder(Res); EnsureFolder(MatDir);
            TextureSettings();
            ModelSettings();
            AssetDatabase.Refresh();
            BuildMaterials();
            AssetDatabase.SaveAssets();
            try { BuildPrefab(); }
            catch (Exception e) { Debug.LogError("[VehicleSetup] prefab failed: " + e); }
            AssetDatabase.SaveAssets();
            Debug.Log("[VehicleSetup] done, materials " + mats.Count);
        }

        // ------------------------------------------------------------------ utils
        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        static Texture2D T(string path) => AssetDatabase.LoadAssetAtPath<Texture2D>(path);

        static void TextureSettings()
        {
            var files = new List<string>();
            if (Directory.Exists(Tex)) files.AddRange(Directory.GetFiles(Tex, "*.*"));
            if (Directory.Exists(Res)) files.AddRange(Directory.GetFiles(Res, "*.png"));
            foreach (var f in files)
            {
                string p = f.Replace('\\', '/');
                string ext = Path.GetExtension(p).ToLowerInvariant();
                if (ext != ".jpg" && ext != ".png") continue;
                var ti = AssetImporter.GetAtPath(p) as TextureImporter;
                if (ti == null) continue;
                string n = Path.GetFileNameWithoutExtension(p).ToLowerInvariant();
                bool ch = false;
                bool normal = n.Contains("_nor_gl");
                bool linear = n.Contains("_mask") || n.Contains("cookie");
                if (normal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; ch = true; }
                if (!normal && linear && ti.sRGBTexture) { ti.sRGBTexture = false; ch = true; }
                bool clamp = n.StartsWith("gauge") || n.Contains("cookie") || n.StartsWith("glass");
                if (clamp && ti.wrapMode != TextureWrapMode.Clamp) { ti.wrapMode = TextureWrapMode.Clamp; ch = true; }
                if ((n.StartsWith("gauge") || n.StartsWith("glass")) && !ti.alphaIsTransparency) { ti.alphaIsTransparency = true; ch = true; }
                if (n.Contains("cookie") && ti.textureCompression != TextureImporterCompression.Uncompressed) { ti.textureCompression = TextureImporterCompression.Uncompressed; ch = true; }
                int max = n.StartsWith("gauge") ? 512 : 1024;
                if (ti.maxTextureSize != max) { ti.maxTextureSize = max; ch = true; }
                if (ti.anisoLevel < 8 && !clamp) { ti.anisoLevel = 8; ch = true; }
                if (ch) ti.SaveAndReimport();
            }
        }

        static void ModelSettings()
        {
            var mi = AssetImporter.GetAtPath(Fbx) as ModelImporter;
            if (mi == null) { Debug.LogWarning("[VehicleSetup] no " + Fbx); return; }
            bool ch = false;
            if (mi.isReadable) { mi.isReadable = false; ch = true; }
            if (mi.importAnimation) { mi.importAnimation = false; ch = true; }
            if (mi.importCameras) { mi.importCameras = false; ch = true; }
            if (mi.importLights) { mi.importLights = false; ch = true; }
            if (mi.animationType != ModelImporterAnimationType.None) { mi.animationType = ModelImporterAnimationType.None; ch = true; }
            if (mi.addCollider) { mi.addCollider = false; ch = true; }
            if (mi.importNormals != ModelImporterNormals.Import) { mi.importNormals = ModelImporterNormals.Import; ch = true; }
            if (mi.importTangents != ModelImporterTangents.CalculateMikk) { mi.importTangents = ModelImporterTangents.CalculateMikk; ch = true; }
            if (mi.materialImportMode != ModelImporterMaterialImportMode.ImportViaMaterialDescription) { mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription; ch = true; }
            if (mi.materialLocation != ModelImporterMaterialLocation.InPrefab) { mi.materialLocation = ModelImporterMaterialLocation.InPrefab; ch = true; }
            if (ch) mi.SaveAndReimport();
        }

        // ------------------------------------------------------------------ materials
        static Material SaveMat(string name, Action<Material> setup)
        {
            string path = $"{MatDir}/{name}.mat";
            var sh = Shader.Find("HDRP/Lit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool isNew = m == null;
            if (isNew) m = new Material(sh); else m.shader = sh;
            m.name = name;
            try { setup(m); } catch (Exception e) { Debug.LogWarning("[VehicleSetup] mat " + name + ": " + e.Message); }
            try { HDShaderUtils.ResetMaterialKeywords(m); } catch (Exception e) { Debug.LogWarning("[VehicleSetup] keywords " + name + ": " + e.Message); }
            if (isNew) AssetDatabase.CreateAsset(m, path);
            EditorUtility.SetDirty(m);
            mats[name] = m;
            return m;
        }

        static void Plain(string name, Color c, float smooth, float metal = 0f, float coat = 0f)
        {
            SaveMat(name, m =>
            {
                m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
                m.SetTexture("_BaseColorMap", null); m.SetTexture("_NormalMap", null); m.SetTexture("_MaskMap", null);
                m.SetFloat("_CoatMask", coat);
            });
        }

        /// Plain colour + only the normal map of a texture set (plastic/vinyl grain).
        static void Grain(string name, Color c, float smooth, string tex, float tileM, float normalScale)
        {
            SaveMat(name, m =>
            {
                m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", 0f);
                m.SetTexture("_BaseColorMap", null); m.SetTexture("_MaskMap", null);
                var nor = T($"{Tex}/{tex}_nor_gl.jpg");
                m.SetTexture("_NormalMap", nor); m.SetFloat("_NormalScale", normalScale);
                m.SetTextureScale("_BaseColorMap", Vector2.one / tileM);
            });
        }

        static void Textured(string name, string tex, float tileM, Color tint, float smoothMax, float normalScale = 1f)
        {
            SaveMat(name, m =>
            {
                m.SetColor("_BaseColor", tint);
                m.SetTexture("_BaseColorMap", T($"{Tex}/{tex}_diff.jpg"));
                var nor = T($"{Tex}/{tex}_nor_gl.jpg");
                m.SetTexture("_NormalMap", nor); m.SetFloat("_NormalScale", normalScale);
                var mask = T($"{Tex}/{tex}_mask.png");
                m.SetTexture("_MaskMap", mask);
                m.SetFloat("_MetallicRemapMin", 0f); m.SetFloat("_MetallicRemapMax", 0f);
                m.SetFloat("_SmoothnessRemapMin", 0f); m.SetFloat("_SmoothnessRemapMax", smoothMax);
                m.SetFloat("_AORemapMin", 0f); m.SetFloat("_AORemapMax", 1f);
                if (mask == null) m.SetFloat("_Smoothness", smoothMax * 0.5f);
                m.SetTextureScale("_BaseColorMap", Vector2.one / tileM);
            });
        }

        static void Emissive(string name, Color baseC, Color emis, float intensity, float smooth = 0.9f)
        {
            SaveMat(name, m =>
            {
                m.SetColor("_BaseColor", baseC); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", 0f);
                m.SetFloat("_UseEmissiveIntensity", 0f);
                Color e = emis.linear * intensity; e.a = 1f;
                m.SetColor("_EmissiveColor", e);
                m.SetColor("_EmissiveColorLDR", emis);
                m.SetFloat("_EmissiveIntensity", intensity);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            });
        }

        static void Gauge(string name, string tex, float intensity)
        {
            SaveMat(name, m =>
            {
                m.SetColor("_BaseColor", Color.white); m.SetFloat("_Smoothness", 0.75f); m.SetFloat("_Metallic", 0f);
                m.SetTexture("_BaseColorMap", T($"{Tex}/{tex}_base.png"));
                m.SetTexture("_EmissiveColorMap", T($"{Tex}/{tex}_emis.png"));
                m.SetFloat("_UseEmissiveIntensity", 0f);
                Color e = new Color(1f, 0.82f, 0.6f).linear * intensity; e.a = 1f;
                m.SetColor("_EmissiveColor", e);
                m.SetFloat("_AlphaCutoffEnable", 1f); m.SetFloat("_AlphaCutoff", 0.5f);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            });
        }

        static void BuildMaterials()
        {
            // exterior
            Plain("Paint", new Color(0.16f, 0.022f, 0.026f), 0.82f, 0.25f, 1f);    // old oxblood paint + clearcoat
            Plain("Chrome", new Color(0.86f, 0.86f, 0.88f), 0.93f, 1f);
            Plain("Reflector", new Color(0.8f, 0.8f, 0.8f), 0.88f, 1f);
            Grain("Rubber", new Color(0.022f, 0.022f, 0.022f), 0.32f, "fabric_leather_02", 0.3f, 0.3f);
            Grain("BlackTrim", new Color(0.03f, 0.03f, 0.031f), 0.42f, "fabric_leather_02", 0.25f, 0.4f);
            Plain("WheelWell", new Color(0.012f, 0.012f, 0.012f), 0.15f);
            Plain("Tire", new Color(0.028f, 0.028f, 0.028f), 0.28f);
            Plain("Rim", new Color(0.32f, 0.32f, 0.34f), 0.62f, 0.85f);
            Plain("Plate", new Color(0.72f, 0.7f, 0.62f), 0.55f);
            Plain("Amber", new Color(0.75f, 0.32f, 0.02f), 0.92f);
            Emissive("HeadLens", new Color(0.85f, 0.85f, 0.8f), new Color(1f, 0.94f, 0.82f), 14f, 0.95f);
            Emissive("TailLens", new Color(0.35f, 0.01f, 0.01f), new Color(1f, 0.03f, 0.02f), 3.5f, 0.92f);
            Emissive("TailLensBrake", new Color(0.45f, 0.01f, 0.01f), new Color(1f, 0.03f, 0.02f), 18f, 0.92f);
            // windshield / windows: transparent, alpha = grime map (clean areas keep specular reflections)
            SaveMat("Glass", m =>
            {
                m.SetFloat("_SurfaceType", 1f); m.SetFloat("_BlendMode", 0f);
                m.SetFloat("_EnableBlendModePreserveSpecularLighting", 1f);
                m.SetFloat("_EnableFogOnTransparent", 1f);
                m.SetFloat("_DoubleSidedEnable", 1f);
                m.SetFloat("_ZWrite", 0f); m.SetFloat("_TransparentZWrite", 0f);
                m.SetColor("_BaseColor", new Color(0.62f, 0.6f, 0.55f, 0.85f));
                m.SetTexture("_BaseColorMap", T($"{Tex}/glass_dirt.png"));
                m.SetFloat("_Smoothness", 0.93f); m.SetFloat("_Metallic", 0f);
            });
            // interior
            Grain("Dash", new Color(0.03f, 0.03f, 0.032f), 0.33f, "fabric_leather_02", 0.22f, 0.6f);
            Grain("Trim", new Color(0.045f, 0.044f, 0.044f), 0.38f, "fabric_leather_02", 0.25f, 0.45f);
            Textured("Leather", "brown_leather", 0.45f, new Color(0.5f, 0.36f, 0.27f), 0.55f);
            Textured("Fabric", "poly_wool_herringbone", 0.25f, new Color(0.42f, 0.36f, 0.3f), 0.25f);
            Textured("Carpet", "dirty_carpet", 0.6f, new Color(0.28f, 0.27f, 0.26f), 0.25f);
            Textured("Headliner", "knitted_fleece", 0.35f, new Color(0.62f, 0.57f, 0.5f), 0.2f, 0.6f);
            Textured("DoorCard", "fabric_leather_02", 0.4f, new Color(0.3f, 0.22f, 0.17f), 0.45f);
            Plain("Interior", new Color(0.05f, 0.045f, 0.04f), 0.3f);
            Emissive("Display", new Color(0.02f, 0.06f, 0.05f), new Color(0.25f, 1f, 0.7f), 2.2f);
            Glass_Mirror();
            Gauge("GaugeSpeed", "gauge_speed", 2.4f);
            Gauge("GaugeTach", "gauge_tach", 2.4f);
            Emissive("Needle", new Color(0.6f, 0.15f, 0.03f), new Color(1f, 0.3f, 0.06f), 7f, 0.6f);
            Emissive("DomeLens", new Color(0.7f, 0.68f, 0.6f), new Color(1f, 0.9f, 0.7f), 0.02f, 0.6f);
        }

        static void Glass_Mirror() { /* mirrors use runtime HDRP/Unlit with the RenderTexture (Mirrors.cs) */ }

        // ------------------------------------------------------------------ prefab
        static void BuildPrefab()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Fbx);
            if (model == null) { Debug.LogWarning("[VehicleSetup] model missing"); return; }

            var root = new GameObject("CarModel");
            try
            {
                var fix = new GameObject("Fix");
                fix.transform.SetParent(root.transform, false);
                var inst = (GameObject)UnityEngine.Object.Instantiate(model);
                inst.name = "Car";
                // marker frame in the instance's own space (instance at identity)
                Transform o = Find(inst.transform, "M_Origin"), r = Find(inst.transform, "M_Right"), u = Find(inst.transform, "M_Up"), f = Find(inst.transform, "M_Front");
                if (o == null || r == null || u == null || f == null) throw new Exception("markers missing");
                Vector3 po = o.position, ax = r.position - po, ay = u.position - po, az = f.position - po;
                var M = Matrix4x4.identity;
                M.SetColumn(0, ax); M.SetColumn(1, ay); M.SetColumn(2, az); M.SetColumn(3, new Vector4(po.x, po.y, po.z, 1f));
                var W = M.inverse;
                Vector3 c0 = W.GetColumn(0), c1 = W.GetColumn(1), c2 = W.GetColumn(2);
                float sx = c0.magnitude, sy = c1.magnitude, sz = c2.magnitude;
                float det = Vector3.Dot(Vector3.Cross(c0, c1), c2);
                if (det < 0f) { sx = -sx; c0 = -c0; }
                fix.transform.localRotation = Quaternion.LookRotation(c2 / sz, c1 / sy);
                fix.transform.localScale = new Vector3(sx, sy, sz);
                fix.transform.localPosition = (Vector3)W.GetColumn(3);
                inst.transform.SetParent(fix.transform, false);
                Debug.Log($"[VehicleSetup] axis fix rot={fix.transform.localEulerAngles} scale={fix.transform.localScale} pos={fix.transform.localPosition} det={det:F3}");
                // check
                Vector3 chk = root.transform.InverseTransformPoint(f.position);
                Debug.Log("[VehicleSetup] front marker after fix " + chk.ToString("F3"));

                // move parts to the root (world pose kept)
                string[] parts = { "Body", "Glass", "HeadLens_L", "HeadLens_R", "TailLens_L", "TailLens_R" };
                foreach (var pn in parts)
                {
                    var t = Find(inst.transform, pn);
                    if (t == null) { Debug.LogWarning("[VehicleSetup] missing part " + pn); continue; }
                    t.SetParent(root.transform, true);
                }
                MakePivot(root.transform, inst.transform, "Wheel", "WheelPivot", new Vector3(0.80f, 0.34f, 1.35f));
                MakePivot(root.transform, inst.transform, "SteeringWheel", "SteerPivot", new Vector3(-0.38f, 1.0f, 0.42f));
                UnityEngine.Object.DestroyImmediate(fix);

                // materials by slot name, no colliders, shadow settings
                foreach (var rend in root.GetComponentsInChildren<Renderer>(true))
                {
                    var sm = rend.sharedMaterials;
                    for (int i = 0; i < sm.Length; i++)
                    {
                        string n = sm[i] != null ? sm[i].name.Replace(" (Instance)", "") : "";
                        if (mats.TryGetValue(n, out var mm)) sm[i] = mm;
                        else Debug.LogWarning("[VehicleSetup] unmapped material '" + n + "' on " + rend.name);
                    }
                    rend.sharedMaterials = sm;
                    string rn = rend.gameObject.name;
                    bool noShadow = rn == "Glass" || rn.Contains("Lens");
                    rend.shadowCastingMode = noShadow ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;
                }
                foreach (var c in root.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(c);

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool ok);
                Debug.Log("[VehicleSetup] prefab " + PrefabPath + " saved=" + ok);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        static void MakePivot(Transform root, Transform inst, string part, string pivotName, Vector3 carLocal)
        {
            var t = Find(inst, part);
            if (t == null) { Debug.LogWarning("[VehicleSetup] missing part " + part); return; }
            var pv = new GameObject(pivotName).transform;
            pv.SetParent(root, false);
            pv.localPosition = carLocal;
            t.SetParent(pv, true);
        }

        static Transform Find(Transform t, string name)
        {
            if (t.name == name) return t;
            for (int i = 0; i < t.childCount; i++) { var r = Find(t.GetChild(i), name); if (r) return r; }
            return null;
        }
    }
}
