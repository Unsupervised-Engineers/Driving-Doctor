// OWNER: OnFoot agent
using System.Collections.Generic;
using UnityEngine;

namespace DarkRoad
{
    /// Pale twigs scattered on the forest floor. Stepping on one = SNAP (18 m noise).
    public static class TwigScatter
    {
        public const float SnapNoise = 18f;
        public const float StepRadius = 0.42f;
        public const int MaxTwigs = 1800;

        static readonly List<Twig> twigs = new List<Twig>();
        static Transform root;

        public static void Scatter(int count)
        {
            EnsureRoot();
            int placed = 0, tries = 0;
            while (placed < count && tries < count * 4)
            {
                tries++;
                float ang = Random.value * Mathf.PI * 2f;
                float r = Mathf.Lerp(WorldLayout.LabClearingRadius + 3f, WorldLayout.RingRadius + 30f, Mathf.Sqrt(Random.value));
                Vector3 p = new Vector3(Mathf.Cos(ang) * r, 0f, Mathf.Sin(ang) * r);
                if (TryPlace(p)) placed++;
            }
        }

        /// Extra twigs around a point (used ahead of the crawling player so there's always something to avoid).
        public static void ScatterAround(Vector3 center, int count, float radius)
        {
            EnsureRoot();
            for (int i = 0; i < count; i++)
            {
                Vector2 c = Random.insideUnitCircle * radius;
                Vector3 p = new Vector3(center.x + c.x, 0f, center.z + c.y);
                if (new Vector2(p.x, p.z).magnitude < WorldLayout.LabClearingRadius) continue;
                TryPlace(p);
            }
        }

        static bool TryPlace(Vector3 p)
        {
            if (GameRefs.Road != null && Mathf.Abs(GameRefs.Road.SignedLateral(p)) < WorldLayout.RoadHalfWidth + 1.5f) return false;
            if (GameRefs.Lab != null && GameRefs.Lab.Contains(p)) return false;
            p.y = WorldBuilder.GroundHeight(p.x, p.z) + 0.025f;

            // recycle oldest when over budget
            if (twigs.Count >= MaxTwigs)
            {
                var old = twigs[0]; twigs.RemoveAt(0);
                if (old != null) Object.Destroy(old.gameObject);
            }

            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "Twig";
            go.transform.SetParent(root, false);
            go.transform.position = p;
            go.transform.rotation = Quaternion.Euler(90f + Random.Range(-6f, 6f), Random.value * 360f, 0f);
            float len = Random.Range(0.22f, 0.38f);
            float th = Random.Range(0.018f, 0.03f);
            go.transform.localScale = new Vector3(th, len, th);
            var mr = go.GetComponent<MeshRenderer>();
            var m = Mats.Get("Twig");
            if (m != null) mr.sharedMaterial = m;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var col = go.GetComponent<Collider>();
            if (col != null) col.isTrigger = true;
            var t = go.AddComponent<Twig>();
            t.enabled = false; // Update only runs while snapped (re-arm timer)
            twigs.Add(t);
            return true;
        }

        static void EnsureRoot()
        {
            if (root == null) root = new GameObject("Twigs").transform;
        }

        /// Called by the player each frame: snaps any twig under the player.
        public static void CheckStep(Vector3 playerPos)
        {
            float r2 = StepRadius * StepRadius;
            for (int i = 0; i < twigs.Count; i++)
            {
                var t = twigs[i];
                if (t == null || t.Snapped) continue;
                Vector3 d = t.transform.position - playerPos;
                if (d.y > 0.6f || d.y < -0.6f) continue;
                if (d.x * d.x + d.z * d.z < r2) t.Snap();
            }
        }
    }

    public class Twig : MonoBehaviour
    {
        public bool Snapped { get; private set; }
        float rearm;

        public void Snap()
        {
            if (Snapped) return;
            Snapped = true; rearm = 25f; enabled = true;
            SFX.Play("twig_snap", transform.position, 1f);
            NoiseSystem.Emit(transform.position, TwigScatter.SnapNoise);
            // broken: shorter, darker look
            var s = transform.localScale; transform.localScale = new Vector3(s.x, s.y * 0.55f, s.z);
        }

        void OnTriggerEnter(Collider other)
        {
            if (other.GetComponent<PlayerOnFoot>() != null) Snap();
        }

        void Update()
        {
            if (!Snapped) return;
            rearm -= Time.deltaTime;
            if (rearm <= 0f)
            {
                Snapped = false; enabled = false;
                var s = transform.localScale; transform.localScale = new Vector3(s.x, s.y / 0.55f, s.z);
            }
        }
    }
}
