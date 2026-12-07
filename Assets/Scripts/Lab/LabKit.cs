// OWNER: Lab agent. Runtime helpers for the lab: material/prefab loading with fallbacks, meter-UV mesh builder,
// cable tubes, torus, 5x7 pixel font for signs.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DarkRoad
{
    public static class LabKit
    {
        // Front of Poly Haven props (after import) points along +Z in prefab space. Flip here if a build shows them backwards.
        public static float PropYawFix = 0f;

        static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();
        static readonly Dictionary<string, GameObject> prefabs = new Dictionary<string, GameObject>();

        /// Resources/Lab/Materials/<name>, else a plain HDRP/Lit of the fallback color.
        public static Material Mat(string name, Color fallback, float smooth = 0.3f)
        {
            if (mats.TryGetValue(name, out var m) && m) return m;
            m = Resources.Load<Material>("Lab/Materials/" + name);
            if (m == null) m = Mats.Lit(fallback, smooth);
            mats[name] = m;
            return m;
        }

        public static Material Emis(string name, Color c, float intensity)
        {
            if (mats.TryGetValue(name, out var m) && m) return m;
            m = Resources.Load<Material>("Lab/Materials/" + name);
            if (m == null) m = Mats.Emissive(c, intensity);
            mats[name] = m;
            return m;
        }

        public static GameObject Prefab(string id)
        {
            if (prefabs.TryGetValue(id, out var p)) return p;
            p = Resources.Load<GameObject>("Lab/" + id);
            prefabs[id] = p;
            return p;
        }

        public static bool Has(string id) => Prefab(id) != null;

        /// Spawns prop `id` (pivot bottom-center, front +Z) at pos with yaw. Missing prefab -> box of fallbackSize.
        /// collider: adds a BoxCollider fitted to the renderers. scale: uniform scale.
        public static GameObject Prop(string id, Transform parent, Vector3 pos, float yaw, Vector3 fallbackSize, Color fallbackColor,
                                      bool collider = false, float scale = 1f)
        {
            var pf = Prefab(id);
            GameObject g;
            if (pf != null)
            {
                g = Object.Instantiate(pf, parent);
                g.name = id;
                g.transform.localScale = Vector3.one * scale;
                g.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw + PropYawFix, 0f));
                if (collider)
                {
                    var bc = g.AddComponent<BoxCollider>();
                    var lb = LocalBounds(g);
                    bc.center = lb.center; bc.size = lb.size;
                }
            }
            else
            {
                g = GameObject.CreatePrimitive(PrimitiveType.Cube);
                g.name = id + "_fallback";
                g.transform.SetParent(parent, false);
                var s = fallbackSize * scale;
                g.transform.localScale = s;
                g.transform.SetPositionAndRotation(pos + Quaternion.Euler(0f, yaw, 0f) * new Vector3(0f, s.y * 0.5f, 0f), Quaternion.Euler(0f, yaw, 0f));
                g.GetComponent<Renderer>().sharedMaterial = Mats.Lit(fallbackColor, 0.3f);
                if (!collider) Object.Destroy(g.GetComponent<Collider>());
            }
            return g;
        }

        /// Bounds of all renderers in the object's local space (assumes uniform scale on the root).
        public static Bounds LocalBounds(GameObject g)
        {
            var t = g.transform;
            var rs = g.GetComponentsInChildren<MeshFilter>();
            bool any = false; Bounds b = new Bounds();
            foreach (var mf in rs)
            {
                if (mf.sharedMesh == null) continue;
                var mb = mf.sharedMesh.bounds;
                var m = t.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                for (int k = 0; k < 8; k++)
                {
                    var c = mb.center + Vector3.Scale(mb.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1));
                    var p = m.MultiplyPoint3x4(c);
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
                }
            }
            return b;
        }

        /// Wall-mounted prop: back against the wall face at `wallPoint` (y = bottom of the prop), front along `normal`.
        public static GameObject WallProp(string id, Transform parent, Vector3 wallPoint, Vector3 normal, Vector3 fallbackSize, Color fallbackColor, float scale = 1f)
        {
            float yaw = Quaternion.LookRotation(normal).eulerAngles.y;
            var g = Prop(id, parent, wallPoint, yaw, fallbackSize, fallbackColor, false, scale);
            float depth;
            if (Has(id)) { var lb = LocalBounds(g); depth = lb.size.z * scale; g.transform.position += normal * (-(lb.min.z) * scale + 0.01f); return g; }
            depth = fallbackSize.z * scale;
            g.transform.position += normal * (depth * 0.5f + 0.01f);
            return g;
        }

        public static void NoShadows(GameObject g)
        {
            foreach (var r in g.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
        }

        public static void SwapMaterial(GameObject g, Material from, Material to)
        {
            if (from == null || to == null) return;
            foreach (var r in g.GetComponentsInChildren<Renderer>())
            {
                var ms = r.sharedMaterials; bool ch = false;
                for (int i = 0; i < ms.Length; i++) if (ms[i] == from) { ms[i] = to; ch = true; }
                if (ch) r.sharedMaterials = ms;
            }
        }

        public static GameObject MeshObject(string name, Transform parent, Mesh mesh, Material[] materials, bool shadows = true)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.AddComponent<MeshRenderer>();
            r.sharedMaterials = materials;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return g;
        }

        public static GameObject Collider(string name, Transform parent, Vector3 center, Vector3 size)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            g.transform.position = center;
            var bc = g.AddComponent<BoxCollider>();
            bc.size = size;
            return g;
        }

        // ------------------------------------------------------------------ mesh builder (meter UVs)
        public class MeshBuild
        {
            readonly List<Vector3> v = new List<Vector3>();
            readonly List<Vector3> n = new List<Vector3>();
            readonly List<Vector2> uv = new List<Vector2>();
            readonly List<int>[] tris;
            public MeshBuild(int submeshes) { tris = new List<int>[submeshes]; for (int i = 0; i < submeshes; i++) tris[i] = new List<int>(); }
            public int VertexCount => v.Count;

            /// Rectangle facing `normal`, centered at c, with world `up` direction; w along right (= normal x up), h along up.
            /// UVs are world meters along right/up (+ uvOffset), so tiling matches everywhere.
            public void Rect(int sub, Vector3 c, Vector3 normal, Vector3 up, float w, float h, Vector2 uvOffset = default, bool worldUV = true)
            {
                Vector3 r = Vector3.Cross(normal, up).normalized;
                Vector3 hw = r * (w * 0.5f), hh = up * (h * 0.5f);
                Vector3 p0 = c - hw - hh, p1 = c + hw - hh, p2 = c + hw + hh, p3 = c - hw + hh;
                int b = v.Count;
                v.Add(p0); v.Add(p1); v.Add(p2); v.Add(p3);
                for (int k = 0; k < 4; k++) n.Add(normal);
                if (worldUV)
                {
                    uv.Add(new Vector2(Vector3.Dot(p0, r), Vector3.Dot(p0, up)) + uvOffset);
                    uv.Add(new Vector2(Vector3.Dot(p1, r), Vector3.Dot(p1, up)) + uvOffset);
                    uv.Add(new Vector2(Vector3.Dot(p2, r), Vector3.Dot(p2, up)) + uvOffset);
                    uv.Add(new Vector2(Vector3.Dot(p3, r), Vector3.Dot(p3, up)) + uvOffset);
                }
                else { uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(1, 0)); uv.Add(new Vector2(1, 1)); uv.Add(new Vector2(0, 1)); }
                var t = tris[sub];
                t.Add(b); t.Add(b + 3); t.Add(b + 2);
                t.Add(b); t.Add(b + 2); t.Add(b + 1);
            }

            /// Axis-aligned box (all 6 faces unless skipBottom/skipTop), meter UVs.
            public void Box(int sub, Vector3 center, Vector3 size, bool skipBottom = true, bool skipTop = false)
            {
                Vector3 h = size * 0.5f;
                Rect(sub, center + new Vector3(0, 0, -h.z), Vector3.back, Vector3.up, size.x, size.y);
                Rect(sub, center + new Vector3(0, 0, h.z), Vector3.forward, Vector3.up, size.x, size.y);
                Rect(sub, center + new Vector3(-h.x, 0, 0), Vector3.left, Vector3.up, size.z, size.y);
                Rect(sub, center + new Vector3(h.x, 0, 0), Vector3.right, Vector3.up, size.z, size.y);
                if (!skipTop) Rect(sub, center + new Vector3(0, h.y, 0), Vector3.up, Vector3.forward, size.x, size.z);
                if (!skipBottom) Rect(sub, center + new Vector3(0, -h.y, 0), Vector3.down, Vector3.forward, size.x, size.z);
            }

            /// Rotated box (yaw degrees) without meter-UV continuity (local meter UVs).
            public void BoxRot(int sub, Vector3 center, Vector3 size, Quaternion rot)
            {
                Vector3 h = size * 0.5f;
                Vector3 X = rot * Vector3.right, Y = rot * Vector3.up, Z = rot * Vector3.forward;
                Rect(sub, center - Z * h.z, -Z, Y, size.x, size.y);
                Rect(sub, center + Z * h.z, Z, Y, size.x, size.y);
                Rect(sub, center - X * h.x, -X, Y, size.z, size.y);
                Rect(sub, center + X * h.x, X, Y, size.z, size.y);
                Rect(sub, center + Y * h.y, Y, Z, size.x, size.z);
                Rect(sub, center - Y * h.y, -Y, Z, size.x, size.z);
            }

            public void Tri(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 normal)
            {
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(c);
                n.Add(normal); n.Add(normal); n.Add(normal);
                uv.Add(new Vector2(a.x, a.z)); uv.Add(new Vector2(b.x, b.z)); uv.Add(new Vector2(c.x, c.z));
                tris[sub].Add(i); tris[sub].Add(i + 1); tris[sub].Add(i + 2);
            }

            public void Raw(int sub, List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> idx)
            {
                int b = v.Count;
                v.AddRange(verts); n.AddRange(norms); uv.AddRange(uvs);
                foreach (var i in idx) tris[sub].Add(b + i);
            }

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name };
                if (v.Count > 65000) m.indexFormat = IndexFormat.UInt32;
                m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv);
                m.subMeshCount = tris.Length;
                for (int i = 0; i < tris.Length; i++) m.SetTriangles(tris[i], i, false);
                m.RecalculateBounds();
                if (v.Count > 0) m.RecalculateTangents();
                return m;
            }
        }

        // ------------------------------------------------------------------ tubes (cables / pipes) and torus
        /// Tube along a polyline with radius r and `sides` segments (meter UVs along length).
        public static void Tube(MeshBuild mb, int sub, IList<Vector3> path, float r, int sides = 8)
        {
            var verts = new List<Vector3>(); var norms = new List<Vector3>(); var uvs = new List<Vector2>(); var idx = new List<int>();
            float along = 0f;
            Vector3 prevN = Vector3.zero;
            for (int i = 0; i < path.Count; i++)
            {
                Vector3 t = i == 0 ? path[1] - path[0] : i == path.Count - 1 ? path[i] - path[i - 1] : path[i + 1] - path[i - 1];
                t.Normalize();
                Vector3 nrm = i == 0 ? Vector3.Cross(t, Mathf.Abs(t.y) > 0.9f ? Vector3.right : Vector3.up).normalized
                                     : Vector3.ProjectOnPlane(prevN, t).normalized;
                if (nrm.sqrMagnitude < 0.01f) nrm = Vector3.Cross(t, Vector3.right).normalized;
                prevN = nrm;
                Vector3 bin = Vector3.Cross(t, nrm);
                if (i > 0) along += Vector3.Distance(path[i], path[i - 1]);
                for (int s = 0; s <= sides; s++)
                {
                    float a = s / (float)sides * Mathf.PI * 2f;
                    Vector3 d = nrm * Mathf.Cos(a) + bin * Mathf.Sin(a);
                    verts.Add(path[i] + d * r); norms.Add(d); uvs.Add(new Vector2(s / (float)sides * 2f * Mathf.PI * r, along));
                }
            }
            int ring = sides + 1;
            for (int i = 0; i < path.Count - 1; i++)
                for (int s = 0; s < sides; s++)
                {
                    int a = i * ring + s, b = a + 1, c = a + ring, d = c + 1;
                    idx.Add(a); idx.Add(b); idx.Add(c);
                    idx.Add(b); idx.Add(d); idx.Add(c);
                }
            mb.Raw(sub, verts, norms, uvs, idx);
        }

        /// Sagging cable between a and b (catenary-ish parabola), `sag` meters down at the middle.
        public static List<Vector3> SagPath(Vector3 a, Vector3 b, float sag, int segs = 16)
        {
            var l = new List<Vector3>(segs + 1);
            for (int i = 0; i <= segs; i++)
            {
                float t = i / (float)segs;
                l.Add(Vector3.Lerp(a, b, t) + Vector3.down * (4f * sag * t * (1f - t)));
            }
            return l;
        }

        /// Cubic bezier path.
        public static List<Vector3> Bezier(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, int segs = 16)
        {
            var l = new List<Vector3>(segs + 1);
            for (int i = 0; i <= segs; i++)
            {
                float t = i / (float)segs, u = 1f - t;
                l.Add(u * u * u * p0 + 3f * u * u * t * p1 + 3f * u * t * t * p2 + t * t * t * p3);
            }
            return l;
        }

        /// Torus in the local XZ plane (axis = +Y) around `center`.
        public static void Torus(MeshBuild mb, int sub, Vector3 center, Quaternion rot, float R, float r, int seg = 24, int sides = 8)
        {
            var verts = new List<Vector3>(); var norms = new List<Vector3>(); var uvs = new List<Vector2>(); var idx = new List<int>();
            for (int i = 0; i <= seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2f;
                Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                for (int s = 0; s <= sides; s++)
                {
                    float b = s / (float)sides * Mathf.PI * 2f;
                    Vector3 nn = dir * Mathf.Cos(b) + Vector3.up * Mathf.Sin(b);
                    verts.Add(center + rot * (dir * R + nn * r)); norms.Add(rot * nn); uvs.Add(new Vector2(i / (float)seg * 2f * Mathf.PI * R, s / (float)sides * 2f * Mathf.PI * r));
                }
            }
            int ring = sides + 1;
            for (int i = 0; i < seg; i++)
                for (int s = 0; s < sides; s++)
                {
                    int a = i * ring + s, b = a + 1, c = a + ring, d = c + 1;
                    idx.Add(a); idx.Add(b); idx.Add(c);
                    idx.Add(b); idx.Add(d); idx.Add(c);
                }
            mb.Raw(sub, verts, norms, uvs, idx);
        }

        /// Closed cylinder along local Y (center, rotation), radius r, height h.
        public static void Cylinder(MeshBuild mb, int sub, Vector3 center, Quaternion rot, float r, float h, int sides = 12)
        {
            var verts = new List<Vector3>(); var norms = new List<Vector3>(); var uvs = new List<Vector2>(); var idx = new List<int>();
            Vector3 up = rot * Vector3.up;
            for (int s = 0; s <= sides; s++)
            {
                float a = s / (float)sides * Mathf.PI * 2f;
                Vector3 d = rot * new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                verts.Add(center + d * r - up * h * 0.5f); norms.Add(d); uvs.Add(new Vector2(a * r, 0));
                verts.Add(center + d * r + up * h * 0.5f); norms.Add(d); uvs.Add(new Vector2(a * r, h));
            }
            for (int s = 0; s < sides; s++)
            {
                int a = s * 2;
                idx.Add(a); idx.Add(a + 1); idx.Add(a + 2);
                idx.Add(a + 1); idx.Add(a + 3); idx.Add(a + 2);
            }
            // caps
            for (int cap = 0; cap < 2; cap++)
            {
                Vector3 cn = cap == 0 ? -up : up;
                int c0 = verts.Count;
                verts.Add(center + cn * h * 0.5f); norms.Add(cn); uvs.Add(Vector2.zero);
                for (int s = 0; s <= sides; s++)
                {
                    float a = s / (float)sides * Mathf.PI * 2f;
                    Vector3 d = rot * new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    verts.Add(center + d * r + cn * h * 0.5f); norms.Add(cn); uvs.Add(new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r));
                }
                for (int s = 0; s < sides; s++)
                {
                    if (cap == 1) { idx.Add(c0); idx.Add(c0 + 2 + s); idx.Add(c0 + 1 + s); }
                    else { idx.Add(c0); idx.Add(c0 + 1 + s); idx.Add(c0 + 2 + s); }
                }
            }
            mb.Raw(sub, verts, norms, uvs, idx);
        }

        // ------------------------------------------------------------------ 5x7 pixel font
        static Dictionary<char, string[]> font;
        static void InitFont()
        {
            if (font != null) return;
            font = new Dictionary<char, string[]>
            {
                {'A', new[]{"01110","10001","10001","11111","10001","10001","10001"}},
                {'B', new[]{"11110","10001","10001","11110","10001","10001","11110"}},
                {'C', new[]{"01110","10001","10000","10000","10000","10001","01110"}},
                {'D', new[]{"11110","10001","10001","10001","10001","10001","11110"}},
                {'E', new[]{"11111","10000","10000","11110","10000","10000","11111"}},
                {'F', new[]{"11111","10000","10000","11110","10000","10000","10000"}},
                {'G', new[]{"01110","10001","10000","10111","10001","10001","01111"}},
                {'H', new[]{"10001","10001","10001","11111","10001","10001","10001"}},
                {'I', new[]{"01110","00100","00100","00100","00100","00100","01110"}},
                {'J', new[]{"00111","00010","00010","00010","00010","10010","01100"}},
                {'K', new[]{"10001","10010","10100","11000","10100","10010","10001"}},
                {'L', new[]{"10000","10000","10000","10000","10000","10000","11111"}},
                {'M', new[]{"10001","11011","10101","10101","10001","10001","10001"}},
                {'N', new[]{"10001","10001","11001","10101","10011","10001","10001"}},
                {'O', new[]{"01110","10001","10001","10001","10001","10001","01110"}},
                {'P', new[]{"11110","10001","10001","11110","10000","10000","10000"}},
                {'Q', new[]{"01110","10001","10001","10001","10101","10010","01101"}},
                {'R', new[]{"11110","10001","10001","11110","10100","10010","10001"}},
                {'S', new[]{"01111","10000","10000","01110","00001","00001","11110"}},
                {'T', new[]{"11111","00100","00100","00100","00100","00100","00100"}},
                {'U', new[]{"10001","10001","10001","10001","10001","10001","01110"}},
                {'V', new[]{"10001","10001","10001","10001","10001","01010","00100"}},
                {'W', new[]{"10001","10001","10001","10101","10101","10101","01010"}},
                {'X', new[]{"10001","10001","01010","00100","01010","10001","10001"}},
                {'Y', new[]{"10001","10001","01010","00100","00100","00100","00100"}},
                {'Z', new[]{"11111","00001","00010","00100","01000","10000","11111"}},
                {'0', new[]{"01110","10001","10011","10101","11001","10001","01110"}},
                {'1', new[]{"00100","01100","00100","00100","00100","00100","01110"}},
                {'2', new[]{"01110","10001","00001","00010","00100","01000","11111"}},
                {'3', new[]{"11110","00001","00001","01110","00001","00001","11110"}},
                {'4', new[]{"00010","00110","01010","10010","11111","00010","00010"}},
                {'5', new[]{"11111","10000","11110","00001","00001","10001","01110"}},
                {'6', new[]{"00110","01000","10000","11110","10001","10001","01110"}},
                {'7', new[]{"11111","00001","00010","00100","01000","01000","01000"}},
                {'8', new[]{"01110","10001","10001","01110","10001","10001","01110"}},
                {'9', new[]{"01110","10001","10001","01111","00001","00010","01100"}},
                {'-', new[]{"00000","00000","00000","11111","00000","00000","00000"}},
                {'.', new[]{"00000","00000","00000","00000","00000","01100","01100"}},
                {'!', new[]{"00100","00100","00100","00100","00100","00000","00100"}},
                {'>', new[]{"01000","00100","00010","00001","00010","00100","01000"}},
                {'<', new[]{"00010","00100","01000","10000","01000","00100","00010"}},
            };
        }

        /// Text width in meters for pixel size px (5 px glyph + 1 px gap).
        public static float TextWidth(string s, float px) => s.Length * 6f * px - px;

        /// Adds raised pixel blocks for `s` into mb. Text is centered at `center`, reads along `right`, faces `normal`.
        /// Returns the char-index -> (start vertex) map is not needed; use AddChar for per-letter objects.
        public static void AddText(MeshBuild mb, int sub, string s, Vector3 center, Vector3 right, Vector3 normal, float px, float depth)
        {
            InitFont();
            float w = TextWidth(s, px);
            Vector3 up = Vector3.Cross(right, normal).normalized;
            if (Vector3.Dot(up, Vector3.up) < 0f) up = -up;
            Vector3 start = center - right * (w * 0.5f) + up * (3.5f * px);
            for (int k = 0; k < s.Length; k++) AddChar(mb, sub, s[k], start + right * (k * 6f * px), right, up, normal, px, depth);
        }

        /// One glyph: top-left at `topLeft`.
        public static void AddChar(MeshBuild mb, int sub, char ch, Vector3 topLeft, Vector3 right, Vector3 up, Vector3 normal, float px, float depth)
        {
            InitFont();
            if (!font.TryGetValue(char.ToUpperInvariant(ch), out var g)) return;
            Quaternion rot = Quaternion.LookRotation(normal, up);
            for (int row = 0; row < 7; row++)
                for (int col = 0; col < 5; col++)
                {
                    if (g[row][col] != '1') continue;
                    Vector3 c = topLeft + right * ((col + 0.5f) * px) - up * ((row + 0.5f) * px) + normal * (depth * 0.5f);
                    mb.BoxRot(sub, c, new Vector3(px * 0.92f, px * 0.92f, depth), rot);
                }
        }
    }
}
