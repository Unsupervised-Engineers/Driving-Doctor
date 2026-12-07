// OWNER: Roadside agent (phase 2b). Procedural textures for road signs (vector stroke font, sign art, wear/rust)
// and HDRP decal maps (puddle, skid, crack, patch, oil, leaves). Used at runtime (fallback) and baked to PNG by RoadsideSetup.
using System.Collections.Generic;
using UnityEngine;

namespace DarkRoad
{
    public static class RoadsideTex
    {
        // ------------------------------------------------------------------ canvas
        public class Cnv
        {
            public readonly int w, h; public readonly Color[] p;
            public Cnv(int w, int h, Color fill) { this.w = w; this.h = h; p = new Color[w * h]; for (int i = 0; i < p.Length; i++) p[i] = fill; }

            void Blend(int x, int y, Color c, float a)
            {
                if (a <= 0f) return; int i = y * w + x; Color o = p[i];
                p[i] = new Color(o.r + (c.r - o.r) * a, o.g + (c.g - o.g) * a, o.b + (c.b - o.b) * a, Mathf.Max(o.a, a * c.a));
            }

            public void Seg(Vector2 a, Vector2 b, float r, Color c)
            {
                int x0 = Mathf.Max(0, (int)(Mathf.Min(a.x, b.x) - r - 2)), x1 = Mathf.Min(w - 1, (int)(Mathf.Max(a.x, b.x) + r + 2));
                int y0 = Mathf.Max(0, (int)(Mathf.Min(a.y, b.y) - r - 2)), y1 = Mathf.Min(h - 1, (int)(Mathf.Max(a.y, b.y) + r + 2));
                Vector2 ab = b - a; float l2 = Mathf.Max(ab.sqrMagnitude, 1e-6f);
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        Vector2 q = new Vector2(x + 0.5f, y + 0.5f);
                        float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / l2);
                        float d = (q - (a + ab * t)).magnitude;
                        Blend(x, y, c, Mathf.Clamp01(r - d + 0.5f));
                    }
            }

            public void Line(Vector2[] pts, float r, Color c) { for (int i = 0; i + 1 < pts.Length; i++) Seg(pts[i], pts[i + 1], r, c); }

            public void Poly(Vector2[] pts, Color c)
            {
                float minx = float.MaxValue, maxx = float.MinValue, miny = float.MaxValue, maxy = float.MinValue;
                foreach (var q in pts) { minx = Mathf.Min(minx, q.x); maxx = Mathf.Max(maxx, q.x); miny = Mathf.Min(miny, q.y); maxy = Mathf.Max(maxy, q.y); }
                int x0 = Mathf.Max(0, (int)minx - 2), x1 = Mathf.Min(w - 1, (int)maxx + 2), y0 = Mathf.Max(0, (int)miny - 2), y1 = Mathf.Min(h - 1, (int)maxy + 2);
                int n = pts.Length;
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        Vector2 q = new Vector2(x + 0.5f, y + 0.5f);
                        bool inside = false; float dmin = float.MaxValue;
                        for (int i = 0, j = n - 1; i < n; j = i++)
                        {
                            Vector2 a = pts[i], b = pts[j];
                            if ((a.y > q.y) != (b.y > q.y) && q.x < (b.x - a.x) * (q.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
                            Vector2 ab = b - a; float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
                            dmin = Mathf.Min(dmin, (q - (a + ab * t)).sqrMagnitude);
                        }
                        float d = Mathf.Sqrt(dmin);
                        Blend(x, y, c, inside ? Mathf.Clamp01(0.5f + d) : Mathf.Clamp01(0.5f - d));
                    }
            }

            public void Ellipse(Vector2 c0, float rx, float ry, float angDeg, Color c)
            {
                float rr = Mathf.Max(rx, ry) + 2; float ca = Mathf.Cos(angDeg * Mathf.Deg2Rad), sa = Mathf.Sin(angDeg * Mathf.Deg2Rad);
                int x0 = Mathf.Max(0, (int)(c0.x - rr)), x1 = Mathf.Min(w - 1, (int)(c0.x + rr)), y0 = Mathf.Max(0, (int)(c0.y - rr)), y1 = Mathf.Min(h - 1, (int)(c0.y + rr));
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float dx = x + 0.5f - c0.x, dy = y + 0.5f - c0.y;
                        float lx = dx * ca + dy * sa, ly = -dx * sa + dy * ca;
                        float k = Mathf.Sqrt((lx * lx) / (rx * rx) + (ly * ly) / (ry * ry));
                        float d = (k - 1f) * Mathf.Min(rx, ry);
                        Blend(x, y, c, Mathf.Clamp01(0.5f - d));
                    }
            }

            public void RoundRect(float x0f, float y0f, float x1f, float y1f, float rad, Color c)
            {
                float cx = (x0f + x1f) * 0.5f, cy = (y0f + y1f) * 0.5f, hx = (x1f - x0f) * 0.5f - rad, hy = (y1f - y0f) * 0.5f - rad;
                int x0 = Mathf.Max(0, (int)x0f - 1), x1 = Mathf.Min(w - 1, (int)x1f + 1), y0 = Mathf.Max(0, (int)y0f - 1), y1 = Mathf.Min(h - 1, (int)y1f + 1);
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float qx = Mathf.Abs(x + 0.5f - cx) - hx, qy = Mathf.Abs(y + 0.5f - cy) - hy;
                        float d = new Vector2(Mathf.Max(qx, 0), Mathf.Max(qy, 0)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - rad;
                        Blend(x, y, c, Mathf.Clamp01(0.5f - d));
                    }
            }

            /// Text centered at cx, baseline y, cap height hgt (pixels).
            public void Text(string s, float cx, float y, float hgt, Color c, float weight = 1f)
            {
                float sc = hgt / 12f; float width = TextWidth(s) * sc;
                float x = cx - width * 0.5f; float r = sc * 0.95f * weight;
                foreach (char ch in s.ToUpperInvariant())
                {
                    if (Glyphs.TryGetValue(ch, out var g))
                        foreach (var stroke in g.Split(' '))
                        {
                            if (stroke.Length < 2) continue;
                            int np = stroke.Length / 2; var pts = new Vector2[Mathf.Max(np, 2)];
                            for (int k = 0; k < np; k++) pts[k] = new Vector2(x + Hx(stroke[k * 2]) * sc, y + Hx(stroke[k * 2 + 1]) * sc);
                            if (np == 1) pts[1] = pts[0];
                            Line(pts, r, c);
                        }
                    x += Adv(ch) * sc;
                }
            }

            public Texture2D ToTex(bool linear, bool readable, TextureWrapMode wrap = TextureWrapMode.Clamp)
            {
                var t = new Texture2D(w, h, TextureFormat.RGBA32, true, linear);
                t.SetPixels(p); t.wrapMode = wrap; t.anisoLevel = 8; t.filterMode = FilterMode.Trilinear;
                t.Apply(true, !readable);
                return t;
            }
        }

        static float Hx(char c) => c <= '9' ? c - '0' : 10 + (c - 'a');
        static float Adv(char c) => c == ' ' ? 6f : c == '.' ? 4f : c == '1' ? 9f : 11f;
        static float TextWidth(string s) { float wsum = 0f; foreach (char c in s) wsum += Adv(c); return Mathf.Max(0f, wsum - 3f); }

        // stroke font: grid x 0..8, y 0..c (12); points are 2 hex-ish chars, strokes separated by spaces
        static readonly Dictionary<char, string> Glyphs = new Dictionary<char, string>
        {
            {'A',"004c80 1474"},{'B',"000c 0c6c8a886606 6684826000"},{'C',"8a6c2c0a02206082"},{'D',"000c5c89835000"},
            {'E',"8c0c0080 0666"},{'F',"8c0c00 0666"},{'G',"8a6c2c0a022060828545"},{'H',"000c 808c 0686"},{'I',"404c 2c6c 2060"},
            {'J',"8c82602002"},{'K',"000c 8c04 3780"},{'L',"0c0080"},{'M',"000c458c80"},{'N',"000c808c"},{'O',"2c6c8a826020020a2c"},
            {'P',"000c6c8a886606"},{'Q',"2c6c8a826020020a2c 5380"},{'R',"000c6c8a886606 4680"},{'S',"8a6c2c0a0826668482602002"},
            {'T',"0c8c 404c"},{'U',"0c022060828c"},{'V',"0c408c"},{'W',"0c2047608c"},{'X',"008c 0c80"},{'Y',"0c468c 4640"},{'Z',"0c8c0080"},
            {'0',"2c6c8a826020020a2c"},{'1',"2a4c40 2060"},{'2',"0a2c6c8a880080"},{'3',"0a2c6c8a886636 668482602002"},{'4',"606c0484"},
            {'5',"8c0c07678582602002"},{'6',"7c3c080220608285672705"},{'7',"0c8c30"},{'8',"26080a2c6c8a886626 2604022060828466"},
            {'9',"1050848a6c2c0a072585"},{'-',"2666"},{'.',"1010"},{'/',"008c"},
        };

        // ------------------------------------------------------------------ noise
        static float Fbm(float x, float y, int oct)
        {
            float s = 0f, a = 0.5f, f = 1f, norm = 0f;
            for (int i = 0; i < oct; i++) { s += a * Mathf.PerlinNoise(x * f, y * f); norm += a; a *= 0.5f; f *= 2.03f; }
            return s / norm;
        }
        static float SStep(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }

        static readonly Color Yellow = new Color(0.86f, 0.66f, 0.06f), Black = new Color(0.03f, 0.03f, 0.03f), White = new Color(0.86f, 0.86f, 0.84f);
        static readonly Color Orange = new Color(0.9f, 0.38f, 0.05f), Green = new Color(0.02f, 0.3f, 0.14f), Red = new Color(0.62f, 0.05f, 0.04f);

        /// Grime, fading, scratches; rust > 0 adds rust blooms, drip streaks and bullet holes.
        static void Wear(Cnv c, int seed, float grime, float rust)
        {
            var rng = new System.Random(seed);
            float ox = (float)rng.NextDouble() * 100f, oy = (float)rng.NextDouble() * 100f;
            float sx = 6f / c.w;
            for (int y = 0; y < c.h; y++)
                for (int x = 0; x < c.w; x++)
                {
                    int i = y * c.w + x; Color col = c.p[i];
                    float u = x / (float)c.w, v = y / (float)c.h;
                    float n = Fbm(x * sx + ox, y * sx + oy, 3);
                    float fine = Mathf.PerlinNoise(x * 0.35f + ox, y * 0.35f + oy);
                    float k = 1f - grime * (0.25f * n + 0.08f * fine + 0.25f * (1f - v) * (1f - v));
                    col = new Color(col.r * k, col.g * k, col.b * k, col.a);
                    if (rust > 0f)
                    {
                        float rn = Fbm(x * sx * 1.6f + ox * 2f, y * sx * 1.6f, 4);
                        float edge = Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v));
                        float bloom = SStep(0.62f, 0.75f, rn + (0.12f - Mathf.Min(edge, 0.12f)) * 2.2f * rust);
                        float drip = SStep(0.66f, 0.8f, Mathf.PerlinNoise(x * 0.09f + ox, 3.3f)) * SStep(0.0f, 0.9f, v) * (0.5f + 0.5f * Mathf.PerlinNoise(x * 0.09f, y * 0.02f + oy));
                        Color rc = Color.Lerp(new Color(0.38f, 0.17f, 0.06f), new Color(0.13f, 0.06f, 0.03f), fine);
                        col = Color.Lerp(col, rc, Mathf.Clamp01(bloom * rust + drip * 0.55f * rust));
                    }
                    c.p[i] = col;
                }
            int scratches = (int)(6 + grime * 10);
            for (int s = 0; s < scratches; s++)
            {
                var a = new Vector2((float)rng.NextDouble() * c.w, (float)rng.NextDouble() * c.h);
                var d = new Vector2((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f).normalized * (10f + (float)rng.NextDouble() * c.w * 0.15f);
                c.Seg(a, a + d, 0.6f, new Color(0.7f, 0.7f, 0.68f, 0.35f));
            }
            if (rust > 0.5f)
                for (int b = 0; b < 4; b++)
                {
                    var q = new Vector2(c.w * (0.15f + 0.7f * (float)rng.NextDouble()), c.h * (0.15f + 0.7f * (float)rng.NextDouble()));
                    c.Ellipse(q, 9f, 9f, 0f, new Color(0.55f, 0.55f, 0.52f));
                    c.Ellipse(q, 5.5f, 5.5f, 0f, new Color(0.01f, 0.01f, 0.01f));
                }
        }

        // ------------------------------------------------------------------ signs
        public static readonly string[] SignIds = { "curve_left", "curve_right", "chevron_left", "chevron_right", "deer", "speed35", "lab", "roadwork", "mile" };

        public static Texture2D Sign(string id, bool readable = false)
        {
            var c = SignCanvas(id);
            return c.ToTex(false, readable);
        }

        public static Cnv SignCanvas(string id)
        {
            if (id.StartsWith("mile")) return Mile(id.Length > 5 ? id.Substring(5) : "12");
            switch (id)
            {
                case "curve_left": return Curve(false);
                case "curve_right": return Curve(true);
                case "chevron_left": return Chevron(false);
                case "chevron_right": return Chevron(true);
                case "deer": return Deer();
                case "speed35": return Speed("35");
                case "lab": return Lab();
                case "roadwork": return RoadWork();
            }
            return Speed("35");
        }

        static Cnv Diamond(Color bg, int size = 512)
        {
            var c = new Cnv(size, size, Black);
            float m = size * 0.5f;
            c.Poly(new[] { new Vector2(m, size - 2), new Vector2(size - 2, m), new Vector2(m, 2), new Vector2(2, m) }, bg);
            float ins = size * 0.055f;
            var b = new[] { new Vector2(m, size - ins), new Vector2(size - ins, m), new Vector2(m, ins), new Vector2(ins, m), new Vector2(m, size - ins) };
            c.Line(b, size * 0.012f, Black);
            return c;
        }

        static Cnv Curve(bool right)
        {
            var c = Diamond(Yellow);
            float fx(float x) => right ? x : 512f - x;
            var pts = new[] { new Vector2(fx(236), 120), new Vector2(fx(236), 235), new Vector2(fx(246), 280), new Vector2(fx(270), 318), new Vector2(fx(305), 348) };
            c.Line(pts, 20f, Black);
            Vector2 end = pts[pts.Length - 1], dir = (end - pts[pts.Length - 2]).normalized, perp = new Vector2(-dir.y, dir.x);
            c.Poly(new[] { end + dir * 72f, end + perp * 50f - dir * 6f, end - perp * 50f - dir * 6f }, Black);
            Wear(c, right ? 11 : 12, 0.55f, 0.1f);
            return c;
        }

        static Cnv Chevron(bool right)
        {
            var c = new Cnv(256, 384, Yellow);
            c.RoundRect(6, 6, 250, 378, 14, Black); c.RoundRect(14, 14, 242, 370, 10, Yellow);
            float fx(float x) => right ? x : 256f - x;
            c.Poly(new[] { new Vector2(fx(58), 330), new Vector2(fx(120), 330), new Vector2(fx(198), 192), new Vector2(fx(120), 54), new Vector2(fx(58), 54), new Vector2(fx(136), 192) }, Black);
            Wear(c, right ? 21 : 22, 0.5f, 0.05f);
            return c;
        }

        static Cnv Deer()
        {
            var c = Diamond(Yellow);
            Color k = Black;
            c.Ellipse(new Vector2(240, 242), 90, 31, 12, k);                       // body
            c.Poly(new[] { new Vector2(290, 250), new Vector2(318, 300), new Vector2(338, 338), new Vector2(358, 330), new Vector2(330, 278), new Vector2(318, 238) }, k); // neck
            c.Ellipse(new Vector2(355, 336), 30, 15, -22, k);                     // head
            c.Ellipse(new Vector2(335, 362), 12, 6, 70, k);                       // ear
            c.Line(new[] { new Vector2(343, 350), new Vector2(330, 392), new Vector2(305, 420) }, 5f, k);   // antlers
            c.Seg(new Vector2(333, 388), new Vector2(350, 412), 4.5f, k);
            c.Seg(new Vector2(318, 408), new Vector2(322, 432), 4.5f, k);
            c.Line(new[] { new Vector2(305, 228), new Vector2(352, 188), new Vector2(392, 180) }, 9f, k);  // front legs
            c.Line(new[] { new Vector2(292, 222), new Vector2(330, 172), new Vector2(366, 152) }, 9f, k);
            c.Line(new[] { new Vector2(178, 230), new Vector2(132, 190), new Vector2(96, 166) }, 10f, k);  // hind legs
            c.Line(new[] { new Vector2(196, 218), new Vector2(160, 168), new Vector2(122, 140) }, 10f, k);
            c.Ellipse(new Vector2(165, 228), 36, 25, 25, k);                      // haunch
            c.Line(new[] { new Vector2(150, 262), new Vector2(136, 280) }, 7f, k);  // tail
            Wear(c, 31, 0.6f, 0.15f);
            return c;
        }

        static Cnv Speed(string n)
        {
            var c = new Cnv(384, 512, White);
            c.RoundRect(10, 10, 374, 502, 22, Black); c.RoundRect(20, 20, 364, 492, 16, White);
            c.Text("SPEED", 192, 400, 58, Black); c.Text("LIMIT", 192, 315, 58, Black);
            c.Text(n, 192, 80, 180, Black, 1.25f);
            Wear(c, 41, 0.5f, 0.12f);
            return c;
        }

        static Cnv Lab()
        {
            var c = new Cnv(512, 384, new Color(0.82f, 0.81f, 0.77f));
            c.RoundRect(0, 270, 512, 384, 0, Red);
            c.Text("RESTRICTED", 256, 304, 50, White, 1.1f);
            c.Text("LAB - NO ENTRY", 256, 200, 40, Black);
            c.Text("AUTHORIZED", 256, 120, 32, Black);
            c.Text("PERSONNEL ONLY", 256, 62, 32, Black);
            c.RoundRect(0, 0, 512, 8, 0, Black); c.RoundRect(0, 376, 512, 384, 0, Black);
            Wear(c, 51, 0.9f, 1.0f);
            return c;
        }

        static Cnv RoadWork()
        {
            var c = Diamond(Orange);
            c.Text("ROAD", 256, 300, 50, Black); c.Text("WORK", 256, 232, 50, Black); c.Text("AHEAD", 256, 164, 50, Black);
            Wear(c, 61, 0.45f, 0.05f);
            return c;
        }

        static Cnv Mile(string n)
        {
            var c = new Cnv(192, 384, Green);
            c.RoundRect(6, 6, 186, 378, 12, White); c.RoundRect(14, 14, 178, 370, 8, Green);
            c.Text("MILE", 96, 300, 38, White);
            float hgt = n.Length > 3 ? 46f : 70f;
            c.Text(n, 96, 120, hgt, White, 1.1f);
            Wear(c, 70 + n.GetHashCode() % 50, 0.6f, 0.08f);
            return c;
        }

        /// Orange cone / white reflective bands (u around, v up).
        public static Texture2D ConeBands(bool readable = false)
        {
            var c = new Cnv(64, 256, Orange);
            for (int y = 0; y < 256; y++)
                for (int x = 0; x < 64; x++)
                {
                    float v = y / 255f;
                    bool band = (v > 0.48f && v < 0.6f) || (v > 0.7f && v < 0.78f);
                    float n = 0.85f + 0.15f * Mathf.PerlinNoise(x * 0.2f, y * 0.05f);
                    Color col = band ? new Color(0.85f, 0.86f, 0.86f) : Orange;
                    if (v < 0.08f) col = new Color(0.04f, 0.04f, 0.04f);
                    col *= n * (1f - 0.35f * (1f - v) * (1f - v)); col.a = 1f;
                    c.p[y * 64 + x] = col;
                }
            return c.ToTex(false, readable, TextureWrapMode.Repeat);
        }

        // ------------------------------------------------------------------ decals
        public static readonly string[] DecalIds = { "puddle", "skid", "crack", "patch", "oil", "leaves" };

        /// Generates albedo (rgb + alpha), normal (tangent space) and HDRP decal mask (R metal, G AO, B blend, A smoothness).
        public static void Decal(string id, int size, bool readable, out Texture2D albedo, out Texture2D normal, out Texture2D mask)
        {
            int n = size * size;
            var C = new Color[n]; var A = new float[n]; var H = new float[n]; var M = new float[n]; var S = new float[n];
            var rng = new System.Random(id.GetHashCode() & 0xffff);
            float R() => (float)rng.NextDouble();
            float ox = R() * 50f, oy = R() * 50f;
            float inv = 1f / size;
            float normalStrength = 2f;

            switch (id)
            {
                case "puddle":
                    for (int y = 0; y < size; y++)
                        for (int x = 0; x < size; x++)
                        {
                            int i = y * size + x; float u = x * inv, v = y * inv;
                            float nz = Fbm(u * 3.2f + ox, v * 3.2f + oy, 5);
                            float r = new Vector2((u - 0.5f) * 2.1f, (v - 0.5f) * 2.1f).magnitude + (nz - 0.5f) * 0.75f;
                            float f = 1f - SStep(0.38f, 0.58f, r);
                            float g = 1f - SStep(0.5f, 0.85f, r);
                            C[i] = new Color(0.02f, 0.021f, 0.024f); A[i] = f * 0.55f + g * 0.12f;
                            M[i] = Mathf.Max(f, g * 0.7f); S[i] = Mathf.Lerp(0.72f, 0.985f, f);
                            H[i] = 0f;
                        }
                    break;
                case "skid":
                    for (int y = 0; y < size; y++)
                        for (int x = 0; x < size; x++)
                        {
                            int i = y * size + x; float u = x * inv, v = y * inv;
                            float wob = 0.035f * Mathf.Sin(v * 3.1f + ox) + 0.012f * Mathf.Sin(v * 9f + oy);
                            float t1 = SStep(0.085f, 0.055f, Mathf.Abs(u - 0.27f - wob)), t2 = SStep(0.085f, 0.055f, Mathf.Abs(u - 0.73f - wob));
                            float streak = 0.45f + 0.55f * Mathf.PerlinNoise(u * 70f + ox, v * 3f + oy);
                            float ramp = SStep(0.0f, 0.3f, v) * (1f - SStep(0.94f, 1f, v));
                            float t = Mathf.Max(t1, t2) * streak * ramp * (0.8f + 0.2f * Mathf.PerlinNoise(u * 9f, v * 20f));
                            C[i] = new Color(0.012f, 0.012f, 0.013f); A[i] = t * 0.85f; M[i] = t * 0.55f; S[i] = 0.42f; H[i] = 0f;
                        }
                    break;
                case "crack":
                    {
                        // voronoi alligator cracking inside a blob + long branching cracks
                        int g = 13; var cell = new Vector2[g * g];
                        for (int k = 0; k < cell.Length; k++) cell[k] = new Vector2(R(), R());
                        var lines = new float[n];
                        for (int c = 0; c < 3; c++)
                        {
                            Vector2 p = new Vector2(0.15f + R() * 0.7f, 0.05f), d = new Vector2(R() - 0.5f, 1f).normalized;
                            for (int st = 0; st < 40; st++)
                            {
                                Vector2 q = p + d * (0.03f + R() * 0.02f);
                                StampSeg(lines, size, p * size, q * size, 1.1f + R() * 1.2f);
                                if (R() < 0.12f) { Vector2 bd = new Vector2(d.y, -d.x) * (R() < 0.5f ? 1 : -1); StampSeg(lines, size, q * size, (q + bd * 0.08f) * size, 0.9f); }
                                p = q; d = (d + new Vector2(R() - 0.5f, R() - 0.5f) * 0.7f).normalized; if (d.y < 0.2f) d.y = 0.4f; d = d.normalized;
                                if (p.y > 0.97f || p.x < 0.03f || p.x > 0.97f) break;
                            }
                        }
                        for (int y = 0; y < size; y++)
                            for (int x = 0; x < size; x++)
                            {
                                int i = y * size + x; float u = x * inv, v = y * inv;
                                float gx = u * g, gy = v * g; int cx = (int)gx, cy = (int)gy; float f1 = 9f, f2 = 9f;
                                for (int jy = -1; jy <= 1; jy++)
                                    for (int jx = -1; jx <= 1; jx++)
                                    {
                                        int qx = cx + jx, qy = cy + jy; if (qx < 0 || qy < 0 || qx >= g || qy >= g) continue;
                                        Vector2 sp = new Vector2(qx, qy) + cell[qy * g + qx];
                                        float d = (new Vector2(gx, gy) - sp).magnitude;
                                        if (d < f1) { f2 = f1; f1 = d; } else if (d < f2) f2 = d;
                                    }
                                float nz = Fbm(u * 2.5f + ox, v * 2.5f + oy, 4);
                                float region = 1f - SStep(0.45f, 0.62f, new Vector2((u - 0.5f) * 2f, (v - 0.5f) * 2f).magnitude + (nz - 0.5f) * 0.8f);
                                float edge = 1f - SStep(0.03f, 0.09f, (f2 - f1) * (0.8f + 0.5f * Mathf.PerlinNoise(u * 30f, v * 30f)));
                                float k = Mathf.Clamp01(Mathf.Max(edge * region, lines[i]));
                                C[i] = new Color(0.012f, 0.012f, 0.012f); A[i] = k * 0.9f + region * 0.08f; H[i] = -k;
                                M[i] = Mathf.Max(k, region * 0.15f); S[i] = 0.25f;
                            }
                        normalStrength = 3f;
                    }
                    break;
                case "patch":
                    for (int y = 0; y < size; y++)
                        for (int x = 0; x < size; x++)
                        {
                            int i = y * size + x; float u = x * inv, v = y * inv;
                            float nz = Fbm(u * 4f + ox, v * 4f + oy, 4);
                            float qx = Mathf.Abs(u - 0.5f) - 0.36f, qy = Mathf.Abs(v - 0.5f) - 0.4f;
                            float sd = new Vector2(Mathf.Max(qx, 0), Mathf.Max(qy, 0)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) + (nz - 0.5f) * 0.05f;
                            float inside = 1f - SStep(-0.004f, 0.004f, sd);
                            float snake = 1f - SStep(0.006f, 0.013f, Mathf.Abs(sd));
                            float grain = Mathf.PerlinNoise(u * 90f + ox, v * 90f + oy);
                            Color pc = new Color(0.03f, 0.03f, 0.032f) * (0.8f + 0.4f * grain); pc.a = 1f;
                            C[i] = snake > 0.01f ? Color.Lerp(pc, new Color(0.008f, 0.008f, 0.008f), snake) : pc;
                            A[i] = Mathf.Max(inside * 0.8f, snake);
                            H[i] = snake * 0.6f + inside * (grain - 0.5f) * 0.25f;
                            M[i] = Mathf.Max(inside * 0.45f, snake); S[i] = Mathf.Lerp(0.42f, 0.82f, snake);
                        }
                    break;
                case "oil":
                    {
                        var blobs = new List<Vector3> { new Vector3(0.5f, 0.5f, 0.3f) };
                        for (int b = 0; b < 5; b++) blobs.Add(new Vector3(0.25f + R() * 0.5f, 0.25f + R() * 0.5f, 0.06f + R() * 0.1f));
                        for (int y = 0; y < size; y++)
                            for (int x = 0; x < size; x++)
                            {
                                int i = y * size + x; float u = x * inv, v = y * inv;
                                float nz = Fbm(u * 5f + ox, v * 5f + oy, 4);
                                float f = 0f;
                                foreach (var b in blobs) f = Mathf.Max(f, 1f - SStep(b.z * 0.7f, b.z, new Vector2(u - b.x, v - b.y).magnitude + (nz - 0.5f) * 0.12f));
                                float core = f * (0.6f + 0.4f * Mathf.PerlinNoise(u * 12f + ox, v * 12f));
                                C[i] = new Color(0.018f, 0.016f, 0.013f); A[i] = core * 0.8f; M[i] = f; S[i] = 0.9f; H[i] = 0f;
                            }
                    }
                    break;
                case "leaves":
                    {
                        Color[] pal = { new Color(0.33f, 0.14f, 0.04f), new Color(0.45f, 0.24f, 0.05f), new Color(0.22f, 0.11f, 0.05f), new Color(0.5f, 0.36f, 0.09f), new Color(0.16f, 0.09f, 0.04f), new Color(0.28f, 0.2f, 0.08f) };
                        for (int y = 0; y < size; y++)
                            for (int x = 0; x < size; x++)
                            {
                                int i = y * size + x; float u = x * inv, v = y * inv;
                                float mud = (1f - SStep(0.0f, 0.45f, u)) * SStep(0.35f, 0.65f, Fbm(u * 5f + ox, v * 5f + oy, 4));
                                C[i] = new Color(0.07f, 0.055f, 0.04f); A[i] = mud * 0.55f; M[i] = mud * 0.6f; S[i] = 0.6f; H[i] = mud * 0.1f;
                            }
                        int count = 190;
                        for (int k = 0; k < count; k++)
                        {
                            float lu = Mathf.Pow(R(), 1.7f) * 0.95f + 0.02f, lv = 0.03f + R() * 0.94f;
                            float L = size * (0.022f + R() * 0.02f), W = L * (0.35f + R() * 0.25f), ang = R() * Mathf.PI * 2f;
                            Color lc = pal[rng.Next(pal.Length)] * (0.55f + R() * 0.4f); lc.a = 1f;
                            float ca = Mathf.Cos(ang), sa = Mathf.Sin(ang);
                            int cx = (int)(lu * size), cy = (int)(lv * size), rr = (int)L + 2;
                            for (int y = Mathf.Max(0, cy - rr); y <= Mathf.Min(size - 1, cy + rr); y++)
                                for (int x = Mathf.Max(0, cx - rr); x <= Mathf.Min(size - 1, cx + rr); x++)
                                {
                                    float dx = x - cx, dy = y - cy, lx = dx * ca + dy * sa, ly = -dx * sa + dy * ca;
                                    float t = lx / L; if (t < -1f || t > 1f) { if (t < -1f && t > -1.35f && Mathf.Abs(ly) < 0.8f) { int si = y * size + x; C[si] = lc * 0.5f; A[si] = Mathf.Max(A[si], 0.9f); M[si] = Mathf.Max(M[si], 0.9f); } continue; }
                                    float half = W * Mathf.Pow(Mathf.Max(0f, 1f - t * t), 0.7f);
                                    float cov = Mathf.Clamp01(half - Mathf.Abs(ly) + 0.5f);
                                    if (cov <= 0f) continue;
                                    int ii = y * size + x;
                                    float vein = 1f - SStep(0.6f, 1.4f, Mathf.Abs(ly));
                                    Color col = Color.Lerp(lc, lc * 0.55f, vein * 0.6f); col *= 0.9f + 0.2f * Mathf.PerlinNoise(x * 0.3f, y * 0.3f);
                                    C[ii] = Color.Lerp(C[ii], col, cov); A[ii] = Mathf.Max(A[ii], cov);
                                    M[ii] = Mathf.Max(M[ii], cov); S[ii] = Mathf.Lerp(S[ii], 0.72f, cov);
                                    H[ii] = Mathf.Max(H[ii], cov * (0.5f + 0.3f * (1f - Mathf.Abs(t))) - vein * 0.15f);
                                }
                        }
                        normalStrength = 2.5f;
                    }
                    break;
            }

            // soft border so no projector box edges ever show
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = x * inv, v = y * inv;
                    float bf = SStep(0f, 0.04f, Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v)));
                    int i = y * size + x; A[i] *= bf; M[i] *= bf;
                }

            var ap = new Color[n]; var np = new Color[n]; var mp = new Color[n];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int i = y * size + x;
                    float hl = H[y * size + Mathf.Max(x - 1, 0)], hr = H[y * size + Mathf.Min(x + 1, size - 1)];
                    float hd = H[Mathf.Max(y - 1, 0) * size + x], hu = H[Mathf.Min(y + 1, size - 1) * size + x];
                    Vector3 nn = new Vector3((hl - hr) * normalStrength, (hd - hu) * normalStrength, 1f).normalized;
                    np[i] = new Color(nn.x * 0.5f + 0.5f, nn.y * 0.5f + 0.5f, nn.z * 0.5f + 0.5f, 1f);
                    Color c = C[i]; c.a = Mathf.Clamp01(A[i]); ap[i] = c;
                    mp[i] = new Color(0f, 1f, Mathf.Clamp01(M[i]), Mathf.Clamp01(S[i]));
                }
            albedo = Make(size, ap, false, readable);
            normal = Make(size, np, true, readable);
            mask = Make(size, mp, true, readable);
        }

        static Texture2D Make(int size, Color[] px, bool linear, bool readable)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true, linear);
            t.SetPixels(px); t.wrapMode = TextureWrapMode.Clamp; t.anisoLevel = 8; t.filterMode = FilterMode.Trilinear;
            t.Apply(true, !readable);
            return t;
        }

        static void StampSeg(float[] buf, int size, Vector2 a, Vector2 b, float r)
        {
            int x0 = Mathf.Max(0, (int)(Mathf.Min(a.x, b.x) - r - 2)), x1 = Mathf.Min(size - 1, (int)(Mathf.Max(a.x, b.x) + r + 2));
            int y0 = Mathf.Max(0, (int)(Mathf.Min(a.y, b.y) - r - 2)), y1 = Mathf.Min(size - 1, (int)(Mathf.Max(a.y, b.y) + r + 2));
            Vector2 ab = b - a; float l2 = Mathf.Max(ab.sqrMagnitude, 1e-6f);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    Vector2 q = new Vector2(x + 0.5f, y + 0.5f);
                    float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / l2);
                    float d = (q - (a + ab * t)).magnitude;
                    int i = y * size + x; buf[i] = Mathf.Max(buf[i], Mathf.Clamp01(r - d + 0.5f));
                }
        }
    }
}
