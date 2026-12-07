// OWNER: Trees agent (phase 2 realism). Dense conifer forest:
//  - procedural spruce/fir/snag meshes (ConiferGen) = tapered bark trunk + alpha-cut branch cards using a needle atlas
//    rendered from Poly Haven's fir_sapling (CC0). 3 LODs (cards / fewer cards / drooping "umbrella" layers).
//    Meshes + HDRP materials are baked by DarkRoad.EditorTools.TreesSetup into Resources/Trees/; if missing, the meshes
//    are generated at runtime and plain Mats are used.
//  - drawn with GPU instancing (Graphics.RenderMeshInstanced) per 96 m cell, per-tree LOD by distance to the active view
//    camera (ForestRenderer). Unity culls each cell batch per camera (main + mirrors + shadow views).
//  - undergrowth: fir saplings + low spreading seedlings (Sapling/Bush variants) clustered around trunks and along the
//    road edge, short cull distance, no LOD2.
//  - forest-floor debris (Poly Haven stumps, fallen dead trunks, dry branches, pine roots) as LODGroup prefabs.
//  - trunk CapsuleColliders only near the road (as before).
// Public contract kept: Forest.Build(Transform root), Forest.TreePositions, Forest.TreeCount.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DarkRoad
{
    public static class Forest
    {
        public const float CellSize = 96f;
        public const float Spacing = 5.9f;          // jittered grid spacing (m) — main density knob
        public static int TreeCount;
        public static readonly List<Vector3> TreePositions = new List<Vector3>();
        public static int DebrisCount;
        public static int UndergrowthCount;

        public static void Build(Transform root)
        {
            var parent = new GameObject("Forest").transform; parent.SetParent(root, false);
            var colParent = new GameObject("TreeColliders").transform; colParent.SetParent(parent, false);
            var rng = new System.Random(84);
            float R() => (float)rng.NextDouble();

            int nv = ConiferGen.Variants.Length;
            float ext = WorldBuilder.Ext - 6f;
            int cells = Mathf.CeilToInt(2f * ext / CellSize);
            float hw = WorldLayout.RoadHalfWidth;
            TreePositions.Clear(); TreeCount = 0;

            var cellPos = new Dictionary<int, List<Vector3>[]>();
            var cellMtx = new Dictionary<int, List<Matrix4x4>[]>();
            var cellMinY = new Dictionary<int, float>();
            var cellMaxY = new Dictionary<int, float>();
            var treeScale = new List<float>();
            var treeVar = new List<int>();

            void AddToCell(int v, Vector3 basePos, Matrix4x4 m, float sc)
            {
                int ci = Mathf.Clamp((int)((basePos.x + ext) / CellSize), 0, cells - 1);
                int cj = Mathf.Clamp((int)((basePos.z + ext) / CellSize), 0, cells - 1);
                int key = cj * cells + ci;
                float y = basePos.y;
                if (!cellPos.TryGetValue(key, out var pl))
                {
                    pl = new List<Vector3>[nv]; var ml = new List<Matrix4x4>[nv];
                    for (int k = 0; k < nv; k++) { pl[k] = new List<Vector3>(); ml[k] = new List<Matrix4x4>(); }
                    cellPos[key] = pl; cellMtx[key] = ml; cellMinY[key] = y; cellMaxY[key] = y;
                }
                pl[v].Add(basePos); cellMtx[key][v].Add(m);
                cellMinY[key] = Mathf.Min(cellMinY[key], y);
                cellMaxY[key] = Mathf.Max(cellMaxY[key], y + ConiferGen.Variants[v].height * sc);
            }

            for (float gz = -ext; gz <= ext; gz += Spacing)
                for (float gx = -ext; gx <= ext; gx += Spacing)
                {
                    float x = gx + (R() - 0.5f) * Spacing * 0.9f;
                    float z = gz + (R() - 0.5f) * Spacing * 0.9f;
                    float sRand = R(), vRand = R(), yaw = R() * 360f, tiltA = R(), tiltB = R(), wRand = R();
                    if (Mathf.Abs(x) > ext || Mathf.Abs(z) > ext) continue;
                    if (x * x + z * z < (WorldLayout.LabClearingRadius + 2f) * (WorldLayout.LabClearingRadius + 2f)) continue;
                    float rd = WorldBuilder.RoadDistance(x, z);
                    if (rd < hw + 7f) continue;
                    if (WorldBuilder.InPad(x, z, 3f)) continue;
                    float clearing = Mathf.PerlinNoise(x * 0.021f + 3.3f, z * 0.021f + 7.7f);
                    if (clearing < 0.24f && rd > hw + 14f) continue;
                    if (clearing < 0.32f && wRand < 0.5f && rd > hw + 14f) continue;   // thinning at clearing edges

                    int v = PickVariant(x, z, rd - hw, vRand);
                    float y = WorldBuilder.GroundHeight(x, z);
                    float sc = Mathf.Lerp(0.78f, 1.22f, sRand);
                    if (clearing < 0.42f) sc *= 0.85f;
                    float sxz = sc * Mathf.Lerp(0.9f, 1.1f, tiltA);
                    var rot = Quaternion.Euler((tiltA - 0.5f) * 4f, yaw, (tiltB - 0.5f) * 4f);
                    Vector3 basePos = new Vector3(x, y, z);
                    var m = Matrix4x4.TRS(basePos, rot, new Vector3(sxz, sc, sxz));

                    AddToCell(v, basePos, m, sc);

                    TreePositions.Add(basePos); TreeCount++;
                    treeScale.Add(sc); treeVar.Add(v);

                    if (rd < hw + 16f)
                    {
                        float tr = ConiferGen.Variants[v].trunkR * sxz;
                        var c = new GameObject("Tree");
                        c.transform.SetParent(colParent, false);
                        c.transform.position = basePos + Vector3.up * 2.5f;
                        var cap = c.AddComponent<CapsuleCollider>();
                        cap.radius = tr + 0.05f; cap.height = 5f; cap.direction = 1;
                        c.isStatic = true;
                    }
                }

            // ---- undergrowth: saplings / seedlings around trunks (regeneration under gaps) + a dense road-edge fringe ----
            UndergrowthCount = 0;
            var urng = new System.Random(4848);
            float U() => (float)urng.NextDouble();
            bool UgOk(float x, float z)
            {
                if (Mathf.Abs(x) > ext || Mathf.Abs(z) > ext) return false;
                if (x * x + z * z < (WorldLayout.LabClearingRadius + 1f) * (WorldLayout.LabClearingRadius + 1f)) return false;
                if (WorldBuilder.RoadDistance(x, z) < hw + 4.2f) return false;
                return !WorldBuilder.InPad(x, z, 2f);
            }
            void Plant(float x, float z, bool bush, float sMul)
            {
                int v = bush ? ConiferGen.Bush : ConiferGen.Sapling;
                float y = WorldBuilder.GroundHeight(x, z);
                float sc = Mathf.Lerp(0.6f, 1.25f, U()) * sMul;
                var rot = Quaternion.Euler((U() - 0.5f) * 8f, U() * 360f, (U() - 0.5f) * 8f);
                var bp = new Vector3(x, y - 0.05f, z);
                AddToCell(v, bp, Matrix4x4.TRS(bp, rot, new Vector3(sc, sc, sc)), sc);
                UndergrowthCount++;
            }
            int treeN = TreePositions.Count;
            for (int i = 0; i < treeN; i++)
            {
                var p = TreePositions[i];
                float rd = WorldBuilder.RoadDistance(p.x, p.z);
                float chance = rd < 45f ? 0.95f : rd < 120f ? 0.6f : 0.3f;
                int n = 0;
                while (U() < chance && n < 4) { n++; chance *= 0.7f; }
                for (int k = 0; k < n; k++)
                {
                    float a = U() * 6.2832f, d = Mathf.Lerp(1.6f, 4.2f, U());
                    float x = p.x + Mathf.Cos(a) * d, z = p.z + Mathf.Sin(a) * d;
                    if (!UgOk(x, z)) continue;
                    Plant(x, z, U() < 0.45f, 1f);
                }
            }
            {   // road-edge fringe: a broken line of young firs / seedlings between the shoulder and the first trunks
                var road = GameRefs.Road;
                if (road != null)
                    for (float sPos = 0f; sPos < road.Length; sPos += 1.6f + U() * 2.2f)
                    {
                        Vector3 c = road.GetPoint(sPos), rgt = road.GetRight(sPos);
                        for (int side = -1; side <= 1; side += 2)
                        {
                            if (U() < 0.2f) continue;
                            float off = hw + Mathf.Lerp(4.6f, 9.5f, U());
                            float x = c.x + rgt.x * off * side, z = c.z + rgt.z * off * side;
                            if (!UgOk(x, z)) continue;
                            if (Mathf.PerlinNoise(x * 0.05f + 1.7f, z * 0.05f + 9.1f) < 0.32f) continue;   // gaps
                            Plant(x, z, U() < 0.5f, 0.9f);
                        }
                    }
            }

            // ---- renderer ----
            var fr = parent.gameObject.AddComponent<ForestRenderer>();
            var meshes = new Mesh[nv, ConiferGen.LodCount];
            var mats = new Material[nv, 2];
            Material bark = LoadMat("Trees_Bark", "Bark"), barkDead = LoadMat("Trees_BarkDead", "Bark");
            Material nee = LoadMat("Trees_Needles", "PineNeedles"), neeDead = LoadMat("Trees_NeedlesDead", "PineNeedles");
            for (int v = 0; v < nv; v++)
            {
                for (int l = 0; l < ConiferGen.LodCount; l++)
                {
                    string mn = ConiferGen.MeshName(v, l);
                    var mesh = Resources.Load<Mesh>("Trees/Meshes/" + mn);
                    if (mesh == null) mesh = ConiferGen.Build(v, l);
                    meshes[v, l] = mesh;
                }
                bool dead = ConiferGen.Variants[v].dead;
                mats[v, 0] = dead ? barkDead : bark;
                mats[v, 1] = dead ? neeDead : nee;
            }
            var cellList = new List<ForestRenderer.Cell>();
            foreach (var kv in cellPos)
            {
                int ci = kv.Key % cells, cj = kv.Key / cells;
                float x0 = -ext + ci * CellSize, z0 = -ext + cj * CellSize;
                float y0 = cellMinY[kv.Key] - 1f, y1 = cellMaxY[kv.Key] + 2f;
                var b = new Bounds(new Vector3(x0 + CellSize * 0.5f, (y0 + y1) * 0.5f, z0 + CellSize * 0.5f),
                                   new Vector3(CellSize + 12f, y1 - y0, CellSize + 12f));
                var c = new ForestRenderer.Cell(b, nv, ConiferGen.LodCount);
                for (int v = 0; v < nv; v++) { c.pos[v] = kv.Value[v].ToArray(); c.SetMatrices(v, cellMtx[kv.Key][v].ToArray()); }
                cellList.Add(c);
            }
            fr.Init(meshes, mats, cellList);

            // ---- debris ----
            var dParent = new GameObject("ForestDebris").transform; dParent.SetParent(parent, false);
            ScatterDebris(dParent, ext, treeScale, treeVar);

            Debug.Log("[DarkRoad] Forest: " + TreeCount + " trees + " + UndergrowthCount + " undergrowth in " + cellList.Count + " cells, " + DebrisCount + " debris" +
                      (Resources.Load<Mesh>("Trees/Meshes/" + ConiferGen.MeshName(0, 0)) ? " (baked meshes)" : " (runtime meshes)"));
        }

        static int PickVariant(float x, float z, float edge, float r)
        {
            // weights: SpruceTall, SpruceMid, FirFull, Young, SpruceSparse, Snag
            var V = ConiferGen.Variants;
            float patch = Mathf.PerlinNoise(x * 0.013f + 11.1f, z * 0.013f + 2.7f);
            float w0 = V[0].weight * (0.5f + patch * 1.4f), w1 = V[1].weight, w2 = V[2].weight, w3 = V[3].weight * (1.6f - patch);
            float w4 = V[4].weight, w5 = V[5].weight;
            if (edge < 16f) { w2 *= 2.2f; w3 *= 1.7f; w0 *= 0.6f; }      // road edge: fuller, lower-branched trees
            float sum = w0 + w1 + w2 + w3 + w4 + w5, t = r * sum;
            if ((t -= w0) < 0) return 0;
            if ((t -= w1) < 0) return 1;
            if ((t -= w2) < 0) return 2;
            if ((t -= w3) < 0) return 3;
            if ((t -= w4) < 0) return 4;
            return 5;
        }

        static Material LoadMat(string res, string fallback)
        {
            var m = Resources.Load<Material>("Trees/" + res);
            if (m == null)
            {
                m = new Material(Mats.Get(fallback));
                if (res.Contains("Dead")) m.color = m.color * new Color(0.9f, 0.75f, 0.6f);
            }
            if (!m.enableInstancing) m.enableInstancing = true;
            return m;
        }

        // ---------------- forest-floor debris ----------------
        struct DebrisKind { public string prefab; public int count; public float sMin, sMax, roadMin; public bool log; }

        static void ScatterDebris(Transform parent, float ext, List<float> treeScale, List<int> treeVar)
        {
            DebrisCount = 0;
            var rng = new System.Random(8484);
            float R() => (float)rng.NextDouble();
            float hw = WorldLayout.RoadHalfWidth;

            // spatial hash of trunks to avoid intersecting them
            var grid = new Dictionary<long, List<int>>();
            long Key(int gx, int gz) => ((long)gx << 32) ^ (uint)gz;
            for (int i = 0; i < TreePositions.Count; i++)
            {
                var p = TreePositions[i]; long k = Key(Mathf.FloorToInt(p.x / 4f), Mathf.FloorToInt(p.z / 4f));
                if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<int>();
                l.Add(i);
            }
            bool NearTrunk(float x, float z, float r)
            {
                int gx = Mathf.FloorToInt(x / 4f), gz = Mathf.FloorToInt(z / 4f);
                for (int a = -1; a <= 1; a++) for (int b = -1; b <= 1; b++)
                        if (grid.TryGetValue(Key(gx + a, gz + b), out var l))
                            foreach (int i in l)
                            {
                                var p = TreePositions[i]; float dx = p.x - x, dz = p.z - z;
                                if (dx * dx + dz * dz < r * r) return true;
                            }
                return false;
            }

            var kinds = new[]
            {
                new DebrisKind { prefab = "Debris_tree_stump_01", count = 70, sMin = 0.8f, sMax = 1.35f, roadMin = 5f },
                new DebrisKind { prefab = "Debris_tree_stump_02", count = 70, sMin = 0.8f, sMax = 1.35f, roadMin = 5f },
                new DebrisKind { prefab = "Debris_dead_tree_trunk", count = 90, sMin = 1.9f, sMax = 2.9f, roadMin = 6f, log = true },
                new DebrisKind { prefab = "Debris_dry_branches_medium_01_a", count = 110, sMin = 1.0f, sMax = 1.7f, roadMin = 3.5f },
                new DebrisKind { prefab = "Debris_dry_branches_medium_01_b", count = 90, sMin = 1.0f, sMax = 1.7f, roadMin = 3.5f },
                new DebrisKind { prefab = "Debris_dry_branches_medium_01_c", count = 90, sMin = 1.0f, sMax = 1.7f, roadMin = 3.5f },
            };
            Material barkFb = Mats.Get("Bark");
            foreach (var k in kinds)
            {
                var pf = Resources.Load<GameObject>("Trees/" + k.prefab);
                int placed = 0, tries = 0;
                while (placed < k.count && tries++ < k.count * 30)
                {
                    float x = (R() * 2f - 1f) * ext, z = (R() * 2f - 1f) * ext;
                    float yaw = R() * 360f, s = Mathf.Lerp(k.sMin, k.sMax, R()), extraR = R();
                    if (x * x + z * z < (WorldLayout.LabClearingRadius + 3f) * (WorldLayout.LabClearingRadius + 3f)) continue;
                    float rd = WorldBuilder.RoadDistance(x, z);
                    if (rd < hw + k.roadMin) continue;
                    if (rd > 150f && extraR < 0.6f) continue;                 // concentrate where the player can see it
                    if (WorldBuilder.InPad(x, z, 2f)) continue;
                    Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
                    Vector3 pos; Quaternion rot;
                    if (k.log)
                    {
                        float half = 1.5f * s;
                        Vector3 a = new Vector3(x, 0, z) - dir * half, b = new Vector3(x, 0, z) + dir * half;
                        if (NearTrunk(a.x, a.z, 1.0f) || NearTrunk(b.x, b.z, 1.0f) || NearTrunk(x, z, 1.0f)) continue;
                        if (WorldBuilder.RoadDistance(a.x, a.z) < hw + k.roadMin || WorldBuilder.RoadDistance(b.x, b.z) < hw + k.roadMin) continue;
                        float ha = WorldBuilder.GroundHeight(a.x, a.z), hb = WorldBuilder.GroundHeight(b.x, b.z);
                        float pitch = Mathf.Atan2(hb - ha, 2f * half) * Mathf.Rad2Deg;
                        pos = new Vector3(x, Mathf.Min((ha + hb) * 0.5f, WorldBuilder.GroundHeight(x, z)) - 0.06f * s, z);
                        rot = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(0f, 0f, pitch) * Quaternion.Euler((extraR - 0.5f) * 40f, 0f, 0f);
                    }
                    else
                    {
                        if (NearTrunk(x, z, 1.1f * s)) continue;
                        pos = new Vector3(x, WorldBuilder.GroundHeight(x, z) - 0.04f * s, z);
                        rot = Quaternion.FromToRotation(Vector3.up, GroundNormal(x, z)) * Quaternion.Euler(0f, yaw, 0f);
                    }
                    Spawn(parent, pf, k, pos, rot, s, barkFb);
                    placed++;
                }
            }

            // pine roots at the base of some trees (mostly where they can be seen from the road)
            var roots = new[] { Resources.Load<GameObject>("Trees/Debris_pine_roots_a"), Resources.Load<GameObject>("Trees/Debris_pine_roots_b") };
            if (roots[0] != null || roots[1] != null)
                for (int i = 0; i < TreePositions.Count; i++)
                {
                    var p = TreePositions[i];
                    float r = R(), yaw = R() * 360f, sr = R();
                    if (treeVar[i] == 3) continue;                                // not on young trees
                    float rd = WorldBuilder.RoadDistance(p.x, p.z);
                    float chance = rd < 40f ? 0.16f : 0.03f;
                    if (r > chance) continue;
                    var pf = roots[(i & 1)] ?? roots[1 - (i & 1)];
                    var rk = new DebrisKind { prefab = pf.name, sMin = 1f, sMax = 1f };
                    float s = treeScale[i] * Mathf.Lerp(1.1f, 1.7f, sr);
                    Vector3 off = Quaternion.Euler(0f, yaw, 0f) * new Vector3(0.25f * s, 0f, 0f);
                    var pos = p + off; pos.y = WorldBuilder.GroundHeight(pos.x, pos.z) - 0.05f;
                    Spawn(parent, pf, rk, pos, Quaternion.FromToRotation(Vector3.up, GroundNormal(p.x, p.z)) * Quaternion.Euler(0f, yaw, 0f), s, barkFb);
                }
        }

        static Vector3 GroundNormal(float x, float z)
        {
            const float e = 0.8f;
            float hx = WorldBuilder.GroundHeight(x + e, z) - WorldBuilder.GroundHeight(x - e, z);
            float hz = WorldBuilder.GroundHeight(x, z + e) - WorldBuilder.GroundHeight(x, z - e);
            return Vector3.Lerp(Vector3.up, new Vector3(-hx, 2f * e, -hz).normalized, 0.8f).normalized;
        }

        static void Spawn(Transform parent, GameObject pf, DebrisKind k, Vector3 pos, Quaternion rot, float s, Material barkFb)
        {
            GameObject go;
            if (pf != null)
            {
                go = Object.Instantiate(pf, pos, rot, parent);
                go.transform.localScale = Vector3.one * s;
            }
            else
            {
                // primitive fallback (prefabs not baked)
                if (k.prefab.Contains("branches") || k.prefab.Contains("roots")) return;
                go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Object.Destroy(go.GetComponent<Collider>());
                go.transform.SetParent(parent, false);
                go.GetComponent<MeshRenderer>().sharedMaterial = barkFb;
                if (k.log) { go.transform.SetPositionAndRotation(pos + Vector3.up * 0.14f * s, rot * Quaternion.Euler(0, 0, 90f)); go.transform.localScale = new Vector3(0.28f * s, 1.5f * s, 0.28f * s); }
                else { go.transform.SetPositionAndRotation(pos + Vector3.up * 0.2f * s, rot); go.transform.localScale = new Vector3(0.7f * s, 0.2f * s, 0.7f * s); }
            }
            go.isStatic = true;
            DebrisCount++;
        }
    }

    /// Procedural conifer meshes. Submesh 0 = bark, submesh 1 = needle cards (alpha-cut, double-sided).
    /// Needle atlas (2x2, v up): top row = fir sapling seen from above (radial "star" sprays) A | B,
    /// bottom row = fir sapling seen from the side (used as hanging branch sprays + leader) A | B.
    public static class ConiferGen
    {
        public struct Variant
        {
            public string name; public float height, crownBase, radius, trunkR, step, droop, weight; public int cards, seed; public bool dead, small;
        }

        public const int LodCount = 3;
        public static readonly Variant[] Variants =
        {
            new Variant { name = "SpruceTall",   height = 22f, crownBase = 0.30f, radius = 3.5f, trunkR = 0.30f, step = 0.55f, cards = 5, droop = 0.42f, seed = 11, weight = 0.27f },
            new Variant { name = "SpruceMid",    height = 16f, crownBase = 0.18f, radius = 2.9f, trunkR = 0.22f, step = 0.50f, cards = 5, droop = 0.38f, seed = 23, weight = 0.27f },
            new Variant { name = "FirFull",      height = 11f, crownBase = 0.06f, radius = 2.5f, trunkR = 0.16f, step = 0.42f, cards = 5, droop = 0.34f, seed = 37, weight = 0.20f },
            new Variant { name = "Young",        height = 6.5f, crownBase = 0.04f, radius = 1.6f, trunkR = 0.09f, step = 0.36f, cards = 4, droop = 0.28f, seed = 41, weight = 0.13f },
            new Variant { name = "SpruceSparse", height = 19f, crownBase = 0.48f, radius = 2.5f, trunkR = 0.25f, step = 0.70f, cards = 4, droop = 0.50f, seed = 53, weight = 0.08f },
            new Variant { name = "Snag",         height = 13f, crownBase = 0.30f, radius = 1.8f, trunkR = 0.24f, step = 0.60f, cards = 0, droop = 0.50f, seed = 67, weight = 0.05f, dead = true },
            // undergrowth (never picked by Forest.PickVariant; planted by the undergrowth pass, culled early, no LOD2)
            new Variant { name = "Sapling",      height = 3.4f, crownBase = 0.06f, radius = 0.95f, trunkR = 0.045f, step = 0.26f, cards = 4, droop = 0.22f, seed = 71, weight = 0f, small = true },
            new Variant { name = "Bush",         height = 1.3f, crownBase = 0.0f, radius = 0.95f, trunkR = 0.03f, step = 0.18f, cards = 5, droop = 0.16f, seed = 83, weight = 0f, small = true },
        };
        public const int Sapling = 6, Bush = 7;

        public static string MeshName(int v, int lod) => "Conifer_" + Variants[v].name + "_LOD" + lod;

        static readonly Vector2[] StarC = { new Vector2(0.25f, 0.75f), new Vector2(0.75f, 0.75f) };
        static readonly Vector2[] SideO = { new Vector2(0f, 0f), new Vector2(0.5f, 0f) };
        const float StarR = 0.243f, Tile = 0.5f;

        class B
        {
            public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<int>[] t = { new List<int>(), new List<int>() };
            public int Add(Vector3 p, Vector3 nn, Vector2 u) { v.Add(p); n.Add(nn); uv.Add(u); return v.Count - 1; }
            public void Tri(int s, int a, int b, int c) { t[s].Add(a); t[s].Add(b); t[s].Add(c); }
        }

        struct Shape { public float lx, lz, wig, ph1, ph2; }

        static Vector3 Axis(in Shape s, float y) =>
            new Vector3(s.lx * y + s.wig * Mathf.Sin(y * 0.9f + s.ph1), y, s.lz * y + s.wig * Mathf.Sin(y * 0.7f + s.ph2));

        static float TrunkRadius(in Variant t, float y, float yTop, float topR)
        {
            float u = Mathf.Clamp01(y / yTop);
            float r = Mathf.Lerp(t.trunkR, topR, Mathf.Pow(u, 0.85f));
            r += t.trunkR * 0.55f * Mathf.Exp(-Mathf.Max(0f, y) / 0.5f);      // root flare
            return r;
        }

        static float Profile(in Variant t, float y)
        {
            float yb = t.crownBase * t.height;
            float u = Mathf.Clamp01((y - yb) / (t.height - yb));
            float r = t.radius * Mathf.Pow(1f - u, 0.92f) * Mathf.Lerp(0.72f, 1f, Mathf.Clamp01(u / 0.12f));
            return Mathf.Max(r, 0.28f);
        }

        public static Mesh Build(int vi, int lod)
        {
            var t = Variants[vi];
            var sr = new System.Random(t.seed);
            float F(System.Random r) => (float)r.NextDouble();
            var sh = new Shape { lx = (F(sr) - 0.5f) * 0.024f, lz = (F(sr) - 0.5f) * 0.024f, wig = 0.03f + F(sr) * 0.05f, ph1 = F(sr) * 6.28f, ph2 = F(sr) * 6.28f };
            var r = new System.Random(t.seed * 31 + lod * 977);
            var b = new B();
            float H = t.height, yb = t.crownBase * H;

            // ---- trunk ----
            int sides = lod == 0 ? 9 : lod == 1 ? 5 : 3;
            int segs = lod == 0 ? 12 : lod == 1 ? 5 : 2;
            float yTop = t.dead ? H : (lod == 2 ? Mathf.Min(H * 0.8f, yb + 2f + H * 0.25f) : H - 0.3f);
            float topR = t.dead ? t.trunkR * 0.32f : 0.025f;
            Trunk(b, sh, t, sides, segs, yTop, topR);

            if (t.dead) { Snag(b, sh, t, lod, r); return ToMesh(b, MeshName(vi, lod)); }

            // ---- dead stubs below the crown (LOD0 only) ----
            if (lod == 0)
                for (float y = 1.3f; y < yb - 0.2f; y += 0.35f + F(r) * 0.4f)
                {
                    float phi = F(r) * 6.283f;
                    Vector3 d = new Vector3(Mathf.Cos(phi), 0f, Mathf.Sin(phi));
                    Vector3 dir = (d * Mathf.Cos(0.35f) - Vector3.up * Mathf.Sin(0.1f + F(r) * 0.5f)).normalized;
                    float len = 0.3f + F(r) * 1.1f * Mathf.Clamp01((y + 2f) / Mathf.Max(1f, yb));
                    Cone(b, 0, Axis(sh, y) + d * TrunkRadius(t, y, yTop, topR) * 0.7f, dir, len, 0.035f, 0.006f, 3);
                }

            // ---- branch cards ----
            float leaderH = Mathf.Clamp(H * 0.15f, Mathf.Min(1.1f, H * 0.3f), 3.2f);
            if (lod < 2)
            {
                float step = t.step * (lod == 0 ? 1f : 2.1f);
                float lenMul = lod == 0 ? 1f : 1.13f;
                int grid = lod == 0 ? 3 : 2;
                int whorl = 0;
                float yEnd = H - leaderH * 0.65f;
                for (float y = yb + 0.15f; y < yEnd; y += step * (0.85f + 0.3f * F(r)), whorl++)
                {
                    float prof = Profile(t, y);
                    int n = t.cards + (lod == 0 ? 0 : -1) + (F(r) < 0.3f ? 1 : 0) - (F(r) < 0.25f ? 1 : 0);
                    if (prof < 0.9f) n = Mathf.Min(n, 3);
                    n = Mathf.Max(n, 3);
                    float az0 = whorl * 2.39996f + F(r);
                    Vector3 c = Axis(sh, y);
                    float tr = TrunkRadius(t, y, yTop, topR);
                    for (int k = 0; k < n; k++)
                    {
                        if (t.name == "SpruceSparse" && F(r) < 0.3f) continue;
                        float phi = az0 + k * 6.2832f / n + (F(r) - 0.5f) * 0.7f;
                        Vector3 d = new Vector3(Mathf.Cos(phi), 0f, Mathf.Sin(phi));
                        float L = prof * (0.8f + 0.32f * F(r)) * lenMul;
                        Vector3 P = c + d * tr * 0.6f + Vector3.up * (F(r) - 0.5f) * step * 0.4f;
                        bool spray = ((k + whorl) % 3 == 0);
                        if (spray)
                            Spray(b, 1, P, c, d, L * 1.05f, 0.15f + F(r) * 0.45f, (F(r) - 0.5f) * 80f, t.droop * 0.6f, (k + whorl) & 1, lod == 0 ? 3 : 2);
                        else
                            Fan(b, 1, P, c, d, L, t.droop * (0.75f + 0.5f * F(r)), (k + whorl) & 1, F(r) * 6.283f, (F(r) - 0.5f) * 0.5f, grid);
                    }
                }
            }
            else
            {
                // LOD2: stacked drooping "umbrellas" with the star texture
                int layers = Mathf.Clamp(Mathf.RoundToInt((H - yb) / (t.radius * 0.8f)), 3, 7);
                for (int i = 0; i < layers; i++)
                {
                    float u = i / (float)layers;
                    float y = yb + 0.2f + (H - leaderH * 0.7f - yb) * Mathf.Pow(u, 0.85f);
                    float rr = Profile(t, y) * 1.05f;
                    Umbrella(b, 1, Axis(sh, y) + Vector3.up * rr * t.droop * 0.6f, rr, t.droop * 1.15f, 7, i & 1, F(r) * 6.283f);
                }
            }
            // leader / crown tip
            Crossed(b, 1, Axis(sh, H - leaderH * 0.95f), leaderH * 1.05f, F(r) * 3.1f, vi & 1);
            return ToMesh(b, MeshName(vi, lod));
        }

        static Mesh ToMesh(B b, string name)
        {
            var m = new Mesh { name = name };
            if (b.v.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(b.v); m.SetNormals(b.n); m.SetUVs(0, b.uv);
            m.subMeshCount = 2;
            m.SetTriangles(b.t[0], 0, false); m.SetTriangles(b.t[1], 1, false);
            m.RecalculateBounds();
            m.RecalculateTangents();
            return m;
        }

        static void Trunk(B b, in Shape sh, in Variant t, int sides, int segs, float yTop, float topR)
        {
            float circ = 2f * Mathf.PI * t.trunkR;
            float uRep = Mathf.Max(1f, Mathf.Round(circ / 0.9f));
            int start = b.v.Count;
            for (int i = 0; i <= segs; i++)
            {
                float f = Mathf.Pow(i / (float)segs, 1.35f);
                float y = Mathf.Lerp(-0.6f, yTop, f);
                Vector3 c = Axis(sh, y);
                float rad = TrunkRadius(t, y, yTop, topR);
                for (int j = 0; j <= sides; j++)
                {
                    float a = j / (float)sides * 6.2832f + i * 0.13f;
                    Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    float bump = 1f + 0.08f * Mathf.Sin(j * 2.7f + i * 1.3f) * Mathf.Exp(-Mathf.Max(0f, y) / 1.2f);
                    b.Add(c + d * rad * bump, d, new Vector2(j / (float)sides * uRep, (y + 0.6f) / 1.5f));
                }
            }
            int row = sides + 1;
            for (int i = 0; i < segs; i++)
                for (int j = 0; j < sides; j++)
                {
                    int a0 = start + i * row + j, a1 = a0 + 1, d0 = a0 + row, d1 = d0 + 1;
                    b.Tri(0, a0, d0, a1); b.Tri(0, a1, d0, d1);
                }
        }

        static void Cone(B b, int s, Vector3 p0, Vector3 dir, float len, float r0, float r1, int sides)
        {
            Vector3 ax = dir.normalized;
            Vector3 u = Vector3.Cross(ax, Mathf.Abs(ax.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
            Vector3 w = Vector3.Cross(ax, u);
            int start = b.v.Count;
            for (int i = 0; i <= 1; i++)
                for (int j = 0; j <= sides; j++)
                {
                    float a = j / (float)sides * 6.2832f;
                    Vector3 d = u * Mathf.Cos(a) + w * Mathf.Sin(a);
                    b.Add(p0 + ax * (len * i) + d * (i == 0 ? r0 : r1), d, new Vector2(j / (float)sides * 0.5f, i * len / 1.5f));
                }
            int row = sides + 1;
            for (int j = 0; j < sides; j++)
            {
                int a0 = start + j, a1 = a0 + 1, d0 = a0 + row, d1 = d0 + 1;
                b.Tri(s, a0, a1, d0); b.Tri(s, a1, d1, d0);
            }
        }

        static Vector3 CanopyNormal(Vector3 p, Vector3 axisC, Vector3 fallback, float up)
        {
            Vector3 radial = new Vector3(p.x - axisC.x, 0f, p.z - axisC.z);
            radial = radial.sqrMagnitude > 1e-4f ? radial.normalized : fallback;
            return (Vector3.up * up + radial * 0.85f).normalized;
        }

        /// Horizontal drooping half-disc card sampling a random half of a "star" (top view) tile.
        static void Fan(B b, int s, Vector3 P, Vector3 axisC, Vector3 d, float L, float droop, int tile, float uvRot, float roll, int grid)
        {
            Vector3 side = new Vector3(-d.z, 0f, d.x);
            float cr = Mathf.Cos(uvRot), sn = Mathf.Sin(uvRot);
            int start = b.v.Count;
            for (int i = 0; i < grid; i++)
                for (int j = 0; j < grid; j++)
                {
                    float a = i / (float)(grid - 1), c = j / (float)(grid - 1) * 2f - 1f;
                    float x = a * L, y = c * L * 0.95f;
                    float dist = Mathf.Sqrt(x * x + y * y) / L;
                    Vector3 p = P + d * x + side * y + Vector3.up * (-droop * L * Mathf.Pow(dist, 1.6f) + roll * y * 0.35f);
                    float ux = a, uy = c * 0.95f;
                    var uv = StarC[tile] + new Vector2(ux * cr - uy * sn, ux * sn + uy * cr) * StarR;
                    b.Add(p, CanopyNormal(p, axisC, d, 0.6f), uv);
                }
            for (int i = 0; i < grid - 1; i++)
                for (int j = 0; j < grid - 1; j++)
                {
                    int a0 = start + i * grid + j, a1 = a0 + 1, b0 = a0 + grid, b1 = b0 + 1;
                    b.Tri(s, a0, b0, a1); b.Tri(s, a1, b0, b1);
                }
        }

        /// Near-vertical branch card using the sapling side view (its stem runs along the branch).
        static void Spray(B b, int s, Vector3 P, Vector3 axisC, Vector3 d, float L, float pitch, float rollDeg, float droop, int tile, int rows)
        {
            Vector3 dd = (d * Mathf.Cos(pitch) - Vector3.up * Mathf.Sin(pitch)).normalized;
            Vector3 side = new Vector3(-d.z, 0f, d.x);
            Vector3 upP = Vector3.Cross(side, dd); if (upP.y < 0f) upP = -upP;
            Vector3 w = Quaternion.AngleAxis(rollDeg, dd) * upP;
            int start = b.v.Count;
            for (int i = 0; i < rows; i++)
                for (int j = 0; j < 2; j++)
                {
                    float a = i / (float)(rows - 1), c = j * 2f - 1f;
                    Vector3 p = P + dd * (a * L) + w * (c * 0.5f * L) - Vector3.up * (droop * L * a * a);
                    var uv = SideO[tile] + new Vector2(0.5f + c * 0.5f, a) * Tile;
                    b.Add(p, CanopyNormal(p, axisC, d, 0.5f), uv);
                }
            for (int i = 0; i < rows - 1; i++)
            {
                int a0 = start + i * 2, a1 = a0 + 1, b0 = a0 + 2, b1 = b0 + 1;
                b.Tri(s, a0, b0, a1); b.Tri(s, a1, b0, b1);
            }
        }

        /// Two crossed vertical quads (sapling side view) — crown leader.
        static void Crossed(B b, int s, Vector3 basePos, float h, float rot, int tile)
        {
            for (int q = 0; q < 2; q++)
            {
                float a = rot + q * 1.5708f;
                Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float hw = h * 0.5f;
                Vector3 nl = (-d * 0.7f + Vector3.up * 0.5f).normalized, nr = (d * 0.7f + Vector3.up * 0.5f).normalized;
                int i0 = b.Add(basePos - d * hw, nl, SideO[tile] + new Vector2(0f, 0f) * Tile);
                int i1 = b.Add(basePos + d * hw, nr, SideO[tile] + new Vector2(1f, 0f) * Tile);
                int i2 = b.Add(basePos - d * hw + Vector3.up * h, nl, SideO[tile] + new Vector2(0f, 1f) * Tile);
                int i3 = b.Add(basePos + d * hw + Vector3.up * h, nr, SideO[tile] + new Vector2(1f, 1f) * Tile);
                b.Tri(s, i0, i2, i1); b.Tri(s, i1, i2, i3);
            }
        }

        /// LOD2 whorl: a drooping cone shell textured with a whole star.
        static void Umbrella(B b, int s, Vector3 C, float R, float droop, int segs, int tile, float rot)
        {
            int c0 = b.Add(C, Vector3.up, StarC[tile]);
            for (int k = 0; k <= segs; k++)
            {
                float a = rot + k * 6.2832f / segs;
                Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                b.Add(C + d * R - Vector3.up * droop * R, (Vector3.up * 0.5f + d * 0.85f).normalized,
                      StarC[tile] + new Vector2(Mathf.Cos(k * 6.2832f / segs), Mathf.Sin(k * 6.2832f / segs)) * StarR);
            }
            for (int k = 0; k < segs; k++) b.Tri(s, c0, c0 + 2 + k, c0 + 1 + k);
        }

        static void Snag(B b, in Shape sh, in Variant t, int lod, System.Random r)
        {
            float F() => (float)r.NextDouble();
            float H = t.height, yTop = H, topR = t.trunkR * 0.32f;
            if (lod == 2) return;
            for (float y = 1.0f; y < H - 0.5f; y += 0.45f + F() * 0.5f)
            {
                float u = y / H;
                float phi = F() * 6.283f;
                Vector3 d = new Vector3(Mathf.Cos(phi), 0f, Mathf.Sin(phi));
                float len = Mathf.Lerp(2.4f, 0.7f, u) * (0.5f + F() * 0.7f);
                if (y < t.crownBase * H) len *= 0.45f;
                if (lod == 1 && len < 1.1f) continue;
                float up = Mathf.Lerp(-0.45f, 0.5f, F() * 0.6f + u * 0.4f);
                Vector3 dir = (d + Vector3.up * up).normalized;
                Vector3 p0 = Axis(sh, y) + d * TrunkRadius(t, y, yTop, topR) * 0.7f;
                float r0 = Mathf.Lerp(0.07f, 0.025f, u);
                Cone(b, 0, p0, dir, len, r0, 0.008f, lod == 0 ? 4 : 3);
                if (lod == 0 && len > 1.2f && F() < 0.6f)       // a crooked twig off the branch
                {
                    Vector3 mid = p0 + dir * len * 0.55f;
                    Vector3 d2 = (dir + new Vector3(F() - 0.5f, F() * 0.6f, F() - 0.5f)).normalized;
                    Cone(b, 0, mid, d2, len * 0.45f, r0 * 0.45f, 0.005f, 3);
                }
                if (y > t.crownBase * H && F() < 0.22f)       // a few clumps of dead brown needles
                    Fan(b, 1, p0 + dir * len * 0.3f, Axis(sh, y), d, len * 0.65f, 0.5f, (int)(F() * 2f), F() * 6.28f, 0f, lod == 0 ? 3 : 2);
            }
        }
    }

    /// Draws the forest with GPU instancing; per-tree LOD from the active view camera; one batch per (cell, variant, LOD, submesh).
    public class ForestRenderer : MonoBehaviour
    {
        public static float Lod0Dist = 52f, Lod1Dist = 115f, CullDist = 215f, SmallCullDist = 80f;   // LOD swaps sit deep in the fog
        public static bool ShadowsLod1 = true;

        public class Cell
        {
            public Bounds bounds;
            public Vector3[][] pos;
            public Matrix4x4[][] mtx;
            public Matrix4x4[,][] buf;
            public int[,] cnt;
            public int stamp = -1;
            public Cell(Bounds b, int nv, int nl) { bounds = b; pos = new Vector3[nv][]; mtx = new Matrix4x4[nv][]; buf = new Matrix4x4[nv, nl][]; cnt = new int[nv, nl]; }
            public void SetMatrices(int v, Matrix4x4[] m) { mtx[v] = m; for (int l = 0; l < buf.GetLength(1); l++) buf[v, l] = new Matrix4x4[m.Length]; }
        }

        Mesh[,] meshes;
        RenderParams[,,] rps;
        float[] cullV;
        bool[] smallV;
        List<Cell> cells;
        Vector3 lastCam = new Vector3(1e9f, 0f, 0f);
        int stamp;

        public void Init(Mesh[,] m, Material[,] mats, List<Cell> c)
        {
            meshes = m; cells = c;
            int nv = m.GetLength(0), nl = m.GetLength(1);
            rps = new RenderParams[nv, nl, 2];
            cullV = new float[nv];
            smallV = new bool[nv];
            for (int v = 0; v < nv; v++)
            {
                smallV[v] = v < ConiferGen.Variants.Length && ConiferGen.Variants[v].small;
                float cd = v < ConiferGen.Variants.Length && ConiferGen.Variants[v].small ? SmallCullDist : CullDist;
                cullV[v] = cd * cd;
            }
            for (int v = 0; v < nv; v++)
                for (int l = 0; l < nl; l++)
                    for (int s = 0; s < 2; s++)
                    {
                        var rp = new RenderParams(mats[v, s]);
                        bool small = v < ConiferGen.Variants.Length && ConiferGen.Variants[v].small;
                        rp.shadowCastingMode = (l == 0 || (l == 1 && ShadowsLod1 && !small)) ? ShadowCastingMode.On : ShadowCastingMode.Off;
                        rp.receiveShadows = true;
                        rp.layer = gameObject.layer;
                        rp.motionVectorMode = MotionVectorGenerationMode.Camera;
                        rp.lightProbeUsage = LightProbeUsage.BlendProbes;   // Off would drop the sky ambient (SH) in HDRP
                        rps[v, l, s] = rp;
                    }
        }

        static Camera PickCamera()
        {
            var c = GameRefs.MainCamera;
            if (c != null && c.isActiveAndEnabled) return c;
            c = Camera.main;
            if (c != null && c.isActiveAndEnabled) return c;
            foreach (var k in Camera.allCameras) if (k.targetTexture == null) return k;
            return null;
        }

        void LateUpdate()
        {
            if (cells == null) return;
            var cam = PickCamera();
            if (cam == null) return;
            Vector3 cp = cam.transform.position;
            if ((cp - lastCam).sqrMagnitude > 2.25f) { lastCam = cp; stamp++; }
            float c0 = Lod0Dist * Lod0Dist, c1 = Lod1Dist * Lod1Dist, cc = CullDist * CullDist;
            int nv = meshes.GetLength(0), nl = meshes.GetLength(1);
            foreach (var c in cells)
            {
                Vector3 bc = c.bounds.center, be = c.bounds.extents;
                float dx = Mathf.Max(0f, Mathf.Abs(cp.x - bc.x) - be.x), dz = Mathf.Max(0f, Mathf.Abs(cp.z - bc.z) - be.z);
                if (dx * dx + dz * dz > cc) continue;
                if (c.stamp != stamp)
                {
                    c.stamp = stamp;
                    for (int v = 0; v < nv; v++)
                    {
                        for (int l = 0; l < nl; l++) c.cnt[v, l] = 0;
                        var P = c.pos[v]; var M = c.mtx[v];
                        float cv = cullV[v];
                        for (int i = 0; i < P.Length; i++)
                        {
                            float ex = P[i].x - lastCam.x, ez = P[i].z - lastCam.z, d2 = ex * ex + ez * ez;
                            if (d2 >= cv) continue;
                            int l = d2 < c0 ? 0 : d2 < c1 ? 1 : 2;
                            if (l < 0) continue;
                            c.buf[v, l][c.cnt[v, l]++] = M[i];
                        }
                    }
                }
                for (int v = 0; v < nv; v++)
                    for (int l = 0; l < nl; l++)
                    {
                        int n = c.cnt[v, l];
                        if (n == 0) continue;
                        var mesh = meshes[v, l];
                        for (int s = 0; s < 2 && s < mesh.subMeshCount; s++)
                        {
                            if (mesh.GetIndexCount(s) == 0) continue;
                            var rp = rps[v, l, s];
                            rp.worldBounds = c.bounds;
                            if (smallV[v]) rp.camera = cam;     // undergrowth: main view only (skip mirror cameras)
                            Graphics.RenderMeshInstanced(rp, mesh, s, c.buf[v, l], n);
                        }
                    }
            }
        }
    }
}
