// OWNER: Lab agent
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace DarkRoad
{
    /// Fluorescent tube flicker: perlin wobble + random dropouts. Toggles the fixture renderer with the light.
    public class FlickerLight : MonoBehaviour
    {
        public Light target;
        public Renderer fixture;
        public float baseIntensity = 800f;
        public float dropoutChance = 0.25f;   // per second chance of a dropout burst
        public bool strobe;                   // forced strobe (lure beacon)
        float seed, dropTimer, burst;

        void Awake() { seed = Random.value * 100f; }

        void Update()
        {
            if (target == null) return;
            float t = Time.time;
            float k;
            if (strobe)
            {
                k = Mathf.Repeat(t * 8f, 1f) < 0.5f ? 1.6f : 0f;
            }
            else
            {
                k = 0.85f + 0.15f * Mathf.PerlinNoise(seed, t * 6f);
                if (burst > 0f)
                {
                    burst -= Time.deltaTime;
                    dropTimer -= Time.deltaTime;
                    if (dropTimer <= 0f) dropTimer = Random.Range(0.03f, 0.12f);
                    k *= Mathf.PerlinNoise(seed + 7f, t * 30f) > 0.5f ? 1f : 0.02f;
                }
                else if (Random.value < dropoutChance * Time.deltaTime)
                {
                    burst = Random.Range(0.2f, 1.2f);
                }
            }
            target.intensity = baseIntensity * k;
            if (fixture) fixture.enabled = k > 0.3f;
        }

        /// Creates a light with HDRP additional data (safe whether HDRP auto-adds it or not).
        public static Light MakeLight(Transform parent, Vector3 worldPos, LightType type, Color color, float intensity, float range, bool shadows, string name = "Light")
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, true);
            go.transform.position = worldPos;
            var l = go.AddComponent<Light>();
            l.type = type;
            if (!go.TryGetComponent<HDAdditionalLightData>(out _)) go.AddComponent<HDAdditionalLightData>();
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            if (type == LightType.Spot) { l.spotAngle = 120f; l.innerSpotAngle = 60f; go.transform.rotation = Quaternion.Euler(90f, 0f, 0f); }
            return l;
        }
    }

    /// Red emergency light pulse (after power-on).
    public class AlarmPulse : MonoBehaviour
    {
        public Light target;
        public float baseIntensity = 1500f;
        public float speed = 2.2f;
        public float phase;
        void Update()
        {
            if (!target) return;
            float s = 0.5f + 0.5f * Mathf.Sin((Time.time + phase) * speed * Mathf.PI);
            target.intensity = baseIntensity * (0.1f + 0.9f * s * s);
        }
    }
}
