// OWNER: TERRAIN agent. Editor-time asset pipeline for the Unity Terrain world:
// texture import settings, HDRP TerrainLayers + TerrainLit material, detail-mesh prefabs (grass card, fern, shrubs),
// rock prefabs (split + normalized + Mesh LODs), street lamp + garage roller-shutter meshes, house / road materials.
// Everything lands in Assets/Resources/Terrain/ and is loaded at runtime by TerrainBuilder / WorldBuilder (with fallbacks).
// Idempotent; never exits the editor.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Rendering.HighDefinition;
using UnityEngine;
using UnityEngine.Rendering;

namespace DarkRoad.EditorTools
{
    public static class TerrainSetup
    {
        const string ART = "Assets/Art/Terrain", TEX = ART + "/Tex", RES = "Assets/Resources/Terrain";

        [MenuItem("DarkRoad/Terrain Setup")]
        public static void Run()
        {
            EnsureFolder(RES); EnsureFolder(RES + "/Layers"); EnsureFolder(RES + "/Mats"); EnsureFolder(RES + "/Meshes");
            EnsureFolder(RES + "/Details"); EnsureFolder(RES + "/Rocks"); EnsureFolder(RES + "/Props");
            Step("heightMasks", BuildHeightMasks);
            Step("lineWear", BuildLineWearTexture);
            AssetDatabase.Refresh();
            ConfigureTextures();
            ConfigureModels();
            AssetDatabase.Refresh();
            Step("layers", BuildTerrainLayers);
            Step("terrainMat", BuildTerrainMaterial);
            Step("surfaceMats", BuildSurfaceMaterials);
            Step("lineMats", BuildLineMaterials);
            Step("details", BuildDetails);
            Step("rocks", BuildRocks);
            Step("lamp", BuildStreetLamp);
            Step("garageDoor", BuildGarageDoor);
            AssetDatabase.SaveAssets();
            Debug.Log("[TerrainSetup] done");
        }

        static void Step(string n, System.Action a)
        {
            try { a(); Debug.Log("[TerrainSetup] step " + n + " ok"); }
            catch (System.Exception e) { Debug.LogError("[TerrainSetup] step " + n + " FAILED: " + e); }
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
                bool normal = f.Contains("_nor_gl");
                bool linear = normal || f.Contains("_mask") || f.Contains("_tmask") || f.Contains("_rough") || f.Contains("_metal") || f.Contains("road_wear_detail") || f.Contains("_alpha_");
                bool alpha = f.Contains("withalpha") || f.Contains("grass_tuft_card") || f.Contains("line_wear");
                int max = f.Contains("grass_tuft_card") || f.Contains("line_wear") ? 512 : (p.StartsWith(TEX) && !f.Contains("road_wear") ? 2048 : 1024);
                var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                bool changed = ti.textureType != type || ti.sRGBTexture != !linear || ti.alphaIsTransparency != alpha || ti.maxTextureSize != max || !ti.mipmapEnabled;
                if (!changed) continue;
                ti.textureType = type;
                ti.sRGBTexture = !linear;
                ti.alphaIsTransparency = alpha;
                ti.alphaSource = TextureImporterAlphaSource.FromInput;
                ti.maxTextureSize = max;
                ti.mipmapEnabled = true;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.wrapMode = TextureWrapMode.Repeat;
                ti.anisoLevel = 4;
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
                if (mi.materialImportMode == ModelImporterMaterialImportMode.None && !mi.importAnimation && mi.isReadable) continue;
                mi.materialImportMode = ModelImporterMaterialImportMode.None;
                mi.importAnimation = false;
                mi.importCameras = false;
                mi.importLights = false;
                mi.isReadable = true;           // editor-side baking only; runtime uses the baked mesh assets
                mi.SaveAndReimport();
            }
        }

        static Texture2D T(string path)
        {
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (t == null) Debug.LogWarning("[TerrainSetup] missing texture " + path);
            return t;
        }

        // ------------------------------------------------------------------ terrain layers
        struct LayerDef { public string id; public float tile; public float smin, smax; public Color tint; }
        // order == runtime layer index (TerrainBuilder.L_*)
        static readonly LayerDef[] Layers =
        {
            new LayerDef { id = "forest_leaves_04",      tile = 3.2f, smin = 0.0f, smax = 0.55f, tint = new Color(0.85f, 0.85f, 0.85f) },
            new LayerDef { id = "forest_ground_04",      tile = 4.0f, smin = 0.0f, smax = 0.6f,  tint = new Color(0.9f, 0.9f, 0.9f) },
            new LayerDef { id = "brown_mud_leaves_01",   tile = 3.5f, smin = 0.05f, smax = 0.7f, tint = Color.white },
            new LayerDef { id = "mud_forest",            tile = 3.0f, smin = 0.15f, smax = 0.85f, tint = new Color(0.95f, 0.95f, 0.95f) },
            new LayerDef { id = "leaf_scattered_gravel", tile = 2.2f, smin = 0.05f, smax = 0.7f, tint = Color.white },
            new LayerDef { id = "rock_wall_02",          tile = 7.0f, smin = 0.05f, smax = 0.6f, tint = new Color(0.85f, 0.85f, 0.85f) },
        };

        static void BuildTerrainLayers()
        {
            for (int i = 0; i < Layers.Length; i++)
            {
                var d = Layers[i];
                string path = RES + "/Layers/TL" + i + "_" + d.id + ".terrainlayer";
                var tl = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
                if (tl == null) { tl = new TerrainLayer(); AssetDatabase.CreateAsset(tl, path); }
                tl.diffuseTexture = T(TEX + "/" + d.id + "_diff.jpg");
                tl.normalMapTexture = T(TEX + "/" + d.id + "_nor_gl.jpg");
                tl.maskMapTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(TEX + "/" + d.id + "_tmask.png") ?? T(TEX + "/" + d.id + "_mask.png");
                tl.tileSize = new Vector2(d.tile, d.tile);
                tl.tileOffset = Vector2.zero;
                tl.normalScale = 1f;
                tl.metallic = 0f;
                tl.smoothness = 0.3f;
                tl.diffuseRemapMin = Vector4.zero;
                tl.diffuseRemapMax = new Vector4(d.tint.r, d.tint.g, d.tint.b, 1f);
                tl.maskMapRemapMin = new Vector4(0f, 0f, 0f, d.smin);
                tl.maskMapRemapMax = new Vector4(1f, 1f, 1f, d.smax);
                EditorUtility.SetDirty(tl);
            }
            // remove stale layers beyond the current list (e.g. old TL6_mossy_rock)
            foreach (var guid in AssetDatabase.FindAssets("t:TerrainLayer", new[] { RES + "/Layers" }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                string f = Path.GetFileNameWithoutExtension(p);
                bool keep = false;
                for (int i = 0; i < Layers.Length; i++) if (f == "TL" + i + "_" + Layers[i].id) keep = true;
                if (!keep) AssetDatabase.DeleteAsset(p);
            }
        }

        /// Terrain mask maps with HEIGHT in B (from diffuse luminance, contrast-stretched) so HDRP height-blend works:
        /// R metal=0, G AO (from the Poly Haven mask), B height, A smoothness (from the Poly Haven mask).
        static void BuildHeightMasks()
        {
            foreach (var d in Layers)
            {
                string outP = TEX + "/" + d.id + "_tmask.png";
                if (File.Exists(outP)) continue;
                string diffP = TEX + "/" + d.id + "_diff.jpg", maskP = TEX + "/" + d.id + "_mask.png";
                if (!File.Exists(diffP) || !File.Exists(maskP)) continue;
                var diff = new Texture2D(2, 2); diff.LoadImage(File.ReadAllBytes(diffP));
                var mask = new Texture2D(2, 2); mask.LoadImage(File.ReadAllBytes(maskP));
                int w = mask.width, h = mask.height;
                var mc = mask.GetPixels32();
                var dc = diff.GetPixels32();
                int dw = diff.width, dh = diff.height;
                var lum = new float[w * h];
                float lo = 1f, hi = 0f;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        var c = dc[(y * dh / h) * dw + (x * dw / w)];
                        float l = (0.3f * c.r + 0.59f * c.g + 0.11f * c.b) / 255f;
                        lum[y * w + x] = l; lo = Mathf.Min(lo, l); hi = Mathf.Max(hi, l);
                    }
                var oc = new Color32[w * h];
                for (int i = 0; i < oc.Length; i++)
                {
                    float hgt = Mathf.Clamp01((lum[i] - lo) / Mathf.Max(0.05f, hi - lo));
                    hgt = Mathf.Pow(hgt, 0.8f);
                    oc[i] = new Color32(0, mc[i].g, (byte)(hgt * 255f), mc[i].a);
                }
                var o = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
                o.SetPixels32(oc); o.Apply();
                File.WriteAllBytes(outP, o.EncodeToPNG());
                Object.DestroyImmediate(diff); Object.DestroyImmediate(mask); Object.DestroyImmediate(o);
                Debug.Log("[TerrainSetup] height mask " + outP);
            }
        }

        /// Worn road-paint texture: white with alpha holes (alpha-clipped), tiles 1 x 4 m (u across the line, v along).
        static void BuildLineWearTexture()
        {
            string outP = TEX + "/line_wear.png";
            if (File.Exists(outP)) return;
            const int W = 64, H = 512;
            var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float u = x / (float)W, v = y / (float)H;
                    float n = Mathf.PerlinNoise(u * 3f + 7.1f, v * 22f + 3.3f) * 0.6f + Mathf.PerlinNoise(u * 14f + 1.7f, v * 90f + 9.2f) * 0.4f;
                    float edge = Mathf.Abs(u * 2f - 1f);
                    float a = n - edge * edge * 0.35f;                        // frayed edges
                    float grime = 0.78f + 0.22f * Mathf.PerlinNoise(u * 9f, v * 40f + 5f);
                    byte g = (byte)(255f * grime);
                    px[y * W + x] = new Color32(g, g, g, (byte)(Mathf.Clamp01((a - 0.22f) * 2.2f + 0.5f) * 255f));
                }
            var t = new Texture2D(W, H, TextureFormat.RGBA32, false);
            t.SetPixels32(px); t.Apply();
            File.WriteAllBytes(outP, t.EncodeToPNG());
            Object.DestroyImmediate(t);
        }

        static void BuildLineMaterials()
        {
            var wear = T(TEX + "/line_wear.png");
            var nor = T(TEX + "/asphalt_01_nor_gl.jpg");
            LitMat("LineWhite", wear, nor, null, new Color(0.72f, 0.72f, 0.68f), 0.55f, 0f, true, false, 0.5f);
            LitMat("LineYellow", wear, nor, null, new Color(0.78f, 0.52f, 0.1f), 0.55f, 0f, true, false, 0.5f);
        }

        static void BuildTerrainMaterial()
        {
            var sh = Shader.Find("HDRP/TerrainLit");
            if (sh == null) throw new System.Exception("HDRP/TerrainLit shader not found");
            string path = RES + "/TerrainLit.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); } else m.shader = sh;
            if (m.HasProperty("_EnableHeightBlend")) m.SetFloat("_EnableHeightBlend", 1f);
            if (m.HasProperty("_HeightTransition")) m.SetFloat("_HeightTransition", 0.25f);
            if (m.HasProperty("_EnableInstancedPerPixelNormal")) m.SetFloat("_EnableInstancedPerPixelNormal", 1f);
            HDShaderUtils.ResetMaterialKeywords(m);
            m.EnableKeyword("_TERRAIN_8_LAYERS");
            m.EnableKeyword("_NORMALMAP");
            m.EnableKeyword("_MASKMAP");
            m.EnableKeyword("_TERRAIN_INSTANCED_PERPIXEL_NORMAL");
            m.EnableKeyword("_TERRAIN_BLEND_HEIGHT");
            EditorUtility.SetDirty(m);
        }

        // ------------------------------------------------------------------ HDRP/Lit materials
        static Material LitMat(string name, Texture2D diff, Texture2D nor, Texture2D mask, Color tint, float smooth, float metal,
            bool alphaClip = false, bool doubleSided = false, float cutoff = 0.4f, float smin = 0f, float smax = 1f)
        {
            string path = RES + "/Mats/" + name + ".mat";
            var sh = Shader.Find("HDRP/Lit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); } else m.shader = sh;
            m.SetTexture("_BaseColorMap", diff);
            m.SetColor("_BaseColor", tint);
            m.SetTexture("_NormalMap", nor);
            m.SetFloat("_NormalScale", 1f);
            m.SetTexture("_MaskMap", mask);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", metal);
            if (m.HasProperty("_SmoothnessRemapMin")) { m.SetFloat("_SmoothnessRemapMin", smin); m.SetFloat("_SmoothnessRemapMax", smax); }
            m.SetFloat("_AlphaCutoffEnable", alphaClip ? 1f : 0f);
            m.SetFloat("_AlphaCutoff", cutoff);
            if (m.HasProperty("_AlphaCutoffShadow")) m.SetFloat("_AlphaCutoffShadow", cutoff);
            m.SetFloat("_DoubleSidedEnable", doubleSided ? 1f : 0f);
            if (m.HasProperty("_DoubleSidedNormalMode")) m.SetFloat("_DoubleSidedNormalMode", 1f);
            m.enableInstancing = true;
            HDShaderUtils.ResetMaterialKeywords(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material TexMat(string name, string id, Color tint, float smin, float smax, float metal = 0f)
        {
            return LitMat(name, T(TEX + "/" + id + "_diff.jpg"), T(TEX + "/" + id + "_nor_gl.jpg"), T(TEX + "/" + id + "_mask.png"), tint, 0.4f, metal, false, false, 0.4f, smin, smax);
        }

        static void BuildSurfaceMaterials()
        {
            // Road: asphalt_01, wet (raised smoothness) + puddle / edge-dirt detail map along the road (UV0.v = s / 8.4 m).
            var road = TexMat("RoadAsphalt", "asphalt_01", new Color(0.46f, 0.46f, 0.48f), 0.5f, 0.9f);
            // fine aggregate (~1 m tile across the 8.4 m road), soft normals: wetness comes from smoothness + puddles, not bumps
            road.SetTextureScale("_BaseColorMap", new Vector2(8f, 8f));
            road.SetFloat("_NormalScale", 0.4f);
            var det = T(TEX + "/road_wear_detail.png");
            if (det != null)
            {
                road.SetTexture("_DetailMap", det);
                road.SetTextureScale("_DetailMap", new Vector2(1f, 2f * WorldLayout.RoadHalfWidth / 64f));
                road.SetFloat("_LinkDetailsWithBase", 0f);
                road.SetFloat("_UVDetail", 0f);
                road.SetVector("_UVDetailsMappingMask", new Vector4(1, 0, 0, 0));
                road.SetFloat("_DetailAlbedoScale", 1f);
                road.SetFloat("_DetailNormalScale", 0f);
                road.SetFloat("_DetailSmoothnessScale", 1f);
                HDShaderUtils.ResetMaterialKeywords(road);
            }
            EditorUtility.SetDirty(road);
            TexMat("HousePlaster", "plastered_wall_02", new Color(0.62f, 0.6f, 0.55f), 0.05f, 0.45f);
            TexMat("HouseBrick", "red_brick_03", new Color(0.8f, 0.78f, 0.76f), 0.05f, 0.5f);
            TexMat("HouseRoof", "red_slate_roof_tiles_01", new Color(0.6f, 0.6f, 0.62f), 0.1f, 0.6f);
            TexMat("HousePlanks", "weathered_planks", new Color(0.8f, 0.78f, 0.75f), 0.05f, 0.45f);
            TexMat("HouseTrim", "weathered_planks", new Color(0.55f, 0.55f, 0.53f), 0.05f, 0.45f);
            TexMat("HouseConcrete", "concrete_floor_worn_001", new Color(0.7f, 0.7f, 0.7f), 0.05f, 0.55f);
        }

        // ------------------------------------------------------------------ mesh baking helpers
        struct Part { public Mesh mesh; public Matrix4x4 m; public string name; }

        static List<Part> ModelParts(string fbxPath)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            var list = new List<Part>();
            if (go == null) { Debug.LogWarning("[TerrainSetup] missing model " + fbxPath); return list; }
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                list.Add(new Part { mesh = mf.sharedMesh, m = mf.transform.localToWorldMatrix, name = mf.name });
            }
            foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (smr.sharedMesh != null) list.Add(new Part { mesh = smr.sharedMesh, m = smr.transform.localToWorldMatrix, name = smr.name });
            var sb = new System.Text.StringBuilder("[TerrainSetup] model " + Path.GetFileName(fbxPath) + ":");
            foreach (var p in list)
            {
                var b = XformBounds(p);
                sb.Append($" [{p.name} tris={TriCount(p.mesh)} size={b.size.x:F2}x{b.size.y:F2}x{b.size.z:F2}]");
            }
            Debug.Log(sb.ToString());
            return list;
        }

        static int TriCount(Mesh m) { int n = 0; for (int s = 0; s < m.subMeshCount; s++) n += (int)m.GetIndexCount(s) / 3; return n; }

        static Bounds XformBounds(Part p)
        {
            var v = p.mesh.vertices; var b = new Bounds(p.m.MultiplyPoint3x4(v[0]), Vector3.zero);
            foreach (var x in v) b.Encapsulate(p.m.MultiplyPoint3x4(x));
            return b;
        }

        /// Raw combined geometry in model-root space (single submesh).
        class Geo
        {
            public List<Vector3> v = new List<Vector3>(); public List<Vector3> n = new List<Vector3>();
            public List<Vector2> uv = new List<Vector2>(); public List<int> t = new List<int>();
            public Bounds Bounds() { var b = new Bounds(v[0], Vector3.zero); foreach (var x in v) b.Encapsulate(x); return b; }
        }

        static Geo Combine(IEnumerable<Part> parts)
        {
            var g = new Geo();
            foreach (var p in parts)
            {
                int o = g.v.Count;
                var v = p.mesh.vertices; var n = p.mesh.normals; var uv = p.mesh.uv;
                for (int i = 0; i < v.Length; i++)
                {
                    g.v.Add(p.m.MultiplyPoint3x4(v[i]));
                    g.n.Add(n != null && n.Length == v.Length ? p.m.MultiplyVector(n[i]).normalized : Vector3.up);
                    g.uv.Add(uv != null && uv.Length == v.Length ? uv[i] : Vector2.zero);
                }
                for (int s = 0; s < p.mesh.subMeshCount; s++)
                    foreach (int idx in p.mesh.GetTriangles(s)) g.t.Add(idx + o);
            }
            return g;
        }

        /// Split into connected islands (vertices welded by position).
        static List<Geo> Islands(Geo g)
        {
            int nv = g.v.Count;
            int[] par = new int[nv]; for (int i = 0; i < nv; i++) par[i] = i;
            int Find(int a) { while (par[a] != a) { par[a] = par[par[a]]; a = par[a]; } return a; }
            void Union(int a, int b) { a = Find(a); b = Find(b); if (a != b) par[a] = b; }
            var weld = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < nv; i++)
            {
                var k = Vector3Int.RoundToInt(g.v[i] * 1000f);
                if (weld.TryGetValue(k, out int j)) Union(i, j); else weld[k] = i;
            }
            for (int i = 0; i < g.t.Count; i += 3) { Union(g.t[i], g.t[i + 1]); Union(g.t[i], g.t[i + 2]); }
            var groups = new Dictionary<int, Geo>();
            var maps = new Dictionary<int, Dictionary<int, int>>();
            for (int i = 0; i < g.t.Count; i += 3)
            {
                int r = Find(g.t[i]);
                if (!groups.TryGetValue(r, out var dst)) { dst = new Geo(); groups[r] = dst; maps[r] = new Dictionary<int, int>(); }
                var map = maps[r];
                for (int k = 0; k < 3; k++)
                {
                    int src = g.t[i + k];
                    if (!map.TryGetValue(src, out int ni)) { ni = dst.v.Count; map[src] = ni; dst.v.Add(g.v[src]); dst.n.Add(g.n[src]); dst.uv.Add(g.uv[src]); }
                    dst.t.Add(ni);
                }
            }
            return groups.Values.OrderByDescending(x => x.t.Count).ToList();
        }

        /// Rotate about Y by deg, scale (per-axis), move so bounds bottom-center is at origin, build a Mesh.
        static Mesh ToMesh(Geo g, string name, Vector3 scale, float yawDeg = 0f, Vector3? pivotOverride = null)
        {
            var q = Quaternion.Euler(0f, yawDeg, 0f);
            var vs = new Vector3[g.v.Count]; var ns = new Vector3[g.v.Count];
            for (int i = 0; i < vs.Length; i++) { vs[i] = Vector3.Scale(q * g.v[i], scale); ns[i] = (q * g.n[i]); }
            var b = new Bounds(vs[0], Vector3.zero); foreach (var x in vs) b.Encapsulate(x);
            Vector3 pivot = pivotOverride ?? new Vector3(b.center.x, b.min.y, b.center.z);
            for (int i = 0; i < vs.Length; i++) vs[i] -= pivot;
            var m = new Mesh { name = name };
            if (vs.Length > 65000) m.indexFormat = IndexFormat.UInt32;
            m.vertices = vs; m.normals = ns; m.uv = g.uv.ToArray(); m.triangles = g.t.ToArray();
            m.RecalculateBounds(); m.RecalculateTangents();
            return m;
        }

        static Mesh SaveMesh(Mesh m, string path, bool lods)
        {
            if (lods)
            {
                try { MeshLodUtility.GenerateMeshLods(m, 4); }
                catch (System.Exception e) { Debug.LogWarning("[TerrainSetup] mesh LOD generation failed for " + m.name + ": " + e.Message); }
            }
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) { EditorUtility.CopySerialized(m, existing); EditorUtility.SetDirty(existing); return existing; }
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        static GameObject SavePrefab(string path, Mesh mesh, Material mat, ShadowCastingMode shadows, float cullHeight)
        {
            var go = new GameObject(Path.GetFileNameWithoutExtension(path));
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = shadows;
            mr.receiveShadows = true;
            if (cullHeight > 0f)
            {
                var lg = go.AddComponent<LODGroup>();
                lg.SetLODs(new[] { new LOD(cullHeight, new Renderer[] { mr }) });
                lg.RecalculateBounds();
            }
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return prefab;
        }

        static void ClearFolder(string folder)
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { folder }))
                AssetDatabase.DeleteAsset(AssetDatabase.GUIDToAssetPath(guid));
        }

        // ------------------------------------------------------------------ detail meshes
        static void BuildDetails()
        {
            ClearFolder(RES + "/Details");
            // grass card: 3 crossed quads, alpha-clipped Poly-Haven-derived tuft texture
            var grassMat = LitMat("Grass", T(TEX + "/grass_tuft_card.png"), null, null, new Color(0.55f, 0.6f, 0.42f), 0.25f, 0f, true, true, 0.45f);
            var grassMesh = SaveMesh(GrassCard(), RES + "/Meshes/grass_card.asset", false);
            SavePrefab(RES + "/Details/grass_card.prefab", grassMesh, grassMat, ShadowCastingMode.Off, 0f);
            // colour variants: olive and dry/dead (brown) clumps for the verges
            var olive = LitMat("GrassOlive", T(TEX + "/grass_tuft_card.png"), null, null, new Color(0.6f, 0.56f, 0.32f), 0.22f, 0f, true, true, 0.45f);
            SavePrefab(RES + "/Details/grass_card_olive.prefab", grassMesh, olive, ShadowCastingMode.Off, 0f);
            var dry = LitMat("GrassDry", T(TEX + "/grass_tuft_card.png"), null, null, new Color(0.82f, 0.58f, 0.3f), 0.18f, 0f, true, true, 0.45f);
            SavePrefab(RES + "/Details/grass_card_dry.prefab", grassMesh, dry, ShadowCastingMode.Off, 0f);

            Plant("fern_02", 0.8f, 1.5f, new Color(0.75f, 0.8f, 0.7f));
            Plant("shrub_03", 0.9f, 1.6f, new Color(0.75f, 0.75f, 0.7f));
            Plant("shrub_sorrel_01", 0.22f, 0.5f, new Color(0.8f, 0.8f, 0.75f));
        }

        static void Plant(string id, float targetH, float maxW, Color tint)
        {
            string dir = ART + "/" + id + "/textures/";
            var mat = LitMat("Plant_" + id, T(dir + id + "_diff_1k_withalpha.png"), T(dir + id + "_nor_gl_1k.exr"), null, tint, 0.3f, 0f, true, true, 0.4f);
            var parts = ModelParts(ART + "/" + id + "/" + id + ".fbx");
            if (parts.Count == 0) return;
            // variants: separate mesh objects if the FBX has several, else islands of the single mesh if they are plant-sized
            List<Geo> variants;
            if (parts.Count > 1) variants = parts.Select(p => Combine(new[] { p })).OrderByDescending(g => g.t.Count).ToList();
            else variants = new List<Geo> { Combine(parts) };
            int k = 0;
            foreach (var g in variants.Take(3))
            {
                var b = g.Bounds();
                float w = Mathf.Max(b.size.x, b.size.z);
                float s = targetH / Mathf.Max(0.01f, b.size.y);
                if (w * s > maxW) s = maxW / w;
                var mesh = ToMesh(g, id + "_" + k, Vector3.one * s);
                mesh = SaveMesh(mesh, RES + "/Meshes/" + id + "_" + k + ".asset", false);
                SavePrefab(RES + "/Details/" + id + "_" + k + ".prefab", mesh, mat, ShadowCastingMode.Off, 0f);
                Debug.Log($"[TerrainSetup] detail {id}_{k}: tris={g.t.Count / 3} scale={s:F2} size={mesh.bounds.size}");
                k++;
            }
        }

        static Mesh GrassCard()
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            const float w = 0.6f, h = 0.5f;
            for (int k = 0; k < 3; k++)
            {
                float a = k * Mathf.PI / 3f + 0.2f;
                Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (w * 0.5f);
                Vector3 fn = Vector3.Cross(d, Vector3.up).normalized;
                Vector3 nn = (fn * 0.35f + Vector3.up).normalized;       // mostly-up normals = soft, even lighting
                int o = v.Count;
                v.Add(-d); v.Add(-d + Vector3.up * h); v.Add(d + Vector3.up * h); v.Add(d);
                // lean the top a bit
                for (int i = 0; i < 4; i++) n.Add(nn);
                uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(0, 1)); uv.Add(new Vector2(1, 1)); uv.Add(new Vector2(1, 0));
                t.Add(o); t.Add(o + 1); t.Add(o + 2); t.Add(o); t.Add(o + 2); t.Add(o + 3);
            }
            var m = new Mesh { name = "grass_card" };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateBounds(); m.RecalculateTangents();
            return m;
        }

        // ------------------------------------------------------------------ rocks
        static void BuildRocks()
        {
            ClearFolder(RES + "/Rocks");
            Rock("rock_moss_set_01", "rough_1k.jpg", 6, new Color(0.8f, 0.82f, 0.8f));
            Rock("rock_moss_set_02", "rough_1k.jpg", 6, new Color(0.8f, 0.82f, 0.8f));
            Rock("boulder_01", "rough_1k.exr", 1, new Color(0.75f, 0.75f, 0.75f));
            Rock("rock_07", "rough_1k.exr", 1, new Color(0.8f, 0.8f, 0.8f));
            Rock("rock_09", "rough_1k.exr", 1, new Color(0.8f, 0.8f, 0.8f));
        }

        static void Rock(string id, string roughSuffix, int maxVariants, Color tint)
        {
            string dir = ART + "/" + id + "/textures/";
            var mat = LitMat("Rock_" + id, T(dir + id + "_diff_1k.jpg"), T(dir + id + "_nor_gl_1k.exr"), null, tint, 0.22f, 0f);
            var parts = ModelParts(ART + "/" + id + "/" + id + ".fbx");
            if (parts.Count == 0) return;
            // models shipped with LOD0..3 parts: use LOD1 (half the tris) as the base; Unity mesh LODs go further down
            if (parts.Any(p => p.name.Contains("LOD1"))) parts = parts.Where(p => p.name.Contains("LOD1")).ToList();
            var islands = new List<Geo>();
            foreach (var p in parts) islands.AddRange(Islands(Combine(new[] { p })));
            islands = islands.OrderByDescending(g => g.t.Count).ToList();
            if (islands.Count == 0) return;
            float big = islands.Max(g => { var b = g.Bounds(); return Mathf.Max(b.size.x, b.size.z); });
            int k = 0;
            foreach (var g in islands)
            {
                if (k >= maxVariants) break;
                var b = g.Bounds();
                float w = Mathf.Max(b.size.x, b.size.z);
                if (g.t.Count / 3 < 300 || w < big * 0.18f) continue;
                float s = 1f / Mathf.Max(0.01f, w);     // normalized: max horizontal extent = 1 m
                var mesh = ToMesh(g, id + "_" + k, Vector3.one * s);
                mesh = SaveMesh(mesh, RES + "/Meshes/" + id + "_" + k + ".asset", true);
                SavePrefab(RES + "/Rocks/" + id + "_" + k + ".prefab", mesh, mat, ShadowCastingMode.On, 0.012f);
                Debug.Log($"[TerrainSetup] rock {id}_{k}: tris={g.t.Count / 3} size={mesh.bounds.size} lods={mesh.lodCount}");
                k++;
            }
        }

        // ------------------------------------------------------------------ props
        static void BuildStreetLamp()
        {
            const string id = "street_lamp_01";
            string dir = ART + "/" + id + "/textures/";
            var mat = LitMat("StreetLamp", T(dir + id + "_diff_1k.jpg"), T(dir + id + "_nor_gl_1k.exr"), null, new Color(0.7f, 0.7f, 0.7f), 0.35f, 0.5f);
            var parts = ModelParts(ART + "/" + id + "/" + id + ".fbx");
            if (parts.Count == 0) return;
            var g = Combine(parts);
            var b = g.Bounds();
            float s = 6.6f / b.size.y;
            // pole base center and arm direction (top vertices furthest from the pole)
            Vector3 baseC = Vector3.zero; int nb = 0;
            foreach (var x in g.v) if (x.y < b.min.y + b.size.y * 0.05f) { baseC += x; nb++; }
            baseC /= Mathf.Max(1, nb);
            Vector3 headC = Vector3.zero; int nh = 0; float far = 0f;
            foreach (var x in g.v) if (x.y > b.min.y + b.size.y * 0.6f) far = Mathf.Max(far, new Vector2(x.x - baseC.x, x.z - baseC.z).magnitude);
            foreach (var x in g.v)
                if (x.y > b.min.y + b.size.y * 0.6f && new Vector2(x.x - baseC.x, x.z - baseC.z).magnitude > far * 0.75f) { headC += x; nh++; }
            headC /= Mathf.Max(1, nh);
            Vector3 dirXZ = new Vector3(headC.x - baseC.x, 0f, headC.z - baseC.z);
            float yaw = dirXZ.sqrMagnitude > 1e-4f ? Vector3.SignedAngle(dirXZ, Vector3.forward, Vector3.up) : 0f;
            var q = Quaternion.Euler(0f, yaw, 0f);
            Vector3 pivot = Vector3.Scale(q * new Vector3(baseC.x, b.min.y, baseC.z), Vector3.one * s);
            var mesh = ToMesh(g, "street_lamp", Vector3.one * s, yaw, pivot);
            mesh = SaveMesh(mesh, RES + "/Meshes/street_lamp.asset", true);
            float minHeadY = float.MaxValue;
            foreach (var x in g.v)
                if (x.y > b.min.y + b.size.y * 0.6f && new Vector2(x.x - baseC.x, x.z - baseC.z).magnitude > far * 0.75f) minHeadY = Mathf.Min(minHeadY, x.y);
            Vector3 anchor = Vector3.Scale(q * new Vector3(headC.x, minHeadY, headC.z), Vector3.one * s) - pivot;

            var go = new GameObject("StreetLamp");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
            var a = new GameObject("LightAnchor"); a.transform.SetParent(go.transform, false); a.transform.localPosition = anchor;
            var col = go.AddComponent<CapsuleCollider>(); col.radius = 0.15f; col.height = 6.6f; col.center = new Vector3(0, 3.3f, 0);
            PrefabUtility.SaveAsPrefabAsset(go, RES + "/Props/StreetLamp.prefab");
            Object.DestroyImmediate(go);
            Debug.Log($"[TerrainSetup] street lamp: scale={s:F2} yaw={yaw:F0} anchor={anchor} size={mesh.bounds.size}");
        }

        static void BuildGarageDoor()
        {
            const string id = "rollershutter_door";
            string dir = ART + "/" + id + "/textures/";
            LitMat("GarageShutter", T(dir + id + "_diff_1k.jpg"), T(dir + id + "_nor_gl_1k.exr"), null, new Color(0.75f, 0.73f, 0.7f), 0.4f, 0.6f);
            var parts = ModelParts(ART + "/" + id + "/" + id + ".fbx");
            if (parts.Count == 0) return;
            var g = Combine(parts);
            var b = g.Bounds();
            float yaw = b.size.x >= b.size.z ? 0f : 90f;
            var q = Quaternion.Euler(0, yaw, 0);
            Vector3 sz = q * b.size; sz = new Vector3(Mathf.Abs(sz.x), Mathf.Abs(sz.y), Mathf.Abs(sz.z));
            Vector3 scale = new Vector3(5.0f / sz.x, 2.6f / sz.y, Mathf.Min(1f, 0.12f / Mathf.Max(0.01f, sz.z)));
            var mesh = ToMesh(g, "garage_door", scale, yaw);
            SaveMesh(mesh, RES + "/Meshes/garage_door.asset", false);
            Debug.Log($"[TerrainSetup] garage door: raw={b.size} scale={scale} size={mesh.bounds.size}");
        }
    }
}
