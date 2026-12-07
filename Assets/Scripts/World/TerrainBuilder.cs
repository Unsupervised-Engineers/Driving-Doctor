// OWNER: TERRAIN agent. Runtime Unity Terrain for the whole outdoor world:
// heightmap from WorldBuilder's height function (road carved flat, pads flattened), 6 PBR TerrainLayers painted by
// slope / road distance / noise (HDRP height-blend), instanced detail meshes (grass cards, ferns, shrubs, sorrel),
// scattered rocks + boulders (LODGroup-culled), TerrainCollider. Assets come from Resources/Terrain (built by
// DarkRoad.EditorTools.TerrainSetup). Build() returns false when the assets are missing -> WorldBuilder falls back
// to its procedural mesh chunks.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DarkRoad
{
    public static class TerrainBuilder
    {
        // ---- tuning ----
        public const int HeightRes = 1025;          // 720 m / 1024 = 0.70 m per height sample
        public const int AlphaRes = 1024;
        public const int DetailRes = 1024;          // 0.70 m detail cells
        public const int DetailPatch = 32;
        public static float DetailDistance = 70f;   // grass/fern draw distance (also used by mirror cameras)
        public static float PixelError = 3f;

        public static Terrain Terrain;
        public static readonly List<Vector3> RockPositions = new List<Vector3>();

        static float ext, spacing, minY;
        static float[] hw;          // world heights at heightmap nodes (HeightRes^2)

        static float HW => WorldLayout.RoadHalfWidth;

        // layer roles (matched by name, so the asset order doesn't matter)
        const int LEAVES = 0, GROUND = 1, BROWN = 2, MUD = 3, GRAVEL = 4, ROCK = 5, ROLES = 6;
        static readonly string[] RoleIds = { "forest_leaves", "forest_ground", "brown_mud", "mud_forest", "gravel", "rock_wall" };

        public static bool Build(Transform parent, float extent, Func<float, float, float> heightFn)
        {
            Terrain = null;
            var layersAll = Resources.LoadAll<TerrainLayer>("Terrain/Layers");
            if (layersAll == null || layersAll.Length < 2) { Debug.LogWarning("[Terrain] no TerrainLayers in Resources/Terrain/Layers -> mesh fallback"); return false; }
            Array.Sort(layersAll, (a, b) => string.CompareOrdinal(a.name, b.name));
            int[] role = new int[ROLES];
            for (int r = 0; r < ROLES; r++)
            {
                role[r] = -1;
                for (int i = 0; i < layersAll.Length; i++) if (layersAll[i].name.Contains(RoleIds[r])) { role[r] = i; break; }
                if (role[r] < 0) role[r] = Mathf.Min(r, layersAll.Length - 1);
            }

            try
            {
                var t0 = Time.realtimeSinceStartup;
                ext = extent;
                spacing = 2f * ext / (HeightRes - 1);
                var td = new TerrainData();
                td.heightmapResolution = HeightRes;

                // ---- heights ----
                hw = new float[HeightRes * HeightRes];
                float lo = float.MaxValue, hi = float.MinValue;
                for (int j = 0; j < HeightRes; j++)
                {
                    float z = -ext + j * spacing;
                    for (int i = 0; i < HeightRes; i++)
                    {
                        float h = heightFn(-ext + i * spacing, z);
                        hw[j * HeightRes + i] = h;
                        if (h < lo) lo = h; if (h > hi) hi = h;
                    }
                }
                minY = lo - 2f;
                float sizeY = Mathf.Max(10f, hi - lo + 4f);
                td.size = new Vector3(2f * ext, sizeY, 2f * ext);
                var hm = new float[HeightRes, HeightRes];
                for (int j = 0; j < HeightRes; j++)
                    for (int i = 0; i < HeightRes; i++)
                        hm[j, i] = (hw[j * HeightRes + i] - minY) / sizeY;
                td.SetHeights(0, 0, hm);

                // ---- splat ----
                td.alphamapResolution = AlphaRes;
                td.baseMapResolution = 1024;
                td.terrainLayers = layersAll;
                td.SetAlphamaps(0, 0, Paint(layersAll.Length, role));

                // ---- details ----
                BuildDetails(td);

                // ---- object ----
                var go = UnityEngine.Terrain.CreateTerrainGameObject(td);
                go.name = "UnityTerrain";
                go.transform.SetParent(parent, false);
                go.transform.position = new Vector3(-ext, minY, -ext);
                var t = go.GetComponent<Terrain>();
                var mat = Resources.Load<Material>("Terrain/TerrainLit");
                if (mat != null) t.materialTemplate = mat;
                t.drawInstanced = true;
                t.heightmapPixelError = PixelError;
                t.basemapDistance = 180f;
                t.detailObjectDistance = DetailDistance;
                t.detailObjectDensity = 1f;
                t.allowAutoConnect = false;
                t.reflectionProbeUsage = ReflectionProbeUsage.Off;
                t.shadowCastingMode = ShadowCastingMode.On;
                t.drawTreesAndFoliage = true;
                Terrain = t;
                RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
                RenderPipelineManager.beginCameraRendering += OnBeginCamera;
                Debug.Log($"[Terrain] built {2 * ext}m x {sizeY:F0}m, {layersAll.Length} layers, {td.detailPrototypes.Length} detail protos in {(Time.realtimeSinceStartup - t0) * 1000f:F0} ms");
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError("[Terrain] Unity Terrain build failed -> mesh fallback: " + e);
                if (Terrain != null) UnityEngine.Object.Destroy(Terrain.gameObject);
                Terrain = null;
                return false;
            }
        }

        /// Terrain surface height (world) at x,z. Valid after Build() returned true.
        public static float Height(float x, float z)
        {
            return Terrain.SampleHeight(new Vector3(x, 0f, z)) + Terrain.GetPosition().y;
        }

        /// Per-camera detail culling: HDRP calls this BEFORE culling each camera, so the small mirror cameras
        /// (Mirrors.cs: "MirrorCam_*", render to a RenderTexture) skip all terrain grass/ferns/shrubs.
        public static bool MirrorDetails = false;
        static void OnBeginCamera(ScriptableRenderContext ctx, Camera cam)
        {
            if (Terrain == null) { RenderPipelineManager.beginCameraRendering -= OnBeginCamera; return; }
            bool mirror = cam.targetTexture != null && cam.name.StartsWith("MirrorCam");
            bool draw = !mirror || MirrorDetails;
            if (Terrain.drawTreesAndFoliage != draw) Terrain.drawTreesAndFoliage = draw;
        }

        // ------------------------------------------------------------------ helpers
        static float Node(int i, int j) => hw[Mathf.Clamp(j, 0, HeightRes - 1) * HeightRes + Mathf.Clamp(i, 0, HeightRes - 1)];

        /// slope in degrees at world x,z (from the height samples)
        static float SlopeAt(float x, float z)
        {
            int i = Mathf.RoundToInt((x + ext) / spacing), j = Mathf.RoundToInt((z + ext) / spacing);
            float gx = (Node(i + 1, j) - Node(i - 1, j)) / (2f * spacing);
            float gz = (Node(i, j + 1) - Node(i, j - 1)) / (2f * spacing);
            return Mathf.Atan(Mathf.Sqrt(gx * gx + gz * gz)) * Mathf.Rad2Deg;
        }

        static Vector3 NormalAt(float x, float z)
        {
            int i = Mathf.RoundToInt((x + ext) / spacing), j = Mathf.RoundToInt((z + ext) / spacing);
            float gx = Node(i + 1, j) - Node(i - 1, j), gz = Node(i, j + 1) - Node(i, j - 1);
            return new Vector3(-gx, 2f * spacing, -gz).normalized;
        }

        static float S(float a, float b, float x) => RoadPath.Smooth(a, b, x);

        static float PadWeight(float x, float z)
        {
            if (WorldBuilder.InPad(x, z, -3f)) return 1f;
            if (WorldBuilder.InPad(x, z, 0f)) return 0.7f;
            if (WorldBuilder.InPad(x, z, 3f)) return 0.3f;
            return 0f;
        }

        static uint Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 73856093) ^ (uint)(y * 19349663) ^ (uint)(seed * 83492791);
                h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
                return h;
            }
        }
        static float Rand(int x, int y, int seed) => (Hash(x, y, seed) & 0xFFFFFF) / 16777216f;

        // ------------------------------------------------------------------ splat painting
        static float[,,] Paint(int nLayers, int[] role)
        {
            var a = new float[AlphaRes, AlphaRes, nLayers];
            var w = new float[ROLES];
            float step = 2f * ext / (AlphaRes - 1);
            float labR = WorldLayout.LabClearingRadius;
            for (int j = 0; j < AlphaRes; j++)
            {
                float z = -ext + j * step;
                for (int i = 0; i < AlphaRes; i++)
                {
                    float x = -ext + i * step;
                    float rd = WorldBuilder.RoadDistance(x, z);
                    float slope = SlopeAt(x, z);
                    float r = Mathf.Sqrt(x * x + z * z);
                    float n1 = Mathf.PerlinNoise(x * 0.035f + 3.1f, z * 0.035f + 7.7f);
                    float n2 = Mathf.PerlinNoise(x * 0.011f + 13.3f, z * 0.011f + 2.9f);
                    float n3 = Mathf.PerlinNoise(x * 0.09f + 5.5f, z * 0.09f + 1.2f);

                    // forest floor base mix
                    w[LEAVES] = 0.25f + n1 * 1.1f;
                    w[GROUND] = 0.2f + (1f - n1) * 0.9f;
                    w[BROWN] = S(0.42f, 0.68f, n2) * 1.4f;
                    w[MUD] = S(0.55f, 0.8f, n3) * 0.5f;
                    w[GRAVEL] = 0f; w[ROCK] = 0f;
                    float sum = 0f; for (int k = 0; k < ROLES; k++) sum += w[k];
                    for (int k = 0; k < ROLES; k++) w[k] /= sum;

                    // muddy, trampled band just off the shoulder; gravel verge right at the asphalt
                    float mudBand = S(HW + 1.0f, HW + 2.6f, rd) * (1f - S(HW + 4f, HW + 9f, rd));
                    Over(w, MUD, mudBand * (0.35f + 0.35f * n3));
                    Over(w, BROWN, mudBand * 0.3f * n1);
                    float verge = 1f - S(HW + 1.2f, HW + 3.4f, rd);
                    Over(w, GRAVEL, verge * (0.7f + 0.3f * n3));
                    // pads (house drive, stops) + lab clearing: gravel + mud
                    float pad = PadWeight(x, z);
                    if (pad > 0f) { Over(w, GRAVEL, pad * (0.55f + 0.3f * n3)); Over(w, MUD, pad * 0.25f * n1); }
                    float lab = 1f - S(labR - 14f, labR + 6f, r);
                    if (lab > 0f) { Over(w, GROUND, lab * 0.4f); Over(w, GRAVEL, lab * 0.35f * n2); Over(w, MUD, lab * 0.2f * n3); }
                    // steep: exposed rock (road cuts, hill flanks)
                    float rock = S(28f, 42f, slope) * (0.75f + 0.25f * n3);
                    Over(w, ROCK, rock);

                    for (int k = 0; k < nLayers; k++) a[j, i, k] = 0f;
                    for (int k = 0; k < ROLES; k++) a[j, i, role[k]] += w[k];
                }
            }
            return a;
        }

        static void Over(float[] w, int k, float amount)
        {
            amount = Mathf.Clamp01(amount);
            if (amount <= 0f) return;
            for (int q = 0; q < w.Length; q++) w[q] *= 1f - amount;
            w[k] += amount;
        }

        // ------------------------------------------------------------------ details
        struct Proto { public GameObject prefab; public float minW, maxW, minH, maxH, align; }

        static void BuildDetails(TerrainData td)
        {
            var all = Resources.LoadAll<GameObject>("Terrain/Details");
            if (all == null || all.Length == 0) { Debug.LogWarning("[Terrain] no detail prefabs"); return; }
            Array.Sort(all, (a, b) => string.CompareOrdinal(a.name, b.name));
            var protos = new List<DetailPrototype>();
            var kinds = new List<int>();     // 0 grass short, 1 grass tall, 2 fern, 3 shrub, 4 sorrel, 5 dry grass
            void Add(GameObject p, int kind, float minW, float maxW, float minH, float maxH, float align)
            {
                var dp = new DetailPrototype
                {
                    prototype = p, usePrototypeMesh = true, useInstancing = true, renderMode = DetailRenderMode.VertexLit,
                    minWidth = minW, maxWidth = maxW, minHeight = minH, maxHeight = maxH,
                    noiseSpread = 0.6f, healthyColor = Color.white, dryColor = new Color(0.85f, 0.8f, 0.65f),
                    alignToGround = align, positionJitter = 1f, density = 1f, useDensityScaling = true,
                };
                if (!dp.Validate(out string err)) { Debug.LogWarning("[Terrain] detail " + p.name + " invalid: " + err); return; }
                protos.Add(dp); kinds.Add(kind);
            }
            foreach (var p in all)
            {
                string n = p.name;
                if (n.StartsWith("grass_card_dry")) { Add(p, 5, 0.5f, 1.1f, 0.4f, 1.0f, 0.6f); Add(p, 5, 0.7f, 1.2f, 0.9f, 1.6f, 0.4f); }
                else if (n.StartsWith("grass")) { Add(p, 0, 0.5f, 1.05f, 0.35f, 1.0f, 0.6f); Add(p, 1, 0.7f, 1.25f, 1.0f, 1.8f, 0.4f); }
                else if (n.StartsWith("fern")) Add(p, 2, 0.75f, 1.3f, 0.75f, 1.35f, 0.7f);
                else if (n.StartsWith("shrub_sorrel")) Add(p, 4, 0.8f, 1.5f, 0.8f, 1.5f, 0.8f);
                else if (n.StartsWith("shrub")) Add(p, 3, 0.8f, 1.4f, 0.7f, 1.4f, 0.2f);
            }
            if (protos.Count == 0) return;

            td.SetDetailResolution(DetailRes, DetailPatch);
            td.SetDetailScatterMode(DetailScatterMode.InstanceCountMode);
            td.detailPrototypes = protos.ToArray();

            // which prototype indices belong to each kind
            var byKind = new List<int>[6];
            for (int k = 0; k < 6; k++) byKind[k] = new List<int>();
            for (int i = 0; i < kinds.Count; i++) byKind[kinds[i]].Add(i);

            var layers = new int[protos.Count][,];
            for (int i = 0; i < layers.Length; i++) layers[i] = new int[DetailRes, DetailRes];

            float cell = 2f * ext / DetailRes;
            float labSq = WorldLayout.LabHalfSize + 6f, labR = WorldLayout.LabClearingRadius;
            for (int j = 0; j < DetailRes; j++)
            {
                float z = -ext + (j + 0.5f) * cell;
                for (int i = 0; i < DetailRes; i++)
                {
                    float x = -ext + (i + 0.5f) * cell;
                    float rd = WorldBuilder.RoadDistance(x, z);
                    if (rd < HW + 1.7f) continue;                                    // asphalt + shoulder
                    if (Mathf.Abs(x) < labSq && Mathf.Abs(z) < labSq) continue;       // lab building + apron
                    if (WorldBuilder.InPad(x, z, 0f)) continue;                       // house, stops
                    float slope = SlopeAt(x, z);
                    if (slope > 38f) continue;
                    float r = Mathf.Sqrt(x * x + z * z);
                    float pg = Mathf.PerlinNoise(x * 0.025f + 41.2f, z * 0.025f + 17.9f);
                    float pf = Mathf.PerlinNoise(x * 0.04f + 8.6f, z * 0.04f + 63.1f);
                    float slopeK = 1f - S(26f, 38f, slope);

                    // grass: thick on the verge, patches in forest gaps, ring around the lab clearing
                    float verge = 1f - S(HW + 7f, HW + 13f, rd);
                    float pv = Mathf.PerlinNoise(x * 0.16f + 3.7f, z * 0.16f + 12.9f);           // clumps
                    float g = verge * (0.3f + 2.7f * S(0.28f, 0.72f, pv)) * (1f - 0.5f * S(HW + 3f, HW + 10f, rd)) + S(0.52f, 0.72f, pg) * 1.3f * pv;
                    if (r < labR + 12f) g += 1.2f * S(labSq, labSq + 8f, Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)));
                    g *= slopeK;
                    int count = (int)(g + Rand(i, j, 1));
                    if (count > 0)
                    {
                        bool tall = Rand(i, j, 2) < 0.15f + 0.3f * verge;
                        var list = tall && byKind[1].Count > 0 ? byKind[1] : byKind[0];
                        // dry / dead clumps: mostly right at the verge, in noise patches
                        float pd = Mathf.PerlinNoise(x * 0.09f + 51.3f, z * 0.09f + 7.4f);
                        float dryP = (0.12f + 0.45f * (1f - S(HW + 2f, HW + 7f, rd))) * S(0.3f, 0.65f, pd);
                        if (byKind[5].Count > 0 && Rand(i, j, 10) < dryP) list = byKind[5];
                        if (list.Count > 0) layers[list[(int)(Rand(i, j, 11) * list.Count) % list.Count]][j, i] = Mathf.Min(count, 4);
                    }
                    // ferns in the forest (clustered)
                    if (rd > HW + 4.5f && byKind[2].Count > 0)
                    {
                        float p = (0.005f + 0.075f * S(0.48f, 0.85f, pf)) * slopeK;
                        if (Rand(i, j, 3) < p) layers[byKind[2][(int)(Rand(i, j, 4) * byKind[2].Count) % byKind[2].Count]][j, i] = 1;
                    }
                    // shrubs: forest edge along the road, sparse inside
                    if (byKind[3].Count > 0)
                    {
                        float p = (rd < HW + 14f ? 0.012f : 0.0025f) * slopeK;
                        if (Rand(i, j, 5) < p) layers[byKind[3][(int)(Rand(i, j, 6) * byKind[3].Count) % byKind[3].Count]][j, i] = 1;
                    }
                    // sorrel / small leafy ground cover
                    if (byKind[4].Count > 0)
                    {
                        float p = 0.012f * S(0.35f, 0.7f, 1f - pg) * slopeK;
                        if (Rand(i, j, 7) < p) layers[byKind[4][(int)(Rand(i, j, 8) * byKind[4].Count) % byKind[4].Count]][j, i] = 1 + (Rand(i, j, 9) < 0.3f ? 1 : 0);
                    }
                }
            }
            for (int i = 0; i < layers.Length; i++) td.SetDetailLayer(0, 0, i, layers[i]);
        }

        // ------------------------------------------------------------------ rocks
        /// Scatter rocks / boulders (call after Forest.Build so trunks can be avoided). Safe when assets are missing.
        public static void ScatterRocks(Transform parent, List<Vector3> trees)
        {
            RockPositions.Clear();
            var all = Resources.LoadAll<GameObject>("Terrain/Rocks");
            if (all == null || all.Length == 0) return;
            Array.Sort(all, (a, b) => string.CompareOrdinal(a.name, b.name));
            var small = new List<GameObject>(); var big = new List<GameObject>();
            foreach (var p in all) (p.name.StartsWith("rock_moss") ? small : big).Add(p);
            if (small.Count == 0) small = big; if (big.Count == 0) big = small;

            // spatial hash of tree trunks (4 m cells)
            var grid = new Dictionary<long, List<Vector3>>();
            if (trees != null)
                foreach (var t in trees)
                {
                    long k = Key(t.x, t.z);
                    if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<Vector3>();
                    l.Add(t);
                }
            bool NearTree(Vector3 p, float r)
            {
                int cx = Mathf.FloorToInt(p.x / 4f), cz = Mathf.FloorToInt(p.z / 4f);
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                        if (grid.TryGetValue(((long)(cx + dx) << 32) ^ (uint)(cz + dz), out var l))
                            foreach (var t in l) { float ex = t.x - p.x, ez = t.z - p.z; if (ex * ex + ez * ez < r * r) return true; }
                return false;
            }

            var root = new GameObject("Rocks").transform; root.SetParent(parent, false);
            float labSq = WorldLayout.LabHalfSize + 10f;
            const float sp = 11f;
            int n = Mathf.FloorToInt(2f * (WorldBuilder.Ext - 6f) / sp);
            for (int gj = 0; gj < n; gj++)
                for (int gi = 0; gi < n; gi++)
                {
                    float x = -WorldBuilder.Ext + 6f + (gi + Rand(gi, gj, 21)) * sp;
                    float z = -WorldBuilder.Ext + 6f + (gj + Rand(gi, gj, 22)) * sp;
                    if (Mathf.Abs(x) < labSq && Mathf.Abs(z) < labSq) continue;
                    if (Mathf.Sqrt(x * x + z * z) < WorldLayout.LabClearingRadius) continue;
                    if (WorldBuilder.InPad(x, z, 3f)) continue;
                    float rd = WorldBuilder.RoadDistance(x, z);
                    if (rd < HW + 3.5f) continue;
                    float slope = SlopeAt(x, z);
                    float cl = Mathf.PerlinNoise(x * 0.02f + 77f, z * 0.02f + 31f);
                    float p = 0.08f + 0.5f * S(18f, 38f, slope) + 0.2f * S(0.6f, 0.8f, cl);
                    if (Rand(gi, gj, 23) > p) continue;
                    bool isBig = (slope > 24f || Rand(gi, gj, 24) < 0.22f) && rd > HW + 5f;
                    float size = isBig ? Mathf.Lerp(1.4f, 3.4f, Rand(gi, gj, 25)) : Mathf.Lerp(0.45f, 1.3f, Rand(gi, gj, 26));
                    var pos = new Vector3(x, 0f, z);
                    if (NearTree(pos, size * 0.5f + 0.5f)) continue;
                    var list = isBig ? big : small;
                    Place(root, list[(int)(Rand(gi, gj, 27) * list.Count) % list.Count], pos, size, Rand(gi, gj, 28), size >= 1.0f);
                }

            // small stones along the verges (no colliders)
            var road = GameRefs.Road;
            if (road != null)
            {
                int k = 0;
                for (float s = 20f; s < road.Length - 40f; s += 5f, k++)
                {
                    if (Rand(k, 3, 31) > 0.33f) continue;
                    float side = Rand(k, 3, 32) < 0.5f ? -1f : 1f;
                    float lat = side * (HW + 2.3f + Rand(k, 3, 33) * 3.5f);
                    Vector3 pos = road.GetPoint(s) + road.GetRight(s) * lat;
                    if (WorldBuilder.InPad(pos.x, pos.z, 2f)) continue;
                    if (WorldBuilder.RoadDistance(pos.x, pos.z) < HW + 2f) continue;
                    if (NearTree(pos, 0.6f)) continue;
                    Place(root, small[(int)(Rand(k, 3, 34) * small.Count) % small.Count], pos, Mathf.Lerp(0.22f, 0.6f, Rand(k, 3, 35)), Rand(k, 3, 36), false);
                }
            }
            Debug.Log("[Terrain] rocks placed: " + RockPositions.Count);
        }

        static long Key(float x, float z) => ((long)Mathf.FloorToInt(x / 4f) << 32) ^ (uint)Mathf.FloorToInt(z / 4f);

        static void Place(Transform root, GameObject prefab, Vector3 pos, float size, float rnd, bool collider)
        {
            Vector3 nrm = NormalAt(pos.x, pos.z);
            Quaternion rot = Quaternion.FromToRotation(Vector3.up, Vector3.Lerp(Vector3.up, nrm, 0.7f).normalized)
                             * Quaternion.Euler((rnd - 0.5f) * 14f, rnd * 360f, (rnd * 7.3f % 1f - 0.5f) * 14f);
            var go = UnityEngine.Object.Instantiate(prefab, root);
            go.name = prefab.name;
            float hgt = 0.5f;
            var mf = go.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null) hgt = mf.sharedMesh.bounds.size.y;
            pos.y = WorldBuilder.GroundHeight(pos.x, pos.z) - hgt * size * 0.22f;     // sink a bit into the soil
            go.transform.SetPositionAndRotation(pos, rot);
            go.transform.localScale = Vector3.one * size;
            if (collider && mf != null && mf.sharedMesh != null)
            {
                var b = mf.sharedMesh.bounds;
                var bc = go.AddComponent<BoxCollider>();
                bc.center = b.center; bc.size = b.size * 0.85f;
            }
            go.isStatic = true;
            RockPositions.Add(pos);
        }
    }
}
