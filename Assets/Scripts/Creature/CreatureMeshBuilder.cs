// OWNER: Creature agent. Procedural skinned mesh for the escaped experiment: a tall, emaciated, pale humanoid with overlong
// limbs, visible ribs/spine/shoulder blades, lipless jaw with needle teeth, clawed hands/feet, torn restraint straps and a
// glowing chest implant (the gameplay "core"). Bind pose = upright, facing +Z, all bones with identity rotation (flat rig).
using System;
using System.Collections.Generic;
using UnityEngine;

namespace DarkRoad
{
    public static class CreatureMeshBuilder
    {
        // ---- bones (flat hierarchy, all children of the rig root) ----
        public const int Root = 0, Pelvis = 1, Spine1 = 2, Spine2 = 3, Chest = 4, Neck = 5, Head = 6, Jaw = 7,
            UpArmL = 8, ForeL = 9, HandL = 10, UpArmR = 11, ForeR = 12, HandR = 13,
            ThighL = 14, ShinL = 15, FootL = 16, ThighR = 17, ShinR = 18, FootR = 19, StrapA = 20, StrapB = 21, BoneCount = 22;

        // ---- submeshes / material slots ----
        public const int SubSkin = 0, SubStrap = 1, SubTeeth = 2, SubMouth = 3, SubImplant = 4, SubEyes = 5;

        public static readonly string[] BoneNames =
        {
            "Root", "Pelvis", "Spine1", "Spine2", "Chest", "Neck", "Head", "Jaw",
            "UpperArm_L", "Forearm_L", "Hand_L", "UpperArm_R", "Forearm_R", "Hand_R",
            "Thigh_L", "Shin_L", "Foot_L", "Thigh_R", "Shin_R", "Foot_R", "Strap_A", "Strap_B"
        };

        public static readonly Vector3[] Bind =
        {
            new Vector3(0f, 0f, 0f),            // Root
            new Vector3(0f, 1.12f, 0f),         // Pelvis
            new Vector3(0f, 1.34f, -0.02f),     // Spine1
            new Vector3(0f, 1.58f, -0.03f),     // Spine2
            new Vector3(0f, 1.82f, 0f),         // Chest
            new Vector3(0f, 2.04f, 0.01f),      // Neck
            new Vector3(0f, 2.19f, 0.03f),      // Head (skull base)
            new Vector3(0f, 2.255f, 0.035f),    // Jaw pivot
            new Vector3(-0.25f, 1.97f, 0f),     // UpperArm_L (shoulder)
            new Vector3(-0.28f, 1.36f, 0f),     // Forearm_L (elbow)
            new Vector3(-0.29f, 0.72f, 0f),     // Hand_L (wrist)
            new Vector3(0.25f, 1.97f, 0f),      // UpperArm_R
            new Vector3(0.28f, 1.36f, 0f),      // Forearm_R
            new Vector3(0.29f, 0.72f, 0f),      // Hand_R
            new Vector3(-0.12f, 1.06f, 0f),     // Thigh_L (hip)
            new Vector3(-0.13f, 0.55f, 0.01f),  // Shin_L (knee)
            new Vector3(-0.13f, 0.08f, -0.02f), // Foot_L (ankle)
            new Vector3(0.12f, 1.06f, 0f),      // Thigh_R
            new Vector3(0.13f, 0.55f, 0.01f),   // Shin_R
            new Vector3(0.13f, 0.08f, -0.02f),  // Foot_R
            new Vector3(-0.29f, 0.80f, 0.04f),  // Strap_A (dangling from the left wrist cuff)
            new Vector3(-0.06f, 1.70f, 0.125f), // Strap_B (dangling from the chest strap)
        };

        public const float StrapALen = 0.36f, StrapBLen = 0.30f;
        public static readonly Vector3 SkullCenter = new Vector3(0f, 2.33f, 0.05f);
        public static readonly Vector3 SkullRadii = new Vector3(0.082f, 0.125f, 0.105f);

        /// Glowing implant (gameplay weak spot) on the sternum, bind space.
        public static Vector3 ImplantBind
        {
            get { float h = 1.74f; return new Vector3(0f, h, TorsoZ(h) + TorsoRadius(h, 90f * Mathf.Deg2Rad).y + 0.004f); }
        }

        /// Eye centres (bind space).
        public static Vector3 EyeBind(int side)
        {
            Vector3 d = new Vector3(side * 0.36f, 0.1f, 0.93f).normalized;
            return SkullPoint(d) - d * 0.012f;
        }

        // =====================================================================================================
        // builder state
        static List<Vector3> V; static List<Vector3> N; static List<Vector2> UV; static List<BoneWeight> W;
        static List<int>[] T;
        const float Tile = 0.3f; // metres per skin texture repeat

        public static Mesh Build(bool blind)
        {
            V = new List<Vector3>(8000); N = new List<Vector3>(8000); UV = new List<Vector2>(8000); W = new List<BoneWeight>(8000);
            int subCount = blind ? 5 : 6;
            T = new List<int>[subCount];
            for (int i = 0; i < subCount; i++) T[i] = new List<int>(6000);

            BuildTorso();
            BuildNeckHead(blind);
            for (int s = -1; s <= 1; s += 2) { BuildArm(s); BuildLeg(s); }
            BuildStraps(blind);
            BuildImplant();
            if (!blind) for (int s = -1; s <= 1; s += 2) Blob(EyeBind(s), new Vector3(0.016f, 0.013f, 0.012f), null, 10, 8, B(Head), SubEyes);

            var m = new Mesh { name = blind ? "CreatureMesh_Blind" : "CreatureMesh_Chase" };
            m.indexFormat = V.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            m.SetVertices(V); m.SetNormals(N); m.SetUVs(0, UV);
            m.boneWeights = W.ToArray();
            m.subMeshCount = subCount;
            for (int i = 0; i < subCount; i++) m.SetTriangles(T[i], i);
            var bp = new Matrix4x4[BoneCount];
            for (int i = 0; i < BoneCount; i++) bp[i] = Matrix4x4.Translate(-Bind[i]);
            m.bindposes = bp;
            m.RecalculateBounds();
            m.RecalculateTangents();
            V = null; N = null; UV = null; W = null; T = null;
            return m;
        }

        // =====================================================================================================
        // weights
        static BoneWeight B(int a) => new BoneWeight { boneIndex0 = a, weight0 = 1f };
        static BoneWeight B(int a, int b, float wb)
        {
            wb = Mathf.Clamp01(wb);
            if (wb <= 0.0001f || a == b) return B(a);
            if (wb >= 0.9999f) return B(b);
            return new BoneWeight { boneIndex0 = a, weight0 = 1f - wb, boneIndex1 = b, weight1 = wb };
        }
        static BoneWeight B3(int a, int b, float wb, int c, float wc)
        {
            float wa = Mathf.Max(0f, 1f - wb - wc);
            var list = new List<(int, float)> { (a, wa), (b, wb), (c, wc) };
            list.Sort((x, y) => y.Item2.CompareTo(x.Item2));
            float s = list[0].Item2 + list[1].Item2 + list[2].Item2; if (s <= 0f) return B(a);
            return new BoneWeight
            {
                boneIndex0 = list[0].Item1, weight0 = list[0].Item2 / s,
                boneIndex1 = list[1].Item1, weight1 = list[1].Item2 / s,
                boneIndex2 = list[2].Item1, weight2 = list[2].Item2 / s
            };
        }
        /// Limb segment weights: blends with the parent bone near t=0 and with the child bone near t=1.
        static BoneWeight Seg(int parent, int own, int child, float t, float blend = 0.18f)
        {
            if (parent >= 0 && t < blend) return B(own, parent, 0.5f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Max(0f, t) / blend)));
            if (child >= 0 && t > 1f - blend) return B(own, child, 0.5f * Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, (t - (1f - blend)) / blend)));
            return B(own);
        }

        // =====================================================================================================
        // grid surface: P(i,j) i = around (wrapped, nu segments), j = along (nv rings). Normals by finite differences,
        // oriented away from inside(i,j). Winding per-quad matches the normals.
        static void Grid(int nu, int nv, Func<int, int, Vector3> pos, Func<int, int, Vector3> inside, Func<int, int, BoneWeight> wt,
                         Func<int, int, Vector2> uv, int sub, bool wrapV = false)
        {
            var P = new Vector3[nu, nv];
            var C = new Vector3[nu, nv];
            for (int j = 0; j < nv; j++)
                for (int i = 0; i < nu; i++) { P[i, j] = pos(i, j); C[i, j] = inside(i, j); }
            int baseIdx = V.Count;
            for (int j = 0; j < nv; j++)
            {
                for (int i = 0; i <= nu; i++)
                {
                    int ii = i % nu;
                    Vector3 p = P[ii, j];
                    Vector3 du = P[(ii + 1) % nu, j] - P[(ii - 1 + nu) % nu, j];
                    int j0 = wrapV ? (j - 1 + nv) % nv : Mathf.Max(0, j - 1), j1 = wrapV ? (j + 1) % nv : Mathf.Min(nv - 1, j + 1);
                    Vector3 dv = P[ii, j1] - P[ii, j0];
                    Vector3 n = Vector3.Cross(du, dv);
                    Vector3 o = p - C[ii, j];
                    if (n.sqrMagnitude < 1e-12f)
                    {
                        // pole: use the along-direction, pointing away from the neighbouring ring
                        int jn = j == 0 ? Mathf.Min(1, nv - 1) : Mathf.Max(0, j - 1);
                        n = p - Avg(P, nu, jn);
                        if (n.sqrMagnitude < 1e-12f) n = o;
                    }
                    else if (Vector3.Dot(n, o) < 0f) n = -n;
                    V.Add(p); N.Add(n.normalized); W.Add(wt(ii, j)); UV.Add(uv(i, j));
                }
            }
            int row = nu + 1;
            int jEnd = wrapV ? nv : nv - 1;
            for (int j = 0; j < jEnd; j++)
            {
                int jn = (j + 1) % nv;
                for (int i = 0; i < nu; i++)
                {
                    int a = baseIdx + j * row + i, b = a + 1, c = baseIdx + jn * row + i, d = c + 1;
                    AddQuad(a, b, d, c, sub);
                }
            }
        }

        static Vector3 Avg(Vector3[,] P, int nu, int j) { Vector3 s = Vector3.zero; for (int i = 0; i < nu; i++) s += P[i, j]; return s / nu; }

        static void AddQuad(int a, int b, int c, int d, int sub)
        {
            Vector3 fn = Vector3.Cross(V[b] - V[a], V[c] - V[a]) + Vector3.Cross(V[c] - V[a], V[d] - V[a]);
            Vector3 vn = N[a] + N[b] + N[c] + N[d];
            var t = T[sub];
            // Unity (left-handed): Cross(b-a, c-a) is the front-face normal -> keep it aligned with the outward normal
            if (Vector3.Dot(fn, vn) > 0f) { t.Add(a); t.Add(b); t.Add(c); t.Add(a); t.Add(c); t.Add(d); }
            else { t.Add(a); t.Add(c); t.Add(b); t.Add(a); t.Add(d); t.Add(c); }
        }

        // =====================================================================================================
        // tube along a polyline (parallel-transport frames), radius(t, theta) with rounded caps.
        // refUp defines the frame's second axis (rz direction). wt(t) gives weights along the tube.
        static void Tube(Vector3[] path, Vector3 refUp, Func<float, float, Vector2> radius, Func<float, BoneWeight> wt, int nu, int nRings,
                         int sub, bool capStart = true, bool capEnd = true)
        {
            // arc length table
            int pc = path.Length;
            var cum = new float[pc];
            for (int k = 1; k < pc; k++) cum[k] = cum[k - 1] + Vector3.Distance(path[k - 1], path[k]);
            float L = Mathf.Max(1e-4f, cum[pc - 1]);

            var rings = new List<(float t, Vector3 c, Vector3 dir, float scale, float offs)>();
            const int capRings = 4;
            Vector3 d0 = (path[1] - path[0]).normalized, d1 = (path[pc - 1] - path[pc - 2]).normalized;
            if (capStart) for (int k = 0; k < capRings; k++) { float a = (1f - k / (float)capRings) * 90f * Mathf.Deg2Rad; rings.Add((0f, path[0], d0, Mathf.Cos(a), -Mathf.Sin(a))); }
            for (int k = 0; k <= nRings; k++)
            {
                float t = k / (float)nRings;
                Sample(path, cum, L, t, out Vector3 c, out Vector3 dir);
                rings.Add((t, c, dir, 1f, 0f));
            }
            if (capEnd) for (int k = 1; k <= capRings; k++) { float a = k / (float)capRings * 90f * Mathf.Deg2Rad; rings.Add((1f, path[pc - 1], d1, Mathf.Cos(a), Mathf.Sin(a))); }

            int nv = rings.Count;
            // parallel transport frames
            var s1 = new Vector3[nv]; var s2 = new Vector3[nv];
            Vector3 up0 = refUp - Vector3.Dot(refUp, rings[0].dir) * rings[0].dir;
            if (up0.sqrMagnitude < 1e-6f) up0 = Vector3.Cross(rings[0].dir, Vector3.right);
            s2[0] = up0.normalized; s1[0] = Vector3.Cross(s2[0], rings[0].dir).normalized;
            for (int k = 1; k < nv; k++)
            {
                Vector3 prev = s2[k - 1];
                Vector3 u = prev - Vector3.Dot(prev, rings[k].dir) * rings[k].dir;
                if (u.sqrMagnitude < 1e-8f) u = prev;
                s2[k] = u.normalized; s1[k] = Vector3.Cross(s2[k], rings[k].dir).normalized;
            }
            // positions
            var pos = new Vector3[nu, nv]; var ctr = new Vector3[nu, nv];
            float circ = 0f; int cn = 0;
            for (int k = 0; k < nv; k++)
            {
                var r = rings[k];
                float tt = Mathf.Clamp01(r.t);
                Vector2 capR = radius(tt, 0f);
                float capRad = Mathf.Max(capR.x, capR.y);
                Vector3 cc = r.c + r.dir * (r.offs * capRad);
                for (int i = 0; i < nu; i++)
                {
                    float th = i / (float)nu * Mathf.PI * 2f;
                    Vector2 rr = radius(tt, th) * r.scale;
                    pos[i, k] = cc + s1[k] * (Mathf.Cos(th) * rr.x) + s2[k] * (Mathf.Sin(th) * rr.y);
                    ctr[i, k] = r.c + r.dir * (r.offs * capRad * 0.5f);
                }
                if (r.scale > 0.99f) { circ += Mathf.PI * (capR.x + capR.y); cn++; }
            }
            float repU = Mathf.Max(1f, Mathf.Round(circ / Mathf.Max(1, cn) / Tile));
            Grid(nu, nv, (i, j) => pos[i, j], (i, j) => ctr[i, j], (i, j) => wt(Mathf.Clamp01(rings[j].t)),
                 (i, j) => new Vector2(i / (float)nu * repU, (rings[j].t * L + rings[j].offs * 0.03f) / Tile), sub);
        }

        static void Sample(Vector3[] path, float[] cum, float L, float t, out Vector3 c, out Vector3 dir)
        {
            float s = t * L;
            int k = 1;
            while (k < path.Length - 1 && cum[k] < s) k++;
            float seg = Mathf.Max(1e-5f, cum[k] - cum[k - 1]);
            float u = Mathf.Clamp01((s - cum[k - 1]) / seg);
            c = Vector3.Lerp(path[k - 1], path[k], u);
            Vector3 da = (path[k] - path[k - 1]).normalized;
            // smooth the direction across polyline joints
            Vector3 dPrev = k > 1 ? (path[k - 1] - path[k - 2]).normalized : da;
            Vector3 dNext = k < path.Length - 1 ? (path[k + 1] - path[k]).normalized : da;
            if (u < 0.5f) dir = Vector3.Slerp(Vector3.Slerp(dPrev, da, 0.5f), da, u * 2f);
            else dir = Vector3.Slerp(da, Vector3.Slerp(da, dNext, 0.5f), (u - 0.5f) * 2f);
            dir.Normalize();
        }

        static Vector3[] Curve(params Vector3[] ctrl)
        {
            // Catmull-Rom resample for smooth curved tubes (fingers, ribbons)
            if (ctrl.Length < 3) return ctrl;
            var o = new List<Vector3>();
            for (int k = 0; k < ctrl.Length - 1; k++)
            {
                Vector3 p0 = ctrl[Mathf.Max(0, k - 1)], p1 = ctrl[k], p2 = ctrl[k + 1], p3 = ctrl[Mathf.Min(ctrl.Length - 1, k + 2)];
                for (int s = 0; s < 4; s++)
                {
                    float t = s / 4f, t2 = t * t, t3 = t2 * t;
                    o.Add(0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3));
                }
            }
            o.Add(ctrl[ctrl.Length - 1]);
            return o.ToArray();
        }

        // deformed ellipsoid
        static void Blob(Vector3 c, Vector3 radii, Func<Vector3, float> deform, int nu, int nv, BoneWeight w, int sub, Func<Vector3, BoneWeight> wfn = null)
        {
            var pos = new Vector3[nu, nv + 1];
            var dirs = new Vector3[nu, nv + 1];
            for (int j = 0; j <= nv; j++)
            {
                float lat = -90f + 180f * j / nv;
                for (int i = 0; i < nu; i++)
                {
                    float lon = i / (float)nu * 360f;
                    Vector3 d = new Vector3(Mathf.Cos(lat * Mathf.Deg2Rad) * Mathf.Sin(lon * Mathf.Deg2Rad), Mathf.Sin(lat * Mathf.Deg2Rad),
                                            Mathf.Cos(lat * Mathf.Deg2Rad) * Mathf.Cos(lon * Mathf.Deg2Rad));
                    float k = 1f + (deform != null ? deform(d) : 0f);
                    pos[i, j] = c + Vector3.Scale(d, radii) * k;
                    dirs[i, j] = d;
                }
            }
            float rep = Mathf.Max(1f, Mathf.Round(2f * Mathf.PI * Mathf.Max(radii.x, radii.z) / Tile));
            float repV = Mathf.Max(1f, Mathf.Round(Mathf.PI * radii.y / Tile));
            Grid(nu, nv + 1, (i, j) => pos[i, j], (i, j) => c, (i, j) => wfn != null ? wfn(dirs[i, j]) : w,
                 (i, j) => new Vector2(i / (float)nu * rep, j / (float)nv * repV), sub);
        }

        // torus-like band whose core follows core(u) (u in 0..1, wrapped); axial = band width direction, radial = outward
        static void Band(Func<float, Vector3> core, Func<float, Vector3> axial, Func<float, Vector3> radialOut, float halfWidth, float halfThick,
                         Func<float, BoneWeight> wt, int nu, int sub)
        {
            const int nv = 8;
            var pos = new Vector3[nu, nv]; var ctr = new Vector3[nu, nv];
            for (int i = 0; i < nu; i++)
            {
                float u = i / (float)nu;
                Vector3 c = core(u), ax = axial(u).normalized, ro = radialOut(u);
                ro = (ro - Vector3.Dot(ro, ax) * ax).normalized;
                for (int j = 0; j < nv; j++)
                {
                    float a = j / (float)nv * Mathf.PI * 2f;
                    // rounded rectangle-ish cross-section
                    float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                    float sx = Mathf.Sign(ca) * Mathf.Pow(Mathf.Abs(ca), 0.4f), sy = Mathf.Sign(sa) * Mathf.Pow(Mathf.Abs(sa), 0.4f);
                    pos[i, j] = c + ax * (sx * halfWidth) + ro * (sy * halfThick);
                    ctr[i, j] = c;
                }
            }
            // Grid wraps in its first index; here we wrap both ways: first index = around the cross-section (j), second = along (i)
            Grid(nv, nu, (j, i) => pos[i, j], (j, i) => ctr[i, j], (j, i) => wt(i / (float)nu),
                 (j, i) => new Vector2(j / (float)nv, i / (float)nu * 6f), sub, true);
        }

        static void Cone(Vector3 basePos, Vector3 tip, float r, BoneWeight w, int sub)
        {
            Tube(new[] { basePos, tip }, Mathf.Abs(Vector3.Dot((tip - basePos).normalized, Vector3.up)) > 0.9f ? Vector3.forward : Vector3.up,
                 (t, th) => Vector2.one * Mathf.Max(0.0004f, r * Mathf.Pow(1f - t, 0.8f)), t => w, 6, 3, sub, true, false);
        }

        static float Gauss(float x) => Mathf.Exp(-x * x);
        static float Smooth(float a, float b, float x) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, x));

        // =====================================================================================================
        // TORSO
        static readonly float[] TH = { 0.95f, 0.99f, 1.04f, 1.12f, 1.22f, 1.32f, 1.42f, 1.52f, 1.64f, 1.76f, 1.86f, 1.94f, 1.99f, 2.03f, 2.08f };
        static readonly float[] TRX = { 0.03f, 0.11f, 0.155f, 0.168f, 0.148f, 0.118f, 0.124f, 0.158f, 0.178f, 0.188f, 0.198f, 0.212f, 0.17f, 0.085f, 0.056f };
        static readonly float[] TRZ = { 0.03f, 0.08f, 0.108f, 0.114f, 0.098f, 0.084f, 0.088f, 0.118f, 0.134f, 0.14f, 0.13f, 0.11f, 0.085f, 0.06f, 0.05f };

        static float Key(float[] arr, float h)
        {
            if (h <= TH[0]) return arr[0];
            int n = TH.Length;
            if (h >= TH[n - 1]) return arr[n - 1];
            int k = 0; while (k < n - 2 && TH[k + 1] < h) k++;
            float t = (h - TH[k]) / (TH[k + 1] - TH[k]);
            float p0 = arr[Mathf.Max(0, k - 1)], p1 = arr[k], p2 = arr[k + 1], p3 = arr[Mathf.Min(n - 1, k + 2)];
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        static float TorsoZ(float h) => -0.025f * Mathf.Sin(Mathf.PI * Mathf.Clamp01((h - 1.0f) / 1.0f));

        /// Returns (rx*deform*cos, rz*deform*sin) offsets in x/z for angle th (th=90deg -> front +z).
        static Vector2 TorsoRadius(float h, float th)
        {
            float rx = Key(TRX, h), rz = Key(TRZ, h);
            float c = Mathf.Cos(th), s = Mathf.Sin(th);
            float front = s, back = -s, side = Mathf.Abs(c);
            float k = 1f;
            // ribs: slope down toward the front; absent along the spine
            float ribZone = Smooth(1.45f, 1.52f, h) * (1f - Smooth(1.86f, 1.93f, h));
            if (ribZone > 0f)
            {
                float q = (h - 1.48f + 0.075f * Mathf.Max(0f, front)) / 0.056f;
                float ridge = Mathf.Pow(0.5f + 0.5f * Mathf.Cos(2f * Mathf.PI * q), 3f);
                float amp = 0.075f * ribZone * (1f - Smooth(0.25f, 0.85f, back)) * (1f - 0.55f * Gauss(c / 0.18f) * Smooth(0f, 1f, front));
                k += amp * (ridge - 0.3f);
            }
            // sunken belly under the ribs
            k -= 0.2f * Mathf.Max(0f, front) * Mathf.Max(0f, front) * Gauss((h - 1.36f) / 0.08f);
            // spine bumps (vertebrae) and the groove beside them
            if (h > 1.0f && h < 2.02f)
            {
                float sp = Mathf.Pow(Mathf.Max(0f, (back - 0.93f) / 0.07f), 1.5f);
                float vert = Mathf.Pow(0.5f + 0.5f * Mathf.Cos(2f * Mathf.PI * h / 0.048f), 2f);
                k += 0.09f * sp * (0.4f + 0.6f * vert);
                k -= 0.035f * Gauss((back - 0.86f) / 0.04f);
            }
            // shoulder blades
            k += 0.13f * Gauss((back - 0.7f) / 0.13f) * Gauss((h - 1.8f) / 0.07f);
            // iliac crests
            k += 0.1f * Gauss((front - 0.8f) / 0.15f) * Gauss((h - 1.13f) / 0.035f);
            // collarbones
            k += 0.07f * Mathf.Max(0f, front) * Gauss((h - 1.95f) / 0.02f) * (1f - Gauss(c / 0.12f));
            // sternum ridge
            k += 0.025f * Gauss(c / 0.08f) * Mathf.Max(0f, front) * Smooth(1.5f, 1.6f, h) * (1f - Smooth(1.85f, 1.9f, h));
            return new Vector2(rx * k * c, rz * k * s);
        }

        static BoneWeight TorsoWeight(float h, float th)
        {
            float[] hs = { 1.12f, 1.34f, 1.58f, 1.82f, 2.04f };
            int[] bs = { Pelvis, Spine1, Spine2, Chest, Neck };
            BoneWeight w;
            if (h <= hs[0]) w = B(Pelvis);
            else if (h >= hs[4]) w = B(Neck);
            else
            {
                int k = 0; while (k < 3 && hs[k + 1] < h) k++;
                w = B(bs[k], bs[k + 1], Mathf.SmoothStep(0f, 1f, (h - hs[k]) / (hs[k + 1] - hs[k])));
            }
            // shoulders follow the upper arms a little
            float c = Mathf.Cos(th);
            float sw = 0.45f * Smooth(0.72f, 1f, Mathf.Abs(c)) * Smooth(1.84f, 1.96f, h) * (1f - Smooth(2.0f, 2.05f, h));
            if (sw > 0.01f) w = B3(w.boneIndex0, w.boneIndex1, w.weight1 * (1f - sw), c < 0f ? UpArmL : UpArmR, sw);
            // hips follow the thighs a little
            float hw = 0.35f * Smooth(0.6f, 1f, Mathf.Abs(c)) * (1f - Smooth(1.0f, 1.1f, h));
            if (hw > 0.01f) w = B3(w.boneIndex0, w.boneIndex1, w.weight1 * (1f - hw), c < 0f ? ThighL : ThighR, hw);
            return w;
        }

        static void BuildTorso()
        {
            const int nu = 40, nv = 46;
            float h0 = 0.95f, h1 = 2.08f;
            var pos = new Vector3[nu, nv]; var ctr = new Vector3[nu, nv]; var hh = new float[nv];
            for (int j = 0; j < nv; j++)
            {
                float t = j / (float)(nv - 1);
                float h = Mathf.Lerp(h0, h1, t);
                hh[j] = h;
                for (int i = 0; i < nu; i++)
                {
                    float th = i / (float)nu * Mathf.PI * 2f;
                    Vector2 r = TorsoRadius(h, th);
                    float bottom = j == 0 ? 0f : 1f; // close the bottom
                    pos[i, j] = new Vector3(r.x * bottom, h, TorsoZ(h) + r.y * bottom);
                    ctr[i, j] = new Vector3(0f, h, TorsoZ(h));
                }
            }
            Grid(nu, nv, (i, j) => pos[i, j], (i, j) => ctr[i, j], (i, j) => TorsoWeight(hh[j], i / (float)nu * Mathf.PI * 2f),
                 (i, j) => new Vector2(i / (float)nu * 4f, (hh[j] - h0) / Tile), SubSkin);
        }

        // =====================================================================================================
        // NECK + HEAD
        public static Vector3 SkullPoint(Vector3 d) => SkullCenter + Vector3.Scale(d, SkullRadii) * (1f + SkullDeform(d));

        static float SkullDeform(Vector3 d)
        {
            float k = 0f;
            // elongated back of the skull
            k += 0.28f * Mathf.Max(0f, -d.z) * Mathf.Max(0f, d.y + 0.35f);
            // temple / cheek hollows
            k -= 0.08f * Gauss((Mathf.Abs(d.x) - 0.85f) / 0.2f) * Gauss((d.y + 0.05f) / 0.3f);
            // eye sockets
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 e = new Vector3(s * 0.36f, 0.1f, 0.93f).normalized;
                float ang = Vector3.Angle(d, e) / 12f;
                k -= 0.16f * Gauss(ang);
                Vector3 brow = new Vector3(s * 0.34f, 0.33f, 0.88f).normalized;
                k += 0.05f * Gauss(Vector3.Angle(d, brow) / 10f);
                Vector3 cheek = new Vector3(s * 0.7f, -0.18f, 0.62f).normalized;
                k += 0.07f * Gauss(Vector3.Angle(d, cheek) / 14f);
            }
            // nasal pit (no nose)
            k -= 0.06f * Gauss(Vector3.Angle(d, new Vector3(0f, -0.12f, 1f).normalized) / 7f);
            // muzzle: lower face pushed forward, underside flattened for the jaw
            k += 0.22f * Mathf.Max(0f, d.z) * Smooth(0.1f, -0.45f, d.y) * (1f - Mathf.Abs(d.x));
            if (d.y < -0.55f) k -= 0.25f * (-0.55f - d.y);
            return k;
        }

        static void BuildNeckHead(bool blind)
        {
            // neck: sinewy, with tendons
            var neckPath = new[] { new Vector3(0f, 1.95f, 0.0f), new Vector3(0f, 2.08f, 0.015f), new Vector3(0f, 2.25f, 0.04f) };
            Tube(neckPath, Vector3.forward, (t, th) =>
            {
                float r = Mathf.Lerp(0.052f, 0.043f, t);
                float s = Mathf.Sin(th), c = Mathf.Cos(th);
                float tend = 0.16f * Gauss((Mathf.Abs(c) - 0.55f) / 0.18f) * Mathf.Max(0f, s);
                float throat = 0.08f * Gauss(c / 0.2f) * Mathf.Max(0f, s) * Gauss((t - 0.55f) / 0.15f);
                return new Vector2(r * (1f + tend * 0.5f), r * (0.95f + tend + throat));
            }, t => t < 0.3f ? B(Neck, Chest, 0.5f * (1f - t / 0.3f)) : t > 0.7f ? B(Neck, Head, Smooth(0.7f, 1f, t)) : B(Neck), 16, 10, SubSkin, false, false);

            // skull
            Blob(SkullCenter, SkullRadii, SkullDeform, 30, 22, B(Head), SubSkin);
            // jaw (lipless, narrow, long)
            Vector3 jc = new Vector3(0f, 2.235f, 0.1f);
            Blob(jc, new Vector3(0.055f, 0.026f, 0.07f), d =>
            {
                float k = -0.35f * Mathf.Max(0f, d.z) * Mathf.Abs(d.x);     // narrows to the chin
                k += 0.12f * Mathf.Max(0f, -d.z) * Mathf.Max(0f, -d.y);    // angle of the jaw
                return k;
            }, 18, 10, B(Jaw), SubSkin);
            // mouth interior
            Blob(new Vector3(0f, 2.255f, 0.09f), new Vector3(0.045f, 0.025f, 0.06f), null, 12, 8, B(Head), SubMouth,
                 d => d.y < 0f ? B(Head, Jaw, 0.8f) : B(Head));
            // needle teeth: upper row (head), lower row (jaw)
            for (int k = 0; k < 13; k++)
            {
                float a = Mathf.Lerp(-72f, 72f, k / 12f) * Mathf.Deg2Rad;
                float len = Mathf.Lerp(0.045f, 0.028f, Mathf.Abs(a) / 1.26f) * (k % 2 == 0 ? 1f : 0.75f);
                Vector3 bu = new Vector3(Mathf.Sin(a) * 0.05f, 2.275f, 0.1f + Mathf.Cos(a) * 0.062f);
                Vector3 tu = new Vector3(Mathf.Sin(a) * 0.056f, 2.275f - len, 0.1f + Mathf.Cos(a) * 0.071f);
                Cone(bu, tu, 0.0055f, B(Head), SubTeeth);
                Vector3 bl = new Vector3(Mathf.Sin(a) * 0.047f, 2.245f, 0.1f + Mathf.Cos(a) * 0.06f);
                Cone(bl, bl + new Vector3(Mathf.Sin(a) * 0.004f, len * 0.7f, Mathf.Cos(a) * 0.006f), 0.005f, B(Jaw), SubTeeth);
            }
            if (blind)
            {
                // torn blindfold over the eye sockets + a loose tail at the back of the head
                Band(u =>
                {
                    float lon = u * Mathf.PI * 2f, lat = 0.12f;
                    Vector3 d = new Vector3(Mathf.Sin(lon) * Mathf.Cos(lat), Mathf.Sin(lat), Mathf.Cos(lon) * Mathf.Cos(lat));
                    Vector3 p = SkullPoint(d);
                    // bridge the eye sockets instead of following them in
                    float front = Mathf.Max(0f, d.z);
                    return p + (p - SkullCenter).normalized * (0.008f + 0.02f * front * front);
                }, u => new Vector3(0f, 1f, -0.12f), u =>
                {
                    float lon = u * Mathf.PI * 2f;
                    return new Vector3(Mathf.Sin(lon), 0f, Mathf.Cos(lon));
                }, 0.026f, 0.004f, u => B(Head), 36, SubStrap);
                Vector3 knot = SkullPoint(new Vector3(0f, 0.1f, -1f).normalized) + new Vector3(0f, 0f, -0.01f);
                Tube(Curve(knot, knot + new Vector3(0.02f, -0.08f, -0.02f), knot + new Vector3(0.03f, -0.2f, -0.015f)), Vector3.back,
                     (t, th) => new Vector2(0.018f * (1f - 0.3f * t), 0.003f), t => B(Head), 8, 8, SubStrap);
            }
        }

        // =====================================================================================================
        // ARMS (overlong, bony; elbows/knuckles knobby; long hooked fingers with claws)
        static void BuildArm(int s)
        {
            int up = s < 0 ? UpArmL : UpArmR, fore = s < 0 ? ForeL : ForeR, hand = s < 0 ? HandL : HandR;
            Vector3 sh = Bind[up], el = Bind[fore], wr = Bind[hand];
            // shoulder ball
            Blob(sh + new Vector3(-s * 0.01f, 0.0f, 0f), new Vector3(0.062f, 0.058f, 0.06f), null, 14, 10, B(up, Chest, 0.35f), SubSkin);
            // upper arm
            Tube(new[] { sh + new Vector3(0f, 0.02f, 0f), el }, Vector3.forward, (t, th) =>
            {
                float r = Mathf.Lerp(0.05f, 0.034f, t) * (1f - 0.12f * Mathf.Sin(Mathf.PI * t)) + 0.014f * Gauss((t - 1f) / 0.12f);
                float tendon = 0.1f * Gauss((Mathf.Sin(th) - 0.9f) / 0.2f) * Gauss((t - 0.35f) / 0.25f);
                return new Vector2(r, r * (0.9f + tendon));
            }, t => Seg(Chest, up, fore, t, 0.12f), 12, 10, SubSkin);
            // forearm (olecranon knob at the back of the elbow)
            Tube(new[] { el, wr }, Vector3.forward, (t, th) =>
            {
                float r = Mathf.Lerp(0.04f, 0.025f, t) * (1f - 0.1f * Mathf.Sin(Mathf.PI * t));
                float olec = 0.5f * Gauss(t / 0.08f) * Mathf.Max(0f, -Mathf.Sin(th));
                float wristKnob = 0.25f * Gauss((t - 0.97f) / 0.06f) * Mathf.Abs(Mathf.Cos(th));
                return new Vector2(r * (1f + wristKnob), r * (0.85f + olec));
            }, t => Seg(up, fore, hand, t, 0.14f), 12, 12, SubSkin);
            // palm: hangs down, width along x, back of the hand = +z
            Vector3 palmEnd = wr + new Vector3(0f, -0.11f, 0.006f);
            Tube(new[] { wr + new Vector3(0f, 0.01f, 0f), palmEnd }, Vector3.forward, (t, th) =>
            {
                float wdt = Mathf.Lerp(0.03f, 0.044f, Mathf.Sqrt(t));
                float knuck = 0.15f * Mathf.Max(0f, Mathf.Sin(th)) * Gauss((t - 0.95f) / 0.1f);
                return new Vector2(wdt, 0.014f * (1f + knuck + 0.4f * Mathf.Max(0f, Mathf.Sin(th))));
            }, t => t < 0.25f ? B(hand, fore, 0.5f * (1f - t / 0.25f)) : B(hand), 12, 6, SubSkin);
            // four long fingers curling toward the palm (-z), claws at the tips
            for (int f = 0; f < 4; f++)
            {
                float fx = Mathf.Lerp(-0.03f, 0.03f, f / 3f) * -s; // f=0 lateral
                float len = f == 0 ? 0.85f : f == 3 ? 0.8f : 1f;
                Vector3 k0 = palmEnd + new Vector3(fx, 0.005f, 0f);
                Vector3 k1 = k0 + new Vector3(fx * 0.4f, -0.075f * len, -0.004f);
                Vector3 k2 = k1 + new Vector3(fx * 0.25f, -0.058f * len, -0.022f);
                Vector3 k3 = k2 + new Vector3(fx * 0.1f, -0.035f * len, -0.034f);
                var path = Curve(k0, k1, k2, k3);
                Tube(path, Vector3.forward, (t, th) =>
                {
                    float r = Mathf.Lerp(0.0115f, 0.0068f, t) * (1f + 0.22f * Gauss((t - 0.43f) / 0.07f) + 0.18f * Gauss((t - 0.78f) / 0.06f));
                    return new Vector2(r, r * 0.9f);
                }, t => B(hand), 8, 12, SubSkin);
                Vector3 dir = (k3 - k2).normalized;
                Cone(k3 - dir * 0.004f, k3 + dir * 0.034f + new Vector3(0f, -0.006f, 0f), 0.0065f, B(hand), SubTeeth);
            }
            // thumb (medial)
            Vector3 t0 = wr + new Vector3(s * 0.026f, -0.04f, -0.008f);
            var tp = Curve(t0, t0 + new Vector3(s * 0.022f, -0.045f, -0.016f), t0 + new Vector3(s * 0.026f, -0.09f, -0.036f));
            Tube(tp, Vector3.forward, (t, th) => Vector2.one * Mathf.Lerp(0.012f, 0.007f, t), t => B(hand), 8, 8, SubSkin);
            Vector3 td = (tp[tp.Length - 1] - tp[tp.Length - 2]).normalized;
            Cone(tp[tp.Length - 1] - td * 0.003f, tp[tp.Length - 1] + td * 0.026f, 0.006f, B(hand), SubTeeth);
        }

        // =====================================================================================================
        // LEGS
        static void BuildLeg(int s)
        {
            int th_ = s < 0 ? ThighL : ThighR, sh_ = s < 0 ? ShinL : ShinR, ft = s < 0 ? FootL : FootR;
            Vector3 hip = Bind[th_], knee = Bind[sh_], ank = Bind[ft];
            Tube(new[] { hip + new Vector3(-s * 0.01f, 0.05f, 0f), knee }, Vector3.forward, (t, a) =>
            {
                float r = Mathf.Lerp(0.072f, 0.044f, t) * (1f - 0.1f * Mathf.Sin(Mathf.PI * t)) + 0.012f * Gauss((t - 1f) / 0.1f);
                return new Vector2(r * 0.95f, r);
            }, t => Seg(Pelvis, th_, sh_, t, 0.15f), 14, 12, SubSkin);
            Tube(new[] { knee, ank }, Vector3.forward, (t, a) =>
            {
                float r = Mathf.Lerp(0.048f, 0.026f, t) * (1f - 0.08f * Mathf.Sin(Mathf.PI * t));
                float patella = 0.35f * Gauss(t / 0.09f) * Mathf.Max(0f, Mathf.Sin(a));
                float shinBone = 0.12f * Gauss((Mathf.Sin(a) - 1f) / 0.25f);
                float calf = 0.18f * Mathf.Max(0f, -Mathf.Sin(a)) * Gauss((t - 0.28f) / 0.15f);
                float ankleKnob = 0.35f * Gauss((t - 0.97f) / 0.05f) * Mathf.Abs(Mathf.Cos(a));
                return new Vector2(r * (1f + ankleKnob), r * (1f + patella + shinBone + calf));
            }, t => Seg(th_, sh_, ft, t, 0.14f), 12, 12, SubSkin);
            // long bony foot, heel to ball
            Vector3 heel = ank + new Vector3(0f, -0.035f, -0.05f), ball = ank + new Vector3(0f, -0.055f, 0.15f);
            Tube(Curve(heel, ank + new Vector3(0f, -0.02f, 0.05f), ball), Vector3.up, (t, a) =>
            {
                float wdt = Mathf.Lerp(0.03f, 0.042f, t);
                float hgt = Mathf.Lerp(0.032f, 0.016f, t) * (1f + 0.3f * Mathf.Max(0f, Mathf.Sin(a)) * Gauss((t - 0.4f) / 0.3f));
                return new Vector2(wdt, hgt);
            }, t => t < 0.35f ? B(ft, sh_, 0.25f * (1f - t / 0.35f)) : B(ft), 12, 10, SubSkin);
            for (int f = 0; f < 4; f++)
            {
                float fx = Mathf.Lerp(-0.028f, 0.028f, f / 3f);
                float len = f == 0 || f == 3 ? 0.8f : 1f;
                Vector3 k0 = ball + new Vector3(fx, 0f, -0.005f);
                Vector3 k1 = k0 + new Vector3(fx * 0.3f, 0.004f, 0.05f * len);
                Vector3 k2 = k1 + new Vector3(fx * 0.2f, -0.016f, 0.035f * len);
                var path = Curve(k0, k1, k2);
                Tube(path, Vector3.up, (t, a) => Vector2.one * Mathf.Lerp(0.011f, 0.0065f, t) * (1f + 0.2f * Gauss((t - 0.55f) / 0.1f)), t => B(ft), 8, 8, SubSkin);
                Vector3 dir = (k2 - k1).normalized;
                Cone(k2 - dir * 0.003f, k2 + dir * 0.026f + new Vector3(0f, -0.01f, 0f), 0.006f, B(ft), SubTeeth);
            }
        }

        // =====================================================================================================
        // RESTRAINTS (torn lab straps)
        static void LimbCuff(Vector3 a, Vector3 b, float t, float limbR, float width, float thick, int bone)
        {
            Vector3 dir = (b - a).normalized, c = Vector3.Lerp(a, b, t);
            Vector3 s1 = Vector3.Cross(dir, Vector3.forward).normalized; if (s1.sqrMagnitude < 0.01f) s1 = Vector3.right;
            Vector3 s2 = Vector3.Cross(s1, dir).normalized;
            Band(u => c + (s1 * Mathf.Cos(u * Mathf.PI * 2f) + s2 * Mathf.Sin(u * Mathf.PI * 2f)) * (limbR + thick + 0.002f),
                 u => dir, u => s1 * Mathf.Cos(u * Mathf.PI * 2f) + s2 * Mathf.Sin(u * Mathf.PI * 2f), width, thick, u => B(bone), 20, SubStrap);
            // buckle block
            Vector3 bp = c + s2 * (limbR + thick * 2f + 0.004f);
            Blob(bp, new Vector3(0.014f, 0.016f, 0.006f), null, 6, 4, B(bone), SubTeeth);
        }

        static void TorsoBelt(float h, float width, float thick)
        {
            Band(u =>
            {
                float th = u * Mathf.PI * 2f;
                Vector2 r = TorsoRadius(h, th);
                Vector2 rn = r.normalized;
                // bridge over the rib grooves: use a slightly inflated smooth ellipse
                float rx = Key(TRX, h) * 1.03f, rz = Key(TRZ, h) * 1.05f;
                Vector2 smooth = new Vector2(Mathf.Cos(th) * rx, Mathf.Sin(th) * rz);
                Vector2 use = smooth.magnitude > r.magnitude ? smooth : r;
                return new Vector3(use.x + rn.x * (thick + 0.002f), h, TorsoZ(h) + use.y + rn.y * (thick + 0.002f));
            }, u => Vector3.up, u => new Vector3(Mathf.Cos(u * Mathf.PI * 2f), 0f, Mathf.Sin(u * Mathf.PI * 2f)), width, thick,
            u => TorsoWeight(h, u * Mathf.PI * 2f), 40, SubStrap);
        }

        static void BuildStraps(bool blind)
        {
            // wrist cuffs (both), left upper arm, ankle cuffs, chest + waist belts, neck collar
            LimbCuff(Bind[ForeL], Bind[HandL], 0.88f, 0.027f, 0.022f, 0.005f, ForeL);
            LimbCuff(Bind[ForeR], Bind[HandR], 0.88f, 0.027f, 0.022f, 0.005f, ForeR);
            LimbCuff(Bind[UpArmL], Bind[ForeL], 0.42f, 0.042f, 0.02f, 0.005f, UpArmL);
            LimbCuff(Bind[ShinL], Bind[FootL], 0.86f, 0.03f, 0.024f, 0.006f, ShinL);
            LimbCuff(Bind[ShinR], Bind[FootR], 0.86f, 0.03f, 0.024f, 0.006f, ShinR);
            TorsoBelt(1.70f, 0.028f, 0.005f);
            TorsoBelt(1.29f, 0.024f, 0.005f);
            // collar
            Band(u => new Vector3(Mathf.Cos(u * Mathf.PI * 2f) * 0.066f, 2.07f, 0.015f + Mathf.Sin(u * Mathf.PI * 2f) * 0.066f),
                 u => new Vector3(0f, 1f, 0.08f), u => new Vector3(Mathf.Cos(u * Mathf.PI * 2f), 0f, Mathf.Sin(u * Mathf.PI * 2f)),
                 0.03f, 0.008f, u => B(Neck), 24, SubStrap);
            // dangling torn ends (swing on their own bones)
            Vector3 a = Bind[StrapA];
            Tube(Curve(a, a + new Vector3(0.004f, -StrapALen * 0.5f, 0.006f), a + new Vector3(-0.006f, -StrapALen, 0.002f)), Vector3.forward,
                 (t, th) => new Vector2(0.011f * (1f - 0.35f * t) * (t > 0.85f ? 0.7f : 1f), 0.0025f),
                 t => t < 0.08f ? B(StrapA, ForeL, 0.6f * (1f - t / 0.08f)) : B(StrapA), 8, 14, SubStrap);
            Vector3 bb = Bind[StrapB];
            Tube(Curve(bb, bb + new Vector3(-0.01f, -StrapBLen * 0.5f, 0.01f), bb + new Vector3(0.004f, -StrapBLen, 0.004f)), Vector3.forward,
                 (t, th) => new Vector2(0.013f * (1f - 0.3f * t), 0.003f),
                 t => t < 0.08f ? B(StrapB, Chest, 0.6f * (1f - t / 0.08f)) : B(StrapB), 8, 12, SubStrap);
            // a broken chain link hanging from the collar
            Vector3 cl = new Vector3(0.02f, 2.055f, 0.085f);
            Band(u => cl + new Vector3(0f, -0.016f + Mathf.Cos(u * Mathf.PI * 2f) * 0.016f, Mathf.Sin(u * Mathf.PI * 2f) * 0.009f),
                 u => Vector3.right, u => new Vector3(0f, Mathf.Cos(u * Mathf.PI * 2f), Mathf.Sin(u * Mathf.PI * 2f)), 0.003f, 0.003f, u => B(Neck), 12, SubTeeth);
        }

        static void BuildImplant()
        {
            Vector3 p = ImplantBind;
            // glowing lens (emissive) inside a ring set into the sternum
            Blob(p + new Vector3(0f, 0f, 0.004f), new Vector3(0.026f, 0.026f, 0.012f), null, 14, 8, B(Chest), SubImplant);
            Band(u => p + new Vector3(Mathf.Cos(u * Mathf.PI * 2f) * 0.03f, Mathf.Sin(u * Mathf.PI * 2f) * 0.03f, 0.002f),
                 u => Vector3.forward, u => new Vector3(Mathf.Cos(u * Mathf.PI * 2f), Mathf.Sin(u * Mathf.PI * 2f), 0f), 0.007f, 0.006f,
                 u => B(Chest), 20, SubTeeth);
            // two short cables burrowing into the skin
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 c0 = p + new Vector3(s * 0.03f, -0.01f, 0.004f);
                Tube(Curve(c0, c0 + new Vector3(s * 0.03f, -0.02f, 0.006f), c0 + new Vector3(s * 0.06f, -0.06f, -0.012f)), Vector3.forward,
                     (t, th) => Vector2.one * 0.004f, t => B(Chest), 6, 8, SubStrap);
            }
        }
    }
}
