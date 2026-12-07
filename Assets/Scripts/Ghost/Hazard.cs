// OWNER: Ghost agent. Road hazards (fallen log / wrecked car / debris) + spawner.
using System.Collections.Generic;
using UnityEngine;

namespace DarkRoad
{
    public class Hazard : MonoBehaviour
    {
        public static readonly List<Hazard> All = new List<Hazard>();
        public HazardSpawner.Kind Kind;
        public float S;            // road distance
        public bool Dynamic;       // thrown by the ghost -> despawns once far behind the car
        float nextCheck;

        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }

        void Update()
        {
            if (!Dynamic || Time.time < nextCheck) return;
            nextCheck = Time.time + 1f;
            var road = GameRefs.Road; var car = GameRefs.Car;
            if (road == null || car == null) return;
            if (road.ClosestS(car.transform.position) - S > 80f) Destroy(gameObject);
        }
    }

    public static class HazardSpawner
    {
        public enum Kind { Log, Wreck, Debris }

        /// Spawns a random hazard across one lane `distance` meters ahead of the car (along the road).
        public static GameObject SpawnAhead(float distance)
        {
            var road = GameRefs.Road; if (road == null) return null;
            float carS = GameRefs.Car ? road.ClosestS(GameRefs.Car.transform.position) : 0f;
            float s = carS + distance;
            for (int i = 0; i < 4 && NearStop(road, s); i++) s += 45f;
            if (NearStop(road, s) || s > road.Length - 40f) return null;
            var go = SpawnAt(s, Random.value < 0.5f ? -1 : 1, (Kind)Random.Range(0, 3), true);
            SFX.Play("crash", go.transform.position, 0.8f);
            return go;
        }

        /// Static hazards placed along the road at start (skips first 150 m, stops ±40 m, the last 80 m).
        public static void PlaceStatic(int count)
        {
            var road = GameRefs.Road; if (road == null || count <= 0) return;
            float start = 150f, end = road.Length - 80f;
            if (end <= start) return;
            for (int i = 0; i < count; i++)
            {
                float s = Mathf.Lerp(start, end, (i + 0.5f) / count) + Random.Range(-20f, 20f);
                if (NearStop(road, s)) s += 85f;
                if (NearStop(road, s) || s < start || s > end) continue;
                SpawnAt(s, (i % 2 == 0) ? -1 : 1, (Kind)(i % 3), false);
            }
        }

        public static bool NearStop(RoadPath road, float s, float margin = 40f)
        {
            float L = road.Length;
            return Mathf.Abs(s - L * WorldLayout.Stop1Fraction) < margin || Mathf.Abs(s - L * WorldLayout.Stop2Fraction) < margin;
        }

        public static bool AnyHazardBetween(float s0, float s1)
        {
            foreach (var h in Hazard.All) if (h && h.S >= s0 && h.S <= s1) return true;
            return false;
        }

        /// laneSign: -1 = left lane, +1 = right lane.
        public static GameObject SpawnAt(float s, int laneSign, Kind kind, bool dynamic)
        {
            var road = GameRefs.Road;
            Vector3 tan = road.GetTangent(s); tan.y = 0f; if (tan.sqrMagnitude < 1e-4f) tan = Vector3.forward;
            Vector3 p = road.GetPoint(s) + road.GetRight(s) * (laneSign * WorldLayout.RoadHalfWidth * 0.5f);
            var root = new GameObject("Hazard_" + kind);
            root.transform.SetPositionAndRotation(p, Quaternion.LookRotation(tan.normalized, Vector3.up));

            switch (kind)
            {
                case Kind.Log:
                {
                    float yaw = Random.Range(-15f, 15f);
                    Part(root.transform, PrimitiveType.Cylinder, "HazardLog", "Bark",
                        new Vector3(0f, 0.35f, 0f), Quaternion.Euler(0f, yaw, 90f), new Vector3(0.7f, 2.3f, 0.7f));
                    // a broken branch stub
                    Part(root.transform, PrimitiveType.Cylinder, "HazardBranch", "Bark",
                        new Vector3(0.6f, 0.7f, 0.3f), Quaternion.Euler(40f, yaw, 20f), new Vector3(0.25f, 0.5f, 0.25f));
                    break;
                }
                case Kind.Wreck:
                {
                    var car = new GameObject("HazardWreck").transform;
                    car.SetParent(root.transform, false);
                    car.localRotation = Quaternion.Euler(0f, 90f + Random.Range(-25f, 25f), Random.Range(-8f, 8f));
                    Part(car, PrimitiveType.Cube, "HazardWreckBody", "RustyMetal", new Vector3(0f, 0.6f, 0f), Quaternion.identity, new Vector3(1.8f, 0.8f, 4.0f));
                    Part(car, PrimitiveType.Cube, "HazardWreckCabin", "RustyMetal", new Vector3(0f, 1.25f, -0.2f), Quaternion.Euler(0f, 0f, 4f), new Vector3(1.6f, 0.6f, 2.0f));
                    for (int w = 0; w < 4; w++)
                    {
                        float x = (w % 2 == 0 ? -0.85f : 0.85f), z = (w < 2 ? 1.3f : -1.3f);
                        Part(car, PrimitiveType.Cylinder, "HazardWheel", "Rubber", new Vector3(x, 0.32f, z), Quaternion.Euler(0f, 0f, 90f), new Vector3(0.64f, 0.12f, 0.64f));
                    }
                    break;
                }
                default: // Debris
                {
                    int n = Random.Range(5, 8);
                    for (int k = 0; k < n; k++)
                    {
                        float sz = Random.Range(0.4f, 1.0f);
                        string mat = k % 3 == 0 ? "Concrete" : k % 3 == 1 ? "Rock" : "RustyMetal";
                        Part(root.transform, k % 2 == 0 ? PrimitiveType.Cube : PrimitiveType.Sphere, "HazardDebris", mat,
                            new Vector3(Random.Range(-1.7f, 1.7f), sz * 0.4f, Random.Range(-1.5f, 1.5f)),
                            Random.rotation, new Vector3(sz * Random.Range(0.8f, 1.6f), sz, sz * Random.Range(0.8f, 1.4f)));
                    }
                    break;
                }
            }

            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            var h = root.AddComponent<Hazard>();
            h.Kind = kind; h.S = s; h.Dynamic = dynamic;
            return root;
        }

        static Transform Part(Transform parent, PrimitiveType type, string name, string mat, Vector3 lp, Quaternion lr, Vector3 ls)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            var t = go.transform;
            t.SetParent(parent, false);
            t.localPosition = lp; t.localRotation = lr; t.localScale = ls;
            var m = Mats.Get(mat);
            if (m != null) go.GetComponent<Renderer>().sharedMaterial = m;
            return t;
        }
    }
}
