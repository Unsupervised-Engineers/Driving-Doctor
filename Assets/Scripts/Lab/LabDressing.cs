// OWNER: Lab agent
// Dressing: interior maze props (Poly Haven prefabs via LabKit, primitive fallback), ducts/pipes, decals (HDRP DecalProjector),
// and the exterior compound (apron, chain-link fence + razor wire, gate, guard booth, parking, flood/security lights, props).
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace DarkRoad
{
    public partial class LabMaze
    {
        Transform props, decalRoot;
        System.Random drng;
        int chemCount, decalCount;
        const int MaxDecals = 110;

        static readonly Vector3[] DV = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };
        static readonly Dictionary<string, Material> decalMats = new Dictionary<string, Material>();

        // deco submeshes
        const int D_Blood = 0, D_Paper = 1, D_Puddle = 2, D_Hazard = 3, D_Duct = 4, D_Steel = 5, D_Dark = 6, D_Red = 7,
                  D_Yellow = 8, D_Stencil = 9, D_Monitor = 10, D_Screen = 11, D_RedPlate = 12, DecoSubs = 13;

        static Material[] DecoMats() => new[]
        {
            LabKit.Mat("Lab_Blood", new Color(0.16f, 0.01f, 0.01f), 0.75f),
            LabKit.Mat("Lab_Paper", new Color(0.75f, 0.73f, 0.66f), 0.15f),
            LabKit.Mat("Lab_Puddle", new Color(0.02f, 0.02f, 0.022f), 0.95f),
            LabKit.Mat("Lab_Hazard", new Color(0.7f, 0.55f, 0.05f), 0.3f),
            LabKit.Mat("Lab_MetalPlate", new Color(0.45f, 0.46f, 0.47f), 0.5f),
            LabKit.Mat("Lab_Steel", new Color(0.42f, 0.44f, 0.46f), 0.55f),
            LabKit.Mat("Lab_DarkSteel", new Color(0.12f, 0.13f, 0.14f), 0.45f),
            LabKit.Mat("Lab_RedPaint", new Color(0.45f, 0.04f, 0.03f), 0.45f),
            LabKit.Mat("Lab_YellowPaint", new Color(0.75f, 0.55f, 0.05f), 0.35f),
            LabKit.Mat("Lab_SignBack", new Color(0.05f, 0.055f, 0.06f), 0.4f),
            LabKit.Mat("Lab_Monitor", new Color(0.02f, 0.02f, 0.022f), 0.8f),
            LabKit.Emis("Lab_Screen", new Color(0.2f, 0.9f, 0.6f), 0.8f),
            LabKit.Mat("Lab_RedPlate", new Color(0.45f, 0.03f, 0.03f), 0.4f),
        };

        float R01() => (float)drng.NextDouble();
        float RR(float a, float b) => a + (b - a) * (float)drng.NextDouble();
        Vector3 RandDir() { float a = RR(0f, Mathf.PI * 2f); return new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)); }
        static float Gy(float x, float z) { try { return WorldBuilder.GroundHeight(x, z); } catch { return 0f; } }

        // ---------------------------------------------------------------- prop helpers
        GameObject P(string id, Vector3 pos, float yaw, Vector3 fb, Color fc, bool col = false, float scale = 1f)
        {
            var g = LabKit.Prop(id, props, pos, yaw, fb, fc, false, scale);
            if (col) AddCol(g);
            return g;
        }

        GameObject WP(string id, Vector3 wallPoint, Vector3 normal, Vector3 fb, Color fc, bool col = false, float scale = 1f)
        {
            var g = LabKit.WallProp(id, props, wallPoint, normal, fb, fc, scale);
            if (col) AddCol(g);
            return g;
        }

        /// Box collider fitted to the renderers, raised to >= 2.2 m so the blind ghost's floor raycast (from +1.5 m) starts inside it.
        static void AddCol(GameObject g, float minH = 2.2f)
        {
            var lb = LabKit.LocalBounds(g);
            float sy = Mathf.Max(0.001f, g.transform.lossyScale.y);
            float y0 = Mathf.Min(lb.min.y, 0f), y1 = Mathf.Max(lb.max.y, minH / sy);
            var bc = g.AddComponent<BoxCollider>();
            bc.center = new Vector3(lb.center.x, (y0 + y1) * 0.5f, lb.center.z);
            bc.size = new Vector3(Mathf.Max(0.05f, lb.size.x), y1 - y0, Mathf.Max(0.05f, lb.size.z));
        }

        /// Top-center of a prop in world space (top y, footprint center).
        static Vector3 TopCenter(GameObject g, float fallbackTop)
        {
            var lb = LabKit.LocalBounds(g);
            if (lb.size.sqrMagnitude < 1e-6f) return g.transform.position + Vector3.up * fallbackTop;
            var c = g.transform.TransformPoint(new Vector3(lb.center.x, lb.max.y, lb.center.z));
            if (g.name.EndsWith("_fallback")) c = g.transform.position + Vector3.up * (g.transform.localScale.y * 0.5f);
            return c;
        }

        // ---------------------------------------------------------------- decals
        static Material DecalMaterial(string name)
        {
            if (decalMats.TryGetValue(name, out var m)) return m;
            m = Resources.Load<Material>("Lab/Materials/" + name);
            decalMats[name] = m;
            return m;
        }

        void Decal(string mat, Vector3 pos, Vector3 projDir, Vector3 upHint, float w, float h, float depth = 0.4f)
        {
            if (decalCount >= MaxDecals) return;
            var m = DecalMaterial(mat);
            if (m == null) return;
            var go = new GameObject("Decal");
            go.transform.SetParent(decalRoot, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(projDir, upHint));
            var dp = go.AddComponent<DecalProjector>();
            dp.material = m;
            dp.size = new Vector3(w, h, depth);
            dp.pivot = Vector3.zero;
            dp.drawDistance = 40f;
            dp.fadeScale = 0.85f;
            decalCount++;
        }

        void WallDecal(string mat, Vector3 wallPoint, Vector3 n, float w, float h) => Decal(mat, wallPoint, -n, Vector3.up, w, h, 0.3f);
        void FloorDecal(string mat, Vector3 p, float w, float h) => Decal(mat, new Vector3(p.x, p.y, p.z), Vector3.down, RandDir(), w, h, 0.5f);

        /// Irregular flat blob (puddle / pool) on the floor.
        void Blob(LabKit.MeshBuild mb, int sub, Vector3 c, float rx, float rz, float rotDeg, float y = 0.004f)
        {
            int seg = 14;
            var q = Quaternion.Euler(0f, rotDeg, 0f);
            float ph = RR(0f, 10f);
            Vector3 center = new Vector3(c.x, y, c.z);
            Vector3 prev = Vector3.zero;
            for (int k = 0; k <= seg; k++)
            {
                float a = k / (float)seg * Mathf.PI * 2f;
                float rr = 0.75f + 0.35f * Mathf.PerlinNoise(ph + Mathf.Cos(a) * 1.3f, ph + Mathf.Sin(a) * 1.3f);
                Vector3 p = center + q * new Vector3(Mathf.Cos(a) * rx * rr, 0f, Mathf.Sin(a) * rz * rr);
                if (k > 0) mb.Tri(sub, center, p, prev, Vector3.up);
                prev = p;
            }
        }

        // ---------------------------------------------------------------- interior
        bool GeoWall(int i, int j, int d)
        {
            switch (d)
            {
                case 0: return gH[i, j + 1];
                case 1: return gV[i + 1, j];
                case 2: return gH[i, j];
                default: return gV[i, j];
            }
        }
        static bool IsOuter(int i, int j, int d) => (d == 0 && j == N - 1) || (d == 2 && j == 0) || (d == 1 && i == N - 1) || (d == 3 && i == 0);
        static Vector3 Tan(int d) => new Vector3(DV[d].z, 0f, -DV[d].x);
        static Vector3 WallPt(int i, int j, int d, float lateral, float y)
        {
            float ht = IsOuter(i, j, d) ? TOut * 0.5f : TIn * 0.5f;
            return CellCenter(i, j, y) + DV[d] * (Cell * 0.5f - ht) + Tan(d) * lateral;
        }

        void DressInterior()
        {
            props = new GameObject("Dressing").transform; props.SetParent(root, false);
            decalRoot = new GameObject("Decals").transform; decalRoot.SetParent(root, false);
            drng = new System.Random(Seed * 7 + 3);
            var deco = new LabKit.MeshBuild(DecoSubs);

            // ducts (pass through walls like real services), duct grilles at the outer walls
            float dy = 3.5f, e = Half - TOut * 0.5f;
            Duct(deco, new Vector3(-e, dy, -2.8f), new Vector3(e, dy, -2.8f));
            Duct(deco, new Vector3(-13.2f, dy, -e), new Vector3(-13.2f, dy, e));
            Duct(deco, new Vector3(13.2f, dy, -e), new Vector3(13.2f, dy, e));
            Vector3[] grilles = { new Vector3(-e, dy, -2.8f), new Vector3(e, dy, -2.8f), new Vector3(-13.2f, dy, -e), new Vector3(-13.2f, dy, e), new Vector3(13.2f, dy, -e), new Vector3(13.2f, dy, e) };
            foreach (var gp in grilles)
            {
                Vector3 n = Mathf.Abs(gp.x) > Half - 1f ? new Vector3(-Mathf.Sign(gp.x), 0, 0) : new Vector3(0, 0, -Mathf.Sign(gp.z));
                WP("duct_fan", gp - Vector3.up * 0.27f, n, new Vector3(0.54f, 0.54f, 0.15f), new Color(0.3f, 0.3f, 0.3f));
            }
            // pipe bundles along two lines near the ceiling
            PipeRun(deco, new Vector3(6.35f, 3.88f, -e), new Vector3(6.35f, 3.88f, e));
            PipeRun(deco, new Vector3(-17.65f, 3.88f, -e), new Vector3(-17.65f, 3.88f, e));

            CellOf(GhostSpawnPoint, out int gi, out int gj);
            for (int j = 0; j < N; j++)
                for (int i = 0; i < N; i++)
                {
                    if (InRoom(i, j)) continue;
                    try { DressCell(i, j, deco, i == gi && j == gj); }
                    catch (System.Exception ex) { Debug.LogWarning("[LabMaze] cell " + i + "," + j + ": " + ex.Message); }
                }
            Safe("room dressing", () => DressRoom(deco));
            // a long drag smear from the hall into the maze (blood decals)
            for (int k = 0; k < 5; k++) FloorDecal("Lab_DecalBlood", CellCenter(5, 0) + new Vector3(RR(-0.3f, 0.3f), 0.1f, 1.2f + k * 0.9f), RR(0.5f, 0.9f), RR(0.8f, 1.4f));

            LabKit.MeshObject("LabDeco", root, deco.ToMesh("LabDeco"), DecoMats(), false);
        }

        void Duct(LabKit.MeshBuild mb, Vector3 a, Vector3 b)
        {
            LabKit.Tube(mb, D_Duct, new[] { a, b }, 0.28f, 14);
            float len = Vector3.Distance(a, b); Vector3 d = (b - a) / len;
            Quaternion rot = Quaternion.FromToRotation(Vector3.up, d);
            for (float s = 0.6f; s < len; s += 1.2f) LabKit.Torus(mb, D_Dark, a + d * s, rot, 0.285f, 0.02f, 16, 4);
            for (float s = 1.2f; s < len; s += 2.4f)
            {
                Vector3 p = a + d * s;
                float top = p.y + 0.28f;
                mb.Box(D_Dark, new Vector3(p.x, (top + Height) * 0.5f, p.z), new Vector3(0.025f, Height - top, 0.025f), false);
            }
        }

        void PipeRun(LabKit.MeshBuild mb, Vector3 a, Vector3 b)
        {
            Vector3 d = (b - a).normalized; Vector3 side = new Vector3(d.z, 0f, -d.x);
            LabKit.Tube(mb, D_Steel, new[] { a, b }, 0.055f, 8);
            LabKit.Tube(mb, D_Red, new[] { a + side * 0.16f + Vector3.up * 0.02f, b + side * 0.16f + Vector3.up * 0.02f }, 0.04f, 8);
            LabKit.Tube(mb, D_Yellow, new[] { a - side * 0.15f - Vector3.up * 0.03f, b - side * 0.15f - Vector3.up * 0.03f }, 0.035f, 8);
            float len = Vector3.Distance(a, b);
            var rot = Quaternion.LookRotation(d);
            for (float s = 1f; s < len; s += 2f)
            {
                Vector3 p = a + d * s;
                mb.BoxRot(D_Dark, p - Vector3.up * 0.085f, new Vector3(0.48f, 0.03f, 0.04f), rot);
                mb.Box(D_Dark, new Vector3(p.x, (p.y - 0.07f + Height) * 0.5f, p.z) + side * 0.22f, new Vector3(0.02f, Height - p.y + 0.07f, 0.02f), false);
                mb.Box(D_Dark, new Vector3(p.x, (p.y - 0.07f + Height) * 0.5f, p.z) - side * 0.22f, new Vector3(0.02f, Height - p.y + 0.07f, 0.02f), false);
            }
        }

        void DressCell(int i, int j, LabKit.MeshBuild deco, bool ghostCell)
        {
            Vector3 cc = CellCenter(i, j);
            bool spawnCell = i == EntranceCol && j == 0;
            var sides = new List<int>(4);
            int walls = 0;
            for (int d = 0; d < 4; d++)
            {
                if (!GeoWall(i, j, d)) continue;
                walls++;
                if (j == 0 && d == 2 && i >= 4 && i <= 6) continue; // door area
                sides.Add(d);
            }
            for (int k = sides.Count - 1; k > 0; k--) { int r = drng.Next(k + 1); int t = sides[k]; sides[k] = sides[r]; sides[r] = t; }
            int open = 4 - walls;
            int used = -1;
            if (!spawnCell && sides.Count > 0 && R01() < (open == 1 ? 0.85f : 0.45f)) { used = sides[0]; Major(i, j, used, deco); }
            int mi = used >= 0 ? 1 : 0;
            if (sides.Count > mi && R01() < 0.45f) Minor(i, j, sides[mi], deco);
            if (sides.Count > 0 && R01() < 0.22f)
            {
                int d = sides[sides.Count - 1];
                string code = ((char)('A' + i)).ToString() + "-" + (j + 1);
                LabKit.AddText(deco, D_Stencil, code, WallPt(i, j, d, RR(-0.8f, 0.8f), 2.45f) - DV[d] * 0.004f, Vector3.Cross(Vector3.up, DV[d]), -DV[d], 0.07f, 0.003f);
            }
            // grime at the base of walls + leaks from the ceiling
            foreach (int d in sides)
            {
                if (R01() < 0.35f) WallDecal("Lab_DecalGrime", WallPt(i, j, d, RR(-0.9f, 0.9f), RR(0.35f, 0.55f)), -DV[d], RR(1.6f, 3.2f), RR(0.8f, 1.2f));
                if (R01() < 0.12f) WallDecal("Lab_DecalLeak", WallPt(i, j, d, RR(-1f, 1f), 3.0f), -DV[d], RR(0.8f, 1.6f), 2.0f);
            }
            // floor litter + stains
            if (R01() < 0.3f)
            {
                int n = drng.Next(2, 7);
                for (int k = 0; k < n; k++)
                {
                    Vector3 p = cc + new Vector3(RR(-1.5f, 1.5f), 0.003f + k * 0.0005f, RR(-1.5f, 1.5f));
                    deco.Rect(D_Paper, p, Vector3.up, RandDir(), 0.21f, 0.297f, default, false);
                }
            }
            if (R01() < 0.25f) FloorDecal("Lab_DecalStain", cc + new Vector3(RR(-1f, 1f), 0.1f, RR(-1f, 1f)), RR(0.8f, 1.8f), RR(0.8f, 1.8f));
            if (R01() < 0.1f) Blob(deco, D_Puddle, cc + new Vector3(RR(-0.8f, 0.8f), 0f, RR(-0.8f, 0.8f)), RR(0.5f, 1.1f), RR(0.4f, 0.8f), RR(0f, 360f));
            if (ghostCell || R01() < 0.05f)
            {
                FloorDecal("Lab_DecalBlood", cc + new Vector3(RR(-0.6f, 0.6f), 0.1f, RR(-0.6f, 0.6f)), RR(1.2f, 2f), RR(1.2f, 2f));
                if (sides.Count > 0) WallDecal("Lab_DecalScratch", WallPt(i, j, sides[0], RR(-0.6f, 0.6f), RR(1.2f, 1.8f)), -DV[sides[0]], 0.9f, 1.2f);
            }
            if (ghostCell)
                for (int k = 0; k < 4; k++) FloorDecal("Lab_DecalBlood", cc + new Vector3(RR(-1.4f, 1.4f), 0.1f, RR(-1.4f, 1.4f)), RR(0.4f, 0.9f), RR(0.4f, 0.9f));
            if (sides.Count >= 2 && R01() < 0.08f)
            {
                int d = sides[1];
                float s = R01() < 0.5f ? -1f : 1f;
                var cam = WP(R01() < 0.5f ? "security_camera_01" : "security_camera_02", WallPt(i, j, d, s * 1.5f, 3.3f), -DV[d], new Vector3(0.15f, 0.2f, 0.35f), new Color(0.6f, 0.6f, 0.6f));
                cam.transform.rotation *= Quaternion.Euler(0f, -s * 35f, 0f);
            }
        }

        void Major(int i, int j, int d, LabKit.MeshBuild deco)
        {
            Vector3 n = -DV[d], t = Tan(d);
            float lat = RR(-0.7f, 0.7f);
            int roll = drng.Next(100);
            Color grey = new Color(0.35f, 0.36f, 0.37f);
            if (roll < 22)
            {
                if (R01() < 0.6f) WP("shelves_01", WallPt(i, j, d, lat * 0.5f, 0f), n, new Vector3(1.1f, 2.14f, 0.5f), grey, true);
                else
                {
                    WP("shelves_02", WallPt(i, j, d, lat * 0.5f - 0.32f, 0f), n, new Vector3(0.6f, 2.14f, 0.5f), grey, true);
                    WP("shelves_02", WallPt(i, j, d, lat * 0.5f + 0.32f, 0f), n, new Vector3(0.6f, 2.14f, 0.5f), grey, true);
                }
                int nb = drng.Next(1, 4);
                for (int k = 0; k < nb; k++)
                    P(R01() < 0.7f ? "cardboard_box" : "medical_box", WallPt(i, j, d, lat * 0.5f + RR(-0.9f, 0.9f), 0f) + n * RR(0.55f, 0.85f), RR(0f, 360f),
                      new Vector3(0.4f, 0.34f, 0.5f), new Color(0.45f, 0.35f, 0.22f));
            }
            else if (roll < 42) Desk(i, j, d, deco, lat * 0.4f);
            else if (roll < 50)
            {
                var g = WP("tool_cart", WallPt(i, j, d, lat, 0f) + n * 0.1f, n, new Vector3(1.2f, 0.95f, 0.6f), new Color(0.5f, 0.1f, 0.08f), true);
                g.transform.rotation *= Quaternion.Euler(0f, RR(-12f, 12f), 0f);
            }
            else if (roll < 62)
            {
                float s = R01() < 0.5f ? -1f : 1f;
                Vector3 p0 = WallPt(i, j, d, s * 1.2f, 0f) + n * 0.48f;
                string[] ids = { "barrel_01", "barrel_02", "barrel_03" };
                P(ids[drng.Next(3)], p0, RR(0f, 360f), new Vector3(0.6f, 0.9f, 0.6f), new Color(0.2f, 0.25f, 0.3f), true);
                P(ids[drng.Next(3)], p0 - t * s * 0.85f, RR(0f, 360f), new Vector3(0.6f, 0.9f, 0.6f), new Color(0.2f, 0.25f, 0.3f), true);
                if (R01() < 0.5f) P(ids[drng.Next(3)], p0 + n * 0.8f - t * s * 0.3f, RR(0f, 360f), new Vector3(0.6f, 0.9f, 0.6f), new Color(0.2f, 0.25f, 0.3f), true);
                FloorDecal("Lab_DecalStain", p0 + n * 0.4f + Vector3.up * 0.1f, 1.6f, 1.4f);
            }
            else if (roll < 74)
            {
                if (R01() < 0.5f)
                {
                    int nb = drng.Next(2, 4);
                    for (int k = 0; k < nb; k++)
                    {
                        var g = WP("military_crate", WallPt(i, j, d, lat * 0.6f, k * 0.3f), n, new Vector3(1.8f, 0.3f, 0.95f), new Color(0.25f, 0.3f, 0.2f), k == 0);
                        g.transform.rotation *= Quaternion.Euler(0f, RR(-4f, 4f), 0f);
                    }
                }
                else
                {
                    int nb = drng.Next(3, 6);
                    for (int k = 0; k < nb; k++)
                    {
                        bool stack = k > 0 && R01() < 0.35f;
                        Vector3 p = WallPt(i, j, d, lat + RR(-0.8f, 0.8f), stack ? 0.34f : 0f) + n * RR(0.3f, 0.6f);
                        P("cardboard_box", p, RR(0f, 360f), new Vector3(0.4f, 0.34f, 0.5f), new Color(0.45f, 0.35f, 0.22f), !stack);
                    }
                }
            }
            else if (roll < 82)
            {
                Vector3 c = CellCenter(i, j) + t * lat + n * 0.3f;
                Blob(deco, D_Puddle, c, RR(0.8f, 1.3f), RR(0.6f, 1f), RR(0f, 360f));
                P("wet_floor_sign", c + t * 0.9f, RR(0f, 360f), new Vector3(0.3f, 0.63f, 0.35f), new Color(0.8f, 0.65f, 0.05f));
                WallDecal("Lab_DecalLeak", WallPt(i, j, d, lat, 2.9f), n, 1.4f, 2.2f);
            }
            else if (roll < 90)
            {
                WP("utility_box_02", WallPt(i, j, d, lat * 0.5f, 0f), n, new Vector3(0.9f, 1.12f, 0.43f), grey, true);
                WP("power_box", WallPt(i, j, d, lat * 0.5f, 1.45f), n, new Vector3(0.35f, 0.5f, 0.11f), grey);
                LabKit.Tube(deco, D_Dark, new[] { WallPt(i, j, d, lat * 0.5f, 1.95f) + n * 0.05f, WallPt(i, j, d, lat * 0.5f, Height) + n * 0.05f }, 0.022f, 6);
            }
            else
            {
                // knocked-over chair, scattered papers, blood
                Vector3 c = CellCenter(i, j) + t * lat + n * 0.4f;
                var g = P(R01() < 0.5f ? "school_chair" : "metal_stool", c, RR(0f, 360f), new Vector3(0.45f, 0.85f, 0.45f), grey);
                var lb = LabKit.LocalBounds(g);
                g.transform.rotation = g.transform.rotation * Quaternion.Euler(0f, 0f, 90f);
                g.transform.position += Vector3.up * (Mathf.Max(0.05f, lb.size.x) * 0.5f);
                for (int k = 0; k < 5; k++) deco.Rect(D_Paper, c + new Vector3(RR(-1.2f, 1.2f), 0.003f + k * 0.0005f, RR(-1.2f, 1.2f)), Vector3.up, RandDir(), 0.21f, 0.297f, default, false);
                FloorDecal("Lab_DecalBlood", c + Vector3.up * 0.1f, RR(0.8f, 1.4f), RR(0.8f, 1.4f));
            }
        }

        void Desk(int i, int j, int d, LabKit.MeshBuild deco, float lat)
        {
            Vector3 n = -DV[d], t = Tan(d);
            var desk = WP("desk", WallPt(i, j, d, lat, 0f), n, new Vector3(1.8f, 0.78f, 0.8f), new Color(0.3f, 0.32f, 0.33f), true);
            Vector3 top = TopCenter(desk, 0.78f);
            float yaw = Yaw(n);
            int items = drng.Next(1, 3);
            for (int k = 0; k < items; k++)
            {
                Vector3 p = top + t * (k == 0 ? -0.45f : 0.45f);
                int r = drng.Next(6);
                if (r == 0 && chemCount < 4) { chemCount++; P("chemistry_set", p, yaw + RR(-8f, 8f), new Vector3(1f, 0.4f, 0.3f), new Color(0.5f, 0.6f, 0.6f)); }
                else if (r == 1) P("microscope", p, yaw + 180f + RR(-20f, 20f), new Vector3(0.2f, 0.45f, 0.45f), new Color(0.8f, 0.8f, 0.8f));
                else if (r == 2) { P("bunsen_burner", p, RR(0f, 360f), new Vector3(0.14f, 0.17f, 0.14f), grey()); P("medical_box", p + t * 0.25f, RR(0f, 360f), new Vector3(0.5f, 0.1f, 0.35f), new Color(0.8f, 0.8f, 0.8f)); }
                else if (r == 3) P("circuit_board", p + Vector3.up * 0.002f, RR(0f, 360f), new Vector3(0.4f, 0.02f, 0.3f), new Color(0.1f, 0.3f, 0.15f));
                else Monitor(deco, p, n, t);
            }
            for (int k = 0; k < 3; k++) deco.Rect(D_Paper, top + t * RR(-0.8f, 0.8f) + n * RR(-0.25f, 0.25f) + Vector3.up * (0.002f + k * 0.0005f), Vector3.up, RandDir(), 0.21f, 0.297f, default, false);
            // chair
            Vector3 cp = desk.transform.position + n * 1.05f + t * RR(-0.3f, 0.3f); cp.y = 0f;
            P(R01() < 0.5f ? "school_chair" : "metal_stool", cp, Yaw(-n) + RR(-25f, 25f), new Vector3(0.45f, 0.85f, 0.45f), grey());
        }

        static Color grey() => new Color(0.35f, 0.36f, 0.37f);

        void Monitor(LabKit.MeshBuild deco, Vector3 p, Vector3 n, Vector3 t)
        {
            var rot = Quaternion.LookRotation(n);
            deco.BoxRot(D_Monitor, p + Vector3.up * 0.01f, new Vector3(0.22f, 0.02f, 0.16f), rot);
            deco.BoxRot(D_Monitor, p + Vector3.up * 0.12f - n * 0.03f, new Vector3(0.04f, 0.22f, 0.03f), rot);
            Vector3 sc = p + Vector3.up * 0.36f;
            deco.BoxRot(D_Monitor, sc, new Vector3(0.52f, 0.34f, 0.05f), rot);
            if (R01() < 0.5f) deco.Rect(D_Screen, sc + n * 0.026f, n, Vector3.up, 0.46f, 0.28f, default, false);
            deco.BoxRot(D_Monitor, p + n * 0.25f + Vector3.up * 0.012f, new Vector3(0.44f, 0.022f, 0.15f), rot); // keyboard
        }

        void Minor(int i, int j, int d, LabKit.MeshBuild deco)
        {
            Vector3 n = -DV[d];
            float lat = RR(-0.6f, 0.6f);
            int roll = drng.Next(100);
            if (roll < 28)
            {
                WP("extinguisher", WallPt(i, j, d, lat, 0.3f), n, new Vector3(0.18f, 0.6f, 0.18f), new Color(0.6f, 0.05f, 0.04f));
                deco.Rect(D_RedPlate, WallPt(i, j, d, lat, 1.25f) + n * 0.006f, n, Vector3.up, 0.24f, 0.3f);
            }
            else if (roll < 48) WP("fire_alarm", WallPt(i, j, d, lat, 1.4f), n, new Vector3(0.1f, 0.14f, 0.04f), new Color(0.6f, 0.05f, 0.04f));
            else if (roll < 70)
            {
                WP("power_box", WallPt(i, j, d, lat, 1.15f), n, new Vector3(0.35f, 0.5f, 0.11f), grey());
                LabKit.Tube(deco, D_Dark, new[] { WallPt(i, j, d, lat, 1.65f) + n * 0.05f, WallPt(i, j, d, lat, Height) + n * 0.05f }, 0.022f, 6);
            }
            else if (roll < 86) WP("ind_pipes", WallPt(i, j, d, lat * 0.5f, 0.25f), n, new Vector3(1.4f, 1.95f, 0.3f), grey());
            else
            {
                WallDecal("Lab_DecalScratch", WallPt(i, j, d, lat, RR(1.0f, 1.7f)), n, 0.9f, 1.2f);
                WallDecal("Lab_DecalBlood", WallPt(i, j, d, lat + 0.3f, RR(0.9f, 1.4f)), n, 0.7f, 0.7f);
            }
        }

        void DressRoom(LabKit.MeshBuild deco)
        {
            Vector3 C = ContainmentRoomCenter;
            // hazard frame around the chamber + strip at the room entrance
            float y = 0.004f, e1 = 2.05f, e2 = 2.45f, em = (e1 + e2) * 0.5f, ew = e2 - e1;
            deco.Rect(D_Hazard, new Vector3(C.x, y, C.z + em), Vector3.up, Vector3.forward, e2 * 2f, ew);
            deco.Rect(D_Hazard, new Vector3(C.x, y, C.z - em), Vector3.up, Vector3.forward, e2 * 2f, ew);
            deco.Rect(D_Hazard, new Vector3(C.x - em, y, C.z), Vector3.up, Vector3.forward, ew, e1 * 2f);
            deco.Rect(D_Hazard, new Vector3(C.x + em, y, C.z), Vector3.up, Vector3.forward, ew, e1 * 2f);
            float rz = RoomJ0 * Cell - Half; // 10
            deco.Rect(D_Hazard, new Vector3(0f, y, rz + 0.3f), Vector3.up, Vector3.forward, 3.6f, 0.4f);
            // hanging CONTAINMENT sign over the room entrance
            deco.Box(D_RedPlate, new Vector3(0f, 3.35f, rz), new Vector3(2.3f, 0.32f, 0.05f), false);
            LabKit.AddText(deco, D_Paper, "CONTAINMENT", new Vector3(0f, 3.35f, rz - 0.026f), Vector3.right, Vector3.back, 0.026f, 0.004f);
            LabKit.AddText(deco, D_Paper, "CONTAINMENT", new Vector3(0f, 3.35f, rz + 0.026f), Vector3.left, Vector3.forward, 0.026f, 0.004f);
            for (int s = -1; s <= 1; s += 2) deco.Box(D_Dark, new Vector3(s * 0.9f, 3.755f, rz), new Vector3(0.015f, 0.49f, 0.015f), false);
            // pipes along the north wall, conduit up from the breaker
            float pz = Half - TOut * 0.5f - 0.15f, x0 = RoomI0 * Cell - Half + 0.15f, x1 = (RoomI1 + 1) * Cell - Half - 0.15f;
            LabKit.Tube(deco, D_Steel, new[] { new Vector3(x0, 3.0f, pz), new Vector3(x1, 3.0f, pz) }, 0.09f, 10);
            LabKit.Tube(deco, D_Yellow, new[] { new Vector3(x0, 3.28f, pz), new Vector3(x1, 3.28f, pz) }, 0.06f, 8);
            LabKit.Tube(deco, D_Red, new[] { new Vector3(x0, 2.78f, pz), new Vector3(x1, 2.78f, pz) }, 0.05f, 8);
            for (float x = x0 + 0.5f; x < x1; x += 1.5f) deco.Box(D_Dark, new Vector3(x, 3.03f, pz + 0.08f), new Vector3(0.05f, 0.62f, 0.06f), false);
            LabKit.Tube(deco, D_Dark, new[] { new Vector3(-4.5f, 2.1f, pz + 0.02f), new Vector3(-4.5f, Height, pz + 0.02f) }, 0.03f, 6);
            // room duct over the stations, capped ends
            Vector3 da = new Vector3(x0, 3.45f, 18.4f), db = new Vector3(x1, 3.45f, 18.4f);
            Duct(deco, da, db);
            var capRot = Quaternion.FromToRotation(Vector3.up, Vector3.right);
            LabKit.Cylinder(deco, D_Dark, da, capRot, 0.3f, 0.04f, 14);
            LabKit.Cylinder(deco, D_Dark, db, capRot, 0.3f, 0.04f, 14);
            // side walls: consoles / shelves / cabinets where the maze left a wall
            for (int side = 0; side < 2; side++)
            {
                int ci = side == 0 ? RoomI0 : RoomI1, d = side == 0 ? 3 : 1;
                for (int jj = RoomJ0; jj <= RoomJ1; jj++)
                {
                    if (!GeoWall(ci, jj, d)) continue;
                    Vector3 n = -DV[d];
                    if (jj == RoomJ0) Desk(ci, jj, d, deco, 0f);
                    else if (jj == RoomJ0 + 1)
                    {
                        WP("shelves_01", WallPt(ci, jj, d, 0f, 0f), n, new Vector3(1.1f, 2.14f, 0.5f), grey(), true);
                        WP("ind_pipes", WallPt(ci, jj, d, 1.3f, 0.25f), n, new Vector3(1.4f, 1.95f, 0.3f), grey());
                    }
                    else
                    {
                        WP("utility_box_02", WallPt(ci, jj, d, -0.5f, 0f), n, new Vector3(0.9f, 1.12f, 0.43f), grey(), true);
                        WP("utility_box_01", WallPt(ci, jj, d, 0.45f, 0f), n, new Vector3(0.5f, 1.12f, 0.43f), grey(), true);
                    }
                    WallDecal("Lab_DecalGrime", WallPt(ci, jj, d, 0f, 0.45f), n, 3.2f, 1f);
                }
            }
            // cameras watching the chamber
            for (int s = -1; s <= 1; s += 2)
            {
                int ci = s < 0 ? RoomI0 : RoomI1;
                var cam = WP("security_camera_01", WallPt(ci, RoomJ1, 0, s * 1.5f, 3.3f), Vector3.back, new Vector3(0.15f, 0.2f, 0.35f), grey());
                cam.transform.rotation *= Quaternion.Euler(0f, s * 30f, 0f);
            }
            // claw marks and blood around the creature cell
            for (int k = 0; k < 4; k++)
                FloorDecal("Lab_DecalBlood", C + new Vector3(RR(-2.6f, 2.6f), 0.1f, RR(-3.2f, -2.2f)), RR(0.5f, 1.2f), RR(0.5f, 1.2f));
            FloorDecal("Lab_DecalScratch", C + new Vector3(RR(-0.8f, 0.8f), 0.1f, -2.8f), 1.2f, 1.6f);
            FloorDecal("Lab_DecalStain", C + new Vector3(0f, 0.1f, 0f), 3.2f, 3.2f);
            for (int s = -1; s <= 1; s += 2)
            {
                int ci = s < 0 ? RoomI0 : RoomI1, d = s < 0 ? 3 : 1;
                if (GeoWall(ci, RoomJ0 + 1, d)) WallDecal("Lab_DecalScratch", WallPt(ci, RoomJ0 + 1, d, RR(-1f, 1f), 1.5f), -DV[d], 1f, 1.3f);
            }
            Blob(deco, D_Puddle, C + new Vector3(2.9f, 0f, -3.1f), 1.0f, 0.7f, 20f);
            for (int k = 0; k < 6; k++) deco.Rect(D_Paper, C + new Vector3(RR(-4.5f, 4.5f), 0.003f + k * 0.0005f, RR(-5f, -3f)), Vector3.up, RandDir(), 0.21f, 0.297f, default, false);
        }

        // ---------------------------------------------------------------- exterior compound
        const float FenceX = 30f, FenceZS = -32f, FenceZN = 30f, GateHalf = 6f;
        const int X_Apron = 0, X_Curb = 1, X_Dark = 2, X_Glass = 3, X_GlassLit = 4, X_Yellow = 5, X_Hazard = 6, X_RedPlate = 7,
                  X_Paper = 8, X_Corr = 9, X_Sign = 10, X_Wire = 11, X_Steel = 12, X_Puddle = 13, X_Facade = 14, X_Paint = 15, ExtSubs = 16;

        static Material[] ExtMats() => new[]
        {
            LabKit.Mat("Lab_Apron", new Color(0.3f, 0.3f, 0.29f), 0.3f),
            LabKit.Mat("Lab_Plinth", new Color(0.35f, 0.35f, 0.33f), 0.2f),
            LabKit.Mat("Lab_DarkSteel", new Color(0.12f, 0.13f, 0.14f), 0.45f),
            LabKit.Mat("Lab_WindowGlass", new Color(0.03f, 0.04f, 0.045f), 0.93f),
            LabKit.Emis("Lab_WindowLit", new Color(0.45f, 0.75f, 0.65f), 0.6f),
            LabKit.Mat("Lab_YellowPaint", new Color(0.75f, 0.55f, 0.05f), 0.35f),
            LabKit.Mat("Lab_Hazard", new Color(0.7f, 0.55f, 0.05f), 0.3f),
            LabKit.Mat("Lab_RedPlate", new Color(0.45f, 0.03f, 0.03f), 0.4f),
            LabKit.Mat("Lab_Paper", new Color(0.8f, 0.78f, 0.72f), 0.2f),
            LabKit.Mat("Lab_Corrugated", new Color(0.4f, 0.42f, 0.43f), 0.4f),
            LabKit.Mat("Lab_SignBack", new Color(0.05f, 0.055f, 0.06f), 0.4f),
            LabKit.Mat("Lab_Cable", new Color(0.03f, 0.03f, 0.03f), 0.5f),
            LabKit.Mat("Lab_Steel", new Color(0.42f, 0.44f, 0.46f), 0.55f),
            LabKit.Mat("Lab_Puddle", new Color(0.02f, 0.02f, 0.022f), 0.95f),
            LabKit.Mat("Lab_Facade", new Color(0.5f, 0.5f, 0.48f), 0.2f),
            LabKit.Mat("Lab_Paper", new Color(0.8f, 0.78f, 0.72f), 0.2f),
        };

        static Vector3 Fp(Vector3 n, float u, float y) => n.z != 0f ? new Vector3(u, y, n.z * FaceOut) : new Vector3(n.x * FaceOut, y, u);
        static Vector3 FaceSize(Vector3 n, float w, float h, float depth) => n.z != 0f ? new Vector3(w, h, depth) : new Vector3(depth, h, w);

        void Slab(LabKit.MeshBuild mb, float x0, float x1, float z0, float z1)
        {
            HRect(mb, X_Apron, x0, x1, z0, z1, 0.04f, true);
            float cx = (x0 + x1) * 0.5f, cz = (z0 + z1) * 0.5f;
            mb.Rect(X_Curb, new Vector3(cx, -0.01f, z0), Vector3.back, Vector3.up, x1 - x0, 0.1f);
            mb.Rect(X_Curb, new Vector3(cx, -0.01f, z1), Vector3.forward, Vector3.up, x1 - x0, 0.1f);
            mb.Rect(X_Curb, new Vector3(x0, -0.01f, cz), Vector3.left, Vector3.up, z1 - z0, 0.1f);
            mb.Rect(X_Curb, new Vector3(x1, -0.01f, cz), Vector3.right, Vector3.up, z1 - z0, 0.1f);
        }

        void BuildExterior()
        {
            var ext = new GameObject("Compound").transform; ext.SetParent(root, false);
            props = ext;
            if (decalRoot == null) { decalRoot = new GameObject("Decals").transform; decalRoot.SetParent(root, false); }
            if (drng == null) drng = new System.Random(Seed * 7 + 3);
            var mb = new LabKit.MeshBuild(ExtSubs);
            float F = FaceOut;

            // concrete apron + parking
            Slab(mb, -26f, 26f, F, 26f);
            Slab(mb, -26f, -F, -F, F);
            Slab(mb, F, 26f, -F, F);
            Slab(mb, 26f, 29f, 5f, 15f);
            Slab(mb, -26f, -4.6f, -30f, -F);
            Slab(mb, 4.6f, 26f, -30f, -F);
            Slab(mb, -4.6f, 4.6f, -23.9f, -F);
            for (int k = 0; k < 5; k++)
            {
                float x = -7.5f - k * 3f;
                mb.Rect(X_Paint, new Vector3(x, 0.043f, -27.3f), Vector3.up, Vector3.forward, 0.1f, 5f);
            }
            mb.Rect(X_Paint, new Vector3(-13.5f, 0.043f, -29.75f), Vector3.up, Vector3.forward, 12.1f, 0.1f);
            for (int k = 0; k < 7; k++) FloorDecal("Lab_DecalStain", new Vector3(RR(-20f, -8f), 0.2f, RR(-29f, -25f)), RR(0.8f, 1.8f), RR(0.8f, 1.8f));
            for (int k = 0; k < 5; k++) Blob(mb, X_Puddle, new Vector3(RR(-24f, 24f), 0f, RR(-29.5f, -24f)), RR(0.6f, 1.6f), RR(0.5f, 1.1f), RR(0f, 360f), 0.043f);
            // loading bay hazard stripes
            mb.Rect(X_Hazard, new Vector3(F + 0.25f, 0.043f, 10f), Vector3.up, Vector3.forward, 0.5f, 3.6f);

            Safe("fence", () => Fence(ext, mb));
            Safe("facade", () => Facade(mb));
            Safe("guard booth", () => GuardBooth(ext, mb, new Vector3(9.6f, 0.04f, -28.6f)));
            Safe("ext props", () => ExteriorProps(mb));
            Safe("ext lights", ExteriorLights);

            LabKit.MeshObject("CompoundMesh", ext, mb.ToMesh("CompoundMesh"), ExtMats(), true);
        }

        void FenceSide(Transform p, LabKit.MeshBuild mb, Vector3 start, Vector3 dir, float length, float g0, float g1, bool gate)
        {
            float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg - 90f;
            Vector3 outN = new Vector3(dir.z, 0f, -dir.x); // right of travel = outside for a CCW loop
            Color fc = new Color(0.35f, 0.37f, 0.38f);
            var wirePts = new List<Vector3>();
            System.Action flushWire = () =>
            {
                if (wirePts.Count > 1) LabKit.Tube(mb, X_Wire, wirePts, 0.007f, 3);
                wirePts.Clear();
            };
            for (float u = 0f; u < length - 0.01f; u += 2f)
            {
                bool inGap = u + 2f > g0 + 0.01f && u < g1 - 0.01f;
                if (inGap) { flushWire(); continue; }
                Vector3 a = start + dir * u;
                a.y = Gy(a.x, a.z);
                var post = P("fence_post", a, yaw, new Vector3(0.08f, 2.52f, 0.08f), fc);
                LabKit.NoShadows(post);
                Vector3 m = start + dir * (u + 1f); m.y = Gy(m.x, m.z);
                var panel = P("fence_panel", m, yaw, new Vector3(1.9f, 2.37f, 0.03f), fc);
                LabKit.NoShadows(panel);
                // razor-wire coil along the top (helix)
                for (int k = 0; k < 16; k++)
                {
                    float s = u + k / 8f;
                    float ang = k / 4f * Mathf.PI * 2f;
                    Vector3 c = start + dir * s;
                    wirePts.Add(new Vector3(c.x, Gy(c.x, c.z) + 2.78f, c.z) + outN * (Mathf.Cos(ang) * 0.2f + 0.08f) + Vector3.up * (Mathf.Sin(ang) * 0.2f));
                }
                // outward-leaning arm on the post
                mb.BoxRot(X_Dark, a + Vector3.up * 2.65f + outN * 0.12f, new Vector3(0.03f, 0.4f, 0.03f), Quaternion.AngleAxis(35f, dir) );
            }
            flushWire();
            Vector3 end = start + dir * length; end.y = Gy(end.x, end.z);
            P("fence_post", end, yaw, new Vector3(0.08f, 2.52f, 0.08f), fc);
            if (g1 > g0)
            {
                Vector3 pa = start + dir * g0, pb = start + dir * g1;
                pa.y = Gy(pa.x, pa.z); pb.y = Gy(pb.x, pb.z);
                if (gate)
                {
                    P("fence_gatepost", pa, yaw, new Vector3(0.12f, 2.52f, 0.12f), fc, false, 1.12f);
                    P("fence_gatepost", pb, yaw, new Vector3(0.12f, 2.52f, 0.12f), fc, false, 1.12f);
                    // open gate leaves swung outward
                    for (int s = -1; s <= 1; s += 2)
                    {
                        Vector3 hinge = s < 0 ? pa : pb;
                        Vector3 ld = (outN + dir * s * 0.28f).normalized;
                        float lyaw = Mathf.Atan2(ld.x, ld.z) * Mathf.Rad2Deg - 90f;
                        for (int k = 0; k < 2; k++)
                        {
                            var leaf = P("fence_panel", hinge + ld * (0.98f + 1.96f * k), lyaw, new Vector3(1.9f, 2.37f, 0.03f), fc);
                            LabKit.NoShadows(leaf);
                        }
                    }
                }
                else
                {
                    // breach: one panel flat on the ground, one leaning, bent posts
                    Vector3 mid = (pa + pb) * 0.5f + outN * 1.3f;
                    var fl = P("fence_panel", mid, yaw, new Vector3(1.9f, 2.37f, 0.03f), fc);
                    fl.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(-86f, 0f, 0f);
                    fl.transform.position = mid - outN * 1.2f + Vector3.up * 0.05f;
                    var lean = P("fence_panel", pa + dir * 1f, yaw, new Vector3(1.9f, 2.37f, 0.03f), fc);
                    lean.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(-28f, 0f, 6f);
                    LabKit.NoShadows(fl); LabKit.NoShadows(lean);
                }
            }
            // colliders per continuous run
            float[] runs = g1 > g0 ? new[] { 0f, g0, g1, length } : new[] { 0f, length };
            for (int r = 0; r + 1 < runs.Length; r += 2)
            {
                float len = runs[r + 1] - runs[r];
                if (len < 0.1f) continue;
                Vector3 c = start + dir * ((runs[r] + runs[r + 1]) * 0.5f);
                Vector3 size = Mathf.Abs(dir.x) > 0.5f ? new Vector3(len, 2.6f, 0.15f) : new Vector3(0.15f, 2.6f, len);
                LabKit.Collider("FenceCol", p, c + Vector3.up * 1.3f, size);
            }
        }

        void Fence(Transform ext, LabKit.MeshBuild mb)
        {
            float W = FenceX * 2f, L = FenceZN - FenceZS;
            // CCW loop seen from above (outside = left of travel): south (+X), east (+Z), north (-X), west (-Z)
            FenceSide(ext, mb, new Vector3(-FenceX, 0, FenceZS), Vector3.right, W, FenceX - GateHalf, FenceX + GateHalf, true);
            FenceSide(ext, mb, new Vector3(FenceX, 0, FenceZS), Vector3.forward, L, 36f, 40f, false);
            FenceSide(ext, mb, new Vector3(FenceX, 0, FenceZN), Vector3.left, W, 36f, 40f, false);
            FenceSide(ext, mb, new Vector3(-FenceX, 0, FenceZN), Vector3.back, L, 30f, 34f, false);
            // gate signs (outside face)
            float sz = FenceZS - 0.06f;
            mb.Box(X_RedPlate, new Vector3(-9.3f, 1.5f, sz), new Vector3(2.7f, 0.5f, 0.02f), false);
            LabKit.AddText(mb, X_Paper, "RESTRICTED AREA", new Vector3(-9.3f, 1.5f, sz - 0.011f), Vector3.right, Vector3.back, 0.025f, 0.003f);
            mb.Box(X_Yellow, new Vector3(9.3f, 1.5f, sz), new Vector3(2.7f, 0.6f, 0.02f), false);
            LabKit.AddText(mb, X_Sign, "DANGER", new Vector3(9.3f, 1.62f, sz - 0.011f), Vector3.right, Vector3.back, 0.03f, 0.003f);
            LabKit.AddText(mb, X_Sign, "BIOHAZARD - KEEP OUT", new Vector3(9.3f, 1.38f, sz - 0.011f), Vector3.right, Vector3.back, 0.02f, 0.003f);
            mb.Box(X_Paper, new Vector3(-20f, 1.5f, sz), new Vector3(1.6f, 0.45f, 0.02f), false);
            LabKit.AddText(mb, X_RedPlate, "NO TRESPASSING", new Vector3(-20f, 1.5f, sz - 0.011f), Vector3.right, Vector3.back, 0.016f, 0.003f);
        }

        void Facade(LabKit.MeshBuild mb)
        {
            Vector3[] normals = { Vector3.back, Vector3.right, Vector3.forward, Vector3.left };
            for (int f = 0; f < 4; f++)
            {
                Vector3 n = normals[f];
                for (int k = 0; k < 10; k++)
                {
                    float u = -18f + 4f * k;
                    if (f == 0 && Mathf.Abs(u) < 5f) continue;          // entrance / sign
                    if (f == 1 && Mathf.Abs(u - 10f) < 3f) continue;    // roller shutter
                    bool lit = (k * 7 + f * 3) % 9 == 0;
                    mb.Rect(lit ? X_GlassLit : X_Glass, Fp(n, u, 3.05f) + n * 0.005f, n, Vector3.up, 1.6f, 0.7f);
                    mb.Box(X_Dark, Fp(n, u, 3.425f) + n * 0.03f, FaceSize(n, 1.7f, 0.05f, 0.06f), false);
                    mb.Box(X_Dark, Fp(n, u, 2.675f) + n * 0.03f, FaceSize(n, 1.7f, 0.05f, 0.06f), false);
                    mb.Box(X_Dark, Fp(n, u - 0.825f, 3.05f) + n * 0.03f, FaceSize(n, 0.05f, 0.7f, 0.06f), false);
                    mb.Box(X_Dark, Fp(n, u + 0.825f, 3.05f) + n * 0.03f, FaceSize(n, 0.05f, 0.7f, 0.06f), false);
                    mb.Box(X_Dark, Fp(n, u, 3.05f) + n * 0.02f, FaceSize(n, 0.03f, 0.7f, 0.03f), false); // mullion
                    mb.Box(X_Curb, Fp(n, u, 2.62f) + n * 0.07f, FaceSize(n, 1.8f, 0.06f, 0.14f), false);  // sill
                    if (k % 3 == 1) WallDecal("Lab_DecalLeak", Fp(n, u, 1.6f), n, 1.4f, 2.1f);
                }
                // downpipes near the corners + grime along the plinth
                for (int s = -1; s <= 1; s += 2)
                {
                    float u = s * 21.2f;
                    LabKit.Tube(mb, X_Dark, new[] { Fp(n, u, 4.75f) + n * 0.12f, Fp(n, u, 0.35f) + n * 0.12f, Fp(n, u, 0.1f) + n * 0.4f }, 0.055f, 8);
                    for (float yy = 0.8f; yy < 4.6f; yy += 1.2f) mb.Box(X_Dark, Fp(n, u, yy) + n * 0.06f, FaceSize(n, 0.14f, 0.04f, 0.12f), false);
                    mb.Box(X_Dark, Fp(n, u, 4.72f) + n * 0.14f, FaceSize(n, 0.26f, 0.18f, 0.22f), false);
                }
                for (int k = 0; k < 4; k++) WallDecal("Lab_DecalGrime", Fp(n, -15f + k * 10f + RR(-2f, 2f), 0.55f), n, RR(4f, 7f), 1.1f);
            }
            // roller shutter loading bay (east) + stencil
            Vector3 en = Vector3.right;
            WP("rollershutter", Fp(en, 10f, 0.04f), en, new Vector3(3.1f, 2.4f, 0.3f), new Color(0.4f, 0.42f, 0.43f));
            mb.Box(X_Hazard, Fp(en, 8.35f, 1.25f) + en * 0.03f, FaceSize(en, 0.15f, 2.5f, 0.06f), false);
            mb.Box(X_Hazard, Fp(en, 11.65f, 1.25f) + en * 0.03f, FaceSize(en, 0.15f, 2.5f, 0.06f), false);
            LabKit.AddText(mb, X_Sign, "BAY 2", Fp(en, 10f, 2.95f) + en * 0.004f, Vector3.Cross(Vector3.up, -en), en, 0.06f, 0.003f);
            // roof: AC units + vent housings
            P("aircon", new Vector3(-12f, RoofY, 8f), 0f, new Vector3(1.8f, 0.93f, 0.37f), new Color(0.5f, 0.5f, 0.5f));
            P("aircon", new Vector3(-9.8f, RoofY, 8f), 0f, new Vector3(1.8f, 0.93f, 0.37f), new Color(0.5f, 0.5f, 0.5f));
            P("aircon", new Vector3(10f, RoofY, -10f), 90f, new Vector3(1.8f, 0.93f, 0.37f), new Color(0.5f, 0.5f, 0.5f));
            P("aircon", new Vector3(15f, RoofY, 14f), 180f, new Vector3(1.8f, 0.93f, 0.37f), new Color(0.5f, 0.5f, 0.5f));
            Vector3[] vents = { new Vector3(4f, RoofY, 6f), new Vector3(-14f, RoofY, -12f), new Vector3(0f, RoofY, 16f) };
            foreach (var v in vents)
            {
                mb.Box(X_Corr, v + Vector3.up * 0.6f, new Vector3(1.4f, 1.2f, 1.4f), false);
                mb.Box(X_Dark, v + Vector3.up * 1.25f, new Vector3(1.6f, 0.1f, 1.6f), false);
            }
        }

        void GuardBooth(Transform ext, LabKit.MeshBuild mb, Vector3 b)
        {
            // 2.6 x 2.4 booth, glass band, flat roof with overhang, warm interior lamp
            float w = 2.6f, d = 2.4f, h = 2.6f;
            mb.Box(X_Curb, b + new Vector3(0f, 0.08f, 0f), new Vector3(w + 0.3f, 0.16f, d + 0.3f), false);
            mb.Box(X_Facade, b + new Vector3(0f, 0.16f + 0.5f, 0f), new Vector3(w, 1.0f, d), false);
            // corner posts + glass band
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    mb.Box(X_Dark, b + new Vector3(sx * (w * 0.5f - 0.05f), 0.16f + h * 0.5f, sz * (d * 0.5f - 0.05f)), new Vector3(0.1f, h, 0.1f), false);
            float gy = 0.16f + 1.0f + 0.7f;
            mb.Rect(X_GlassLit, b + new Vector3(0f, gy, -d * 0.5f), Vector3.back, Vector3.up, w - 0.1f, 1.4f);
            mb.Rect(X_Glass, b + new Vector3(0f, gy, d * 0.5f), Vector3.forward, Vector3.up, w - 0.1f, 1.4f);
            mb.Rect(X_GlassLit, b + new Vector3(-w * 0.5f, gy, 0f), Vector3.left, Vector3.up, d - 0.1f, 1.4f);
            mb.Rect(X_Glass, b + new Vector3(w * 0.5f, gy, 0f), Vector3.right, Vector3.up, d - 0.1f, 1.4f);
            mb.Box(X_Facade, b + new Vector3(0f, 0.16f + h - 0.1f, 0f), new Vector3(w, 0.2f, d), false);
            mb.Box(X_Dark, b + new Vector3(0f, 0.16f + h + 0.08f, 0f), new Vector3(w + 0.6f, 0.16f, d + 0.6f), false);
            // sign on the roof fascia
            LabKit.AddText(mb, X_Paper, "SECURITY", b + new Vector3(0f, 0.16f + h + 0.08f, -d * 0.5f - 0.31f), Vector3.right, Vector3.back, 0.018f, 0.003f);
            LabKit.Collider("BoothCol", ext, b + new Vector3(0f, 1.4f, 0f), new Vector3(w, 2.8f, d));
            // lamp inside
            mb.Box(X_GlassLit, b + new Vector3(0f, 0.16f + h - 0.22f, 0f), new Vector3(0.5f, 0.04f, 0.2f), false);
            var l = FlickerLight.MakeLight(ext, b + new Vector3(0f, 2.2f, 0f), LightType.Point, new Color(1f, 0.78f, 0.5f), 400f, 6f, false, "BoothLamp");
            SetVolumetric(l, 0.3f);
            // desk + monitor glow
            mb.Box(X_Dark, b + new Vector3(0f, 0.16f + 1.0f, -d * 0.5f + 0.35f), new Vector3(w - 0.3f, 0.05f, 0.6f), false);
            P("cardboard_box", b + new Vector3(0.8f, 0f, 0.8f), 20f, new Vector3(0.4f, 0.34f, 0.5f), new Color(0.45f, 0.35f, 0.22f));
        }

        void ExteriorProps(LabKit.MeshBuild mb)
        {
            Color grey = new Color(0.4f, 0.42f, 0.43f);
            Color barrelC = new Color(0.2f, 0.25f, 0.3f);
            string[] barrels = { "barrel_01", "barrel_02", "barrel_03" };
            float ay = 0.04f;
            // south facade
            Vector3 s = Vector3.back;
            WP("utility_box_02", Fp(s, 7.6f, ay), s, new Vector3(0.9f, 1.12f, 0.43f), grey, true);
            WP("utility_box_01", Fp(s, 9.0f, ay), s, new Vector3(0.5f, 1.12f, 0.43f), grey, true);
            WP("power_box", Fp(s, 8.3f, 1.6f), s, new Vector3(0.35f, 0.5f, 0.11f), grey);
            LabKit.Tube(mb, X_Dark, new[] { Fp(s, 8.3f, 2.1f) + s * 0.05f, Fp(s, 8.3f, 4.7f) + s * 0.05f }, 0.025f, 6);
            P(barrels[0], new Vector3(-15.5f, ay, -23.2f), 30f, new Vector3(0.6f, 0.9f, 0.6f), barrelC, true);
            P(barrels[1], new Vector3(-16.4f, ay, -23.0f), 80f, new Vector3(0.6f, 0.9f, 0.6f), barrelC, true);
            P(barrels[2], new Vector3(-15.9f, ay, -24.0f), 150f, new Vector3(0.6f, 0.9f, 0.6f), barrelC, true);
            for (int k = -1; k <= 1; k += 2)
            {
                var cam = WP("security_camera_01", Fp(s, k * 3.6f, 3.3f), s, new Vector3(0.15f, 0.2f, 0.35f), grey);
                cam.transform.rotation *= Quaternion.Euler(0f, k * 25f, 0f);
            }
            // west facade
            Vector3 w = Vector3.left;
            WP("aircon", Fp(w, -8f, ay), w, new Vector3(1.8f, 0.93f, 0.37f), grey, true);
            WP("aircon", Fp(w, -4.5f, ay), w, new Vector3(1.8f, 0.93f, 0.37f), grey, true);
            WP("ind_pipes", Fp(w, 3f, 0.3f), w, new Vector3(1.4f, 1.95f, 0.3f), grey);
            WP("power_box", Fp(w, 6f, 1.3f), w, new Vector3(0.35f, 0.5f, 0.11f), grey);
            WP("dumpster", Fp(w, 12f, ay) + w * 0.4f, w, new Vector3(1.8f, 0.9f, 0.55f), new Color(0.2f, 0.3f, 0.22f), true);
            // east facade: generator + crates + cart at the loading bay
            Vector3 e = Vector3.right;
            var gen = P("generator", new Vector3(24.9f, ay, 2.5f), 90f, new Vector3(0.8f, 0.58f, 0.56f), new Color(0.7f, 0.5f, 0.05f), true);
            var hum = SFX.Loop("engine", gen.transform, 0.25f);
            if (hum != null) { hum.pitch = 0.42f; hum.maxDistance = 30f; hum.minDistance = 2f; }
            WP("power_box", Fp(e, 4.6f, 1.3f), e, new Vector3(0.35f, 0.5f, 0.11f), grey);
            LabKit.Tube(mb, X_Wire, LabKit.Bezier(new Vector3(24.6f, 0.35f, 2.6f), new Vector3(24f, 0.05f, 3f), new Vector3(22.6f, 0.05f, 4.4f), Fp(e, 4.6f, 1.3f) + e * 0.05f, 16), 0.018f, 5);
            P(barrels[1], new Vector3(25.6f, ay, 0.6f), 10f, new Vector3(0.6f, 0.9f, 0.6f), barrelC, true);
            P(barrels[2], new Vector3(26.2f, ay, 1.4f), 70f, new Vector3(0.6f, 0.9f, 0.6f), barrelC, true);
            FloorDecal("Lab_DecalStain", new Vector3(25.2f, 0.2f, 1.8f), 2.2f, 2.2f);
            for (int k = 0; k < 3; k++)
                P("military_crate", new Vector3(25.2f, ay + k * 0.3f, 14.2f), 90f + RR(-5f, 5f), new Vector3(1.8f, 0.3f, 0.95f), new Color(0.25f, 0.3f, 0.2f), k == 0);
            P("tool_cart", new Vector3(24.6f, ay, 17f), -70f, new Vector3(1.2f, 0.95f, 0.6f), new Color(0.5f, 0.1f, 0.08f), true);
            for (int k = 0; k < 3; k++) P("cardboard_box", new Vector3(23.6f + RR(0f, 0.8f), ay, 7f + k * 0.5f), RR(0f, 360f), new Vector3(0.4f, 0.34f, 0.5f), new Color(0.45f, 0.35f, 0.22f), true);
            WP("ind_pipes", Fp(e, -6f, 0.3f), e, new Vector3(1.4f, 1.95f, 0.3f), grey);
            WP("utility_box_01", Fp(e, -16f, ay), e, new Vector3(0.5f, 1.12f, 0.43f), grey, true);
            // north facade
            Vector3 nn = Vector3.forward;
            WP("aircon", Fp(nn, -6f, ay), nn, new Vector3(1.8f, 0.93f, 0.37f), grey, true);
            WP("aircon", Fp(nn, -3f, ay), nn, new Vector3(1.8f, 0.93f, 0.37f), grey, true);
            WP("utility_box_02", Fp(nn, 8f, ay), nn, new Vector3(0.9f, 1.12f, 0.43f), grey, true);
            P(barrels[0], new Vector3(14f, ay, 23.6f), 0f, new Vector3(0.6f, 0.9f, 0.6f), barrelC, true);
            P(barrels[2], new Vector3(14.8f, ay, 24.2f), 0f, new Vector3(0.6f, 0.9f, 0.6f), barrelC, true);
        }

        void SecurityLight(Vector3 n, float u, bool lit, bool flicker)
        {
            Vector3 wp = Fp(n, u, 3.65f);
            WP(lit ? "security_light" : "security_light_off", wp, n, new Vector3(0.3f, 0.5f, 0.4f), new Color(0.3f, 0.3f, 0.3f));
            if (!lit) return;
            var l = FlickerLight.MakeLight(props, wp + n * 0.45f + Vector3.up * 0.15f, LightType.Spot, new Color(1f, 0.82f, 0.6f), 1100f, 14f, false, "SecurityLight");
            l.transform.rotation = Quaternion.LookRotation(n * 0.6f + Vector3.down);
            l.spotAngle = 110f; l.innerSpotAngle = 50f;
            SetVolumetric(l, 0.8f);
            if (flicker) { var f = l.gameObject.AddComponent<FlickerLight>(); f.target = l; f.baseIntensity = 1100f; f.dropoutChance = 0.3f; }
        }

        void ExteriorLights()
        {
            SecurityLight(Vector3.back, -10f, true, false);
            SecurityLight(Vector3.back, 12f, false, false);
            SecurityLight(Vector3.left, 0f, true, false);
            SecurityLight(Vector3.right, 10f, true, false);
            SecurityLight(Vector3.right, -12f, true, true);
            SecurityLight(Vector3.forward, 8f, true, false);
            SecurityLight(Vector3.forward, -10f, false, false);
            // standing floods by the gate, aimed at the facade (volumetric cones)
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 p = new Vector3(s * 13.5f, 0.04f, -29.2f);
                Vector3 target = new Vector3(s * 3f, 2.8f, -FaceOut);
                Vector3 dir = target - (p + Vector3.up * 1.75f);
                P("flood_standing", p, Yaw(dir), new Vector3(0.9f, 1.8f, 0.5f), new Color(0.3f, 0.3f, 0.3f), true);
                var l = FlickerLight.MakeLight(props, p + Vector3.up * 1.75f + dir.normalized * 0.4f, LightType.Spot, new Color(0.88f, 0.93f, 1f), 4200f, 26f, s < 0, "FloodLight");
                l.transform.rotation = Quaternion.LookRotation(dir);
                l.spotAngle = 70f; l.innerSpotAngle = 30f;
                SetVolumetric(l, 1.2f);
            }
        }
    }
}
