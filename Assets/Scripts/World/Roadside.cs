// OWNER: Roadside agent (phase 2b). WorldBuilder.Build() calls Roadside.Build(Root, road) right after BuildLamps.
// Roadside dressing: W-beam guardrails (+posts, thin box colliders), delineator posts with reflectors, road signs
// (procedural textures, fake retroreflection driven by the car), wooden utility poles + sagging wires, abandoned cars,
// road-work site (jersey barriers, cones, blinking amber lamp), and HDRP decals (puddles, skids, cracks, patches, oil, leaves).
// Materials/prefabs come from Resources/Roadside (made by DarkRoad.EditorTools.RoadsideSetup); everything has a fallback.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace DarkRoad
{
    public static class Roadside
    {
        // ---- tuning ----
        public static float RetroNits = 1.6f;          // peak sign "retroreflection" (emissive nits) when lit by headlights at close range
        public static float DecalDrawDistance = 75f;
        public static float RailLateral = 1.05f;       // rail face distance beyond the road edge (m)

        static Transform root;
        static RoadPath road;
        static float L;
        static float HW => WorldLayout.RoadHalfWidth;
        static System.Random rng;
        static float R() => (float)rng.NextDouble();
        static float Rr(float a, float b) => a + (b - a) * (float)rng.NextDouble();

        static bool[][] railMask;                       // [side 0=left,1=right][s]
        static readonly List<float> lampS = new List<float>();
        static readonly List<float> poleS = new List<float>();
        static readonly Dictionary<string, Material> matCache = new Dictionary<string, Material>();
        static readonly Dictionary<string, MeshKit> batches = new Dictionary<string, MeshKit>();
        static RoadsideRetro retro;

        public static int DecalCount, SignCount, RailMeters, PoleCount, DelineatorCount;

        public static void Build(Transform parentRoot, RoadPath roadPath)
        {
            if (roadPath == null) return;
            road = roadPath; L = road.Length;
            rng = new System.Random(9137);
            matCache.Clear(); batches.Clear(); lampS.Clear(); poleS.Clear();
            DecalCount = SignCount = RailMeters = PoleCount = DelineatorCount = 0;
            root = new GameObject("Roadside").transform;
            root.SetParent(parentRoot, false);
            retro = root.gameObject.AddComponent<RoadsideRetro>();
            lampS.AddRange(new[] { 70f, 0.18f * L, 0.47f * L, 0.8f * L, L - 60f });

            Step("guardrails", BuildGuardrails);
            Step("poles", BuildPoles);
            Step("delineators", BuildDelineators);
            Step("signs", BuildSigns);
            Step("props", BuildProps);
            Step("decals", BuildDecals);
            Step("flush", FlushBatches);
            Debug.Log($"[Roadside] built: rail {RailMeters} m, poles {PoleCount}, delineators {DelineatorCount}, signs {SignCount}, decals {DecalCount}");
            LogShotPoses();
        }

        static void Step(string name, Action a)
        {
            try { a(); } catch (Exception e) { Debug.LogError("[Roadside] " + name + " failed: " + e); }
        }

        // ------------------------------------------------------------------ helpers
        static float G(Vector3 p) => WorldBuilder.GroundHeight(p.x, p.z);
        static Vector3 Side(float s, float lat) => road.GetPoint(s) + road.GetRight(s) * lat;
        static float Yaw(Vector3 dir) => Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;

        static bool Allowed(float s, float lat, float margin)
        {
            if (s < 25f || s > L - 5f) return false;
            Vector3 p = Side(s, lat);
            if (WorldBuilder.InPad(p.x, p.z, margin)) return false;
            if (new Vector2(p.x, p.z).magnitude < WorldLayout.LabClearingRadius + 12f) return false;
            return true;
        }

        static bool NearLamp(float s, float lat, float dist)
        {
            if (lat > 0f) return false;
            foreach (var ls in lampS) if (Mathf.Abs(ls - s) < dist) return true;
            return false;
        }

        static bool NearPole(float s, float lat, float dist)
        {
            if (lat < 0f) return false;
            foreach (var ps in poleS) if (Mathf.Abs(ps - s) < dist) return true;
            return false;
        }

        static Material Mat(string name)
        {
            if (matCache.TryGetValue(name, out var m) && m) return m;
            m = Resources.Load<Material>("Roadside/Materials/" + name);
            if (m == null) m = FallbackMat(name);
            matCache[name] = m;
            return m;
        }

        static Material FallbackMat(string name)
        {
            switch (name)
            {
                case "RS_Guardrail": return Mats.Lit(new Color(0.62f, 0.64f, 0.65f), 0.55f);
                case "RS_SteelPost": return Mats.Lit(new Color(0.38f, 0.39f, 0.4f), 0.4f);
                case "RS_Wood": return Mats.Lit(new Color(0.2f, 0.15f, 0.11f), 0.15f);
                case "RS_SignBack": case "RS_SignPost": return Mats.Lit(new Color(0.5f, 0.52f, 0.53f), 0.45f);
                case "RS_DelineatorWhite": return Mats.Lit(new Color(0.8f, 0.8f, 0.78f), 0.45f);
                case "RS_DelineatorBlack": return Mats.Lit(new Color(0.03f, 0.03f, 0.03f), 0.35f);
                case "RS_ReflectorWhite": return Mats.Emissive(new Color(0.9f, 0.92f, 1f), 0.6f);
                case "RS_ReflectorAmber": return Mats.Emissive(new Color(1f, 0.55f, 0.1f), 0.6f);
                case "RS_Wire": return Mats.Lit(new Color(0.02f, 0.02f, 0.02f), 0.5f);
                case "RS_Insulator": return Mats.Lit(new Color(0.25f, 0.4f, 0.35f), 0.9f);
                case "RS_Transformer": return Mats.Lit(new Color(0.35f, 0.37f, 0.38f), 0.4f);
                case "RS_Cone": return Mats.Lit(new Color(0.9f, 0.35f, 0.05f), 0.5f);
                case "RS_ConeBase": return Mats.Lit(new Color(0.04f, 0.04f, 0.04f), 0.3f);
                case "RS_AmberLens": return Mats.Emissive(new Color(1f, 0.55f, 0.08f), 6f);
                case "RS_Concrete": return Mats.Get("Concrete");
            }
            return Mats.Lit(new Color(0.5f, 0.5f, 0.5f), 0.3f);
        }

        /// Merged mesh per (chunk, material). Chunks are ~180 m of road so frustum culling still works.
        static MeshKit Batch(float s, string mat)
        {
            string key = ((int)(s / 180f)).ToString("D2") + "|" + mat;
            if (!batches.TryGetValue(key, out var mk)) { mk = new MeshKit(); batches[key] = mk; }
            return mk;
        }

        static void FlushBatches()
        {
            var parent = new GameObject("Merged").transform; parent.SetParent(root, false);
            foreach (var kv in batches)
            {
                if (kv.Value.Count == 0) continue;
                string mat = kv.Key.Substring(kv.Key.IndexOf('|') + 1);
                bool shadows = mat == "RS_Guardrail" || mat == "RS_SteelPost" || mat == "RS_Wood" || mat == "RS_Transformer";
                var go = MeshKit.MakeObject("RS_" + kv.Key.Replace('|', '_'), parent, kv.Value.ToMesh(kv.Key), Mat(mat), false, shadows);
                var mr = go.GetComponent<MeshRenderer>();
                mr.receiveShadows = true;
                if (mat == "RS_Wire") mr.shadowCastingMode = ShadowCastingMode.Off;
            }
            batches.Clear();
        }

        static void Append(MeshKit dst, MeshKit src, Matrix4x4 m)
        {
            int o = dst.V.Count;
            for (int i = 0; i < src.V.Count; i++)
            {
                dst.V.Add(m.MultiplyPoint3x4(src.V[i]));
                dst.N.Add(m.MultiplyVector(src.N[i]).normalized);
                dst.UV.Add(src.UV[i]);
            }
            foreach (int t in src.T) dst.T.Add(t + o);
        }

        static void Tri(MeshKit mk, int a, int b, int c, Vector3 want)
        {
            Vector3 n = Vector3.Cross(mk.V[b] - mk.V[a], mk.V[c] - mk.V[a]);
            if (Vector3.Dot(n, want) >= 0f) { mk.T.Add(a); mk.T.Add(b); mk.T.Add(c); }
            else { mk.T.Add(a); mk.T.Add(c); mk.T.Add(b); }
        }

        static void Tube(MeshKit mk, Vector3[] pts, float r, int sides)
        {
            int start = mk.V.Count;
            for (int i = 0; i < pts.Length; i++)
            {
                Vector3 t = (pts[Mathf.Min(i + 1, pts.Length - 1)] - pts[Mathf.Max(i - 1, 0)]).normalized;
                Vector3 a = Vector3.Cross(t, Vector3.up);
                if (a.sqrMagnitude < 1e-4f) a = Vector3.Cross(t, Vector3.right);
                a.Normalize();
                Vector3 b = Vector3.Cross(a, t);
                for (int k = 0; k < sides; k++)
                {
                    float ang = k / (float)sides * Mathf.PI * 2f;
                    Vector3 n = a * Mathf.Cos(ang) + b * Mathf.Sin(ang);
                    mk.V.Add(pts[i] + n * r); mk.N.Add(n); mk.UV.Add(new Vector2(k / (float)sides, i));
                }
            }
            for (int i = 0; i < pts.Length - 1; i++)
                for (int k = 0; k < sides; k++)
                {
                    int i0 = start + i * sides + k, i1 = start + i * sides + (k + 1) % sides, j0 = i0 + sides, j1 = i1 + sides;
                    mk.T.Add(i0); mk.T.Add(j0); mk.T.Add(j1);
                    mk.T.Add(i0); mk.T.Add(j1); mk.T.Add(i1);
                }
        }

        // ------------------------------------------------------------------ guardrails
        static readonly float[] PH = { -0.16f, -0.13f, -0.085f, -0.04f, 0f, 0.04f, 0.085f, 0.13f, 0.16f };
        static readonly float[] PD = { 0.02f, 0.07f, 0.083f, 0.05f, 0.015f, 0.05f, 0.083f, 0.07f, 0.02f };

        static void BuildGuardrails()
        {
            int N = Mathf.FloorToInt(L);
            railMask = new[] { new bool[N + 1], new bool[N + 1] };
            var colliders = new GameObject("GuardrailColliders").transform; colliders.SetParent(root, false);
            for (int si = 0; si < 2; si++)
            {
                int side = si == 0 ? -1 : 1;
                var raw = new bool[N + 1];
                for (int s = 0; s <= N; s++)
                {
                    float k = road.Curvature(s);
                    bool outer = (k < 0f && side > 0) || (k > 0f && side < 0);
                    bool curve = outer && Mathf.Abs(k) > 1f / 170f;
                    Vector3 c = road.GetPoint(s), rt = road.GetRight(s);
                    float drop = c.y - Mathf.Min(G(c + rt * side * (HW + 4f)), G(c + rt * side * (HW + 8f)));
                    raw[s] = curve || drop > 1.6f;
                }
                // dilate 12 m
                var f = new bool[N + 1];
                for (int s = 0; s <= N; s++)
                    if (raw[s]) for (int d = -12; d <= 12; d++) { int q = s + d; if (q >= 0 && q <= N) f[q] = true; }
                // forbidden spots
                for (int s = 0; s <= N; s++) if (f[s] && !Allowed(s, side * (HW + RailLateral), 5f)) f[s] = false;
                // fill gaps < 25 m
                int last = -1000;
                for (int s = 0; s <= N; s++)
                    if (f[s]) { if (s - last > 1 && s - last < 25 && last >= 0) { bool ok = true; for (int q = last; q <= s; q++) if (!Allowed(q, side * (HW + RailLateral), 5f)) ok = false; if (ok) for (int q = last; q <= s; q++) f[q] = true; } last = s; }
                // runs >= 30 m
                int a = -1;
                for (int s = 0; s <= N + 1; s++)
                {
                    bool on = s <= N && f[s];
                    if (on && a < 0) a = s;
                    if (!on && a >= 0)
                    {
                        int b = s - 1;
                        if (b - a >= 30) { for (int q = a; q <= b; q++) railMask[si][q] = true; BuildRailRun(a, b, side, colliders); }
                        a = -1;
                    }
                }
            }
        }

        static void BuildRailRun(int s0, int s1, int side, Transform colParent)
        {
            RailMeters += s1 - s0;
            int np = PH.Length;
            // rail in chunks of <= 40 m (separate merged batches handle culling)
            for (int c0 = s0; c0 < s1; c0 += 40)
            {
                int c1 = Mathf.Min(c0 + 40, s1);
                var mk = Batch(c0, "RS_Guardrail");
                int baseF = mk.V.Count;
                int rows = c1 - c0 + 1;
                var frontN = new Vector3[rows * np];
                for (int pass = 0; pass < 2; pass++)
                {
                    int vb = mk.V.Count;
                    for (int r = 0; r < rows; r++)
                    {
                        float s = c0 + r;
                        RailFrame(s, s0, s1, side, out Vector3 c, out Vector3 rt, out float lat, out float hc);
                        for (int j = 0; j < np; j++)
                        {
                            Vector3 p = c + rt * side * (lat - PD[j]) + Vector3.up * (hc + PH[j]);
                            int jm = Mathf.Max(j - 1, 0), jp = Mathf.Min(j + 1, np - 1);
                            float dO = -(PD[jp] - PD[jm]), dY = PH[jp] - PH[jm];
                            Vector2 n2 = new Vector2(-dY, dO).normalized;          // (outward, up), points toward the road
                            Vector3 n = (rt * side * n2.x + Vector3.up * n2.y).normalized;
                            if (pass == 1) n = -n; else frontN[r * np + j] = n;
                            mk.V.Add(p); mk.N.Add(n); mk.UV.Add(new Vector2(s / 2f, j / (float)(np - 1) * 0.35f));
                        }
                    }
                    for (int r = 0; r < rows - 1; r++)
                        for (int j = 0; j < np - 1; j++)
                        {
                            int ia = vb + r * np + j, ib = ia + 1, ic = ia + np + 1, id = ia + np;
                            Vector3 want = frontN[r * np + j] * (pass == 0 ? 1f : -1f);
                            Tri(mk, ia, ib, ic, want); Tri(mk, ia, ic, id, want);
                        }
                }
            }
            // posts + blockouts + reflector tabs, colliders every ~4 m
            var posts = Batch(s0, "RS_SteelPost");
            int pi = 0;
            for (float s = s0 + 2.5f; s <= s1 - 2.5f; s += 1.905f, pi++)
            {
                RailFrame(s, s0, s1, side, out Vector3 c, out Vector3 rt, out float lat, out float hc);
                if (hc < 0.4f) continue;
                Vector3 t = road.GetTangent(s);
                Quaternion rot = Quaternion.LookRotation(t, Vector3.up);
                Vector3 pp = c + rt * side * (lat + 0.26f);
                float gy = Mathf.Min(G(pp), c.y) - 0.35f, top = c.y + hc + 0.17f;
                var pk = posts.Count == 0 ? posts : posts;
                pk.BoxTiled(new Vector3(pp.x, (gy + top) * 0.5f, pp.z), rot, new Vector3(0.15f, top - gy, 0.1f), 1f);
                Vector3 bp = c + rt * side * (lat + 0.11f);
                pk.BoxTiled(new Vector3(bp.x, c.y + hc, bp.z), rot, new Vector3(0.13f, 0.34f, 0.09f), 1f);
                if (pi % 3 == 0)
                {
                    var refl = Batch(s, side > 0 ? "RS_ReflectorWhite" : "RS_ReflectorAmber");
                    Vector3 rp = c + rt * side * (lat - 0.02f) + Vector3.up * (hc + 0.22f);
                    refl.Box(rp, rot, new Vector3(0.02f, 0.09f, 0.07f));
                    posts.BoxTiled(rp - Vector3.up * 0.06f + rt * side * 0.02f, rot, new Vector3(0.03f, 0.08f, 0.02f), 1f);
                }
            }
            for (float s = s0 + 2f; s < s1 - 2f; s += 4f)
            {
                float se = Mathf.Min(s + 4f, s1 - 2f);
                RailFrame(s, s0, s1, side, out Vector3 ca, out Vector3 ra, out float la, out float ha);
                RailFrame(se, s0, s1, side, out Vector3 cb, out Vector3 rb, out float lb, out float hb);
                Vector3 pa = ca + ra * side * (la + 0.05f) + Vector3.up * (ha - 0.1f);
                Vector3 pb = cb + rb * side * (lb + 0.05f) + Vector3.up * (hb - 0.1f);
                Vector3 d = pb - pa; if (d.sqrMagnitude < 0.25f) continue;
                var go = new GameObject("RailCol");
                go.transform.SetParent(colParent, false);
                go.transform.SetPositionAndRotation((pa + pb) * 0.5f, Quaternion.LookRotation(d, Vector3.up));
                var bc = go.AddComponent<BoxCollider>();
                bc.size = new Vector3(0.3f, 0.9f, d.magnitude + 0.1f);
                go.isStatic = true;
            }
        }

        /// Rail position at s: road center c, right vector, rail lateral distance, rail center height above the road.
        static void RailFrame(float s, int s0, int s1, int side, out Vector3 c, out Vector3 rt, out float lat, out float hc)
        {
            c = road.GetPoint(s); rt = road.GetRight(s);
            lat = HW + RailLateral; hc = 0.55f;
            float e = Mathf.Min(s - s0, s1 - s);
            if (e < 6f)
            {
                float t = 1f - Mathf.Clamp01(e / 6f);
                lat += 0.9f * t * t;            // flared, buried end terminal
                hc -= 0.85f * t * t;
            }
        }

        // ------------------------------------------------------------------ utility poles + wires
        static void BuildPoles()
        {
            var cols = new GameObject("PoleColliders").transform; cols.SetParent(root, false);
            var mats = new List<Matrix4x4>(); var sList = new List<float>();
            float lat = HW + 4.3f;
            for (float s = 38f; s < L - 100f; s += 44f)
            {
                float sj = s + Rr(-4f, 4f);
                if (!Allowed(sj, lat, 7f)) { mats.Add(Matrix4x4.zero); sList.Add(-1f); continue; }
                Vector3 bp = Side(sj, lat); bp.y = G(bp);
                if (road.GetPoint(sj).y - bp.y > 3.5f) { mats.Add(Matrix4x4.zero); sList.Add(-1f); continue; }
                Vector3 t = road.GetTangent(sj);
                Quaternion rot = Quaternion.AngleAxis(Rr(-2.5f, 2.5f), t) * Quaternion.AngleAxis(Rr(-1.5f, 1.5f), Vector3.Cross(t, Vector3.up)) * Quaternion.LookRotation(t, Vector3.up);
                var m = Matrix4x4.TRS(bp, rot, Vector3.one);
                mats.Add(m); sList.Add(sj); poleS.Add(sj); PoleCount++;

                var wood = new MeshKit();
                wood.Cylinder(new Vector3(0, -1f, 0), 11f, 0.155f, 0.115f, 10, 9f);
                wood.BoxTiled(new Vector3(0f, 9.3f, 0.16f), Quaternion.identity, new Vector3(2.5f, 0.1f, 0.12f), 1.2f);
                wood.BoxTiled(new Vector3(-0.42f, 8.95f, 0.16f), Quaternion.Euler(0, 0, -52f), new Vector3(0.95f, 0.05f, 0.05f), 1.2f);
                wood.BoxTiled(new Vector3(0.42f, 8.95f, 0.16f), Quaternion.Euler(0, 0, 52f), new Vector3(0.95f, 0.05f, 0.05f), 1.2f);
                Append(Batch(sj, "RS_Wood"), wood, m);

                var ins = new MeshKit();
                foreach (float x in new[] { -1.1f, -0.38f, 0.38f, 1.1f })
                {
                    ins.Cylinder(new Vector3(x, 9.35f, 0.16f), 0.07f, 0.03f, 0.05f, 6);
                    ins.Cylinder(new Vector3(x, 9.42f, 0.16f), 0.06f, 0.05f, 0.025f, 6);
                }
                Append(Batch(sj, "RS_Insulator"), ins, m);

                var metal = new MeshKit();
                metal.BoxTiled(new Vector3(-0.16f, 7.0f, 0f), Quaternion.identity, new Vector3(0.08f, 0.06f, 0.08f), 1f);   // phone cable clamp
                if (PoleCount % 4 == 2)
                {
                    metal.Cylinder(new Vector3(0.46f, 7.3f, 0f), 0.95f, 0.27f, 0.27f, 12, 1f);
                    metal.Cone(new Vector3(0.46f, 8.25f, 0f), 0.12f, 0.29f, 12, 0f);
                    metal.BoxTiled(new Vector3(0.2f, 7.8f, 0f), Quaternion.identity, new Vector3(0.22f, 0.4f, 0.12f), 1f);
                    metal.Cylinder(new Vector3(0.46f, 8.37f, 0f), 0.25f, 0.03f, 0.025f, 6);
                }
                Append(Batch(sj, "RS_Transformer"), metal, m);

                var cgo = new GameObject("PoleCol"); cgo.transform.SetParent(cols, false);
                cgo.transform.SetPositionAndRotation(bp, rot);
                var cc = cgo.AddComponent<CapsuleCollider>(); cc.radius = 0.17f; cc.height = 10f; cc.center = new Vector3(0, 4.5f, 0);
                cgo.isStatic = true;
            }
            // wires between consecutive valid poles
            var attach = new[] { new Vector3(-1.1f, 9.47f, 0.16f), new Vector3(-0.38f, 9.47f, 0.16f), new Vector3(0.38f, 9.47f, 0.16f), new Vector3(1.1f, 9.47f, 0.16f), new Vector3(-0.16f, 7.0f, -0.05f) };
            for (int i = 0; i + 1 < mats.Count; i++)
            {
                if (sList[i] < 0f || sList[i + 1] < 0f) continue;
                var wk = Batch(sList[i], "RS_Wire");
                for (int w = 0; w < attach.Length; w++)
                {
                    Vector3 a = mats[i].MultiplyPoint3x4(attach[w]), b = mats[i + 1].MultiplyPoint3x4(attach[w]);
                    float span = Vector3.Distance(a, b);
                    float sag = 0.00045f * span * span * (w == 4 ? 1.35f : 1f) + 0.15f;
                    const int segs = 16; var pts = new Vector3[segs + 1];
                    for (int k = 0; k <= segs; k++) { float u = k / (float)segs; pts[k] = Vector3.Lerp(a, b, u) - Vector3.up * sag * 4f * u * (1f - u); }
                    Tube(wk, pts, w == 4 ? 0.02f : 0.013f, 4);
                }
            }
        }

        // ------------------------------------------------------------------ delineator posts
        static void BuildDelineators()
        {
            var white = new MeshKit(); var black = new MeshKit(); var rw = new MeshKit(); var ra = new MeshKit();
            white.BoxTiled(new Vector3(0, 0.45f, 0), Quaternion.identity, new Vector3(0.11f, 1.1f, 0.045f), 1f);
            black.Box(new Vector3(0, 0.88f, 0), Quaternion.identity, new Vector3(0.116f, 0.22f, 0.05f));
            white.Box(new Vector3(0, 1.0f, 0), Quaternion.Euler(0, 0, 0), new Vector3(0.1f, 0.02f, 0.04f));
            rw.Box(new Vector3(0, 0.88f, 0), Quaternion.identity, new Vector3(0.045f, 0.13f, 0.056f));
            ra.Box(new Vector3(0, 0.88f, 0), Quaternion.identity, new Vector3(0.045f, 0.13f, 0.056f));
            for (int si = 0; si < 2; si++)
            {
                int side = si == 0 ? -1 : 1;
                float s = 30f + si * 9f;
                while (s < L - 20f)
                {
                    float k = Mathf.Abs(road.Curvature(s));
                    float step = k > 1f / 170f ? 16f : 30f;
                    float lat = side * (HW + 1.6f);
                    bool rail = railMask != null && railMask[si][Mathf.Clamp((int)s, 0, railMask[si].Length - 1)];
                    if (!rail && Allowed(s, lat, 3f) && !NearLamp(s, lat, 4f) && !NearPole(s, lat, 3f))
                    {
                        Vector3 p = Side(s, lat); p.y = Mathf.Max(G(p), road.GetPoint(s).y - 0.7f) - 0.12f;
                        Quaternion rot = Quaternion.Euler(Rr(-3f, 3f), Yaw(road.GetTangent(s)), Rr(-4f, 4f));
                        var m = Matrix4x4.TRS(p, rot, Vector3.one);
                        Append(Batch(s, "RS_DelineatorWhite"), white, m);
                        Append(Batch(s, "RS_DelineatorBlack"), black, m);
                        Append(Batch(s, side > 0 ? "RS_ReflectorWhite" : "RS_ReflectorAmber"), side > 0 ? rw : ra, m);
                        DelineatorCount++;
                    }
                    s += step;
                }
            }
        }

        // ------------------------------------------------------------------ signs
        static Material SignMat(string id)
        {
            string key = "RS_Sign_" + id;
            if (matCache.TryGetValue(key, out var m) && m) return m;
            m = Resources.Load<Material>("Roadside/Materials/" + key);
            if (m == null)
            {
                var tex = RoadsideTex.Sign(id);
                var template = Resources.Load<Material>("Roadside/Materials/RS_Sign_mile");
                m = template != null ? new Material(template) : new Material(Mats.Lit(Color.white, 0.5f));
                m.name = key;
                if (m.HasProperty("_BaseColorMap")) m.SetTexture("_BaseColorMap", tex);
                m.mainTexture = tex;
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
                if (m.HasProperty("_EmissiveColorMap")) m.SetTexture("_EmissiveColorMap", tex);
                if (template == null) { try { HDMaterial.ValidateMaterial(m); } catch { } }
            }
            matCache[key] = m;
            return m;
        }

        /// A post-mounted sign facing drivers travelling +s. shape 0 = rectangle, 1 = diamond.
        static void Sign(string id, float s, int side, float latBeyondEdge, float w, float h, int shape, float centerH, int posts = 1, float lean = 0f, float yawExtra = 0f)
        {
            float lat = side * (HW + latBeyondEdge);
            Vector3 p = Side(s, lat); p.y = G(p);
            float roadY = road.GetPoint(s).y;
            if (p.y < roadY - 1.2f) p.y = roadY - 1.2f;
            var go = new GameObject("Sign_" + id);
            go.transform.SetParent(root, false);
            Vector3 face = -road.GetTangent(s);
            go.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, Yaw(face) + yawExtra - side * 4f, lean));

            // post(s)
            var post = new MeshKit();
            float top = centerH + (shape == 1 ? 0f : h * 0.3f);
            if (posts == 1) post.BoxTiled(new Vector3(0, (top - 0.4f) * 0.5f, -0.035f), Quaternion.identity, new Vector3(0.065f, top + 0.4f, 0.065f), 1f);
            else foreach (float x in new[] { -w * 0.36f, w * 0.36f }) post.BoxTiled(new Vector3(x, (top - 0.4f) * 0.5f, -0.04f), Quaternion.identity, new Vector3(0.08f, top + 0.4f, 0.08f), 1f);
            var pgo = MeshKit.MakeObject("Post", go.transform, post.ToMesh("SignPost"), Mat("RS_SignPost"), false, true);
            pgo.isStatic = false;

            // face (UV-mapped) + back plate
            Vector2[] uv = shape == 1
                ? new[] { new Vector2(0.5f, 1f), new Vector2(1f, 0.5f), new Vector2(0.5f, 0f), new Vector2(0f, 0.5f) }
                : new[] { new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f), new Vector2(0f, 0f) };
            var front = new MeshKit(); var back = new MeshKit();
            for (int k = 0; k < 4; k++)
            {
                Vector3 v = new Vector3(-(uv[k].x - 0.5f) * w, (uv[k].y - 0.5f) * h + centerH, 0.012f);
                front.V.Add(v); front.N.Add(Vector3.forward); front.UV.Add(uv[k]);
                back.V.Add(v - Vector3.forward * 0.008f); back.N.Add(Vector3.back); back.UV.Add(uv[k] * 0.6f);
            }
            Tri(front, 0, 1, 2, Vector3.forward); Tri(front, 0, 2, 3, Vector3.forward);
            Tri(back, 0, 1, 2, Vector3.back); Tri(back, 0, 2, 3, Vector3.back);
            var fgo = MeshKit.MakeObject("Face", go.transform, front.ToMesh("SignFace"), SignMat(id), false, true);
            MeshKit.MakeObject("Back", go.transform, back.ToMesh("SignBack"), Mat("RS_SignBack"), false, true);
            fgo.isStatic = false;
            retro.Add(fgo.GetComponent<Renderer>(), go.transform.TransformPoint(new Vector3(0, centerH, 0)), go.transform.forward, id == "lab" ? 0.35f : 1f);
            SignCount++;
        }

        static void BuildSigns()
        {
            // speed limits
            Sign("speed35", 48f, 1, 1.9f, 0.6f, 0.8f, 0, 1.9f);
            Sign("speed35", WorldBuilder.StopS[1] + 70f, 1, 1.9f, 0.6f, 0.8f, 0, 1.9f);
            // deer crossings
            Sign("deer", 0.12f * L, 1, 1.9f, 1.05f, 1.05f, 1, 2.0f);
            Sign("deer", 0.56f * L, 1, 1.9f, 1.05f, 1.05f, 1, 2.0f, 1, 3f);
            // curve warnings + chevrons on the sharpest curves
            int curveSigns = 0;
            for (float s = 120f; s < L - 160f && curveSigns < 9; s += 2f)
            {
                float k = road.Curvature(s);
                if (Mathf.Abs(k) < 1f / 125f) continue;
                bool fresh = true;
                for (float q = s - 70f; q < s; q += 5f) if (Mathf.Abs(road.Curvature(q)) > 1f / 150f) { fresh = false; break; }
                if (!fresh) continue;
                bool right = k > 0f;
                float ss = s - 65f;
                if (Allowed(ss, HW + 1.9f, 4f) && !NearPole(ss, 1f, 3f)) Sign(right ? "curve_right" : "curve_left", ss, 1, 1.9f, 1.05f, 1.05f, 1, 2.0f);
                int outer = right ? -1 : 1, si = outer < 0 ? 0 : 1;
                int nChev = 0;
                for (float c = s + 6f; c < s + 120f && nChev < 6; c += 15f)
                {
                    if (Mathf.Abs(road.Curvature(c)) < 1f / 160f) break;
                    if (!Allowed(c, outer * (HW + 2.1f), 3f) || NearLamp(c, outer, 3f) || NearPole(c, outer, 2.5f)) continue;
                    Sign(right ? "chevron_right" : "chevron_left", c, outer, 2.1f, 0.45f, 0.6f, 0, 1.45f);
                    nChev++;
                }
                curveSigns++;
                s += 150f;
            }
            // road work ahead (site built in BuildProps)
            Sign("roadwork", RoadWorkS - 115f, 1, 1.9f, 1.05f, 1.05f, 1, 1.9f);
            // LAB restricted: last stretch before the lab clearing
            float labS = L - 10f;
            for (float s = L - 10f; s > L * 0.6f; s -= 2f)
                if (new Vector2(road.GetPoint(s).x, road.GetPoint(s).z).magnitude > WorldLayout.LabClearingRadius + 32f) { labS = s; break; }
            Sign("lab", labS, 1, 2.4f, 1.5f, 1.12f, 0, 1.45f, 2, 4.5f, 8f);
            LabSignS = labS;
            // mile markers every 0.2 mi on the right
            for (int i = 1; i * 321.9f < L - 60f; i++)
            {
                float s = i * 321.9f;
                if (!Allowed(s, HW + 2.2f, 3f) || NearPole(s, 1f, 3f)) s += 12f;
                if (!Allowed(s, HW + 2.2f, 3f)) continue;
                float miles = 7f + i * 0.2f;
                Sign("mile_" + miles.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture), s, 1, 2.2f, 0.3f, 0.6f, 0, 1.05f);
            }
        }

        static float RoadWorkS => 0.42f * L;
        static float LabSignS;
        static float CrashS => 0.69f * L;

        // ------------------------------------------------------------------ props
        static GameObject Prop(string name, Vector3 pos, Quaternion rot, bool collider)
        {
            var pf = Resources.Load<GameObject>("Roadside/" + name);
            if (pf == null) return null;
            var go = UnityEngine.Object.Instantiate(pf);
            go.name = name;
            go.transform.SetParent(root, false);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            if (collider && go.GetComponentInChildren<Collider>() == null)
            {
                var rs = go.GetComponentsInChildren<Renderer>();
                if (rs.Length > 0)
                {
                    var b = rs[0].bounds; for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
                    var bc = go.AddComponent<BoxCollider>(); bc.center = b.center; bc.size = b.size * 0.95f;
                }
            }
            go.transform.SetPositionAndRotation(pos, rot);
            return go;
        }

        static Vector3 Ground(float s, float lat) { Vector3 p = Side(s, lat); p.y = G(p); return p; }

        static void Cone(Vector3 p, Quaternion rot)
        {
            var go = new GameObject("TrafficCone"); go.transform.SetParent(root, false); go.transform.SetPositionAndRotation(p, rot);
            var body = new MeshKit(); body.Cylinder(new Vector3(0, 0.03f, 0), 0.68f, 0.15f, 0.035f, 14, 1f);
            var bse = new MeshKit(); bse.Box(new Vector3(0, 0.015f, 0), Quaternion.identity, new Vector3(0.38f, 0.03f, 0.38f));
            MeshKit.MakeObject("Body", go.transform, body.ToMesh("Cone"), Mat("RS_Cone"), false, true);
            MeshKit.MakeObject("Base", go.transform, bse.ToMesh("ConeBase"), Mat("RS_ConeBase"), false, false);
        }

        static void BuildProps()
        {
            // 1) abandoned covered car pulled off on the right shoulder
            float sa = 0.24f * L;
            for (int k = 0; k < 6 && !Allowed(sa, HW + 3.4f, 4f); k++) sa += 20f;
            {
                Vector3 p = Ground(sa, HW + 3.4f);
                Quaternion rot = Quaternion.Euler(0f, Yaw(road.GetTangent(sa)) + 9f, 3f);
                Prop("covered_car", p, rot, true);
                var ty = Prop("old_tyre", Ground(sa + 4.2f, HW + 4.6f), Quaternion.Euler(0, Rr(0, 360), 78f), false);
                if (ty) ty.transform.position += Vector3.up * 0.3f;
            }
            // 2) crash scene: car nosed into the trees on the left, skid marks leading off the lane
            {
                float sc = CrashS;
                for (int k = 0; k < 6 && !Allowed(sc, -(HW + 4.2f), 4f); k++) sc += 20f;
                Vector3 p = Ground(sc, -(HW + 4.2f)) + Vector3.down * 0.15f;
                Quaternion rot = Quaternion.Euler(-5f, Yaw(road.GetTangent(sc)) - 38f, -4f);
                Prop("covered_car", p, rot, true);
                Prop("old_tyre", Ground(sc - 6f, -(HW + 1.9f)) + Vector3.up * 0.02f, Quaternion.Euler(Rr(-6f, 6f), Rr(0, 360), Rr(-6f, 6f)), false);
                Cone(Ground(sc - 9f, -(HW + 0.6f)), Quaternion.Euler(0, Rr(0, 360), 86f));
                CrashSkidS = sc;
            }
            // 3) road-work site on the right shoulder
            {
                float s0 = RoadWorkS;
                for (int k = 0; k < 6 && !Allowed(s0, HW + 1.6f, 4f); k++) s0 += 25f;
                RoadWorkSiteS = s0;
                GameObject first = null;
                for (int i = 0; i < 4; i++)
                {
                    float s = s0 + i * 1.75f;
                    Vector3 p = Ground(s, HW + 1.65f);
                    p.y = Mathf.Max(p.y, road.GetPoint(s).y - 0.08f);
                    Quaternion rot = Quaternion.Euler(0f, Yaw(road.GetTangent(s)) + 90f + Rr(-3f, 3f), 0f);
                    var b = Prop("concrete_road_barrier_02", p, rot, true);
                    if (b == null)
                    {
                        b = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        b.name = "JerseyBarrier"; b.transform.SetParent(root, false);
                        b.transform.SetPositionAndRotation(p + Vector3.up * 0.5f, rot); b.transform.localScale = new Vector3(1.6f, 1.0f, 0.5f);
                        b.GetComponent<Renderer>().sharedMaterial = Mat("RS_Concrete");
                    }
                    if (i == 0) first = b;
                }
                for (int i = 0; i < 7; i++)
                {
                    float s = s0 - 22f + i * 3.2f;
                    float lat = Mathf.Lerp(HW + 1.3f, HW + 0.25f, i / 6f);
                    Cone(Ground(s, lat), Quaternion.Euler(0, Rr(0, 360), 0));
                }
                // blinking amber barricade lamp
                if (first != null)
                {
                    Vector3 lp = Ground(s0, HW + 1.65f) + Vector3.up * 1.25f;
                    var lamp = new GameObject("BarricadeLamp"); lamp.transform.SetParent(root, false);
                    lamp.transform.SetPositionAndRotation(lp, Quaternion.Euler(0, Yaw(-road.GetTangent(s0)), 0));
                    var lens = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    UnityEngine.Object.Destroy(lens.GetComponent<Collider>());
                    lens.name = "Lens"; lens.transform.SetParent(lamp.transform, false);
                    lens.transform.localRotation = Quaternion.Euler(90, 0, 0); lens.transform.localScale = new Vector3(0.18f, 0.03f, 0.18f);
                    lens.GetComponent<Renderer>().sharedMaterial = Mat("RS_AmberLens");
                    var housing = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    UnityEngine.Object.Destroy(housing.GetComponent<Collider>());
                    housing.transform.SetParent(lamp.transform, false); housing.transform.localPosition = new Vector3(0, -0.14f, -0.02f);
                    housing.transform.localScale = new Vector3(0.12f, 0.2f, 0.06f);
                    housing.GetComponent<Renderer>().sharedMaterial = Mat("RS_ConeBase");
                    var l = WorldBuilder.MakeLight("AmberBlink", lamp.transform, new Vector3(0, 0, 0.3f), LightType.Point, new Color(1f, 0.55f, 0.1f), 160f, 9f, false);
                    try { LookKit.AddFlare(l, 0.7f, 0.7f); } catch (Exception) { }
                    var bl = lamp.AddComponent<RoadsideBlinker>(); bl.lightSrc = l; bl.lens = lens.GetComponent<Renderer>();
                }
            }
            // 4) scattered debris: tyres in the ditch, a knocked-over cone
            for (int i = 0; i < 4; i++)
            {
                float s = Rr(0.08f, 0.92f) * L; int side = R() < 0.5f ? -1 : 1; float lat = side * Rr(HW + 3.2f, HW + 5.5f);
                if (!Allowed(s, lat, 4f) || NearPole(s, lat, 3f)) continue;
                Prop("old_tyre", Ground(s, lat) + Vector3.up * 0.01f, Quaternion.Euler(Rr(-8f, 8f), Rr(0, 360), Rr(-8f, 8f)), false);
            }
            for (int i = 0; i < 2; i++)
            {
                float s = Rr(0.1f, 0.9f) * L; float lat = (R() < 0.5f ? -1 : 1) * (HW + Rr(0.6f, 1.2f));
                if (!Allowed(s, lat, 3f)) continue;
                Cone(Ground(s, lat) + Vector3.up * 0.12f, Quaternion.Euler(0, Rr(0, 360), 88f));
            }
        }

        static float CrashSkidS = -1f, RoadWorkSiteS = -1f;

        // ------------------------------------------------------------------ decals
        static Transform decalRoot;

        static Material DecalMat(string id)
        {
            string key = "RS_Decal_" + id;
            if (matCache.TryGetValue(key, out var m)) return m;
            m = Resources.Load<Material>("Roadside/Materials/" + key);
            if (m == null)
            {
                var sh = Shader.Find("HDRP/Decal");
                if (sh != null)
                {
                    RoadsideTex.Decal(id, 256, false, out var a, out var n, out var mk);
                    m = new Material(sh) { name = key };
                    m.SetTexture("_BaseColorMap", a); m.SetTexture("_NormalMap", n); m.SetTexture("_MaskMap", mk);
                    m.SetFloat("_DecalBlend", 1f); m.SetFloat("_MaskBlendSrc", 0f); m.SetFloat("_NormalBlendSrc", 0f);
                    m.SetFloat("_AffectNormal", 1f); m.SetFloat("_AffectSmoothness", 1f); m.SetFloat("_AffectMetal", 0f); m.SetFloat("_AffectAO", 0f);
                    m.EnableKeyword("_COLORMAP"); m.EnableKeyword("_NORMALMAP"); m.EnableKeyword("_MASKMAP");
                    m.EnableKeyword("_MATERIAL_AFFECTS_ALBEDO"); m.EnableKeyword("_MATERIAL_AFFECTS_NORMAL"); m.EnableKeyword("_MATERIAL_AFFECTS_MASKMAP");
                    try { HDMaterial.ValidateMaterial(m); } catch { }
                }
            }
            matCache[key] = m;
            return m;
        }

        static void Decal(string id, float s, float lat, float width, float length, float yawDeg, float fade = 1f)
        {
            var m = DecalMat(id); if (m == null) return;
            Vector3 c = road.GetPoint(s), p = c + road.GetRight(s) * lat;
            float roadY = c.y + 0.06f, g = G(p);
            p.y = Mathf.Abs(lat) <= HW ? roadY : Mathf.Max(g, roadY - 0.25f) + 0.03f;
            Vector3 fwd = Quaternion.AngleAxis(yawDeg, Vector3.up) * road.GetTangent(s);
            var go = new GameObject("D_" + id);
            go.transform.SetParent(decalRoot, false);
            go.transform.SetPositionAndRotation(p, Quaternion.LookRotation(Vector3.down, fwd));
            var dp = go.AddComponent<DecalProjector>();
            dp.material = m;
            dp.pivot = Vector3.zero;
            dp.size = new Vector3(width, length, 1.4f);
            dp.drawDistance = DecalDrawDistance;
            dp.fadeScale = 0.85f;
            dp.fadeFactor = fade;
            DecalCount++;
        }

        static void BuildDecals()
        {
            decalRoot = new GameObject("Decals").transform; decalRoot.SetParent(root, false);
            if (DecalMat("puddle") == null) { Debug.LogWarning("[Roadside] no HDRP/Decal shader, decals skipped"); return; }
            // puddles: road-edge water + a guaranteed one under every street lamp (SSR reflections)
            foreach (var ls in lampS) Decal("puddle", ls + Rr(-2f, 3f), -HW * 0.45f, Rr(3.5f, 5f), Rr(4f, 6f), Rr(-30, 30), 1f);
            for (float s = 20f; s < L - 10f; s += Rr(22f, 40f))
            {
                float lat = R() < 0.7f ? (R() < 0.5f ? -1 : 1) * Rr(HW - 1.6f, HW - 0.4f) : Rr(-1.5f, 1.5f);
                Decal("puddle", s, lat, Rr(1.8f, 4.2f), Rr(2.2f, 5.5f), Rr(-40, 40), Rr(0.75f, 1f));
            }
            // cracks + patches + oil
            for (float s = 15f; s < L - 10f; s += Rr(28f, 55f)) Decal("crack", s, Rr(-HW + 1f, HW - 1f), Rr(2f, 3.5f), Rr(2.5f, 4.5f), Rr(0, 360), Rr(0.7f, 1f));
            for (float s = 40f; s < L - 10f; s += Rr(70f, 130f)) Decal("patch", s, (R() < 0.5f ? -1 : 1) * Rr(0.8f, HW - 1.2f), Rr(1.4f, 2.6f), Rr(2f, 4.5f), Rr(-4, 4), 1f);
            for (float s = 60f; s < L - 10f; s += Rr(80f, 150f)) Decal("oil", s, (R() < 0.5f ? -1 : 1) * Rr(1.6f, 2.6f), Rr(0.9f, 1.5f), Rr(1f, 1.8f), Rr(0, 360), Rr(0.7f, 1f));
            // skid marks on curves
            int skids = 0;
            for (float s = 150f; s < L - 120f && skids < 7; s += 9f)
            {
                float k = road.Curvature(s);
                if (Mathf.Abs(k) < 1f / 140f) continue;
                float lat = (k < 0 ? 1 : -1) * Rr(0.6f, 2.4f);
                Decal("skid", s, lat, 1.75f, Rr(9f, 16f), (k < 0 ? -1 : 1) * Rr(3f, 9f), Rr(0.7f, 1f));
                skids++; s += Rr(110f, 200f);
            }
            if (CrashSkidS > 0f)
                for (int i = 0; i < 3; i++) Decal("skid", CrashSkidS - 26f + i * 8f, Mathf.Lerp(0.6f, -HW - 0.5f, i / 2.5f), 1.75f, 9f, -9f - i * 6f, 1f);
            if (RoadWorkSiteS > 0f)
                for (int i = 0; i < 3; i++) Decal("patch", RoadWorkSiteS - 6f + i * 4.5f, HW - 1.6f, 2.4f, 3.8f, Rr(-3, 3), 1f);
            // wet leaves along both edges (dense side toward the verge)
            for (int si = 0; si < 2; si++)
            {
                int side = si == 0 ? -1 : 1;
                for (float s = 18f + si * 6f; s < L - 10f; s += Rr(11f, 19f))
                {
                    if (R() < 0.25f) continue;
                    Decal("leaves", s, side * (HW - 0.2f + Rr(-0.2f, 0.4f)), Rr(1.4f, 2.0f), Rr(3f, 5f), side > 0 ? 180f + Rr(-6, 6) : Rr(-6, 6), Rr(0.75f, 1f));
                }
            }
        }

        // ------------------------------------------------------------------ shot helpers
        static void LogShotPoses()
        {
            void Pose(string tag, float s, float lat, float back, float yawAdd, float pitch)
            {
                float sb = Mathf.Clamp(s - back, 0f, L);
                Vector3 p = road.GetPoint(sb) + road.GetRight(sb) * lat; p.y = road.GetPoint(sb).y + 1.25f;
                float yaw = Yaw(road.GetTangent(sb)) + yawAdd;
                Debug.Log($"[Roadside] pose {tag}: \"{p.x:F1},{p.y:F1},{p.z:F1},{yaw:F0},{pitch:F0}\"");
            }
            Pose("lamp_puddle", lampS[1], 1.2f, 22f, 0f, 4f);
            Pose("roadwork", RoadWorkSiteS > 0 ? RoadWorkSiteS : RoadWorkS, 1.2f, 25f, 6f, 3f);
            Pose("crash", CrashSkidS > 0 ? CrashSkidS : CrashS, 1.0f, 28f, -8f, 3f);
            Pose("lab_sign", LabSignS, 1.0f, 24f, 4f, 2f);
            for (int si = 0; si < 2 && railMask != null; si++)
                for (int s = 60; s < railMask[si].Length; s++)
                    if (railMask[si][s]) { Pose("rail_" + si, s + 25f, si == 0 ? -1.5f : 1.5f, 20f, 0f, 3f); break; }
        }
    }

    /// Fake retroreflection: sign faces glow when the car's headlights (or the camera) point at them.
    public class RoadsideRetro : MonoBehaviour
    {
        struct Item { public Renderer r; public Vector3 p, n; public float gain, last; }
        readonly List<Item> items = new List<Item>();
        MaterialPropertyBlock mpb;
        static readonly int EmisId = Shader.PropertyToID("_EmissiveColor");

        public void Add(Renderer r, Vector3 p, Vector3 n, float gain)
        {
            if (r == null) return;
            items.Add(new Item { r = r, p = p, n = n.normalized, gain = gain, last = -1f });
        }

        void LateUpdate()
        {
            if (mpb == null) mpb = new MaterialPropertyBlock();
            Transform src = null;
            if (GameRefs.Car != null && GameManager.I != null && GameManager.I.Phase == GamePhase.Driving) src = GameRefs.Car.transform;
            if (src == null) { var cam = GameRefs.MainCamera != null ? GameRefs.MainCamera : Camera.main; if (cam != null) src = cam.transform; }
            if (src == null) return;
            Vector3 sp = src.position + Vector3.up * 0.8f, sf = src.forward;
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i]; if (it.r == null) continue;
                Vector3 d = it.p - sp; float dist = d.magnitude; float k = 0f;
                if (dist < 170f && dist > 0.1f)
                {
                    Vector3 dir = d / dist;
                    float facing = Mathf.Clamp01(Vector3.Dot(it.n, -dir));
                    float cone = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.72f, 0.96f, Vector3.Dot(sf, dir)));
                    k = Roadside.RetroNits * it.gain * facing * facing * cone / (1f + (dist / 38f) * (dist / 38f));
                }
                if (Mathf.Abs(k - it.last) > 0.003f)
                {
                    it.r.GetPropertyBlock(mpb);
                    mpb.SetColor(EmisId, new Color(k, k, k, 1f));
                    it.r.SetPropertyBlock(mpb);
                    it.last = k; items[i] = it;
                }
            }
        }
    }

    /// Amber barricade lamp: ~1 Hz blink.
    public class RoadsideBlinker : MonoBehaviour
    {
        public Light lightSrc; public Renderer lens; public float period = 1.05f;
        float phase; bool state = true;
        void Start() { phase = UnityEngine.Random.value * period; }
        void Update()
        {
            bool on = Mathf.Repeat(Time.time + phase, period) < period * 0.42f;
            if (on == state) return; state = on;
            if (lightSrc) lightSrc.enabled = on;
            if (lens) lens.enabled = on;
        }
    }
}
