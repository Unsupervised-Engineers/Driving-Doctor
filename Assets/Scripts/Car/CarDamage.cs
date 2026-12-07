// OWNER: Car agent. Damage visuals per car health: windshield/mirror cracks, hood smoke, headlight flicker.
using UnityEngine;

namespace DarkRoad
{
    public class CarDamage : MonoBehaviour
    {
        CarController car;
        bool subscribed;
        int lastHealth = WorldLayout.CarMaxHealth;
        float smokeLevel;
        Transform[] puffs;
        float[] puffAge;
        Transform smokeRoot;

        void Start()
        {
            car = GetComponent<CarController>();
            TrySubscribe();
            HUD.SetCarHealth(WorldLayout.CarMaxHealth);
        }

        void TrySubscribe()
        {
            if (subscribed || GameManager.I == null) return;
            GameManager.I.OnCarDamaged += OnDamaged;
            subscribed = true;
        }

        void OnDestroy()
        {
            if (subscribed && GameManager.I != null) GameManager.I.OnCarDamaged -= OnDamaged;
            if (smokeRoot) Destroy(smokeRoot.gameObject);
        }

        void OnDamaged(int health)
        {
            HUD.SetCarHealth(health);
            if (car == null) return;
            int hits = lastHealth - health;
            lastHealth = health;
            car.ApplyImpulseShake(0.9f);
            SFX.Play("car_hit", transform.position, 1f);
            for (int i = 0; i < Mathf.Max(1, hits); i++)
            {
                if (car.Parts != null && car.Parts.windshieldRoot)
                    CarBuild.AddCrack(car.Parts.windshieldRoot, new Vector2(Random.Range(-0.6f, 0.6f), Random.Range(-0.3f, 0.3f)),
                        Random.Range(0.25f, 0.45f), 9, -0.01f);
            }
            if (car.Mirrors)
            {
                if (health <= 3) car.Mirrors.Crack(Mirrors.Slot.Rear);
                if (health <= 2) car.Mirrors.Crack(Random.value < 0.5f ? Mirrors.Slot.Left : Mirrors.Slot.Right);
                if (health <= 1) { car.Mirrors.Crack(Mirrors.Slot.Left); car.Mirrors.Crack(Mirrors.Slot.Right); }
            }
            smokeLevel = health >= 3 ? 0f : health == 2 ? 0.45f : 1f;
            car.HeadlightFlicker = health >= 3 ? 0f : health == 2 ? 0.35f : 0.8f;
            if (smokeLevel > 0 && puffs == null) BuildSmoke();
        }

        void BuildSmoke()
        {
            smokeRoot = new GameObject("CarSmoke").transform; // world space, not parented -> trails behind
            int n = 14;
            puffs = new Transform[n]; puffAge = new float[n];
            var mat = Mats.Lit(new Color(0.22f, 0.22f, 0.23f), 0f);
            for (int i = 0; i < n; i++)
            {
                var p = CarBuild.Prim(PrimitiveType.Sphere, smokeRoot, "Puff", Vector3.zero, Vector3.one * 0.01f, mat);
                p.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                puffs[i] = p.transform;
                puffAge[i] = i / (float)n * 1.4f;
            }
        }

        void Update()
        {
            if (!subscribed) TrySubscribe();
            if (puffs == null || car == null || car.Parts == null) return;
            float dt = Time.deltaTime;
            Vector3 src = car.Parts.hoodSmokePoint.position;
            Vector3 vel = car.Body ? car.Body.linearVelocity : Vector3.zero;
            for (int i = 0; i < puffs.Length; i++)
            {
                puffAge[i] += dt;
                if (puffAge[i] > 1.4f)
                {
                    puffAge[i] = 0f;
                    puffs[i].position = src + Random.insideUnitSphere * 0.15f;
                    puffs[i].gameObject.SetActive(smokeLevel > 0f && Random.value < 0.4f + smokeLevel * 0.6f);
                }
                float a = puffAge[i] / 1.4f;
                // rises, lags behind the moving car (air drag) -> streams over windshield at speed
                puffs[i].position += (Vector3.up * 0.9f + vel * 0.55f) * dt;
                puffs[i].localScale = Vector3.one * Mathf.Lerp(0.12f, 0.75f * (0.5f + smokeLevel * 0.5f), a) * (1f - a * a * 0.6f);
            }
        }
    }
}
