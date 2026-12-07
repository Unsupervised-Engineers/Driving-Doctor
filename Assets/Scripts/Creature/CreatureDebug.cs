// OWNER: Creature agent. Debug showcase for screenshots. Active only when the command line has "-creatureshot" or a
// "-shot creature*=x,y,z,yaw,pitch" pose (tools/unity.sh shot creature_a "..."). For creature_* shots the shot camera's
// y is treated as HEIGHT ABOVE GROUND, and creatures are spawned in front of the camera with a headlight-like spot:
//   creature_a* : chase variant crawling toward the camera (5 m) + blind variant listening behind it
//   creature_b* : chase variant reared up, jaw open, clawing at the camera (2.6 m close-up)
//   creature_c* : chase variant galloping across the view (8 m)
//   creature_d* : blind variant close-up, head tilting toward noises
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace DarkRoad
{
    public class CreatureDebug : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args = System.Environment.GetCommandLineArgs();
            bool on = false;
            var names = new List<string>();
            for (int k = 0; k < args.Length; k++)
            {
                if (args[k] == "-creatureshot") on = true;
                if (args[k] == "-shot" && k + 1 < args.Length)
                {
                    string n = args[k + 1].Split('=')[0];
                    names.Add(n);
                    if (n.StartsWith("creature")) on = true;
                }
            }
            if (!on) return;
            var go = new GameObject("CreatureDebug");
            DontDestroyOnLoad(go);
            go.AddComponent<CreatureDebug>().names = names;
        }

        List<string> names;
        Transform cam; Vector3 lastCamPos; Quaternion lastCamRot; int shotIdx = -1; float givenY;
        CreatureRig chase, blindRig; Light spot, fill;
        float tStart, noiseTimer;

        void Update()
        {
            if (GameManager.I == null || Time.timeSinceLevelLoad < 0.5f) return;
            if (cam == null)
            {
                var go = GameObject.Find("ShotCam");
                if (go != null) cam = go.transform;
                else if (Time.timeSinceLevelLoad > 3f && Camera.main != null) { cam = Camera.main.transform; shotIdx = 0; givenY = 1.5f; }
                else return;
            }
            // detect a new shot pose (Bootstrap.PoseShots moves the camera once per shot)
            if (cam.name == "ShotCam" && (shotIdx < 0 || HorizMoved() || Quaternion.Angle(cam.rotation, lastCamRot) > 0.01f
                                          || Mathf.Abs(cam.position.y - lastCamPos.y) > 1e-4f))
            {
                shotIdx++; givenY = cam.position.y; tStart = Time.time;
                Debug.Log("[Creature] debug shot " + shotIdx + " " + CurrentName());
            }
            string name = CurrentName();
            if (!name.StartsWith("creature")) { SetActive(false); Remember(); return; }

            // camera height above the ground
            Vector3 cp = cam.position;
            cp.y = CreatureRig.GroundAt(cp.x, cp.z) + givenY;
            cam.position = cp;
            Remember();

            EnsureSpawned();
            SetActive(true);
            Vector3 fwd = cam.forward; fwd.y = 0f; fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            float t = Time.time - tStart;
            float dt = Time.deltaTime;

            if (name.StartsWith("creature_b"))
            {
                Place(chase, cp + fwd * 2.6f, -fwd);
                chase.Rear = 1f; chase.JawOpen = 0.85f; chase.Agitation = 2.2f;
                chase.HasLook = true; chase.LookTarget = cp;
                chase.HasReach = true; chase.ReachTarget = cp - fwd * 0.3f + Vector3.down * 0.2f;
                chase.Animate(dt);
                blindRig.gameObject.SetActive(false);
            }
            else if (name.StartsWith("creature_c"))
            {
                float x = Mathf.PingPong(t * 8f, 16f) - 8f;
                float dir = Mathf.Repeat(t * 8f, 32f) < 16f ? 1f : -1f;
                Place(chase, cp + fwd * 8f + right * x, right * dir);
                chase.Rear = 0f; chase.JawOpen = 0.3f; chase.Agitation = 1.5f;
                chase.HasLook = true; chase.LookTarget = cp; chase.HasReach = false;
                chase.Animate(dt);
                blindRig.gameObject.SetActive(false);
            }
            else if (name.StartsWith("creature_d"))
            {
                Place(blindRig, cp + fwd * 2.8f + right * 0.3f, -fwd);
                BlindNoise(cp + right * 2f, dt);
                blindRig.Rear = 0.35f; blindRig.JawOpen = 0.25f; blindRig.Agitation = 1.6f;
                blindRig.Animate(dt);
                chase.gameObject.SetActive(false);
            }
            else
            {
                // slow crawl toward the camera, looping over 3 m
                float z = 6.5f - Mathf.Repeat(t * 1.3f, 3f);
                Place(chase, cp + fwd * z - right * 0.4f, -fwd);
                chase.Rear = 0f; chase.JawOpen = 0.15f; chase.Agitation = 1f;
                chase.HasLook = true; chase.LookTarget = cp; chase.HasReach = false;
                chase.Animate(dt);
                Place(blindRig, cp + fwd * 9f + right * 2.6f, -fwd + right * 0.5f);
                BlindNoise(cp, dt);
                blindRig.Rear = 0.3f; blindRig.JawOpen = 0.2f; blindRig.Agitation = 1.3f;
                blindRig.Animate(dt);
            }
            spot.transform.SetPositionAndRotation(cp + Vector3.down * 0.6f + right * 0.6f, Quaternion.LookRotation(fwd * 6f + Vector3.down * 1.0f));
            fill.transform.position = cp + fwd * 3f + Vector3.up * 2.5f - right * 3f;
        }

        bool HorizMoved() { Vector3 a = cam.position, b = lastCamPos; a.y = b.y = 0f; return (a - b).sqrMagnitude > 1e-6f; }
        void Remember() { lastCamPos = cam.position; lastCamRot = cam.rotation; }
        string CurrentName() => names != null && shotIdx >= 0 && shotIdx < names.Count ? names[shotIdx] : (names != null && names.Count > 0 ? names[names.Count - 1] : "creature_a");

        void BlindNoise(Vector3 around, float dt)
        {
            noiseTimer -= dt;
            if (noiseTimer <= 0f)
            {
                noiseTimer = Random.Range(1.2f, 2.5f);
                NoiseSystem.Emit(around + new Vector3(Random.Range(-3f, 3f), 0f, Random.Range(-1f, 1f)), 25f, false);
            }
        }

        void Place(CreatureRig r, Vector3 p, Vector3 face)
        {
            if (r == null) return;
            if (!r.gameObject.activeSelf) r.gameObject.SetActive(true);
            p.y = CreatureRig.GroundAt(p.x, p.z);
            face.y = 0f;
            r.transform.SetPositionAndRotation(p, Quaternion.LookRotation(face.sqrMagnitude > 1e-4f ? face.normalized : Vector3.forward));
        }

        void EnsureSpawned()
        {
            if (chase == null)
            {
                chase = CreatureRig.Create(null, false);
                if (chase != null) chase.SetMaterial(CreatureMeshBuilder.SubImplant, Mats.Emissive(new Color(1f, 0.08f, 0.04f), 30f));
            }
            if (blindRig == null) { blindRig = CreatureRig.Create(null, true); if (blindRig) blindRig.ListenToNoise = true; }
            if (spot == null)
            {
                spot = MakeLight("CreatureDebugSpot", LightType.Spot, new Color(1f, 0.93f, 0.82f), 2600f, 30f);
                spot.spotAngle = 70f; spot.shadows = LightShadows.Soft;
                fill = MakeLight("CreatureDebugFill", LightType.Point, new Color(0.55f, 0.65f, 1f), 120f, 14f);
            }
        }

        static Light MakeLight(string n, LightType type, Color c, float lumen, float range)
        {
            var go = new GameObject(n);
            var l = go.AddComponent<Light>();
            l.type = type;
            if (!go.TryGetComponent<HDAdditionalLightData>(out _)) go.AddComponent<HDAdditionalLightData>();
            l.lightUnit = UnityEngine.Rendering.LightUnit.Lumen;
            l.intensity = lumen; l.color = c; l.range = range;
            return l;
        }

        void SetActive(bool on)
        {
            if (chase && !on) chase.gameObject.SetActive(false);
            if (blindRig && !on) blindRig.gameObject.SetActive(false);
            if (spot) spot.enabled = on;
            if (fill) fill.enabled = on;
        }
    }
}
