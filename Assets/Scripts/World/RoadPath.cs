// OWNER: World agent. Closed-form winding road ring around the lab + straight driveway into the lab's south entrance.
using System.Collections.Generic;
using UnityEngine;

namespace DarkRoad
{
    public class RoadPath : MonoBehaviour
    {
        public const float Step = 1f;               // sample spacing (m)
        public const float StartAngleDeg = 330f;    // house / road start (CCW travel)
        public const float RingSweepDeg = 280f;     // ring part, then a bezier corner + straight driveway (~300 deg total)

        Vector3[] pts;      // resampled points (with height)
        Vector3[] tans;     // flat (xz) unit tangents
        public float Length { get; private set; }
        public int SampleCount => pts != null ? pts.Length : 0;
        public Vector3 SamplePoint(int i) => pts[Mathf.Clamp(i, 0, pts.Length - 1)];

        public void Init()
        {
            GameRefs.Road = this;
            if (pts != null) return;
            var raw = new List<Vector3>(8000);

            // 1) ring, wobble tapered to 0 at both ends so the corner + start are calm
            float a0 = StartAngleDeg * Mathf.Deg2Rad, sweep = RingSweepDeg * Mathf.Deg2Rad;
            int ringN = 7000;
            for (int k = 0; k <= ringN; k++)
            {
                float u = k / (float)ringN;
                float th = a0 + sweep * u;
                raw.Add(RingPoint(th, u));
            }
            // 2) quadratic bezier corner turning inward to the x=0 driveway (lab south entrance)
            Vector3 A = raw[raw.Count - 1];
            Vector3 TA = (A - raw[raw.Count - 2]).normalized;
            Vector3 C;
            if (TA.x > 0.2f) C = A + TA * (-A.x / TA.x); else C = A + TA * 60f;
            Vector3 B = new Vector3(0f, 0f, C.z + 55f);
            for (int k = 1; k <= 600; k++)
            {
                float t = k / 600f, it = 1 - t;
                raw.Add(it * it * A + 2 * it * t * C + t * t * B);
            }
            // 3) straight driveway north to just in front of the lab door (z = -LabHalfSize - 2)
            Vector3 E = new Vector3(0f, 0f, -WorldLayout.LabHalfSize - 2f);
            for (int k = 1; k <= 400; k++) raw.Add(Vector3.Lerp(B, E, k / 400f));

            // resample to uniform arc length
            var res = new List<Vector3>(2000) { raw[0] };
            float acc = 0f, next = Step;
            for (int i = 1; i < raw.Count; i++)
            {
                float seg = Vector3.Distance(raw[i - 1], raw[i]);
                while (acc + seg >= next && seg > 1e-6f)
                {
                    float t = (next - acc) / seg;
                    res.Add(Vector3.Lerp(raw[i - 1], raw[i], t));
                    next += Step;
                }
                acc += seg;
            }
            pts = res.ToArray();
            Length = (pts.Length - 1) * Step;

            // heights: gentle rolling, flattening to 0 near the lab clearing
            for (int i = 0; i < pts.Length; i++)
            {
                float s = i * Step;
                float r = new Vector2(pts[i].x, pts[i].z).magnitude;
                float blend = Smooth(WorldLayout.LabClearingRadius, WorldLayout.LabClearingRadius + 70f, r);
                pts[i].y = (5f * Mathf.Sin(s / 110f) + 2f * Mathf.Sin(s / 41f + 1.3f)) * blend;
            }
            tans = new Vector3[pts.Length];
            for (int i = 0; i < pts.Length; i++)
            {
                Vector3 d = pts[Mathf.Min(i + 1, pts.Length - 1)] - pts[Mathf.Max(i - 1, 0)];
                d.y = 0; tans[i] = d.sqrMagnitude > 1e-8f ? d.normalized : Vector3.forward;
            }
        }

        static Vector3 RingPoint(float th, float u)
        {
            float env = Smooth(0f, 0.07f, u) * (1f - Smooth(0.9f, 1f, u));
            float r = WorldLayout.RingRadius + env * (10f * Mathf.Sin(3f * th) + 14f * Mathf.Sin(5f * th + 0.7f) + 4f * Mathf.Sin(9f * th + 2.1f));
            return new Vector3(Mathf.Cos(th) * r, 0f, Mathf.Sin(th) * r);
        }

        public static float Smooth(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        public Vector3 GetPoint(float s)
        {
            s = Mathf.Clamp(s, 0f, Length);
            float f = s / Step; int i = Mathf.Min((int)f, pts.Length - 2);
            return Vector3.Lerp(pts[i], pts[i + 1], f - i);
        }

        /// Flat (xz) unit tangent in travel direction.
        public Vector3 GetTangent(float s)
        {
            s = Mathf.Clamp(s, 0f, Length);
            float f = s / Step; int i = Mathf.Min((int)f, pts.Length - 2);
            Vector3 t = Vector3.Lerp(tans[i], tans[i + 1], f - i);
            return t.sqrMagnitude > 1e-8f ? t.normalized : tans[i];
        }

        /// Tangent including slope (for orienting things on the road surface).
        public Vector3 GetTangent3D(float s) => (GetPoint(s + 1f) - GetPoint(s - 1f)).normalized;

        public Vector3 GetRight(float s)
        {
            Vector3 t = GetTangent(s);
            return new Vector3(t.z, 0f, -t.x);
        }

        public Quaternion GetRotation(float s) => Quaternion.LookRotation(GetTangent(s), Vector3.up);

        public float ClosestS(Vector3 p)
        {
            int n = pts.Length; int best = 0; float bd = float.MaxValue;
            for (int i = 0; i < n; i += 4)
            {
                float dx = pts[i].x - p.x, dz = pts[i].z - p.z, d = dx * dx + dz * dz;
                if (d < bd) { bd = d; best = i; }
            }
            int lo = Mathf.Max(0, best - 6), hi = Mathf.Min(n - 2, best + 6);
            float bestS = best * Step; bd = float.MaxValue;
            for (int i = lo; i <= hi; i++)
            {
                Vector3 a = pts[i], b = pts[i + 1];
                float abx = b.x - a.x, abz = b.z - a.z, len2 = abx * abx + abz * abz;
                float t = len2 > 1e-8f ? Mathf.Clamp01(((p.x - a.x) * abx + (p.z - a.z) * abz) / len2) : 0f;
                float cx = a.x + abx * t - p.x, cz = a.z + abz * t - p.z, d = cx * cx + cz * cz;
                if (d < bd) { bd = d; bestS = (i + t) * Step; }
            }
            return bestS;
        }

        /// + = right of travel direction.
        public float SignedLateral(Vector3 p)
        {
            float s = ClosestS(p);
            Vector3 d = p - GetPoint(s); d.y = 0;
            return Vector3.Dot(d, GetRight(s));
        }

        /// Signed curvature (1/m). + = road turns RIGHT, - = turns LEFT (the ring is driven counter-clockwise, so mostly -).
        public float Curvature(float s)
        {
            const float h = 3f;
            Vector3 t1 = GetTangent(s - h), t2 = GetTangent(s + h);
            float ang = Vector3.SignedAngle(t1, t2, Vector3.up) * Mathf.Deg2Rad;
            return ang / (2f * h);
        }
    }
}
