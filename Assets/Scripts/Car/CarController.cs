// OWNER: Car agent. Raycast-suspension arcade car (Dr-Driving feel) + spawn of the whole car rig.
using System.Collections;
using UnityEngine;

namespace DarkRoad
{
    [RequireComponent(typeof(Rigidbody))]
    public class CarController : MonoBehaviour
    {
        // ---- public contract
        public Rigidbody Body { get; private set; }
        public float SpeedKmh { get; private set; }
        public float SteerAuthority = 1f;   // DriverView sets (1 / 0.6 / 0.4 / 0 while reloading)
        public bool InputEnabled = true;
        public float SpeedMultiplier = 1f;  // ghost latch sets 0.7
        public bool Killed { get; private set; }

        // ---- extra API
        public float DriftSteer;            // DriverView: slow camber drift while looking back (-1..1 steer units)
        public float Shake { get; private set; } // 0..1, DriverView reads it
        public float SteerInput { get; private set; } // smoothed -1..1
        public float Throttle { get; private set; }
        public bool EngineOn { get; private set; }
        public Mirrors Mirrors { get; private set; }
        public DriverView Driver { get; private set; }
        public Gun Gun { get; private set; }
        public CarBuild.Parts Parts { get; private set; }
        public float HeadlightFlicker;      // 0..1 set by CarDamage

        // ---- tuning
        public float topSpeedKmh = 110f;
        public float engineForce = 7200f;
        public float brakeForce = 11000f;
        public float reverseKmh = 28f;
        public float springK = 32000f, damperK = 3800f;
        public float restLength = 0.35f, wheelRadius = 0.34f;
        public float lateralGrip = 9f;      // 1/s, how fast sideways velocity is cancelled
        public float maxTireAccel = 12f;    // m/s^2 per wheel quarter -> grip limit
        public float maxSteerLow = 34f, maxSteerHigh = 8f;

        readonly Vector3[] wheelLocal =
        {
            new Vector3(-0.8f, 0.6f, 1.35f), new Vector3(0.8f, 0.6f, 1.35f),
            new Vector3(-0.8f, 0.6f, -1.35f), new Vector3(0.8f, 0.6f, -1.35f)
        };
        readonly float[] wheelDist = new float[4];
        readonly bool[] grounded = new bool[4];
        float wheelSpin, steerAngle, nextCrashTime, flippedTime, sputterTimer;
        bool handbrake;
        AudioSource engineAudio;
        float[] headBase;
        int groundMask;

        public static CarController Spawn(Vector3 pos, Quaternion rot)
        {
            var go = new GameObject("PlayerCar");
            go.transform.SetPositionAndRotation(pos + Vector3.up * 0.15f, rot);
            go.layer = CarBuild.CarLayer;
            var rb = go.AddComponent<Rigidbody>();
            var car = go.AddComponent<CarController>();
            car.Body = rb;
            rb.mass = 1200f;
            rb.linearDamping = 0.02f;
            rb.angularDamping = 0.6f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            var col = go.AddComponent<BoxCollider>();
            col.center = new Vector3(0, 0.95f, 0.02f);
            col.size = new Vector3(1.78f, 1.1f, 4.45f);
            rb.centerOfMass = new Vector3(0, 0.38f, 0.08f);

            car.Parts = CarBuild.BuildCar(go.transform, car.wheelLocal, car.wheelRadius);
            car.headBase = new float[car.Parts.headlights.Length];
            for (int i = 0; i < car.headBase.Length; i++) car.headBase[i] = car.Parts.headlights[i].intensity;

            car.Mirrors = go.AddComponent<Mirrors>();
            car.Mirrors.Build(go.transform);

            car.Driver = DriverView.Create(car);
            car.Gun = car.Driver.Gun;
            go.AddComponent<CarDamage>();

            GameRefs.Car = car;
            GameRefs.Driver = car.Driver;
            return car;
        }

        void Awake()
        {
            Body = GetComponent<Rigidbody>();
            groundMask = ~(1 << CarBuild.CarLayer);
        }

        // ------------------------------------------------------------------ engine / lights
        public void StartEngine()
        {
            if (EngineOn || Killed) return;
            EngineOn = true;
            SFX.Play("engine_start", transform.position, 0.8f);
            if (engineAudio == null) engineAudio = SFX.Loop("engine", transform, 0.45f);
            if (engineAudio && !engineAudio.isPlaying) engineAudio.Play();
            SetHeadlights(true);
        }

        public void StopEngine()
        {
            EngineOn = false;
            if (engineAudio) engineAudio.Stop();
        }

        public void SetHeadlights(bool on)
        {
            if (Parts == null) return;
            foreach (var l in Parts.headlights) if (l) l.enabled = on;
            foreach (var r in Parts.headRenderers) if (r) r.enabled = on;
        }

        public void Kill()
        {
            if (Killed) return;
            Killed = true;
            StartCoroutine(DieRoutine());
        }

        IEnumerator DieRoutine()
        {
            SFX.Play("car_hit", transform.position, 0.7f);
            float t = 0;
            while (t < 1.6f)
            {
                t += Time.deltaTime;
                if (engineAudio) engineAudio.pitch = Mathf.Lerp(0.6f, 0.15f, t / 1.6f);
                bool on = Random.value > Mathf.Lerp(0.2f, 0.85f, t / 1.6f);
                SetHeadlights(on);
                yield return new WaitForSeconds(Random.Range(0.03f, 0.12f));
                t += 0.06f;
            }
            StopEngine();
            SetHeadlights(false);
            if (Parts != null)
            {
                var dead = Mats.Lit(new Color(0.15f, 0.02f, 0.02f), 0.5f);
                foreach (var r in Parts.tailRenderers) if (r) r.sharedMaterial = dead;
                if (Parts.tailGlow) Parts.tailGlow.enabled = false;
            }
        }

        public void ApplyImpulseShake(float strength) { Shake = Mathf.Clamp01(Mathf.Max(Shake, strength)); }

        // ------------------------------------------------------------------ input + visuals
        bool CanDrive => !Killed && InputEnabled && GameManager.I != null && GameManager.I.Phase == GamePhase.Driving;

        void Update()
        {
            float dt = Time.deltaTime;
            Shake = Mathf.MoveTowards(Shake, 0f, dt * 1.8f);
            var gm = GameManager.I;
            GamePhase phase = gm ? gm.Phase : GamePhase.Boot;

            // engine on when driving begins (cutscene may call StartEngine earlier)
            if (!EngineOn && !Killed && phase == GamePhase.Driving) StartEngine();
            if (EngineOn && (phase == GamePhase.Forest || phase == GamePhase.Lab || phase == GamePhase.Win)) StopEngine();
            // intro heuristic: driver cam back in the seat during the cutscene for a moment -> engine starts
            if (!EngineOn && !Killed && phase == GamePhase.Cutscene && Driver && Driver.Cam && Driver.Cam.enabled &&
                (Driver.Cam.transform.position - transform.TransformPoint(DriverView.HeadForward)).sqrMagnitude < 0.25f)
            {
                sputterTimer += dt;
                if (sputterTimer > 1.5f) { StartEngine(); sputterTimer = 0; }
            }

            float target = 0f, thr = 0f;
            handbrake = false;
            if (CanDrive)
            {
                float raw = 0f;
                if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) raw -= 1f;
                if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) raw += 1f;
                target = raw * Mathf.Clamp01(SteerAuthority) + DriftSteer;
                if (SpeedMultiplier < 0.95f) target += (Mathf.PerlinNoise(Time.time * 3f, 3.3f) - 0.5f) * 0.7f; // latch jitter
                if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) thr += 1f;
                if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) thr -= 1f;
                handbrake = Input.GetKey(KeyCode.Space);
                // engine sputter at 1 health
                if (gm.CarHealth == 1 && Mathf.PerlinNoise(Time.time * 1.3f, 9f) > 0.68f && thr > 0) thr = 0.15f;
            }
            target = Mathf.Clamp(target, -1f, 1f);
            float rate = Mathf.Abs(target) < Mathf.Abs(SteerInput) || Mathf.Sign(target) != Mathf.Sign(SteerInput) ? 5f : 3.2f;
            SteerInput = Mathf.MoveTowards(SteerInput, target, rate * dt);
            Throttle = thr;

            float speed01 = Mathf.Clamp01(SpeedKmh / topSpeedKmh);
            float maxSteer = Mathf.Lerp(maxSteerLow, maxSteerHigh, speed01);
            steerAngle = SteerInput * maxSteer;

            // engine audio
            if (engineAudio && EngineOn)
            {
                float gearPhase = Mathf.Repeat(speed01 * 4f, 1f);
                engineAudio.pitch = 0.55f + speed01 * 0.9f + gearPhase * 0.35f + Mathf.Max(0, thr) * 0.12f;
                engineAudio.volume = 0.35f + Mathf.Max(0, thr) * 0.15f;
            }

            UpdateVisuals(dt);

            // headlight flicker from damage
            if (Parts != null && !Killed && EngineOn)
            {
                for (int i = 0; i < Parts.headlights.Length; i++)
                {
                    float n = Mathf.PerlinNoise(Time.time * 9f, i * 7.1f);
                    float k = HeadlightFlicker > 0 && n < HeadlightFlicker * 0.55f ? Random.Range(0.05f, 0.4f) : 1f;
                    Parts.headlights[i].intensity = headBase[i] * k;
                }
                if (Parts.tailGlow) Parts.tailGlow.intensity = thr < 0 ? 120f : 40f;
            }
        }

        void UpdateVisuals(float dt)
        {
            if (Parts == null) return;
            float vLong = Vector3.Dot(Body.linearVelocity, transform.forward);
            wheelSpin += vLong / wheelRadius * Mathf.Rad2Deg * dt;
            for (int i = 0; i < 4; i++)
            {
                float d = grounded[i] ? Mathf.Clamp(wheelDist[i] - wheelRadius, 0.05f, restLength) : restLength;
                Parts.wheelPivots[i].localPosition = wheelLocal[i] - Vector3.up * d;
                Parts.wheelPivots[i].localRotation = Quaternion.Euler(0, i < 2 ? steerAngle : 0f, 0);
                Parts.wheelMeshes[i].localRotation = Quaternion.Euler(wheelSpin, 0, 0) * Quaternion.Euler(0, 0, 90);
            }
            if (Parts.steeringSpin) Parts.steeringSpin.localRotation = Quaternion.Euler(0, 0, -SteerInput * 160f);
            if (Parts.speedNeedle) Parts.speedNeedle.localRotation = Quaternion.Euler(10f, 0, 0) * Quaternion.Euler(0, 0, 120f - Mathf.Clamp(SpeedKmh, 0, 160) / 160f * 240f);
        }

        // ------------------------------------------------------------------ physics
        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            Vector3 up = transform.up;
            Vector3 v = Body.linearVelocity;
            SpeedKmh = v.magnitude * 3.6f;
            float vmax = topSpeedKmh / 3.6f * Mathf.Max(0.1f, SpeedMultiplier);
            float carFwdSpeed = Vector3.Dot(v, transform.forward);
            bool drive = CanDrive;
            float quarter = Body.mass * 0.25f;
            Vector3 com = Body.worldCenterOfMass;
            int groundedCount = 0;

            for (int i = 0; i < 4; i++)
            {
                Vector3 origin = transform.TransformPoint(wheelLocal[i]);
                grounded[i] = Physics.Raycast(origin, -up, out RaycastHit hit, restLength + wheelRadius, groundMask, QueryTriggerInteraction.Ignore);
                if (!grounded[i]) { wheelDist[i] = restLength + wheelRadius; continue; }
                groundedCount++;
                wheelDist[i] = hit.distance;

                // spring/damper
                float compression = restLength - (hit.distance - wheelRadius);
                Vector3 pv = Body.GetPointVelocity(origin);
                float fs = compression * springK - Vector3.Dot(pv, up) * damperK;
                if (fs > 0) Body.AddForceAtPosition(up * fs, origin);

                // tire frame on ground plane
                Vector3 n = hit.normal;
                Vector3 fwd = transform.forward;
                if (i < 2) fwd = Quaternion.AngleAxis(steerAngle, up) * fwd;
                fwd = Vector3.ProjectOnPlane(fwd, n).normalized;
                Vector3 right = Vector3.Cross(n, fwd);
                float vLat = Vector3.Dot(pv, right);
                float vLong = Vector3.Dot(pv, fwd);
                // apply in the plane of the centre of mass -> no roll/pitch torque (stable arcade feel)
                Vector3 at = origin - up * Vector3.Dot(origin - com, up);

                bool rear = i >= 2;
                float grip = lateralGrip * (rear && handbrake ? 0.22f : 1f);
                float latAcc = Mathf.Clamp(-vLat * grip, -maxTireAccel, maxTireAccel);
                Vector3 force = right * latAcc * quarter;

                float longAcc = 0f;
                if (drive)
                {
                    if (Throttle > 0f)
                    {
                        float f = Mathf.Clamp01(1f - (carFwdSpeed / vmax) * (carFwdSpeed / vmax));
                        if (carFwdSpeed > vmax) f = -0.3f;
                        longAcc += Throttle * engineForce * f / Body.mass;
                    }
                    else if (Throttle < 0f)
                    {
                        if (carFwdSpeed > 1f) longAcc -= brakeForce / Body.mass;
                        else
                        {
                            float rv = reverseKmh / 3.6f;
                            longAcc -= engineForce * 0.6f * Mathf.Clamp01(1f + carFwdSpeed / rv) / Body.mass;
                        }
                    }
                    else longAcc -= vLong * 0.25f; // engine braking / rolling
                    if (handbrake && rear) longAcc -= Mathf.Clamp(vLong * 3f, -6f, 6f);
                }
                else if (Killed) longAcc -= Mathf.Clamp(vLong * 0.35f + Mathf.Sign(vLong) * 0.4f, -3f, 3f) * (Mathf.Abs(vLong) < 0.3f ? 0.2f : 1f) + (Mathf.Abs(vLong) < 0.3f ? vLong * 3f : 0f);
                else longAcc -= Mathf.Clamp(vLong * 4f, -8f, 8f); // parked / cutscene: hold

                // standstill hold
                if (drive && Mathf.Abs(Throttle) < 0.01f && Mathf.Abs(vLong) < 0.6f) longAcc -= vLong * 4f;
                force += fwd * longAcc * quarter;
                Body.AddForceAtPosition(force, at);
            }

            if (groundedCount > 0)
            {
                Body.AddForce(-up * v.sqrMagnitude * 1.2f); // downforce
            }
            else
            {
                // airborne: gently level the car
                Vector3 axis = Vector3.Cross(up, Vector3.up);
                Body.AddTorque(axis * 4000f - Body.angularVelocity * 800f);
            }

            // anti-flip reset
            if (up.y < 0.35f) flippedTime += dt; else flippedTime = 0f;
            if (flippedTime > 2.5f) ResetUpright();
        }

        void ResetUpright()
        {
            flippedTime = 0f;
            Vector3 p = transform.position;
            Quaternion r = Quaternion.LookRotation(GameManager.Flat(transform.forward));
            if (GameRefs.Road != null)
            {
                float s = GameRefs.Road.ClosestS(p);
                p = GameRefs.Road.GetPoint(s);
                r = Quaternion.LookRotation(GameManager.Flat(GameRefs.Road.GetTangent(s)));
            }
            Body.linearVelocity = Vector3.zero;
            Body.angularVelocity = Vector3.zero;
            Body.position = p + Vector3.up * 1.2f;
            Body.rotation = r;
        }

        void OnCollisionEnter(Collision c)
        {
            if (c.contactCount == 0) return;
            if (c.collider.GetComponentInParent<ChaseGhost>() != null) return;
            Vector3 nrm = c.GetContact(0).normal;
            if (Vector3.Dot(nrm, transform.up) > 0.6f) return; // ground
            Vector3 rel = c.relativeVelocity;
            float impactKmh = Mathf.Max(Mathf.Abs(Vector3.Dot(rel, nrm)), rel.magnitude * 0.5f) * 3.6f;
            if (impactKmh < 6f) return;
            ApplyImpulseShake(Mathf.Clamp01(impactKmh / 50f));
            SFX.Play(impactKmh > 25f ? "crash" : "car_hit", c.GetContact(0).point, Mathf.Clamp01(impactKmh / 40f));
            if (impactKmh > 25f && Time.time > nextCrashTime && GameManager.I != null && GameManager.I.Phase == GamePhase.Driving)
            {
                nextCrashTime = Time.time + 0.8f;
                GameManager.I.DamageCar(1, "crash");
            }
        }
    }
}
