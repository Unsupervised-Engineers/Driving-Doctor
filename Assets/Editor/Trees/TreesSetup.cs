// OWNER: Trees agent (phase 2 realism). Editor-time asset pipeline for the forest:
//  - import settings for Assets/Art/Trees (needle-card atlas keeps alpha coverage in mips, normal maps, linear masks)
//  - HDRP/Lit materials: Trees_Bark, Trees_BarkDead, Trees_Needles, Trees_NeedlesDead (alpha-clip, double-sided, instanced)
//  - bakes the procedural conifer meshes (ConiferGen, every variant x LOD) to Resources/Trees/Meshes/Conifer_*_LOD*.asset
//  - forest-floor debris prefabs (Poly Haven CC0 stumps / dead trunk / dry branches / pine roots, pre-decimated into
//    _LOD0/_LOD1 by Tools~/process_debris.py) -> Resources/Trees/Debris_*.prefab with a normalized size + LODGroup.
// Names must match what Forest.cs loads. Idempotent; never exits the editor.
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Rendering.HighDefinition;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace DarkRoad.EditorTools
{
    public static class TreesSetup
    {
        const string ART = "Assets/Art/Trees", RES = "Assets/Resources/Trees";

        [MenuItem("DarkRoad/Trees Setup")]
        public static void Run()
        {
            EnsureFolder(RES); EnsureFolder(RES + "/Meshes"); EnsureFolder(RES + "/Mats");
            ConfigureTextures();
            ConfigureModels();
            AssetDatabase.Refresh();
            Step("materials", BuildTreeMaterials);
            Step("meshes", BakeConiferMeshes);
            Step("debris", BuildDebris);
            AssetDatabase.SaveAssets();
            Debug.Log("[TreesSetup] done");
        }

        static void Step(string n, System.Action a)
        {
            try { a(); Debug.Log("[TreesSetup] step " + n + " ok"); }
            catch (System.Exception e) { Debug.LogError("[TreesSetup] step " + n + " FAILED: " + e); }
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        // ------------------------------------------------------------------ import settings
        static void ConfigureTextures()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { ART }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                var ti = AssetImporter.GetAtPath(p) as TextureImporter;
                if (ti == null) continue;
                string f = Path.GetFileName(p).ToLowerInvariant();
                bool card = p.Contains("/Cards/");
                bool normal = f.Contains("_nor_gl") || f.Contains("_normal");
                bool linear = normal || f.Contains("_mask") || f.Contains("_rough");
                bool alphaCard = card && !normal;
                int max = (card || p.Contains("/Tex/")) ? 2048 : 1024;
                var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                var wrap = card ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                bool changed = ti.textureType != type || ti.sRGBTexture != !linear || ti.alphaIsTransparency != alphaCard ||
                               ti.maxTextureSize != max || !ti.mipmapEnabled || ti.wrapMode != wrap ||
                               ti.mipMapsPreserveCoverage != alphaCard || (alphaCard && Mathf.Abs(ti.alphaTestReferenceValue - 0.45f) > 0.001f);
                if (!changed) continue;
                ti.textureType = type;
                ti.sRGBTexture = !linear;
                ti.alphaIsTransparency = alphaCard;
                ti.alphaSource = alphaCard ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
                ti.mipMapsPreserveCoverage = alphaCard;          // cards keep their silhouette in the distance
                if (alphaCard) ti.alphaTestReferenceValue = 0.45f;
                ti.maxTextureSize = max;
                ti.mipmapEnabled = true;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.wrapMode = wrap;
                ti.anisoLevel = card ? 2 : 4;
                ti.SaveAndReimport();
            }
        }

        static void ConfigureModels()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { ART }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                var mi = AssetImporter.GetAtPath(p) as ModelImporter;
                if (mi == null) continue;
                if (mi.materialImportMode == ModelImporterMaterialImportMode.None && !mi.importAnimation && !mi.isReadable &&
                    !mi.importCameras && !mi.importLights && !mi.addCollider) continue;
                mi.materialImportMode = ModelImporterMaterialImportMode.None;
                mi.importAnimation = false;
                mi.animationType = ModelImporterAnimationType.None;
                mi.importCameras = false;
                mi.importLights = false;
                mi.importBlendShapes = false;
                mi.addCollider = false;
                mi.isReadable = false;
                mi.SaveAndReimport();
            }
        }

        static Texture2D T(string path)
        {
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (t == null) Debug.LogWarning("[TreesSetup] missing texture " + path);
            return t;
        }

        /// dir/base_kind_1k.(jpg|png) or dir/base_kind.(jpg|png)
        static Texture2D FindTex(string dir, string baseName, string kind)
        {
            foreach (var suffix in new[] { "_1k", "" })
                foreach (var ext in new[] { ".png", ".jpg" })
                {
                    var t = AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "/" + baseName + "_" + kind + suffix + ext);
                    if (t != null) return t;
                }
            Debug.LogWarning("[TreesSetup] missing texture " + dir + "/" + baseName + "_" + kind);
            return null;
        }

        // ------------------------------------------------------------------ HDRP/Lit materials
        static Material LitMat(string path, Texture2D diff, Texture2D nor, Texture2D mask, Color tint, float smooth,
            bool alphaClip, bool doubleSided, float cutoff, float smin, float smax, float normalScale, float dsNormalMode)
        {
            var sh = Shader.Find("HDRP/Lit");
            if (sh == null) throw new System.Exception("HDRP/Lit shader not found");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); } else m.shader = sh;
            m.SetTexture("_BaseColorMap", diff);
            m.SetColor("_BaseColor", tint);
            m.SetTexture("_NormalMap", nor);
            m.SetFloat("_NormalScale", normalScale);
            m.SetTexture("_MaskMap", mask);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", 0f);
            if (m.HasProperty("_SmoothnessRemapMin")) { m.SetFloat("_SmoothnessRemapMin", smin); m.SetFloat("_SmoothnessRemapMax", smax); }
            if (m.HasProperty("_AORemapMin")) { m.SetFloat("_AORemapMin", 0.15f); m.SetFloat("_AORemapMax", 1f); }
            m.SetFloat("_AlphaCutoffEnable", alphaClip ? 1f : 0f);
            m.SetFloat("_AlphaCutoff", cutoff);
            if (m.HasProperty("_AlphaCutoffShadow")) m.SetFloat("_AlphaCutoffShadow", cutoff);
            if (m.HasProperty("_UseShadowThreshold")) m.SetFloat("_UseShadowThreshold", alphaClip ? 1f : 0f);
            m.SetFloat("_DoubleSidedEnable", doubleSided ? 1f : 0f);
            if (m.HasProperty("_DoubleSidedNormalMode")) m.SetFloat("_DoubleSidedNormalMode", dsNormalMode);
            m.enableInstancing = true;
            HDShaderUtils.ResetMaterialKeywords(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        static void BuildTreeMaterials()
        {
            string tex = ART + "/Tex", cards = ART + "/Cards";
            Texture2D bd = T(tex + "/pine_bark_diff.jpg"), bn = T(tex + "/pine_bark_nor_gl.jpg"), bm = T(tex + "/pine_bark_mask.png");
            Texture2D ca = T(cards + "/fir_cards_albedo.png"), cn = T(cards + "/fir_cards_normal.png");
            // bark: slightly darkened, rough
            LitMat(RES + "/Trees_Bark.mat", bd, bn, bm, new Color(0.78f, 0.74f, 0.70f), 0.25f, false, false, 0.5f, 0f, 0.35f, 1.1f, 1f);
            // dead snag bark: bleached grey
            LitMat(RES + "/Trees_BarkDead.mat", bd, bn, bm, new Color(0.80f, 0.78f, 0.76f), 0.2f, false, false, 0.5f, 0f, 0.25f, 1.2f, 1f);
            // needle cards: atlas is a bright olive render -> tint towards a dark blue-green spruce. Double-sided with
            // "None" normal mode so the authored canopy (outward) normals light both faces the same.
            var nee = LitMat(RES + "/Trees_Needles.mat", ca, cn, null, new Color(0.42f, 0.50f, 0.44f), 0.22f, true, true, 0.45f, 0f, 1f, 0.7f, 2f);
            var dead = LitMat(RES + "/Trees_NeedlesDead.mat", ca, cn, null, new Color(0.62f, 0.40f, 0.22f), 0.15f, true, true, 0.45f, 0f, 1f, 0.7f, 2f);
            // thin translucent foliage: headlights / moon behind the cards bleed through (HDRP Foliage diffusion profile,
            // which is in the default volume profile's DiffusionProfileList)
            var foliage = AssetDatabase.LoadAssetAtPath<DiffusionProfileSettings>(
                "Packages/com.unity.render-pipelines.high-definition/Runtime/RenderPipelineResources/FoliageDiffusionProfile.asset");
            if (foliage == null)
                foreach (var g in AssetDatabase.FindAssets("t:DiffusionProfileSettings"))
                {
                    string gp = AssetDatabase.GUIDToAssetPath(g);
                    if (gp.Contains("Foliage")) { foliage = AssetDatabase.LoadAssetAtPath<DiffusionProfileSettings>(gp); break; }
                }
            if (foliage == null) Debug.LogWarning("[TreesSetup] Foliage diffusion profile not found - needles stay opaque-standard");
            else
                foreach (var m in new[] { nee, dead })
                {
                    m.SetFloat("_MaterialID", (float)MaterialId.LitTranslucent);
                    if (m.HasProperty("_Thickness")) m.SetFloat("_Thickness", 0.35f);
                    if (m.HasProperty("_TransmissionEnable")) m.SetFloat("_TransmissionEnable", 1f);
                    HDMaterial.SetDiffusionProfile(m, foliage);
                    HDShaderUtils.ResetMaterialKeywords(m);
                    EditorUtility.SetDirty(m);
                }
        }

        // ------------------------------------------------------------------ conifer meshes
        static void BakeConiferMeshes()
        {
            var sb = new System.Text.StringBuilder("[TreesSetup] conifer tris:");
            for (int v = 0; v < ConiferGen.Variants.Length; v++)
            {
                sb.Append(" ").Append(ConiferGen.Variants[v].name).Append("=");
                for (int l = 0; l < ConiferGen.LodCount; l++)
                {
                    var m = ConiferGen.Build(v, l);
                    MeshUtility.Optimize(m);
                    int tris = 0;
                    for (int s = 0; s < m.subMeshCount; s++) tris += (int)m.GetIndexCount(s) / 3;
                    sb.Append(l == 0 ? "" : "/").Append(tris);
                    string path = RES + "/Meshes/" + m.name + ".asset";
                    var ex = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                    if (ex == null) { AssetDatabase.CreateAsset(m, path); ex = m; }
                    else { EditorUtility.CopySerialized(m, ex); Object.DestroyImmediate(m); }
                    var so = new SerializedObject(ex);
                    var rp = so.FindProperty("m_IsReadable");
                    if (rp != null && rp.boolValue) { rp.boolValue = false; so.ApplyModifiedPropertiesWithoutUndo(); }
                    EditorUtility.SetDirty(ex);
                }
            }
            Debug.Log(sb.ToString());
        }

        // ------------------------------------------------------------------ debris prefabs
        enum Fit { Horizontal, LogLength, MaxExtent }
        struct DebrisDef { public string prefab, fbx, texDir, texBase; public Fit fit; public float target; public bool lod1Shadows; }

        static readonly DebrisDef[] Debris =
        {
            new DebrisDef { prefab = "Debris_tree_stump_01", fbx = "Debris/tree_stump_01/tree_stump_01.fbx", texDir = "Debris/tree_stump_01", texBase = "tree_stump_01", fit = Fit.Horizontal, target = 1.4f, lod1Shadows = true },
            new DebrisDef { prefab = "Debris_tree_stump_02", fbx = "Debris/tree_stump_02/tree_stump_02.fbx", texDir = "Debris/tree_stump_02", texBase = "tree_stump_02", fit = Fit.Horizontal, target = 1.4f, lod1Shadows = true },
            new DebrisDef { prefab = "Debris_dead_tree_trunk", fbx = "Debris/dead_tree_trunk/dead_tree_trunk.fbx", texDir = "Debris/dead_tree_trunk", texBase = "dead_tree_trunk", fit = Fit.LogLength, target = 3.0f, lod1Shadows = true },
            new DebrisDef { prefab = "Debris_dry_branches_medium_01_a", fbx = "Debris/dry_branches_medium_01/dry_branches_medium_01_a.fbx", texDir = "Debris/dry_branches_medium_01", texBase = "dry_branches_medium_01", fit = Fit.MaxExtent, target = 1.3f },
            new DebrisDef { prefab = "Debris_dry_branches_medium_01_b", fbx = "Debris/dry_branches_medium_01/dry_branches_medium_01_b.fbx", texDir = "Debris/dry_branches_medium_01", texBase = "dry_branches_medium_01", fit = Fit.MaxExtent, target = 1.3f },
            new DebrisDef { prefab = "Debris_dry_branches_medium_01_c", fbx = "Debris/dry_branches_medium_01/dry_branches_medium_01_c.fbx", texDir = "Debris/dry_branches_medium_01", texBase = "dry_branches_medium_01", fit = Fit.MaxExtent, target = 1.3f },
            new DebrisDef { prefab = "Debris_pine_roots_a", fbx = "Debris/pine_roots/pine_roots_a.fbx", texDir = "Debris/pine_roots", texBase = "pine_roots_a", fit = Fit.Horizontal, target = 1.3f },
            new DebrisDef { prefab = "Debris_pine_roots_b", fbx = "Debris/pine_roots/pine_roots_b.fbx", texDir = "Debris/pine_roots", texBase = "pine_roots_b", fit = Fit.Horizontal, target = 1.3f },
        };

        static Bounds XformBounds(Matrix4x4 m, Bounds b)
        {
            Vector3 c = b.center, e = b.extents;
            var r = new Bounds(m.MultiplyPoint3x4(c), Vector3.zero);
            for (int i = 0; i < 8; i++)
                r.Encapsulate(m.MultiplyPoint3x4(c + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z)));
            return r;
        }

        static long Tris(Mesh m)
        {
            long t = 0;
            for (int s = 0; s < m.subMeshCount; s++) t += m.GetIndexCount(s) / 3;
            return t;
        }

        static void BuildDebris()
        {
            var mats = new Dictionary<string, Material>();
            foreach (var d in Debris)
            {
                string fbxPath = ART + "/" + d.fbx;
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
                if (model == null) { Debug.LogWarning("[TreesSetup] missing model " + fbxPath); continue; }

                if (!mats.TryGetValue(d.texBase, out var mat))
                {
                    string dir = ART + "/" + d.texDir;
                    mat = LitMat(RES + "/Mats/Debris_" + d.texBase + ".mat", FindTex(dir, d.texBase, "diff"), FindTex(dir, d.texBase, "nor_gl"),
                                 FindTex(dir, d.texBase, "mask"), new Color(0.8f, 0.78f, 0.76f), 0.3f, false, false, 0.5f, 0f, 0.45f, 1f, 1f);
                    mats[d.texBase] = mat;
                }

                // LOD meshes (named <name>_LOD0 / _LOD1 by process_debris.py)
                MeshFilter[] lods = new MeshFilter[2];
                foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.sharedMesh == null) continue;
                    if (mf.name.EndsWith("_LOD1")) lods[1] = mf;
                    else if (mf.name.EndsWith("_LOD0") || lods[0] == null) lods[0] = mf;
                }
                if (lods[0] == null) { Debug.LogWarning("[TreesSetup] no mesh in " + fbxPath); continue; }

                Matrix4x4 rootInv = model.transform.worldToLocalMatrix;
                Matrix4x4 m0 = rootInv * lods[0].transform.localToWorldMatrix;
                Bounds raw = XformBounds(m0, lods[0].sharedMesh.bounds);

                Quaternion orient = Quaternion.identity;
                if (d.fit == Fit.LogLength)
                {
                    Vector3 s = raw.size;
                    if (s.y > s.x && s.y > s.z) orient = Quaternion.Euler(0f, 0f, 90f);   // standing -> lay along X
                    else if (s.z > s.x) orient = Quaternion.Euler(0f, 90f, 0f);           // lying along Z -> X
                }
                Bounds ob = XformBounds(Matrix4x4.Rotate(orient) * m0, lods[0].sharedMesh.bounds);
                float extent = d.fit == Fit.Horizontal ? Mathf.Max(ob.size.x, ob.size.z)
                             : d.fit == Fit.LogLength ? ob.size.x
                             : Mathf.Max(ob.size.x, Mathf.Max(ob.size.y, ob.size.z));
                float k = d.target / Mathf.Max(0.001f, extent);
                Bounds nb = XformBounds(Matrix4x4.TRS(Vector3.zero, orient, Vector3.one * k) * m0, lods[0].sharedMesh.bounds);
                Vector3 offset = -new Vector3(nb.center.x, nb.min.y, nb.center.z);

                var root = new GameObject(d.prefab);
                var holder = new GameObject("Model").transform;
                holder.SetParent(root.transform, false);
                holder.localPosition = offset; holder.localRotation = orient; holder.localScale = Vector3.one * k;

                var lodList = new List<LOD>();
                int nLod = lods[1] != null ? 2 : 1;
                for (int i = 0; i < nLod; i++)
                {
                    var src = lods[i];
                    Matrix4x4 lm = rootInv * src.transform.localToWorldMatrix;
                    var c = new GameObject(d.prefab + "_LOD" + i);
                    c.transform.SetParent(holder, false);
                    c.transform.localPosition = lm.GetColumn(3);
                    c.transform.localRotation = lm.rotation;
                    c.transform.localScale = lm.lossyScale;
                    c.AddComponent<MeshFilter>().sharedMesh = src.sharedMesh;
                    var mr = c.AddComponent<MeshRenderer>();
                    var sm = new Material[Mathf.Max(1, src.sharedMesh.subMeshCount)];
                    for (int s = 0; s < sm.Length; s++) sm[s] = mat;
                    mr.sharedMaterials = sm;
                    mr.shadowCastingMode = (i == 0 || d.lod1Shadows) ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    mr.receiveShadows = true;
                    mr.lightProbeUsage = LightProbeUsage.BlendProbes;
                    mr.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
                    mr.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
                    mr.allowOcclusionWhenDynamic = true;
                    lodList.Add(new LOD(0f, new Renderer[] { mr }));
                }
                // screen-relative heights: small props drop out early (fog hides them anyway)
                var arr = lodList.ToArray();
                if (arr.Length == 2) { arr[0].screenRelativeTransitionHeight = 0.10f; arr[1].screenRelativeTransitionHeight = 0.012f; }
                else arr[0].screenRelativeTransitionHeight = 0.015f;
                var lg = root.AddComponent<LODGroup>();
                lg.fadeMode = LODFadeMode.CrossFade; lg.animateCrossFading = true;   // dithered swap
                lg.SetLODs(arr);
                lg.RecalculateBounds();

                string path = RES + "/" + d.prefab + ".prefab";
                PrefabUtility.SaveAsPrefabAsset(root, path);
                Object.DestroyImmediate(root);
                Vector3 fs = nb.size;
                Debug.Log("[TreesSetup] " + d.prefab + " raw " + raw.size.ToString("F2") + " -> x" + k.ToString("F2") + " = " + fs.ToString("F2") +
                          " tris " + Tris(lods[0].sharedMesh) + (lods[1] != null ? "/" + Tris(lods[1].sharedMesh) : ""));
            }
        }
    }
}
