// OWNER: OnFoot agent
using UnityEngine;

namespace DarkRoad
{
    /// Physics rock thrown by the on-foot player. First impact = 20 m noise + rock_impact SFX.
    public class ThrownRock : MonoBehaviour
    {
        public const float ImpactNoise = 20f;
        bool landed;
        float life;

        public static ThrownRock Throw(Vector3 origin, Vector3 velocity, Collider ignore)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "ThrownRock";
            go.transform.position = origin;
            go.transform.localScale = new Vector3(0.14f, 0.11f, 0.12f);
            var mr = go.GetComponent<MeshRenderer>();
            var m = Mats.Get("Rock");
            if (m != null) mr.sharedMaterial = m;
            var col = go.GetComponent<Collider>();
            if (ignore != null && col != null) Physics.IgnoreCollision(col, ignore);
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.6f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.linearVelocity = velocity;
            rb.angularVelocity = Random.insideUnitSphere * 8f;
            return go.AddComponent<ThrownRock>();
        }

        void Update()
        {
            life += Time.deltaTime;
            // safety: if it somehow falls through the world, still make the noise where it is
            if (!landed && life > 4f) Impact(transform.position);
            if (life > 15f) Destroy(gameObject);
        }

        void OnCollisionEnter(Collision c)
        {
            if (landed) return;
            Impact(c.contactCount > 0 ? c.GetContact(0).point : transform.position);
        }

        void Impact(Vector3 p)
        {
            landed = true;
            SFX.Play("rock_impact", p, 1f);
            NoiseSystem.Emit(p, ImpactNoise, false);
        }
    }
}
